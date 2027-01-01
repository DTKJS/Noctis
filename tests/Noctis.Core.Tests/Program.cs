using Noctis.Core.Input;
using Noctis.Core.Security;
using Noctis.Core.Settings;
using Noctis.Core.Speech;
using Noctis.Core.Terminology;
using Noctis.Core.Text;
using Noctis.Core.Translation;

int passed = 0;
int failed = 0;

void Run(string name, Action test)
{
    try
    {
        test();
        passed++;
        Console.WriteLine($"  [PASS] {name}");
    }
    catch (Exception ex)
    {
        failed++;
        Console.Error.WriteLine($"  [FAIL] {name}: {ex.Message}");
    }
}

void AssertEqual<T>(T expected, T actual, string? msg = null)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new Exception($"{msg ?? "Assertion failed"}\n    Expected: {expected}\n    Actual:   {actual}");
}

void AssertTrue(bool cond, string msg)
{
    if (!cond) throw new Exception(msg);
}

Console.WriteLine("Running Noctis.Core tests...");

Run("PdfTextCleaner rejoins hyphens, expands ligatures, unwraps paragraph", () =>
{
    string raw = "We propose a novel trans-\nformer architecture that signiﬁ-\ncantly improves the eﬀectiveness of ﬂow\nmodeling across benchmarks.";
    var res = PdfTextCleaner.Clean(raw);
    AssertEqual(
        "We propose a novel transformer architecture that significantly improves the effectiveness of flow modeling across benchmarks.",
        res.Text);
    AssertTrue(res.WasModified, "Expected WasModified=true");
    AssertEqual(2, res.FixedHyphens, "FixedHyphens");
    AssertEqual(3, res.FixedLigatures, "FixedLigatures");
    AssertEqual(3, res.FixedLineBreaks, "FixedLineBreaks");
});

Run("PdfTextCleaner preserves true paragraph breaks and bullet lists", () =>
{
    string raw = "First paragraph line one\nline two.\n\nSecond paragraph:\n• First bullet\ncontinued line\n• Second bullet";
    var res = PdfTextCleaner.Clean(raw);
    AssertEqual(
        "First paragraph line one line two.\n\nSecond paragraph:\n• First bullet continued line\n• Second bullet",
        res.Text);
});

Run("PdfTextCleaner joins CJK line breaks without inserting spaces", () =>
{
    string raw = "本文提出了一种全新的深度学\n习框架用于处理多模态\n数据。";
    var res = PdfTextCleaner.Clean(raw);
    AssertEqual("本文提出了一种全新的深度学习框架用于处理多模态数据。", res.Text);
});

Run("PdfTextCleaner does not merge single-letter math hyphen expressions", () =>
{
    string raw = "Compute x-\ny for all inputs.";
    var res = PdfTextCleaner.Clean(raw);
    AssertEqual("Compute x- y for all inputs.", res.Text);
    AssertEqual(0, res.FixedHyphens);
});

Run("PdfTextCleaner leaves clean single-line text unmodified", () =>
{
    var res = PdfTextCleaner.Clean("Attention Is All You Need.");
    AssertEqual("Attention Is All You Need.", res.Text);
    AssertTrue(!res.WasModified, "Expected WasModified=false");
});

Run("LanguageHelper auto-flips between English and Chinese", () =>
{
    AssertEqual("zh-Hans", LanguageHelper.ResolveTargetLanguage("Large language models scale well.", "auto", "auto"));
    AssertEqual("en", LanguageHelper.ResolveTargetLanguage("大语言模型在推理任务上表现优异。", "auto", "auto"));
    AssertEqual("ja", LanguageHelper.ResolveTargetLanguage("Hello world", "auto", "ja"));
});

