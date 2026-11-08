namespace H3SaveEditor.Core;

public sealed class HeroStats
{
    public int Attack, Defense, Power, Knowledge;
    public long Exp;
    public int Level;
    public long MovementLeft, MovementTotal;
    public int ManaLeft;
    public bool Spellbook;
    public string Ballista = "";     // "", "Ballista", or "Cannon" (Horn of the Abyss)
    public bool Ammo, Tent;

    public HeroStats Clone() => new()
    {
        Attack = Attack, Defense = Defense, Power = Power, Knowledge = Knowledge,
        Exp = Exp, Level = Level, MovementLeft = MovementLeft, MovementTotal = MovementTotal,
        ManaLeft = ManaLeft, Spellbook = Spellbook, Ballista = Ballista, Ammo = Ammo, Tent = Tent,
    };
    public bool SameAs(HeroStats o) =>
        Attack == o.Attack && Defense == o.Defense && Power == o.Power && Knowledge == o.Knowledge &&
        Exp == o.Exp && Level == o.Level && MovementLeft == o.MovementLeft && MovementTotal == o.MovementTotal &&
        ManaLeft == o.ManaLeft && Spellbook == o.Spellbook && Ballista == o.Ballista && Ammo == o.Ammo && Tent == o.Tent;

    public object? Get(string name) => name switch
    {
        "attack" => Attack, "defense" => Defense, "power" => Power, "knowledge" => Knowledge,
        "exp" => Exp, "level" => Level, "movement_left" => MovementLeft, "movement_total" => MovementTotal,
        "mana_left" => ManaLeft, "spellbook" => Spellbook, "ballista" => Ballista, "ammo" => Ammo, "tent" => Tent,
        _ => null,
    };

    public void Set(string name, object? value)
    {
        switch (name)
        {
            case "attack": Attack = Convert.ToInt32(value); break;
            case "defense": Defense = Convert.ToInt32(value); break;
            case "power": Power = Convert.ToInt32(value); break;
            case "knowledge": Knowledge = Convert.ToInt32(value); break;
            case "exp": Exp = Convert.ToInt64(value); break;
            case "level": Level = Convert.ToInt32(value); break;
            case "movement_left": MovementLeft = Convert.ToInt64(value); break;
            case "movement_total": MovementTotal = Convert.ToInt64(value); break;
            case "mana_left": ManaLeft = Convert.ToInt32(value); break;
            case "spellbook": Spellbook = Convert.ToBoolean(value); break;
            case "ballista": Ballista = value as string ?? (Convert.ToBoolean(value) ? "Ballista" : ""); break;
            case "ammo": Ammo = Convert.ToBoolean(value); break;
            case "tent": Tent = Convert.ToBoolean(value); break;
        }
    }

    public static readonly string[] PrimaryNames = { "attack", "defense", "power", "knowledge" };
    public static readonly string[] PrimaryLabels = { "Attack", "Defense", "Spell Power", "Knowledge" };

    /// <summary>All value names accepted by Get/Set, in display order.</summary>
    public static readonly string[] FieldNames =
    {
        "attack", "defense", "power", "knowledge", "level", "exp",
        "mana_left", "movement_left", "movement_total", "spellbook", "ballista", "ammo", "tent",
    };

    /// <summary>Returns a sample value telling how a field is written (number, yes/no or text).</summary>
    public static object? GetPrototype(string name) => name switch
    {
        "spellbook" or "ammo" or "tent" => false,
        "ballista" => "",
        _ => 0,
    };
}

public sealed class SkillEntry
{
    public string Name = "";
    public string Level = "Basic";
    public SkillEntry Clone() => new() { Name = Name, Level = Level };
    public bool SameAs(SkillEntry o) => Name == o.Name && Level == o.Level;
}

public sealed class ArmyStack
{
    public string? Name;
    public long Count;
    public ArmyStack Clone() => new() { Name = Name, Count = Count };
    public bool SameAs(ArmyStack o) => Name == o.Name && Count == o.Count;
    public bool IsEmpty => string.IsNullOrEmpty(Name) || Count == 0;
}

public sealed class HeroProfile
{
    public int? Faction;
    public int? OnMap;
    public int? X, Y, Z;
    public string Biography = "";
    public Town? Town;

