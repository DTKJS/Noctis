using System.Text;
using System.Text.RegularExpressions;
using Noctis.Core.Settings;
using Noctis.Core.Text;

namespace Noctis.Core.Terminology;

public sealed record MatchedGlossaryTerm(string Source, string Target, string Note);

public sealed record TranslationGlossaryContext(
    string DomainPrompt,
    IReadOnlyList<MatchedGlossaryTerm> MatchedTerms)
{
    public static readonly TranslationGlossaryContext Empty = new(string.Empty, []);
    public bool HasTerms => MatchedTerms.Count > 0;
}

/// <summary>
/// Matches domain glossary entries against source text (boundary-safe, longest-match-first),
/// builds LLM terminology prompts, annotates Azure Dynamic Dictionary markup, and provides
/// curated engineering / HVAC starter terminology packs.
/// </summary>
public static class GlossaryEngine
{
    private const int MaxMatchedTermsPerRequest = 24;

    public static string GetDomainPrompt(AppSettings settings)
    {
        return settings.TranslationDomain switch
        {
            "hvac" => "Subject domain: HVAC (Heating, Ventilation, and Air Conditioning), building environment, energy systems, refrigeration, indoor thermal comfort, and building physics. Always prefer authoritative Chinese GB/T 50155 and ASHRAE standard engineering terminology (e.g., building envelope -> 围护结构, chiller -> 冷水机组, psychrometric chart -> 焓湿图, plenum -> 静压箱, damper -> 风阀, coil -> 盘管, commissioning -> 调适).",
            "thermal" => "Subject domain: Thermal engineering, fluid mechanics, CFD, heat and mass transfer, energy conversion, and mechanical engineering. Always prefer authoritative Chinese academic engineering terminology.",
            "custom" when !string.IsNullOrWhiteSpace(settings.CustomDomainDescription) =>
                $"Subject domain: {settings.CustomDomainDescription.Trim()}. Always use authoritative, domain-standard academic terminology for this field.",
            _ => string.Empty
        };
    }

    public static TranslationGlossaryContext BuildContext(string sourceText, AppSettings settings, string targetLang)
    {
        string domainPrompt = GetDomainPrompt(settings);
        if (!settings.GlossaryEnabled || settings.Glossary.Count == 0 || string.IsNullOrWhiteSpace(sourceText))
            return new TranslationGlossaryContext(domainPrompt, []);

        bool targetIsEnglish = targetLang.StartsWith("en", StringComparison.OrdinalIgnoreCase);
        bool sourceIsChinese = LanguageHelper.IsPredominantlyChinese(sourceText);
        bool reverseDirection = sourceIsChinese && targetIsEnglish;

        var matched = MatchTerms(sourceText, settings.Glossary, reverseDirection);
        return new TranslationGlossaryContext(domainPrompt, matched);
    }

    public static IReadOnlyList<MatchedGlossaryTerm> MatchTerms(
        string sourceText,
        IEnumerable<GlossaryEntry> glossary,
        bool reverseZhToEn = false)
    {
        if (string.IsNullOrWhiteSpace(sourceText))
            return [];

        var candidates = glossary
            .Where(e => e is not null && e.Enabled && !string.IsNullOrWhiteSpace(e.Source) && !string.IsNullOrWhiteSpace(e.Target))
            .Select(e => reverseZhToEn
                ? new MatchedGlossaryTerm(e.Target.Trim(), e.Source.Trim(), e.Note.Trim())
                : new MatchedGlossaryTerm(e.Source.Trim(), e.Target.Trim(), e.Note.Trim()))
            .OrderByDescending(e => e.Source.Length)
            .ToList();

        var results = new List<MatchedGlossaryTerm>();
        var seenSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in candidates)
        {
            if (results.Count >= MaxMatchedTermsPerRequest)
                break;

            if (!seenSources.Add(item.Source))
                continue;

            if (ContainsWholeTerm(sourceText, item.Source))
                results.Add(item);
        }

