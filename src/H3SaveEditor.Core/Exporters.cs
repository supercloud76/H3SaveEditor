using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace H3SaveEditor.Core;

/// <summary>Hero/town data export, mirroring h3sed's export commands and test dump format.</summary>
public static class Exporters
{
    public static List<Hero> SortedHeroes(Savefile sf) =>
        sf.Heroes.OrderBy(h => h.Name.ToLowerInvariant(), StringComparer.Ordinal)
                 .ThenBy(h => h.NameCounter).ThenBy(h => h.Index).ToList();

    public static List<Town> SortedTowns(Savefile sf) =>
        sf.Towns.OrderBy(t => t.Name.ToLowerInvariant(), StringComparer.Ordinal)
                .ThenBy(t => t.NameCounter).ThenBy(t => t.Index).ToList();

    private static JsonObject HeroJson(Hero h)
    {
        var equipment = new JsonObject();
        foreach (var slot in h.V.EquipmentLocations) equipment[slot] = h.Equipment.TryGetValue(slot, out var a) ? a : null;
        var o = new JsonObject
        {
            ["name"] = h.ToString(),
            ["profile"] = new JsonObject
            {
                ["faction"] = h.Profile.FormatFaction(h.V),
                ["status"] = h.Profile.FormatStatus(),
                ["location"] = h.Profile.FormatLocation(),
            },
            ["stats"] = new JsonObject
            {
                ["attack"] = h.Stats.Attack, ["defense"] = h.Stats.Defense,
                ["power"] = h.Stats.Power, ["knowledge"] = h.Stats.Knowledge,
                ["exp"] = h.Stats.Exp, ["level"] = h.Stats.Level,
                ["movement_left"] = h.Stats.MovementLeft, ["movement_total"] = h.Stats.MovementTotal,
                ["mana_left"] = h.Stats.ManaLeft, ["spellbook"] = h.Stats.Spellbook,
                ["ballista"] = h.Stats.Ballista != "", ["ammo"] = h.Stats.Ammo, ["tent"] = h.Stats.Tent,
            },
            ["skills"] = ToArray(h.Skills, s => new JsonObject { ["name"] = s.Name, ["level"] = s.Level }),
            ["army"] = ToArray(h.Army.Where(a => !string.IsNullOrEmpty(a.Name)),
                a => new JsonObject { ["name"] = a.Name, ["count"] = a.Count }),
            ["equipment"] = equipment,
            ["inventory"] = ToArray(h.Inventory.Where(x => x != null), x => (JsonNode?)x),
            ["spells"] = ToArray(h.Spells, s => (JsonNode?)s),
        };
        return o;
    }

    private static JsonArray ToArray<T>(IEnumerable<T> items, Func<T, JsonNode?> selector)
    {
        var arr = new JsonArray();
        foreach (var item in items) arr.Add(selector(item));
        return arr;
    }

    /// <summary>h3sed-compatible export structure.</summary>
    public static JsonObject MakeSavefileData(Savefile sf)
    {
        return new JsonObject
        {
            ["file"] = new JsonObject
            {
                ["path"] = sf.Filename, ["size"] = sf.Size,
                ["modified"] = sf.Modified.ToString("yyyy-MM-ddTHH:mm:ss"),
                ["hero_count"] = sf.Heroes.Count,
                ["player_count"] = sf.Players.Count,
            },
            ["map"] = MapJson(sf),
            ["heroes"] = ToArray(SortedHeroes(sf), HeroJson),
            ["players"] = ToArray(sf.Players, PlayerJson),
        };
    }

    private static JsonObject PlayerJson(Player p)
    {
        var o = new JsonObject { ["index"] = p.Index };
        for (int i = 0; i < Player.ResourceKeys.Length; i++) o[Player.ResourceKeys[i]] = p.Values[i];
        return o;
    }

    private static JsonObject MapJson(Savefile sf)
    {
        var map = new JsonObject();
        foreach (var kv in sf.MapData) map[kv.Key] = kv.Value;
        return map;
    }