    public string FormatFaction(VersionData v)
    {
        if (Faction != null && v.PlayerFactions.TryGetValue(Faction.Value, out var f)) return I18n.TF("{0} Player", I18n.TC("faction", f));
        if (Faction == 0xFF) return I18n.T("neutral");
        return Faction == null ? I18n.T("unknown") : "0x" + Faction.Value.ToString("X");
    }

    public string FormatLocation(bool longForm = false)
    {
        if (X == null || Y == null || Z == null) return "";
        if (!longForm) return "(" + X + ", " + Y + ", " + Z + ")";
        return "x=" + X + " y=" + Y + " " + (Z != 0 ? "underground" : "surface");
    }

    public string FormatStatus()
    {
        if (OnMap == null) return "";
        if (Faction == 0xFF) return I18n.T("inactive");
        if (OnMap != 0) return Town != null ? I18n.T("visiting") : I18n.T("adventuring");
        return I18n.T("garrisoned");
    }
}

public sealed class TownProfile
{
    public int? Faction, Type, X, Y, Z;
    public Hero? GarrisonHero, VisitingHero;

    public string FormatFaction(VersionData v)
    {
        if (Faction != null && v.PlayerFactions.TryGetValue(Faction.Value, out var f)) return I18n.TF("{0} Player", I18n.TC("faction", f));
        if (Faction == 0xFF) return I18n.T("neutral");
        return Faction == null ? I18n.T("unknown") : "0x" + Faction.Value.ToString("X");
    }
    public string FormatType(VersionData v) =>
        Type != null && v.TownTypes.TryGetValue(Type.Value, out var t) ? I18n.TC("town", t)
        : Type == null ? I18n.T("unknown") : "0x" + Type.Value.ToString("X");
    public string FormatLocation() => (X == null || Y == null || Z == null) ? "" : "(" + X + ", " + Y + ", " + Z + ")";
}

public sealed class EntitySnapshot
{
    public HeroStats Stats = new();
    public List<SkillEntry> Skills = new();
    public ArmyStack[] Army = Array.Empty<ArmyStack>();
    public Dictionary<string, string?> Equipment = new();
    public string?[] Inventory = Array.Empty<string?>();
    public List<string> Spells = new();
    // Town only: the two building bitmasks read from the record (built / ever available).
    public long Buildings, BuildingsAvail;

    public EntitySnapshot Clone()
    {
        var r = new EntitySnapshot { Stats = Stats.Clone(), Spells = new(Spells), Buildings = Buildings, BuildingsAvail = BuildingsAvail };
        foreach (var kv in Equipment) r.Equipment[kv.Key] = kv.Value;
        r.Skills = Skills.Select(s => s.Clone()).ToList();
        r.Army = Army.Select(a => a.Clone()).ToArray();
        r.Inventory = (string?[])Inventory.Clone();
        return r;
    }

    public bool SameAs(EntitySnapshot o)
    {
        if (!Stats.SameAs(o.Stats)) return false;
        if (Skills.Count != o.Skills.Count || !Skills.Zip(o.Skills).All(p => p.First.SameAs(p.Second))) return false;
        if (Army.Length != o.Army.Length || !Army.Zip(o.Army).All(p => p.First.SameAs(p.Second))) return false;
        if (Equipment.Count != o.Equipment.Count) return false;
        foreach (var kv in Equipment) if (!o.Equipment.TryGetValue(kv.Key, out var v) || v != kv.Value) return false;
        if (Inventory.Length != o.Inventory.Length) return false;
        for (int i = 0; i < Inventory.Length; i++) if (Inventory[i] != o.Inventory[i]) return false;
        if (Spells.Count != o.Spells.Count || !Spells.Zip(o.Spells).All(p => p.First == p.Second)) return false;
        if (Buildings != o.Buildings || BuildingsAvail != o.BuildingsAvail) return false;
        return true;
    }
}

public abstract class NamedEntity
{
    public string Name = "";
    public int NameCounter = 1;
    public string VersionKey = "";
    public VersionData V = null!;
    public byte[] Bytes = Array.Empty<byte>(), Bytes0 = Array.Empty<byte>();
    public int Index;
    public int SpanStart, SpanEnd;
    public Dictionary<string, long> ExtraIds = new();

