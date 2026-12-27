using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Noctis.Core.Settings;

namespace Noctis.Core.Translation;

/// <summary>
/// Official Tencent Cloud Machine Translation (TMT) API v3.
/// Uses TC3-HMAC-SHA256 request signing with zero external SDK dependencies.
/// </summary>
public sealed class TencentTmtEngine : ITranslationEngine
{
    private const string Host = "tmt.tencentcloudapi.com";
    private const string Endpoint = "https://tmt.tencentcloudapi.com/";
    private const string Service = "tmt";
    private const string Action = "TextTranslate";
    private const string Version = "2018-03-21";

    private readonly HttpClient _http;
    private readonly TencentTranslatorConfig _config;

    public string Id => "tencent";
    public string Name => "腾讯云 TMT";
    public bool SupportsStreaming => false;

    public TencentTmtEngine(HttpClient httpClient, TencentTranslatorConfig config)
    {
        _http = httpClient;
        _config = config;
    }

    public async Task<(string TranslatedText, string DetectedLanguage)> TranslateAsync(
        string text,
        string sourceLang,
        string targetLang,
        Action<string>? onDelta,
        CancellationToken cancellationToken)
    {
        string secretId = (_config.SecretId ?? string.Empty).Trim();
        string secretKey = (_config.SecretKey ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(secretId) || string.IsNullOrEmpty(secretKey))
            throw new InvalidOperationException("请先在设置中填写腾讯云机器翻译的 SecretId 和 SecretKey。");

        string region = NormalizeRegion(_config.Region);
        string src = MapLangCode(sourceLang);
        string tgt = MapLangCode(targetLang);

        string payload = JsonSerializer.Serialize(new
        {
            SourceText = text,
            Source = src,
            Target = tgt,
            ProjectId = 0
        });

        long timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string authorization = BuildAuthorizationHeader(secretId, secretKey, payload, timestamp);

        using var req = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        // Ensure exact Content-Type matches signed header
        req.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json")
        {
            CharSet = "utf-8"
        };
        req.Headers.TryAddWithoutValidation("Host", Host);
        req.Headers.TryAddWithoutValidation("X-TC-Action", Action);
        req.Headers.TryAddWithoutValidation("X-TC-Version", Version);
        req.Headers.TryAddWithoutValidation("X-TC-Timestamp", timestamp.ToString());
        req.Headers.TryAddWithoutValidation("X-TC-Region", region);
        req.Headers.TryAddWithoutValidation("Authorization", authorization);

        using var response = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"腾讯云 TMT 请求失败 (HTTP {(int)response.StatusCode})");

        return ParseResponse(body);
    }

    public async Task<string> TestConnectionAsync(CancellationToken cancellationToken)
    {
        var (translated, _) = await TranslateAsync("Attention is all you need.", "en", "zh-Hans", null, cancellationToken)
            .ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(translated)
            ? "腾讯云 TMT 官方接口连接成功"
            : $"连接成功 · 测试译文：{translated}";
    }

    public static string BuildAuthorizationHeader(string secretId, string secretKey, string payload, long timestamp)
    {
        string date = DateTimeOffset.FromUnixTimeSeconds(timestamp).UtcDateTime.ToString("yyyy-MM-dd");
        string canonicalHeaders = $"content-type:application/json; charset=utf-8\nhost:{Host}\nx-tc-action:{Action.ToLowerInvariant()}\n";
        const string signedHeaders = "content-type;host;x-tc-action";

        string hashedPayload = Sha256Hex(payload);
        string canonicalRequest = $"POST\n/\n\n{canonicalHeaders}\n{signedHeaders}\n{hashedPayload}";
        string credentialScope = $"{date}/{Service}/tc3_request";
        string stringToSign = $"TC3-HMAC-SHA256\n{timestamp}\n{credentialScope}\n{Sha256Hex(canonicalRequest)}";

        byte[] secretDate = HmacSha256(Encoding.UTF8.GetBytes("TC3" + secretKey), date);
        byte[] secretService = HmacSha256(secretDate, Service);
        byte[] secretSigning = HmacSha256(secretService, "tc3_request");
        string signature = Convert.ToHexString(HmacSha256(secretSigning, stringToSign)).ToLowerInvariant();

        return $"TC3-HMAC-SHA256 Credential={secretId}/{credentialScope}, SignedHeaders={signedHeaders}, Signature={signature}";
    }

    public static (string TranslatedText, string DetectedLanguage) ParseResponse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("Response", out var resp))
            throw new InvalidOperationException("腾讯云 TMT 返回格式异常。");

        if (resp.TryGetProperty("Error", out var err))
        {
            string code = err.TryGetProperty("Code", out var c) ? c.GetString() ?? "" : "";
            string msg = err.TryGetProperty("Message", out var m) ? m.GetString() ?? "" : "";
            string friendly = code switch
            {
                "AuthFailure.SecretIdNotFound" or "AuthFailure.SignatureFailure" => "腾讯云 SecretId 或 SecretKey 不正确",
                "FailedOperation.ServiceIsolate" or "FailedOperation.UserNotRegistered" => "尚未在腾讯云控制台开通「机器翻译 TMT」服务",
                "RequestLimitExceeded" => "腾讯云请求频率超限，请稍后重试",
                _ => $"腾讯云 TMT 错误 ({code})"
            };
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(msg) ? friendly : $"{friendly} · {msg}");
        }

        string targetText = resp.TryGetProperty("TargetText", out var t) ? t.GetString() ?? string.Empty : string.Empty;
        string detected = resp.TryGetProperty("Source", out var s) ? s.GetString() ?? "auto" : "auto";
        return (targetText, detected);
    }

    public static string NormalizeRegion(string? region)
    {
        if (string.IsNullOrWhiteSpace(region))
            return "ap-beijing";

        string cleaned = region.Trim().Replace(" ", string.Empty).ToLowerInvariant();
        return cleaned switch
        {
            "北京" or "华北地区(北京)" => "ap-beijing",
            "上海" or "华东地区(上海)" => "ap-shanghai",
            "广州" or "华南地区(广州)" => "ap-guangzhou",
            "成都" => "ap-chengdu",
            "重庆" => "ap-chongqing",
            "香港" or "中国香港" => "ap-hongkong",
            "新加坡" => "ap-singapore",
            "东京" => "ap-tokyo",
            _ => cleaned
        };
    }

    private static string MapLangCode(string code) => code.ToLowerInvariant() switch
    {
        "auto" => "auto",
        "zh-hans" or "zh-cn" or "zh" => "zh",
        "en" => "en",
        "ja" => "ja",
        "ko" => "ko",
        "fr" => "fr",
        "de" => "de",
        "es" => "es",
        "ru" => "ru",
        _ => "auto"
    };

    private static string Sha256Hex(string input)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static byte[] HmacSha256(byte[] key, string data)
    {
        using var hmac = new HMACSHA256(key);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
    }
}