Run("SettingsStore saves, loads, and sanitizes settings without NaN JSON errors", () =>
{
    string tempFile = Path.Combine(Path.GetTempPath(), $"noctis_test_{Guid.NewGuid():N}.json");
    try
    {
        var store = new SettingsStore(tempFile);
        var s = AppSettings.CreateDefault();
        // Verify default AppSettings serializes cleanly with strict standard JsonSerializer (no NaN/Infinity)
        string strictJson = System.Text.Json.JsonSerializer.Serialize(s);
        AssertTrue(!strictJson.Contains("NaN", StringComparison.Ordinal), "Default settings must not contain NaN");

        s.FontSize = 99; // should clamp to 24
        s.ChineseFontFamily = "\"楷体\", \"KaiTi\"";
        s.EnglishFontFamily = "\"Times New Roman\"";
        s.Theme = "light";
        s.ActiveEngineId = "missing_engine"; // should fall back to bilibili
        s.LlmProviders.Add(new LlmProviderConfig
        {
            Id = "ds1",
            Name = "DeepSeek",
            BaseUrl = "https://api.deepseek.com/v1",
            ApiKey = "sk-test",
            Model = "deepseek-chat"
        });
        store.Save(s);

        var loaded = store.Load();
        AssertEqual(24, loaded.FontSize);
        AssertEqual("\"楷体\", \"KaiTi\"", loaded.ChineseFontFamily);
        AssertEqual("\"Times New Roman\"", loaded.EnglishFontFamily);
        AssertEqual("light", loaded.Theme);
        AssertEqual("bilibili", loaded.ActiveEngineId);
        AssertEqual(1, loaded.LlmProviders.Count);
        AssertEqual("DeepSeek", loaded.LlmProviders[0].Name);

        loaded.ActiveEngineId = "ds1";
        store.Save(loaded);
        AssertEqual("ds1", store.Load().ActiveEngineId);
    }
    finally
    {
        if (File.Exists(tempFile)) File.Delete(tempFile);
    }
});

Run("BingTranslationEngine parses response JSON and signs requests", () =>
{
    string json = """[{"detectedLanguage":{"language":"en","score":1.0},"translations":[{"text":"你好，世界","to":"zh-Hans"}]}]""";
    var (text, detected) = BingTranslationEngine.ParseResponse(json);
    AssertEqual("你好，世界", text);
    AssertEqual("en", detected);

    string sig = BingTranslationEngine.CreateSignature("api.cognitive.microsofttranslator.com/translate?api-version=3.0&to=zh-Hans");
    AssertTrue(sig.StartsWith("MSTranslatorAndroidApp::", StringComparison.Ordinal), "Expected signature prefix");
    AssertEqual(4, sig.Split("::").Length, "Expected 4 signature parts");
});

Run("GoogleTranslationEngine parses multi-segment response JSON", () =>
{
    string json = """[[["第一句。","First sentence.",null,null,1],["第二句。","Second sentence.",null,null,1]],null,"en"]""";
    var (text, detected) = GoogleTranslationEngine.ParseResponse(json);
    AssertEqual("第一句。第二句。", text);
    AssertEqual("en", detected);
});

Run("OpenAiCompatibleEngine parses SSE lines and builds endpoints", () =>
{
    AssertEqual("https://api.deepseek.com/v1/chat/completions",
        OpenAiCompatibleEngine.BuildCompletionsUrl("https://api.deepseek.com/v1/"));
    AssertEqual("https://api.openai.com/v1/chat/completions",
        OpenAiCompatibleEngine.BuildCompletionsUrl("https://api.openai.com/v1/chat/completions"));

    var (d1, done1) = OpenAiCompatibleEngine.ParseSseLine("""data: {"choices":[{"delta":{"content":"你好"}}]}""");
    AssertEqual("你好", d1);
    AssertTrue(!done1, "Should not be done");

    var (d2, done2) = OpenAiCompatibleEngine.ParseSseLine("data: [DONE]");
    AssertTrue(d2 is null && done2, "Should signal done");

    var (d3, done3) = OpenAiCompatibleEngine.ParseSseLine(": keep-alive");
    AssertTrue(d3 is null && !done3, "Comment line ignored");

    // TranslateGemma single-user-turn prompt formatting
    AssertTrue(OpenAiCompatibleEngine.IsTranslateGemmaModel("translategemma:4b"), "Should detect translategemma");
    var tgMsgs = OpenAiCompatibleEngine.BuildMessages(
        new LlmProviderConfig { Model = "translategemma:4b" },
        "Attention is all you need.",
        "auto",
        LanguageHelper.Find("zh-Hans"));
    AssertEqual(1, tgMsgs.Length, "TranslateGemma must use single user message");
});

Run("AzureTranslatorEngine normalizes regions and PrivacyLock blocks public engines", () =>
{
    AssertEqual("eastasia", AzureTranslatorEngine.NormalizeRegion("East Asia"));
    AssertEqual("eastasia", AzureTranslatorEngine.NormalizeRegion("东亚"));
    AssertEqual("global", AzureTranslatorEngine.NormalizeRegion(""));
    AssertEqual("eastus2", AzureTranslatorEngine.NormalizeRegion(" East US 2 "));

    AssertTrue(OpenAiCompatibleEngine.IsLocalUrl("http://localhost:11434/v1"), "localhost should be local");
    AssertTrue(!OpenAiCompatibleEngine.IsLocalUrl("https://api.deepseek.com/v1"), "remote should not be local");

    using var orch = new TranslationOrchestrator();
    var s = AppSettings.CreateDefault();
    s.Azure.ApiKey = "test-azure-key";
    s.Azure.Region = "eastasia";
    s.PrivacyLockEnabled = true;

    var engines = orch.GetEngines(s);
    AssertEqual(1, engines.Count, "Only Azure should appear under privacy lock");
    AssertEqual("azure", engines[0].Id);
});

