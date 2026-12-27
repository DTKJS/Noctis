using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Noctis.Core.Text;

namespace Noctis.Core.Translation;

/// <summary>
/// Free, keyless Microsoft / Bing translation engine.
/// Uses the signed api.cognitive.microsofttranslator.com route first (avoiding the
/// deprecated/404 edge.microsoft.com/translate/auth endpoint), with automatic
/// Edge JWT fallback if needed.
/// </summary>
public sealed class BingTranslationEngine : ITranslationEngine
{
    private const string SignedApiHost = "api.cognitive.microsofttranslator.com";
    private const string EdgeAuthUrl = "https://edge.microsoft.com/translate/auth";
    private const string EdgeApiHost = "api-edge.cognitive.microsofttranslator.com";
    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    private static readonly byte[] SigningKey =
    [
        0xa2, 0x29, 0x3a, 0x3d, 0xd0, 0xdd, 0x32, 0x73,
        0x97, 0x7a, 0x64, 0xdb, 0xc2, 0xf3, 0x27, 0xf5,
        0xd7, 0xbf, 0x87, 0xd9, 0x45, 0x9d, 0xf0, 0x5a,
        0x09, 0x66, 0xc6, 0x30, 0xc6, 0x6a, 0xaa, 0x84,
        0x9a, 0x41, 0xaa, 0x94, 0x3a, 0xa8, 0xd5, 0x1a,
        0x6e, 0x4d, 0xaa, 0xc9, 0xa3, 0x70, 0x12, 0x35,
        0xc7, 0xeb, 0x12, 0xf6, 0xe8, 0x23, 0x07, 0x9e,
        0x47, 0x10, 0x95, 0x91, 0x88, 0x55, 0xd8, 0x17
    ];

    private readonly HttpClient _http;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private string? _cachedToken;
    private DateTimeOffset _tokenExpiresAt = DateTimeOffset.MinValue;

    public string Id => "bing";
    public string Name => "Bing 翻译";
    public bool SupportsStreaming => false;

    public BingTranslationEngine(HttpClient httpClient)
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
        string toCode = LanguageHelper.Find(targetLang).BingCode;
        string fromCode = string.Equals(sourceLang, "auto", StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : LanguageHelper.Find(sourceLang).BingCode;

        Exception? primaryError = null;
        try
        {
            return await TranslateWithSignedEndpointAsync(text, fromCode, toCode, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            primaryError = ex;
        }

        // Secondary fallback via Edge token route
        try
        {
            return await TranslateWithEdgeTokenAsync(text, fromCode, toCode, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            throw primaryError;
        }
    }

    private async Task<(string TranslatedText, string DetectedLanguage)> TranslateWithSignedEndpointAsync(
        string text,
        string fromCode,
        string toCode,
        CancellationToken cancellationToken)
    {
        string requestPath = BuildTranslatePath(SignedApiHost, fromCode, toCode);
        string payload = JsonSerializer.Serialize(new[] { new { Text = text } });

        using var req = new HttpRequestMessage(HttpMethod.Post, $"https://{requestPath}")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
        req.Headers.TryAddWithoutValidation("X-MT-Signature", CreateSignature(requestPath));

        using var response = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Bing 翻译请求失败 (HTTP {(int)response.StatusCode})");

        return ParseResponse(body);
    }

    private async Task<(string TranslatedText, string DetectedLanguage)> TranslateWithEdgeTokenAsync(
        string text,
        string fromCode,
        string toCode,
        CancellationToken cancellationToken)
    {
        string token = await GetEdgeTokenAsync(forceRefresh: false, cancellationToken).ConfigureAwait(false);
        string requestPath = BuildTranslatePath(EdgeApiHost, fromCode, toCode);
        HttpResponseMessage response = await SendEdgeRequestAsync(requestPath, text, token, cancellationToken)
            .ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            response.Dispose();
            token = await GetEdgeTokenAsync(forceRefresh: true, cancellationToken).ConfigureAwait(false);
            response = await SendEdgeRequestAsync(requestPath, text, token, cancellationToken)
                .ConfigureAwait(false);
        }

        using (response)
        {
            string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"Bing Edge 通道请求失败 (HTTP {(int)response.StatusCode})");

            return ParseResponse(body);
        }
    }

    private async Task<HttpResponseMessage> SendEdgeRequestAsync(
        string requestPath,
        string text,
        string token,
        CancellationToken cancellationToken)
    {
        string payload = JsonSerializer.Serialize(new[] { new { Text = text } });
        using var req = new HttpRequestMessage(HttpMethod.Post, $"https://{requestPath}")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
        return await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> GetEdgeTokenAsync(bool forceRefresh, CancellationToken cancellationToken)
    {
        if (!forceRefresh && !string.IsNullOrEmpty(_cachedToken) && DateTimeOffset.UtcNow < _tokenExpiresAt)
            return _cachedToken;

        await _tokenLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!forceRefresh && !string.IsNullOrEmpty(_cachedToken) && DateTimeOffset.UtcNow < _tokenExpiresAt)
                return _cachedToken;

            using var req = new HttpRequestMessage(HttpMethod.Get, EdgeAuthUrl);
            req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            using var res = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
                throw new InvalidOperationException($"Edge 鉴权接口返回 HTTP {(int)res.StatusCode}");

            string token = (await res.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false)).Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(token))
                throw new InvalidOperationException("无法获取 Edge 翻译令牌。");

            _cachedToken = token;
            _tokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5);
            return token;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    public static string BuildTranslatePath(string host, string fromCode, string toCode)
    {
        string path = $"{host}/translate?api-version=3.0&to={Uri.EscapeDataString(toCode)}";
        if (!string.IsNullOrEmpty(fromCode))
            path += $"&from={Uri.EscapeDataString(fromCode)}";
        return path;
    }

    public static string CreateSignature(string hostAndPath, DateTimeOffset? utcNow = null)
    {
        string guid = Guid.NewGuid().ToString("N");
        string escapedUrl = Uri.EscapeDataString(hostAndPath);
        string dateTime = (utcNow ?? DateTimeOffset.UtcNow)
            .ToString("ddd, dd MMM yyyy HH:mm:ssG\\MT", CultureInfo.InvariantCulture);

        byte[] bytes = Encoding.UTF8.GetBytes($"MSTranslatorAndroidApp{escapedUrl}{dateTime}{guid}".ToLowerInvariant());
        using var hmac = new HMACSHA256(SigningKey);
        byte[] hash = hmac.ComputeHash(bytes);

        return $"MSTranslatorAndroidApp::{Convert.ToBase64String(hash)}::{dateTime}::{guid}";
    }

    public static (string TranslatedText, string DetectedLanguage) ParseResponse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
            throw new InvalidOperationException("Bing 翻译返回格式异常。");

        var first = doc.RootElement[0];
        string detected = first.TryGetProperty("detectedLanguage", out var det)
            && det.TryGetProperty("language", out var lang)
            ? lang.GetString() ?? "auto"
            : "auto";

        if (!first.TryGetProperty("translations", out var translations) || translations.GetArrayLength() == 0)
            throw new InvalidOperationException("Bing 翻译未返回译文。");

        string translated = translations[0].GetProperty("text").GetString() ?? string.Empty;
        return (translated, detected);
    }
}
