using System.Diagnostics;
using Noctis.Core.Settings;
using Noctis.Core.Terminology;
using Noctis.Core.Text;

namespace Noctis.Core.Translation;

public sealed class TranslationOrchestrator : IDisposable
{
    private readonly HttpClient _http;
    private readonly BilibiliIndexEngine _bilibili;
    private readonly BingTranslationEngine _bing;
    private readonly GoogleTranslationEngine _google;
    private readonly AiTerminologyService _terminologyAi;

    public TranslationOrchestrator(HttpClient? httpClient = null)
    {
        if (httpClient is not null)
        {
            _http = httpClient;
        }
        else
        {
            var handler = new SocketsHttpHandler
            {
                UseProxy = true,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                ConnectTimeout = TimeSpan.FromSeconds(12)
            };
            _http = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(60)
            };
        }

        _bilibili = new BilibiliIndexEngine(_http);
        _bing = new BingTranslationEngine(_http);
        _google = new GoogleTranslationEngine(_http);
        _terminologyAi = new AiTerminologyService(_http);
    }

    public IReadOnlyList<EngineDescriptor> GetEngines(AppSettings settings)
    {
        var list = new List<EngineDescriptor>();

        if (settings.Azure.IsConfigured)
        {
            list.Add(new EngineDescriptor(
                "azure",
                "Azure 官方无痕",
                "official",
                "No-Trace · 安全",
                false,
                true));
        }

        if (settings.Tencent.IsConfigured)
        {
            list.Add(new EngineDescriptor(
                "tencent",
                "腾讯云 TMT",
                "official",
                "官方 API · 直连",
                false,
                true));
        }

        foreach (var llm in settings.LlmProviders)
        {
            bool isLocal = OpenAiCompatibleEngine.IsLocalUrl(llm.BaseUrl);
            bool configured = (isLocal || !string.IsNullOrWhiteSpace(llm.ApiKey))
                && !string.IsNullOrWhiteSpace(llm.BaseUrl)
                && !string.IsNullOrWhiteSpace(llm.Model);

            list.Add(new EngineDescriptor(
                llm.Id,
                string.IsNullOrWhiteSpace(llm.Name) ? llm.Model : llm.Name,
                isLocal ? "local" : "llm",
                isLocal ? $"纯离线 · {llm.Model}" : $"AI · {llm.Model}",
                true,
                configured));
        }

        if (!settings.PrivacyLockEnabled)
        {
            list.Add(new EngineDescriptor("bilibili", "B站 AI 翻译", "free", "免费 AI · 流式", true, true));
            list.Add(new EngineDescriptor("bing", "Bing 翻译", "free", "免费 · 直连", false, true));
            list.Add(new EngineDescriptor("google", "Google 翻译", "free", "免费", false, true));
        }

        return list;
    }

    public static bool IsPublicConsumerEngine(string engineId) =>
        engineId is "bilibili" or "bing" or "google";

    public async Task<TranslationResult> TranslateAsync(
        TranslationRequest request,
        AppSettings settings,
        Action<string>? onDelta,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
            return new TranslationResult(string.Empty, request.EngineId, "", "auto", request.TargetLanguage, 0);

        if (settings.PrivacyLockEnabled && IsPublicConsumerEngine(request.EngineId))
        {
            throw new InvalidOperationException("已开启「未发表论文隐私保护锁」，已自动拦截公共免费接口。请切换至 Azure 官方无痕通道或自有 API / 本地模型。");
        }

        string resolvedTarget = LanguageHelper.ResolveTargetLanguage(
            request.Text,
            request.SourceLanguage,
            request.TargetLanguage);

        var glossaryCtx = GlossaryEngine.BuildContext(request.Text, settings, resolvedTarget);
        var (engine, glossaryApplied) = ResolveEngine(request.EngineId, settings, glossaryCtx);

        var sw = Stopwatch.StartNew();
        try
        {
            var (translated, detected) = await engine.TranslateAsync(
                request.Text,
                request.SourceLanguage,
                resolvedTarget,
                onDelta,
                cancellationToken).ConfigureAwait(false);

            sw.Stop();
            return new TranslationResult(
                translated,
                engine.Id,
                engine.Name,
                detected,
                resolvedTarget,
                sw.ElapsedMilliseconds,
                glossaryApplied ? glossaryCtx.MatchedTerms : []);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            string hint = engine.Id == "google"
                ? "Google 翻译连接超时，请检查代理或切换至 Bing 翻译。"
                : $"{engine.Name} 连接超时，请检查网络连接。";
            throw new TimeoutException(hint);
        }
        catch (HttpRequestException ex)
        {
            string hint = engine.Id == "google"
                ? $"无法连接 Google 翻译（需科学上网），建议切换至 Bing 翻译或 AI 模型。（{ex.Message}）"
                : $"{engine.Name} 网络异常：{ex.Message}";
            throw new InvalidOperationException(hint, ex);
        }
    }

    public async Task<string> TestAzureAsync(AzureTranslatorConfig config, CancellationToken cancellationToken)
    {
        var engine = new AzureTranslatorEngine(_http, config);
        return await engine.TestConnectionAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<string> TestTencentAsync(TencentTranslatorConfig config, CancellationToken cancellationToken)
    {
        var engine = new TencentTmtEngine(_http, config);
        return await engine.TestConnectionAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<string> TestLlmProviderAsync(LlmProviderConfig config, CancellationToken cancellationToken)
    {
        var engine = new OpenAiCompatibleEngine(_http, config);
        return await engine.TestConnectionAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<List<GlossaryEntry>> ExtractTermsAsync(string inputText, AppSettings settings, CancellationToken cancellationToken)
    {
        return _terminologyAi.ExtractTermsAsync(inputText, settings, cancellationToken);
    }

    public Task<string> TestTerminologyAiAsync(string baseUrl, string apiKey, string model, CancellationToken cancellationToken)
    {
        return _terminologyAi.TestConnectionAsync(baseUrl, apiKey, model, cancellationToken);
    }

    private (ITranslationEngine Engine, bool GlossaryApplied) ResolveEngine(
        string engineId,
        AppSettings settings,
        TranslationGlossaryContext glossaryCtx)
    {
        if (string.Equals(engineId, "azure", StringComparison.OrdinalIgnoreCase))
            return (new AzureTranslatorEngine(_http, settings.Azure, glossaryCtx), glossaryCtx.HasTerms);
        if (string.Equals(engineId, "tencent", StringComparison.OrdinalIgnoreCase))
            return (new TencentTmtEngine(_http, settings.Tencent), false);
        if (string.Equals(engineId, "bilibili", StringComparison.OrdinalIgnoreCase))
            return (_bilibili, false);
        if (string.Equals(engineId, "bing", StringComparison.OrdinalIgnoreCase))
            return (_bing, false);
        if (string.Equals(engineId, "google", StringComparison.OrdinalIgnoreCase))
            return (_google, false);

        var provider = settings.LlmProviders.FirstOrDefault(
            p => string.Equals(p.Id, engineId, StringComparison.Ordinal));

        if (provider is not null)
        {
            bool supportsGlossary = !OpenAiCompatibleEngine.IsTranslateGemmaModel(provider.Model);
            return (new OpenAiCompatibleEngine(_http, provider, glossaryCtx), supportsGlossary && glossaryCtx.HasTerms);
        }

        if (settings.Azure.IsConfigured)
            return (new AzureTranslatorEngine(_http, settings.Azure, glossaryCtx), glossaryCtx.HasTerms);

        if (settings.Tencent.IsConfigured)
            return (new TencentTmtEngine(_http, settings.Tencent), false);

        if (settings.PrivacyLockEnabled)
            throw new InvalidOperationException("隐私保护锁已开启，但尚未配置 Azure / 腾讯云官方密钥或自定义 AI 模型。");

        return (_bilibili, false);
    }

    public void Dispose() => _http.Dispose();
}
