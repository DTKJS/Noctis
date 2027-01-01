using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Noctis.Core.Settings;
using Noctis.Core.Terminology;
using Noctis.Core.Text;

namespace Noctis.Core.Translation;

/// <summary>
/// Streaming OpenAI-compatible LLM translator supporting DeepSeek, OpenAI,
/// Gemini OpenAI endpoint, SiliconFlow, and arbitrary OpenAI-compatible APIs.
/// </summary>
public sealed class OpenAiCompatibleEngine : ITranslationEngine
{
    private readonly HttpClient _http;
    private readonly LlmProviderConfig _config;
    private readonly TranslationGlossaryContext _glossaryContext;

    public string Id => _config.Id;
    public string Name => _config.Name;
    public bool SupportsStreaming => true;

    public OpenAiCompatibleEngine(HttpClient httpClient, LlmProviderConfig config, TranslationGlossaryContext? glossaryContext = null)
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
        bool isLocalEndpoint = IsLocalUrl(_config.BaseUrl);
        if (!isLocalEndpoint && string.IsNullOrWhiteSpace(_config.ApiKey))
            throw new InvalidOperationException($"请先在设置中为「{_config.Name}」填写 API Key。");

        string endpoint = BuildCompletionsUrl(_config.BaseUrl);
        var targetOpt = LanguageHelper.Find(targetLang);
        object[] messages = BuildMessages(_config, text, sourceLang, targetOpt, _glossaryContext);

        var payloadObj = new
        {
            model = _config.Model,
            stream = true,
            temperature = _config.Temperature,
            messages
        };

