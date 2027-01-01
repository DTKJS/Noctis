using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Noctis.Core.Settings;
using Noctis.Core.Translation;

namespace Noctis.Core.Terminology;

/// <summary>
/// Calls any OpenAI-compatible AI API (DeepSeek, OpenAI, Gemini, SiliconFlow, or local Ollama)
/// to automatically extract or generate authoritative domain terminology pairs and return
/// structured GlossaryEntry items ready to merge into the user's glossary database.
/// </summary>
public sealed class AiTerminologyService
{
    private readonly HttpClient _http;

    public AiTerminologyService(HttpClient http)
    {
        _http = http;
    }

    public static (string BaseUrl, string ApiKey, string Model, string Label) ResolveEndpoint(AppSettings settings)
    {
        var cfg = settings.TerminologyAi;
        if (cfg.Mode == "provider")
        {
            var provider = settings.LlmProviders.FirstOrDefault(
                p => string.Equals(p.Id, cfg.ProviderId, StringComparison.Ordinal))
                ?? settings.LlmProviders.FirstOrDefault();

            if (provider is not null)
                return (provider.BaseUrl, provider.ApiKey, provider.Model, provider.Name);
        }

        return (cfg.BaseUrl, cfg.ApiKey, cfg.Model, cfg.Model);
    }

    public async Task<List<GlossaryEntry>> ExtractTermsAsync(
        string inputText,
        AppSettings settings,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(inputText))
            return [];

        var (baseUrl, apiKey, model, label) = ResolveEndpoint(settings);
        return await ExtractTermsWithConfigAsync(
            inputText,
            baseUrl,
            apiKey,
            model,
            label,
            GlossaryEngine.GetDomainPrompt(settings),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<List<GlossaryEntry>> ExtractTermsWithConfigAsync(
        string inputText,
        string baseUrl,
        string apiKey,
        string model,
        string label,
        string domainContext,
        CancellationToken cancellationToken)
    {
        bool isLocal = OpenAiCompatibleEngine.IsLocalUrl(baseUrl);
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(model))
            throw new InvalidOperationException("请先配置术语整理 AI 接口的 Base URL 和模型名称。");
        if (!isLocal && string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException($"请先填写术语整理 AI 接口（{label}）的 API Key。");

        string endpoint = OpenAiCompatibleEngine.BuildCompletionsUrl(baseUrl);
        string domainHint = string.IsNullOrWhiteSpace(domainContext)
            ? "Engineering, HVAC, building environment, thermodynamics, and scientific literature."
            : domainContext;

        string systemPrompt =
            "You are a senior Chinese/English academic terminology curator.\n" +
            $"{domainHint}\n" +
            "Your task:\n" +
            "1. If the user provides an academic paragraph, abstract, or sentence, extract all specialized engineering/HVAC/scientific terms, technical phrases, and polysemous words that generic translators often mistranslate (skip trivial common words).\n" +
            "2. If the user provides a short topic or list of keywords (e.g. '暖通空调 变风量系统 地源热泵'), curate 15-25 high-frequency authoritative English-to-Chinese standard engineering terminology pairs for that topic.\n" +
            "3. Always output English in `source` and authoritative Simplified Chinese standard terminology (GB / ASHRAE / academic convention) in `target`, plus a short 2-6 character Chinese category in `note`.\n" +
            "4. Output ONLY a valid JSON array with no markdown commentary, e.g.:\n" +
            "[{\"source\":\"building envelope\",\"target\":\"围护结构\",\"note\":\"暖通\"}]";

        var payloadObj = new
        {
            model = model.Trim(),
            stream = false,
            temperature = 0.1,
            messages = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = inputText.Trim() }
            }
        };

