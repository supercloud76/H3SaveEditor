using System.Text;
using H3SaveEditor.Core;

Console.OutputEncoding = Encoding.UTF8;

// Language options come before the command: --lang switches to an installed translation,
// --po mounts one extra translation file, overriding whatever it defines.
string? lang = null;
var mounts = new List<string>();
var rest = new List<string>();
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--lang" && i + 1 < args.Length) { lang = args[++i]; continue; }
    if (args[i] == "--po" && i + 1 < args.Length) { mounts.Add(args[++i]); continue; }
    rest.Add(args[i]);
}

I18n.SetLanguageAuto();
foreach (var path in mounts)
{
    try { I18n.Mount(path); }
    catch (Exception e) { Console.Error.WriteLine(I18n.TF("Cannot read translation file {0}: {1}", path, e.Message)); }
}
if (lang != null && !I18n.SetLanguage(lang)) Console.Error.WriteLine(I18n.TF("Unknown language: {0}", lang));

var argv = rest.ToArray();
var command = argv.Length > 0 ? argv[0].ToLowerInvariant() : "help";
var tail = argv.Skip(1).ToArray();

switch (command)
{
    case "info": RunInfo(CollectFiles(tail, require: true)); break;
    case "export": RunExport(tail); break;
    case "set": RunSet(tail); break;
    case "dump": RunDump(tail); break;
    case "towns": RunTowns(tail); break;
    case "langs": RunLangs(); break;
    case "i18n": RunI18n(tail); break;
    case "gui":
        Console.WriteLine(I18n.T("Use H3SaveEditor.exe for the graphical editor."));
        break;
    case "-v":
    case "--version":
        // The version line is read from the build stamp (Directory.Build.props), not a literal
        // that would go stale the moment the version is bumped.
        Console.WriteLine(I18n.TF("H3SaveEditor.cli {0} (.NET port of h3sed 4.0)", BuildVersion()));
        break;
    default: PrintUsage(); break;
}
return 0;

static void PrintUsage()
{
    Console.WriteLine(I18n.T("H3SaveEditor.cli - Heroes3 Savegame Editor (.NET port)."));
    Console.WriteLine();
    Console.WriteLine(I18n.T("usage: H3SaveEditor.cli [--lang CODE] [--po FILE] {info,export,dump,langs,i18n} ..."));
    Console.WriteLine();
    Console.WriteLine("  info SAVEGAME...                 " + I18n.T("print information on savegame(s)"));
    Console.WriteLine("  export SAVEGAME... [-f fmt]      " + I18n.T("export heroes as csv, html, json or yaml (default yaml)"));
    Console.WriteLine("         [-s TEXT...] [-o FILE]    " + I18n.T("filter heroes ('skill=Luck' style), optional output file"));
    Console.WriteLine("  set SAVEGAME -h HERO -f F=V      " + I18n.T("change hero values, e.g. attack=25 (addition to h3sed)"));
    Console.WriteLine("  dump SAVEGAME... [-o FILE]       " + I18n.T("dump full savegame data as deterministic JSON (testing)"));
    Console.WriteLine("  towns SAVEGAME... [-o FILE]      " + I18n.T("print town building bitmasks as JSON lines (testing)"));
    Console.WriteLine("  langs                            " + I18n.T("list available interface languages"));
    Console.WriteLine("  i18n extract [-o FILE]           " + I18n.T("write the translation template from the sources"));
    Console.WriteLine("  i18n update [FILE...]            " + I18n.T("add new texts to translation files, keeping translations"));
    Console.WriteLine();
    Console.WriteLine("  --lang CODE                      " + I18n.T("interface language, e.g. en, zh"));
    Console.WriteLine("  --po FILE                        " + I18n.T("mount one translation file (.po or .mo)"));
}

// Same wording as the About box in the GUI: the version the build stamped, plus the first 8
// characters of the commit when one is stamped, so a bug report can name the exact build.
static string BuildVersion()
{
    var attr = typeof(Program).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
        .FirstOrDefault() as System.Reflection.AssemblyInformationalVersionAttribute;
    var info = attr?.InformationalVersion ?? "1.0";
    int plus = info.IndexOf('+');
    if (plus < 0) return info;
    var sha = info[(plus + 1)..];
    return info[..plus] + " (" + (sha.Length > 8 ? sha[..8] : sha) + ")";
}

