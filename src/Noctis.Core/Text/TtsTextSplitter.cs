using System.Text;
using System.Text.RegularExpressions;

namespace Noctis.Core.Text;

public sealed record TtsChunk(string SpeakText, int Start, int Length);

/// <summary>
/// Prepares academic/general text for smooth sentence-by-sentence offline/online TTS synthesis,
/// preserving exact character offsets (Start, Length) in the original displayed text for
/// synchronized sentence highlighting and smooth auto-scrolling.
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

    [GeneratedRegex(@"\([^()]*\)")]
    private static partial Regex AsciiParenRegex();

    [GeneratedRegex(@"（[^（）]*）")]
    private static partial Regex FullwidthParenRegex();

    [GeneratedRegex(@"\[[^\[\]]*\]")]
    private static partial Regex AsciiSquareBracketRegex();

    [GeneratedRegex(@"【[^【】]*】")]
    private static partial Regex FullwidthSquareBracketRegex();

    [GeneratedRegex(@"\s+([，。！？；：、,.!?;:])")]
    private static partial Regex SpaceBeforePunctRegex();

    [GeneratedRegex(@"(?<=[\u4E00-\u9FFF])[ \t]+(?=[\u4E00-\u9FFF])")]
    private static partial Regex SpaceBetweenCjkRegex();

    [GeneratedRegex(@"^[\s\p{P}\p{S}]+$")]
    private static partial Regex PunctOnlyRegex();

    [GeneratedRegex(@"(?<=[。！？；!?])|(?<=\.)(?=\s|$)")]
    private static partial Regex SentenceBoundaryRegex();

    [GeneratedRegex(@"(?<=[，,、;：:])")]
    private static partial Regex ClauseBoundaryRegex();

    public static string Sanitize(string? text, bool skipBrackets = false)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        string cleaned = text
            .Replace("\r\n", "\n")
            .Replace('\r', '\n');

        if (skipBrackets)
            cleaned = StripPairedBrackets(cleaned);

        cleaned = UrlRegex().Replace(cleaned, " ");
        cleaned = MarkdownNoiseRegex().Replace(cleaned, string.Empty);
        cleaned = MultiSpaceRegex().Replace(cleaned, " ");
        cleaned = SpaceBetweenCjkRegex().Replace(cleaned, string.Empty);
        cleaned = SpaceBeforePunctRegex().Replace(cleaned, "$1");
        cleaned = cleaned.Trim();

        return PunctOnlyRegex().IsMatch(cleaned) ? string.Empty : cleaned;
    }

    /// <summary>
    /// Iteratively removes innermost paired (), （）, [], and 【】 spans (supporting nesting)
    /// while leaving any unclosed stray bracket harmlessly intact.
    /// </summary>
    public static string StripPairedBrackets(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        string current = text;
        for (int pass = 0; pass < 6; pass++)
        {
            string next = AsciiParenRegex().Replace(current, string.Empty);
            next = FullwidthParenRegex().Replace(next, string.Empty);
            next = AsciiSquareBracketRegex().Replace(next, string.Empty);
            next = FullwidthSquareBracketRegex().Replace(next, string.Empty);
            if (next.Length == current.Length)
                break;
            current = next;
        }
        return current;
    }

    public static IReadOnlyList<string> Split(string? text, bool skipBrackets = false)
    {
        return SplitWithSpans(text, skipBrackets).Select(c => c.SpeakText).ToList();
    }

    public static IReadOnlyList<TtsChunk> SplitWithSpans(string? originalText, bool skipBrackets = false)
    {
        if (string.IsNullOrWhiteSpace(originalText))
            return [];

        var rawSpans = new List<(int Start, int End, int ParaIndex)>();
        int paraIndex = 0;
        int pos = 0;
        int len = originalText.Length;

        while (pos < len)
        {
            int nl = originalText.IndexOf('\n', pos);
            int paraEnd = nl >= 0 ? nl : len;

            int trimStart = pos;
            int trimEnd = paraEnd;
            while (trimStart < trimEnd && char.IsWhiteSpace(originalText[trimStart])) trimStart++;
            while (trimEnd > trimStart && char.IsWhiteSpace(originalText[trimEnd - 1])) trimEnd--;

            if (trimEnd > trimStart)
            {
                SplitParagraphIntoSpans(originalText, trimStart, trimEnd, paraIndex, rawSpans);
                paraIndex++;
            }

            pos = nl >= 0 ? nl + 1 : len;
        }

        // Merge tiny adjacent fragments within the same paragraph for natural prosody
        var merged = new List<(int Start, int End, int ParaIndex)>(rawSpans.Count);
        foreach (var span in rawSpans)
        {
            if (merged.Count > 0)
            {
                var prev = merged[^1];
                int prevLen = prev.End - prev.Start;
                int combinedLen = span.End - prev.Start;
                if (prev.ParaIndex == span.ParaIndex && prevLen < MinMergedChunkChars && combinedLen <= MaxChunkChars)
                {
                    merged[^1] = (prev.Start, span.End, prev.ParaIndex);
                    continue;
                }
            }
            merged.Add(span);
        }

        var chunks = new List<TtsChunk>(merged.Count);
        foreach (var span in merged)
        {
            int spanLen = span.End - span.Start;
            if (spanLen <= 0) continue;

            string rawSlice = originalText.Substring(span.Start, spanLen);
            string speak = Sanitize(rawSlice, skipBrackets);
            if (!string.IsNullOrEmpty(speak))
                chunks.Add(new TtsChunk(speak, span.Start, spanLen));
        }

        return chunks;
    }

    private static void SplitParagraphIntoSpans(
        string text,
        int paraStart,
        int paraEnd,
        int paraIndex,
        List<(int Start, int End, int ParaIndex)> output)
    {
        string para = text.Substring(paraStart, paraEnd - paraStart);
        var boundaries = new List<int> { 0 };
        foreach (Match m in SentenceBoundaryRegex().Matches(para))
        {
            if (m.Index > 0 && m.Index < para.Length && boundaries[^1] != m.Index)
                boundaries.Add(m.Index);
        }
        boundaries.Add(para.Length);

        for (int i = 0; i < boundaries.Count - 1; i++)
        {
            int s = paraStart + boundaries[i];
            int e = paraStart + boundaries[i + 1];
            TrimSpan(text, ref s, ref e);
            if (e <= s) continue;

            if (e - s <= MaxChunkChars)
            {
                output.Add((s, e, paraIndex));
            }
            else
            {
                SplitLongSentenceSpan(text, s, e, paraIndex, output);
            }
        }
    }

    private static void SplitLongSentenceSpan(
        string text,
        int sentStart,
        int sentEnd,
        int paraIndex,
        List<(int Start, int End, int ParaIndex)> output)
    {
        string sentence = text.Substring(sentStart, sentEnd - sentStart);
        var cuts = new List<int> { 0 };
        foreach (Match m in ClauseBoundaryRegex().Matches(sentence))
        {
            if (m.Index > 0 && m.Index < sentence.Length && cuts[^1] != m.Index)
                cuts.Add(m.Index);
        }
        cuts.Add(sentence.Length);

        int groupStart = -1;
        int groupEnd = -1;

        for (int i = 0; i < cuts.Count - 1; i++)
        {
            int cStart = sentStart + cuts[i];
            int cEnd = sentStart + cuts[i + 1];
            TrimSpan(text, ref cStart, ref cEnd);
            if (cEnd <= cStart) continue;

            if (groupStart >= 0 && cEnd - groupStart > MaxChunkChars)
            {
                output.Add((groupStart, groupEnd, paraIndex));
                groupStart = -1;
                groupEnd = -1;
            }

            if (cEnd - cStart <= MaxChunkChars)
            {
                if (groupStart < 0) groupStart = cStart;
                groupEnd = cEnd;
            }
            else
            {
                if (groupStart >= 0)
                {
                    output.Add((groupStart, groupEnd, paraIndex));
                    groupStart = -1;
                    groupEnd = -1;
                }
                HardWrapSpan(text, cStart, cEnd, paraIndex, output);
            }
        }

        if (groupStart >= 0)
            output.Add((groupStart, groupEnd, paraIndex));
    }

    private static void HardWrapSpan(
        string text,
        int start,
        int end,
        int paraIndex,
        List<(int Start, int End, int ParaIndex)> output)
    {
        int cur = start;
        while (cur < end)
        {
            int segEnd = Math.Min(cur + MaxChunkChars, end);
            if (segEnd < end)
            {
                int searchWindow = Math.Min(segEnd - cur, 40);
                int spaceIdx = text.LastIndexOf(' ', segEnd - 1, searchWindow);
                if (spaceIdx > cur + 20)
                    segEnd = spaceIdx;
            }

            int s = cur;
            int e = segEnd;
            TrimSpan(text, ref s, ref e);
            if (e > s)
                output.Add((s, e, paraIndex));

            cur = segEnd;
            while (cur < end && char.IsWhiteSpace(text[cur]))
                cur++;
        }
    }

    private static void TrimSpan(string text, ref int start, ref int end)
    {
        while (start < end && char.IsWhiteSpace(text[start])) start++;
        while (end > start && char.IsWhiteSpace(text[end - 1])) end--;
    }
}
