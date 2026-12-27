using System.Text;
using System.Text.Json;
using Noctis.Core.Text;

namespace Noctis.Core.Translation;

/// <summary>
/// Free, keyless Google Translate engine using POST form encoding
/// so long academic paragraphs do not hit URL length limits.
/// </summary>
public sealed class GoogleTranslationEngine : ITranslationEngine
{
    private const string Endpoint = "https://translate.googleapis.com/translate_a/single";
    private readonly HttpClient _http;

    public string Id => "google";
    public string Name => "Google 翻译";
    public bool SupportsStreaming => false;

    public GoogleTranslationEngine(HttpClient httpClient)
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
        string sl = string.Equals(sourceLang, "auto", StringComparison.OrdinalIgnoreCase)
            ? "auto"
            : LanguageHelper.Find(sourceLang).GoogleCode;
        string tl = LanguageHelper.Find(targetLang).GoogleCode;

        string url = $"{Endpoint}?client=gtx&sl={Uri.EscapeDataString(sl)}&tl={Uri.EscapeDataString(tl)}&dt=t";

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("q", text)])
        };
        req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");

        using var response = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Google 翻译请求失败 (HTTP {(int)response.StatusCode})");

        return ParseResponse(body);
    }

    public static (string TranslatedText, string DetectedLanguage) ParseResponse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0)
            throw new InvalidOperationException("Google 翻译返回格式异常。");

        var segments = root[0];
        var sb = new StringBuilder();
        if (segments.ValueKind == JsonValueKind.Array)
        {
            foreach (var seg in segments.EnumerateArray())
            {
                if (seg.ValueKind == JsonValueKind.Array && seg.GetArrayLength() > 0 && seg[0].ValueKind == JsonValueKind.String)
                {
                    sb.Append(seg[0].GetString());
                }
            }
        }

        string detected = root.GetArrayLength() > 2 && root[2].ValueKind == JsonValueKind.String
            ? root[2].GetString() ?? "auto"
            : "auto";

        return (sb.ToString(), detected);
    }
}
