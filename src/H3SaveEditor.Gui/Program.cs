using H3SaveEditor.Core;

namespace H3SaveEditor.Gui;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // Texts are shown in the OS UI language when a translation file is available.
        I18n.SetLanguageAuto();
        // Enable visual styles on every path, including --selftest/--screenshot, so
        // verification screenshots match what the user sees on their screen.
        ApplicationConfiguration.Initialize();

        if (args.Length > 0 && (args[0] == "--selftest" || args[0] == "--screenshot"))
        {
            bool shot = args[0] == "--screenshot";
            MainForm.Headless = true;
            // Test hooks print through this: H3SED_DIAG_FILE also saves the text as UTF-8,
            // because the console codepage mangles Chinese output.
            string? diagPath = Environment.GetEnvironmentVariable("H3SED_DIAG_FILE");
            void Diag(string line)
            {
                Console.Error.WriteLine(line);
                if (!string.IsNullOrEmpty(diagPath)) System.IO.File.AppendAllText(diagPath, line + "\n", System.Text.Encoding.UTF8);
            }
            try
            {
                var rest = args[1..];
                string? png = null;
                if (shot) { png = rest.Length > 0 ? rest[0] : "h3sed-gui.png"; rest = rest[1..]; }
                using var form = new MainForm(rest);
                form.CreateControl();
                // A screenshot without a save file is valid: it shows the empty state.
                // Judge the load by the save, not by the visible list: the list can be filtered (rows with
                // no owner are hidden by default), so an empty list no longer means the file failed to parse.
                int totalHeroes = form.TestHeroCount();
                if (!shot && totalHeroes == 0)
                {
                    Console.Error.WriteLine("selftest: no heroes in the save");
                    Environment.Exit(2);
                }
                if (totalHeroes > 0)
                {
                    int heroIdx = 0;
                    var heroEnv = Environment.GetEnvironmentVariable("H3SED_SHOT_HERO");
                    if (int.TryParse(heroEnv, out var hi) && hi >= 0 && hi < totalHeroes) heroIdx = hi;
                    form.TestSelectHero(heroIdx);
                }
                var tabEnv = Environment.GetEnvironmentVariable("H3SED_SHOT_TAB");
                if (int.TryParse(tabEnv, out var tab)) form.TestSelectTab(tab);
                var sortEnv = Environment.GetEnvironmentVariable("H3SED_SHOT_SORT");
                if (int.TryParse(sortEnv, out var sortCol)) form.TestSortColumn(sortCol);
                var saveEnv = Environment.GetEnvironmentVariable("H3SED_TEST_SAVE");
                if (!string.IsNullOrEmpty(saveEnv)) form.TestEdit(3, saveEnv);
                var facEnv = Environment.GetEnvironmentVariable("H3SED_SHOT_FACTION");
                if (!string.IsNullOrEmpty(facEnv)) form.TestFilterFaction(facEnv);
                if (Environment.GetEnvironmentVariable("H3SED_FACTION_DEBUG") != null)
                    Console.Error.WriteLine("faction-debug: " + form.TestFactionDebug());
                var allEnv = Environment.GetEnvironmentVariable("H3SED_TEST_ALL");
                if (!string.IsNullOrEmpty(allEnv)) form.TestEditAll(allEnv);
                var driveEnv = Environment.GetEnvironmentVariable("H3SED_DRIVE_EDIT");
                if (!string.IsNullOrEmpty(driveEnv)) form.TestDriveEditors(driveEnv);
                var ballistaEnv = Environment.GetEnvironmentVariable("H3SED_BALLISTA_TEST");
                if (!string.IsNullOrEmpty(ballistaEnv))
                    Console.Error.WriteLine("ballista-test: " + form.TestBallistaCombo(ballistaEnv));
                if (Environment.GetEnvironmentVariable("H3SED_INV_POOL") != null)
                    Diag("inv-pool: " + form.TestInventoryPool());
                if (Environment.GetEnvironmentVariable("H3SED_MENU_LABELS") != null)
                    Diag("menu-labels: " + form.TestMenuLabels());
                var guardEnv = Environment.GetEnvironmentVariable("H3SED_EQUIP_GUARD");
                if (!string.IsNullOrEmpty(guardEnv))
                    Diag("equip-guard: " + form.TestEquipGuard(guardEnv));
                var menusEnv = Environment.GetEnvironmentVariable("H3SED_ROW_MENUS");
                if (!string.IsNullOrEmpty(menusEnv))
                    Console.Error.WriteLine("row-menus: " + form.TestRowMenus(menusEnv));
                // H3SED_PREQ_VERSION=auto|sod|hota asks which building rule book is live, or switches to
                // that game's book; the report names the edges the two books disagree about. It runs
                // before the town hooks below, so the picture and the tree they print follow the choice.
                var preVer = Environment.GetEnvironmentVariable("H3SED_PREQ_VERSION");
                if (!string.IsNullOrEmpty(preVer))
                    foreach (var line in form.TestPrereqTables(preVer).Split("\n"))
                        Diag("preq-version: " + line);
                // "H3SED_SHOT_TOWN=index" shows the garrison tab, "index:tab" picks any town tab.
                var townEnv = Environment.GetEnvironmentVariable("H3SED_SHOT_TOWN");
                if (!string.IsNullOrEmpty(townEnv))
                {
                    var tp = townEnv.Split(':', 2);
                    if (int.TryParse(tp[0], out var townIdx))
                        form.TestSelectTown(townIdx, tp.Length > 1 && int.TryParse(tp[1], out var tt) ? tt : 1);
                }
                if (Environment.GetEnvironmentVariable("H3SED_TOWN_DUMP") != null)
                    Diag("town-dump:\n" + form.TestTownDump());
                var bldEnv = Environment.GetEnvironmentVariable("H3SED_TOWN_BUILD");
                if (!string.IsNullOrEmpty(bldEnv))
                    Diag("town-build: " + form.TestToggleBuilding(bldEnv));
                var preEnv = Environment.GetEnvironmentVariable("H3SED_TOWN_PREQ");
                if (!string.IsNullOrEmpty(preEnv))
                    // Several checks at once: "0:13;0:15".
                    foreach (var one in preEnv.Split(';', StringSplitOptions.RemoveEmptyEntries))
                        Diag("town-preq: " + form.TestBuildingPrereq(one.Trim()));
                var clickEnv = Environment.GetEnvironmentVariable("H3SED_TOWN_CLICK");
                if (!string.IsNullOrEmpty(clickEnv))
                    foreach (var one in clickEnv.Split(';', StringSplitOptions.RemoveEmptyEntries))
                        Diag("town-click: " + form.TestClickBuilding(one.Trim()));
                // H3SED_GRAPH_PANEL=w says how wide the panel is that the building picture has to fit, so a
                // test can see both layouts it can produce: the bands a wide panel cuts, and the single wide
                // row a narrow one keeps. Only the width matters; the picture is always free to grow taller.
                var panelEnv = Environment.GetEnvironmentVariable("H3SED_GRAPH_PANEL");
                if (!string.IsNullOrEmpty(panelEnv) && int.TryParse(panelEnv, out int pw))
                    form.TestGraphPanelWidth(pw);
                var graphEnv = Environment.GetEnvironmentVariable("H3SED_TOWN_GRAPH");
                if (!string.IsNullOrEmpty(graphEnv))
                    foreach (var one in graphEnv.Split(';', StringSplitOptions.RemoveEmptyEntries))
                        Diag("town-graph: " + form.TestBuildingGraph(one.Trim()));
                // H3SED_ARC_POS lists "town:bit" the same way and prints where the picture places its
                // crossing arcs and junction dots, so a check can look at exactly those places in a saved picture.
                var arcEnv = Environment.GetEnvironmentVariable("H3SED_ARC_POS");
                if (!string.IsNullOrEmpty(arcEnv))
                {
                    var ap = arcEnv.Split(';', StringSplitOptions.RemoveEmptyEntries);
                    var where = (ap[0].Split(',', 2) is { Length: 2 } wh && int.TryParse(wh[1], out int aw)) ? aw : 1100;
                    // an optional third field gives the height to draw at: a picture taller than the
                    // default 1000 would otherwise cut off the marks low on it and the check would
                    // look for them outside the file.
                    int ah = 1000;
                    if (ap[0].Split(',') is { Length: 3 } wh3) int.TryParse(wh3[2], out ah);
                    ah = Math.Clamp(ah, 400, 4000);
                    form.TestGraphPanelWidth(where);
                    foreach (var one in ap[1..])
                        foreach (var line in form.TestCrossMarks(one.Trim(), where, ah).Split('\n'))
                            Diag("arc-pos: " + line);
                }
                // H3SED_SHOT_GRAPH=path,w,h,scrollX,scrollY draws the town picture into a file of its own.
                // A form that was never shown does not paint its children, and showing one is not allowed
                // here, so the picture is drawn straight into the file - the only way to look at the drawing,
                // including how it looks after a scroll bar was dragged.
                var graphShot = Environment.GetEnvironmentVariable("H3SED_SHOT_GRAPH");
                if (!string.IsNullOrEmpty(graphShot))
                {
                    var gp = graphShot.Split(',');
                    if (gp.Length == 5 && int.TryParse(gp[1], out int gw) && int.TryParse(gp[2], out int gh)
                        && int.TryParse(gp[3], out int gsx) && int.TryParse(gp[4], out int gsy))
                    {
                        if (gw == 0 && gh == 0)
                            form.TestRenderGraphFull(gp[0]);
                        else
                            form.TestRenderGraph(gp[0], gw, gh, gsx, gsy);
                        Diag("graph-shot: " + gp[0] + " engine=" + form.TestGraphEngineName());
                        Diag("graph-boxes: " + form.TestGraphBoxReport());
                    }
                }
                var treeEnv = Environment.GetEnvironmentVariable("H3SED_TOWN_TREE");
                if (!string.IsNullOrEmpty(treeEnv))
                    foreach (var one in treeEnv.Split(';', StringSplitOptions.RemoveEmptyEntries))
                        foreach (var line in form.TestBuildingTree(one.Trim()).Split('\n'))
                            Diag("town-tree: " + line);
                if (Environment.GetEnvironmentVariable("H3SED_EXIT_PROMPT") != null)
                    Diag("exit-prompt: " + form.TestExitPrompt());
                // H3SED_SHOT_LIST=list,row shows one of the three lists with a row picked out.
                var listShot = Environment.GetEnvironmentVariable("H3SED_SHOT_LIST");
                if (!string.IsNullOrEmpty(listShot))
                {
                    // Both "2:0" and "2,0" name list 2 with row 0, so either separator is accepted.
                    var lp = listShot.Split(new[] { ':', ',' }, 2);
                    if (int.TryParse(lp[0], out int listIdx))
                        Diag("shot-list: " + form.TestSelectListRow(listIdx,
                            lp.Length > 1 && int.TryParse(lp[1], out int rowIdx) ? rowIdx : 0));
                }
                // Players: read them, edit one field, write, read the written file back.
                if (Environment.GetEnvironmentVariable("H3SED_PLAYERS") != null)
                    Diag("players:\n" + form.TestPlayers());
                if (Environment.GetEnvironmentVariable("H3SED_LIST_STATE") != null)
                    Diag("list-state: " + form.TestListState());
                var playerEdit = Environment.GetEnvironmentVariable("H3SED_PLAYER_EDIT");
                if (!string.IsNullOrEmpty(playerEdit)) Diag("player-edit: " + form.TestEditPlayer(playerEdit));
                var playerSave = Environment.GetEnvironmentVariable("H3SED_PLAYER_SAVE");
                if (!string.IsNullOrEmpty(playerSave)) Diag("player-save: " + form.TestSaveAndReplay(playerSave));
                // The About box is plain labels, so its text is the whole feature: printing it shows a
                // missing translation without needing to click a button.
                if (Environment.GetEnvironmentVariable("H3SED_ABOUT") != null)
                    Diag("about:\n" + form.TestAbout());
                if (png != null)
                {
                    // Real Show off-screen: hidden forms do not paint child controls into DrawToBitmap.
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(-32000, -32000);
                    int sw = 1080, sh = 720;
                    var sizeEnv = Environment.GetEnvironmentVariable("H3SED_SHOT_SIZE");
                    if (sizeEnv != null)
                    {
                        var sp = sizeEnv.Split('x');
                        if (sp.Length == 2 && int.TryParse(sp[0], out var w0) && int.TryParse(sp[1], out var h0)) { sw = w0; sh = h0; }
                    }
                    form.Bounds = new Rectangle(-32000, -32000, sw, sh);
                    // The picture is taken from inside the real message loop, the way the program runs for the
                    // user: showing the window and pumping by hand never gets the window painted here.
                    using var shotTimer = new System.Windows.Forms.Timer { Interval = 1500 };
                    shotTimer.Tick += (_, _) =>
                    {
                        shotTimer.Stop();
                        if (Environment.GetEnvironmentVariable("H3SED_CLICK_DEBUG") != null)
                            Console.Error.WriteLine("click: " + form.TestClickDebug());
                        if (Environment.GetEnvironmentVariable("H3SED_DESC_DEBUG") != null)
                            Console.Error.WriteLine("desc: " + form.TestDesc());
                        try
                        {
                        // H3SED_SHOT_ABOUT=path draws the About box into a file of its own. It is shown
                        // for real, off screen, because a form that was never shown does not paint its
                        // children, and the box sizes itself from its labels so the picture is the size
                        // the user would get.
                        var aboutShot = Environment.GetEnvironmentVariable("H3SED_SHOT_ABOUT");
                        if (!string.IsNullOrEmpty(aboutShot))
                        {
                            using var about = form.BuildAboutBox();
                            about.StartPosition = FormStartPosition.Manual;
                            about.Location = new Point(-32000, -32000);
                            about.Show(form);
                            about.Refresh();
                            using var ab = new Bitmap(about.Width, about.Height);
                            about.DrawToBitmap(ab, new Rectangle(0, 0, about.Width, about.Height));
                            ab.Save(aboutShot, System.Drawing.Imaging.ImageFormat.Png);
                            Console.Error.WriteLine("about-shot: " + aboutShot + " " + about.Width + "x" + about.Height);
                            about.Close();
                        }
                            using var bmp = new Bitmap(form.Width, form.Height);
                            form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                            bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
                            Console.Error.WriteLine("screenshot: " + png + ", " + form.HeroList.Items.Count + " heroes listed");
                        }
                        catch (Exception e)
                        {
                            Console.Error.WriteLine("screenshot: FAILED " + e);
                            Environment.ExitCode = 3;
                        }
                        form.Close();
                    };
                    shotTimer.Start();
                    Application.Run(form);
                }
                else Console.Error.WriteLine("selftest: ok, " + totalHeroes + " heroes in the save, " +
                    form.HeroList.Items.Count + " listed");
                Environment.Exit(0);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("selftest: FAILED " + e);
                Environment.Exit(3);
            }
        }

        if (args.Length > 0 && args[0] == "--settings-test")
        {
            // Save pass: show then close, which runs OnFormClosing -> SaveWindowGeometry.
            var rest = args[1..];
            using (var form = new MainForm(rest))
            {
                form.Show();
                for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(50); }
                // Simulate the user resizing/moving the window before closing.
                form.Bounds = new Rectangle(120, 80, 1300, 900);
                form.TestSetBuildingChainOnly(true);
                for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(50); }
                form.Close();
            }
            string path = Environment.GetEnvironmentVariable("H3SED_SETTINGS_PATH")
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "h3sed", "gui.settings");
            Console.Error.WriteLine("settings-file: " + (File.Exists(path) ? File.ReadAllText(path).Replace("\n", "|") : "MISSING"));
            // Restore pass: show a fresh form; its final size must equal the saved bounds.
            using var form2 = new MainForm(rest);
            form2.Show();
            for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(50); }
            Console.Error.WriteLine("restored: w=" + form2.Width + " h=" + form2.Height + " loc=" + form2.Location + " state=" + form2.WindowState +
                " heroW=[" + string.Join(",", form2.TestHeroWidths()) + "]" +
                " splitX=" + form2.TestSplitX() + " buildChainOnly=" + form2.TestBuildingChainOnlyChecked());
            form2.Close();
            Environment.Exit(0);
        }

        Application.Run(new MainForm(args));
    }
}
