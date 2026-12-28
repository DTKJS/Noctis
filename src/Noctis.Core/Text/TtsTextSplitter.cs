using System.Text;
using System.Text.RegularExpressions;

namespace Noctis.Core.Text;

/// <summary>
/// Prepares academic/general text for smooth sentence-by-sentence offline TTS synthesis.
/// Keeps mixed Chinese + English text natural while breaking long paragraphs into fast-starting chunks.
/// </summary>
public static partial class TtsTextSplitter
{
    private const int MinMergedChunkChars = 14;
    private const int MaxChunkChars = 140;

    [GeneratedRegex(@"https?://\S+", RegexOptions.IgnoreCase)]
    private static partial Regex UrlRegex();

    [GeneratedRegex(@"[`*_#]+")]
    private static partial Regex MarkdownNoiseRegex();

    [GeneratedRegex(@"[ \t]+")]
    private static partial Regex MultiSpaceRegex();

    [GeneratedRegex(@"(?<=[。！？；!?])|(?<=\.)(?=\s|$)")]
    private static partial Regex SentenceBoundaryRegex();

    [GeneratedRegex(@"(?<=[，,、;：:])")]
    private static partial Regex ClauseBoundaryRegex();

    public static string Sanitize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        string cleaned = text
            .Replace("\r\n", "\n")
            .Replace('\r', '\n');

        cleaned = UrlRegex().Replace(cleaned, " ");
        cleaned = MarkdownNoiseRegex().Replace(cleaned, string.Empty);
        cleaned = MultiSpaceRegex().Replace(cleaned, " ");
        return cleaned.Trim();
    }

    public static IReadOnlyList<string> Split(string? text)
    {
        string cleaned = Sanitize(text);
        if (string.IsNullOrEmpty(cleaned))
            return [];

        var rawUnits = new List<string>();
        foreach (string rawPara in cleaned.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (string.IsNullOrWhiteSpace(rawPara))
                continue;

            foreach (string sent in SentenceBoundaryRegex().Split(rawPara))
            {
                string trimmed = sent.Trim();
                if (string.IsNullOrEmpty(trimmed))
                    continue;

                if (trimmed.Length <= MaxChunkChars)
                {
                    rawUnits.Add(trimmed);
                }
                else
                {
                    SplitLongSentence(trimmed, rawUnits);
                }
            }
        }

        // Merge tiny fragments (e.g. "Fig. 1." or "注：") with the following sentence for smoother prosody
        var merged = new List<string>(rawUnits.Count);
        var buffer = new StringBuilder();
        foreach (string unit in rawUnits)
        {
            if (buffer.Length == 0)
            {
                buffer.Append(unit);
            }
            else if (buffer.Length < MinMergedChunkChars && buffer.Length + unit.Length + 1 <= MaxChunkChars)
            {
                if (NeedsSpaceBetween(buffer[^1], unit[0]))
                    buffer.Append(' ');
                buffer.Append(unit);
            }
            else
            {
                merged.Add(buffer.ToString());
                buffer.Clear();
                buffer.Append(unit);
            }
        }

        if (buffer.Length > 0)
            merged.Add(buffer.ToString());

        return merged;
    }

    private static void SplitLongSentence(string sentence, List<string> output)
    {
        var clauses = ClauseBoundaryRegex().Split(sentence);
        var current = new StringBuilder();

        foreach (string rawClause in clauses)
        {
            string clause = rawClause.Trim();
            if (string.IsNullOrEmpty(clause))
                continue;

            if (current.Length > 0 && current.Length + clause.Length + 1 > MaxChunkChars)
            {
                output.Add(current.ToString());
                current.Clear();
            }

            if (clause.Length <= MaxChunkChars)
            {
                if (current.Length > 0 && NeedsSpaceBetween(current[^1], clause[0]))
                    current.Append(' ');
                current.Append(clause);
            }
            else
            {
                if (current.Length > 0)
                {
                    output.Add(current.ToString());
                    current.Clear();
                }

                HardWrap(clause, output);
            }
        }

        if (current.Length > 0)
            output.Add(current.ToString());
    }

    private static void HardWrap(string text, List<string> output)
    {
        int start = 0;
        while (start < text.Length)
        {
            int len = Math.Min(MaxChunkChars, text.Length - start);
            if (start + len < text.Length)
            {
                int spaceIdx = text.LastIndexOf(' ', start + len - 1, Math.Min(len, 40));
                if (spaceIdx > start + 20)
                    len = spaceIdx - start;
            }

            string piece = text.Substring(start, len).Trim();
            if (!string.IsNullOrEmpty(piece))
                output.Add(piece);
            start += len;
            while (start < text.Length && text[start] == ' ')
                start++;
        }
    }

    private static bool NeedsSpaceBetween(char prev, char next)
    {
        return char.IsAsciiLetterOrDigit(prev) && char.IsAsciiLetterOrDigit(next);
    }
}
