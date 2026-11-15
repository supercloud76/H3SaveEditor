using System.Text.Json;
using System.Text.RegularExpressions;

namespace H3SaveEditor.Core;

/// <summary>All game-data tables and format parameters for one game version (or HoTA minor version).</summary>
public sealed class VersionData
{
    public string Key = "";
    public string Title = "";
    public Dictionary<string, int[]> DetectByteRanges = new();
    public string DetectMagic = "";
    public string MagicRegexSource = "", HeaderRegexSource = "", HeroRegexSource = "", EquipmentRegexSource = "", TownRegexSource = "";
    public Regex? MagicRegex, HeaderRegex, HeroRegex, EquipmentRegex, TownRegex;
    public Dictionary<string, int> HeroBytePositions = new();
    public Dictionary<string, int> HeroReservedPositions = new();
    public Dictionary<string, int> TownBytePositions = new();
    public List<string> Creatures = new(), Spells = new(), Skills = new(), SkillLevels = new(),
                       SpecialArtifacts = new(), BannableSpells = new();
    public Dictionary<string, List<string>> SpellSchools = new();
    public Dictionary<string, List<List<string>>> CreatureLevels = new();
    public List<KeyValuePair<string, List<string>>> ArtifactSlots = new();
    public Dictionary<string, List<string>> ArtifactSpells = new();
    public Dictionary<string, int[]> ArtifactStats = new();
    public Dictionary<string, List<string>> CombinationArtifacts = new();
    public Dictionary<string, long> Ids = new();
    public Dictionary<int, string> PlayerFactions = new(), TownTypes = new();
    public Dictionary<string, double[]> PrimaryAttributeGameRanges = new();
    public Dictionary<string, double[]> DataRanges = new();
    public Dictionary<int, long> ExperienceLevels = new();
    public List<KeyValuePair<string, string>> EquipmentSlots = new();
    public Dictionary<string, List<string>> ArtifactsByCategory = new();

    // AB format variants (regex + positions), null for other versions
    public string AbOldHeroRegexSource = "", AbNewHeroRegexSource = "";
    public Dictionary<string, int> AbOldPositions = new(), AbNewPositions = new();
    public bool AbNewFormatDefault = true;

    // Derived caches
    public Dictionary<long, string> IdToName = new();
    public Dictionary<long, string> IdToCreature = new();
    public Dictionary<long, string> IdToArtifact = new();
    public Dictionary<string, string> CreatureLowerToName = new();
    public Dictionary<string, string> SpellLowerToName = new();
    public Dictionary<string, string> SkillLowerToName = new();
    public Dictionary<string, string> SkillLevelLowerToName = new();
    public Dictionary<string, string> ArtifactLowerToName = new();
    public Dictionary<string, List<string>> ArtifactSlotsMap = new();
    public Dictionary<string, string> EquipmentSlotToGroup = new();
    public List<string> EquipmentLocations = new();
    public Regex? CompiledHeroRegex, CompiledEquipmentRegex, CompiledTownRegex, CompiledHeaderRegex, CompiledMagicRegex;

    public static Regex Compile(string pattern)
    {
        var p = pattern.Replace("(?P<", "(?<");
        return new Regex(p, RegexOptions.Singleline | RegexOptions.IgnorePatternWhitespace);
    }

    public VersionData CloneForAbOldFormat()
    {
        var c = (VersionData)MemberwiseClone();
        c.HeroBytePositions = new Dictionary<string, int>(AbOldPositions);
        c.HeroRegex = Compile(AbOldHeroRegexSource);
        return c;
    }

