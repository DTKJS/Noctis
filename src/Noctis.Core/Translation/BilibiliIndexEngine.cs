using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Noctis.Core.Text;

namespace Noctis.Core.Translation;

/// <summary>
/// Free, keyless Bilibili Index-Translate public LLM translation API.
/// Supports true SSE streaming and direct access in China without any API key.
/// </summary>
public sealed class BilibiliIndexEngine : ITranslationEngine
{
    private const string Endpoint = "https://index-translate.bilibili.com/v1/chat/completions";
    private const string ModelName = "Index-Translate-9B";
    private readonly HttpClient _http;

    public string Id => "bilibili";
    public string Name => "B站 AI 翻译";
    public bool SupportsStreaming => true;

    public BilibiliIndexEngine(HttpClient httpClient)
    {
        _http = httpClient;
    }

    public async Task<(string TranslatedText, string DetectedLanguage)> TranslateAsync(
        string text,
        string sourceLang,
        string targetLang,
        Action<string>? onDelta,
        CancellationToken cancellationToken)
    {
        string targetName = LanguageHelper.Find(targetLang).PromptName;
        string userPrompt = $"Translate the following text into {targetName}. Output only the translation, with no explanation.\n\n{text}";

        var payloadObj = new
        {
            model = ModelName,
            stream = true,
            temperature = 0,
            chat_template_kwargs = new { enable_thinking = false },
            messages = new object[]
            {
                new { role = "user", content = userPrompt }
            }
        };

        string payload = JsonSerializer.Serialize(payloadObj);
        using var req = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");

        using var response = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"B站 AI 翻译请求失败 (HTTP {(int)response.StatusCode})");

        string? mediaType = response.Content.Headers.ContentType?.MediaType;
        if (mediaType is not null && mediaType.Contains("application/json", StringComparison.OrdinalIgnoreCase))
        {
            string fullBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            string content = OpenAiCompatibleEngine.ExtractNonStreamingContent(fullBody);
            if (!string.IsNullOrEmpty(content))
                onDelta?.Invoke(content);
            return (content.Trim(), sourceLang);
        }

        var fullText = new StringBuilder();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            var (delta, isDone) = OpenAiCompatibleEngine.ParseSseLine(line);
            if (isDone) break;

            if (!string.IsNullOrEmpty(delta))
            {
                fullText.Append(delta);
                onDelta?.Invoke(delta);
            }
        }

        return (fullText.ToString().Trim(), sourceLang);
    }
}