    /// <summary>Deterministic dump format used to verify against the Python reference implementation.</summary>
    public static JsonObject DumpData(Savefile sf)
    {
        var heroes = new JsonArray();
        foreach (var h in SortedHeroes(sf))
        {
            var o = HeroJson(h);
            o["profile"]!["biography"] = h.Profile.Biography;
            o["gamestats"] = new JsonObject
            {
                ["attack"] = h.GameStats["attack"], ["defense"] = h.GameStats["defense"],
                ["power"] = h.GameStats["power"], ["knowledge"] = h.GameStats["knowledge"],
            };
            o["span"] = new JsonArray { h.SpanStart, h.SpanEnd };
            heroes.Add(o);
        }
        var towns = new JsonArray();
        foreach (var t in SortedTowns(sf))
        {
            towns.Add(new JsonObject
            {
                ["name"] = t.ToString(),
                ["profile"] = new JsonObject
                {
                    ["faction"] = t.Profile.FormatFaction(t.V),
                    ["type"] = t.Profile.FormatType(t.V),
                    ["location"] = t.Profile.FormatLocation(),
                },
                ["army"] = ToArray(t.Army.Where(a => !string.IsNullOrEmpty(a.Name)),
                    a => new JsonObject { ["name"] = a.Name, ["count"] = a.Count }),
                ["span"] = new JsonArray { t.SpanStart, t.SpanEnd },
            });
        }
        return new JsonObject
        {
            ["map"] = MapJson(sf),
            ["version"] = sf.VersionName,
            ["version_id"] = sf.VersionKey,
            ["heroes"] = heroes,
            ["towns"] = towns,
        };
    }

