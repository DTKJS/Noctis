namespace Noctis.Core.Text;

public sealed record LanguageOption(
    string Code,
    string DisplayName,
    string BingCode,
    string GoogleCode,
    string PromptName);

public static class LanguageHelper
{
    public static readonly IReadOnlyList<LanguageOption> Languages =
    [
        new("auto", "自动", "", "auto", "Auto"),
        new("zh-Hans", "简体中文", "zh-Hans", "zh-CN", "Simplified Chinese"),
        new("en", "English", "en", "en", "English"),
        new("ja", "日本語", "ja", "ja", "Japanese"),
        new("ko", "한국어", "ko", "ko", "Korean"),
        new("fr", "Français", "fr", "fr", "French"),
        new("de", "Deutsch", "de", "de", "German"),
        new("es", "Español", "es", "es", "Spanish"),
        new("ru", "Русский", "ru", "ru", "Russian")
    ];

    public static LanguageOption Find(string code) =>
        Languages.FirstOrDefault(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase))
        ?? Languages[1]; // default zh-Hans

    /// <summary>
    /// Detects whether text is predominantly Chinese (CJK ideographs).
    /// </summary>
    public static bool IsPredominantlyChinese(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        int cjk = 0;
        int letters = 0;

        foreach (char c in text)
        {
            if (c >= '\u4E00' && c <= '\u9FFF')
            {
                cjk++;
                letters++;
            }
            else if (char.IsLetter(c))
            {
                letters++;
            }
        }

        if (letters == 0)
            return false;

        return (double)cjk / letters >= 0.30;
    }

    /// <summary>
    /// Resolves effective target language. When configured target is "auto",
    /// automatically flips between Simplified Chinese and English based on input text.
    /// </summary>
    public static string ResolveTargetLanguage(string text, string configuredSource, string configuredTarget)
    {
        if (!string.Equals(configuredTarget, "auto", StringComparison.OrdinalIgnoreCase))
            return configuredTarget;

        if (string.Equals(configuredSource, "zh-Hans", StringComparison.OrdinalIgnoreCase))
            return "en";

        if (string.Equals(configuredSource, "en", StringComparison.OrdinalIgnoreCase))
            return "zh-Hans";

        return IsPredominantlyChinese(text) ? "en" : "zh-Hans";
    }
}
