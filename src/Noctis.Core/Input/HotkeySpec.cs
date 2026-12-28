namespace Noctis.Core.Input;

public readonly record struct HotkeySpec(
    uint Modifiers,
    uint VirtualKey,
    string CanonicalText,
    string[] DisplayTokens)
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;

    private static readonly Dictionary<string, (uint Vk, string Label)> NamedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Space"] = (0x20, "Space"),
        ["Spacebar"] = (0x20, "Space"),
        ["Enter"] = (0x0D, "Enter"),
        ["Return"] = (0x0D, "Enter"),
        ["Tab"] = (0x09, "Tab"),
        ["Backspace"] = (0x08, "Backspace"),
        ["Insert"] = (0x2D, "Insert"),
        ["Delete"] = (0x2E, "Delete"),
        ["Home"] = (0x24, "Home"),
        ["End"] = (0x23, "End"),
        ["PageUp"] = (0x21, "PageUp"),
        ["PageDown"] = (0x22, "PageDown"),
        ["Up"] = (0x26, "Up"),
        ["ArrowUp"] = (0x26, "Up"),
        ["Down"] = (0x28, "Down"),
        ["ArrowDown"] = (0x28, "Down"),
        ["Left"] = (0x25, "Left"),
        ["ArrowLeft"] = (0x25, "Left"),
        ["Right"] = (0x27, "Right"),
        ["ArrowRight"] = (0x27, "Right"),
        ["`"] = (0xC0, "`"),
        ["Backquote"] = (0xC0, "`"),
        ["-"] = (0xBD, "-"),
        ["Minus"] = (0xBD, "-"),
        ["="] = (0xBB, "="),
        ["Equal"] = (0xBB, "="),
        ["["] = (0xDB, "["),
        ["BracketLeft"] = (0xDB, "["),
        ["]"] = (0xDD, "]"),
        ["BracketRight"] = (0xDD, "]"),
        ["\\"] = (0xDC, "\\"),
        ["Backslash"] = (0xDC, "\\"),
        [";"] = (0xBA, ";"),
        ["Semicolon"] = (0xBA, ";"),
        ["'"] = (0xDE, "'"),
        ["Quote"] = (0xDE, "'"),
        [","] = (0xBC, ","),
        ["Comma"] = (0xBC, ","),
        ["."] = (0xBE, "."),
        ["Period"] = (0xBE, "."),
        ["/"] = (0xBF, "/"),
        ["Slash"] = (0xBF, "/")
    };

    public static bool TryParse(string? raw, out HotkeySpec spec, out string error)
    {
        spec = default;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(raw))
        {
            error = "快捷键为空";
            return false;
        }

        string[] parts = raw.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            error = "快捷键格式无效";
            return false;
        }

        uint mods = 0;
        uint vk = 0;
        string keyLabel = string.Empty;

        foreach (string part in parts)
        {
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)
                || part.Equals("Control", StringComparison.OrdinalIgnoreCase))
            {
                mods |= ModControl;
                continue;
            }

            if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase))
            {
                mods |= ModAlt;
                continue;
            }

            if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase))
            {
                mods |= ModShift;
                continue;
            }

            if (part.Equals("Win", StringComparison.OrdinalIgnoreCase)
                || part.Equals("Meta", StringComparison.OrdinalIgnoreCase))
            {
                mods |= ModWin;
                continue;
            }

            if (vk != 0)
            {
                error = "快捷键只能包含一个主键";
                return false;
            }

            if (!TryParseKeyToken(part, out vk, out keyLabel))
            {
                error = $"不支持的按键：{part}";
                return false;
            }
        }

        if (vk == 0)
        {
            error = "请按下字母、数字或功能键";
            return false;
        }

        bool isFunctionKey = vk is >= 0x70 and <= 0x7B; // F1 - F12
        if (mods == 0 && !isFunctionKey)
        {
            error = "全局快捷键需搭配 Alt / Ctrl / Shift，或直接设为 F1–F12";
            return false;
        }

        var tokens = new List<string>(5);
        if ((mods & ModControl) != 0) tokens.Add("Ctrl");
        if ((mods & ModAlt) != 0) tokens.Add("Alt");
        if ((mods & ModShift) != 0) tokens.Add("Shift");
        if ((mods & ModWin) != 0) tokens.Add("Win");
        tokens.Add(keyLabel);

        spec = new HotkeySpec(mods, vk, string.Join("+", tokens), tokens.ToArray());
        return true;
    }

    public static string NormalizeOrDefault(string? raw, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        return TryParse(raw, out var spec, out _) ? spec.CanonicalText : fallback;
    }

    private static bool TryParseKeyToken(string token, out uint vk, out string label)
    {
        vk = 0;
        label = string.Empty;

        if (token.Length == 1)
        {
            char c = char.ToUpperInvariant(token[0]);
            if (c is >= 'A' and <= 'Z')
            {
                vk = c;
                label = c.ToString();
                return true;
            }
            if (c is >= '0' and <= '9')
            {
                vk = c;
                label = c.ToString();
                return true;
            }
        }

        if (token.StartsWith("Key", StringComparison.OrdinalIgnoreCase) && token.Length == 4)
        {
            char c = char.ToUpperInvariant(token[3]);
            if (c is >= 'A' and <= 'Z')
            {
                vk = c;
                label = c.ToString();
                return true;
            }
        }

        if (token.StartsWith("Digit", StringComparison.OrdinalIgnoreCase) && token.Length == 6)
        {
            char c = token[5];
            if (c is >= '0' and <= '9')
            {
                vk = c;
                label = c.ToString();
                return true;
            }
        }

        if ((token[0] is 'F' or 'f') && int.TryParse(token[1..], out int fNum) && fNum is >= 1 and <= 12)
        {
            vk = (uint)(0x70 + (fNum - 1));
            label = $"F{fNum}";
            return true;
        }

        if (NamedKeys.TryGetValue(token, out var named))
        {
            vk = named.Vk;
            label = named.Label;
            return true;
        }

        return false;
    }
}