    public void Prepare()
    {
        foreach (var kv in Ids) IdToName[kv.Value] = kv.Key;
        foreach (var n in Creatures) if (Ids.TryGetValue(n, out var id)) { IdToCreature[id] = n; CreatureLowerToName[n.ToLowerInvariant()] = n; }
        // Artifacts, creatures and spells share one number space, so id lookups must stay inside
        // their own kind: id 98 is both the artifact "Boots of Speed" and the creature "Gnoll".
        if (ArtifactsByCategory.TryGetValue("inventory", out var worn))
            foreach (var n in worn) if (Ids.TryGetValue(n, out var id)) IdToArtifact[id] = n;
        foreach (var n in Spells) SpellLowerToName[n.ToLowerInvariant()] = n;
        foreach (var n in Skills) SkillLowerToName[n.ToLowerInvariant()] = n;
        foreach (var n in SkillLevels) SkillLevelLowerToName[n.ToLowerInvariant()] = n;
        foreach (var kv in ArtifactSlots) ArtifactSlotsMap[kv.Key] = kv.Value;
        foreach (var kv in EquipmentSlots) { EquipmentSlotToGroup[kv.Key] = kv.Value; EquipmentLocations.Add(kv.Key); }
        foreach (var cat in new[] { "inventory", "scroll", "helm", "cloak", "feet", "neck", "armor", "weapon", "shield", "hand", "side" })
            if (ArtifactsByCategory.TryGetValue(cat, out var list))
                foreach (var n in list) ArtifactLowerToName[n.ToLowerInvariant()] = n;
        MagicRegex = Compile(MagicRegexSource);
        HeaderRegex = Compile(HeaderRegexSource);
        HeroRegex = Compile(HeroRegexSource);
        EquipmentRegex = Compile(EquipmentRegexSource);
        TownRegex = Compile(TownRegexSource);
    }

    public int DataRangeInt(string name, int index) => (int)DataRanges[name][index];
    public long DataRangeLong(string name, int index) => (long)DataRanges[name][index];
}

/// <summary>Building slot names for the town Buildings tab. A bit number equals the position in
/// these lists: 0-18 standard buildings, 19-28 town specific, 30-43 creature dwellings.</summary>
public sealed class TownBuildingTable
{
    public List<string> Common = new();
    public List<string> GenericDwellings = new();
    public Dictionary<int, List<string>> Specials = new();
    public Dictionary<int, List<string>> Dwellings = new();
    /// <summary>Building prerequisites as race -&gt; building bit -&gt; bits that have to be built first,
    /// read from H3SaveEditor.json. The tables come from the 英雄世界 building trees, so a prerequisite
    /// that the tables do not name is simply absent (an under-estimate, never a wrong demand).
    /// Horn of the Abyss moved several of them about, so both rule books are kept: "prereqs" in the
    /// data file is the HotA book and "prereqs_classic" the one the original games used.</summary>
    public Dictionary<int, Dictionary<int, int[]>> PrereqsHotA = new();
    public Dictionary<int, Dictionary<int, int[]>> PrereqsClassic = new();

    /// <summary>The rule book the rest of the program reads: the one that matches the open save.
    /// <see cref="UseVersion"/> points it at one of the two tables and nothing else writes it.</summary>
    public Dictionary<int, Dictionary<int, int[]>> Prereqs = new();

    /// <summary>True while the pre-HotA rule book is in use, so a diagnostic can name what it looked at.</summary>
    public bool UsesClassicPrereqs { get; private set; }

    /// <summary>Choose which rule book the town building rules follow. Horn of the Abyss (version key
    /// "hota" or "hota/N") changed several prerequisites, so a HotA save has to use the HotA book and
    /// every older save (roe, ab, sod, hc) the classic one. No version - nothing is open yet - keeps
    /// the HotA book, which is what the program used before the two were separated.</summary>
    public void UseVersion(string versionKey)
    {
        bool classic = versionKey.Length > 0 && !versionKey.StartsWith("hota", StringComparison.Ordinal);
        Prereqs = classic ? PrereqsClassic : PrereqsHotA;
        UsesClassicPrereqs = classic;
    }

    /// <summary>Which structure slot holds this race's grail-building. In the classic towns it is
    /// the fixed slot 26; HotA's new towns name theirs in their special list instead (and name it
    /// something else entirely, so only the English "Grail (...)" label identifies it).</summary>
    public int GrailBit(int race)
    {
        if (Specials.TryGetValue(race, out var sp))
            for (int i = 0; i < sp.Count; i++)
                if (sp[i].StartsWith("Grail", StringComparison.OrdinalIgnoreCase)) return 19 + i;
        if (EnglishName(race, 26) is { } n && n.StartsWith("Grail", StringComparison.OrdinalIgnoreCase)) return 26;
        return -1;
    }

    /// <summary>Per-race renames of the shared standard structure slots (0-18), for towns that
    /// reuse a bit the classic tables label differently (Bulwark bit 18 is Hay Bins, not a ship).</summary>
    public Dictionary<int, Dictionary<int, string>> CommonOverrides = new();

