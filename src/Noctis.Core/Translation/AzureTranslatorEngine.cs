using System.Text;
using System.Text.Json;
using Noctis.Core.Settings;
using Noctis.Core.Terminology;
using Noctis.Core.Text;

namespace Noctis.Core.Translation;

/// <summary>
/// Official Azure AI Translator API v3.0 (F0 Free / Paid).
/// Protected by Microsoft's No-Trace policy (no persistent storage, excluded from model training).
/// </summary>
public sealed class AzureTranslatorEngine : ITranslationEngine
{
    private const string Endpoint = "https://api.cognitive.microsofttranslator.com/translate";
    private readonly HttpClient _http;
    private readonly AzureTranslatorConfig _config;
    private readonly TranslationGlossaryContext _glossaryContext;

    public string Id => "azure";
    public string Name => "Azure 官方无痕";
    public bool SupportsStreaming => false;

    public AzureTranslatorEngine(HttpClient httpClient, AzureTranslatorConfig config, TranslationGlossaryContext? glossaryContext = null)
    {
        _http = httpClient;
        _config = config;
        _glossaryContext = glossaryContext ?? TranslationGlossaryContext.Empty;
    }

    public async Task<(string TranslatedText, string DetectedLanguage)> TranslateAsync(
        string text,
        string sourceLang,
        string targetLang,
        Action<string>? onDelta,
        CancellationToken cancellationToken)
    {
        string key = (_config.ApiKey ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(key))
            throw new InvalidOperationException("请先在设置中填写 Azure Translator 的密钥 (KEY 1)。");

        string toCode = LanguageHelper.Find(targetLang).BingCode;
        string fromCode = string.Equals(sourceLang, "auto", StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : LanguageHelper.Find(sourceLang).BingCode;

        string payloadText = text;
        if (_glossaryContext.HasTerms)
        {
            // Azure Dynamic Dictionary requires an explicit `from` language parameter.
            if (string.IsNullOrEmpty(fromCode))
                fromCode = LanguageHelper.IsPredominantlyChinese(text) ? "zh-Hans" : "en";
            payloadText = GlossaryEngine.AnnotateForAzureDynamicDictionary(text, _glossaryContext.MatchedTerms);
        }

        string url = string.IsNullOrEmpty(fromCode)
            ? $"{Endpoint}?api-version=3.0&to={Uri.EscapeDataString(toCode)}"
            : $"{Endpoint}?api-version=3.0&from={Uri.EscapeDataString(fromCode)}&to={Uri.EscapeDataString(toCode)}";

        string payload = JsonSerializer.Serialize(new[] { new { Text = payloadText } });
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };

        req.Headers.TryAddWithoutValidation("Ocp-Apim-Subscription-Key", key);

        string normalizedRegion = NormalizeRegion(_config.Region);
        if (!string.IsNullOrEmpty(normalizedRegion) && !string.Equals(normalizedRegion, "global", StringComparison.OrdinalIgnoreCase))
        {
            req.Headers.TryAddWithoutValidation("Ocp-Apim-Subscription-Region", normalizedRegion);
        }

        using var response = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            string detail = TryExtractAzureError(body);
            string friendly = (int)response.StatusCode switch
            {
                401 => "Azure 密钥无效或位置/区域 (Region) 与资源不匹配 (401)",
                403 => "Azure 访问被拒绝或本月 F0 免费额度已用尽 (403)",
                429 => "Azure 请求过于频繁或额度受限，请稍后再试 (429)",
                _ => $"Azure 官方翻译请求失败 (HTTP {(int)response.StatusCode})"
            };
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(detail) ? friendly : $"{friendly} · {detail}");
        }

        return BingTranslationEngine.ParseResponse(body);
    }

    public async Task<string> TestConnectionAsync(CancellationToken cancellationToken)
    {
        var (translated, _) = await TranslateAsync("Attention is all you need.", "en", "zh-Hans", null, cancellationToken)
            .ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(translated)
            ? "Azure 官方无痕通道连接成功"
            : $"连接成功 (No-Trace) · 测试译文：{translated}";
    }

    /// <summary>
    /// Normalizes Azure region names copied from Azure Portal (e.g. "East Asia" -> "eastasia").
    /// </summary>
    public static string NormalizeRegion(string? region)
    {
        if (string.IsNullOrWhiteSpace(region))
            return "global";

        string cleaned = region.Trim().Replace(" ", string.Empty).ToLowerInvariant();
        return cleaned switch
        {
            "全局" => "global",
            "东亚" => "eastasia",
            "东南亚" => "southeastasia",
            "日本东部" => "japaneast",
            "日本西部" => "japanwest",
            "美国东部" => "eastus",
            "美国东部2" => "eastus2",
            "美国西部" => "westus",
            "美国西部2" => "westus2",
            _ => cleaned
        };
    }

    private static string TryExtractAzureError(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var err)
                && err.TryGetProperty("message", out var msg))
            {
                return msg.GetString() ?? string.Empty;
            }
        }
        catch { }
        return string.Empty;
    }
}
