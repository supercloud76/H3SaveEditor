using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace H3SaveEditor.Core;

public sealed class Savefile
{
    public string Filename;
    public byte[] Raw = Array.Empty<byte>(), Raw0 = Array.Empty<byte>();
    public string Latin = "";
    public string VersionKey = "", VersionName = "";
    public VersionData V = null!;
    public List<KeyValuePair<string, string>> MapData = new();
    public long Size;
    public int USize;
    public DateTime Modified;
    public List<Hero> Heroes = new();
    public List<Town> Towns = new();
    public List<Player> Players = new();
    public bool AbNewFormat;

    private static readonly Regex NameStripHero =
        new(@"^(?!\xFF+\x00+$)([\x1A-\xFF]+)\x00+$", RegexOptions.Singleline);
    private static readonly Regex NameStripTown =
        new(@"^(?!\xFF+\x00+$)([\x1A-\x2B\x2D-\x5D\x5F-\xFE]+)", RegexOptions.Singleline);
    private static readonly Regex ControlStrip =
        new(@"[\x01-\x08\x0B\x0C\x0E-\x1F]", RegexOptions.Singleline);

    public Savefile(string filename, bool parse = true)
    {
        Filename = filename;
        Read(parse);
    }

    // ---------------- gzip ----------------

    public static byte[] Gunzip(byte[] data)
    {
        if (data.Length < 10 || data[0] != 0x1F || data[1] != 0x8B || data[2] != 8)
            throw new InvalidDataException(I18n.T("Not a gzip file"));
        int pos = 10;
        byte flags = data[3];
        if ((flags & 4) != 0)
        {
            if (pos + 2 > data.Length) throw new InvalidDataException(I18n.T("Invalid gzip header"));
            int xlen = data[pos] | (data[pos + 1] << 8);
            pos += 2;
            if (xlen > data.Length - pos) throw new InvalidDataException(I18n.T("Invalid gzip header"));
            pos += xlen;
        }
        foreach (byte flag in new byte[] { 8, 16 })
            if ((flags & flag) != 0)
            {
                while (pos < data.Length && data[pos] != 0) pos++;
                if (pos == data.Length) throw new InvalidDataException(I18n.T("Invalid gzip header"));
                pos++;
            }
        if ((flags & 2) != 0) pos += 2;
        if (pos > data.Length - 8) throw new InvalidDataException(I18n.T("Invalid gzip header"));
        using var ms = new MemoryStream();
        using var inner = new MemoryStream(data, pos, data.Length - pos, writable: false);
        using (var ds = new DeflateStream(inner, CompressionMode.Decompress, leaveOpen: true))
        {
            var buf = new byte[1 << 16];
            int n;
            try { while ((n = ds.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n); }
            catch (InvalidDataException)
            {
                throw new InvalidDataException(I18n.T("Compressed file ended before the end-of-stream marker was reached"));
            }
        }
        long trailerPos = inner.Position;
        if (data.Length - trailerPos < 8)
            throw new InvalidDataException(I18n.T("Compressed file ended before the end-of-stream marker was reached"));
        return ms.ToArray();
    }

    public static byte[] Gzip(byte[] raw)
    {
        using var ms = new MemoryStream();
        using (var gs = new GZipStream(ms, CompressionMode.Compress, leaveOpen: true))
            gs.Write(raw);
        return ms.ToArray();
    }

    // ---------------- read ----------------

    public void Read(bool parse = true)
    {
        var fileBytes = File.ReadAllBytes(Filename);
        Size = fileBytes.Length;
        Raw = Raw0 = Gunzip(fileBytes);
        USize = Raw.Length;
        Latin = ByteUtil.ToLatin1(Raw);
        MapData = new List<KeyValuePair<string, string>>();
        Heroes = new List<Hero>();
        Towns = new List<Town>();
        Players = new List<Player>();
        DetectVersion();
        ParseMetadata();
        if (parse)
        {
            PopulateHeroes();
            PopulateTowns();
            ParseHeroes();
            LinkTownHeroes();
            PopulatePlayers();
        }
        UpdateInfo();
    }

    public void DetectVersion()
    {
        var magicHc = GameData.Versions["hc"].MagicRegex!;
        if (!magicHc.Match(Latin, 0).Success)
            throw new InvalidDataException(I18n.T("Not recognized as Heroes3 savefile."));
        foreach (var key in new[] { "roe", "ab", "sod", "hc", "hota" })
        {
            var d = GameData.Versions[key];
            if (key == "hc")
            {
                var magic = ByteUtil.FromLatin1(d.DetectMagic);
                if (Raw.Length >= magic.Length)
                {
                    bool ok = true;
                    for (int i = 0; i < magic.Length; i++) if (Raw[i] != magic[i]) { ok = false; break; }
                    if (ok) { VersionKey = "hc"; break; }
                }
                continue;
            }
            if (d.DetectByteRanges.Count == 0) continue;
            bool match = true;
            foreach (var kv in d.DetectByteRanges)
            {
                int pos = GameData.BytePositions.TryGetValue(kv.Key, out var pp) ? pp : -1;
                if (pos < 0 || pos >= Raw.Length) { match = false; break; }
                int value = Raw[pos];
                if (kv.Value[0] >= 0 && value < kv.Value[0]) { match = false; break; }
                if (kv.Value[1] >= 0 && value > kv.Value[1]) { match = false; break; }
            }
            if (match)
            {
                if (key == "hota")
                {
                    int minor = Raw[GameData.BytePositions["version_minor"]];
                    VersionKey = minor < 0x0A ? "hota/" + minor : "hota";
                }
                else VersionKey = key;
                break;
            }
        }
        if (string.IsNullOrEmpty(VersionKey))
            throw new InvalidDataException(I18n.T("Not recognized as Heroes3 savefile of any supported game version."));
        // The building rules the program shows have to be the ones that game uses, not the newest
        // book: the same town can need different premises in HotA and in the original games.
        GameData.ApplySaveVersion(VersionKey);
        VersionName = VersionKey.Split('/')[0];
        V = GameData.Get(VersionKey);
        if (VersionName == "ab")
        {
            AbNewFormat = V.AbNewFormatDefault;
            if (!AbNewFormat) V = V.CloneForAbOldFormat();
        }
    }

    public void ParseMetadata()
    {
        int len = Math.Min(Latin.Length, 2048);
        var m = V.HeaderRegex!.Match(Latin, 0, len);
        if (!m.Success) return;
        int namePos = m.Groups["name"].Index;
        int cpos = namePos;
        int difficulty = -1;
        foreach (var (label, clen) in new[] { ("name", 2), ("desc", 2) })
        {
            try
            {
                int nlen = (int)ByteUtil.Bytoi(ByteUtil.Slice(Raw, cpos, clen));
                var nraw = ByteUtil.Slice(Raw, cpos + clen, nlen);
                cpos += clen + nlen;
                if (nraw.Length > 0 && nraw.Any(b => b == 0)) continue;
                var text = ByteUtil.DecodeText(nraw);
                text = ControlStrip.Replace(text, "");
                SetMapData(label, text);
            }
            catch { }
        }
        // The game difficulty (0-4) follows the description; a damaged map block leaves it unset.
        if (cpos < Raw.Length && Raw[cpos] <= 4) difficulty = Raw[cpos];
        SetMapData("game", V.Title);
        if (namePos - 6 >= 0)
        {
            // The embedded MapBasicInfo header sits just before the map-name length: a playable
            // flag at -6, the edge length at -5, a two-level flag at -1 (the original h3sed reads
            // the same fields). The offsets are anchored to the start of the name block: the text
            // cursor has already moved past the description by here, so it must not be used.
            SetMapData("levels", (Raw[namePos - 1] != 0 ? 2 : 1).ToString());
            // Bytoi on its own reads to the end of the buffer, so the four bytes are sliced out first.
            try { SetMapData("size", ByteUtil.Bytoi(ByteUtil.Slice(Raw, namePos - 5, 4)).ToString()); } catch { }
        }
        if (difficulty >= 0)
            SetMapData("difficulty", new[] { "Easy", "Normal", "Hard", "Expert", "Impossible" }[difficulty]);
        SetMapData("version", FormatVersionBytes());
        FindDateCounters();
    }

    /// <summary>The numeric game build the save was written by, as "44.11". The same byte pair
    /// that picks the version key holds the build number; classic saves only ever carry the
    /// build their version was detected by, so the number is shown whenever both are present.</summary>
    public string FormatVersionBytes()
    {
        try
        {
            // Both are single bytes; Bytoi would keep reading past them to the end of the buffer.
            int major = Raw[GameData.BytePositions["version_major"]];
            int minor = Raw[GameData.BytePositions["version_minor"]];
            return major > 0 ? major + "." + minor : "";
        }
        catch { return ""; }
    }

    /// <summary>Days/weeks/months of in-game time, read at the one place a save carries them:
    /// the 10-byte record 00 08 FF FF FF FF FF 7F 00 02 followed by day, week-of-month and month
    /// as big-endian 16-bit values (the counter record is written high byte first, unlike the
    /// rest of the file). Verified against 35 daily saves whose dates match their names, and
    /// unique in every sample; a save without the record exactly once shows no date.</summary>
    private void FindDateCounters()
    {
        byte[] anchor = { 0x00, 0x08, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x7F, 0x00, 0x02 };
        int found = -1, hits = 0;
        for (int i = 0; i + anchor.Length + 6 <= Raw.Length; i++)
        {
            bool match = true;
            for (int j = 0; j < anchor.Length; j++)
                if (Raw[i + j] != anchor[j]) { match = false; break; }
            if (!match) continue;
            hits++;
            found = i;
            if (hits > 1) return;
        }
        if (hits != 1) return;
        int p = found + anchor.Length;
        uint day = (uint)((Raw[p] << 8) | Raw[p + 1]);
        uint week = (uint)((Raw[p + 2] << 8) | Raw[p + 3]);
        uint month = (uint)((Raw[p + 4] << 8) | Raw[p + 5]);
        SetMapData("day", day.ToString());
        SetMapData("week", week.ToString());
        SetMapData("month", month.ToString());
    }

    /// <summary>How far the Grail has been claimed: heroes carrying the artifact, and towns with
    /// their grail building standing. Either half can be zero on its own, which is how the game
    /// stores a grail dug up but not yet delivered, or delivered to a town without a museum.</summary>
    public (int heroes, int towns) GrailCounts()
    {
        int heroes = Heroes.Count(h => h.Equipment.Values.Any(v => v == "The Grail"));
        int towns = 0;
        foreach (var t in Towns)
        {
            int race = t.Profile.Type ?? -1;
            int bit = GameData.TownBuildings.GrailBit(race);
            if (bit >= 0 && Town.Standing(t.Buildings, bit, race)) towns++;
        }
        return (heroes, towns);
    }

    private void SetMapData(string key, string value)
    {
        MapData.RemoveAll(kv => kv.Key == key);
        MapData.Add(new(key, value));
    }

    public string GetMapData(string key) => MapData.FirstOrDefault(kv => kv.Key == key).Value ?? "";

    // ---------------- heroes ----------------

    public void PopulateHeroes()
    {
        var heroRegex = V.HeroRegex!;
        var equipRegex = V.EquipmentRegex!;
        var heroes = new List<Hero>();
        int pos = 30000;
        bool any = false;
        while (pos < Latin.Length)
        {
            Match m;
            if (!any) m = heroRegex.Match(Latin, pos);
            else
            {
                int window = Math.Min(5000, Latin.Length - pos);
                if (window <= 0) break;
                m = heroRegex.Match(Latin, pos, window);
            }
            if (!m.Success) break;
            int start = m.Index, end = m.Index + m.Length;
            var nm = NameStripHero.Match(m.Groups["name"].Value);
            if (nm.Success && equipRegex.Match(m.Groups["equipment"].Value).Success)
            {
                var name = ByteUtil.DecodeText(ByteUtil.FromLatin1(nm.Groups[1].Value));
                var hero = new Hero(name, V);
                hero.SetFileData(ByteUtil.Slice(Raw, start, end - start), heroes.Count, start, end);
                heroes.Add(hero);
                pos = end;
                any = true;
            }
            else pos = start + 1;
        }
        heroes.Sort((a, b) =>
        {
            int c = string.Compare(a.Name.ToLowerInvariant(), b.Name.ToLowerInvariant(), StringComparison.Ordinal);
            if (c != 0) return c;
            if (a.NameCounter != b.NameCounter) return a.NameCounter.CompareTo(b.NameCounter);
            return a.Index.CompareTo(b.Index);
        });
        var counts = new Dictionary<string, int>();
        foreach (var h in heroes) counts.TryGetValue(h.Name, out var c);
        foreach (var h in heroes) counts[h.Name] = counts.GetValueOrDefault(h.Name) + 1;
        for (int i = heroes.Count - 1; i >= 0; i--)
        {
            var h = heroes[i];
            if (counts.TryGetValue(h.Name, out var n) && n > 1) { h.NameCounter = n; counts[h.Name] = n - 1; }
        }
        Heroes = heroes;
    }

    public void ParseHeroes()
    {
        foreach (var hero in Heroes)
        {
            hero.Stats = Sections.ParseStats(V, hero.Bytes);
            hero.Skills = Sections.ParseSkills(V, hero.Bytes);
            hero.Army = Sections.ParseArmy(V, "hero", hero.Bytes, hero.ExtraIds);
            hero.Equipment = Sections.ParseEquipment(V, hero.Bytes, hero.ExtraIds);
            hero.Inventory = Sections.ParseInventory(V, hero.Bytes, hero.ExtraIds);
            hero.Spells = Sections.ParseSpells(V, hero.Bytes);
            hero.Profile = Sections.ParseProfile(V, Raw, hero.Bytes, hero.SpanStart);
            hero.EnsurePrimaryStats(force: true);
            hero.MarkSaved();
        }
    }

    public void LinkTownHeroes()
    {
        var byLocation = new Dictionary<(int, int, int), Town>();
        foreach (var t in Towns)
            if (t.Profile.X != null && t.Profile.Y != null && t.Profile.Z != null)
                byLocation[(t.Profile.X.Value, t.Profile.Y.Value, t.Profile.Z.Value)] = t;
        foreach (var hero in Heroes)
        {
            if (hero.Profile.X == null || hero.Profile.Y == null || hero.Profile.Z == null) continue;
            var key = (hero.Profile.X.Value, hero.Profile.Y.Value, hero.Profile.Z.Value);
            if (byLocation.TryGetValue(key, out var town))
            {
                hero.Profile.Town = town;
                if (hero.Profile.OnMap != null && hero.Profile.OnMap != 0) town.Profile.VisitingHero = hero;
                else town.Profile.GarrisonHero = hero;
                town.MarkSaved();
                hero.MarkSaved();
            }
        }
    }

    // ---------------- towns ----------------

    public void PopulateTowns()
    {
        var ranges = V.DataRanges;
        int minLen = (int)ranges["town.bytelen"][0], maxLen = (int)ranges["town.bytelen"][1];
        int townsMax = (int)ranges["town.count"][1], nameMax = (int)ranges["town.namelen"][1];
        var townRegex = V.TownRegex!;

        int pos = 30000;
        int maxPos = Raw.Length;
        if (Heroes.Count > 0)
        {
            var firstHero = Heroes.OrderBy(h => h.Index).First();
            maxPos = firstHero.SpanStart;
            int firstHeroStart = firstHero.SpanStart - (firstHero.Profile.Biography.Length > 0 ? ByteUtil.FromLatin1(firstHero.Profile.Biography).Length : 0);
            pos = firstHeroStart - townsMax * maxLen - 100;
            if (pos < 0) pos = 0;
        }

        var towns = new List<Town>();
        while (true)
        {
            pos += 1;
            if (pos >= Latin.Length) break;
            var m = townRegex.Match(Latin, pos);
            if (!m.Success) break;
            int townStart = m.Index;
            if (townStart + minLen > maxPos) break;

            int nameLen = (int)ByteUtil.Bytoi(ByteUtil.Slice(Raw, m.Groups["name_len"].Index, 2));
            string name;
            int nameRawLen;
            if (nameLen == 0 && minLen == maxLen)
            {
                var sm = NameStripTown.Match(m.Groups["name"].Value);
                if (!sm.Success) { pos = townStart; continue; }
                nameRawLen = sm.Groups[1].Value.Length; // Latin1 text: one char per byte
                name = ByteUtil.DecodeText(ByteUtil.FromLatin1(sm.Groups[1].Value));
                nameLen = nameRawLen;
            }
            else
            {
                int nameOff = m.Groups["name"].Index;
                var nameRaw = ByteUtil.Slice(Raw, nameOff, Math.Min(nameLen, Math.Max(0, Raw.Length - nameOff)));
                var sm = NameStripTown.Match(ByteUtil.ToLatin1(nameRaw));
                if (!sm.Success) { pos = townStart; continue; }
                // Given length counts bytes, exceeding the character count for CJK names.
                nameRawLen = sm.Groups[1].Value.Length;
                name = ByteUtil.DecodeText(ByteUtil.FromLatin1(sm.Groups[1].Value));
            }
            if (nameLen != nameRawLen || nameLen > nameMax) { pos = townStart; continue; }

            var armyNamesGroup = ByteUtil.FromLatin1(m.Groups["army_names"].Value);
            var armyCountsGroup = ByteUtil.FromLatin1(m.Groups["army_counts"].Value);
            bool namesBlank = armyNamesGroup.All(b => b == 0xFF);
            bool countsBlank = armyCountsGroup.All(b => b == 0x00 || b == 0xFF);
            if (namesBlank != countsBlank) { pos = townStart; continue; }

            var army = new ArmyStack[(int)ranges["army"][1]];
            bool skip = false;
            for (int i = 0; i < army.Length; i++)
            {
                army[i] = new ArmyStack();
                var nameBytes = ByteUtil.Slice(Raw, m.Groups["army_names"].Index + i * 4, 4);
                var countBytes = ByteUtil.Slice(Raw, m.Groups["army_counts"].Index + i * 4, 4);
                bool nameBlank = nameBytes.All(b => b == 0xFF);
                bool countZero = countBytes.All(b => b == 0x00);
                if (nameBlank)
                {
                    if (countZero) continue;
                    skip = true; break;
                }
                if (nameBytes.All(b => b == 0x00) && countZero) continue;
                uint creatureId = ByteUtil.Bytoi(nameBytes);
                uint count = ByteUtil.Bytoi(countBytes);
                if (count == 0 || !V.IdToCreature.TryGetValue(creatureId, out var creature)) { skip = true; break; }
                army[i].Name = creature;
                army[i].Count = count;
            }
            if (skip) { pos = townStart; continue; }

            if (towns.Count > 0)
            {
                int uncertainty = minLen + nameMax < maxLen ? maxLen - minLen : 0;
                if (townStart > towns[^1].SpanEnd + 1 + uncertainty)
                {
                    if (towns.Count == 1) towns.RemoveAt(0);
                    else break;
                }
            }

            if (towns.Count == 1 && townStart != towns[^1].SpanEnd + 1)
            {
                if (minLen + nameMax < maxLen)
                {
                    var prev = towns[^1];
                    var prevSpan = (prev.SpanStart, townStart);
                    int prevBytesLen = prevSpan.Item2 - prevSpan.Item1;
                    prev.SetFileData(ByteUtil.Slice(Raw, prevSpan.Item1, prevBytesLen), prev.Index, prevSpan.Item1, prevSpan.Item2);
                    prev.MarkSaved();
                    minLen = prevBytesLen - prev.Name.Length;
                    maxLen = minLen + nameMax;
                }
            }

            var town = new Town(name, V);
            town.Profile.Faction = m.Groups["faction"].Value[0];
            town.Profile.Type = m.Groups["type"].Value[0];
            town.Profile.X = m.Groups["x"].Value[0];
            town.Profile.Y = m.Groups["y"].Value[0];
            town.Profile.Z = m.Groups["z"].Value[0];
            town.Army = army;
            int townBytesLen = minLen + (minLen == maxLen ? 0 : nameLen);
            town.SetFileData(ByteUtil.Slice(Raw, townStart, Math.Min(townBytesLen, Raw.Length - townStart)), towns.Count, townStart, townStart + townBytesLen);
            // HoTA 1.8 keeps two 64-bit building masks behind the name: what stands now, and what
            // the map offers. Only its 567-byte town record has them; earlier versions differ.
            if (V.DataRangeInt("town.bytelen", 0) == 567)
            {
                int masksOff = m.Groups["name"].Index + nameLen + 89 - townStart;
                if (masksOff >= 0 && masksOff + 16 <= town.Bytes.Length)
                {
                    town.Buildings = ByteUtil.Bytoi64(ByteUtil.Slice(town.Bytes, masksOff, 8));
                    town.BuildingsAvail = ByteUtil.Bytoi64(ByteUtil.Slice(town.Bytes, masksOff + 8, 8));
                    town.BuildingsOff = masksOff;
                }
            }
            town.MarkSaved();
            towns.Add(town);
            pos = town.SpanEnd - 1;
        }

        towns.Sort((a, b) =>
        {
            int c = string.Compare(a.Name.ToLowerInvariant(), b.Name.ToLowerInvariant(), StringComparison.Ordinal);
            if (c != 0) return c;
            if (a.NameCounter != b.NameCounter) return a.NameCounter.CompareTo(b.NameCounter);
            return a.Index.CompareTo(b.Index);
        });
        var counts = new Dictionary<string, int>();
        foreach (var t in towns) counts[t.Name] = counts.GetValueOrDefault(t.Name) + 1;
        for (int i = towns.Count - 1; i >= 0; i--)
        {
            var t = towns[i];
            if (counts.TryGetValue(t.Name, out var n) && n > 1) { t.NameCounter = n; counts[t.Name] = n - 1; }
        }
        Towns = towns;
    }

    // ---------------- write ----------------

    // ---------------- players ----------------

    /// <summary>Record strides seen in real saves, best first; a map written by a different engine
    /// version packs its player records with a different stride.</summary>
    private static readonly int[] PlayerStrides = { 149, 148, 150, 147, 151, 153, 145, 137 };

    /// <summary>Locate the resource blocks of all players.
    ///
    /// The save has no index that names this array, so it is found by its shape: every player record
    /// ends with filler (a long run of 0xFF in HotA saves, of 0x00 in the older ones) and the seven
    /// resource numbers follow it immediately, then the next player's record starts exactly one
    /// record later. So a candidate is any plausible block that sits right after such a filler run,
    /// and the array is the longest chain of plausible blocks with a constant gap between them.
    ///
    /// Verified against the game's own numbers: the first block of the chain is the player shown in
    /// the game's top bar, and building a hut between two saved days moves exactly the wood and gold
    /// of that one player in the next day's file.</summary>
    public void PopulatePlayers()
    {
        Players = new List<Player>();
        var raw = Raw;
        var starts = new List<int>();
        int pos = 0;
        while (pos < raw.Length - Player.BlockSize)
        {
            byte c = raw[pos];
            int end = pos;
            while (end < raw.Length && raw[end] == c) end++;
            if (end - pos >= 40 && (c == 0x00 || c == 0xFF))
                // A block can start a few bytes into the filler when the record has a short tail.
                for (int off = end; off <= end + 3; off++)
                    if (Player.ReadValues(raw, off, out _)) { starts.Add(off); break; }
            pos = end;
        }

        (int Start, int Stride, int Rich, int Last, long Gold)? best = null, any = null;
        foreach (int stride in PlayerStrides)
        {
            foreach (int start in starts)
            {
                int rich = 0, last = -1, n = 0;
                long gold = 0;
                while (n < 16 && Player.ReadValues(raw, start + stride * n, out var v))
                {
                    bool nonZero = false;
                    foreach (var x in v) if (x != 0) { nonZero = true; break; }
                    if (v[6] >= 1000) rich++;
                    if (nonZero) last = n;
                    gold += v[6];
                    n++;
                }
                if (rich == 0) continue;
                var cand = (start, stride, rich, last, gold);
                if (best == null || cand.Item3 > best.Value.Item3 ||
                    (cand.Item3 == best.Value.Item3 && cand.Item5 > best.Value.Item5)) best = cand;
                if (any == null) any = cand;
            }
            // Two players with real gold is the mark of a genuine array; anything less is only used
            // if no stride produced one, so a small map with one player still works.
            if (best != null && best.Value.Item3 >= 2) break;
        }
        var chosen = best is { Item3: >= 2 } ? best : any;
        if (chosen == null) return;
        for (int i = 0; i <= chosen.Value.Item4; i++)
        {
            if (!Player.ReadValues(raw, chosen.Value.Start + chosen.Value.Item2 * i, out var values)) break;
            var player = new Player { Index = i + 1, Offset = chosen.Value.Start + chosen.Value.Item2 * i, Values = values };
            player.MarkSaved();
            Players.Add(player);
        }
    }

    public void Patch(byte[] bytes, int spanStart, int spanEnd)
    {
        if (bytes == null || bytes.Length == 0 || spanEnd <= spanStart) return;
        var raw = new byte[spanStart + bytes.Length + Math.Max(0, Raw.Length - spanEnd)];
        Array.Copy(Raw, 0, raw, 0, spanStart);
        Array.Copy(bytes, 0, raw, spanStart, bytes.Length);
        if (Raw.Length > spanEnd) Array.Copy(Raw, spanEnd, raw, spanStart + bytes.Length, Raw.Length - spanEnd);
        Raw = raw;
        Latin = ByteUtil.ToLatin1(Raw);
        USize = Raw.Length;
    }

    public void Realize()
    {
        foreach (var hero in Heroes) if (hero.IsChanged()) hero.Serialize();
        foreach (var hero in Heroes) Patch(hero.Bytes, hero.SpanStart, hero.SpanEnd);
        foreach (var town in Towns) if (town.IsChanged()) town.Serialize();
        foreach (var town in Towns) Patch(town.Bytes, town.SpanStart, town.SpanEnd);
        // Last, and written straight into Raw: a resource block sits outside every hero and town
        // record, so patching those first cannot move or overwrite it.
        foreach (var player in Players) if (player.IsChanged()) player.ApplyTo(Raw);
    }

    public void Write(string? filename = null)
    {
        filename ??= Filename;
        var dir = Path.GetDirectoryName(filename);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllBytes(filename, Gzip(Raw));
        Raw0 = (byte[])Raw.Clone();
        UpdateInfo(filename);
        foreach (var hero in Heroes) if (hero.IsPatched(Raw)) hero.MarkSaved();
        foreach (var town in Towns) if (town.IsPatched(Raw)) town.MarkSaved();
        foreach (var player in Players) if (player.IsPatched(Raw)) player.MarkSaved();
    }

    public void WriteRanges(IEnumerable<(int Start, int End)> spans, string? filename = null)
    {
        filename ??= Filename;
        var raw = (byte[])Raw0.Clone();
        foreach (var (start, end) in spans)
        {
            var piece = ByteUtil.Slice(Raw, start, end - start);
            var nr = new byte[start + piece.Length + Math.Max(0, raw.Length - end)];
            Array.Copy(raw, 0, nr, 0, start);
            Array.Copy(piece, 0, nr, start, piece.Length);
            if (raw.Length > end) Array.Copy(raw, end, nr, start + piece.Length, raw.Length - end);
            raw = nr;
        }
        File.WriteAllBytes(filename, Gzip(raw));
        Raw0 = raw;
        UpdateInfo(filename);
        foreach (var hero in Heroes)
            if (spans.Any(sp => hero.SpanStart >= sp.Start && hero.SpanEnd < sp.End) && hero.IsPatched(Raw0)) hero.MarkSaved();
    }

    public bool IsChanged() => !Raw.SequenceEqual(Raw0);

    public void UpdateInfo(string? filename = null)
    {
        filename ??= Filename;
        try
        {
            var fi = new FileInfo(filename);
            if (fi.Exists) { Modified = fi.LastWriteTime; Size = fi.Length; }
        }
        catch { }
        USize = Raw.Length;
    }

    public IEnumerable<Hero> FindHeroes(IEnumerable<string> texts, IDictionary<string, List<string>> keywords) =>
        Heroes.Where(h => h.Matches(texts, keywords));

    /// <summary>Creates a same-day timestamped backup of the savegame, one per day; returns backup path or null.</summary>
    public static string? CreateDailyBackup(string filename)
    {
        if (!File.Exists(filename)) return null;
        var backupName = filename + "." + DateTime.Now.ToString("yyyyMMdd");
        if (File.Exists(backupName)) return null;
        File.Copy(filename, backupName);
        return backupName;
    }
}