        string payload = JsonSerializer.Serialize(payloadObj);
        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrWhiteSpace(_config.ApiKey))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _config.ApiKey.Trim());
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        using var response = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            string errBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            string detail = TryExtractErrorMessage(errBody);
            string friendly = (int)response.StatusCode switch
            {
                401 => "API Key 无效或未授权 (401)",
                402 => "账户余额不足 (402)",
                404 => $"接口地址或模型名称不存在 (404): {_config.Model}",
                429 => "请求过于频繁或额度受限 (429)",
                _ => $"AI 接口请求失败 (HTTP {(int)response.StatusCode})"
            };
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(detail) ? friendly : $"{friendly} · {detail}");
        }

        string? mediaType = response.Content.Headers.ContentType?.MediaType;
        if (mediaType is not null && mediaType.Contains("application/json", StringComparison.OrdinalIgnoreCase))
        {
            // Non-streaming fallback if a proxy ignored stream=true
            string fullBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            string content = ExtractNonStreamingContent(fullBody);
            if (!string.IsNullOrEmpty(content))
                onDelta?.Invoke(content);
            return (content, sourceLang);
        }

        var fullText = new StringBuilder();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            var (delta, isDone) = ParseSseLine(line);
            if (isDone)
                break;

            if (!string.IsNullOrEmpty(delta))
            {
                fullText.Append(delta);
                onDelta?.Invoke(delta);
            }
        }

        return (fullText.ToString().Trim(), sourceLang);
    }

    public async Task<string> TestConnectionAsync(CancellationToken cancellationToken)
    {
        var (translated, _) = await TranslateAsync("Hello world", "en", "zh-Hans", null, cancellationToken)
            .ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(translated) ? "连接成功" : $"连接成功 · 测试译文：{translated}";
    }

    public static bool IsLocalUrl(string? baseUrl)
    {
        if (!Uri.TryCreate(baseUrl?.Trim(), UriKind.Absolute, out var uri))
            return false;
        return uri.IsLoopback
            || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase)
            || string.Equals(uri.Host, "127.0.0.1", StringComparison.Ordinal);
    }

    public static string BuildCompletionsUrl(string baseUrl)
    {
        string trimmed = baseUrl.Trim().TrimEnd('/');
        if (trimmed.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            return trimmed;
        return $"{trimmed}/chat/completions";
    }

    public static bool IsTranslateGemmaModel(string? model) =>
        !string.IsNullOrWhiteSpace(model)
        && model.Contains("translategemma", StringComparison.OrdinalIgnoreCase);

    public static object[] BuildMessages(
        LlmProviderConfig config,
        string text,
        string sourceLang,
        LanguageOption targetOpt,
        TranslationGlossaryContext? glossaryContext = null)
    {
        if (IsTranslateGemmaModel(config.Model))
        {
            // TranslateGemma expects a single user turn with two blank lines before the source text.
            string effectiveSrc = string.Equals(sourceLang, "auto", StringComparison.OrdinalIgnoreCase)
                ? (LanguageHelper.IsPredominantlyChinese(text) ? "zh-Hans" : "en")
                : sourceLang;
            var srcOpt = LanguageHelper.Find(effectiveSrc);
            string userPrompt =
                $"You are a professional {srcOpt.PromptName} ({srcOpt.GoogleCode}) to {targetOpt.PromptName} ({targetOpt.GoogleCode}) translator. " +
                $"Your goal is to accurately convey the meaning and nuances of the original {srcOpt.PromptName} text while adhering to {targetOpt.PromptName} grammar, vocabulary, and cultural sensitivities. " +
                $"Produce only the {targetOpt.PromptName} translation, without any additional explanations or commentary.\n\n" +
                $"Please translate the following {srcOpt.PromptName} text into {targetOpt.PromptName}:\n\n\n{text}";

            return [new { role = "user", content = userPrompt }];
        }

        string systemPrompt = BuildSystemPrompt(config, targetOpt.PromptName, glossaryContext);
        return
        [
            new { role = "system", content = systemPrompt },
            new { role = "user", content = text }
        ];
    }

    public static string BuildSystemPrompt(
        LlmProviderConfig config,
        string targetLanguageName,
        TranslationGlossaryContext? glossaryContext = null)
    {
        string basePrompt;
        if (string.Equals(config.PromptPreset, "custom", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(config.CustomPrompt))
        {
            basePrompt = config.CustomPrompt.Replace("{target}", targetLanguageName, StringComparison.OrdinalIgnoreCase);
        }
        else if (string.Equals(config.PromptPreset, "natural", StringComparison.OrdinalIgnoreCase))
        {
            basePrompt = $"You are a professional translator. Translate the user's text fluently and accurately into {targetLanguageName}. Output ONLY the translation without explanations, quotes, or extra commentary. Preserve paragraph structure.";
        }
        else
        {
            // Default: academic preset tailored for PhD papers & technical literature
            basePrompt = $"You are an expert academic translator specializing in scientific papers and technical literature. Translate the user's text accurately, concisely, and idiomatically into {targetLanguageName}. Keep mathematical symbols, inline formulas, citations (e.g. [1], Smith et al.), code identifiers, and established technical acronyms intact. Output ONLY the final translation without explanations or prefixes.";
        }

        if (glossaryContext is null)
            return basePrompt;

        var sb = new StringBuilder(basePrompt);
        if (!string.IsNullOrWhiteSpace(glossaryContext.DomainPrompt))
            sb.Append("\n\n").Append(glossaryContext.DomainPrompt);

        if (glossaryContext.HasTerms)
            sb.Append(GlossaryEngine.BuildLlmGlossaryInstruction(glossaryContext.MatchedTerms));

        return sb.ToString();
    }

    public static (string? Delta, bool IsDone) ParseSseLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line) || line.StartsWith(':'))
            return (null, false);

        if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return (null, false);

        string data = line[5..].Trim();
        if (string.Equals(data, "[DONE]", StringComparison.OrdinalIgnoreCase))
            return (null, true);

        try
        {
            using var doc = JsonDocument.Parse(data);
            var root = doc.RootElement;
            if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
                return (null, false);

            var choice = choices[0];
            if (choice.TryGetProperty("delta", out var delta)
                && delta.TryGetProperty("content", out var content)
                && content.ValueKind == JsonValueKind.String)
            {
                return (content.GetString(), false);
            }

            if (choice.TryGetProperty("message", out var msg)
                && msg.TryGetProperty("content", out var msgContent)
                && msgContent.ValueKind == JsonValueKind.String)
            {
                return (msgContent.GetString(), false);
            }
        }
        catch (JsonException)
        {
            // Ignore malformed keep-alive fragments
        }

        return (null, false);
    }

    public static string ExtractNonStreamingContent(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var choices = doc.RootElement.GetProperty("choices");
        if (choices.GetArrayLength() == 0)
            return string.Empty;
        return choices[0].GetProperty("message").GetProperty("content").GetString() ?? string.Empty;
    }

    private static string TryExtractErrorMessage(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var err))
            {
                if (err.ValueKind == JsonValueKind.Object && err.TryGetProperty("message", out var msg))
                    return msg.GetString() ?? string.Empty;
                if (err.ValueKind == JsonValueKind.String)
                    return err.GetString() ?? string.Empty;
            }
        }
        catch
        {
            // Ignore
        }
        return string.Empty;
    }
}