static void RunLangs()
{
    var files = I18n.FindTranslationFiles();
    Console.WriteLine(I18n.T("Available languages:"));
    foreach (var kv in I18n.Languages())
    {
        files.TryGetValue(kv.Key, out var path);
        Console.WriteLine("  " + kv.Key.PadRight(6) + kv.Value.PadRight(24) + (path ?? ""));
    }
    if (I18n.MountedList.Count > 0)
    {
        Console.WriteLine();
        Console.WriteLine(I18n.T("Mounted files:"));
        foreach (var path in I18n.MountedList) Console.WriteLine("  " + path);
    }
}

static void RunI18n(string[] tail)
{
    var action = tail.Length > 0 ? tail[0].ToLowerInvariant() : "help";
    var options = tail.Skip(1).ToArray();
    var root = FindProjectRoot();
    var i18nDir = Path.Combine(root, "etc", "i18n");

    switch (action)
    {
        case "extract":
        {
            string? output = OptionValue(options, "-o", "--output");
            output ??= Path.Combine(i18nDir, "H3SaveEditor.pot");
            var entries = Catalog.Scan(Path.Combine(root, "src"));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
            File.WriteAllText(output, Catalog.MakePot(entries), new UTF8Encoding(false));
            Console.Error.WriteLine(I18n.TF("Wrote {0} ({1} texts)", output, entries.Count));
            break;
        }
        case "update":
        {
            var targets = options.Where(a => !a.StartsWith('-')).ToList();
            if (targets.Count == 0 && Directory.Exists(i18nDir))
                foreach (var pattern in new[] { "H3SaveEditor.*.po", "h3sed.*.po" })
                targets.AddRange(Directory.GetFiles(i18nDir, pattern));
            if (targets.Count == 0)
            {
                Console.Error.WriteLine(I18n.TF("No translation files to update in {0}", i18nDir));
                break;
            }
            var entries = Catalog.Scan(Path.Combine(root, "src"));
            foreach (var path in targets)
            {
                var (kept, added, dropped) = Catalog.UpdatePo(path, entries);
                Console.Error.WriteLine(I18n.TF("Updated {0}: {1} kept, {2} added, {3} dropped", path, kept, added, dropped));
            }
            break;
        }
        default:
            Console.WriteLine(I18n.T("usage: H3SaveEditor.cli i18n {extract,update}"));
            break;
    }
}

/// <summary>Finds the project folder holding the sources and etc/i18n, walking up from the program.</summary>
static string FindProjectRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir != null)
    {
        if (Directory.Exists(Path.Combine(dir.FullName, "etc", "i18n")) ||
            File.Exists(Path.Combine(dir.FullName, "H3SaveEditor.slnx"))) return dir.FullName;
        dir = dir.Parent;
    }
    return Directory.GetCurrentDirectory();
}

static string? OptionValue(string[] options, params string[] names)
{
    for (int i = 0; i < options.Length; i++)
        if (names.Contains(options[i]) && i + 1 < options.Length) return options[i + 1];
    return null;
}

static IEnumerable<string> CollectFiles(IEnumerable<string> patterns, bool require = false)
{
    foreach (var pattern in patterns)
    {
        if (pattern.StartsWith('-')) continue;
        var dir = Path.GetDirectoryName(pattern);
        if (string.IsNullOrEmpty(dir)) dir = ".";
        var name = Path.GetFileName(pattern);
        if (name.Contains('*') || name.Contains('?'))
            foreach (var f in Directory.GetFiles(dir, name)) yield return f;
        else if (File.Exists(pattern)) yield return pattern;
        else Console.Error.WriteLine(I18n.TF("File not found: {0}", pattern));
    }
}

static void RunInfo(IEnumerable<string> files)
{
    foreach (var file in files)
    {
        try
        {
            var sf = new Savefile(file);
            Console.WriteLine(file);
            Console.WriteLine("  " + string.Join(", ", sf.MapData.Select(kv => kv.Key + ": " + kv.Value)));
            Console.WriteLine(I18n.TF("  heroes: {0}, towns: {1}", sf.Heroes.Count, sf.Towns.Count));
            foreach (var h in Exporters.SortedHeroes(sf))
                Console.WriteLine("    " + h + " - " + h.Profile.FormatFaction(h.V) + ", " + h.Profile.FormatStatus() +
                    ", " + I18n.TF("lvl {0}", h.Stats.Level) + ", " +
                    h.Stats.Attack + "/" + h.Stats.Defense + "/" + h.Stats.Power + "/" + h.Stats.Knowledge);
            foreach (var t in Exporters.SortedTowns(sf))
                Console.WriteLine("    " + t + " - " + t.Profile.FormatFaction(t.V) + ", " + t.Profile.FormatType(t.V) + " " + t.Profile.FormatLocation());
        }
        catch (Exception e) { Report(file, e); }
    }
}