    /// <summary>The table name of one structure slot of a town, or null when no table names it. The
    /// per-town renames of the shared standard slots win over the standard names; 19-28 are the town's
    /// own buildings and 30-43 its dwellings. The display name, the colour of a box and the tests all
    /// learn what kind of building a slot is from this one place.</summary>
    public string? EnglishName(int race, int bit)
    {
        if (CommonOverrides.TryGetValue(race, out var ov) && ov.TryGetValue(bit, out var ovr)) return ovr;
        if (bit >= 0 && bit < Common.Count) return Common[bit];
        if (bit >= 19 && bit <= 28 && Specials.TryGetValue(race, out var sp) && bit - 19 < sp.Count) return sp[bit - 19];
        if (bit >= 30 && bit < 44)
        {
            var dw = Dwellings.TryGetValue(race, out var dl) ? dl : GenericDwellings;
            if (bit - 30 < dw.Count) return dw[bit - 30];
        }
        return null;
    }

    /// <summary>Structure slots that are not a building of this town, so the buildings picture leaves
    /// them out: the moat (17) belongs to the fort chain and is never built by itself; the second
    /// shipyard slot (18) only says that the shipyard has sent a ship, unless a town renamed that slot
    /// to a real building (a Bulwark keeps its Hay Bins); any standard slot that none of its rules name, be it a guild level it cannot reach or
    /// the shipyard of an inland town, has no rule of its own and nothing is ever built on it; and a horde hut is taken on the map, not in
    /// the town. Hiding such a slot changes nothing in the save, where those bits are still read and
    /// written as they are. A town the rule books do not describe keeps all of its slots except the
    /// moat and the ship, because nothing here can tell what such a town cannot have.</summary>
    public HashSet<int> HiddenBits(int race)
    {
        var hidden = new HashSet<int>();
        var raceOverrides = CommonOverrides.TryGetValue(race, out var ov) ? ov : null;
        // A town that renames the moat (17) or the shipyard (18) slot to a real building shows it;
        // otherwise the slot is a non-building placeholder and stays hidden.
        if (raceOverrides is null || !raceOverrides.ContainsKey(17)) hidden.Add(17);
        if (raceOverrides is null || !raceOverrides.ContainsKey(18)) hidden.Add(18);

        if (Prereqs.TryGetValue(race, out var rules) && rules.Count > 0)
        {
            var builtOn = new HashSet<int>(rules.Values.SelectMany(v => v));
            // A standard slot none of this town's rules name or build on is not a building
            // of this town: an unreachable guild level, or the shipyard of an inland town.
            for (int bit = 0; bit < Common.Count; bit++)
                if (!rules.ContainsKey(bit) && !builtOn.Contains(bit)) hidden.Add(bit);
        }

        for (int bit = 0; bit < 64; bit++)
            if (EnglishName(race, bit) is { } name && name.EndsWith(" Horde", StringComparison.OrdinalIgnoreCase))
                hidden.Add(bit);
        return hidden;
    }
    /// <summary>Premises of `bit` that are still missing, ordered so that each entry's own premises
    /// come before it; the seed building itself is not part of the result. The second mask of the
    /// record is deliberately ignored here: a premise the town lacks has to be named even when the
    /// save does not offer it yet, otherwise the row would look buildable when it is not.</summary>
    public List<int> MissingPrereqs(int race, long mask, int bit)
    {
        var order = new List<int>();
        CollectPremises(race, mask, bit, order, new HashSet<int> { bit });
        return order;
    }

    private void CollectPremises(int race, long mask, int bit, List<int> order, HashSet<int> seen)
    {
        var premises = DirectPremises(race, bit);
        foreach (var p in premises)
            // A stage that a higher stage replaced still stands, so it is not something to build first.
            if (p != bit && !Town.Standing(mask, p, race) && seen.Add(p))
            {
                CollectPremises(race, mask, p, order, seen);
                order.Add(p);
            }
    }