    public abstract EntitySnapshot CurrentSnapshot();
    protected EntitySnapshot Original = new();

    public void SetFileData(byte[] bytes, int index, int spanStart, int spanEnd)
    {
        Bytes = (byte[])bytes.Clone();
        Bytes0 = (byte[])bytes.Clone();
        Index = index; SpanStart = spanStart; SpanEnd = spanEnd;
    }

    public void MarkSaved()
    {
        Bytes0 = (byte[])Bytes.Clone();
        Original = CurrentSnapshot().Clone();
    }

    public bool IsChanged() => !CurrentSnapshot().SameAs(Original);

    public bool IsPatched(byte[] raw)
    {
        if (Bytes.Length == 0 || SpanEnd <= SpanStart) return false;
        if (IsChanged()) return false;
        for (int i = 0; i < Bytes.Length; i++)
            if (SpanStart + i < raw.Length && Bytes[i] != raw[SpanStart + i]) return false;
        return true;
    }

    public void PatchInto(byte[] raw)
    {
        for (int i = 0; i < Bytes.Length && SpanStart + i < raw.Length; i++) raw[SpanStart + i] = Bytes[i];
    }

    public override string ToString() => NameCounter > 1 ? Name + " (" + NameCounter + ")" : Name;
}

public sealed class Hero : NamedEntity
{
    public HeroStats Stats = new();
    public List<SkillEntry> Skills = new();
    public ArmyStack[] Army = new ArmyStack[7];
    public Dictionary<string, string?> Equipment = new();
    public string?[] Inventory = new string?[64];
    public List<string> Spells = new();          // kept sorted
    public HeroProfile Profile = new();
    public Dictionary<string, int> BaseStats = new(), GameStats = new();

    public Hero(string name, VersionData v)
    {
        Name = name; V = v; VersionKey = v.Key;
        for (int i = 0; i < Army.Length; i++) Army[i] = new ArmyStack();
        foreach (var slot in v.EquipmentLocations) Equipment[slot] = null;
    }

    public override EntitySnapshot CurrentSnapshot()
    {
        var s = new EntitySnapshot { Stats = Stats.Clone(), Spells = new(Spells) };
        foreach (var kv in Equipment) s.Equipment[kv.Key] = kv.Value;
        s.Skills = Skills.Select(x => x.Clone()).ToList();
        s.Army = Army.Select(a => a.Clone()).ToArray();
        s.Inventory = (string?[])Inventory.Clone();
        return s;
    }

    public EntitySnapshot SavedSnapshot => Original;

    public void Serialize()
    {
        var orig = Original;
        Bytes = Sections.SerializeStats(V, Stats, Bytes);
        Bytes = Sections.SerializeSkills(V, Skills, Bytes);
        Bytes = Sections.SerializeArmy(V, "hero", Army, Bytes, orig.Army, Bytes0);
        Bytes = Sections.SerializeEquipment(V, Equipment, Bytes, orig.Equipment, Bytes0, ExtraIds);
        Bytes = Sections.SerializeInventory(V, Inventory, Bytes, orig.Inventory, Bytes0, ExtraIds);
        Bytes = Sections.SerializeSpells(V, Spells, Stats.Spellbook, Equipment, Bytes, orig.Equipment, Bytes0);
    }

    public void Realize()
    {
        if (!IsChanged()) return;
        EnsurePrimaryStats();
        // Skills: drop empty and duplicate entries (h3sed Skills.realize)
        var seen = new HashSet<string>();
        Skills = Skills.Where(s => !string.IsNullOrEmpty(s.Name) && seen.Add(s.Name)).ToList();
        UpdatePrimaryStats();
    }

    public void UpdateFrom(Hero other)
    {
        Stats = other.Stats.Clone();
        Skills = other.Skills.Select(s => s.Clone()).ToList();
        Army = other.Army.Select(a => a.Clone()).ToArray();
        foreach (var slot in Equipment.Keys.ToList())
            Equipment[slot] = other.Equipment.TryGetValue(slot, out var a) ? a : null;
        Inventory = (string?[])other.Inventory.Clone();
        Spells = new List<string>(other.Spells);
        EnsurePrimaryStats(force: true);
    }

