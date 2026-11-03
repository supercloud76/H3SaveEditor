using System.Text.RegularExpressions;

namespace H3SaveEditor.Core;

/// <summary>Byte-level parse/serialize of hero and town property sections, mirroring h3sed's per-section modules.</summary>
public static class Sections
{
    private const byte FF = 0xFF, NUL = 0x00;

    private static uint ParseSpecial(byte[] hb, int pos)
    {
        if (ByteUtil.AllEqual(hb, pos, 4, FF)) return uint.MaxValue;   // blank
        return ByteUtil.Bytoi(ByteUtil.Slice(hb, pos, 4));
    }

    private static long? ParseArtifactId(VersionData v, byte[] hb, int pos)
    {
        if (ByteUtil.AllEqual(hb, pos, 4, FF)) return null;
        uint id = ByteUtil.Bytoi(ByteUtil.Slice(hb, pos, 4));
        if (id == (uint)v.Ids["Spell Scroll"]) return ByteUtil.Bytoi64(ByteUtil.Slice(hb, pos, 8));
        return id;
    }

    private static string? NameForId(VersionData v, long? id, IDictionary<string, long> extraIds, string category)
    {
        if (id == null) return null;
        if (category == "creature") { if (v.IdToCreature.TryGetValue(id.Value, out var n)) return n; }
        else if (category == "artifact") { if (v.IdToArtifact.TryGetValue(id.Value, out var n2)) return n2; }
        else if (v.IdToName.TryGetValue(id.Value, out var n3)) return n3;
        foreach (var kv in extraIds) if (kv.Value == id.Value) return kv.Key;
        var name = "<unknown 0x" + id.Value.ToString("X") + ">";
        extraIds[name] = id.Value;
        return name;
    }

    private static long? IdForName(VersionData v, string? name, IDictionary<string, long> extraIds)
    {
        if (name == null) return null;
        if (extraIds.TryGetValue(name, out var x)) return x;
        return v.Ids.TryGetValue(name, out var id) ? id : (long?)null;
    }

    // ---------------- stats ----------------

    public static HeroStats ParseStats(VersionData v, byte[] hb)
    {
        var p = v.HeroBytePositions;
        var s = new HeroStats
        {
            MovementTotal = ByteUtil.Bytoi(ByteUtil.Slice(hb, p["movement_total"], 4)),
            MovementLeft = ByteUtil.Bytoi(ByteUtil.Slice(hb, p["movement_left"], 4)),
            Exp = ByteUtil.Bytoi(ByteUtil.Slice(hb, p["exp"], 4)),
            ManaLeft = (int)ByteUtil.Bytoi(ByteUtil.Slice(hb, p["mana_left"], 2)),
            Level = hb[p["level"]],
            Attack = hb[p["attack"]], Defense = hb[p["defense"]],
            Power = hb[p["power"]], Knowledge = hb[p["knowledge"]],
        };
        s.Spellbook = ParseSpecial(hb, p["spellbook"]) != uint.MaxValue;
        bool cannonSupport = v.SpecialArtifacts.Contains("Cannon");
        if (cannonSupport)
        {
            var id = ParseSpecial(hb, p["ballista"]);
            s.Ballista = id == uint.MaxValue ? "" : SpecialNameForId(v, id);
        }
        else s.Ballista = ParseSpecial(hb, p["ballista"]) != uint.MaxValue ? "Ballista" : "";
        s.Ammo = ParseSpecial(hb, p["ammo"]) != uint.MaxValue;
        s.Tent = ParseSpecial(hb, p["tent"]) != uint.MaxValue;
        return s;
    }

    public static byte[] SerializeStats(VersionData v, HeroStats s, byte[] bytes)
    {
        var p = v.HeroBytePositions;
        var b = (byte[])bytes.Clone();
        WriteNum(b, p["movement_left"], s.MovementLeft, 4);
        WriteNum(b, p["exp"], s.Exp, 4);
        WriteNum(b, p["mana_left"], s.ManaLeft, 2);
        b[p["level"]] = (byte)s.Level;
        b[p["attack"]] = (byte)s.Attack; b[p["defense"]] = (byte)s.Defense;
        b[p["power"]] = (byte)s.Power; b[p["knowledge"]] = (byte)s.Knowledge;
        WriteSpecial(b, p["spellbook"], s.Spellbook ? v.Ids["Spellbook"] : -1);
        long ballistaId = s.Ballista.Length > 0 && v.Ids.TryGetValue(s.Ballista, out var bid) ? bid : -1;
        WriteSpecial(b, p["ballista"], ballistaId);
        WriteSpecial(b, p["ammo"], s.Ammo ? v.Ids["Ammo Cart"] : -1);
        WriteSpecial(b, p["tent"], s.Tent ? v.Ids["First Aid Tent"] : -1);
        return b;
    }