    // Chains where the game keeps only the highest built stage: building the next one clears the
    // previous, and demolishing one falls back to the stage below.
    //
    // Bit 18 is left out on purpose. The game sets it as its own "a ship was built here" note, the
    // player never builds or demolishes it, and no screen offers it as a row; in 壁垒 (Bulwark) that
    // same bit is the 草料棚 (Hay Bins) structure. Pairing it with the shipyard as a stage of one
    // group would draw the shipyard because 草料棚 stands, and ask 草料棚 to be built before the
    // shipyard.
    private static readonly int[][] StageChains =
    {
        new[] { 0, 1, 2, 3, 4 },      // mage guild levels
        new[] { 7, 8, 9 },            // fort, citadel, castle
        new[] { 10, 11, 12, 13 },     // village hall, town hall, city hall, capitol
    };

    /// <summary>The exclusive-stage group a bit belongs to: guild levels, hall levels, fort stages, or a
    /// dwelling together with its upgrade. Any other bit forms a group of one. The two stages of one
    /// creature dwelling are found by name rather than by a fixed distance between the bits, because the
    /// save keeps an upgrade in the town's own building range in some towns and in its dwelling range in
    /// others, as measuring the flags of saved towns showed. The list is ordered from the cheapest stage
    /// up, so asking whether a stage still stands only means looking at the stages after it.</summary>
    public List<int> BuildingChain(int race, int bit)
    {
        foreach (var c in StageChains) if (Array.IndexOf(c, bit) >= 0) return c.ToList();
        string? here = EnglishName(race, bit);
        if (string.IsNullOrEmpty(here)) return new List<int> { bit };
        bool up = here.StartsWith("Upg. ", StringComparison.Ordinal);
        string mate = up ? here.Substring(5) : "Upg. " + here;
        for (int b = 19; b < 44; b++)
        {
            if (b == bit) continue;
            if (!string.Equals(EnglishName(race, b), mate, StringComparison.Ordinal)) continue;
            return up ? new List<int> { b, bit } : new List<int> { bit, b };
        }
        return new List<int> { bit };
    }

    /// <summary>Premises of one bit: what the source pages state, plus what the exclusive stage groups
    /// imply (a higher guild, hall, fort or upgraded dwelling always needs the stage below). The stage
    /// below goes first, so the tree and the auto-build follow the chain instead of a side building.
    /// This also covers the stages the rule book pages left out, e.g. a castle's fifth guild level.</summary>
    /// <summary>The premises a building states outright, with the stage below it in the same exclusive
    /// group added in front: a higher guild, hall, fort or upgraded dwelling always needs the stage
    /// below. The source pages leave some of those out (a castle's fifth guild level), but the group
    /// rule does not need them written down.</summary>
    public List<int> DirectPremises(int race, int bit)
    {
        var list = Prereqs.TryGetValue(race, out var map) && map.TryGetValue(bit, out var recorded)
            ? recorded.ToList() : new List<int>();
        var chain = BuildingChain(race, bit);
        int at = chain.IndexOf(bit);
        if (at > 0 && !list.Contains(chain[at - 1])) list.Insert(0, chain[at - 1]);
        return list;
    }

    /// <summary>The build order of a set of buildings as a tree: the roots are the buildings that need
    /// nothing else in the set, and every other building is a child of the one that has to be built
    /// first. The checkbox tree in the Buildings tab is built straight from this.</summary>
    public (List<int> Roots, Dictionary<int, List<int>> Children) ForestTree(int race, IReadOnlyCollection<int> bits) =>
        ForestLayout(race, bits);