static void RunExport(string[] tail)
{
    var files = new List<string>();
    string format = "yaml", output = "";
    bool outputGiven = false;
    var search = new List<string>();
    for (int i = 0; i < tail.Length; i++)
    {
        var a = tail[i];
        if (a is "-f" or "--format" && i + 1 < tail.Length) format = tail[++i].ToLowerInvariant();
        else if (a is "-s" or "--search")
        {
            while (i + 1 < tail.Length && !tail[i + 1].StartsWith('-')) search.Add(tail[++i]);
        }
        else if (a is "-o" or "--output")
        {
            outputGiven = true;
            if (i + 1 < tail.Length && !tail[i + 1].StartsWith('-')) output = tail[++i];
        }
        else files.Add(a);
    }
    foreach (var file in CollectFiles(files, require: true))
    {
        try
        {
            var sf = new Savefile(file);
            var heroes = SelectHeroes(sf, search);
            string content, ext;
            switch (format)
            {
                case "json": content = Exporters.ToJson(Exporters.MakeSavefileData(sf)); ext = ".json"; break;
                case "csv": content = Exporters.ToCsv(heroes); ext = ".csv"; break;
                case "html": content = Exporters.ToHtml(heroes); ext = ".html"; break;
                default: content = Exporters.ToYaml(Exporters.MakeSavefileData(sf)); ext = ".yaml"; break;
            }
            if (!outputGiven && (format == "csv" || format == "html"))
                output = Path.ChangeExtension(file, null) + ext;
            if (output.Length == 0) Console.Write(content);
            else
            {
                File.WriteAllText(output, content);
                Console.Error.WriteLine(I18n.TF("Wrote {0} of {1} bytes", output, new FileInfo(output).Length));
            }
        }
        catch (Exception e) { Report(file, e); }
    }
}

static void RunDump(string[] tail)
{
    var files = new List<string>();
    string output = "";
    for (int i = 0; i < tail.Length; i++)
    {
        var a = tail[i];
        if (a is "-o" or "--output" && i + 1 < tail.Length) output = tail[++i];
        else files.Add(a);
    }
    foreach (var file in CollectFiles(files, require: true))
    {
        try
        {
            var sf = new Savefile(file);
            var content = Exporters.ToJson(Exporters.DumpData(sf));
            if (output.Length > 0) File.WriteAllText(output, content);
            else Console.Write(content);
        }
        catch (Exception e) { Report(file, e); }
    }
}

static void RunTowns(string[] tail)
{
    var files = new List<string>();
    string output = "";
    for (int i = 0; i < tail.Length; i++)
    {
        var a = tail[i];
        if (a is "-o" or "--output" && i + 1 < tail.Length) output = tail[++i];
        else files.Add(a);
    }
    var sb = new StringBuilder();
    foreach (var file in CollectFiles(files, require: true))
    {
        try
        {
            var sf = new Savefile(file);
            for (int i = 0; i < sf.Towns.Count; i++)
            {
                var t = sf.Towns[i];
                sb.Append(System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    ["file"] = file, ["index"] = i, ["name"] = t.Name ?? "",
                    ["type"] = t.Profile.Type ?? -1, ["faction"] = t.Profile.Faction ?? -1,
                    ["x"] = t.Profile.X ?? -1, ["y"] = t.Profile.Y ?? -1, ["z"] = t.Profile.Z ?? -1,
                    ["built"] = t.Buildings.ToString("X16"),
                    ["avail"] = t.BuildingsAvail.ToString("X16"),
                }));
                sb.Append('\n');
            }
        }
        catch (Exception e) { Report(file, e); }
    }
    if (output.Length > 0) File.WriteAllText(output, sb.ToString());
    else Console.Write(sb.ToString());
}