Run("TencentTmtEngine signs TC3-HMAC-SHA256 requests and parses responses", () =>
{
    string auth = TencentTmtEngine.BuildAuthorizationHeader("AKIDtest", "SecretKeyTest", """{"SourceText":"hello"}""", 1700000000);
    AssertTrue(auth.StartsWith("TC3-HMAC-SHA256 Credential=AKIDtest/2023-11-14/tmt/tc3_request, SignedHeaders=content-type;host;x-tc-action, Signature=", StringComparison.Ordinal),
        "Unexpected TC3 header: " + auth);
    AssertEqual("ap-beijing", TencentTmtEngine.NormalizeRegion("北京"));
    AssertEqual("ap-shanghai", TencentTmtEngine.NormalizeRegion("上海"));

    string okJson = """{"Response":{"TargetText":"注意力就是你所需的一切。","Source":"en","Target":"zh","RequestId":"req-1"}}""";
    var (translated, detected) = TencentTmtEngine.ParseResponse(okJson);
    AssertEqual("注意力就是你所需的一切。", translated);
    AssertEqual("en", detected);
});

Run("SecretProtector encrypts API keys on disk with DPAPI and survives tampering", () =>
{
    string secret = "sk-live-secret-987654321";
    string encrypted = SecretProtector.Protect(secret);
    AssertTrue(SecretProtector.IsProtected(encrypted), "Encrypted value must start with dpapi:");
    AssertTrue(!encrypted.Contains(secret, StringComparison.Ordinal), "Plaintext must not appear in encrypted blob");
    AssertEqual(secret, SecretProtector.Unprotect(encrypted));
    AssertEqual("", SecretProtector.Unprotect("dpapi:not-valid-base64!!!"), "Corrupted blob must fail safely");
    AssertEqual("legacy-plain-key", SecretProtector.Unprotect("legacy-plain-key"), "Legacy plaintext migrates seamlessly");

    string tempFile = Path.Combine(Path.GetTempPath(), $"noctis_sec_{Guid.NewGuid():N}.json");
    try
    {
        var store = new SettingsStore(tempFile);
        var s = AppSettings.CreateDefault();
        s.Azure.ApiKey = "azure-secret-xyz";
        s.AzureSpeech.ApiKey = "azure-speech-secret-555";
        s.TerminologyAi.ApiKey = "term-ai-secret-777";
        s.Tencent.SecretId = "AKID-public";
        s.Tencent.SecretKey = "tencent-secret-uvw";
        s.LlmProviders.Add(new LlmProviderConfig { Id = "p1", Name = "DS", ApiKey = "llm-secret-123" });
        store.Save(s);

        // Verify disk JSON never stores plaintext secrets
        string diskJson = File.ReadAllText(tempFile);
        AssertTrue(!diskJson.Contains("azure-secret-xyz", StringComparison.Ordinal), "Azure key leaked in plaintext!");
        AssertTrue(!diskJson.Contains("azure-speech-secret-555", StringComparison.Ordinal), "Azure Speech key leaked in plaintext!");
        AssertTrue(!diskJson.Contains("term-ai-secret-777", StringComparison.Ordinal), "Terminology AI key leaked in plaintext!");
        AssertTrue(!diskJson.Contains("tencent-secret-uvw", StringComparison.Ordinal), "Tencent key leaked in plaintext!");
        AssertTrue(!diskJson.Contains("llm-secret-123", StringComparison.Ordinal), "LLM key leaked in plaintext!");
        AssertTrue(diskJson.Contains("dpapi:", StringComparison.Ordinal), "Expected dpapi: prefix on disk");

        // Verify in-memory settings stayed plaintext and reload recovers all secrets
        AssertEqual("azure-secret-xyz", s.Azure.ApiKey);
        var reloaded = store.Load();
        AssertEqual("azure-secret-xyz", reloaded.Azure.ApiKey);
        AssertEqual("azure-speech-secret-555", reloaded.AzureSpeech.ApiKey);
        AssertEqual("term-ai-secret-777", reloaded.TerminologyAi.ApiKey);
        AssertEqual("tencent-secret-uvw", reloaded.Tencent.SecretKey);
        AssertEqual("llm-secret-123", reloaded.LlmProviders[0].ApiKey);
    }
    finally
    {
        if (File.Exists(tempFile)) File.Delete(tempFile);
    }
});