    private static void WriteNum(byte[] b, int pos, long value, int len)
    {
        var bytes = ByteUtil.ItoBytes((ulong)value, len);
        Array.Copy(bytes, 0, b, pos, len);
    }

    private static void WriteSpecial(byte[] b, int pos, long id)
    {
        var binary = id >= 0 ? ByteUtil.ItoBytes((ulong)id, 4) : new byte[] { FF, FF, FF, FF };
        Array.Copy(binary, 0, b, pos, 4);   // upper 4 bytes of the 8-byte slot kept as-is
    }

    /// <summary>
    /// Maps a war machine slot id back to its name using only the special artifacts list.
    /// Ids are shared with spells (Ballista and the Disguise spell are both 0x04), so a global
    /// id-to-name lookup would misread the ballista slot as "Disguise".
    /// </summary>
    private static string SpecialNameForId(VersionData v, uint id)
    {
        foreach (var name in v.SpecialArtifacts)
            if (v.Ids.TryGetValue(name, out var known) && (uint)known == id) return name;
        return "";
    }

    // ---------------- skills ----------------

    public static List<SkillEntry> ParseSkills(VersionData v, byte[] hb)
    {
        var p = v.HeroBytePositions;
        int count = hb[p["skills_count"]];
        var levelIdToName = new Dictionary<int, string>();
        foreach (var lvl in v.SkillLevels) levelIdToName[(int)v.Ids[lvl]] = lvl;
        var found = new List<(int Slot, SkillEntry Entry)>();
        foreach (var skillName in v.Skills)
        {
            int pos = (int)v.Ids[skillName];
            int level = hb[p["skills_level"] + pos];
            int slot = hb[p["skills_slot"] + pos];
            if (level == 0 || slot == 0 || slot > count) continue;
            found.Add((slot, new SkillEntry { Name = skillName, Level = levelIdToName.TryGetValue(level, out var ln) ? ln : "Basic" }));
        }
        return found.OrderBy(x => x.Slot).Select(x => x.Entry).ToList();
    }

    public static byte[] SerializeSkills(VersionData v, List<SkillEntry> skills, byte[] bytes)
    {
        var p = v.HeroBytePositions;
        var b = (byte[])bytes.Clone();
        int n = v.Skills.Count;
        var levels = new byte[n];
        var slots = new byte[n];
        int count = 0;
        int slot = 0;
        foreach (var skill in skills)
        {
            slot++;
            if (!v.Ids.TryGetValue(skill.Name, out var skillId)) continue;
            if (!v.Ids.TryGetValue(skill.Level, out var levelId)) levelId = v.Ids["Basic"];
            count++;
            levels[(int)skillId] = (byte)levelId;
            slots[(int)skillId] = (byte)slot;
        }
        b[p["skills_count"]] = (byte)count;
        Array.Copy(levels, 0, b, p["skills_level"], n);
        Array.Copy(slots, 0, b, p["skills_slot"], n);
        return b;
    }

    // ---------------- spells ----------------

    public static List<string> ParseSpells(VersionData v, byte[] hb)
    {
        var p = v.HeroBytePositions;
        var result = new List<string>();
        foreach (var spell in v.Spells)
            if (hb[p["spells_book"] + (int)v.Ids[spell]] != 0) result.Add(spell);
        result.Sort(StringComparer.Ordinal);
        return result;
    }

    public static byte[] SerializeSpells(VersionData v, List<string> spells, bool hasSpellbook,
        IDictionary<string, string?> currentEquipment, byte[] bytes, IDictionary<string, string?> origEquipment, byte[] bytes0)
    {
        var p = v.HeroBytePositions;
        var b = (byte[])bytes.Clone();
        var artifactSpells0 = CollectArtifactSpells(v, origEquipment);
        var artifactSpells = CollectArtifactSpells(v, currentEquipment);
        var conditional = new HashSet<string>(v.BannableSpells);
        conditional.IntersectWith(artifactSpells0);
        conditional.IntersectWith(artifactSpells);
        var spellSet = new HashSet<string>(spells);
        foreach (var spell in v.Spells)
        {
            int pos = (int)v.Ids[spell];
            bool inBook = hasSpellbook && spellSet.Contains(spell);
            bool available = inBook || artifactSpells.Contains(spell);
            if (available && !inBook && b[p["spells_available"] + pos] == 0 && conditional.Contains(spell))
                available = false;
            b[p["spells_book"] + pos] = (byte)(inBook ? 1 : 0);
            b[p["spells_available"] + pos] = (byte)(available ? 1 : 0);
        }
        return b;
    }

