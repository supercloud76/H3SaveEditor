using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using H3SaveEditor.Core;

namespace H3SaveEditor.Gui;

/// <summary>Reads one of the rule-book Mermaid graphs stored in <see cref="TownBuildingMermaid"/> and turns it
/// into the save-file bits the picture needs. The Mermaid node labels are English building names, so every
/// label is looked up against GameData.TownBuildings.EnglishName(race, bit). A graph whose labels do not all
/// resolve is rejected (null) and the caller keeps its own prerequisite table.</summary>
internal static class TownBuildingMermaidParser
{
    /// <summary>A parsed graph: one entry per node with the bit it stands for, plus the arrows.</summary>
    internal sealed record ParsedGraph(List<int> Bits, List<string> Labels, List<string> Fills,
        List<(int From, int To)> Edges, List<string> Classes);

    static readonly Regex Header = new(@"^(?:flowchart|graph)\s+(LR|RL|TD|TB|BT|UD)(\s|$)", RegexOptions.Compiled);
    static readonly Regex NodeLine = new(@"^([A-Za-z_][\w]*)\s*\[\x22(.+)\x22\]\s*(?:::([A-Za-z_][\w]*))?\s*$", RegexOptions.Compiled);
    static readonly Regex EdgeLine = new(@"^([A-Za-z_][\w]*)\s*(?:-->|==>|-.->)(?:\s*\|[^|]*\|)?\s*([A-Za-z_][\w]*)\s*$", RegexOptions.Compiled);

    /// <summary>Names the rule book uses for what the data table calls Grail.</summary>
    static string Alias(string label) => label switch
    {
        "Colossus" => "Grail",
        "Spirit Guardian" => "Grail",
        "Grail" => "Grail?",
        _ => label,
    };

    /// <summary>Collapse the spelling so "Mage Guild Level 1" and "Mage Guild 1", or "Upg. Colliery" and
    /// "Upg Colliery", compare equal.</summary>
    static string Normalize(string text)
    {
        var sb = new StringBuilder(text.Length); foreach (var ch in text.ToLowerInvariant())     if (ch is >= (char)97 and <= (char)122 or >= (char)48 and <= (char)57) sb.Append(ch);
        return sb.ToString().Replace("level", string.Empty).Trim();
    }

    /// <summary>Parse one Mermaid graph for a race. Returns null when anything is not understood, so the
    /// caller falls back to the prerequisite table it has always used.</summary>
    public static ParsedGraph? Parse(string mermaid, int race)
    {    if (string.IsNullOrWhiteSpace(mermaid)) return null;    var tb = GameData.TownBuildings;    _ = GameData.Versions;
    var ids = new Dictionary<string, int>();    var labels = new List<string>();    var classes = new List<string>();    var fills = new Dictionary<string, string>(StringComparer.Ordinal);    var pending = new List<(string From, string To)>();    bool header = false;
    foreach (var raw in mermaid.Replace("\r\n", "\n").Split('\n'))    {        var line = raw.Trim();        if (line.Length == 0 || line.StartsWith("%%", StringComparison.Ordinal)) continue;        if (!header)        {            var h = Header.Match(line);            if (h.Success) { header = true; continue; }            return null;        }        if (line.StartsWith("classDef ", StringComparison.Ordinal))
        {
            int sp = line.IndexOf(' ', 9);
            int hash = line.IndexOf('#');
            if (sp > 9 && hash > sp && line.Length >= hash + 7)
                fills[line.Substring(9, sp - 9)] = line.Substring(hash + 1, 6).ToLowerInvariant();
            continue;
        }
        if (line.StartsWith("style ", StringComparison.Ordinal)) continue;
        if (line.StartsWith("class ", StringComparison.Ordinal))
        {
            int sp = line.LastIndexOf(' ');
            if (sp > 6)
            {
                string cls = line.Substring(sp + 1);
                foreach (var id in line.Substring(6, sp - 6).Split(','))
                    if (ids.TryGetValue(id.Trim(), out int slot)) classes[slot] = cls;
            }
            continue;
        }
        var n = NodeLine.Match(line);        if (n.Success)        {            if (ids.ContainsKey(n.Groups[1].Value)) return null;            string label = n.Groups[2].Value.Trim();            int bit = BitOf(tb, race, Alias(label));            if (bit < 0) return null;            ids[n.Groups[1].Value] = labels.Count;            labels.Add(label + "|" + bit);            classes.Add(n.Groups[3].Success ? n.Groups[3].Value : "");            continue;        }
        var e = EdgeLine.Match(line);        if (e.Success)        {            pending.Add((e.Groups[1].Value, e.Groups[2].Value));            continue;        }
        return null;    }
    if (!header || labels.Count == 0 || pending.Count == 0) return null;
    var bits = new List<int>(labels.Count);    var names = new List<string>(labels.Count);    foreach (var entry in labels)    {        int bar = entry.LastIndexOf('|');        names.Add(entry.Substring(0, bar));        bits.Add(int.Parse(entry.Substring(bar + 1), CultureInfo.InvariantCulture));    }
    var colours = new List<string>(classes.Count);
    foreach (var cls in classes)
        colours.Add(fills.TryGetValue(cls, out var hex) ? hex : "");
    var edges = new List<(int From, int To)>(pending.Count);    foreach (var (from, to) in pending)    {        if (!ids.TryGetValue(from, out int f) || !ids.TryGetValue(to, out int t)) return null;        if (f == t) continue;        var pair = (bits[f], bits[t]);        if (pair.Item1 == pair.Item2) continue;        if (!edges.Contains(pair)) edges.Add(pair);    }    return edges.Count == 0 ? null : new ParsedGraph(bits, names, colours, edges, classes);
    }

    /// <summary>The save-file bit this English building name belongs to, or -1 when no slot carries it. The
    /// rule book spells a few names differently from the data table, so the comparison ignores case,
    /// punctuation and the word "Level".</summary>
    static int BitOf(TownBuildingTable tb, int race, string label)
    {    if (label == "Grail?")
        {
            int grail = tb.GrailBit(race);
            if (grail >= 0) return grail;
            string? en26 = tb.EnglishName(race, 26);
            return en26 is { Length: > 0 } && Normalize(en26).Contains("grail") ? 26 : -1;
        }
        string want = Normalize(label);    if (want.Length == 0) return -1;    for (int bit = 0; bit <= 43; bit++)        if (tb.EnglishName(race, bit) is { } en && Normalize(en) == want) return bit;    return -1;
    }
}
