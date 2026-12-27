using System.Text;
using System.Text.RegularExpressions;

namespace Noctis.Core.Text;

public sealed record PdfCleanResult(
    string Text,
    bool WasModified,
    int FixedLineBreaks,
    int FixedHyphens,
    int FixedLigatures);

/// <summary>
/// Cleans raw text copied from academic PDFs:
/// - Expands common typographic ligatures (ﬁ, ﬂ, ﬀ, ﬃ, ﬄ)
/// - Removes soft hyphens and zero-width artifacts
/// - Rejoins line-end hyphenated English words (e.g. "algo-\nrithm" -> "algorithm")
/// - Unwraps hard line breaks within paragraphs while preserving paragraph & list boundaries
/// </summary>
public static partial class PdfTextCleaner
{
    private static readonly (string From, string To)[] Ligatures =
    [
        ("\uFB00", "ff"),
        ("\uFB01", "fi"),
        ("\uFB02", "fl"),
        ("\uFB03", "ffi"),
        ("\uFB04", "ffl"),
        ("\uFB05", "ft"),
        ("\uFB06", "st")
    ];

    public static PdfCleanResult Clean(string? input)
    {
        if (string.IsNullOrEmpty(input))
            return new PdfCleanResult(string.Empty, false, 0, 0, 0);

        string normalized = input.Replace("\r\n", "\n").Replace('\r', '\n');
        string text = normalized;

        int fixedLigatures = 0;
        foreach (var (from, to) in Ligatures)
        {
            if (text.Contains(from, StringComparison.Ordinal))
            {
                int count = CountOccurrences(text, from);
                fixedLigatures += count;
                text = text.Replace(from, to, StringComparison.Ordinal);
            }
        }

        // Strip soft hyphens and invisible zero-width artifacts, normalize NBSP.
        text = text
            .Replace("\u00AD", string.Empty, StringComparison.Ordinal)
            .Replace("\u200B", string.Empty, StringComparison.Ordinal)
            .Replace("\uFEFF", string.Empty, StringComparison.Ordinal)
            .Replace('\u00A0', ' ');

        // Split into true paragraph blocks on blank lines.
        string[] rawParagraphs = BlankLineRegex().Split(text);
        var cleanedParagraphs = new List<string>(rawParagraphs.Length);

        int fixedHyphens = 0;
        int fixedLineBreaks = 0;

        foreach (string rawPara in rawParagraphs)
        {
            string trimmedPara = rawPara.Trim();
            if (string.IsNullOrEmpty(trimmedPara))
                continue;

            // Keep explicit bullet / numbered list items on separate lines.
            string[] lines = trimmedPara.Split('\n');
            var paraBuilder = new StringBuilder(trimmedPara.Length);

            for (int i = 0; i < lines.Length; i++)
            {
                string line = CollapseSpacesRegex().Replace(lines[i].Trim(), " ");
                if (string.IsNullOrEmpty(line))
                    continue;

                if (paraBuilder.Length == 0)
                {
                    paraBuilder.Append(line);
                    continue;
                }

                // Preserve newline if the new line starts a list item or heading-like numbering.
                if (ListStartRegex().IsMatch(line))
                {
                    paraBuilder.Append('\n').Append(line);
                    continue;
                }

                // Check for English word split by a trailing hyphen at end of previous line.
                if (IsLineEndHyphenSplit(paraBuilder, line))
                {
                    paraBuilder.Length--; // drop trailing '-'
                    paraBuilder.Append(line);
                    fixedHyphens++;
                    fixedLineBreaks++;
                    continue;
                }

                // Unwrap hard line break inside the paragraph.
                char prevChar = paraBuilder[^1];
                char nextChar = line[0];
                if (IsCjk(prevChar) && IsCjk(nextChar))
                {
                    paraBuilder.Append(line);
                }
                else
                {
                    paraBuilder.Append(' ').Append(line);
                }
                fixedLineBreaks++;
            }

            if (paraBuilder.Length > 0)
                cleanedParagraphs.Add(paraBuilder.ToString());
        }

        string result = string.Join("\n\n", cleanedParagraphs).Trim();
        bool wasModified = !string.Equals(result, normalized.Trim(), StringComparison.Ordinal);

        return new PdfCleanResult(result, wasModified, fixedLineBreaks, fixedHyphens, fixedLigatures);
    }

    private static bool IsLineEndHyphenSplit(StringBuilder previous, string nextLine)
    {
        if (previous.Length < 3 || nextLine.Length == 0)
            return false;

        if (previous[^1] != '-')
            return false;

        // Require at least two ASCII letters before '-' and a lowercase ASCII letter after newline
        // to avoid breaking math expressions like "x-\ny" or list dashes.
        if (!char.IsAsciiLetter(previous[^2]) || !char.IsAsciiLetter(previous[^3]))
            return false;

        return char.IsAsciiLetterLower(nextLine[0]);
    }

    private static bool IsCjk(char c) =>
        (c >= '\u4E00' && c <= '\u9FFF') ||
        (c >= '\u3400' && c <= '\u4DBF') ||
        (c >= '\u3000' && c <= '\u303F') ||
        (c >= '\uFF00' && c <= '\uFFEF');

    private static int CountOccurrences(string source, string value)
    {
        int count = 0;
        int idx = 0;
        while ((idx = source.IndexOf(value, idx, StringComparison.Ordinal)) >= 0)
        {
            count++;
            idx += value.Length;
        }
        return count;
    }

    [GeneratedRegex(@"\n[ \t]*\n+")]
    private static partial Regex BlankLineRegex();

    [GeneratedRegex(@"[ \t]{2,}")]
    private static partial Regex CollapseSpacesRegex();

    [GeneratedRegex(@"^(?:[•▪◦●○]|[-*+]\s+|\d+[.)]\s+|\([a-zA-Z0-9]+\)\s+)")]
    private static partial Regex ListStartRegex();
}
