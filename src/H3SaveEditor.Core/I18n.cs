using System.Text;

namespace H3SaveEditor.Core;

/// <summary>
/// Translation layer: every user-visible text goes through T()/TF() with the English source
/// text as message id, so translation files can be mounted at runtime without recompiling.
/// Files use gettext format (.po/.mo): etc/i18n/H3SaveEditor.<lang>.po; the old h3sed.<lang>.po name still loads.
/// </summary>
public static class I18n
{
    /// <summary>Loaded texts per language, as {language code: {msgid: translation}}.</summary>
    private static readonly Dictionary<string, Dictionary<string, string>> Tables =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Case-insensitive fallback tables, rebuilt whenever a language is mounted.</summary>
    private static readonly Dictionary<string, Dictionary<string, string>> Fallbacks =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Display names of known languages, as {language code: name}.</summary>
    private static readonly Dictionary<string, string> Names =
        new(StringComparer.OrdinalIgnoreCase) { ["en"] = "English" };

    private static readonly Dictionary<string, string> Found = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<string> Mounted = new();

    public static string Language { get; private set; } = "en";
    public static IReadOnlyList<string> MountedList => Mounted;
    public static event Action? LanguageChanged;

    /// <summary>Returns text in the current language, or the source text when untranslated.</summary>
    public static string T(string msgid)
    {
        if (TryPo(msgid, out var text)) return text;
        return DataNames.Display(msgid);
    }

    /// <summary>Like T(), but resolves data keys through one category first, so keys that
    /// appear in several categories (e.g. Inferno the spell vs the town) pick the right text.</summary>
    public static string TC(string category, string msgid)
    {
        if (TryPo(msgid, out var text)) return text;
        return DataNames.Display(category, msgid);
    }

    private static bool TryPo(string msgid, out string text)
    {
        if (Tables.TryGetValue(Language, out var table))
        {
            if (table.TryGetValue(msgid, out var exact) && exact.Length > 0) { text = exact; return true; }
            if (Fallbacks.TryGetValue(Language, out var loose) &&
                loose.TryGetValue(msgid, out var near) && near.Length > 0) { text = near; return true; }
        }
        text = "";
        return false;
    }

    /// <summary>Returns translated text formatted with {0}-style placeholders.</summary>
    public static string TF(string fmt, params object[] args)
    {
        var f = T(fmt);
        try { return string.Format(f, args); } catch (FormatException) { return f; }
    }

    /// <summary>Known languages with display names, as {language code: name}, English first.</summary>
    public static Dictionary<string, string> Languages()
    {
        DiscoverTranslations();
        return Names.OrderBy(kv => kv.Key == "en" ? "" : kv.Key).ToDictionary(kv => kv.Key, kv => kv.Value);
    }

    /// <summary>Translation files found in the search directories, as {language code: path}.</summary>
    public static Dictionary<string, string> FindTranslationFiles() => DiscoverTranslations();