    public static string ToJson(JsonObject data) =>
        JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });

    public static string ToCsv(IEnumerable<Hero> heroes)
    {
        var sb = new StringBuilder();
        string[] header =
        {
            "name", "faction", "status", "location", "attack", "defense", "spell_power", "knowledge",
            "level", "experience", "spell_points", "movement_left", "movement_total",
            "spellbook", "ballista", "ammo_cart", "first_aid_tent",
            "skills", "army", "equipment", "inventory", "spells",
        };
        sb.AppendLine(string.Join(",", header));
        foreach (var h in heroes)
        {
            var skills = string.Join("; ", h.Skills.Select(s => s.Name + " (" + s.Level + ")"));
            var army = string.Join("; ", h.Army.Where(a => !string.IsNullOrEmpty(a.Name)).Select(a => a.Name + " x" + a.Count));
            var equipment = string.Join("; ", h.Equipment.Where(kv => kv.Value != null).Select(kv => kv.Key + ": " + kv.Value));
            var inventory = string.Join("; ", h.Inventory.Where(x => x != null));
            var spells = string.Join("; ", h.Spells);
            string[] row =
            {
                h.ToString(), h.Profile.FormatFaction(h.V), h.Profile.FormatStatus(), h.Profile.FormatLocation(),
                h.Stats.Attack.ToString(), h.Stats.Defense.ToString(), h.Stats.Power.ToString(), h.Stats.Knowledge.ToString(),
                h.Stats.Level.ToString(), h.Stats.Exp.ToString(), h.Stats.ManaLeft.ToString(),
                h.Stats.MovementLeft.ToString(), h.Stats.MovementTotal.ToString(),
                h.Stats.Spellbook.ToString(), h.Stats.Ballista, h.Stats.Ammo.ToString(), h.Stats.Tent.ToString(),
                skills, army, equipment, inventory, spells,
            };
            sb.AppendLine(string.Join(",", row.Select(CsvEscape)));
        }
        return sb.ToString();
    }

    private static string CsvEscape(string value) =>
        value.Contains(',') || value.Contains('"') || value.Contains('\n')
            ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;

    public static string ToHtml(IEnumerable<Hero> heroes)
    {
        var sb = new StringBuilder();
        sb.Append("<html>\n<head>\n<meta charset=\"utf-8\">\n<style>table{border-collapse:collapse}td,th{border:1px solid #999;padding:2px 6px}</style>\n</head>\n<body>\n<table>\n<tr>");
        foreach (var col in new[] { "Name", "Faction", "Status", "Location", "Attack", "Defense", "Spell Power", "Knowledge", "Level", "Experience", "Spell Points", "Skills", "Army", "Spells" })
            sb.Append("<th>").Append(HtmlEscape(col)).Append("</th>");
        sb.Append("</tr>\n");
        foreach (var h in heroes)
        {
            sb.Append("<tr>");
            string[] cells =
            {
                h.ToString(), h.Profile.FormatFaction(h.V), h.Profile.FormatStatus(), h.Profile.FormatLocation(),
                h.Stats.Attack.ToString(), h.Stats.Defense.ToString(), h.Stats.Power.ToString(), h.Stats.Knowledge.ToString(),
                h.Stats.Level.ToString(), h.Stats.Exp.ToString(), h.Stats.ManaLeft.ToString(),
                string.Join(", ", h.Skills.Select(s => s.Name + " (" + s.Level + ")")),
                string.Join(", ", h.Army.Where(a => !string.IsNullOrEmpty(a.Name)).Select(a => a.Name + " x" + a.Count)),
                string.Join(", ", h.Spells),
            };
            foreach (var cell in cells) sb.Append("<td>").Append(HtmlEscape(cell)).Append("</td>");
            sb.Append("</tr>\n");
        }
        sb.Append("</table>\n</body>\n</html>\n");
        return sb.ToString();
    }

    private static string HtmlEscape(string s) =>
        s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    public static string ToYaml(JsonObject data)
    {
        var sb = new StringBuilder();
        WriteYaml(sb, data, 0);
        return sb.ToString();
    }

    private static void WriteYaml(StringBuilder sb, JsonNode node, int indent)
    {
        var pad = new string(' ', indent);
        if (node is JsonObject obj)
        {
            foreach (var kv in obj)
            {
                if ((kv.Value is JsonObject or JsonArray) && Count(kv.Value) > 0)
                {
                    sb.Append(pad).Append(YamlKey(kv.Key)).Append(":\n");
                    WriteYaml(sb, kv.Value!, indent + 2);
                }
                else
                {
                    sb.Append(pad).Append(YamlKey(kv.Key)).Append(": ").Append(YamlScalar(kv.Value)).Append('\n');
                }
            }
        }
        else if (node is JsonArray arr)
        {
            foreach (var item in arr)
            {
                if (item is JsonObject o && o.Count > 0)
                {
                    sb.Append(pad).Append("-\n");
                    WriteYaml(sb, item, indent + 2);
                }
                else if (item is JsonArray a2 && a2.Count > 0)
                {
                    sb.Append(pad).Append("-\n");
                    WriteYaml(sb, item, indent + 2);
                }
                else
                {
                    sb.Append(pad).Append("- ").Append(YamlScalar(item)).Append('\n');
                }
            }
        }
    }

    private static int Count(JsonNode node) => node is JsonObject o ? o.Count : node is JsonArray a ? a.Count : 0;

    private static string YamlKey(string key) =>
        NeedsQuote(key) ? "\"" + key.Replace("\"", "\\\"") + "\"" : key;

    private static string YamlScalar(JsonNode? node)
    {
        if (node == null) return "null";
        if (node is JsonValue value)
        {
            if (value.TryGetValue<bool>(out var b)) return b ? "true" : "false";
            if (value.TryGetValue<long>(out var l)) return l.ToString();
            if (value.TryGetValue<int>(out var i)) return i.ToString();
            if (value.TryGetValue<double>(out var d)) return d.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var s = value.GetValue<string>();
            return NeedsQuote(s) ? "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\"" : s;
        }
        return "{}";
    }

    private static bool NeedsQuote(string s) =>
        s.Length == 0 || s.Contains(':') || s.Contains('#') || s.StartsWith('-') ||
        s.StartsWith(' ') || s.EndsWith(' ') || s.Any(c => c < 0x20);
}