    /// <summary>A building with several premises hangs under the one that carries the chain forward: the
    /// stage below it in the same exclusive group (议事堂 → 内政厅 → 议会 → 国会, 岗楼 → 高级岗楼),
    /// otherwise the premise that itself needs building first. The other premises stay listed by
    /// MissingPrereqs, exactly as the building trees in the rule book note them.</summary>
    private (List<int> Roots, Dictionary<int, List<int>> Children) ForestLayout(int race, IReadOnlyCollection<int> bits)
    {
        var inGroup = new HashSet<int>(bits);
        var premisesOf = new Dictionary<int, List<int>>();
        foreach (var b in bits.OrderBy(x => x))
        {
            var inside = DirectPremises(race, b).Where(p => p != b && inGroup.Contains(p)).ToList();
            if (inside.Count > 0) premisesOf[b] = inside;
        }
        var depthMemo = new Dictionary<int, int>();
        int DepthOf(int bit)
        {
            if (depthMemo.TryGetValue(bit, out int known)) return known;
            depthMemo[bit] = 0;      // set first so a premise cycle stops here instead of recursing
            if (premisesOf.TryGetValue(bit, out var ps))
            {
                int deepest = 0;
                foreach (var p in ps) deepest = Math.Max(deepest, DepthOf(p) + 1);
                depthMemo[bit] = deepest;
            }
            return depthMemo[bit];
        }
        var children = new Dictionary<int, List<int>>();
        var roots = new List<int>();
        foreach (var b in premisesOf.Keys)
        {
            var ps = premisesOf[b];
            var family = new HashSet<int>(BuildingChain(race, b));
            int parent = -1;
            foreach (var p in ps) if (family.Contains(p)) { parent = p; break; }
            if (parent < 0)
                parent = ps.OrderByDescending(q => DepthOf(q)).ThenBy(q => ps.IndexOf(q)).First();
            if (children.TryGetValue(parent, out var kids)) kids.Add(b);
            else children[parent] = new List<int> { b };
        }
        foreach (var b in bits.OrderBy(x => x)) if (!premisesOf.ContainsKey(b)) roots.Add(b);
        return (roots, children);
    }

    /// <summary>The same forest flattened to one list, each entry marked with how deep it sits, for the
    /// places that show the build order as indented text.</summary>
    public List<(int Bit, int Depth)> ForestOrder(int race, IReadOnlyCollection<int> bits)
    {
        var (roots, children) = ForestLayout(race, bits);
        var order = new List<(int, int)>();
        var placed = new HashSet<int>();
        void Walk(int bit, int depth)
        {
            if (!placed.Add(bit)) return;
            order.Add((bit, depth));
            if (children.TryGetValue(bit, out var kids))
                foreach (var k in kids.OrderBy(x => x)) Walk(k, depth + 1);
        }
        foreach (var r in roots) Walk(r, 0);
        // A premise cycle would hide its members; they still have to stay editable.
        foreach (var b in bits.OrderBy(x => x)) if (!placed.Contains(b)) order.Add((b, 0));
        return order;
    }

    /// <summary>Built buildings of the race whose own premises include `bit`, so they lose their
    /// basis when `bit` is demolished.</summary>
    public List<int> Dependents(int race, long mask, int bit)
    {
        var list = new List<int>();
        for (int b = 0; b < 64; b++)
            if (b != bit && (mask >> b & 1L) != 0 && Needs(race, b, bit, new HashSet<int>())) list.Add(b);
        list.Reverse();
        return list;
    }

    /// <summary>Buildings that name `bit` among their own premises, built or not: the other direction
    /// of the same graph, used to draw the cause chain of a chosen building.</summary>
    public List<int> DirectDependents(int race, int bit)
    {
        var list = new List<int>();
        for (int b = 0; b < 64; b++)
            if (b != bit && DirectPremises(race, b).Contains(bit)) list.Add(b);
        return list;
    }

    private bool Needs(int race, int bit, int want, HashSet<int> seen)
    {
        if (!seen.Add(bit)) return false;
        return DirectPremises(race, bit).Any(p => p == want || Needs(race, p, want, seen));
    }
}

/// <summary>Loads all version data tables from the embedded H3SaveEditor.json resource.</summary>
public static class GameData
{
    /// <summary>Loaded once with the version tables; shared by every version.</summary>
    public static TownBuildingTable TownBuildings { get; private set; } = new();

    /// <summary>Point the town building rules at the rule book of the save that was opened, so the
    /// Buildings tab follows the game that wrote the file. Savefile calls it once the version is known.</summary>
    public static void ApplySaveVersion(string versionKey) => TownBuildings.UseVersion(versionKey);

    private static Dictionary<string, VersionData>? _versions;
    public static IReadOnlyDictionary<string, VersionData> Versions => Load();

    public static Dictionary<string, int> BytePositions { get; private set; } = new() { ["version_major"] = 8, ["version_minor"] = 12 };

