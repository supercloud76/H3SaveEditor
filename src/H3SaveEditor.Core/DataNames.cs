using System.Text;

namespace H3SaveEditor.Core;

/// <summary>
/// Display-name overlay for the data tables. English keys stay in the model, the save files
/// and every lookup; this class only maps keys to localized text for rendering, and back to
/// keys inside one category. Unknown keys fall through unchanged, so data additions in newer
/// game versions keep working without touching the translation file.
/// </summary>
public static class DataNames
{
    private static readonly object Gate = new();
    private static Dictionary<string, string>? _display;                       // english -> text
    private static Dictionary<string, Dictionary<string, string>>? _catDisplay; // category -> english -> text
    private static Dictionary<string, Dictionary<string, string>>? _reverse;   // category -> text -> english
    private const string ResourceName = "H3SaveEditor.Core.Data.H3SaveEditor_zh.names";

    /// <summary>True when the current UI language uses this overlay.</summary>
    public static bool Active => I18n.Language.StartsWith("zh", StringComparison.OrdinalIgnoreCase);

    private static void Ensure()
    {
        if (_display != null) return;
        lock (Gate)
        {
            if (_display != null) return;
            var display = new Dictionary<string, string>();
            var catDisplay = new Dictionary<string, Dictionary<string, string>>();
            var reverse = new Dictionary<string, Dictionary<string, string>>();
            using var stream = typeof(DataNames).Assembly.GetManifestResourceStream(ResourceName);
            if (stream != null)
            {
                using var reader = new StreamReader(stream, Encoding.UTF8);
                string? line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length == 0 || line[0] == '#') continue;
                    var parts = line.Split('\t');
                    if (parts.Length != 3) continue;
                    var (category, key, text) = (parts[0], parts[1], parts[2]);
                    if (!display.ContainsKey(key)) display[key] = text;
                    if (!catDisplay.TryGetValue(category, out var fwd)) catDisplay[category] = fwd = new();
                    if (!fwd.ContainsKey(key)) fwd[key] = text;
                    if (!reverse.TryGetValue(category, out var map)) reverse[category] = map = new();
                    if (!map.ContainsKey(text)) map[text] = key;
                }
            }
            // An external file beside the program (or in H3SED_I18N directories) overrides
            // the built-in texts, so translations can be reworded without recompiling.
            foreach (var dir in I18n.SearchDirs())
            {
                var path = System.IO.Path.Combine(dir, "H3SaveEditor_zh.names");
                if (!System.IO.File.Exists(path)) continue;
                foreach (var line in System.IO.File.ReadAllLines(path, Encoding.UTF8))
                {
                    if (line.Length == 0 || line[0] == '#') continue;
                    var parts = line.Split('\t');
                    if (parts.Length != 3) continue;
                    display[parts[1]] = parts[2];
                    if (!catDisplay.TryGetValue(parts[0], out var fwd)) catDisplay[parts[0]] = fwd = new();
                    fwd[parts[1]] = parts[2];
                    if (!reverse.TryGetValue(parts[0], out var map)) reverse[parts[0]] = map = new();
                    map[parts[2]] = parts[1];
                }
                break;
            }
            _display = display;
            _catDisplay = catDisplay;
            _reverse = reverse;
        }
    }

    /// <summary>Display text for a data key, or the key itself when untranslated or English.</summary>
    public static string Display(string key)
    {
        if (!Active || key.Length == 0) return key;
        Ensure();
        return _display!.TryGetValue(key, out var text) ? text : key;
    }

    /// <summary>Display text resolved inside one category first, so keys reused across
    /// categories (e.g. Inferno the spell vs Inferno the town) pick the right translation.</summary>
    public static string Display(string category, string key)
    {
        if (!Active || key.Length == 0) return key;
        Ensure();
        if (_catDisplay!.TryGetValue(category, out var map) && map.TryGetValue(key, out var own)) return own;
        return _display!.TryGetValue(key, out var text) ? text : key;
    }

    /// <summary>Maps a displayed text back to its key inside one category; unchanged when unknown.</summary>
    public static string Model(string category, string text)
    {
        if (!Active || text.Length == 0) return text;
        Ensure();
        return _reverse!.TryGetValue(category, out var map) && map.TryGetValue(text, out var key) ? key : text;
    }
}
