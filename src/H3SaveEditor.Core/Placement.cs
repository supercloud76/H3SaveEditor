namespace H3SaveEditor.Core;

/// <summary>
/// Works out where an artifact can be worn. Combination artifacts need several slots, so an
/// artifact can only be equipped when every slot it needs is free. Mirrors h3sed
/// hero/__init__.py get_reserved_locations and solve_locations.
/// </summary>
public static class Placement
{
    /// <summary>Ok when the artifact fits; Conflicts maps a needed slot to the locations blocking
    /// it; Error carries a message for artifacts that cannot be worn at all.</summary>
    public sealed record Result(bool Ok, List<string> Locations, Dictionary<string, List<string>> Conflicts, string? Error);

    private static Dictionary<string, List<string>> SlotLocations(VersionData v)
    {
        var map = new Dictionary<string, List<string>>();
        foreach (var (location, slot) in v.EquipmentSlots)
        {
            if (!map.TryGetValue(slot, out var list)) { list = new List<string>(); map[slot] = list; }
            list.Add(location);
        }
        return map;
    }

    /// <summary>Equipment slot keys are stored lowercase; translations use the capitalised form.</summary>
    private static string SlotText(string key)
    {
        if (key.Length == 0) return key;
        return I18n.T(char.ToUpperInvariant(key[0]) + key[1..]);
    }

    /// <summary>Locations held by worn combination artifacts, as {reserved: holding location}.</summary>
    public static Dictionary<string, string> ReservedLocations(VersionData v, IDictionary<string, string?> eq, string? desired = null)
    {
        var slotLocations = SlotLocations(v);
        var reserved = new Dictionary<string, string>();
        foreach (var (primary, artifact) in eq)
        {
            if (artifact == null || !v.ArtifactSlotsMap.TryGetValue(artifact, out var slots)) continue;
            for (int i = 1; i < slots.Count; i++)
            {
                if (!slotLocations.TryGetValue(slots[i], out var locations)) continue;
                bool placed = false;
                for (int j = locations.Count - 1; j >= 0; j--)
                {
                    var candidate = locations[j];
                    if (eq.TryGetValue(candidate, out var held) && held != null) continue;
                    if (reserved.ContainsKey(candidate)) continue;
                    if (desired != null && candidate == desired) continue;
                    reserved[candidate] = primary; placed = true; break;
                }
                if (!placed && desired != null && locations.Contains(desired)) reserved[desired] = primary;
            }
        }
        return reserved;
    }

    /// <summary>Checks wearing artifact, optionally at a specific equipment location.</summary>
    public static Result Check(VersionData v, IDictionary<string, string?> eq, string? artifact, string? location = null)
    {
        var selected = new List<string>();
        var conflicts = new Dictionary<string, List<string>>();
        if (artifact == null) return new Result(true, selected, conflicts, null);
        if (!v.ArtifactSlotsMap.TryGetValue(artifact, out var slots) || slots.Count == 0)
            return new Result(true, selected, conflicts, null);   // unknown artifact: nothing to check
        var slotLocations = SlotLocations(v);
        if (slots.Any(s => !slotLocations.ContainsKey(s)))
            return new Result(false, selected, conflicts, I18n.TF("Cannot equip {0}", artifact));
        if (location != null && !slotLocations[slots[0]].Contains(location))
            return new Result(false, selected, conflicts, I18n.TF("Cannot equip {0} at {1} slot", artifact, SlotText(location)));

        var working = new Dictionary<string, string?>(eq);
        if (location != null) working[location] = null;
        var reserved = ReservedLocations(v, working, location);
        var blocked = new Dictionary<string, string>();
        var chosen = new HashSet<string>();
        for (int i = 0; i < slots.Count; i++)
        {
            var locations = slotLocations[slots[i]];
            bool matched = false;
            if (i == 0 && location != null)
            {
                if (working[location] == null && !reserved.ContainsKey(location)) { selected.Add(location); chosen.Add(location); matched = true; }
            }
            else
            {
                for (int j = locations.Count - 1; j >= 0; j--)
                {
                    var candidate = locations[j];
                    if (chosen.Contains(candidate) || reserved.ContainsKey(candidate)) continue;
                    if (working.TryGetValue(candidate, out var held) && held != null) continue;
                    selected.Add(candidate); chosen.Add(candidate); matched = true; break;
                }
            }
            if (matched) continue;
            foreach (var candidate in locations)
            {
                if (working.TryGetValue(candidate, out var held) && held != null) blocked[candidate] = candidate;
                else if (reserved.ContainsKey(candidate)) blocked[candidate] = reserved[candidate];
            }
        }
        if (selected.Count == slots.Count) return new Result(true, selected, conflicts, null);
        var locationToSlot = new Dictionary<string, string>();
        foreach (var (loc, slot) in v.EquipmentSlots) locationToSlot[loc] = slot;
        foreach (var (blockedLocation, owner) in blocked)
        {
            var slot = locationToSlot.TryGetValue(blockedLocation, out var s) ? s : blockedLocation;
            if (!conflicts.TryGetValue(slot, out var list)) { list = new List<string>(); conflicts[slot] = list; }
            list.Add(owner);
        }
        if (conflicts.Count == 0)
            return new Result(false, new List<string>(), conflicts,
                I18n.TF("Cannot equip {0} on {1}, required slot taken", artifact, location ?? ""));
        return new Result(false, new List<string>(), conflicts, null);
    }
}