    private static HashSet<string> CollectArtifactSpells(VersionData v, IDictionary<string, string?> equipment)
    {
        var result = new HashSet<string>();
        foreach (var artifact in equipment.Values)
            if (artifact != null && v.ArtifactSpells.TryGetValue(artifact, out var list))
                foreach (var s in list) result.Add(s);
        return result;
    }

    // ---------------- equipment ----------------

    public static Dictionary<string, string?> ParseEquipment(VersionData v, byte[] hb, IDictionary<string, long> extraIds)
    {
        var p = v.HeroBytePositions;
        var equipment = new Dictionary<string, string?>();
        foreach (var location in v.EquipmentLocations)
        {
            long? id = ParseArtifactId(v, hb, p[location]);
            equipment[location] = NameForId(v, id, extraIds, "artifact");
        }
        return equipment;
    }

    public static byte[] SerializeEquipment(VersionData v, Dictionary<string, string?> equipment, byte[] bytes,
        Dictionary<string, string?> origEquipment, byte[] bytes0, IDictionary<string, long> extraIds)
    {
        var p = v.HeroBytePositions;
        var b = (byte[])bytes.Clone();
        bool hasCombos = v.HeroReservedPositions.Count > 0;
        var reservedSet = new HashSet<int>();
        int posReserved = 0, lenReserved = 0;
        if (hasCombos)
        {
            posReserved = v.HeroReservedPositions.Values.Min();
            lenReserved = v.HeroReservedPositions.Count;
            for (int i = 0; i < lenReserved; i++) b[posReserved + i] = NUL;
        }
        var scrollSet = new HashSet<string>(v.ArtifactsByCategory.TryGetValue("scroll", out var sc) ? sc : new List<string>());
        foreach (var location in v.EquipmentLocations)
        {
            equipment.TryGetValue(location, out var name);
            origEquipment.TryGetValue(location, out var name0);
            int pos = p[location];
            byte[] binary;
            if (name == name0)
            {
                binary = ByteUtil.Slice(bytes0, pos, 8);   // retain original bytes: game uses both 0x00 and 0xFF
            }
            else
            {
                long? id = IdForName(v, name, extraIds);
                if (name != null && scrollSet.Contains(name) && id != null) binary = ByteUtil.ItoBytes((ulong)id, 8);
                else if (id != null) { binary = ByteUtil.ItoBytes((ulong)id, 4); binary = binary.Concat(new byte[] { FF, FF, FF, FF }).ToArray(); }
                else binary = new byte[] { FF, FF, FF, FF, FF, FF, FF, FF };
            }
            Array.Copy(binary, 0, b, pos, binary.Length);
            if (hasCombos && name != null && v.ArtifactSlotsMap.TryGetValue(name, out var slots))
                foreach (var slot in slots.Skip(1))
                    if (v.HeroReservedPositions.TryGetValue(slot, out int rpos)) { b[rpos] = (byte)(b[rpos] + 1); reservedSet.Add(rpos); }
        }
        if (hasCombos)
            for (int pos = posReserved; pos < posReserved + lenReserved; pos++)
                if (!reservedSet.Contains(pos) && bytes0.Length > pos && bytes0[pos] > 5) b[pos] = bytes0[pos];
        return b;
    }

    // ---------------- inventory ----------------

    public static string?[] ParseInventory(VersionData v, byte[] hb, IDictionary<string, long> extraIds)
    {
        var p = v.HeroBytePositions;
        int count = (int)v.DataRanges["inventory"][1];
        var inventory = new string?[count];
        for (int i = 0; i < count; i++)
        {
            long? id = ParseArtifactId(v, hb, p["inventory"] + i * 8);
            inventory[i] = NameForId(v, id, extraIds, "artifact");
        }
        return inventory;
    }

    public static byte[] SerializeInventory(VersionData v, string?[] inventory, byte[] bytes,
        string?[] origInventory, byte[] bytes0, IDictionary<string, long> extraIds)
    {
        var p = v.HeroBytePositions;
        var b = (byte[])bytes.Clone();
        int count = (int)v.DataRanges["inventory"][1];
        var scrollSet = new HashSet<string>(v.ArtifactsByCategory.TryGetValue("scroll", out var sc) ? sc : new List<string>());
        for (int i = 0; i < count; i++)
        {
            int pos = p["inventory"] + i * 8;
            var name = i < inventory.Length ? inventory[i] : null;
            var name0 = i < origInventory.Length ? origInventory[i] : null;
            byte[] binary;
            if (name == name0) binary = ByteUtil.Slice(bytes0, pos, 8);
            else
            {
                long? id = IdForName(v, name, extraIds);
                if (name != null && scrollSet.Contains(name) && id != null) binary = ByteUtil.ItoBytes((ulong)id, 8);
                else if (id != null) { binary = ByteUtil.ItoBytes((ulong)id, 4); binary = binary.Concat(new byte[] { FF, FF, FF, FF }).ToArray(); }
                else binary = new byte[] { FF, FF, FF, FF, NUL, NUL, NUL, NUL };
            }
            Array.Copy(binary, 0, b, pos, binary.Length);
        }
        return b;
    }