    public void EnsurePrimaryStats(bool force = false)
    {
        if (GameStats.Count > 0 && BaseStats.Count > 0 && !force) return;
        var diff = PrimaryBonusDiff();
        for (int i = 0; i < HeroStats.PrimaryNames.Length; i++)
        {
            var name = HeroStats.PrimaryNames[i];
            var baseValue = (int)Stats.Get(name)! - diff[i];
            BaseStats[name] = WrapPrimaryAttribute(baseValue);
            GameStats[name] = MakeGameValue(name, (int)Stats.Get(name)!);
        }
    }

    public void UpdatePrimaryStats()
    {
        var diff = PrimaryBonusDiff();
        for (int i = 0; i < HeroStats.PrimaryNames.Length; i++)
        {
            var name = HeroStats.PrimaryNames[i];
            var value = BaseStats[name] + diff[i];
            Stats.Set(name, WrapPrimaryAttribute(value));
            GameStats[name] = MakeGameValue(name, WrapPrimaryAttribute(value));
        }
    }

    public void UpdatePrimaryAttribute(string name, int value)
    {
        if (Array.IndexOf(HeroStats.PrimaryNames, name) < 0) return;
        var ranges = V.DataRanges[name];
        value = Math.Min((int)ranges[1], Math.Max((int)ranges[0], value));
        var diff = value - (int)Stats.Get(name)!;
        Stats.Set(name, value);
        BaseStats[name] = WrapPrimaryAttribute(BaseStats[name] + diff);
        GameStats[name] = MakeGameValue(name, value);
    }

    private int[] PrimaryBonusDiff()
    {
        var diff = new int[4];
        foreach (var artifact in Equipment.Values)
        {
            if (artifact != null && V.ArtifactStats.TryGetValue(artifact, out var bonus))
                for (int i = 0; i < 4; i++) diff[i] += bonus[i];
        }
        return diff;
    }

    public static int WrapPrimaryAttribute(int value) => ((value % 256) + 256) % 256;

    public int MakeGameValue(string name, int value)
    {
        if (Array.IndexOf(HeroStats.PrimaryNames, name) < 0) return value;
        var gr = V.PrimaryAttributeGameRanges[name]; double minv = gr[0], maxv = gr[1], overflow = gr[2];
        if (value < minv || value > maxv)
            value = (value < minv || value >= overflow) ? (int)minv : (int)maxv;
        return value;
    }

    public long LevelFromExperience()
    {
        var order = V.ExperienceLevels.OrderByDescending(kv => kv.Key);
        foreach (var kv in order) if (kv.Value <= Stats.Exp) return kv.Key;
        return 0;
    }

    public long ExperienceFromLevel()
    {
        if (V.ExperienceLevels.TryGetValue(Stats.Level, out var value))
        {
            var next = V.ExperienceLevels.TryGetValue(Stats.Level + 1, out var n) ? n : long.MaxValue;
            if (value <= Stats.Exp && Stats.Exp < next) return Stats.Exp;
            return value;
        }
        return Stats.Level == 0 ? 0 : -1;
    }

    public int MaxSpellPoints()
    {
        var value = 10 * GameStats["knowledge"];
        var intel = Skills.FirstOrDefault(s => s.Name == "Intelligence");
        if (intel != null && V.DataRanges.TryGetValue("Intelligence", out var mult))
        {
            var idx = V.SkillLevels.IndexOf(intel.Level);
            if (idx >= 0 && idx < mult.Length) value = (int)Math.Round(value * mult[idx]);
        }
        return value;
    }

    /// <summary>Flattens all editable property values for search matching.</summary>
    public IEnumerable<KeyValuePair<string, string>> FlattenForSearch()
    {
        yield return new("name", Name);
        yield return new("faction", Profile.FormatFaction(V));
        yield return new("status", Profile.FormatStatus());
        foreach (var n in HeroStats.PrimaryNames.Concat(new[] { "exp", "level", "movement_left", "movement_total", "mana_left", "spellbook", "ballista", "ammo", "tent" }))
            yield return new("stats", Stats.Get(n)?.ToString() ?? "");
        foreach (var s in Skills) { yield return new("skill", s.Name); yield return new("skills", s.Name); }
        foreach (var a in Army) if (a.Name != null) { yield return new("army", a.Name); }
        foreach (var a in Equipment.Values) if (a != null) yield return new("artifact", a);
        foreach (var a in Inventory) if (a != null) yield return new("artifact", a);
        foreach (var s in Spells) { yield return new("spell", s); yield return new("spells", s); }
    }