        string payload = JsonSerializer.Serialize(payloadObj);
        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrWhiteSpace(apiKey))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());

        using var resp = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
        string body = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!resp.IsSuccessStatusCode)
        {
            string friendly = (int)resp.StatusCode switch
            {
                401 => "AI 术语接口 API Key 无效或未授权 (401)",
                402 => "AI 术语接口账户余额不足 (402)",
                404 => $"AI 术语接口地址或模型名称不存在 (404): {model}",
                429 => "AI 术语接口请求过于频繁或额度受限 (429)",
                _ => $"AI 术语接口请求失败 (HTTP {(int)resp.StatusCode})"
            };
            throw new InvalidOperationException(friendly);
        }

        string content = OpenAiCompatibleEngine.ExtractNonStreamingContent(body);
        return ParseExtractedTerms(content);
    }

    public async Task<string> TestConnectionAsync(
        string baseUrl,
        string apiKey,
        string model,
        CancellationToken cancellationToken)
    {
        var terms = await ExtractTermsWithConfigAsync(
            "building envelope and psychrometric chart",
            baseUrl,
            apiKey,
            model,
            model,
            "HVAC and building environment engineering",
            cancellationToken).ConfigureAwait(false);

        if (terms.Count == 0)
            return "连接成功，但未解析出术语条目，请换用指令遵循能力更强的通用大模型（如 DeepSeek / GPT / Gemini / Qwen）";

        string sample = string.Join("；", terms.Take(2).Select(t => $"{t.Source} → {t.Target}"));
        return $"连接成功 · 示例提取：{sample}";
    }

    /// <summary>
    /// Robustly extracts GlossaryEntry items from raw JSON array, wrapped JSON object,
    /// markdown fenced JSON blocks, or fallback `source = target` lines.
    /// </summary>
    public static List<GlossaryEntry> ParseExtractedTerms(string? modelOutput)
    {
        if (string.IsNullOrWhiteSpace(modelOutput))
            return [];

        string text = modelOutput.Trim();
        // Strip markdown code fences if present
        if (text.StartsWith("```", StringComparison.Ordinal))
        {
            int firstNewline = text.IndexOf('\n');
            if (firstNewline >= 0)
                text = text[(firstNewline + 1)..];
            int closingFence = text.LastIndexOf("```", StringComparison.Ordinal);
            if (closingFence >= 0)
                text = text[..closingFence];
            text = text.Trim();
        }

        // Try direct JSON parse, or locate outer [...] array substring
        string? jsonCandidate = ExtractJsonArrayOrObject(text);
        if (!string.IsNullOrEmpty(jsonCandidate))
        {
            try
            {
                using var doc = JsonDocument.Parse(jsonCandidate);
                JsonElement arr = doc.RootElement;
                if (arr.ValueKind == JsonValueKind.Object)
                {
                    if (arr.TryGetProperty("terms", out var tEl) && tEl.ValueKind == JsonValueKind.Array)
                        arr = tEl;
                    else if (arr.TryGetProperty("glossary", out var gEl) && gEl.ValueKind == JsonValueKind.Array)
                        arr = gEl;
                    else if (arr.TryGetProperty("items", out var iEl) && iEl.ValueKind == JsonValueKind.Array)
                        arr = iEl;
                }

                if (arr.ValueKind == JsonValueKind.Array)
                {
                    var entries = new List<GlossaryEntry>();
                    foreach (var el in arr.EnumerateArray())
                    {
                        if (el.ValueKind != JsonValueKind.Object) continue;
                        string src = ReadStringProp(el, "source", "en", "term", "english");
                        string tgt = ReadStringProp(el, "target", "zh", "translation", "chinese");
                        string note = ReadStringProp(el, "note", "domain", "category");

                        if (!string.IsNullOrWhiteSpace(src) && !string.IsNullOrWhiteSpace(tgt))
                        {
                            entries.Add(new GlossaryEntry
                            {
                                Source = src.Trim(),
                                Target = tgt.Trim(),
                                Note = note.Trim(),
                                Enabled = true
                            });
                        }
                    }

                    if (entries.Count > 0)
                        return entries;
                }
            }
            catch (JsonException)
            {
                // Fall back to line-based parsing below
            }
        }

        return GlossaryEngine.ParseBulkText(text);
    }

    private static string? ExtractJsonArrayOrObject(string text)
    {
        int arrStart = text.IndexOf('[');
        int arrEnd = text.LastIndexOf(']');
        if (arrStart >= 0 && arrEnd > arrStart)
            return text[arrStart..(arrEnd + 1)];

        int objStart = text.IndexOf('{');
        int objEnd = text.LastIndexOf('}');
        if (objStart >= 0 && objEnd > objStart)
            return text[objStart..(objEnd + 1)];

        return null;
    }

    private static string ReadStringProp(JsonElement obj, params string[] names)
    {
        foreach (string name in names)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (prop.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.String)
                {
                    string? val = prop.Value.GetString();
                    if (!string.IsNullOrWhiteSpace(val))
                        return val;
                }
            }
        }
        return string.Empty;
    }
}