    // ---------------- army (hero and town) ----------------

    public static ArmyStack[] ParseArmy(VersionData v, string kind, byte[] eb, IDictionary<string, long> extraIds)
    {
        var p = kind == "hero" ? v.HeroBytePositions : v.TownBytePositions;
        int count = (int)v.DataRanges["army"][1];
        var army = new ArmyStack[count];
        for (int i = 0; i < count; i++)
        {
            army[i] = new ArmyStack();
            var idBytes = ByteUtil.Slice(eb, p["army_types"] + i * 4, 4);
            var countBytes = ByteUtil.Slice(eb, p["army_counts"] + i * 4, 4);
            uint id = ByteUtil.Bytoi(idBytes);
            uint cnt = ByteUtil.Bytoi(countBytes);
            if (cnt == 0 || idBytes.All(x => x == FF)) continue;
            army[i].Name = NameForId(v, id, extraIds, "creature");
            army[i].Count = cnt;
        }
        return army;
    }

    public static byte[] SerializeArmy(VersionData v, string kind, ArmyStack[] army, byte[] bytes,
        ArmyStack[] origArmy, byte[] bytes0)
    {
        var p = kind == "hero" ? v.HeroBytePositions : v.TownBytePositions;
        var b = (byte[])bytes.Clone();
        int count = (int)v.DataRanges["army"][1];
        for (int i = 0; i < count; i++)
        {
            string? name = i < army.Length ? army[i].Name : null;
            long cnt = i < army.Length ? army[i].Count : 0;
            byte[] word1, word2;
            bool origEmpty = i >= origArmy.Length || string.IsNullOrEmpty(origArmy[i].Name);
            if ((string.IsNullOrEmpty(name) || cnt == 0) && origEmpty)
            {
                word1 = ByteUtil.Slice(bytes0, p["army_types"] + i * 4, 4);
                word2 = ByteUtil.Slice(bytes0, p["army_counts"] + i * 4, 4);
            }
            else if (cnt > 0 && name != null && v.Ids.TryGetValue(name, out var id))
            {
                word1 = ByteUtil.ItoBytes((ulong)id, 4);
                word2 = ByteUtil.ItoBytes((ulong)cnt, 4);
            }
            else { word1 = new byte[] { FF, FF, FF, FF }; word2 = new byte[] { NUL, NUL, NUL, NUL }; }
            Array.Copy(word1, 0, b, p["army_types"] + i * 4, 4);
            Array.Copy(word2, 0, b, p["army_counts"] + i * 4, 4);
        }
        return b;
    }

    // ---------------- profile (read-only, partly outside the hero struct) ----------------

    public static HeroProfile ParseProfile(VersionData v, byte[] raw, byte[] hb, int spanStart)
    {
        var p = v.HeroBytePositions;
        var profile = new HeroProfile { Faction = hb[p["faction"]] };
        int ptr = spanStart;
        while (ptr > 0 && raw[ptr - 1] != 0) ptr--;
        if (ptr != spanStart) profile.Biography = ByteUtil.DecodeText(raw, ptr, spanStart - ptr);
        if (ptr + p["on_map"] < raw.Length) profile.OnMap = raw[ptr + p["on_map"]];
        if (profile.Faction == 0xFF) return profile;

        int loc = ptr + p["location"];
        int? x = null, y = null, z = null;
        if (loc + 5 <= raw.Length)
        {
            if (raw[loc] != FF && raw[loc + 1] != FF) x = (int)ByteUtil.Bytoi(ByteUtil.Slice(raw, loc, 2));
            if (raw[loc + 2] != FF && raw[loc + 3] != FF) y = (int)ByteUtil.Bytoi(ByteUtil.Slice(raw, loc + 2, 2));
            if (raw[loc + 4] != FF) z = raw[loc + 4];
        }
        if (x != null && y != null && z != null) { profile.X = x; profile.Y = y; profile.Z = z; }
        return profile;
    }
}