    public bool Matches(IEnumerable<string> texts, IDictionary<string, List<string>> keywords)
    {
        var flat = FlattenForSearch().ToList();
        foreach (var t in texts)
            if (!flat.Any(kv => kv.Value.Contains(t, StringComparison.OrdinalIgnoreCase))) return false;
        foreach (var kv in keywords)
        {
            var key = kv.Key.ToLowerInvariant();
            if (key == "skill") key = "skills";
            if (key == "spell") key = "spells";
            foreach (var value in kv.Value)
            {
                var needle = value.ToLowerInvariant();
                var found = flat.Any(f => (f.Key == key || f.Key == key.TrimEnd('s')) && f.Value.Contains(needle, StringComparison.OrdinalIgnoreCase));
                if (!found) return false;
            }
        }
        return true;
    }
}

public sealed class Town : NamedEntity
{
    public TownProfile Profile = new();
    public ArmyStack[] Army = new ArmyStack[7];
    // HoTA 1.8 stores two 64-bit building masks after the name: which buildings exist now, and
    // which are available (upgrades replace their base stage in the first mask but stay listed in
    // the second). BuildingsOff is the offset of the first mask inside the record, -1 when absent.
    public long Buildings, BuildingsAvail;
    public int BuildingsOff = -1;

    public Town(string name, VersionData v)
    {
        Name = name; V = v; VersionKey = v.Key;
        for (int i = 0; i < Army.Length; i++) Army[i] = new ArmyStack();
    }

    public override EntitySnapshot CurrentSnapshot()
    {
        var s = new EntitySnapshot();
        s.Army = Army.Select(a => a.Clone()).ToArray();
        s.Buildings = Buildings;
        s.BuildingsAvail = BuildingsAvail;
        return s;
    }