    private static Dictionary<string, string> DiscoverTranslations()
    {
        foreach (var dir in SearchDirs())
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var pattern in new[] { "H3SaveEditor.*.po", "H3SaveEditor.*.mo", "h3sed.*.po", "h3sed.*.mo" })
                foreach (var file in Directory.GetFiles(dir, pattern))
                {
                    var lang = LanguageFromName(file);
                    if (lang.Length > 0 && !Found.ContainsKey(lang)) Found[lang] = file;
                }
        }
        return Found;
    }

    /// <summary>Reads the language code from a file name like H3SaveEditor.zh-cn.po, or "" if unnamed.</summary>
    public static string LanguageFromName(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);          // H3SaveEditor.zh-cn
        var dot = name.LastIndexOf('.');
        return dot < 0 ? "" : name.Substring(dot + 1);
    }

    /// <summary>Directories searched for translation files; the first match for a language wins.</summary>
    internal static IEnumerable<string> SearchDirs()
    {
        var env = Environment.GetEnvironmentVariable("H3SED_I18N");
        if (!string.IsNullOrEmpty(env))
            foreach (var dir in env.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                yield return dir;
        yield return Path.Combine(AppContext.BaseDirectory, "i18n");
        yield return Path.Combine(AppContext.BaseDirectory, "etc", "i18n");
        yield return Path.Combine(AppContext.BaseDirectory, "..", "i18n");
    }

    /// <summary>Switches to a language, mounting its file first if needed. English needs no file.</summary>
    public static bool SetLanguage(string lang)
    {
        if (lang == "en") { Language = "en"; LanguageChanged?.Invoke(); return true; }
        if (!Tables.ContainsKey(lang))
        {
            var files = DiscoverTranslations();
            if (!files.TryGetValue(lang, out var path))
            {
                // "zh" also accepts region-tagged files like H3SaveEditor.zh-cn.po.
                foreach (var kv in files)
                    if (kv.Key.StartsWith(lang + "-", StringComparison.OrdinalIgnoreCase)) { path = kv.Value; break; }
                if (path == null) return false;
            }
            try { Mount(path, lang); } catch (Exception) { return false; }
        }
        Language = lang;
        LanguageChanged?.Invoke();
        return true;
    }

    /// <summary>Picks language from OS UI culture (e.g. zh-CN -> zh), falling back to English.</summary>
    public static void SetLanguageAuto()
    {
        var lang = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        if (!SetLanguage(lang)) SetLanguage("en");
    }

    /// <summary>
    /// Mounts one translation file (.po or .mo) into its language and makes that language current.
    /// Mounting several files for one language merges them, later texts overriding earlier ones, so a
    /// base translation can be completed or reworded by an extra file. Returns (language, texts).
    /// </summary>
    public static (string Language, int Count) Mount(string path, string? language = null)
    {
        var (entries, metaLang, metaName) = ReadTranslation(path);
        var lang = language ?? metaLang ?? LanguageFromName(path);
        if (lang.Length == 0) throw new InvalidDataException(T("No language information in file"));

        if (!Tables.TryGetValue(lang, out var table))
            Tables[lang] = table = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kv in entries) if (kv.Value.Length > 0) table[kv.Key] = kv.Value;
        Fallbacks[lang] = table.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);

        if (metaName != null && (!Names.ContainsKey(lang) || Names[lang] == lang)) Names[lang] = metaName;
        else if (!Names.ContainsKey(lang)) Names[lang] = lang;

        Mounted.Add(Path.GetFullPath(path));
        Language = lang;
        LanguageChanged?.Invoke();
        return (lang, table.Count);
    }

    /// <summary>Reads a .po or .mo file, returning its texts and language metadata.</summary>
    public static (Dictionary<string, string> Entries, string? Language, string? Name) ReadTranslation(string path) =>
        path.EndsWith(".mo", StringComparison.OrdinalIgnoreCase)
            ? ParseMo(File.ReadAllBytes(path))
            : ParsePo(File.ReadAllText(path, Encoding.UTF8));

    /// <summary>Replaces all loaded translations with those of one file. Returns number of texts.</summary>
    public static int LoadPo(string path)
    {
        Mounted.Clear();
        Tables.Clear();
        Fallbacks.Clear();
        return Mount(path).Count;
    }

    /// <summary>Parses gettext .po content into texts and metadata (Language, Language-Name).</summary>
    public static (Dictionary<string, string> Entries, string? Language, string? Name) ParsePo(string content)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        string? entryId = null, ctx = null;
        var current = new StringBuilder();
        bool inMsgstr = false, skip = false;

        void Commit()
        {
            if (entryId != null && !skip && inMsgstr)
            {
                var val = current.ToString();
                if (val.Length > 0) result[entryId] = val;
            }
            entryId = null; inMsgstr = false; current.Clear(); ctx = null;
        }

        foreach (var rawLine in content.Replace("\r\n", "\n").Split('\n'))
        {
            var line = rawLine.TrimEnd();
            if (line.StartsWith("#"))
            {
                if (line.StartsWith("#,") && line.Contains("fuzzy")) skip = true;
                continue;
            }
            if (line.Length == 0) { Commit(); skip = false; continue; }
            if (line.StartsWith("msgctxt"))
            {
                Commit(); skip = false;
                ctx = Unquote(line.Substring("msgctxt".Length).Trim());
                continue;
            }
            if (line.StartsWith("msgid_plural")) continue;
            if (line.StartsWith("msgid"))
            {
                Commit(); skip = false;
                entryId = Unquote(line.Substring("msgid".Length).Trim());
                if (ctx != null) entryId = null;       // contextual entries are not used here
                continue;
            }
            if (line.StartsWith("msgstr"))
            {
                var rest = line.Substring("msgstr".Length).Trim();
                if (rest.StartsWith("["))
                {
                    if (!rest.StartsWith("[0]")) continue;
                    rest = rest.Substring(rest.IndexOf(']') + 1).Trim();
                }
                inMsgstr = true;
                current.Clear();
                current.Append(Unquote(rest));
                continue;
            }
            if (line.StartsWith("\""))
            {
                var s = Unquote(line);
                if (inMsgstr) current.Append(s);
                else if (entryId != null) entryId += s;
                continue;
            }
        }
        Commit();

        var header = result.TryGetValue("", out var head) ? SplitHeader(head) : new Dictionary<string, string>();
        result.Remove("");
        return (result, header.GetValueOrDefault("Language"), header.GetValueOrDefault("Language-Name"));
    }

    private static Dictionary<string, string> SplitHeader(string header)
    {
        var meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in header.Split('\n'))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0) continue;
            meta[line.Substring(0, colon).Trim()] = line.Substring(colon + 1).Trim();
        }
        return meta;
    }

    /// <summary>Parses a compiled gettext .mo file into texts and metadata.</summary>
    public static (Dictionary<string, string> Entries, string? Language, string? Name) ParseMo(byte[] data)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (data.Length < 28) throw new InvalidDataException(T("Not a valid translation file"));

        uint magic = ReadUInt32(0);
        bool swapped;
        if (magic == 0x950412de) swapped = false;            // little-endian file
        else if (magic == 0xde120495) swapped = true;        // big-endian file
        else throw new InvalidDataException(T("Not a valid translation file"));
        int count = (int)ReadUInt32(8), offsetIds = (int)ReadUInt32(12), offsetStrs = (int)ReadUInt32(16);

        string Text(int offset)
        {
            int length = (int)(swapped ? Swap(ReadUInt32(offset)) : ReadUInt32(offset));
            int start = (int)(swapped ? Swap(ReadUInt32(offset + 4)) : ReadUInt32(offset + 4));
            return Encoding.UTF8.GetString(data, start, length);
        }

        for (int i = 0; i < count; i++)
        {
            var id = Text(offsetIds + i * 8);
            var str = Text(offsetStrs + i * 8);
            if (id.Contains('\0')) id = id.Substring(0, id.IndexOf('\0'));   // drop plural form
            if (str.Contains('\0')) str = str.Substring(0, str.IndexOf('\0'));
            if (str.Length > 0) result[id] = str;      // id "" holds the metadata header
        }

        var header = result.TryGetValue("", out var head) ? SplitHeader(head) : new Dictionary<string, string>();
        result.Remove("");
        return (result, header.GetValueOrDefault("Language"), header.GetValueOrDefault("Language-Name"));

        uint ReadUInt32(int at) => (uint)(data[at] | (data[at + 1] << 8) | (data[at + 2] << 16) | (data[at + 3] << 24));
        static uint Swap(uint v) => (v << 24) | ((v & 0xff00) << 8) | ((v >> 8) & 0xff00) | (v >> 24);
    }

    /// <summary>Unwraps one gettext quoted string, resolving its escape sequences.</summary>
    private static string Unquote(string token)
    {
        token = token.Trim();
        if (!token.StartsWith("\"")) return "";
        var end = token.LastIndexOf('"');
        if (end <= 0) return "";
        var inner = token.Substring(1, end - 1);
        var sb = new StringBuilder();
        for (int i = 0; i < inner.Length; i++)
        {
            if (inner[i] == '\\' && i + 1 < inner.Length)
            {
                i++;
                switch (inner[i])
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    default: sb.Append('\\').Append(inner[i]); break;
                }
            }
            else sb.Append(inner[i]);
        }
        return sb.ToString();
    }
}
