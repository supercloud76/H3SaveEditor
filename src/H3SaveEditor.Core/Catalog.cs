using System.Text;

namespace H3SaveEditor.Core;

/// <summary>
/// Collects the translatable texts from the sources and keeps translation files in step with them.
/// A text becomes translatable by being written as T("...") or TF("...", ...) in the code, so adding
/// one only takes the English wording at its place plus a run of "H3SaveEditor.cli i18n extract".
/// </summary>
public static class Catalog
{
    /// <summary>One translatable text together with the source places using it.</summary>
    public sealed record Entry(string Msgid, List<string> Occurrences);

    /// <summary>
    /// Scans C# sources under 'root' for texts marked with T()/TF(), sorted by text.
    /// Occurrences are recorded as project-relative "file:line".
    /// </summary>
    public static List<Entry> Scan(string root)
    {
        var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (var file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var relative = MakeRelative(root, file);
            if (relative.Split('/').Contains("obj") || relative.Split('/').Contains("bin")) continue;
            Collect(file, relative, File.ReadAllText(file), entries);
        }
        return entries.Values.OrderBy(e => e.Msgid, StringComparer.Ordinal).ToList();
    }

    private static void Collect(string file, string relative, string text, Dictionary<string, Entry> entries)
    {
        int line = 1, lineStart = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n') { line++; lineStart = i + 1; continue; }
            if (text[i] != 'T') continue;

            int prev = i - 1;
            if (prev >= 0 && (char.IsLetterOrDigit(text[prev]) || text[prev] == '_')) continue;

            int at = i + 1;
            if (at < text.Length && text[at] == 'F') at++;      // TF(fmt, ...) marks a formatted text
            while (at < text.Length && char.IsWhiteSpace(text[at])) at++;
            if (at >= text.Length || text[at] != '(') continue;
            at++;
            while (at < text.Length && char.IsWhiteSpace(text[at])) at++;

            string? msgid = at < text.Length && (text[at] == '"' || (text[at] == '@' && at + 1 < text.Length && text[at + 1] == '"'))
                ? ReadLiteral(text, ref at)
                : null;
            if (string.IsNullOrEmpty(msgid)) continue;

            if (IsComment(text, lineStart)) continue;

            if (!entries.TryGetValue(msgid!, out var entry))
                entries[msgid!] = entry = new Entry(msgid!, new List<string>());
            var where = relative + ":" + line;
            if (!entry.Occurrences.Contains(where)) entry.Occurrences.Add(where);
            i = at;
        }
    }

    /// <summary>Reads one string literal starting at 'at', returning its value and advancing past it.</summary>
    private static string? ReadLiteral(string text, ref int at)
    {
        bool verbatim = text[at] == '@';
        if (verbatim) at++;
        at++;   // opening quote
        var sb = new StringBuilder();
        while (at < text.Length)
        {
            var c = text[at];
            if (verbatim)
            {
                if (c == '"')
                {
                    if (at + 1 < text.Length && text[at + 1] == '"') { sb.Append('"'); at += 2; continue; }
                    at++;
                    return sb.ToString();
                }
                sb.Append(c);
                at++;
                continue;
            }
            if (c == '"') { at++; return sb.ToString(); }
            if (c == '\\' && at + 1 < text.Length)
            {
                at++;
                switch (text[at])
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '0': sb.Append('\0'); break;
                    default: sb.Append(text[at]); break;
                }
                at++;
                continue;
            }
            sb.Append(c);
            at++;
        }
        return null;
    }

    private static bool IsComment(string text, int lineStart)
    {
        int i = lineStart;
        while (i < text.Length && (text[i] == ' ' || text[i] == '\t')) i++;
        return i + 1 < text.Length && text[i] == '/' && text[i + 1] == '/';
    }

    private static string MakeRelative(string root, string file)
    {
        var src = Path.GetFullPath(file);
        var baseDir = Path.GetFullPath(root);
        if (!baseDir.EndsWith(Path.DirectorySeparatorChar.ToString())) baseDir += Path.DirectorySeparatorChar;
        return src.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase)
            ? src.Substring(baseDir.Length).Replace('\\', '/')
            : src.Replace('\\', '/');
    }

    /// <summary>Writes a translation template (.pot) listing every text found in the sources.</summary>
    public static string MakePot(List<Entry> entries, string version = "1.0")
    {
        var sb = new StringBuilder();
        sb.Append("# Translation template for H3SaveEditor, generated by: H3SaveEditor.cli i18n extract\n");
        sb.Append("# Every msgid is the English source text; an empty msgstr keeps that English text.\n");
        sb.Append("# Placeholders like {0} are filled in at run time and must stay in the translation.\n\n");
        AppendHeader(sb, "en", "English", version);
        foreach (var e in entries) AppendEntry(sb, e.Msgid, "", e.Occurrences);
        return sb.ToString();
    }

    /// <summary>
    /// Updates one translation file against the texts found in the sources: keeps the translations
    /// still in use, adds newly introduced texts empty, and leaves out texts no longer referenced.
    /// Returns (kept, added, dropped).
    /// </summary>
    public static (int Kept, int Added, int Dropped) UpdatePo(string path, List<Entry> entries, string version = "1.0")
    {
        var (old, lang, name) = File.Exists(path)
            ? I18n.ReadTranslation(path)
            : (new Dictionary<string, string>(), (string?)null, (string?)null);

        var wanted = new HashSet<string>(entries.Select(e => e.Msgid), StringComparer.Ordinal);
        int kept = 0, added = 0;

        var sb = new StringBuilder();
        sb.Append("# Translation file for H3SaveEditor. Empty or missing msgstr falls back to English.\n");
        AppendHeader(sb, lang ?? I18n.LanguageFromName(path), name, version);
        foreach (var e in entries)
        {
            old.TryGetValue(e.Msgid, out var text);
            if (string.IsNullOrEmpty(text)) added++; else kept++;
            AppendEntry(sb, e.Msgid, text ?? "", e.Occurrences);
        }
        int dropped = old.Keys.Count(k => !wanted.Contains(k));

        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        return (kept, added, dropped);
    }

    private static void AppendHeader(StringBuilder sb, string lang, string? name, string version)
    {
        sb.Append("msgid ").Append(Quote("")).Append('\n');
        var meta = new List<(string, string)>
        {
            ("Content-Type", "text/plain; charset=UTF-8"),
            ("Language", lang),
        };
        if (!string.IsNullOrEmpty(name)) meta.Add(("Language-Name", name!));
        meta.Add(("Project-Id-Version", "H3SaveEditor " + version));

        sb.Append("msgstr ");
        for (int i = 0; i < meta.Count; i++)
        {
            if (i > 0) sb.Append('\n');
            sb.Append('"').Append(meta[i].Item1).Append(": ").Append(meta[i].Item2).Append("\\n\"");
        }
        sb.Append("\n\n");
    }

    private static void AppendEntry(StringBuilder sb, string msgid, string text, List<string> occurrences)
    {
        // Source-place comments (#: file:line) are deliberately not written: they churn on every
        // code edit and add noise; the msgid itself is the lookup key.
        sb.Append("msgid ").Append(Quote(msgid)).Append('\n');
        sb.Append("msgstr ").Append(Quote(text)).Append("\n\n");
    }

    /// <summary>Formats one text as a gettext string literal, splitting long texts into parts.</summary>
    public static string Quote(string text)
    {
        var lines = SplitLines(text);
        var sb = new StringBuilder();
        for (int i = 0; i < lines.Count; i++)
        {
            if (i > 0) sb.Append('\n');
            sb.Append('"').Append(Escape(lines[i])).Append('"');
        }
        return sb.ToString();
    }

    private static string Escape(string text)
    {
        var sb = new StringBuilder();
        foreach (var c in text)
        {
            if (c == '\\') sb.Append("\\\\");
            else if (c == '"') sb.Append("\\\"");
            else if (c == '\n') sb.Append("\\n");
            else if (c == '\t') sb.Append("\\t");
            else if (c == '\r') sb.Append("\\r");
            else sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Breaks a text into gettext continuation lines of about 70 characters, keeping escape
    /// sequences whole and preferring a break at a space so words stay readable.
    /// </summary>
    private static List<string> SplitLines(string text)
    {
        var parts = new List<string>();
        var current = new StringBuilder();
        int width = 0, lastSpace = -1;
        foreach (var token in Tokens(text))
        {
            int len = token.Length == 2 ? 2 : 1;
            if (width > 0 && width + len > 70)
            {
                if (lastSpace > 0)
                {
                    parts.Add(current.ToString(0, lastSpace));
                    current.Remove(0, lastSpace);     // the space starts the next part, keeping the text whole
                    width = Measure(current.ToString());
                }
                else
                {
                    parts.Add(current.ToString());
                    current.Clear();
                    width = 0;
                }
                lastSpace = -1;
            }
            current.Append(token);
            width += len;
            if (token == " ") lastSpace = current.Length - 1;
        }
        parts.Add(current.ToString());
        return parts;
    }

    private static int Measure(string text) => Tokens(text).Sum(t => t.Length == 2 ? 2 : 1);

    private static IEnumerable<string> Tokens(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\' && i + 1 < text.Length) { yield return text.Substring(i, 2); i++; }
            else yield return text[i].ToString();
        }
    }
}