    public void Serialize()
    {
        Bytes = Sections.SerializeArmy(V, "town", Army, Bytes, Original.Army, Bytes0);
        if (BuildingsOff >= 0 && BuildingsOff + 16 <= Bytes.Length)
        {
            Array.Copy(ByteUtil.ItoBytes((ulong)Buildings, 8), 0, Bytes, BuildingsOff, 8);
            Array.Copy(ByteUtil.ItoBytes((ulong)BuildingsAvail, 8), 0, Bytes, BuildingsOff + 8, 8);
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
    private static readonly int[][] BuildingChains =
    {
        new[] { 0, 1, 2, 3, 4 },      // mage guild levels
        new[] { 7, 8, 9 },            // fort, citadel, castle
        new[] { 10, 11, 12, 13 },     // village hall, town hall, city hall, capitol
    };

    private static List<int> BuildingChain(int bit)
    {
        foreach (var c in BuildingChains) if (Array.IndexOf(c, bit) >= 0) return c.ToList();
        if (bit >= 30 && bit <= 36) return new List<int> { bit, bit + 7 };     // dwelling and upgrade
        if (bit >= 37 && bit <= 43) return new List<int> { bit - 7, bit };
        return new List<int> { bit };
    }

    /// <summary>The exclusive-stage group a bit belongs to: guild levels, hall levels, fort stages, or a
    /// dwelling together with its upgrade. Any other bit forms a group of one. The building tree uses
    /// this to hang a building under the stage below it rather than under one of its side premises.</summary>
    public static List<int> BuildingChainOf(int bit) => BuildingChain(bit);

    /// <summary>Whether a building stands in the town: its own flag is set, or a later stage of its own
    /// exclusive group is. Reaching 魔法行会 4 or an upgraded dwelling clears the lower stage out of the
    /// save, yet that stage was certainly built, and anything asking "is this missing?" has to know that.
    /// The chains are ordered from the cheapest stage up, so only the stages after this one count.</summary>
    public static bool Standing(long mask, int bit) => ReplacedBy(mask, bit) >= 0 || (mask >> bit & 1L) != 0;

    /// <summary>The stage that took this one's place, or -1 when nothing did. Used to tell the user which
    /// building to clear when they uncheck a stage the save no longer carries on its own.</summary>
    public static int ReplacedBy(long mask, int bit)
    {
        if (bit < 0 || bit > 63 || (mask >> bit & 1L) != 0) return -1;
        var chain = BuildingChain(bit);
        int at = chain.IndexOf(bit);
        for (int i = at + 1; i < chain.Count; i++)
            if ((mask >> chain[i] & 1L) != 0) return chain[i];
        return -1;
    }

    /// <summary>Build or demolish one building, keeping upgrade chains consistent. A user who clears
    /// an upgraded stage on purpose gets the stage below back, which is what the game stores; a
    /// demolition forced by a missing prerequisite (`stepDown: false`) really takes the building away,
    /// otherwise the status line would promise a removal that did not happen.</summary>
    public void SetBuilding(int bit, bool built, bool stepDown = true)
    {
        if (bit < 0 || bit > 63) return;
        var chain = BuildingChain(bit);
        int at = chain.IndexOf(bit);
        if (built)
        {
            Buildings |= 1L << bit;
            BuildingsAvail |= 1L << bit;
            for (int i = 0; i < at; i++) Buildings &= ~(1L << chain[i]);
        }
        else
        {
            Buildings &= ~(1L << bit);
            for (int i = at + 1; i < chain.Count; i++) Buildings &= ~(1L << chain[i]);
            if (at > 0 && stepDown) Buildings |= 1L << chain[at - 1];
        }
    }
}

/// <summary>One player's resources: the seven amounts the game shows in its top bar, in that order
/// (wood, mercury, ore, sulfur, crystal, gems, gold). The save keeps them as seven little-endian
/// dwords, one block per player, packed in a fixed-size record; the players follow each other in
/// game order, so the whole set is found by locating one block and stepping by the record size.
/// A player is never renamed or reordered here, so the list index is the number the game shows.</summary>
public sealed class Player
{
    public const int Count = 7;
    public const int BlockSize = 4 * Count;

    /// <summary>Field names in save order; the GUI uses them to build labels and editors.</summary>
    public static readonly string[] ResourceKeys = { "wood", "mercury", "ore", "sulfur", "crystal", "gems", "gold" };

    public int Index;                       // 1-based number, as in the game
    public int Offset;                      // where the seven dwords sit in the uncompressed save body
    public int[] Values = new int[Count];

    private int[] Original = new int[Count];

    public string Name => I18n.TF("Player {0}", Index);
    public int[] Clone() => (int[])Values.Clone();
    public void MarkSaved() => Original = Clone();
    public bool IsChanged() => !Values.SequenceEqual(Original);
    public long Total() { long t = 0; foreach (var v in Values) t += v; return t; }

    public void Set(int i, int value)
    {
        if (i < 0 || i >= Count) return;
        Values[i] = Math.Clamp(value, 0, int.MaxValue);
    }

    /// <summary>Reads and validates one block: the six minerals are kept small and gold stays in the
    /// range a game reaches, which is what tells a real block from seven numbers that merely look
    /// like one. Round multiples of 65536 are the mark of a block read at a wrong alignment.</summary>
    public static bool ReadValues(byte[] raw, int offset, out int[] values)
    {
        values = Array.Empty<int>();
        if (offset < 0 || offset + BlockSize > raw.Length) return false;
        var v = new int[Count];
        for (int i = 0; i < Count; i++)
        {
            uint u = 0;
            for (int b = 0; b < 4; b++) u |= (uint)raw[offset + i * 4 + b] << (8 * b);
            v[i] = (int)u;
        }
        if (v[6] > 20000000) return false;
        for (int i = 0; i < 6; i++) if (v[i] > 65535) return false;
        if (v[6] != 0 && v[6] % 65536 == 0) return false;
        values = v;
        return true;
    }

    public void ApplyTo(byte[] raw)
    {
        for (int i = 0; i < Count; i++)
        {
            var bytes = ByteUtil.ItoBytes((uint)Values[i], 4);
            Array.Copy(bytes, 0, raw, Offset + i * 4, 4);
        }
    }

    public bool IsPatched(byte[] raw)
    {
        if (!ReadValues(raw, Offset, out var v)) return false;
        return v.SequenceEqual(Values);
    }
}