    private static JsonElement El(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v : default;
    private static bool Has(JsonElement e, string name) => e.TryGetProperty(name, out _);

    public static IReadOnlyDictionary<string, VersionData> Load()
    {
        if (_versions != null) return _versions;
        var asm = typeof(GameData).Assembly;
        using var stream = asm.GetManifestResourceStream("H3SaveEditor.Core.Data.H3SaveEditor.json")
            ?? throw new InvalidOperationException(I18n.T("Embedded H3SaveEditor.json not found"));
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;
        var versions = new Dictionary<string, VersionData>();
        foreach (var prop in root.GetProperty("versions").EnumerateObject())
        {
            var d = new VersionData { Key = prop.Name };
            var v = prop.Value;
            d.Title = Str(v, "title");
            foreach (var kv in El(v, "detect_byte_ranges").EnumerateObject())
                d.DetectByteRanges[kv.Name] = new[] { kv.Value[0].GetInt32(), kv.Value[1].GetInt32() };
            d.DetectMagic = Str(v, "detect_magic");
            d.MagicRegexSource = Str(v, "magic_regex");
            d.HeaderRegexSource = Str(v, "header_regex");
            d.HeroRegexSource = Str(v, "hero_regex");
            d.EquipmentRegexSource = Str(v, "equipment_regex");
            d.TownRegexSource = Str(v, "town_regex");
            ReadPositions(El(v, "hero_byte_positions"), d.HeroBytePositions, d.HeroReservedPositions);
            ReadPositions(El(v, "town_byte_positions"), d.TownBytePositions, null);
            StrList(v, "creatures", d.Creatures); StrList(v, "spells", d.Spells); StrList(v, "skills", d.Skills);
            StrList(v, "skill_levels", d.SkillLevels); StrList(v, "special_artifacts", d.SpecialArtifacts);
            StrList(v, "bannable_spells", d.BannableSpells);
            foreach (var kv in El(v, "spell_schools").EnumerateObject()) d.SpellSchools[kv.Name] = StrList(kv.Value);
            foreach (var kv in El(v, "creature_levels").EnumerateObject())
                d.CreatureLevels[kv.Name] = kv.Value.EnumerateArray().Select(a => a.EnumerateArray().Select(x => x.GetString()!).ToList()).ToList();
            foreach (var pair in El(v, "artifact_slots").EnumerateArray())
                d.ArtifactSlots.Add(new(pair[0].GetString()!, pair[1].EnumerateArray().Select(x => x.GetString()!).ToList()));
            foreach (var kv in El(v, "artifact_spells").EnumerateObject()) d.ArtifactSpells[kv.Name] = StrList(kv.Value);
            foreach (var kv in El(v, "artifact_stats").EnumerateObject())
                d.ArtifactStats[kv.Name] = kv.Value.EnumerateArray().Select(x => (int)x.GetDouble()).ToArray();
            foreach (var kv in El(v, "combination_artifacts").EnumerateObject()) d.CombinationArtifacts[kv.Name] = StrList(kv.Value);
            foreach (var kv in El(v, "ids").EnumerateObject()) d.Ids[kv.Name] = kv.Value.GetInt64();
            foreach (var kv in El(v, "player_factions").EnumerateObject()) d.PlayerFactions[int.Parse(kv.Name)] = kv.Value.GetString()!;
            foreach (var kv in El(v, "town_types").EnumerateObject()) d.TownTypes[int.Parse(kv.Name)] = kv.Value.GetString()!;
            foreach (var kv in El(v, "primary_attribute_game_ranges").EnumerateObject())
                d.PrimaryAttributeGameRanges[kv.Name] = kv.Value.EnumerateArray().Select(x => x.GetDouble()).ToArray();
            foreach (var kv in El(v, "data_ranges").EnumerateObject())
            {
                if (kv.Value.ValueKind == JsonValueKind.Array)
                    d.DataRanges[kv.Name] = kv.Value.EnumerateArray().Select(x => double.Parse(x.GetString()!, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                else d.DataRanges[kv.Name] = new[] { kv.Value.GetDouble() };
            }
            foreach (var kv in El(v, "experience_levels").EnumerateObject()) d.ExperienceLevels[int.Parse(kv.Name)] = kv.Value.GetInt64();
            foreach (var pair in El(v, "equipment_slots").EnumerateArray())
                d.EquipmentSlots.Add(new(pair[0].GetString()!, pair[1].GetString()!));
            foreach (var kv in El(v, "artifacts_by_category").EnumerateObject()) d.ArtifactsByCategory[kv.Name] = StrList(kv.Value);
            if (Has(v, "ab_old_format"))
            {
                var abo = El(v, "ab_old_format"); var abn = El(v, "ab_new_format");
                d.AbOldHeroRegexSource = Str(abo, "hero_regex"); d.AbNewHeroRegexSource = Str(abn, "hero_regex");
                ReadPositions(abo.GetProperty("hero_byte_positions"), d.AbOldPositions, null);
                ReadPositions(abn.GetProperty("hero_byte_positions"), d.AbNewPositions, null);
            }
            d.Prepare();
            versions[d.Key] = d;
        }
        var meta = root.GetProperty("meta");
        bool def = meta.GetProperty("default_new_format").GetBoolean();
        foreach (var kv in meta.GetProperty("byte_positions").EnumerateObject()) BytePositions[kv.Name] = kv.Value.GetInt32();
        if (versions.TryGetValue("ab", out var ab)) ab.AbNewFormatDefault = def;
        if (root.TryGetProperty("town_buildings", out var tb)) TownBuildings = ReadTownBuildings(tb);
        _versions = versions;
        return _versions;
    }

    private static TownBuildingTable ReadTownBuildings(JsonElement e)
    {
        var t = new TownBuildingTable();
        if (e.TryGetProperty("common", out var c)) t.Common = StrList(c);
        if (e.TryGetProperty("generic_dwellings", out var g)) t.GenericDwellings = StrList(g);
        ReadRaceLists(El(e, "specials"), t.Specials);
        ReadRaceLists(El(e, "dwellings"), t.Dwellings);
        if (e.TryGetProperty("prereqs", out var pr)) ReadPrereqs(pr, t.PrereqsHotA);
        if (e.TryGetProperty("prereqs_classic", out var pc)) ReadPrereqs(pc, t.PrereqsClassic);
        if (e.TryGetProperty("common_overrides", out var co))
            foreach (var race in co.EnumerateObject())
            {
                var map = new Dictionary<int, string>();
                foreach (var b in race.Value.EnumerateObject())
                    map[int.Parse(b.Name)] = b.Value.GetString() ?? "";
                t.CommonOverrides[int.Parse(race.Name)] = map;
            }
        // An older data file has only the HotA half; using it as the classic book too is what it
        // meant before the two existed, and it beats leaving an old save without any rules at all.
        if (t.PrereqsClassic.Count == 0) t.PrereqsClassic = t.PrereqsHotA;
        t.UseVersion("");
        return t;
    }

    private static void ReadPrereqs(JsonElement e, Dictionary<int, Dictionary<int, int[]>> into)
    {
        foreach (var race in e.EnumerateObject())
        {
            var map = new Dictionary<int, int[]>();
            foreach (var b in race.Value.EnumerateObject())
                map[int.Parse(b.Name)] = b.Value.EnumerateArray().Select(x => x.GetInt32()).ToArray();
            into[int.Parse(race.Name)] = map;
        }
    }

    private static void ReadRaceLists(JsonElement e, Dictionary<int, List<string>> into)
    {
        foreach (var kv in e.EnumerateObject()) into[int.Parse(kv.Name)] = StrList(kv.Value);
    }

    private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    private static List<string> StrList(JsonElement e) => e.EnumerateArray().Select(x => x.GetString()!).ToList();
    private static void StrList(JsonElement e, string name, List<string> into) { if (e.TryGetProperty(name, out var v)) into.AddRange(v.EnumerateArray().Select(x => x.GetString()!)); }

    private static void ReadPositions(JsonElement e, Dictionary<string, int> flat, Dictionary<string, int>? reserved)
    {
        foreach (var kv in e.EnumerateObject())
        {
            if (kv.Value.ValueKind == JsonValueKind.Object)
            {
                if (kv.Name == "reserved" && reserved != null)
                    foreach (var r in kv.Value.EnumerateObject()) reserved[r.Name] = r.Value.GetInt32();
            }
            else flat[kv.Name] = kv.Value.GetInt32();
        }
    }

    /// <summary>Returns version data for a detected version id like "sod" or ("hota", 5).</summary>
    public static VersionData Get(string versionKey) =>
        Versions.TryGetValue(versionKey, out var d) ? d : Versions[versionKey.Split('/')[0]];
}

