using System.Text.Json;
using System.Text.Json.Serialization;
using Noctis.Core.Input;
using Noctis.Core.Security;

namespace Noctis.Core.Settings;

public sealed class WindowBounds
{
    public double? Left { get; set; }
    public double? Top { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
}

public sealed class AzureTranslatorConfig
{
    public string ApiKey { get; set; } = string.Empty;
    public string Region { get; set; } = "global";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
}

public sealed class AzureSpeechConfig
{
    public string ApiKey { get; set; } = string.Empty;
    public string Region { get; set; } = "eastasia";
    public string Voice { get; set; } = "zh-CN-XiaoxiaoMultilingualNeural";
    public string Style { get; set; } = "default";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(Region);
}

public sealed class TencentTranslatorConfig
{
    public string SecretId { get; set; } = string.Empty;
    public string SecretKey { get; set; } = string.Empty;
    public string Region { get; set; } = "ap-beijing";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(SecretId) && !string.IsNullOrWhiteSpace(SecretKey);
}

public sealed class LlmProviderConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "DeepSeek";
    public string BaseUrl { get; set; } = "https://api.deepseek.com/v1";
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "deepseek-chat";
    /// <summary>"academic" | "natural" | "custom"</summary>
    public string PromptPreset { get; set; } = "academic";
    public string CustomPrompt { get; set; } = string.Empty;
    public double Temperature { get; set; } = 0.2;
}

public sealed class GlossaryEntry
{
    public string Source { get; set; } = string.Empty;
    public string Target { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
}

public sealed class TerminologyAiConfig
{
    /// <summary>"custom" | "provider"</summary>
    public string Mode { get; set; } = "custom";
    public string ProviderId { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://api.deepseek.com/v1";
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "deepseek-chat";

    public bool IsCustomConfigured =>
        !string.IsNullOrWhiteSpace(BaseUrl)
        && !string.IsNullOrWhiteSpace(Model)
        && (!string.IsNullOrWhiteSpace(ApiKey) || Translation.OpenAiCompatibleEngine.IsLocalUrl(BaseUrl));
}

public sealed class AppSettings
{
    /// <summary>"panel" | "mini"</summary>
    public string WindowMode { get; set; } = "panel";
    public bool AlwaysOnTop { get; set; } = true;
    /// <summary>"none" | "right" | "left"</summary>
    public string DockSide { get; set; } = "right";

    public bool AutoSelectEnabled { get; set; } = true;
    public bool ClipboardWatchEnabled { get; set; } = true;
    public bool PdfCleanEnabled { get; set; } = true;
    public bool PrivacyLockEnabled { get; set; } = false;
    public bool SourceCollapsed { get; set; } = false;
    public bool MinimizeToTrayOnClose { get; set; } = true;

    public int FontSize { get; set; } = 15;
    /// <summary>Custom Chinese/CJK body font (empty = native system default).</summary>
    public string ChineseFontFamily { get; set; } = string.Empty;
    /// <summary>Custom English/Latin body font (empty = native system default).</summary>
    public string EnglishFontFamily { get; set; } = string.Empty;
    /// <summary>Legacy single-font field migrated to ChineseFontFamily if present.</summary>
    public string FontFamily { get; set; } = string.Empty;
    /// <summary>"dark" | "light"</summary>
    public string Theme { get; set; } = "dark";
    public string SourceLanguage { get; set; } = "auto";
    public string TargetLanguage { get; set; } = "auto";
    public string ActiveEngineId { get; set; } = "bilibili";

    /// <summary>"azure" | "melo" | "system"</summary>
    public string TtsEngine { get; set; } = "melo";
    /// <summary>Optional custom directory for local MeloTTS (sherpa-onnx vits-melo-tts-zh_en) model files.</summary>
    public string TtsModelPath { get; set; } = string.Empty;
    /// <summary>TTS playback speed multiplier (0.7 to 1.5).</summary>
    public double TtsSpeed { get; set; } = 1.0;
    /// <summary>Skip paired parenthetical/bracketed content ((), （）, [], 【】) during TTS playback.</summary>
    public bool TtsSkipBrackets { get; set; } = true;
    /// <summary>Automatically speak translated text once each translation completes.</summary>
    public bool AutoSpeakEnabled { get; set; } = false;
    /// <summary>Global hotkey to play/stop reading the current translation (e.g. "Alt+S", empty to disable).</summary>
    public string SpeakHotkey { get; set; } = "Alt+S";

    /// <summary>Enable dynamic terminology intervention during translation.</summary>
    public bool GlossaryEnabled { get; set; } = true;
    /// <summary>"general" | "hvac" | "thermal" | "custom"</summary>
    public string TranslationDomain { get; set; } = "general";
    public string CustomDomainDescription { get; set; } = string.Empty;
    public List<GlossaryEntry> Glossary { get; set; } = [];
    public TerminologyAiConfig TerminologyAi { get; set; } = new();

    public WindowBounds PanelBounds { get; set; } = new() { Width = 420, Height = 640 };
    public WindowBounds MiniBounds { get; set; } = new() { Width = 560, Height = 124 };