        return results;
    }

    /// <summary>
    /// Wraps non-overlapping matched terms in Azure Translator's official Dynamic Dictionary markup:
    /// &lt;mstrans:dictionary translation="target"&gt;source&lt;/mstrans:dictionary&gt;.
    /// Works directly with textType=plain when explicit `from` language is supplied.
    /// </summary>
    public static string AnnotateForAzureDynamicDictionary(string text, IReadOnlyList<MatchedGlossaryTerm> matchedTerms)
    {
        if (string.IsNullOrEmpty(text) || matchedTerms.Count == 0)
            return text;

        var spans = new List<(int Start, int Length, string Target)>();
        var ordered = matchedTerms.OrderByDescending(t => t.Source.Length).ToList();

        foreach (var term in ordered)
        {
            string pattern = BuildBoundaryPattern(term.Source);
            foreach (Match m in Regex.Matches(text, pattern, RegexOptions.IgnoreCase))
            {
                if (!m.Success || m.Length == 0) continue;
                int start = m.Index;
                int end = start + m.Length;
                bool overlaps = spans.Any(s => start < s.Start + s.Length && end > s.Start);
                if (!overlaps)
                    spans.Add((start, m.Length, term.Target));
            }
        }

        if (spans.Count == 0)
            return text;

        spans.Sort((a, b) => a.Start.CompareTo(b.Start));
        var sb = new StringBuilder(text.Length + spans.Count * 48);
        int cursor = 0;

        foreach (var span in spans)
        {
            if (span.Start > cursor)
                sb.Append(text, cursor, span.Start - cursor);

            string original = text.Substring(span.Start, span.Length);
            string escapedTarget = EscapeXmlAttr(span.Target);
            sb.Append("<mstrans:dictionary translation=\"");
            sb.Append(escapedTarget);
            sb.Append("\">");
            sb.Append(original);
            sb.Append("</mstrans:dictionary>");
            cursor = span.Start + span.Length;
        }

        if (cursor < text.Length)
            sb.Append(text, cursor, text.Length - cursor);

        return sb.ToString();
    }

    public static string BuildLlmGlossaryInstruction(IReadOnlyList<MatchedGlossaryTerm> matchedTerms)
    {
        if (matchedTerms.Count == 0)
            return string.Empty;

        var sb = new StringBuilder();
        sb.AppendLine("\n\nStrict terminology glossary (you MUST use these exact domain translations when these terms appear, while keeping grammar natural):");
        foreach (var t in matchedTerms)
        {
            sb.Append("- ").Append(t.Source).Append(" => ").Append(t.Target);
            if (!string.IsNullOrWhiteSpace(t.Note))
                sb.Append(" (").Append(t.Note).Append(')');
            sb.AppendLine();
        }
        return sb.ToString().TrimEnd();
    }

    public static (List<GlossaryEntry> Merged, int AddedCount, int UpdatedCount) MergeEntries(
        IEnumerable<GlossaryEntry> existing,
        IEnumerable<GlossaryEntry> incoming,
        bool overwriteExisting = false)
    {
        var list = existing.Select(e => new GlossaryEntry
        {
            Source = e.Source.Trim(),
            Target = e.Target.Trim(),
            Note = e.Note.Trim(),
            Enabled = e.Enabled
        }).ToList();

        var indexBySource = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < list.Count; i++)
            indexBySource.TryAdd(list[i].Source, i);

        int added = 0;
        int updated = 0;

        foreach (var raw in incoming)
        {
            if (raw is null || string.IsNullOrWhiteSpace(raw.Source) || string.IsNullOrWhiteSpace(raw.Target))
                continue;

            string src = raw.Source.Trim();
            string tgt = raw.Target.Trim();
            string note = (raw.Note ?? string.Empty).Trim();

            if (indexBySource.TryGetValue(src, out int idx))
            {
                if (overwriteExisting && !string.Equals(list[idx].Target, tgt, StringComparison.Ordinal))
                {
                    list[idx].Target = tgt;
                    if (!string.IsNullOrEmpty(note))
                        list[idx].Note = note;
                    updated++;
                }
            }
            else
            {
                indexBySource[src] = list.Count;
                list.Add(new GlossaryEntry
                {
                    Source = src,
                    Target = tgt,
                    Note = note,
                    Enabled = true
                });
                added++;
            }
        }

        return (list, added, updated);
    }

    /// <summary>
    /// Parses bulk text lines such as "chiller = 冷水机组", "plenum -> 静压箱", or "damper,风阀,HVAC".
    /// </summary>
    public static List<GlossaryEntry> ParseBulkText(string? rawText)
    {
        var result = new List<GlossaryEntry>();
        if (string.IsNullOrWhiteSpace(rawText))
            return result;

        foreach (string rawLine in rawText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim().TrimStart('-', '*', '•', ' ');
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
                continue;

            string[] parts;
            if (line.Contains("=>"))
                parts = line.Split("=>", 3, StringSplitOptions.TrimEntries);
            else if (line.Contains("->"))
                parts = line.Split("->", 3, StringSplitOptions.TrimEntries);
            else if (line.Contains('='))
                parts = line.Split('=', 3, StringSplitOptions.TrimEntries);
            else if (line.Contains('\t'))
                parts = line.Split('\t', 3, StringSplitOptions.TrimEntries);
            else if (line.Contains(','))
                parts = line.Split(',', 3, StringSplitOptions.TrimEntries);
            else if (line.Contains('，'))
                parts = line.Split('，', 3, StringSplitOptions.TrimEntries);
            else
                continue;

            if (parts.Length >= 2 && !string.IsNullOrWhiteSpace(parts[0]) && !string.IsNullOrWhiteSpace(parts[1]))
            {
                result.Add(new GlossaryEntry
                {
                    Source = parts[0].Trim('"', '\''),
                    Target = parts[1].Trim('"', '\''),
                    Note = parts.Length >= 3 ? parts[2].Trim('"', '\'') : string.Empty,
                    Enabled = true
                });
            }
        }

        return result;
    }

    public static IReadOnlyList<GlossaryEntry> GetHvacStarterPack() => HvacStarterPack;

    private static bool ContainsWholeTerm(string text, string term)
    {
        if (term.Length == 0) return false;
        string pattern = BuildBoundaryPattern(term);
        return Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase);
    }

    private static string BuildBoundaryPattern(string term)
    {
        bool startsAsciiAlnum = char.IsAsciiLetterOrDigit(term[0]);
        bool endsAsciiAlnum = char.IsAsciiLetterOrDigit(term[^1]);
        string escaped = Regex.Escape(term);
        string prefix = startsAsciiAlnum ? "(?<![A-Za-z0-9])" : string.Empty;
        string suffix = endsAsciiAlnum ? "(?![A-Za-z0-9])" : string.Empty;
        return prefix + escaped + suffix;
    }

    private static string EscapeXmlAttr(string s)
    {
        return s.Replace("&", "&amp;")
            .Replace("\"", "&quot;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;");
    }

    private static readonly GlossaryEntry[] HvacStarterPack =
    [
        // 建筑围护与热环境
        new() { Source = "building envelope", Target = "围护结构", Note = "暖通/建筑物理" },
        new() { Source = "thermal bridge", Target = "热桥", Note = "建筑物理" },
        new() { Source = "thermal mass", Target = "热质", Note = "建筑物理" },
        new() { Source = "thermal comfort", Target = "热舒适", Note = "暖通" },
        new() { Source = "predicted mean vote", Target = "预测平均投票数 (PMV)", Note = "热舒适" },
        new() { Source = "draft", Target = "吹风感", Note = "热舒适" },
        new() { Source = "infiltration", Target = "空气渗透", Note = "暖通" },
        new() { Source = "exfiltration", Target = "空气外渗", Note = "暖通" },
        new() { Source = "air change per hour", Target = "换气次数 (ACH)", Note = "通风" },
        new() { Source = "solar heat gain coefficient", Target = "太阳得热系数 (SHGC)", Note = "建筑物理" },
        new() { Source = "U-value", Target = "传热系数 (U值)", Note = "建筑物理" },

        // 空气处理与末端系统
        new() { Source = "air handling unit", Target = "空气处理机组", Note = "暖通" },
        new() { Source = "AHU", Target = "空气处理机组 (AHU)", Note = "暖通" },
        new() { Source = "fan coil unit", Target = "风机盘管", Note = "暖通" },
        new() { Source = "FCU", Target = "风机盘管 (FCU)", Note = "暖通" },
        new() { Source = "variable air volume", Target = "变风量 (VAV)", Note = "暖通" },
        new() { Source = "constant air volume", Target = "定风量 (CAV)", Note = "暖通" },
        new() { Source = "variable refrigerant flow", Target = "变制冷剂流量多联机 (VRF)", Note = "暖通" },
        new() { Source = "dedicated outdoor air system", Target = "独立新风系统 (DOAS)", Note = "暖通" },
        new() { Source = "energy recovery ventilator", Target = "全热交换器", Note = "暖通" },
        new() { Source = "heat recovery", Target = "热回收", Note = "暖通" },
        new() { Source = "plenum", Target = "静压箱", Note = "风系统" },
        new() { Source = "damper", Target = "风阀", Note = "风系统" },
        new() { Source = "diffuser", Target = "散流器", Note = "风系统" },
        new() { Source = "ductwork", Target = "风管系统", Note = "风系统" },
        new() { Source = "cooling coil", Target = "表冷器", Note = "暖通" },
        new() { Source = "heating coil", Target = "加热盘管", Note = "暖通" },
        new() { Source = "coil", Target = "盘管", Note = "暖通" },
        new() { Source = "supply air", Target = "送风", Note = "风系统" },
        new() { Source = "return air", Target = "回风", Note = "风系统" },
        new() { Source = "exhaust air", Target = "排风", Note = "风系统" },
        new() { Source = "fresh air", Target = "新风", Note = "风系统" },
        new() { Source = "makeup air", Target = "补风", Note = "风系统" },
        new() { Source = "displacement ventilation", Target = "置换通风", Note = "通风" },
        new() { Source = "mixing ventilation", Target = "混合通风", Note = "通风" },
        new() { Source = "radiant floor", Target = "辐射地板", Note = "暖通" },

        // 冷热源、制冷与热泵
        new() { Source = "chiller", Target = "冷水机组", Note = "制冷" },
        new() { Source = "centrifugal chiller", Target = "离心式冷水机组", Note = "制冷" },
        new() { Source = "screw chiller", Target = "螺杆式冷水机组", Note = "制冷" },
        new() { Source = "absorption chiller", Target = "吸收式冷水机组", Note = "制冷" },
        new() { Source = "cooling tower", Target = "冷却塔", Note = "制冷" },
        new() { Source = "chilled water", Target = "冷冻水", Note = "水系统" },
        new() { Source = "condenser water", Target = "冷却水", Note = "水系统" },
        new() { Source = "ground-source heat pump", Target = "地源热泵", Note = "热泵" },
        new() { Source = "air-source heat pump", Target = "空气源热泵", Note = "热泵" },
        new() { Source = "heat pump", Target = "热泵", Note = "热泵" },
        new() { Source = "district heating", Target = "区域供热", Note = "暖通" },
        new() { Source = "district cooling", Target = "区域供冷", Note = "暖通" },
        new() { Source = "combined heat and power", Target = "热电联产 (CHP)", Note = "能源" },
        new() { Source = "thermal energy storage", Target = "蓄能（蓄热/蓄冷）", Note = "能源" },
        new() { Source = "phase change material", Target = "相变材料 (PCM)", Note = "传热" },
        new() { Source = "evaporator", Target = "蒸发器", Note = "制冷" },
        new() { Source = "condenser", Target = "冷凝器", Note = "制冷" },
        new() { Source = "expansion valve", Target = "膨胀阀", Note = "制冷" },
        new() { Source = "subcooling", Target = "过冷", Note = "制冷" },
        new() { Source = "superheating", Target = "过热", Note = "制冷" },
        new() { Source = "riser", Target = "立管", Note = "水系统" },
        new() { Source = "header", Target = "集分水器", Note = "水系统" },

        // 热力学、湿空气、性能指标与控制
        new() { Source = "psychrometric chart", Target = "焓湿图", Note = "暖通" },
        new() { Source = "sensible heat", Target = "显热", Note = "热力学" },
        new() { Source = "latent heat", Target = "潜热", Note = "热力学" },
        new() { Source = "enthalpy", Target = "焓", Note = "热力学" },
        new() { Source = "wet-bulb temperature", Target = "湿球温度", Note = "湿空气" },
        new() { Source = "dry-bulb temperature", Target = "干球温度", Note = "湿空气" },
        new() { Source = "dew point", Target = "露点温度", Note = "湿空气" },
        new() { Source = "cooling load", Target = "冷负荷", Note = "暖通" },
        new() { Source = "heating load", Target = "热负荷", Note = "暖通" },
        new() { Source = "part load ratio", Target = "部分负荷率 (PLR)", Note = "暖通" },
        new() { Source = "coefficient of performance", Target = "性能系数 (COP)", Note = "性能指标" },
        new() { Source = "integrated part load value", Target = "综合部分负荷性能系数 (IPLV)", Note = "性能指标" },
        new() { Source = "fouling", Target = "结垢", Note = "换热器" },
        new() { Source = "pinch point", Target = "夹点", Note = "热力学" },
        new() { Source = "buoyancy-driven", Target = "浮升力驱动", Note = "CFD/流体" },
        new() { Source = "commissioning", Target = "调适", Note = "暖通工程" },
        new() { Source = "fault detection and diagnosis", Target = "故障检测与诊断 (FDD)", Note = "建筑控制" },
        new() { Source = "model predictive control", Target = "模型预测控制 (MPC)", Note = "建筑控制" },
        new() { Source = "setpoint", Target = "设定值", Note = "控制" },
        new() { Source = "deadband", Target = "死区", Note = "控制" },
        new() { Source = "overshoot", Target = "超调量", Note = "控制" }
    ];
}