Run("TtsTextSplitter cleans markdown and splits mixed ZH/EN paragraphs cleanly", () =>
{
    string sample = "We propose **Transformer** architecture. 我们提出了一种全新的架构！详见 https://example.com/paper 。\n第二段继续验证分句效果。";
    var spans = TtsTextSplitter.SplitWithSpans(sample);
    AssertTrue(spans.Count >= 2, "Expected multiple speakable chunks");
    AssertTrue(spans.All(c => !c.SpeakText.Contains("**") && !c.SpeakText.Contains("https://")), "Markdown and URLs should be stripped");
    AssertTrue(spans.Any(c => c.SpeakText.Contains("Transformer")), "English technical term must be preserved");
    AssertTrue(spans.Any(c => c.SpeakText.Contains("第二段")), "Second paragraph must be preserved");
    foreach (var sp in spans)
    {
        AssertTrue(sp.Start >= 0 && sp.Length > 0 && sp.Start + sp.Length <= sample.Length, "Span offsets must remain within original text");
    }
    string lastSlice = sample.Substring(spans[^1].Start, spans[^1].Length);
    AssertEqual("第二段继续验证分句效果。", lastSlice, "Last span must point to exact original sentence");

    // Skip paired (), （）, [], 【】 and nested brackets while preserving display span offsets & stray unclosed brackets
    string bracketSample = "空气处理机组 (AHU) 提升了性能系数（例如性能系数 (COP)）[1-3]。\n（纯括号注释应整句跳过）。\n未闭合括号 (仍应保留正文。";
    var skipped = TtsTextSplitter.SplitWithSpans(bracketSample, skipBrackets: true);
    AssertEqual(2, skipped.Count, "Pure-bracket sentence should be skipped completely");
    AssertEqual("空气处理机组提升了性能系数。", skipped[0].SpeakText);
    AssertTrue(bracketSample.Substring(skipped[0].Start, skipped[0].Length).Contains("(AHU)"), "Original display span must still cover full sentence");
    AssertTrue(skipped[1].SpeakText.Contains("仍应保留正文"), "Unclosed stray bracket must not swallow remaining text");
});

Run("HotkeySpec parses modifiers, function keys, and rejects bare letters", () =>
{
    AssertTrue(HotkeySpec.TryParse("alt+s", out var s1, out _), "Alt+S should parse");
    AssertEqual("Alt+S", s1.CanonicalText);
    AssertEqual(HotkeySpec.ModAlt, s1.Modifiers);
    AssertEqual(0x53u, s1.VirtualKey);

    AssertTrue(HotkeySpec.TryParse("shift+ctrl+space", out var s2, out _), "Ctrl+Shift+Space should parse");
    AssertEqual("Ctrl+Shift+Space", s2.CanonicalText);
    AssertEqual(HotkeySpec.ModControl | HotkeySpec.ModShift, s2.Modifiers);
    AssertEqual(0x20u, s2.VirtualKey);

    AssertTrue(HotkeySpec.TryParse("f8", out var s3, out _), "Bare F8 should parse");
    AssertEqual("F8", s3.CanonicalText);
    AssertEqual(0u, s3.Modifiers);

    AssertTrue(!HotkeySpec.TryParse("S", out _, out _), "Bare letter S must be rejected");
    AssertEqual("", HotkeySpec.NormalizeOrDefault("", "Alt+S"), "Empty string disables hotkey");
});

Run("AzureSpeechEngine builds valid escaped SSML and normalizes regions", () =>
{
    AssertEqual("eastasia", AzureSpeechEngine.NormalizeRegion("东亚"));
    AssertEqual("", AzureSpeechEngine.NormalizeRegion("global"));
    AssertEqual("https://eastasia.tts.speech.microsoft.com/cognitiveservices/v1", AzureSpeechEngine.BuildEndpoint("East Asia"));
    AssertEqual("+15%", AzureSpeechEngine.FormatRatePercent(1.15));
    AssertEqual("-10%", AzureSpeechEngine.FormatRatePercent(0.9));

    string ssml = AzureSpeechEngine.BuildSsml("a < b & c > d", "zh-CN-XiaoxiaoNeural", "newscast", 1.1);
    AssertTrue(ssml.Contains("zh-CN-XiaoxiaoNeural"), "Voice must be included");
    AssertTrue(ssml.Contains("style=\"newscast\""), "Style must be wrapped");
    AssertTrue(ssml.Contains("rate=\"+10%\""), "Rate must be formatted");
    AssertTrue(ssml.Contains("a &lt; b &amp; c &gt; d"), "XML special chars must be escaped");
});