/// <summary>Returns heroes matching free text and keyword filters, in export order.</summary>
static List<Hero> SelectHeroes(Savefile sf, IEnumerable<string> search)
{
    var terms = search.Where(s => !s.Contains('=')).ToList();
    var keywords = new Dictionary<string, List<string>>();
    foreach (var s in search.Where(s => s.Contains('=')))
    {
        var idx = s.IndexOf('=');
        var key = s.Substring(0, idx).ToLowerInvariant();
        if (!keywords.TryGetValue(key, out var list)) keywords[key] = list = new List<string>();
        list.Add(s.Substring(idx + 1));
    }
    return terms.Count == 0 && keywords.Count == 0
        ? Exporters.SortedHeroes(sf)
        : Exporters.SortedHeroes(sf).Where(h => h.Matches(terms, keywords)).ToList();
}

/// <summary>
/// Changes values of one or several heroes and writes the savegame back. Editing was only available
/// in the graphical window of the original h3sed, so this command is an addition to it.
/// </summary>
static void RunSet(string[] tail)
{
    var files = new List<string>();
    var fields = new List<string>();
    var search = new List<string>();
    var names = new List<string>();
    string output = "";
    for (int i = 0; i < tail.Length; i++)
    {
        var a = tail[i];
        if (a is "-f" or "--field" && i + 1 < tail.Length) fields.Add(tail[++i]);
        else if (a is "-h" or "--hero" && i + 1 < tail.Length) names.Add(tail[++i]);
        else if (a is "-s" or "--search")
        {
            while (i + 1 < tail.Length && !tail[i + 1].StartsWith('-')) search.Add(tail[++i]);
        }
        else if (a is "-o" or "--output" && i + 1 < tail.Length) output = tail[++i];
        else files.Add(a);
    }
    if (fields.Count == 0)
    {
        Console.Error.WriteLine(I18n.T("usage: H3SaveEditor.cli set SAVEGAME -h HERO -f FIELD=VALUE [-o FILE]"));
        Console.Error.WriteLine(I18n.TF("fields: {0}", string.Join(", ", HeroStats.FieldNames)));
        return;
    }

    var edits = new List<(string Name, object Value)>();
    foreach (var field in fields)
    {
        var at = field.IndexOf('=');
        var key = (at < 0 ? field : field.Substring(0, at)).Trim().ToLowerInvariant();
        var raw = (at < 0 ? "true" : field.Substring(at + 1)).Trim();
        if (!HeroStats.FieldNames.Contains(key))
        {
            Console.Error.WriteLine(I18n.TF("Unknown field: {0}", key));
            continue;
        }
        switch (HeroStats.GetPrototype(key))
        {
            case bool:
                if (raw.ToLowerInvariant() is "1" or "true" or "yes" or "y" or "on") edits.Add((key, true));
                else if (raw.ToLowerInvariant() is "0" or "false" or "no" or "n" or "off") edits.Add((key, false));
                else Console.Error.WriteLine(I18n.TF("Not a yes/no value: {0}", raw));
                break;
            case string:
                edits.Add((key, raw));
                break;
            default:
                if (long.TryParse(raw, out var number)) edits.Add((key, number));
                else Console.Error.WriteLine(I18n.TF("Not a number: {0}", raw));
                break;
        }
    }
    if (edits.Count == 0) return;

    foreach (var file in CollectFiles(files, require: true))
    {
        try
        {
            var sf = new Savefile(file);
            var heroes = names.Count > 0
                ? Exporters.SortedHeroes(sf).Where(h => names.Any(n => h.Name == n || h.ToString() == n)).ToList()
                : SelectHeroes(sf, search);
            if (heroes.Count == 0)
            {
                Console.Error.WriteLine(I18n.T("No matching hero in savegame"));
                continue;
            }
            foreach (var hero in heroes)
            {
                foreach (var (key, value) in edits)
                {
                    // Primary attributes also move the base and in-game values, like the h3sed interface does.
                    if (HeroStats.PrimaryNames.Contains(key)) hero.UpdatePrimaryAttribute(key, Convert.ToInt32(value));
                    else hero.Stats.Set(key, value);
                }
                hero.Realize();
            }
            sf.Realize();
            var target = output.Length > 0 ? output : file;
            sf.Write(target);
            Console.Error.WriteLine(I18n.TF("Changed {0} hero(es) in {1}", heroes.Count, target));
        }
        catch (Exception e) { Report(file, e); }
    }
}

static void Report(string file, Exception e) =>
    Console.Error.WriteLine(file + ": " + (Environment.GetEnvironmentVariable("H3SED_DEBUG") != null
        ? e.ToString() : e.Message));
