using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Noctis.Core.Settings;
using Noctis.Core.Text;
using Noctis.Core.Translation;

namespace Noctis.Core.Speech;

/// <summary>
/// Official Microsoft Azure AI Speech REST Text-to-Speech engine.
/// Supports Xiaoxiao / XiaoxiaoMultilingual / Xiaochen / Yunxi neural voices via SSML,
/// streaming compact 24kHz MP3 chunks strictly in memory (zero disk writes).
/// </summary>
public sealed class AzureSpeechEngine
{
    public const string DefaultVoice = "zh-CN-XiaoxiaoMultilingualNeural";
    public const string DefaultRegion = "eastasia";
    private const string OutputFormat = "audio-24khz-96kbitrate-mono-mp3";

    private readonly HttpClient _http;
    private readonly AzureSpeechConfig _config;

    public AzureSpeechEngine(HttpClient http, AzureSpeechConfig config)
    {
        _http = http;
        _config = config;
    }

    public static string NormalizeRegion(string? region)
    {
        string normalized = AzureTranslatorEngine.NormalizeRegion(region);
        if (string.IsNullOrWhiteSpace(normalized) || string.Equals(normalized, "global", StringComparison.OrdinalIgnoreCase))
            return string.Empty;
        return normalized;
    }

    public static string BuildEndpoint(string? region)
    {
        string norm = NormalizeRegion(region);
        if (string.IsNullOrEmpty(norm))
            throw new InvalidOperationException("Azure 语音服务需要填写具体区域（如 eastasia、southeastasia、eastus），不能使用 global。");
        return $"https://{norm}.tts.speech.microsoft.com/cognitiveservices/v1";
    }

    public static string FormatRatePercent(double speed)
    {
        double clamped = Math.Clamp(double.IsFinite(speed) ? speed : 1.0, 0.7, 1.5);
        int pct = (int)Math.Round((clamped - 1.0) * 100.0);
        return pct >= 0 ? $"+{pct}%" : $"{pct}%";
    }

    public static string BuildSsml(string text, string? voice, string? style, double speed)
    {
        string safeVoice = string.IsNullOrWhiteSpace(voice) ? DefaultVoice : voice.Trim();
        string safeStyle = (style ?? string.Empty).Trim().ToLowerInvariant();
        string rate = FormatRatePercent(speed);
        string escapedText = EscapeXml(text);

        string inner = $"<prosody rate=\"{rate}\">{escapedText}</prosody>";
        if (!string.IsNullOrEmpty(safeStyle) && safeStyle != "default")
        {
            inner = $"<mstts:express-as style=\"{EscapeXml(safeStyle)}\">{inner}</mstts:express-as>";
        }

        return $"<speak version=\"1.0\" xmlns=\"http://www.w3.org/2001/10/synthesis\" xmlns:mstts=\"https://www.w3.org/2001/mstts\" xml:lang=\"zh-CN\"><voice name=\"{EscapeXml(safeVoice)}\">{inner}</voice></speak>";
    }

    public async Task<byte[]> SynthesizeChunkAsync(string text, double speed, CancellationToken cancellationToken)
    {
        if (!_config.IsConfigured)
            throw new InvalidOperationException("请先在设置中填写 Azure Speech 语音密钥 (KEY 1) 与区域。");

        string endpoint = BuildEndpoint(_config.Region);
        string ssml = BuildSsml(text, _config.Voice, _config.Style, speed);

        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint);
        req.Headers.Add("Ocp-Apim-Subscription-Key", _config.ApiKey.Trim());
        req.Headers.Add("X-Microsoft-OutputFormat", OutputFormat);
        req.Headers.UserAgent.Clear();
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("NoctisTranslator", "1.1"));
        req.Content = new StringContent(ssml, Encoding.UTF8, "application/ssml+xml");

        using var resp = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
        {
            string body = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException(FormatHttpError(resp.StatusCode, body));
        }

        byte[] audioBytes = await resp.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        if (audioBytes.Length == 0)
            throw new InvalidOperationException("Azure Speech 返回了空的音频数据。");

        return audioBytes;
    }

    public async Task SynthesizeStreamingAsync(
        string text,
        double speed,
        Func<int, int, TtsChunk, string, int, Task> onChunkReady,
        CancellationToken cancellationToken,
        bool skipBrackets = false)
    {
        var chunks = TtsTextSplitter.SplitWithSpans(text, skipBrackets);
        if (chunks.Count == 0)
            return;

        for (int i = 0; i < chunks.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            byte[] mp3 = await SynthesizeChunkAsync(chunks[i].SpeakText, speed, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            string b64 = Convert.ToBase64String(mp3);
            await onChunkReady(i, chunks.Count, chunks[i], b64, 24000).ConfigureAwait(false);
        }
    }

    public async Task<string> TestConnectionAsync(CancellationToken cancellationToken)
    {
        byte[] bytes = await SynthesizeChunkAsync("你好，晓晓语音已连接。", 1.0, cancellationToken).ConfigureAwait(false);
        string region = NormalizeRegion(_config.Region);
        return $"连接成功 · Azure Speech ({region})，返回 {bytes.Length / 1024.0:F1} KB 音频";
    }

    private static string FormatHttpError(HttpStatusCode status, string body)
    {
        return status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                "Azure Speech 鉴权失败（HTTP 401/403），请确认填写的是「语音 (Speech)」资源的 KEY 1（不是翻译资源的密钥）且区域一致。",
            HttpStatusCode.NotFound =>
                "Azure Speech 区域端点不存在（HTTP 404），请检查区域英文代码（如 eastasia、southeastasia、eastus）。",
            HttpStatusCode.TooManyRequests =>
                "Azure Speech 请求过于频繁或免费额度已用尽（HTTP 429），请稍后再试。",
            HttpStatusCode.BadRequest =>
                $"Azure Speech 参数错误（HTTP 400）：{(string.IsNullOrWhiteSpace(body) ? "请检查音色与区域设置" : body.Trim())}",
            _ => $"Azure Speech 合成失败（HTTP {(int)status}）"
        };
    }

    private static string EscapeXml(string s)
    {
        if (string.IsNullOrEmpty(s))
            return string.Empty;

        var sb = new StringBuilder(s.Length + 16);
        foreach (char c in s)
        {
            switch (c)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '"': sb.Append("&quot;"); break;
                case '\'': sb.Append("&apos;"); break;
                default:
                    if (c >= 0x20 || c is '\n' or '\r' or '\t')
                        sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }
}