    public AzureTranslatorConfig Azure { get; set; } = new();
    public AzureSpeechConfig AzureSpeech { get; set; } = new();
    public TencentTranslatorConfig Tencent { get; set; } = new();
    public List<LlmProviderConfig> LlmProviders { get; set; } = [];

    public static AppSettings CreateDefault() => new();
}

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    public string FilePath { get; }

    public SettingsStore(string? filePath = null)
    {
        if (!string.IsNullOrWhiteSpace(filePath))
        {
            FilePath = filePath;
        }
        else
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            FilePath = Path.Combine(appData, "Noctis", "settings.json");
        }
    }

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return AppSettings.CreateDefault();

            string json = File.ReadAllText(FilePath);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            var sanitized = Sanitize(loaded ?? AppSettings.CreateDefault());
            UnprotectSecretsInPlace(sanitized);
            return Sanitize(sanitized);
        }
        catch
        {
            return AppSettings.CreateDefault();
        }
    }

    public void Save(AppSettings settings)
    {
        string? dir = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        // Clone via serialization before encrypting secrets so in-memory AppSettings keeps usable keys
        var sanitized = Sanitize(settings);
        string plainJson = JsonSerializer.Serialize(sanitized, JsonOptions);
        var diskCopy = JsonSerializer.Deserialize<AppSettings>(plainJson, JsonOptions) ?? AppSettings.CreateDefault();
        ProtectSecretsInPlace(diskCopy);

        string encryptedJson = JsonSerializer.Serialize(diskCopy, JsonOptions);
        string tempPath = FilePath + ".tmp";
        File.WriteAllText(tempPath, encryptedJson);
        File.Move(tempPath, FilePath, overwrite: true);
    }

    private static void ProtectSecretsInPlace(AppSettings s)
    {
        if (s.Azure is not null && !string.IsNullOrWhiteSpace(s.Azure.ApiKey))
            s.Azure.ApiKey = SecretProtector.Protect(s.Azure.ApiKey);

        if (s.AzureSpeech is not null && !string.IsNullOrWhiteSpace(s.AzureSpeech.ApiKey))
            s.AzureSpeech.ApiKey = SecretProtector.Protect(s.AzureSpeech.ApiKey);

        if (s.Tencent is not null && !string.IsNullOrWhiteSpace(s.Tencent.SecretKey))
            s.Tencent.SecretKey = SecretProtector.Protect(s.Tencent.SecretKey);

        if (s.TerminologyAi is not null && !string.IsNullOrWhiteSpace(s.TerminologyAi.ApiKey))
            s.TerminologyAi.ApiKey = SecretProtector.Protect(s.TerminologyAi.ApiKey);

        if (s.LlmProviders is not null)
        {
            foreach (var p in s.LlmProviders)
            {
                if (!string.IsNullOrWhiteSpace(p.ApiKey))
                    p.ApiKey = SecretProtector.Protect(p.ApiKey);
            }
        }
    }

    private static void UnprotectSecretsInPlace(AppSettings s)
    {
        if (s.Azure is not null && !string.IsNullOrWhiteSpace(s.Azure.ApiKey))
            s.Azure.ApiKey = SecretProtector.Unprotect(s.Azure.ApiKey);

        if (s.AzureSpeech is not null && !string.IsNullOrWhiteSpace(s.AzureSpeech.ApiKey))
            s.AzureSpeech.ApiKey = SecretProtector.Unprotect(s.AzureSpeech.ApiKey);

        if (s.Tencent is not null && !string.IsNullOrWhiteSpace(s.Tencent.SecretKey))
            s.Tencent.SecretKey = SecretProtector.Unprotect(s.Tencent.SecretKey);

        if (s.TerminologyAi is not null && !string.IsNullOrWhiteSpace(s.TerminologyAi.ApiKey))
            s.TerminologyAi.ApiKey = SecretProtector.Unprotect(s.TerminologyAi.ApiKey);

        if (s.LlmProviders is not null)
        {
            foreach (var p in s.LlmProviders)
            {
                if (!string.IsNullOrWhiteSpace(p.ApiKey))
                    p.ApiKey = SecretProtector.Unprotect(p.ApiKey);
            }
        }
    }

    private static AppSettings Sanitize(AppSettings s)
    {
        s.FontSize = Math.Clamp(s.FontSize, 12, 24);
        s.ChineseFontFamily ??= string.Empty;
        s.EnglishFontFamily ??= string.Empty;
        s.FontFamily ??= string.Empty;
        // One-time migration from earlier single FontFamily setting
        if (string.IsNullOrWhiteSpace(s.ChineseFontFamily) && !string.IsNullOrWhiteSpace(s.FontFamily))
        {
            s.ChineseFontFamily = s.FontFamily;
            s.FontFamily = string.Empty;
        }
        s.Theme = s.Theme is "dark" or "light" ? s.Theme : "dark";
        s.WindowMode = s.WindowMode is "panel" or "mini" ? s.WindowMode : "panel";
        s.DockSide = s.DockSide is "none" or "right" or "left" ? s.DockSide : "none";
        s.TtsEngine = s.TtsEngine is "azure" or "melo" or "system" ? s.TtsEngine : "melo";
        s.TtsModelPath = (s.TtsModelPath ?? string.Empty).Trim();
        s.TtsSpeed = double.IsFinite(s.TtsSpeed) ? Math.Clamp(Math.Round(s.TtsSpeed, 2), 0.7, 1.5) : 1.0;
        s.SpeakHotkey = s.SpeakHotkey is null
            ? "Alt+S"
            : HotkeySpec.NormalizeOrDefault(s.SpeakHotkey, "Alt+S");
        s.PanelBounds ??= new WindowBounds { Width = 420, Height = 640 };
        s.MiniBounds ??= new WindowBounds { Width = 560, Height = 124 };
        SanitizeBounds(s.PanelBounds, 420, 640);
        SanitizeBounds(s.MiniBounds, 560, 124);
        s.Azure ??= new AzureTranslatorConfig();
        s.Azure.ApiKey ??= string.Empty;
        s.Azure.Region = string.IsNullOrWhiteSpace(s.Azure.Region) ? "global" : s.Azure.Region.Trim();
        s.AzureSpeech ??= new AzureSpeechConfig();
        s.AzureSpeech.ApiKey ??= string.Empty;
        s.AzureSpeech.Region = string.IsNullOrWhiteSpace(s.AzureSpeech.Region) ? "eastasia" : s.AzureSpeech.Region.Trim();
        s.AzureSpeech.Voice = string.IsNullOrWhiteSpace(s.AzureSpeech.Voice) ? "zh-CN-XiaoxiaoMultilingualNeural" : s.AzureSpeech.Voice.Trim();
        s.AzureSpeech.Style = string.IsNullOrWhiteSpace(s.AzureSpeech.Style) ? "default" : s.AzureSpeech.Style.Trim();
        s.Tencent ??= new TencentTranslatorConfig();
        s.Tencent.SecretId ??= string.Empty;
        s.Tencent.SecretKey ??= string.Empty;
        s.Tencent.Region = string.IsNullOrWhiteSpace(s.Tencent.Region) ? "ap-beijing" : s.Tencent.Region.Trim();
        s.LlmProviders ??= [];
        s.TranslationDomain = s.TranslationDomain is "general" or "hvac" or "thermal" or "custom"
            ? s.TranslationDomain
            : "general";
        s.CustomDomainDescription = (s.CustomDomainDescription ?? string.Empty).Trim();
        s.Glossary ??= [];
        s.Glossary = s.Glossary
            .Where(g => g is not null && !string.IsNullOrWhiteSpace(g.Source) && !string.IsNullOrWhiteSpace(g.Target))
            .Select(g => new GlossaryEntry
            {
                Source = g.Source.Trim(),
                Target = g.Target.Trim(),
                Note = (g.Note ?? string.Empty).Trim(),
                Enabled = g.Enabled
            })
            .ToList();
        s.TerminologyAi ??= new TerminologyAiConfig();
        s.TerminologyAi.Mode = s.TerminologyAi.Mode is "provider" or "custom" ? s.TerminologyAi.Mode : "custom";
        s.TerminologyAi.ProviderId = (s.TerminologyAi.ProviderId ?? string.Empty).Trim();
        s.TerminologyAi.BaseUrl = string.IsNullOrWhiteSpace(s.TerminologyAi.BaseUrl)
            ? "https://api.deepseek.com/v1"
            : s.TerminologyAi.BaseUrl.Trim();
        s.TerminologyAi.ApiKey ??= string.Empty;
        s.TerminologyAi.Model = string.IsNullOrWhiteSpace(s.TerminologyAi.Model)
            ? "deepseek-chat"
            : s.TerminologyAi.Model.Trim();

        string fallbackEngine = s.Azure.IsConfigured ? "azure"
            : s.Tencent.IsConfigured ? "tencent"
            : "bilibili";

        if (string.IsNullOrWhiteSpace(s.ActiveEngineId))
            s.ActiveEngineId = fallbackEngine;

        bool engineValid = s.ActiveEngineId is "bilibili" or "bing" or "google"
            || (s.ActiveEngineId == "azure" && s.Azure.IsConfigured)
            || (s.ActiveEngineId == "tencent" && s.Tencent.IsConfigured)
            || s.LlmProviders.Any(p => string.Equals(p.Id, s.ActiveEngineId, StringComparison.Ordinal));
        if (!engineValid)
            s.ActiveEngineId = fallbackEngine;

        return s;
    }

    private static void SanitizeBounds(WindowBounds b, double defaultW, double defaultH)
    {
        if (b.Left.HasValue && !double.IsFinite(b.Left.Value)) b.Left = null;
        if (b.Top.HasValue && !double.IsFinite(b.Top.Value)) b.Top = null;
        if (!double.IsFinite(b.Width) || b.Width <= 0) b.Width = defaultW;
        if (!double.IsFinite(b.Height) || b.Height <= 0) b.Height = defaultH;
    }
}