Run("GlossaryEngine matches boundaries, formats Azure Dynamic Dictionary, and parses AI output", () =>
{
    var pack = GlossaryEngine.GetHvacStarterPack();
    AssertTrue(pack.Count >= 60, "HVAC starter pack should contain 60+ curated terms");

    var custom = new List<GlossaryEntry>
    {
        new() { Source = "COP", Target = "性能系数 (COP)", Note = "暖通" },
        new() { Source = "building envelope", Target = "围护结构", Note = "暖通" },
        new() { Source = "ground-source heat pump", Target = "地源热泵", Note = "热泵" },
        new() { Source = "heat pump", Target = "热泵", Note = "热泵" }
    };

    // Word boundary check: "scope" must NOT trigger "COP"
    var m1 = GlossaryEngine.MatchTerms("The scope covers building envelope and ground-source heat pump efficiency.", custom);
    AssertTrue(m1.All(t => !t.Source.Equals("COP", StringComparison.OrdinalIgnoreCase)), "COP must not match inside 'scope'");
    AssertTrue(m1.Any(t => t.Source == "building envelope"), "Should match building envelope");
    AssertEqual("ground-source heat pump", m1[0].Source, "Longest term should match first");

    // Azure Dynamic Dictionary non-overlapping annotation
    string annotated = GlossaryEngine.AnnotateForAzureDynamicDictionary(
        "The building envelope works with a ground-source heat pump.",
        m1);
    AssertTrue(annotated.Contains("<mstrans:dictionary translation=\"围护结构\">building envelope</mstrans:dictionary>"), "Building envelope should be wrapped");
    AssertTrue(annotated.Contains("<mstrans:dictionary translation=\"地源热泵\">ground-source heat pump</mstrans:dictionary>"), "Longer phrase should be wrapped without nested tags");
    AssertTrue(!annotated.Contains("<mstrans:dictionary translation=\"热泵\">"), "Shorter overlapping term must not nest inside longer span");

    // LLM prompt injection includes domain + matched glossary
    var ctx = new TranslationGlossaryContext("Subject domain: HVAC", m1);
    string sysPrompt = OpenAiCompatibleEngine.BuildSystemPrompt(new LlmProviderConfig { Model = "demonbyron/HY-MT1.5-7B" }, "Simplified Chinese", ctx);
    AssertTrue(sysPrompt.Contains("Subject domain: HVAC"), "Domain prompt should be injected");
    AssertTrue(sysPrompt.Contains("building envelope => 围护结构"), "Matched term should be injected");

    // AI JSON + fenced markdown + bulk parser
    var parsed1 = AiTerminologyService.ParseExtractedTerms("```json\n[{\"source\":\"plenum\",\"target\":\"静压箱\",\"note\":\"风系统\"},{\"source\":\"damper\",\"target\":\"风阀\",\"note\":\"风系统\"}]\n```");
    AssertEqual(2, parsed1.Count);
    AssertEqual("静压箱", parsed1[0].Target);

    var parsed2 = AiTerminologyService.ParseExtractedTerms("{\"terms\":[{\"en\":\"psychrometric chart\",\"zh\":\"焓湿图\"}]}");
    AssertEqual(1, parsed2.Count);
    AssertEqual("焓湿图", parsed2[0].Target);

    var (merged, added, _) = GlossaryEngine.MergeEntries(custom, parsed1);
    AssertEqual(2, added);
    AssertEqual(6, merged.Count);
});

Console.WriteLine($"\nResult: {passed} passed, {failed} failed.");

if (args.Contains("--live", StringComparer.OrdinalIgnoreCase))
{
    Console.WriteLine("\nRunning live translation smoke tests...");
    using var orchestrator = new TranslationOrchestrator();
    var settings = AppSettings.CreateDefault();
    string sample = "Attention is all you need.";
    foreach (string id in new[] { "bilibili", "bing", "google" })
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            var res = await orchestrator.TranslateAsync(
                new TranslationRequest(sample, "auto", "auto", id),
                settings,
                null,
                cts.Token);
            Console.WriteLine($"  [LIVE OK] {id} ({res.ElapsedMs}ms): {res.TranslatedText}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  [LIVE ERR] {id}: {ex.Message}");
        }
    }
}

return failed == 0 ? 0 : 1;
