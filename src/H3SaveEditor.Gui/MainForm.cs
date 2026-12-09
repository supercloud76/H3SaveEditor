using H3SaveEditor.Core;
using System.Collections;
using System.Globalization;

namespace H3SaveEditor.Gui;

/// <summary>Main window: hero/town list on the left, editable tabs on the right.</summary>
public class MainForm : Form
{
    private Savefile? Sf;
    private string FilePath = "";
    private Hero? Current;
    private Town? CurrentTown;
    private bool Loading;
    /// <summary>Something in the loaded save differs from the file on disk. Only the two Commit
    /// handlers raise it (every editor path ends up in one of them) and a successful write clears it.</summary>
    private bool Unsaved;
    private string ClosePrompt = "";
    private int HeroSortColumn = -1;
    private bool HeroSortAscending = true;
    private string[] HeroColumnTitles = Array.Empty<string>();
    private int TownSortColumn = -1;
    private bool TownSortAscending = true;
    private string[] TownColumnTitles = Array.Empty<string>();
    // Coalesces geometry saves: fires ~1.5 s after the last move/resize.
    private readonly System.Windows.Forms.Timer GeoSaveTimer = new() { Interval = 1500 };
    private SplitContainer? MainSplit;
    private int pendingSplitX = -1;
    private string[] SkillLevelsEn = { "Basic", "Advanced", "Expert" };

    /// <summary>Set by --selftest: report errors instead of showing dialogs.</summary>
    public static bool Headless;

    private readonly ToolTip Tips = new();
    private readonly ToolStrip Toolbar = new() { GripStyle = ToolStripGripStyle.Hidden };
    private readonly ToolStripButton TbOpen = new() { DisplayStyle = ToolStripItemDisplayStyle.Text, Padding = new Padding(S(6), S(2), S(6), S(2)) };
    private readonly ToolStripButton TbSave = new() { DisplayStyle = ToolStripItemDisplayStyle.Text, Padding = new Padding(S(6), S(2), S(6), S(2)) };
    private readonly ToolStripButton TbSaveAs = new() { DisplayStyle = ToolStripItemDisplayStyle.Text, Padding = new Padding(S(6), S(2), S(6), S(2)) };
    private readonly ToolStripButton TbAbout = new() { DisplayStyle = ToolStripItemDisplayStyle.Text, Padding = new Padding(S(6), S(2), S(6), S(2)) };
    private readonly StatusStrip StatusBar = new();
    private readonly ToolStripStatusLabel StatusLabel = new("");
    // AutoSize=false everywhere: .NET's default true makes layout measure every dropdown
    // item on first show, which cost seconds on the inventory/equipment/army tabs.
    // The two lists are switched the same way the detail panels on the right are switched: one tab
    // strip, one page per list.
    private readonly TabControl ListTabs = new() { Dock = DockStyle.Fill };
    private readonly ToolStripDropDown FactionDrop = new();
    private readonly CheckedListBox FactionBox = new() { CheckOnClick = true, IntegralHeight = false, Width = S(150), Height = S(200) };
    private readonly Button BtnFactionAll = new() { AutoSize = true }, BtnFactionNone = new() { AutoSize = true }, BtnFactionOk = new() { AutoSize = true };
    // The hero list and the town list keep their own ticks. On a full map most heroes have no owner, so the
    // hero list leaves 中立 off; the towns a map leaves unowned are still places worth editing, so the town
    // list ticks everything (user: 让城镇列表保留中立). Slot 0 is the hero list, slot 1 the town list.
    private readonly List<string>[] FactionAllNames = { new(), new() };
    private readonly HashSet<string>[] FactionChecked = { new(), new() };
    private int FactionMode;
    private bool FactionFilterLoading;
    public readonly ListView HeroList = new();
    public readonly ListView TownList = new();
    public readonly ListView PlayerList = new();
    private readonly TabControl Tabs = new() { Dock = DockStyle.Fill };
    private readonly TabControl TownTabs = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly TabControl PlayerTabs = new() { Dock = DockStyle.Fill, Visible = false };
    // A player has no name in the save, only a number, so the detail side is a plain list of the
    // seven amounts the game shows in its top bar.
    private readonly Label PlayerName = new();
    private readonly List<NumericUpDown> PlayerNums = new();
    private Player? CurrentPlayer;
    private string[] PlayerColumnTitles = Array.Empty<string>();
    private int PlayerSortColumn = -1;
    private bool PlayerSortAscending = true;

    // map info strip under the menu: name + version row, then scrollable description
    private readonly Panel MapPanel = new() { Dock = DockStyle.Top, Height = S(150), Padding = new Padding(S(8), S(2), S(8), S(6)) };
    private readonly Panel MapTop = new() { Dock = DockStyle.Top, Height = S(24) };
    private readonly Label MapNameLabel = new() { AutoSize = true, Dock = DockStyle.Left, Padding = new Padding(0, S(3), S(10), 0) };
    private readonly Label MapVersionLabel = new() { AutoSize = true, Dock = DockStyle.Right, Padding = new Padding(S(10), S(3), 0, 0) };
    private readonly Label MapDescLabel = new() { AutoSize = true, Dock = DockStyle.Left, Padding = new Padding(0, S(5), S(6), 0) };
    private readonly TextBox MapDesc = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, WordWrap = true };
    // right-hand facts column: build numbers and dates are read-only display, never editors
    private readonly Panel MapInfoPanel = new() { Dock = DockStyle.Right, Width = S(170) };
    // A two-column table puts every label directly beside its value at any DPI. Two separately
    // docked auto-sized columns collapsed the label column to nothing, and the values then
    // slid left over the labels, which is what made the row look covered by the description.
    private readonly TableLayoutPanel MapInfoGrid = new()
    {
        Dock = DockStyle.Top,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        ColumnCount = 2,
        RowCount = 6,
    };
    private readonly Label[] MapInfoKeyLabels = new Label[6], MapInfoValueLabels = new Label[6];

    // profile tab
    private readonly TextBox ProfName = new(), ProfFaction = new(), ProfStatus = new(), ProfLocation = new(), ProfBio = new();

    // stats tab
    private readonly NumericUpDown NumAttack = new(), NumDefense = new(), NumPower = new(), NumKnowledge = new();
    private readonly NumericUpDown NumExp = new(), NumLevel = new(), NumMana = new(), NumMoveTotal = new(), NumMoveLeft = new();
    private readonly CheckBox ChkSpellbook = new(), ChkAmmo = new(), ChkTent = new();
    private readonly ComboBox ComboBallista = new();
    // The machine value the combo was loaded with; saves keep unknown artifacts (e.g. Disguise) intact.
    private string LoadedBallista = "";
    // Dropdown labels for combination artifacts: display text <-> stored name, rebuilt per file.
    private readonly Dictionary<string, string> ComboDisplayNames = new();
    private readonly Dictionary<string, string> ComboModelNames = new();
    private readonly Button BtnSetFromLevel = new(), BtnSetFromExp = new(), BtnApply = new();
    private readonly Button BtnRefillMana = new(), BtnRefillMove = new();

    // skills tab
    private readonly FlowLayoutPanel SkillRows = new() { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
    private readonly ComboBox SkillAddCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = S(240) };
    private readonly Button SkillAddBtn = new() { AutoSize = true };
    private readonly List<string> SkillAddEn = new();

    // army editors (hero army and town garrison)
    private readonly ArmyEditor HeroArmy = new(), TownArmy = new();

    // equipment / inventory / spells
    // Same as the army editor: sized to its content, never docked, so the scroll host can show both bars.
    private readonly TableLayoutPanel EquipGrid = new() { ColumnCount = 3, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
    private readonly Dictionary<string, ComboBox> EquipCombos = new();
    // Full dropdown pools per equipment slot, so a slot can be reopened after a combination
    // artifact releases it.
    private readonly Dictionary<string, string[]> EquipPools = new();
    private readonly TableLayoutPanel InvGrid = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 9 };
    private readonly List<ComboBox> InvCombos = new();
    private readonly CheckedListBox SpellBox = new();
    private readonly List<string> SpellBoxEn = new();
    private readonly Button BtnSpellAll = new() { AutoSize = true }, BtnSpellClear = new() { AutoSize = true };

    // town buildings tab: the whole building tree of one town in one picture, where each box is a building
    // and the checkbox inside it is what stands in the save. The bit last clicked is remembered by number,
    // because building or demolishing something redraws the picture from the save and that would lose it.
    private readonly Label BuildingNote = new() { AutoSize = true };
    private readonly CheckBox BuildingChainOnly = new() { AutoSize = true };
    private readonly BuildingGraphView BuildingGraph = new();
    private int BuildingGraphBit = -1;
    private Town? BuildingGraphTown;
    // What the picture is drawn from. Keeping it means a test hook reads the same boxes and arrows the
    // user sees instead of a second copy of the rules that could drift.
    private List<BuildingGraphView.Node> GraphItems = new();
    private List<(int From, int To)> GraphEdges = new();

    // town profile tab
    private readonly TextBox TownName = new(), TownFaction = new(), TownType = new(), TownLocation = new(), TownGarrison = new(), TownVisiting = new();

    private static readonly (string Key, string Label)[] PrimaryFields =
    {
        ("attack", "Attack"), ("defense", "Defense"), ("power", "Spell Power"), ("knowledge", "Knowledge"),
    };

    private static readonly (string Key, string Label)[] SlotLabels =
    {
        ("helm", "Helm"), ("cloak", "Cloak"), ("neck", "Neck"), ("weapon", "Weapon"), ("shield", "Shield"),
        ("armor", "Armor"), ("lefthand", "Left hand"), ("righthand", "Right hand"), ("feet", "Feet"),
        ("side1", "Side slot 1"), ("side2", "Side slot 2"), ("side3", "Side slot 3"), ("side4", "Side slot 4"),
        ("side5", "Side slot 5"), ("ballista", "Ballista"), ("ammo", "Ammo Cart"), ("tent", "First Aid Tent"),
        ("catapult", "Catapult"), ("spellbook", "Spellbook"),
    };

    /// <summary>Slot display names as literals so the i18n extractor can find them.</summary>
    private static string SlotLabel(string key) => key switch
    {
        "helm" => I18n.T("Helm"),
        "cloak" => I18n.T("Cloak"),
        "neck" => I18n.T("Neck"),
        "weapon" => I18n.T("Weapon"),
        "shield" => I18n.T("Shield"),
        "armor" => I18n.T("Armor"),
        "lefthand" => I18n.T("Left hand"),
        "righthand" => I18n.T("Right hand"),
        "feet" => I18n.T("Feet"),
        "side1" => I18n.T("Side slot 1"),
        "side2" => I18n.T("Side slot 2"),
        "side3" => I18n.T("Side slot 3"),
        "side4" => I18n.T("Side slot 4"),
        "side5" => I18n.T("Side slot 5"),
        "ballista" => I18n.T("Ballista"),
        "ammo" => I18n.T("Ammo Cart"),
        "tent" => I18n.T("First Aid Tent"),
        "catapult" => I18n.T("Catapult"),
        "spellbook" => I18n.T("Spellbook"),
        _ => key,
    };

    // The process is DPI-aware, so this reads the real screen DPI (e.g. 144 at 150%).
    private static readonly float DpiScale = InitDpiScale();

    private static float InitDpiScale()
    {
        try { using var g = Graphics.FromHwnd(IntPtr.Zero); return Math.Max(1f, g.DpiY / 96f); }
        catch { return 1f; }
    }

    /// <summary>
    /// Scales a design-time pixel value (specified at 96 DPI) to the screen DPI.
    /// Nothing in this form relies on framework auto-scaling, so every absolute size
    /// goes through this helper and stays proportional on high-DPI screens.
    /// </summary>
    private static int S(int designPx) => (int)Math.Round(designPx * DpiScale);

    public MainForm(string[] args)
    {
        Text = AppTitle;
        MinimumSize = new Size(S(640), S(480));

        TbOpen.Text = I18n.T("Open...");
        TbSave.Text = I18n.T("Save");
        TbSaveAs.Text = I18n.T("Save as...");
        TbAbout.Text = I18n.T("About");
        TbOpen.ToolTipText = I18n.T("Open...") + " (Ctrl+O)";
        TbSave.ToolTipText = I18n.T("Save") + " (Ctrl+S)";
        // The About box works with no file open, so its tooltip is the only thing it needs.
        TbAbout.ToolTipText = I18n.T("About");
        TbOpen.Click += (_, _) => DoOpen();
        TbSave.Click += (_, _) => DoSave();
        TbSaveAs.Click += (_, _) => DoSaveAs();
        TbAbout.Click += (_, _) => ShowAbout();
        Toolbar.Items.AddRange(new ToolStripItem[] { TbOpen, TbSave, TbSaveAs, TbAbout });

        HeroList.Dock = DockStyle.Fill;
        HeroList.View = View.Details;
        HeroList.FullRowSelect = true;
        HeroList.HideSelection = false;
        KeepSelectionReadable(HeroList);
        HeroList.MultiSelect = false;
        HeroList.Columns.Add(I18n.T("Hero"), S(126));
        HeroList.Columns.Add(I18n.T("Faction"), S(58));
        HeroList.Columns.Add(I18n.T("Level"), S(42));
        HeroList.Columns.Add(I18n.T("Attack"), S(46));
        HeroList.Columns.Add(I18n.T("Defense"), S(46));
        HeroList.Columns.Add(I18n.T("Power"), S(42));
        HeroList.Columns.Add(I18n.T("Knowledge"), S(46));
        HeroList.Columns.Add(I18n.T("Movement left / total"), S(110));
        HeroList.Columns.Add(I18n.T("Mana"), S(44));
        HeroList.Columns.Add(I18n.T("Status"), S(58));
        HeroColumnTitles = HeroList.Columns.Cast<ColumnHeader>().Select(c => c.Text).ToArray();
        HeroList.ColumnClick += (_, e) => OnHeroColumnClick(e.Column);
        HeroList.SelectedIndexChanged += (_, _) => ShowHero(HeroList.SelectedItems.Count > 0 ? HeroList.SelectedItems[0].Tag as Hero : null);

        TownList.Dock = DockStyle.Fill;
        TownList.View = View.Details;
        TownList.FullRowSelect = true;
        TownList.HideSelection = false;
        KeepSelectionReadable(TownList);
        TownList.MultiSelect = false;
        TownList.Columns.Add(I18n.T("Town"), S(200));
        TownList.Columns.Add(I18n.T("Faction"), S(100));
        TownList.Columns.Add(I18n.T("Type"), S(110));
        TownList.Columns.Add(I18n.T("Location"), S(110));
        TownColumnTitles = TownList.Columns.Cast<ColumnHeader>().Select(c => c.Text).ToArray();
        TownList.ColumnClick += (_, e) => OnTownColumnClick(e.Column);
        TownList.SelectedIndexChanged += (_, _) => ShowTown(TownList.SelectedItems.Count > 0 ? TownList.SelectedItems[0].Tag as Town : null);

        // The third entry next to heroes and towns: one row per player, with the resources the game
        // shows in its top bar. Selecting a row opens the same numbers on the right, editable.
        PlayerList.Dock = DockStyle.Fill;
        PlayerList.View = View.Details;
        PlayerList.FullRowSelect = true;
        PlayerList.HideSelection = false;
        KeepSelectionReadable(PlayerList);
        PlayerList.MultiSelect = false;
        PlayerList.Columns.Add(I18n.T("Player"), S(70));
        foreach (var key in Player.ResourceKeys)
        {
            // Gold and the total reach eight digits, so those two columns are made wider than the rest.
            PlayerList.Columns.Add(ResourceLabel(key), key == "gold" ? S(80) : S(58));
        }
        PlayerList.Columns.Add(I18n.T("Total"), S(82));
        PlayerColumnTitles = PlayerList.Columns.Cast<ColumnHeader>().Select(c => c.Text).ToArray();
        PlayerList.ColumnClick += (_, e) => SortPlayerColumn(e.Column);
        PlayerList.SelectedIndexChanged += (_, _) =>
            ShowPlayer(PlayerList.SelectedItems.Count > 0 ? PlayerList.SelectedItems[0].Tag as Player : null);
        BtnFactionAll.Text = I18n.T("Select all");
        BtnFactionNone.Text = I18n.T("Clear");
        BtnFactionAll.Click += (_, _) => SetAllFactions(true);
        BtnFactionNone.Click += (_, _) => SetAllFactions(false);
        // Checking applies the filter at once, so OK only needs to dismiss the popup.
        BtnFactionOk.Text = I18n.T("OK");
        BtnFactionOk.Click += (_, _) => FactionDrop.Close();
        var facBtns = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        facBtns.Controls.Add(BtnFactionAll);
        facBtns.Controls.Add(BtnFactionNone);
        facBtns.Controls.Add(BtnFactionOk);
        FactionBox.Dock = DockStyle.Fill;
        FactionBox.ItemCheck += (_, e) =>
        {
            if (FactionFilterLoading) return;
            var name = (string)FactionBox.Items[e.Index]!;
            if (e.NewValue == CheckState.Checked) FactionChecked[FactionMode].Add(name);
            else FactionChecked[FactionMode].Remove(name);
            UpdateFactionButton();
            PopulateHeroList();
            PopulateTownList();
        };
        var facPanel = new Panel { Size = new Size(S(170), S(250)) };
        facPanel.Controls.Add(FactionBox);
        facPanel.Controls.Add(facBtns);
        // A plain Panel has no PreferredSize, so the host must keep the panel's own size.
        FactionDrop.Items.Add(new ToolStripControlHost(facPanel) { AutoSize = false, Size = new Size(S(170), S(250)) });
        // One page per list; the tab strip is the switch, and the page that is showing is the only one
        // that draws its list. Heroes stay first, as before.
        var heroPage = new TabPage(I18n.T("Heroes"));
        var townPage = new TabPage(I18n.T("Towns"));
        heroPage.Controls.Add(HeroList);
        townPage.Controls.Add(TownList);
        ListTabs.TabPages.Add(heroPage);
        ListTabs.TabPages.Add(townPage);
        var playerPage = new TabPage(I18n.T("Players"));
        playerPage.Controls.Add(PlayerList);
        ListTabs.TabPages.Add(playerPage);
        ListTabs.SelectedIndexChanged += (_, _) => ShowListSide(ListTabs.SelectedIndex);

        var split = new SplitContainer { Dock = DockStyle.Fill, Size = new Size(1000, 600) };
        MainSplit = split;
        split.Panel1MinSize = S(100);
        split.Panel2MinSize = S(150);
        Load += (_, _) =>
        {
            // Restore after DPI auto-scaling has run, so saved physical pixels are applied as-is.
            if (!Headless) RestoreWindowGeometry();
            try
            {
                int sd = pendingSplitX >= 0 ? pendingSplitX : Math.Max(S(360), ClientSize.Width * 3 / 5);
                split.SplitterDistance = Math.Max(split.Panel1MinSize, sd);
            }
            catch (InvalidOperationException) { }
            ApplySectionSpacing();
        };
        split.Panel1.Padding = new Padding(S(8));
        split.Panel1.Controls.Add(ListTabs);
        split.Panel2.Padding = new Padding(S(8));
        split.Panel2.Controls.Add(Tabs);
        split.Panel2.Controls.Add(TownTabs);
        split.Panel2.Controls.Add(PlayerTabs);

        BuildProfileTab(); BuildStatsTab(); BuildSkillsTab(); BuildArmyTab();
        BuildEquipmentTab(); BuildInventoryTab(); BuildSpellsTab(); BuildTownTabs();
        BuildPlayerTabs();
        HeroArmy.OnCommit = CommitHero;
        TownArmy.OnCommit = CommitTown;

        StatusBar.Items.Add(StatusLabel);
        MapTop.Controls.Add(MapNameLabel);
        MapTop.Controls.Add(MapVersionLabel);
        MapDescLabel.Text = I18n.T("Description") + ":";
        MapPanel.Controls.Add(MapDesc);
        MapPanel.Controls.Add(MapDescLabel);
        MapPanel.Controls.Add(MapTop);
        // Added last so the docking order leaves the top row to MapTop and the right column
        // below it to this panel; MapDesc (Fill) then wraps inside what is left.
        MapInfoGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        MapInfoGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (int i = 0; i < MapInfoKeyLabels.Length; i++)
        {
            // Rows are added in display order; the table places each label beside its value.
            MapInfoGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            MapInfoKeyLabels[i] = new Label { AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Left, Margin = new Padding(0, S(1), S(6), 0) };
            MapInfoValueLabels[i] = new Label { AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Left, Margin = new Padding(0, S(1), 0, 0) };
            MapInfoGrid.Controls.Add(MapInfoKeyLabels[i], 0, i);
            MapInfoGrid.Controls.Add(MapInfoValueLabels[i], 1, i);
        }
        MapInfoPanel.Controls.Add(MapInfoGrid);
        MapPanel.Controls.Add(MapInfoPanel);
        Controls.Add(split);
        Controls.Add(StatusBar);
        Controls.Add(MapPanel);
        Controls.Add(Toolbar);

        SetEmptyState(true);
        GeoSaveTimer.Tick += (_, _) => { GeoSaveTimer.Stop(); SaveWindowGeometry(); };
        LocationChanged += (_, _) => RestartGeoSave();
        SizeChanged += (_, _) => RestartGeoSave();

        if (args.Length > 0) OpenFile(args[0]);
    }

    /// <summary>Keyboard shortcuts, previously on the removed File menu.</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.O)) { DoOpen(); return true; }
        if (keyData == (Keys.Control | Keys.S)) { DoSave(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            GeoSaveTimer.Stop();
            GeoSaveTimer.Dispose();
            Tips.Dispose();
            FactionDrop.Dispose();
        }
        base.Dispose(disposing);
    }

    /// <summary>
    /// Section gaps are recomputed from the monitor DPI at load time (14 px at 96 DPI, scaled up
    /// proportionally on high-DPI screens) so spacing looks the same everywhere. This runs after the
    /// remembered column widths have been applied, so it is also the one place that can promise a column
    /// is never narrower than its own header: a header title can get longer between versions, and a
    /// half-shown title reads as broken. The extra width is the sort arrow and the header's own padding.
    /// </summary>
    private void ApplySectionSpacing()
    {
        float f = DeviceDpi / 96f;
        int gap = (int)Math.Round(14 * f);
        foreach (ListView list in new[] { HeroList, TownList })
            foreach (ColumnHeader c in list.Columns)
            {
                int need = TextRenderer.MeasureText(c.Text, list.Font).Width + 14;
                if (c.Width < need) c.Width = need;
            }
        MapTop.Height = (int)Math.Round(24 * f) + gap;
        MapPanel.Padding = new Padding((int)Math.Round(8 * f), (int)Math.Round(4 * f), (int)Math.Round(8 * f), gap);
        MapDescLabel.Padding = new Padding(0, (int)Math.Round(5 * f), (int)Math.Round(6 * f), 0);
        MapInfoPanel.Padding = new Padding(0, (int)Math.Round(24 * f) + gap, (int)Math.Round(8 * f), 0);
        for (int i = 0; i < MapInfoKeyLabels.Length; i++)
        {
            MapInfoKeyLabels[i].Margin = new Padding(0, (int)Math.Round(1 * f), (int)Math.Round(6 * f), 0);
            MapInfoValueLabels[i].Margin = new Padding(0, (int)Math.Round(1 * f), 0, 0);
        }
        LayoutMapInfo();
    }

    /// <summary>The facts column is as wide as its widest row. A fixed width clipped the longest
    /// value (the in-game date) and left the value labels overlapping the labels they belong to,
    /// so the width follows the content instead; the upper bound keeps the description usable.</summary>
    private void LayoutMapInfo()
    {
        if (!MapInfoGrid.IsHandleCreated) return;
        int natural = MapInfoGrid.GetPreferredSize(new Size(int.MaxValue, int.MaxValue)).Width;
        int needed = natural + MapInfoPanel.Padding.Horizontal + S(4);
        int max = Math.Max(S(170), ClientSize.Width * 2 / 5);
        if (MapInfoPanel.Width != Math.Clamp(needed, S(170), max)) MapInfoPanel.Width = Math.Clamp(needed, S(170), max);
        // A wider or narrower facts column can need more rows than the strip currently allows.
        EnforceMapStripHeight();
    }

    /// <summary>
    /// The map strip keeps a share of the window height (28%, clamped) so the hero
    /// list stays usable in small windows and the description grows in large ones. The
    /// floor is not a fixed guess: the facts column has to show all of its rows, so the
    /// strip is never shorter than that column asks to be.
    /// </summary>
    protected override void OnClientSizeChanged(EventArgs e)
    {
        base.OnClientSizeChanged(e);
        EnforceMapStripHeight();
    }

    private void EnforceMapStripHeight()
    {
        float f = DeviceDpi / 96f;
        int infoHeight = MapInfoGrid.IsHandleCreated
            ? MapInfoGrid.GetPreferredSize(new Size(int.MaxValue, int.MaxValue)).Height
                + MapInfoPanel.Padding.Vertical + MapPanel.Padding.Vertical
            : 0;
        int floor = Math.Max((int)(64 * f), infoHeight + (int)(8 * f));
        int share = (int)Math.Round(ClientSize.Height * 0.28);
        int h = Math.Clamp(share, floor, Math.Max(floor, Math.Max((int)(200 * f), (int)(ClientSize.Height * 0.4))));
        if (MapPanel.Height != h) MapPanel.Height = h;
    }

    // ---------------- window geometry persistence ----------------

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!Headless)
        {
            GeoSaveTimer.Stop();
            if (!ConfirmClose())
            {
                e.Cancel = true;
                return;
            }
            SaveWindowGeometry();
        }
        base.OnFormClosing(e);
    }

    /// <summary>Refuses to throw away edits on the way out. Yes writes the same file first, No closes as
    /// it is, Cancel or a failed write keeps the window open. Headless never opens a dialog: the prompt
    /// text stays in ClosePrompt and the close is refused, which is what the exit test reads back.</summary>
    private bool ConfirmClose()
    {
        if (!Unsaved || Sf == null) return true;
        ClosePrompt = I18n.TF("Save changes to {0} before closing?", Path.GetFileName(FilePath));
        if (Headless) return false;
        var answer = MessageBox.Show(this, ClosePrompt, AppTitle,
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
        return answer switch
        {
            DialogResult.No => true,
            DialogResult.Yes => WriteTo(FilePath),
            _ => false,
        };
    }

    /// <summary>Exit guard for the headless tests: an edit has to block the close and produce a prompt,
    /// and with nothing pending the close has to go through. Nothing is written here.</summary>
    public string TestExitPrompt()
    {
        if (Sf == null) return "error: no savegame loaded";
        ClosePrompt = "";
        Unsaved = true;
        bool blocked = !ConfirmClose();
        bool prompted = ClosePrompt.Length > 0;
        Unsaved = false;
        bool allowed = ConfirmClose();
        if (!blocked || !prompted || !allowed)
            return $"error: blocked={blocked} prompted={prompted} allowed={allowed}";
        return "ok: dirty blocks the close with a prompt, clean closes";
    }

    /// <summary>Title bar text. The English wording is the translation key, so the po file can
    /// carry a localized product name; the file name is appended by the callers that have one.</summary>
    private static string AppTitle => I18n.T("Heroes3 Savegame Editor");

    /// <summary>Version as the build stamped it: 1.0.0 plus the commit the sources came from. Shown in
    /// the About box, which is where a bug report picks its version line from.</summary>
    private static string VersionText()
    {
        // The attribute is read through the instance overload on purpose: GetCustomAttribute<T> is an
        // extension method that would need another using line in this file.
        var attr = typeof(MainForm).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .FirstOrDefault() as System.Reflection.AssemblyInformationalVersionAttribute;
        // The build stamps the full commit after a '+', which is more line noise than anyone reads; the
        // short form still names one exact build.
        var info = attr?.InformationalVersion ?? "1.0";
        int plus = info.IndexOf('+');
        if (plus < 0) return info;
        var sha = info[(plus + 1)..];
        return info[..plus] + " (" + (sha.Length > 8 ? sha[..8] : sha) + ")";
    }

    /// <summary>The program this one was modified from. The address is shown in the About box and is
    /// clickable there; the two translations of that line must keep the {0} placeholder.</summary>
    internal const string UpstreamUrl = "https://github.com/suurjaak/h3sed";

    /// <summary>What the About box says. Kept apart from the dialog so the dialog and the test hook
    /// cannot drift apart, and so a missing translation shows up in a log file.</summary>
    private static List<string> AboutText()
    {
        var lines = new List<string>
        {
            I18n.T("Heroes3 Savegame Editor"),
            I18n.T("Version") + ": " + VersionText(),
            "",
            I18n.T("Edit heroes, towns and player resources in Heroes 3 and HotA savegames."),
            I18n.TF("Modified from the implementation at {0}.", UpstreamUrl),
            "",
            // The rest is technical and stays the same in every language: these are the lines to paste
            // into a bug report when the interface text or a translated name looks wrong. The runtime
            // string already begins with ".NET", so nothing is prefixed to it.
            System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
            I18n.T("Interface language") + ": " + I18n.Language,
        };
        var dir = AppContext.BaseDirectory;
        foreach (var path in I18n.MountedList)
        {
            // A translation file normally sits next to the program, so its path is shown relative to the
            // program folder; spelling out the whole absolute path only makes the box wide.
            var rel = Path.GetRelativePath(dir, path);
            lines.Add("  " + (rel.StartsWith("..", StringComparison.Ordinal) ? path : rel));
        }
        // The credit for the changes goes last (user: 修改者：supercloud 放在最下面). The blank line keeps
        // it from looking like one more entry in the file list above it.
        lines.Add("");
        lines.Add(I18n.TF("Modified by: {0}", "supercloud"));
        return lines;
    }

    /// <summary>Opens the browser on a link from the About box. Someone clicks it to go read something,
    /// so a machine without a browser association must not take the dialog down with it.</summary>
    private static void OpenUrl(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // The full address is printed on the same line, so the click is only a shortcut.
        }
    }

    /// <summary>Builds the About box. Separate from ShowAbout so a test run can draw it without waiting
    /// on a modal dialog. Everything sizes itself from the labels, so a longer translation makes the
    /// box wider instead of cutting text off, and every length goes through S().</summary>
    internal Form BuildAboutBox()
    {
        var dlg = new Form
        {
            Text = I18n.T("About"),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            Font = Font,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
        };
        var grid = new TableLayoutPanel
        {
            ColumnCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(S(14), S(12), S(14), S(10)),
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        // The first line is the product name, so it gets the emphasized font; an empty line is kept as
        // a space because an empty label has no height and would close the gap.
        bool first = true;
        foreach (var line in AboutText())
        {
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            // A line carrying the upstream address becomes a link: reading an address off the screen and
            // opening it are different things, and selecting text out of a label is a nuisance.
            int at = line.IndexOf(UpstreamUrl, StringComparison.Ordinal);
            Control label = at >= 0
                ? new LinkLabel { AutoSize = true, Text = line, LinkArea = new LinkArea(at, UpstreamUrl.Length) }
                : new Label { AutoSize = true, Text = line.Length == 0 ? " " : line };
            if (label is LinkLabel link)
            {
                string target = UpstreamUrl;
                link.LinkClicked += (_, _) => OpenUrl(target);
            }
            label.Margin = new Padding(0, 0, 0, S(2));
            if (first) label.Font = new Font(Font.FontFamily, Font.Size * 1.35f, FontStyle.Bold);
            grid.Controls.Add(label);
            first = false;
        }
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var ok = new Button
        {
            AutoSize = true,
            Text = I18n.T("OK"),
            DialogResult = DialogResult.OK,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, S(8), 0, 0),
            Padding = new Padding(S(12), S(2), S(12), S(2)),
        };
        grid.Controls.Add(ok);
        dlg.Controls.Add(grid);
        // OK closes the box for Enter and for Esc, so there is no way to get stuck here.
        dlg.AcceptButton = ok;
        dlg.CancelButton = ok;
        return dlg;
    }

    private void ShowAbout()
    {
        using var dlg = BuildAboutBox();
        dlg.ShowDialog(this);
    }

    /// <summary>Test hook: the About text as it would be shown.</summary>
    public string TestAbout() => string.Join("\n", AboutText());

    private static string SettingsPath =>
        Environment.GetEnvironmentVariable("H3SED_SETTINGS_PATH")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "h3sed", "gui.settings");

    private void RestoreWindowGeometry()
    {
        bool foundSize = false;
        try
        {
            foreach (var line in File.ReadAllLines(SettingsPath))
            {
                var eq = line.IndexOf('=');
                if (eq < 0) continue;
                var (key, val) = (line[..eq], line[(eq + 1)..]);
                if (key == "size" && TryParseWH(val, out var sz))
                {
                    foundSize = true;
                    Width = Math.Max(MinimumSize.Width, sz.Width);
                    Height = Math.Max(MinimumSize.Height, sz.Height);
                }
                else if (key == "pos" && TryParseXY(val, out var pt) &&
                    Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(new Rectangle(pt.X, pt.Y, 40, 40))))
                {
                    StartPosition = FormStartPosition.Manual;
                    Location = pt;
                }
                else if (key == "bounds" && TryParseBounds(val, out var b))
                {
                    // Old single-line format; -1,-1 means the OS picked the spot, so skip the position.
                    foundSize = true;
                    Width = Math.Max(MinimumSize.Width, b.Width);
                    Height = Math.Max(MinimumSize.Height, b.Height);
                    if (b.X >= 0 && b.Y >= 0 && Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(b)))
                    {
                        StartPosition = FormStartPosition.Manual;
                        Location = b.Location;
                    }
                }
                else if (key == "state" && Enum.TryParse(val, out FormWindowState st)) WindowState = st;
                else if (key == "heroW") ApplySavedWidths(HeroList, val);
                else if (key == "townW") ApplySavedWidths(TownList, val);
                else if (key == "splitX" && int.TryParse(val, out var sx) && sx >= 0) pendingSplitX = sx;
                else if (key == "buildChainOnly") BuildingChainOnly.Checked = val == "1";
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        // The 1024x768 default applies only when the settings file holds no usable size.
        if (!foundSize) { Width = S(1024); Height = S(768); }
    }

    private void RestartGeoSave()
    {
        if (Headless) return;
        GeoSaveTimer.Stop();
        GeoSaveTimer.Start();
    }

    private void SaveWindowGeometry()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            // DesktopBounds asks Win32 for the real window rectangle. RestoreBounds reads the
            // internal cache, which keeps the stale (-1,-1) left by WindowsDefaultLocation.
            var b = WindowState == FormWindowState.Normal ? DesktopBounds : RestoreBounds;
            string heroW = string.Join(",", HeroList.Columns.Cast<ColumnHeader>().Select(c => c.Width));
            string townW = string.Join(",", TownList.Columns.Cast<ColumnHeader>().Select(c => c.Width));
            int sx = -1;
            try { sx = MainSplit?.SplitterDistance ?? -1; } catch (InvalidOperationException) { }
            File.WriteAllText(SettingsPath,
                $"size={b.Width},{b.Height}\n" +
                (b.X >= 0 && b.Y >= 0 ? $"pos={b.X},{b.Y}\n" : "") +
                $"state={WindowState}\nheroW={heroW}\ntownW={townW}\n" +
                (sx >= 0 ? $"splitX={sx}\n" : "") +
                $"buildChainOnly={(BuildingChainOnly.Checked ? 1 : 0)}\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Restores mouse-resized column widths saved by a previous run.</summary>
    private static void ApplySavedWidths(ListView list, string s)
    {
        var p = s.Split(',');
        if (p.Length != list.Columns.Count) return;
        for (int i = 0; i < p.Length; i++)
            if (int.TryParse(p[i], out var w) && w >= 20 && w <= 4000) list.Columns[i].Width = w;
    }

    private static bool TryParseBounds(string s, out Rectangle r)
    {
        r = Rectangle.Empty;
        var p = s.Split(',');
        if (p.Length != 4) return false;
        if (!int.TryParse(p[0], out var x) || !int.TryParse(p[1], out var y) ||
            !int.TryParse(p[2], out var w) || !int.TryParse(p[3], out var h)) return false;
        if (w < 200 || h < 150) return false;
        r = new Rectangle(x, y, w, h);
        return true;
    }

    private static bool TryParseWH(string s, out Size sz)
    {
        sz = Size.Empty;
        var p = s.Split(',');
        if (p.Length != 2) return false;
        if (!int.TryParse(p[0], out var w) || !int.TryParse(p[1], out var h)) return false;
        if (w < 200 || h < 150) return false;
        sz = new Size(w, h);
        return true;
    }

    private static bool TryParseXY(string s, out Point pt)
    {
        pt = Point.Empty;
        var p = s.Split(',');
        if (p.Length != 2) return false;
        if (!int.TryParse(p[0], out var x) || !int.TryParse(p[1], out var y)) return false;
        pt = new Point(x, y);
        return true;
    }

    // ---------------- tab builders ----------------

    private void BuildProfileTab()
    {
        var page = new TabPage(I18n.T("Profile")) { Padding = new Padding(S(10)) };
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 5 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddRow(grid, 0, I18n.T("Hero"), ProfName);
        AddRow(grid, 1, I18n.T("Faction"), ProfFaction);
        AddRow(grid, 2, I18n.T("Status"), ProfStatus);
        AddRow(grid, 3, I18n.T("Location"), ProfLocation);
        var bioLabel = new Label { Text = I18n.T("Biography"), AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Left };
        ProfBio.Multiline = true; ProfBio.ReadOnly = true; ProfBio.ScrollBars = ScrollBars.Vertical;
        ProfBio.Dock = DockStyle.Fill; ProfBio.MinimumSize = new Size(0, S(120));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        grid.Controls.Add(bioLabel, 0, 4);
        grid.Controls.Add(ProfBio, 1, 4);
        page.Controls.Add(grid);
        Tabs.TabPages.Add(page);
    }

    private static void AddRow(TableLayoutPanel grid, int row, string label, Control input)
    {
        input.Dock = DockStyle.Fill;
        if (input is TextBox tb) tb.ReadOnly = true;
        var lbl = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Left };
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(lbl, 0, row);
        grid.Controls.Add(input, 1, row);
    }

    private void BuildStatsTab()
    {
        var page = new TabPage(I18n.T("Stats")) { Padding = new Padding(S(10)) };
        var grid = new TableLayoutPanel { ColumnCount = 4, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        for (int i = 0; i < 4; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        void Num(NumericUpDown n, decimal max)
        {
            n.Maximum = max; n.Minimum = 0; n.Width = S(110); n.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        }
        Num(NumAttack, 255); Num(NumDefense, 255); Num(NumPower, 255); Num(NumKnowledge, 255);
        Num(NumLevel, 255); Num(NumMana, 65535);
        Num(NumExp, uint.MaxValue); Num(NumMoveTotal, uint.MaxValue); Num(NumMoveLeft, uint.MaxValue);

        int row = 0;
        void Add(string label, Control c, Control? extra = null)
        {
            var lbl = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Left, Padding = new Padding(0, S(4), S(6), 0) };
            grid.Controls.Add(lbl, 0, row);
            grid.Controls.Add(c, 1, row);
            if (extra != null) { extra.Anchor = AnchorStyles.Top | AnchorStyles.Left; grid.Controls.Add(extra, 2, row); }
            row++;
        }

        Add(I18n.T("Attack"), NumAttack);
        Add(I18n.T("Defense"), NumDefense);
        Add(I18n.T("Spell Power"), NumPower);
        Add(I18n.T("Knowledge"), NumKnowledge);
        BtnSetFromExp.Text = I18n.T("Set from experience");
        BtnSetFromExp.AutoSize = true;
        BtnSetFromExp.Click += (_, _) => { if (Current == null || Loading) return; Current.Stats.Set("level", (int)Current.LevelFromExperience()); CommitHero(); };
        Add(I18n.T("Level"), NumLevel, BtnSetFromExp);
        BtnSetFromLevel.Text = I18n.T("Set from level");
        BtnSetFromLevel.AutoSize = true;
        BtnSetFromLevel.Click += (_, _) => { if (Current == null || Loading) return; Current.Stats.Set("exp", Current.ExperienceFromLevel()); CommitHero(); };
        Add(I18n.T("Experience"), NumExp, BtnSetFromLevel);
        // Movement total is a game-computed value (h3sed keeps it read-only); editing it
        // would not survive a save, so the box is display-only.
        NumMoveTotal.ReadOnly = true;
        // Movement total is display-only: grey out the spinner buttons and ignore wheel steps.
        foreach (Control child in NumMoveTotal.Controls) child.Enabled = false;
        NumMoveTotal.MouseWheel += (_, _) => { };
        BtnRefillMana.Text = I18n.T("Refill to total");
        BtnRefillMana.AutoSize = true;
        BtnRefillMana.Click += (_, _) => RefillMana();
        Add(I18n.T("Spell points"), NumMana, BtnRefillMana);
        Add(I18n.T("Movement total"), NumMoveTotal);
        BtnRefillMove.Text = I18n.T("Refill to total");
        BtnRefillMove.AutoSize = true;
        BtnRefillMove.Click += (_, _) => RefillMovement();
        Add(I18n.T("Movement left"), NumMoveLeft, BtnRefillMove);

        ChkSpellbook.Text = I18n.T("Spellbook"); ChkAmmo.Text = I18n.T("Ammo Cart"); ChkTent.Text = I18n.T("First Aid Tent");
        foreach (var c in new Control[] { ChkSpellbook, ChkAmmo, ChkTent })
        { c.AutoSize = true; c.Anchor = AnchorStyles.Top | AnchorStyles.Left; }
        var chkPanel = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Left };
        chkPanel.Controls.AddRange(new Control[] { ChkSpellbook, ChkAmmo, ChkTent });
        Add(I18n.T("War machines"), chkPanel);

        ComboBallista.DropDownStyle = ComboBoxStyle.DropDownList;
        ComboBallista.Items.AddRange(new object[] { I18n.T("(none)"), I18n.TC("machine", "Ballista"), I18n.TC("machine", "Cannon") });
        ComboBallista.AutoSize = false; ComboBallista.Width = S(110); ComboBallista.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        Add(I18n.T("Ballista or Cannon"), ComboBallista);

        BtnApply.Text = I18n.T("Apply");
        BtnApply.AutoSize = true;
        BtnApply.Click += (_, _) => ApplyStats();
        var btnPanel = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Left };
        btnPanel.Controls.Add(BtnApply);
        grid.Controls.Add(btnPanel, 1, row);

        // The stats rows are taller than the side panel, and a docked grid is clipped instead of scrolled.
        // Sizing to content inside an AutoScroll host gives back both bars, same as the army and equipment tabs.
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroll.Controls.Add(grid);
        page.Controls.Add(scroll);
        Tabs.TabPages.Add(page);
    }

    private void BuildSkillsTab()
    {
        var page = new TabPage(I18n.T("Skills")) { Padding = new Padding(S(10)) };
        SkillAddBtn.Text = I18n.T("Add");
        SkillAddBtn.Click += (_, _) =>
        {
            if (Current == null || Loading || SkillAddCombo.SelectedIndex < 0 || SkillAddCombo.SelectedIndex >= SkillAddEn.Count) return;
            Current.Skills.Add(new SkillEntry { Name = SkillAddEn[SkillAddCombo.SelectedIndex], Level = SkillLevelsEn[0] });
            RefreshSkills();
            CommitHero();
        };
        var addPanel = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, S(6), 0, 0) };
        addPanel.Controls.Add(SkillAddCombo);
        addPanel.Controls.Add(SkillAddBtn);
        page.Controls.Add(SkillRows);
        page.Controls.Add(addPanel);
        Tabs.TabPages.Add(page);
    }

    private void BuildArmyTab()
    {
        var page = new TabPage(I18n.T("Army")) { Padding = new Padding(S(10)) };
        // Text buttons widened the rows; a scroll host keeps them reachable in narrow panels.
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroll.Controls.Add(HeroArmy);
        page.Controls.Add(scroll);
        Tabs.TabPages.Add(page);
    }

    private void BuildEquipmentTab()
    {
        var page = new TabPage(I18n.T("Equipment")) { Padding = new Padding(S(10)) };
        // (label, combo, options button), each column sized to its content.
        for (int i = 0; i < 3; i++) EquipGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroll.Controls.Add(EquipGrid);
        page.Controls.Add(scroll);
        Tabs.TabPages.Add(page);
    }

    private void BuildInventoryTab()
    {
        var page = new TabPage(I18n.T("Inventory")) { Padding = new Padding(S(10)) };
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        // Three groups of (number, combo, options button); every column sizes to its content.
        for (int i = 0; i < 9; i++) InvGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        scroll.Controls.Add(InvGrid);
        page.Controls.Add(scroll);
        Tabs.TabPages.Add(page);
    }

    private void BuildSpellsTab()
    {
        var page = new TabPage(I18n.T("Spells")) { Padding = new Padding(S(10)) };
        SpellBox.CheckOnClick = true;
        SpellBox.MultiColumn = true;
        SpellBox.IntegralHeight = false;
        SpellBox.Dock = DockStyle.Fill;
        SpellBox.ItemCheck += (_, e) =>
        {
            if (Loading || Current == null) return;
            var name = SpellBoxEn[e.Index];
            if (e.NewValue == CheckState.Checked) { if (!Current.Spells.Contains(name)) Current.Spells.Add(name); }
            else Current.Spells.Remove(name);
            Current.Spells.Sort(StringComparer.Ordinal);
            CommitHero();
        };
        // One multi-column list; the control itself decides how many columns fit.
        SpellBox.ColumnWidth = S(190);
        BtnSpellAll.Text = I18n.T("Select all");
        BtnSpellClear.Text = I18n.T("Clear");
        BtnSpellAll.Click += (_, _) =>
        {
            if (Current == null || Sf == null || Loading) return;
            Current.Spells = new List<string>(Sf.V.Spells);
            Current.Spells.Sort(StringComparer.Ordinal);
            Loading = true;
            for (int i = 0; i < SpellBox.Items.Count; i++) SpellBox.SetItemChecked(i, true);
            Loading = false;
            CommitHero();
        };
        BtnSpellClear.Click += (_, _) =>
        {
            if (Current == null || Loading) return;
            Current.Spells.Clear();
            Loading = true;
            for (int i = 0; i < SpellBox.Items.Count; i++) SpellBox.SetItemChecked(i, false);
            Loading = false;
            CommitHero();
        };
        var btns = new FlowLayoutPanel { AutoSize = true, Padding = new Padding(0, S(6), 0, 0) };
        btns.Controls.Add(BtnSpellAll);
        btns.Controls.Add(BtnSpellClear);
        // The list fills the area above the buttons; its width decides how many columns fit.
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(SpellBox, 0, 0);
        layout.Controls.Add(btns, 0, 1);
        page.Controls.Add(layout);
        Tabs.TabPages.Add(page);
    }

    private void BuildTownTabs()
    {
        var prof = new TabPage(I18n.T("Profile")) { Padding = new Padding(S(10)) };
        var grid = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddRow(grid, 0, I18n.T("Town"), TownName);
        AddRow(grid, 1, I18n.T("Faction"), TownFaction);
        AddRow(grid, 2, I18n.T("Type"), TownType);
        AddRow(grid, 3, I18n.T("Location"), TownLocation);
        AddRow(grid, 4, I18n.T("Garrison"), TownGarrison);
        AddRow(grid, 5, I18n.T("Visiting hero"), TownVisiting);
        prof.Controls.Add(grid);
        TownTabs.TabPages.Add(prof);

        var gar = new TabPage(I18n.T("Army")) { Padding = new Padding(S(10)) };
        var garScroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        garScroll.Controls.Add(TownArmy);
        gar.Controls.Add(garScroll);
        TownTabs.TabPages.Add(gar);

        var bld = new TabPage(I18n.T("Buildings")) { Padding = new Padding(S(10)) };
        var bldGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
        bldGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bldGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        bldGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        bldGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        bldGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        bldGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        BuildingNote.Text = BuildingNoteText;
        BuildingNote.Dock = DockStyle.Fill;
        bldGrid.Controls.Add(BuildingNote, 0, 0);
        var graphTitle = new Label { Text = I18n.T("All the buildings of this town"), AutoSize = true, Font = new Font(BuildingGraph.Font, FontStyle.Bold), Margin = new Padding(S(2), S(6), S(2), S(2)) };
        bldGrid.Controls.Add(graphTitle, 0, 1);
        // What the picture means, written above it: the box inside a name is a checkbox, and the fill colour
        // is the kind of building. Those are the two things a box says, and nothing else.
        var bldLegend = new Label
        {
            Text = I18n.T("The box inside each name is a checkbox: ticked means the building stands in the save. Click a box to build or demolish that building. The fill colour says what kind of building it is; the arrows and the frame of a box wear the colour of the building they start from."),
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(S(2), S(0), S(2), S(4))
        };
        bldGrid.Controls.Add(bldLegend, 0, 2);
        BuildingChainOnly.Text = I18n.T("Change only the selected building and its upgrade slot; leave other buildings unchanged");
        BuildingChainOnly.Margin = new Padding(S(2), S(0), S(2), S(4));
        BuildingChainOnly.CheckedChanged += (_, _) => BuildingNote.Text = BuildingChainOnly.Checked
            ? I18n.T("Building adds only lower stages in the same slot. Demolishing keeps other dependent buildings unchanged.")
            : BuildingNoteText;
        bldGrid.Controls.Add(BuildingChainOnly, 0, 3);
        // The whole town's build order in one picture, the way the rule books print it. Clicking a box is the
        // edit itself, so there is nothing to select first and no second panel to keep in step with it.
        BuildingGraph.Dock = DockStyle.Fill;
        BuildingGraph.NodeClicked += OnBuildingBoxClicked;
        bldGrid.Controls.Add(BuildingGraph, 0, 4);
        bld.Controls.Add(bldGrid);
        TownTabs.TabPages.Add(bld);
    }

    /// <summary>A box in the picture was clicked. The box is the building, so the click builds or demolishes
    /// it, and what stands in the save right now decides which of the two the click means.</summary>
    private void OnBuildingBoxClicked(int bit)
    {
        if (Loading || CurrentTown == null) return;
        ApplyBuildingToggle(bit, !Town.Standing(CurrentTown.Buildings, bit, CurrentTown.Profile.Type ?? -1));
    }

    /// <summary>The one place that writes a building to the save, reached from either tree: build that
    /// building and whatever it still lacks, or demolish it and everything built on top of it.</summary>
    private void ApplyBuildingToggle(int bit, bool ticked)
    {
        if (Loading || CurrentTown == null || CurrentTown.BuildingsOff < 0) return;
        // Clicking a node also means "this is the building I am looking at", and the tree is rebuilt
        // right below, which loses the selection. The bit number is remembered so the cause-chain panel
        // follows the click instead of falling back to the hint text.
        BuildingGraphBit = bit;
        int race = CurrentTown.Profile.Type ?? -1;
        var tb = GameData.TownBuildings;
        var note = new List<string>();
        if (ticked)
        {
            // The game refuses to build a Capitol under no Castle or a Silo under no Marketplace, so
            // the missing premises are built first, each after its own premises.
            var premises = BuildingChainOnly.Checked
                ? tb.BuildingChain(race, bit).TakeWhile(stage => stage != bit)
                    .Where(stage => !Town.Standing(CurrentTown.Buildings, stage, race))
                : tb.MissingPrereqs(race, CurrentTown.Buildings, bit);
            foreach (var p in premises)
            {
                CurrentTown.SetBuilding(p, true);
                note.Add(BuildingBitName(race, p));
            }
            CurrentTown.SetBuilding(bit, true);
        }
        else
        {
            // A stage that a higher stage replaced is shown as built, but the save carries no flag for it
            // of its own, so clearing that box means nothing by itself. Put the box back and name the
            // building that has to be cleared instead.
            if (Town.ReplacedBy(CurrentTown.Buildings, bit, race) >= 0)
            {
                Loading = true;
                try { RefreshBuildings(CurrentTown); }
                finally { Loading = false; }
                StatusLabel.Text = I18n.TF("{0} was replaced by {1}. Clear that one first.",
                    BuildingBitName(race, bit), BuildingBitName(race, Town.ReplacedBy(CurrentTown.Buildings, bit, race)));
                return;
            }
            foreach (var d in BuildingChainOnly.Checked
                ? Enumerable.Empty<int>()
                : tb.Dependents(race, CurrentTown.Buildings, bit))
            {
                // Forced by a missing prerequisite: no step back to the stage below.
                CurrentTown.SetBuilding(d, false, stepDown: false);
                note.Add(BuildingBitName(race, d));
            }
            CurrentTown.SetBuilding(bit, false);
        }
        Loading = true;
        try { RefreshBuildings(CurrentTown); }
        finally { Loading = false; }
        CommitTown();
        string joined = string.Join(", ", note);
        if (note.Count > 0)
            StatusLabel.Text = ticked ? I18n.TF("Also built: {0}", joined) : I18n.TF("Also removed: {0}", joined);
    }

    /// <summary>Show the buildings of one town as the whole building tree of that town. The boxes carry the
    /// save, so the picture is drawn from the save again whenever anything is built or demolished; the bit the
    /// user last clicked stays marked out, because redrawing the picture would otherwise lose it.</summary>
    private void RefreshBuildings(Town? town)
    {
        if (!ReferenceEquals(BuildingGraphTown, town))
        {
            BuildingGraphTown = town;
            BuildingGraphBit = -1;
        }
        bool editable = town != null && town.BuildingsOff >= 0;
        BuildingGraph.Enabled = editable;
        BuildingChainOnly.Enabled = editable;
        BuildingNote.Text = editable
            ? BuildingChainOnly.Checked
                ? I18n.T("Building adds only lower stages in the same slot. Demolishing keeps other dependent buildings unchanged.")
                : BuildingNoteText
            : I18n.T("This game version does not store town buildings in a readable form.");
        ShowBuildingGraph();
    }

    /// <summary>
    /// Rows of the three building groups as (save bit number, display name), each building listed one
    /// step under the building that has to come first. Standard buildings own bits 0-18, town specific
    /// ones 19-28 and dwellings 30-43; a set bit that no table names still gets a numbered entry, so
    /// nothing built stays invisible.
    /// </summary>
    private static (List<KeyValuePair<int, string>> Standard, List<KeyValuePair<int, string>> Special,
                    List<KeyValuePair<int, string>> Dwellings) BuildingRows(Town? town)
    {
        var t = GameData.TownBuildings;
        long mask = town?.Buildings ?? 0;
        int race = town?.Profile.Type ?? -1;

        var (standard, special, dwell) = BuildingBitsOf(town);

        List<KeyValuePair<int, string>> Rows(List<int> bits) =>
            t.ForestOrder(race, bits)
             .Select(p => new KeyValuePair<int, string>(p.Bit, new string('\u3000', p.Depth) + BuildingLabel(p.Bit, mask, race)))
             .ToList();
        return (Rows(standard), Rows(special), Rows(dwell));
    }

    /// <summary>Which building bits a town has rows for: the three groups from the tables, less the slots
    /// that are not buildings of this town (see TownBuildingTable.HiddenBits). A set bit that no table
    /// names is left out too: hotA 1.6 and later fill more of those slots than the tables cover, and a
    /// box reading only "建筑 27" is noise in a picture whose job is to show what can be built. The save
    /// keeps the bit either way, so the mask is still written back unchanged. The row lists and the
    /// one-picture graph both come from this, so the two can never disagree about which buildings the
    /// town has.</summary>
    private static (List<int> Standard, List<int> Special, List<int> Dwellings) BuildingBitsOf(Town? town)
    {
        var t = GameData.TownBuildings;
        int race = town?.Profile.Type ?? -1;
        var hidden = t.HiddenBits(race);
        var standard = Enumerable.Range(0, t.Common.Count)
            .Where(i => t.Common[i].Length > 0 && !hidden.Contains(i)).ToList();
        var special = new List<int>();
        if (t.Specials.TryGetValue(race, out var sp))
            for (int i = 0; i < sp.Count; i++)
                if (sp[i].Length > 0 && !hidden.Contains(19 + i)) special.Add(19 + i);
        var dw = t.Dwellings.TryGetValue(race, out var dl) ? dl : t.GenericDwellings;
        var dwell = Enumerable.Range(0, Math.Min(dw.Count, 14))
            .Where(i => dw[i].Length > 0 && !hidden.Contains(30 + i)).Select(i => 30 + i).ToList();

        return (standard, special, dwell);
    }

    /// <summary>Row text: the name, then what is still missing before it could be built. Whether this map
    /// offers the building at all is not written here - the rule-book drawing shows that by leaving the row
    /// without a box, and a row here can be ticked either way because the missing pieces get built first.</summary>
    private static string BuildingLabel(int bit, long mask, int race)
    {
        string name = BuildingBitName(race, bit);
        if (!Town.Standing(mask, bit, race))
        {
            var miss = GameData.TownBuildings.MissingPrereqs(race, mask, bit);
            if (miss.Count > 0)
                name += " " + I18n.TF("(needs: {0})", string.Join(", ", miss.Select(p => BuildingBitName(race, p))));
        }
        return name;
    }

    /// <summary>The English table name for one building bit, or null when no table names it: the name
    /// the display text and the colour of a box are found from. The table itself, including what a town
    /// cannot have, is TownBuildingTable.</summary>
    private static string? BuildingEnglishName(int race, int bit) =>
        GameData.TownBuildings.EnglishName(race, bit);

    /// <summary>Display name for any building bit, needed when a row names its prerequisites.</summary>
    private static string BuildingBitName(int race, int bit)
    {
        string? en = BuildingEnglishName(race, bit);
        if (en is not { Length: > 0 }) return I18n.TF("Building {0}", bit);
        // H3SED_GRAPH_EN=1 keeps the English label so a test picture measures exactly like the
        // standalone reference program, which draws the Mermaid names as written.
        if (GraphEnglishLabels) return en;
        return DataNames.Display("building", en);
    }

    // Set once from H3SED_GRAPH_EN; only affects the building picture labels in test shots.
    static readonly bool GraphEnglishLabels = Environment.GetEnvironmentVariable("H3SED_GRAPH_EN") != null;

    /// <summary>Draw every building the current town can have: each one a box with a checkbox in it, and an
    /// arrow only from the buildings that have to exist first. This is what the buildings tab shows, and it
    /// is filled here rather than from a click handler so that the picture follows opening a town, changing
    /// to another one, or building anything, whether or not the control has a window of its own yet.</summary>
    private void ShowBuildingGraph()
    {
        if (CurrentTown == null)
        {
            GraphItems = new();
            GraphEdges = new();
            BuildingGraph.ShowModel(GraphItems, GraphEdges, I18n.T("Open a town to see all of its buildings."));
            return;
        }
        int race = CurrentTown.Profile.Type ?? -1;
        var (standard, special, dwell) = BuildingBitsOf(CurrentTown);
        var bits = standard.Concat(special).Concat(dwell).Distinct().ToList();
        // The rule-book Mermaid stored in the program is the first choice for the picture: it carries the
        // exact tree the official chart draws. When it covers this town and version - and every name in it
        // resolves to a save-file bit - its arrows are used as they are written; otherwise the program falls
        // back to the prerequisite table it has always used.
        var mm = TryMermaidGraph(race, CurrentTown.Buildings, bits, BuildingGraphBit);
        (GraphItems, GraphEdges) = mm ?? BuildTownGraph(race, CurrentTown.Buildings, bits, BuildingGraphBit);
        BuildingGraph.ShowModel(GraphItems, GraphEdges, "");
    }

    /// <summary>The rule-book Mermaid picture for the current town, or null to use the table engine. The
    /// classic book is used for every pre-HotA save and the HotA one for hotA/* saves, matching how the
    /// prerequisite tables pick their version. A box only appears when the town offers that building, so a
    /// node the town cannot have simply drops out together with its arrows.</summary>
    // H3SED_GRAPH_ALL=1 makes every box appear, whether or not the town offers it. Used only to draw the
    // whole rule-book picture next to the standalone reference renderer for comparison.
    static readonly bool GraphAll = Environment.GetEnvironmentVariable("H3SED_GRAPH_ALL") != null;

    private (List<BuildingGraphView.Node>, List<(int From, int To)>)? TryMermaidGraph(int race, long mask, List<int> bits, int pick)
    {
        string version = Sf?.VersionKey ?? "";
        bool classic = version.Length > 0 && !version.StartsWith("hota", StringComparison.Ordinal);
        if (!TownBuildingMermaid.Graphs.TryGetValue(race + "," + classic, out var text)) return null;
        var parsed = TownBuildingMermaidParser.Parse(text, race);
        if (parsed == null) return null;
        var inside = GraphAll ? new HashSet<int>(parsed.Bits) : new HashSet<int>(bits);
        var tb = GameData.TownBuildings;
        // The rule book names a towns grail building something the tables do not carry (Colossus, Spirit
        // Guardian). In all-boxes mode it is added under the bit the tables use for that town.
        if (GraphAll)
        {
            int gb = tb.GrailBit(race);
            if (gb >= 0) foreach (var b in parsed.Bits)
                if (!inside.Contains(b) && tb.EnglishName(race, b) is null && !inside.Contains(gb)) inside.Add(gb);
        }
        // Row depth: one deeper than the deepest premise, so every arrow points down and a chain such as
        // the mage guilds drops straight below itself - the same rule the table engine uses.
        var premises = parsed.Bits.ToDictionary(b => b, _ => new List<int>());
        foreach (var (from, to) in parsed.Edges)
            if (premises.TryGetValue(to, out var list) && inside.Contains(from)) list.Add(from);
        var level = parsed.Bits.ToDictionary(b => b, _ => 0);
        for (int round = 0; round <= parsed.Bits.Count; round++)
        {
            bool moved = false;
            foreach (var (bit, pres) in premises)
            {
                int want = 0;
                foreach (var p in pres)
                    if (level.TryGetValue(p, out var deep)) want = Math.Max(want, deep + 1);
                if (want > level[bit]) { level[bit] = want; moved = true; }
            }
            if (!moved) break;
        }
        var nodes = new List<BuildingGraphView.Node>();
        for (int i = 0; i < parsed.Bits.Count; i++)
        {
            int bit = parsed.Bits[i];
            if (!inside.Contains(bit)) continue;
            string en = tb.EnglishName(race, bit) ?? "";
            var kind = bit == 26 || bit == tb.GrailBit(race) || en.StartsWith("Grail", StringComparison.OrdinalIgnoreCase)
                ? BuildingGraphView.Kind.Root : MermaidKindOf(race, bit);
            string? fill = i < parsed.Fills.Count && parsed.Fills[i].Length > 0 ? parsed.Fills[i] : null;
            string cls = i < parsed.Classes.Count ? parsed.Classes[i] : "";
            nodes.Add(new BuildingGraphView.Node(bit, level[bit], BuildingBitName(race, bit),
                Town.Standing(mask, bit, race), bit == pick, kind, fill, cls));
        }
        var edges = parsed.Edges.Where(e => inside.Contains(e.From) && inside.Contains(e.To)).Distinct().ToList();
        if (nodes.Count < 2 || edges.Count == 0) return null;   // GraphAll keeps every box the rule book lists.
        nodes.Sort((a, b) => a.Level != b.Level ? a.Level.CompareTo(b.Level) : a.Bit.CompareTo(b.Bit));
        return (nodes, edges);
    }

    /// <summary>Rule-book colour group for a bit, read from the same English name the table engine uses.</summary>
    private static BuildingGraphView.Kind MermaidKindOf(int race, int bit)
    {
        string en = GameData.TownBuildings.EnglishName(race, bit) ?? "";
        if (bit >= 0 && bit <= 4) return BuildingGraphView.Kind.Guild;
        if (bit == 5 || bit == 11 || bit == 12 || bit == 13) return BuildingGraphView.Kind.Hall;
        if (bit >= 7 && bit <= 9) return BuildingGraphView.Kind.Defence;
        if (bit == 10) return BuildingGraphView.Kind.Root;
        if (bit == 14 || bit == 15) return BuildingGraphView.Kind.Market;
        if (bit == 6 || (bit >= 16 && bit <= 18)) return BuildingGraphView.Kind.Craft;
        if (bit >= 30 && bit <= 43) return BuildingGraphView.Kind.Dwelling;
        _ = en;
        return BuildingGraphView.Kind.Special;
    }

    /// <summary>One town's whole building tree as boxes and arrows.
    ///
    /// An arrow is drawn only from a building that is truly needed and cannot be reached by way of another
    /// premise of the same building. That is the transitive reduction, and it is what keeps the picture free
    /// of the extra lines a plain premise list would draw: a Castle already needs the Fortress, which already
    /// needs the Fort, so the rule books draw no arrow from the Castle to the Fort, and neither does this.
    ///
    /// A row is one deeper than the deepest row any of its premises sits in, so every arrow points down and
    /// the rows read as the order a town can be built in. Every stage of every building takes a row of its
    /// own, exactly as the rule-book charts print them: the next stage of a chain drops straight below the
    /// stage before it, and an arrow spans rows only where it leads into a building whose other premises
    /// already sit deeper.</summary>
    private static (List<BuildingGraphView.Node>, List<(int From, int To)>) BuildTownGraph(
        int race, long mask, List<int> bits, int pick)
    {
        var tb = GameData.TownBuildings;
        var inside = new HashSet<int>(bits);
        var premises = bits.ToDictionary(b => b,
            b => tb.DirectPremises(race, b).Where(p => p != b && inside.Contains(p)).Distinct().OrderBy(x => x).ToList());

        // Whether one premise is already reached by walking down through the other premises of the same
        // building. The "seen" set stops a premise cycle from walking forever.
        bool Reaches(int from, int target, HashSet<int> seen)
        {
            if (!seen.Add(from)) return false;
            foreach (var p in premises[from])
                if (p == target || Reaches(p, target, seen)) return true;
            return false;
        }

        var edges = new List<(int From, int To)>();
        foreach (var b in bits.OrderBy(x => x))
            foreach (var p in premises[b])
            {
                if (premises[b].Any(q => q != p && Reaches(q, p, new HashSet<int>()))) continue;
                if (!edges.Contains((p, b))) edges.Add((p, b));
            }

        // Every stage of every building takes a row of its own, one deeper than its deepest premise. That is
        // how the rule-book charts print a town, and it keeps every arrow short: the next stage of a chain
        // drops straight below the stage before it, and only an arrow leading into a building whose other
        // premises already sit deeper has to span more than one row.
        var level = bits.ToDictionary(b => b, _ => 0);
        for (int round = 0; round <= bits.Count; round++)
        {
            bool moved = false;
            foreach (var b in bits.OrderBy(x => x))
            {
                int want = 0;
                foreach (var p in premises[b])
                    if (level.TryGetValue(p, out var deep)) want = Math.Max(want, deep + 1);
                if (want > level[b]) { level[b] = want; moved = true; }
            }
            if (!moved) break;
        }

        // What a box is filled with. The groups are the ones the rule-book trees colour, so a coloured blob
        // means the same kind of building a player recognises from the town screen.
        BuildingGraphView.Kind KindOf(int bit)
        {
            string en = BuildingEnglishName(race, bit) ?? "";
            if (bit == 26 || en.StartsWith("Grail", StringComparison.OrdinalIgnoreCase)) return BuildingGraphView.Kind.Root;
            if (bit >= 0 && bit <= 4) return BuildingGraphView.Kind.Guild;
            if (bit == 5 || bit == 11 || bit == 12 || bit == 13) return BuildingGraphView.Kind.Hall;
            if (bit >= 7 && bit <= 9) return BuildingGraphView.Kind.Defence;
            if (bit == 10) return BuildingGraphView.Kind.Root;
            if (bit == 14 || bit == 15) return BuildingGraphView.Kind.Market;
            if (bit == 6 || (bit >= 16 && bit <= 18)) return BuildingGraphView.Kind.Craft;
            if (bit >= 30 && bit <= 43) return BuildingGraphView.Kind.Dwelling;
            return BuildingGraphView.Kind.Special;
        }

        var nodes = bits
            .Select(b => new BuildingGraphView.Node(b, level[b], BuildingBitName(race, b),
                Town.Standing(mask, b, race), b == pick, KindOf(b)))
            .OrderBy(n => n.Level).ThenBy(n => n.Bit)
            .ToList();
        return (nodes, edges);
    }

    /// <summary>The same picture as text, one line per box indented by its level and then the arrows. The
    /// test hooks print this, so a wrong level or a missing arrow fails a test rather than looking odd on
    /// screen.</summary>
    private string GraphLines()
    {
        var rows = GraphItems.OrderBy(n => n.Level).ThenBy(n => n.Bit)
            .Select(n => new string('.', n.Level) + n.Bit + " " + n.Name +
                         (n.Built ? "" : " " + I18n.T("(not built)")) + (n.Picked ? "  <- picked" : ""));
        var arrows = GraphEdges.Select(e => "edge " + e.From + "->" + e.To);
        return string.Join("\n", rows.Concat(arrows));
    }

    /// <summary>Children of the cause chain in one direction, walked with a "seen" set so a cycle or a
    /// shared prerequisite stops after its first mention.</summary>
    private List<TreeNode> GraphNodes(int race, long mask, int rootBit, bool reverse)
    {
        var tb = GameData.TownBuildings;
        var shown = new HashSet<int> { rootBit };
        TreeNode Node(int bit)
        {
            string name = BuildingBitName(race, bit);
            if (!shown.Add(bit)) return new TreeNode(name + " " + I18n.T("(see above)"));
            if (!Town.Standing(mask, bit, race)) name += " " + I18n.T("(not built)");
            var node = new TreeNode(name);
            var next = reverse ? tb.DirectDependents(race, bit) : tb.DirectPremises(race, bit);
            foreach (var n in next) node.Nodes.Add(Node(n));
            return node;
        }
        var roots = reverse ? tb.DirectDependents(race, rootBit) : tb.DirectPremises(race, rootBit);
        return roots.Select(Node).ToList();
    }

    /// <summary>The text above the picture; one literal, because the message extractor only joins a couple of
    /// continued string parts.</summary>
    private static string BuildingNoteText => I18n.T("Click a building in the picture to build it, or click it again to demolish it. An upgrade replaces the stage below it. Missing prerequisites are built automatically; demolishing a building removes what needs it.");

    // ---------------- per-file data setup ----------------

    /// <summary>Fill combos and lists that depend on the opened file's game version.</summary>
    private void PopulateDataTabs()
    {
        var v = Sf!.V;
        ComboDisplayNames.Clear();
        ComboModelNames.Clear();
        foreach (var comboName in v.CombinationArtifacts.Keys)
        {
            string display = I18n.TF("{0} (combination artifact)", DataNames.Display("artifact", comboName));
            ComboDisplayNames[comboName] = display;
            ComboModelNames[display] = comboName;
        }
        if (v.SkillLevels.Count > 0) SkillLevelsEn = v.SkillLevels.ToArray();
        HeroArmy.PopulateCreatures(v);
        TownArmy.PopulateCreatures(v);

        EquipGrid.Controls.Clear();
        EquipCombos.Clear();
        EquipPools.Clear();
        int row = 0;
        foreach (var (key, label) in SlotLabels)
        {
            if (!v.EquipmentLocations.Contains(key)) continue;
            var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = S(260), Anchor = AnchorStyles.Top | AnchorStyles.Left };
            var pool = new List<string> { I18n.T("(none)") };
            string? group = v.EquipmentSlotToGroup.TryGetValue(key, out var g) ? g : null;
            if (group != null && v.ArtifactsByCategory.TryGetValue(group, out var arts)) pool.AddRange(arts.Select(ComboDisplay));
            if (group == "side" && v.ArtifactsByCategory.TryGetValue("scroll", out var scrolls)) pool.AddRange(scrolls.Select(ComboDisplay));
            // Fill the full artifact pool only when the dropdown first opens: pushing every
            // slot's items into native combos on tab show made the first click stall.
            var poolArr = pool.ToArray();
            EquipPools[key] = poolArr;
            combo.Items.Add(poolArr[0]);
            combo.SelectedIndex = 0;
            combo.Tag = poolArr;
            combo.DropDown += (_, _) => TestFillCombo(combo);
            combo.SelectedIndexChanged += (_, _) =>
            {
                if (Loading || Current == null) return;
                var wanted = combo.SelectedIndex <= 0 ? null : ChoiceToModel(combo.SelectedItem as string);
                if (!GuardPlacement(Current, wanted, key))
                {
                    Loading = true;
                    SelectOrAdd(combo, Current.Equipment.TryGetValue(key, out var worn) ? worn : null);
                    Loading = false;
                    return;
                }
                Current.Equipment[key] = wanted;
                CommitHero();
                UpdateReservedSlots();
            };
            EquipCombos[key] = combo;
            EquipGrid.Controls.Add(new Label { Text = SlotLabel(key), AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Left, Padding = new Padding(0, S(5), S(6), 0) }, 0, row);
            EquipGrid.Controls.Add(combo, 1, row);
            var menuBtn = RowButton("..", I18n.T("Options"));
            string loc = key;
            menuBtn.Click += (_, _) => { if (Loading) return; OpenEquipMenu(menuBtn, loc); };
            EquipGrid.Controls.Add(menuBtn, 2, row);
            row++;
        }

        InvGrid.Controls.Clear();
        InvGrid.RowStyles.Clear();
        InvCombos.Clear();
        int invCount = v.DataRanges.TryGetValue("inventory", out var invRange) ? (int)invRange[1] : 0;
        var invPool = new List<string> { I18n.T("(none)") };
        if (v.ArtifactsByCategory.TryGetValue("inventory", out var invArts)) invPool.AddRange(invArts.Select(ComboDisplay));
        var invPoolArr = invPool.ToArray();
        for (int i = 0; i < invCount; i++)
        {
            int col = i % 3, r = i / 3;
            var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = S(190), Anchor = AnchorStyles.Top | AnchorStyles.Left };
            combo.Items.Add(invPoolArr[0]);
            combo.SelectedIndex = 0;
            combo.Tag = invPoolArr;
            combo.DropDown += (_, _) => TestFillCombo(combo);
            int idx = i;
            combo.SelectedIndexChanged += (_, _) =>
            {
                if (Loading || Current == null) return;
                if (idx < Current.Inventory.Length)
                    Current.Inventory[idx] = combo.SelectedIndex <= 0 ? null : ChoiceToModel(combo.SelectedItem as string);
                CommitHero();
            };
            InvCombos.Add(combo);
            // Each group reads: number, combo, options button.
            var menuBtn = RowButton("..", I18n.T("Options"));
            menuBtn.Click += (_, _) => { if (Loading) return; OpenInvMenu(menuBtn, idx); };
            InvGrid.Controls.Add(new Label { Text = (i + 1).ToString(), AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Left, Margin = new Padding(col == 0 ? 0 : S(10), S(5), S(4), 0) }, col * 3, r);
            InvGrid.Controls.Add(combo, col * 3 + 1, r);
            InvGrid.Controls.Add(menuBtn, col * 3 + 2, r);
        }

        var spells = new List<string>(v.Spells);
        spells.Sort(StringComparer.Ordinal);
        SpellBoxEn.Clear();
        SpellBoxEn.AddRange(spells);
        SpellBox.BeginUpdate();
        SpellBox.Items.Clear();
        SpellBox.Items.AddRange(spells.Select(s => DataNames.Display("spell", s)).ToArray());
        SpellBox.EndUpdate();
    }

    // ---------------- list population and sorting ----------------

    private void PopulateHeroList()
    {
        HeroList.BeginUpdate();
        HeroList.Items.Clear();
        if (Sf == null) { HeroList.EndUpdate(); return; }
        foreach (var hero in Exporters.SortedHeroes(Sf))
        {
            var faction = hero.Profile.FormatFaction(hero.V);
            if (!PassesFactionFilter(0, faction)) continue;
            var s = hero.Stats;
            var item = new ListViewItem(hero.ToString()) { Tag = hero };
            item.SubItems.Add(faction);
            item.SubItems.Add(s.Level.ToString());
            item.SubItems.Add(s.Attack.ToString());
            item.SubItems.Add(s.Defense.ToString());
            item.SubItems.Add(s.Power.ToString());
            item.SubItems.Add(s.Knowledge.ToString());
            item.SubItems.Add(s.MovementLeft + " / " + s.MovementTotal);
            item.SubItems.Add(s.ManaLeft.ToString());
            item.SubItems.Add(hero.Profile.FormatStatus());
            item.ForeColor = OwnerTextColor(hero.Profile.Faction);
            if (hero.IsChanged()) item.BackColor = Color.LightYellow;
            HeroList.Items.Add(item);
        }
        HeroList.EndUpdate();
        if (HeroList.ListViewItemSorter != null) HeroList.Sort();
    }

    private void PopulateTownList()
    {
        TownList.BeginUpdate();
        TownList.Items.Clear();
        if (Sf == null) { TownList.EndUpdate(); return; }
        foreach (var town in Exporters.SortedTowns(Sf))
        {
            var faction = town.Profile.FormatFaction(town.V);
            if (!PassesFactionFilter(1, faction)) continue;
            var item = new ListViewItem(town.ToString()) { Tag = town };
            item.SubItems.Add(faction);
            item.SubItems.Add(town.Profile.FormatType(town.V));
            item.SubItems.Add(town.Profile.FormatLocation());
            item.ForeColor = OwnerTextColor(town.Profile.Faction);
            if (town.IsChanged()) item.BackColor = Color.LightYellow;
            TownList.Items.Add(item);
        }
        TownList.EndUpdate();
        if (TownList.ListViewItemSorter != null) TownList.Sort();
    }

    // ---------------- players, the third list ----------------

    /// <summary>Column and row labels for the seven amounts. The names live in the translation file;
    /// these are the words the game itself uses in its resource bar.</summary>
    private static string ResourceLabel(string key) => key switch
    {
        "wood" => I18n.T("Wood"),
        "mercury" => I18n.T("Mercury"),
        "ore" => I18n.T("Ore"),
        "sulfur" => I18n.T("Sulfur"),
        "crystal" => I18n.T("Crystal"),
        "gems" => I18n.T("Gems"),
        "gold" => I18n.T("Gold"),
        _ => key,
    };

    /// <summary>The colours of the player slots, keyed by the names the game's own table uses. The save holds
    /// no colour: a player's colour follows the slot, and the same table (player_factions in the version
    /// data) is what shows a hero's owner as 红色 玩家, so this list and the hero list agree with each other.
    /// The RGB values are close to the game's palette, but they were not read out of it.</summary>
    static readonly Dictionary<string, Color> PlayerColors = new()
    {
        ["Red"] = Color.FromArgb(216, 0, 0),
        ["Blue"] = Color.FromArgb(0, 0, 216),
        ["Tan"] = Color.FromArgb(198, 148, 84),
        ["Green"] = Color.FromArgb(0, 150, 0),
        ["Orange"] = Color.FromArgb(232, 140, 0),
        ["Purple"] = Color.FromArgb(150, 0, 160),
        ["Teal"] = Color.FromArgb(0, 150, 150),
        ["Pink"] = Color.FromArgb(226, 120, 160),
    };

    /// <summary>The colour name of an owner as the game calls it. Empty in the two cases where there is
    /// nothing to take: nobody owns the row (0xFF), or the map has more players than this version's table.</summary>
    string OwnerColorKey(int? owner) =>
        owner != null && owner.Value != 0xFF && Sf != null &&
        Sf.V.PlayerFactions.TryGetValue(owner.Value, out var key) ? key : "";

    string PlayerColorName(int index)
    {
        var key = OwnerColorKey(index - 1);
        return key.Length == 0 ? "" : I18n.TC("faction", key);
    }

    /// <summary>The text colour of a row: the colour of the player who owns it, and the ordinary text
    /// colour for a row nobody owns. The three lists and the 阵营 page all go through here, so one table
    /// decides all of it and they cannot drift apart.</summary>
    Color OwnerTextColor(int? owner)
    {
        var key = OwnerColorKey(owner);
        return key.Length > 0 && PlayerColors.TryGetValue(key, out var c) ? c : SystemColors.WindowText;
    }

    /// <summary>Which player a row belongs to, whatever kind of list it is in.</summary>
    static int? RowOwner(ListViewItem item) => item.Tag switch
    {
        Hero h => h.Profile.Faction,
        Town t => t.Profile.Faction,
        Player p => p.Index - 1,
        _ => null,
    };

    /// <summary>Keeps the player colour out of a row while it is picked. The system paints the selection
    /// with whatever text colour the row carries, and 蓝色 on a blue highlight is unreadable; once the row
    /// is not picked the colour comes back. .NET has no DrawMode on ListView, so the colours are changed
    /// instead of drawing the rows by hand.</summary>
    void KeepSelectionReadable(ListView list)
    {
        void Paint()
        {
            list.BeginUpdate();
            foreach (ListViewItem item in list.Items)
            {
                bool hidden = item.Selected && list.Focused;
                var want = hidden ? SystemColors.WindowText : OwnerTextColor(RowOwner(item));
                if (item.ForeColor.ToArgb() != want.ToArgb()) item.ForeColor = want;
            }
            list.EndUpdate();
        }
        list.SelectedIndexChanged += (_, _) => Paint();
        list.Enter += (_, _) => Paint();
        list.Leave += (_, _) => Paint();
    }

    private void BuildPlayerTabs()
    {
        var page = new TabPage(I18n.T("Resources")) { Padding = new Padding(S(10)) };
        var grid = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddRow(grid, 0, I18n.T("Player"), PlayerName);
        for (int i = 0; i < Player.ResourceKeys.Length; i++)
        {
            int idx = i;
            // The same limits the reader uses to recognise a resource block: a value outside them
            // would be written correctly but not found again when the file is opened.
            var num = new NumericUpDown
            {
                Minimum = 0,
                Maximum = idx == 6 ? 20000000 : 65535,
                Width = S(150),
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
            };
            num.ValueChanged += (_, _) =>
            {
                if (Loading || CurrentPlayer == null) return;
                CurrentPlayer.Set(idx, (int)num.Value);
                CommitPlayer();
            };
            PlayerNums.Add(num);
            AddRow(grid, i + 1, ResourceLabel(Player.ResourceKeys[i]), num);
        }
        var note = new Label
        {
            Text = I18n.T("The savegame does not store player names, so the list uses the colour the game gives each player; the number is shown on the right."),
            AutoSize = true,
            // The side panel is narrower than this sentence, so the label wraps instead of running past the
            // edge: a width limit plus AutoSize makes it grow downwards.
            MaximumSize = new Size(S(300), 0),
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(S(2), S(10), S(2), S(2)),
        };
        grid.Controls.Add(note, 0, Player.ResourceKeys.Length + 1);
        grid.SetColumnSpan(note, 2);
        page.Controls.Add(grid);
        PlayerTabs.TabPages.Add(page);
    }

    private void PopulatePlayerList()
    {
        PlayerList.BeginUpdate();
        PlayerList.Items.Clear();
        if (Sf == null) { PlayerList.EndUpdate(); return; }
        foreach (var p in Sf.Players)
        {
            // The row is named after the player's colour, the way the game and the hero list name players.
            var label = PlayerColorName(p.Index);
            var item = new ListViewItem(label.Length > 0 ? label
                : p.Index.ToString(CultureInfo.InvariantCulture)) { Tag = p };
            foreach (var v in p.Values) item.SubItems.Add(v.ToString(CultureInfo.InvariantCulture));
            item.SubItems.Add(p.Total().ToString(CultureInfo.InvariantCulture));
            item.ForeColor = OwnerTextColor(p.Index - 1);
            if (p.IsChanged()) item.BackColor = Color.LightYellow;
            PlayerList.Items.Add(item);
        }
        PlayerList.EndUpdate();
        if (PlayerList.ListViewItemSorter != null) PlayerList.Sort();
    }

    private void ShowPlayer(Player? player)
    {
        CurrentPlayer = player;
        Loading = true;
        try
        {
            if (player == null)
            {
                PlayerName.Text = "";
                PlayerName.ForeColor = SystemColors.WindowText;
                foreach (var n in PlayerNums) n.Value = 0;
                return;
            }
            // Both names are kept here: the colour is how the game says it, the number is what the status
            // bar and the save structure talk about.
            var color = PlayerColorName(player.Index);
            PlayerName.Text = color.Length > 0 ? player.Name + "（" + color + "）" : player.Name;
            PlayerName.ForeColor = OwnerTextColor(player.Index - 1);
            for (int i = 0; i < PlayerNums.Count && i < Player.Count; i++)
                PlayerNums[i].Value = Clamp(PlayerNums[i], player.Values[i]);
        }
        finally { Loading = false; }
    }

    private void CommitPlayer()
    {
        var p = CurrentPlayer;
        if (p == null || Loading) return;
        foreach (ListViewItem item in PlayerList.Items)
            if (ReferenceEquals(item.Tag, p))
                item.BackColor = p.IsChanged() ? Color.LightYellow : SystemColors.Window;
        Unsaved = true;
        StatusLabel.Text = I18n.TF("Changes pending for {0}", p.Name);
    }

    private void SortPlayerColumn(int column)
    {
        if (PlayerSortColumn == column) PlayerSortAscending = !PlayerSortAscending;
        else { PlayerSortColumn = column; PlayerSortAscending = true; }
        for (int i = 0; i < PlayerList.Columns.Count; i++)
            PlayerList.Columns[i].Text = i == column
                ? PlayerColumnTitles[i] + (PlayerSortAscending ? " ▲" : " ▼") : PlayerColumnTitles[i];
        // The first column holds colour names now, and those would sort by spelling, so that column orders
        // by the player number behind the row instead.
        PlayerList.ListViewItemSorter = column == 0
            ? new PlayerIndexComparer(PlayerSortAscending)
            : new ColumnComparer(column, PlayerSortAscending);
        PlayerList.Sort();
    }

    /// <summary>Orders the player rows by their number in the game, which is the order the colours are in.</summary>
    sealed class PlayerIndexComparer : System.Collections.IComparer
    {
        readonly bool ascending;
        public PlayerIndexComparer(bool ascending) { this.ascending = ascending; }
        public int Compare(object? a, object? b)
        {
            int ka = a is ListViewItem la && la.Tag is Player pa ? pa.Index : 0;
            int kb = b is ListViewItem lb && lb.Tag is Player pb ? pb.Index : 0;
            return ascending ? ka.CompareTo(kb) : kb.CompareTo(ka);
        }
    }

    /// <summary>Test hook: switches the left list and selects one row in it. The tab strip keeps no
    /// selection while the form is hidden, so the switch is reported to make a silent failure visible.</summary>
    public string TestSelectListRow(int list, int row)
    {
        if (list < 0 || list >= ListTabs.TabPages.Count) return "error: no such list";
        if (ListTabs.SelectedIndex != list) ListTabs.SelectedIndex = list;
        var lv = list == 0 ? HeroList : list == 1 ? TownList : PlayerList;
        if (row < 0 || row >= lv.Items.Count) return "error: no such row, selected=" + ListTabs.SelectedIndex;
        // Clicking the tab is what swaps the detail side; while the form is hidden that click event does
        // not come, so the swap is done here to keep the picture the same as what the user sees.
        ShowListSide(list);
        // A list that was never shown does not raise its selection event, so the row is opened here
        // the same way the other test hooks do it.
        lv.Items[row].Selected = true;
        if (list == 0) ShowHero(lv.Items[row].Tag as Hero);
        else if (list == 1) ShowTown(lv.Items[row].Tag as Town);
        else ShowPlayer(lv.Items[row].Tag as Player);
        return "selected=" + ListTabs.SelectedIndex + " rows=" + lv.Items.Count;
    }

    /// <summary>Test hook: which of the three lists is showing and what it holds.</summary>
    public string TestListState() =>
        "list=" + ListTabs.SelectedIndex + " heroes=" + HeroList.Items.Count +
        " towns=" + TownList.Items.Count + " players=" + PlayerList.Items.Count +
        " playerShown=" + (CurrentPlayer == null ? "-" : CurrentPlayer.Index.ToString()) +
        " side=" + Tabs.Visible + "/" + TownTabs.Visible + "/" + PlayerTabs.Visible;

    /// <summary>Test hook: what the resource reader found, one line per player.</summary>
    public string TestPlayers()
    {
        if (Sf == null) return "error: no savegame loaded";
        var lines = new List<string>();
        foreach (var p in Sf.Players)
            lines.Add($"player {p.Index} @{p.Offset:X} " + string.Join(",", p.Values));
        return "count=" + Sf.Players.Count + "\n" + string.Join("\n", lines);
    }

    /// <summary>Test hook: "index:key=value", driven through the same boxes a user types in.</summary>
    public string TestEditPlayer(string spec)
    {
        if (Sf == null) return "error: no savegame loaded";
        var bits = spec.Split(':', 2);
        var pair = bits.Length > 1 ? bits[1].Split('=', 2) : Array.Empty<string>();
        if (bits.Length != 2 || pair.Length != 2 || !int.TryParse(bits[0], out int index))
            return "error: expected index:key=value";
        int at = Array.IndexOf(Player.ResourceKeys, pair[0].Trim().ToLowerInvariant());
        if (at < 0) return "error: unknown resource " + pair[0];
        if (!decimal.TryParse(pair[1], NumberStyles.Any, CultureInfo.InvariantCulture, out decimal want))
            return "error: not a number " + pair[1];
        if (index < 1 || index > PlayerList.Items.Count) return "error: no such player " + index;
        TestSelectListRow(2, index - 1);
        if (CurrentPlayer == null) return "error: player row not shown";
        PlayerNums[at].Value = want;
        return "ok: index=" + CurrentPlayer.Index + " values=" + string.Join(",", CurrentPlayer.Values) +
            " unsaved=" + Unsaved;
    }

    /// <summary>Test hook: writes through the normal save path, then reads the new file back.</summary>
    public string TestSaveAndReplay(string path)
    {
        if (Sf == null) return "error: no savegame loaded";
        if (!WriteTo(path)) return "error: write failed";
        var again = new Savefile(path);
        var lines = new List<string>();
        foreach (var p in again.Players) lines.Add("player " + p.Index + " " + string.Join(",", p.Values));
        return "reloaded players=" + again.Players.Count +
            " heroes=" + again.Heroes.Count + " towns=" + again.Towns.Count + "\n" + string.Join("\n", lines);
    }

    /// <summary>The tab page that is not showing already hides its list, so the only things a switch has
    /// to move are the detail side on the right and the faction checkbox panel. The detail side has one
    /// panel per kind of row: hero, town, player. Each list keeps its own faction ticks, so switching only
    /// refills the panel for the list that is now on screen; no list is re-filtered with the other's ticks.</summary>
    private void ShowListSide(int mode)
    {
        Tabs.Visible = mode == 0;
        TownTabs.Visible = mode == 1;
        PlayerTabs.Visible = mode == 2;
        if (mode != 2) ShowPlayer(null);
        if (mode == 0 || mode == 1) RebuildFactionFilter(mode);
    }
    private void OnHeroColumnClick(int column)
    {
        if (column == 1) { ShowFactionDrop(HeroList, column); return; }
        SortHeroColumn(column);
    }

    private void OnTownColumnClick(int column)
    {
        if (column == 1) { ShowFactionDrop(TownList, column); return; }
        SortTownColumn(column);
    }

    /// <summary>Opens the checkbox filter right below the clicked faction header, Excel-style.</summary>
    private void ShowFactionDrop(ListView list, int column)
    {
        // The popup edits the ticks belonging to the list whose header was clicked.
        FactionMode = ReferenceEquals(list, TownList) ? 1 : 0;
        // The panel can still be holding the other list's ticks (opening a save fills both lists),
        // so it is synced to the list being clicked before it is shown.
        RebuildFactionFilter(FactionMode);
        int x = 0;
        for (int i = 0; i < column; i++) x += list.Columns[i].Width;
        FactionDrop.Show(list.PointToScreen(new Point(x, 0)));
    }

    // ---------------- faction filter ----------------

    /// <summary>Rebuild the checkbox list from the factions present in one list. mode is 0 for the hero
    /// list and 1 for the town list. The caller has to say which list this is for: guessing it from the
    /// selected tab read -1 while a save was still loading, which built the town set and left the hero
    /// list unfiltered (215 rows on 13.GM1 instead of 32).</summary>
    private void RebuildFactionFilter(int mode)
    {
        FactionMode = mode;
        var names = new List<string>();
        if (Sf != null)
        {
            if (mode == 0)
                foreach (var h in Sf.Heroes)
                {
                    var f = h.Profile.FormatFaction(h.V);
                    if (!names.Contains(f)) names.Add(f);
                }
            else
                foreach (var t in Sf.Towns)
                {
                    var f = t.Profile.FormatFaction(t.V);
                    if (!names.Contains(f)) names.Add(f);
                }
        }
        names.Sort(StringComparer.CurrentCultureIgnoreCase);
        FactionFilterLoading = true;
        var prev = new HashSet<string>(FactionChecked[mode]);
        bool first = FactionAllNames[mode].Count == 0;
        // Nobody's heroes start out hidden: on 13.GM1 183 of 215 heroes have no owner, so an unfiltered hero
        // list is nearly all noise (user: 英雄列表里面中立英雄默认不显示). 中立 is still listed in the checkbox
        // panel and 全选 brings them back, and a tick the user makes stays made. The town list is different:
        // an unowned town is still a place on the map worth editing, so that filter starts fully ticked
        // (user: 让城镇列表保留中立).
        string neutral = I18n.T("neutral");
        FactionAllNames[mode] = names;
        FactionBox.Items.Clear();
        FactionChecked[mode] = new HashSet<string>();
        foreach (var n in names)
        {
            int idx = FactionBox.Items.Add(n);
            if (first ? !(mode == 0 && n == neutral) : prev.Contains(n))
            {
                FactionChecked[mode].Add(n);
                FactionBox.SetItemChecked(idx, true);
            }
        }
        FactionFilterLoading = false;
        UpdateFactionButton();
    }

    private bool PassesFactionFilter(int mode, string faction) =>
        FactionAllNames[mode].Count == 0 || FactionChecked[mode].Count == FactionAllNames[mode].Count ||
        FactionChecked[mode].Contains(faction);

    private void SetAllFactions(bool check)
    {
        FactionFilterLoading = true;
        FactionChecked[FactionMode] = new HashSet<string>();
        for (int i = 0; i < FactionBox.Items.Count; i++)
        {
            FactionBox.SetItemChecked(i, check);
            if (check) FactionChecked[FactionMode].Add((string)FactionBox.Items[i]!);
        }
        FactionFilterLoading = false;
        UpdateFactionButton();
        PopulateHeroList();
        PopulateTownList();
    }

    /// <summary>Marks each list's faction header while that list's own filter hides some rows.</summary>
    private void UpdateFactionButton()
    {
        if (HeroList.Columns.Count > 1 && HeroColumnTitles.Length > 1)
            HeroList.Columns[1].Text = HeroColumnTitles[1] + (FilterActive(0) ? " ▾" : "");
        if (TownList.Columns.Count > 1 && TownColumnTitles.Length > 1)
            TownList.Columns[1].Text = TownColumnTitles[1] + (FilterActive(1) ? " ▾" : "");
    }

    bool FilterActive(int mode) =>
        FactionAllNames[mode].Count > 0 && FactionChecked[mode].Count < FactionAllNames[mode].Count;

    /// <summary>Keep only one faction checked, like picking a single entry in an Excel filter.</summary>
    public void TestFilterFaction(string faction)
    {
        FactionFilterLoading = true;
        FactionChecked[FactionMode] = new HashSet<string>();
        string want = I18n.TF("{0} Player", I18n.T(faction));
        for (int i = 0; i < FactionBox.Items.Count; i++)
        {
            bool check = string.Equals((string)FactionBox.Items[i]!, faction, StringComparison.OrdinalIgnoreCase)
                      || string.Equals((string)FactionBox.Items[i]!, want, StringComparison.Ordinal);
            FactionBox.SetItemChecked(i, check);
            if (check) FactionChecked[FactionMode].Add((string)FactionBox.Items[i]!);
        }
        FactionFilterLoading = false;
        UpdateFactionButton();
        PopulateHeroList();
        PopulateTownList();
    }

    /// <summary>Headless probe: open the filter popup off-screen and report what it contains.</summary>
    public string TestFactionDebug()
    {
        FactionDrop.Show(new Point(-2000, -2000));
        Application.DoEvents();
        var host = FactionDrop.Items.Count > 0 ? FactionDrop.Items[0] as ToolStripControlHost : null;
        var s = $"items={FactionBox.Items.Count} names={FactionAllNames[FactionMode].Count} dropVisible={FactionDrop.Visible} " +
            $"drop={FactionDrop.Width}x{FactionDrop.Height} host={(host == null ? "none" : host.Size.Width + "x" + host.Size.Height)} " +
            $"box={FactionBox.Width}x{FactionBox.Height} handle={FactionBox.IsHandleCreated} " +
            $"boxVisible={FactionBox.Visible} parent={(FactionBox.Parent?.GetType().Name ?? "null")}";
        FactionDrop.Close();
        return s;
    }

    /// <summary>Header click: first click sorts ascending, next click toggles to descending.</summary>
    private void SortHeroColumn(int column)
    {
        if (HeroSortColumn == column) HeroSortAscending = !HeroSortAscending;
        else { HeroSortColumn = column; HeroSortAscending = true; }
        for (int i = 0; i < HeroList.Columns.Count; i++)
            HeroList.Columns[i].Text = i == column
                ? HeroColumnTitles[i] + (HeroSortAscending ? " ▲" : " ▼") : HeroColumnTitles[i];
        HeroList.ListViewItemSorter = new ColumnComparer(column, HeroSortAscending);
        HeroList.Sort();
        UpdateFactionButton(); // re-apply the filter mark that the header refresh cleared
    }

    private void SortTownColumn(int column)
    {
        if (TownSortColumn == column) TownSortAscending = !TownSortAscending;
        else { TownSortColumn = column; TownSortAscending = true; }
        for (int i = 0; i < TownList.Columns.Count; i++)
            TownList.Columns[i].Text = i == column
                ? TownColumnTitles[i] + (TownSortAscending ? " ▲" : " ▼") : TownColumnTitles[i];
        TownList.ListViewItemSorter = new ColumnComparer(column, TownSortAscending);
        TownList.Sort();
        UpdateFactionButton();
    }

    public void TestSortColumn(int column) => SortHeroColumn(column);

    private sealed class ColumnComparer : IComparer
    {
        private readonly int col;
        private readonly bool asc;
        public ColumnComparer(int column, bool ascending) { col = column; asc = ascending; }

        private static double Num(string text)
        {
            var part = text.Split('/')[0].Trim();
            return double.TryParse(part, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : double.MinValue;
        }

        private static int Text(string a, string b) =>
            string.Compare(a, b, CultureInfo.CurrentCulture, CompareOptions.IgnoreCase);

        public int Compare(object? x, object? y)
        {
            var a = (ListViewItem)x!;
            var b = (ListViewItem)y!;
            int r = col switch
            {
                0 => Text(a.Text, b.Text),
                1 or 9 => Text(a.SubItems[col].Text, b.SubItems[col].Text),
                _ => Num(a.SubItems[col].Text).CompareTo(Num(b.SubItems[col].Text)),
            };
            if (r == 0) r = Text(a.Text, b.Text); // stable order for equal values
            return asc ? r : -r;
        }
    }

    // ---------------- selection display ----------------

    private void ShowHero(Hero? hero)
    {
        Current = hero;
        Loading = true;
        try
        {
            if (hero == null)
            {
                ProfName.Text = ""; ProfFaction.Text = ""; ProfStatus.Text = ""; ProfLocation.Text = ""; ProfBio.Text = "";
                foreach (var n in new[] { NumAttack, NumDefense, NumPower, NumKnowledge, NumExp, NumLevel, NumMana, NumMoveTotal, NumMoveLeft }) n.Value = 0;
                ChkSpellbook.Checked = ChkAmmo.Checked = ChkTent.Checked = false;
                LoadedBallista = "";
                ComboBallista.SelectedIndex = 0;
                SkillRows.Controls.Clear();
                HeroArmy.Show(Array.Empty<ArmyStack>());
                foreach (var combo in EquipCombos.Values) combo.SelectedIndex = 0;
                foreach (var combo in InvCombos) combo.SelectedIndex = 0;
                for (int i = 0; i < SpellBox.Items.Count; i++) SpellBox.SetItemChecked(i, false);
                return;
            }
            ProfName.Text = hero.ToString();
            ProfFaction.Text = hero.Profile.FormatFaction(hero.V);
            ProfStatus.Text = hero.Profile.FormatStatus();
            ProfLocation.Text = hero.Profile.FormatLocation(true);
            ProfBio.Text = NormalizeNewlines(hero.Profile.Biography);
            RefreshStats();
            RefreshSkills();
            HeroArmy.Show(hero.Army);
            foreach (var (key, combo) in EquipCombos)
                SelectOrAdd(combo, hero.Equipment.TryGetValue(key, out var art) ? art : null);
            for (int i = 0; i < InvCombos.Count; i++)
                SelectOrAdd(InvCombos[i], i < hero.Inventory.Length ? hero.Inventory[i] : null);
            for (int i = 0; i < SpellBox.Items.Count; i++)
                SpellBox.SetItemChecked(i, hero.Spells.Contains(SpellBoxEn[i]));
        }
        finally { Loading = false; }
        UpdateReservedSlots();
    }

    private void ShowTown(Town? town)
    {
        CurrentTown = town;
        Loading = true;
        try
        {
            if (town == null)
            {
                TownName.Text = ""; TownFaction.Text = ""; TownType.Text = ""; TownLocation.Text = "";
                TownGarrison.Text = ""; TownVisiting.Text = "";
                TownArmy.Show(Array.Empty<ArmyStack>());
                RefreshBuildings(null);
                return;
            }
            TownName.Text = town.ToString();
            TownFaction.Text = town.Profile.FormatFaction(town.V);
            TownType.Text = town.Profile.FormatType(town.V);
            TownLocation.Text = town.Profile.FormatLocation();
            TownGarrison.Text = town.Profile.GarrisonHero?.ToString() ?? "";
            TownVisiting.Text = town.Profile.VisitingHero?.ToString() ?? "";
            TownArmy.Show(town.Army);
            RefreshBuildings(town);
        }
        finally { Loading = false; }
    }

    private string ComboDisplay(string name) => ComboDisplayNames.TryGetValue(name, out var d) ? d : DataNames.Display("artifact", name);

    /// <summary>Maps a dropdown label back to the stored artifact name.</summary>
    private string ChoiceToModel(string? display) => display == null ? "" :
        ComboModelNames.TryGetValue(display, out var n) ? n : DataNames.Model("artifact", display);

    private void SelectOrAdd(ComboBox combo, string? name)
    {
        if (name == null) { combo.SelectedIndex = 0; return; }
        int idx = combo.Items.IndexOf(ComboDisplay(name));
        if (idx < 0) { combo.Items.Add(ComboDisplay(name)); idx = combo.Items.Count - 1; }
        combo.SelectedIndex = idx;
    }

    /// <summary>Slots a worn combination artifact needs but does not hold itself are closed: the
    /// dropdown only shows who holds them, like h3sed's update_reserved_slots.</summary>
    private void UpdateReservedSlots()
    {
        var hero = Current;
        if (hero == null || Sf == null) return;
        var v = Sf.V;
        var reserved = Placement.ReservedLocations(v, hero.Equipment);
        foreach (var (key, combo) in EquipCombos)
        {
            string? worn = hero.Equipment.TryGetValue(key, out var art) ? art : null;
            if (worn == null && reserved.TryGetValue(key, out var owner))
            {
                string label = I18n.TF("<taken by {0}>", ArtifactName(hero.Equipment.TryGetValue(owner, out var held) ? held : null));
                if (combo.Enabled || combo.Items.Count != 1 || combo.Items[0]?.ToString() != label)
                {
                    Loading = true;
                    combo.BeginUpdate();
                    combo.Items.Clear();
                    combo.Items.Add(label);
                    combo.SelectedIndex = 0;
                    combo.EndUpdate();
                    combo.Enabled = false;
                    combo.Tag = null;
                    Loading = false;
                }
            }
            else if (!combo.Enabled)
            {
                combo.Enabled = true;
                if (combo.Tag == null && EquipPools.TryGetValue(key, out var pool)) combo.Tag = pool;
                Loading = true;
                // The list still holds only the "taken by" line, so rebuild the starter entry
                // before showing the slot's own content again.
                combo.BeginUpdate();
                combo.Items.Clear();
                combo.Items.Add(I18n.T("(none)"));
                combo.SelectedIndex = 0;
                combo.EndUpdate();
                if (worn != null) SelectOrAdd(combo, worn);
                Loading = false;
            }
        }
    }

    /// <summary>
    /// Replaces a combo's short starter list with its full pool, keeping the current
    /// selection. Called once per combo the first time its dropdown opens.
    /// </summary>
    private void FillComboOnDemand(ComboBox combo, string[] pool)
    {
        var cur = combo.SelectedItem;
        Loading = true;
        try
        {
            combo.BeginUpdate();
            combo.Items.Clear();
            combo.Items.AddRange(pool);
            if (cur != null && combo.Items.IndexOf(cur) < 0) combo.Items.Add(cur);
            if (cur != null) combo.SelectedIndex = combo.Items.IndexOf(cur);
            combo.EndUpdate();
        }
        finally { Loading = false; }
    }

    /// <summary>Fills a lazy combo from its pooled items once; Tag holds the pending pool.</summary>
    private void TestFillCombo(ComboBox combo)
    {
        if (combo.Tag is not string[] pool) return;
        combo.Tag = null;
        FillComboOnDemand(combo, pool);
    }

    // ---------------- skills editor ----------------

    private void RefreshSkills()
    {
        bool was = Loading;
        Loading = true;
        try
        {
            SkillRows.Controls.Clear();
            var hero = Current;
            // The name column is only as wide as the longest name in this list. A fixed wide column pushed
            // the level dropdown far away from the text it belongs to; measuring keeps the rows lined up and
            // puts the dropdown at a normal distance after the name.
            int nameW = S(60);
            if (hero != null)
                foreach (var s in hero.Skills)
                {
                    int w = TextRenderer.MeasureText(I18n.TC("skill", s.Name), Font, Size.Empty,
                        TextFormatFlags.Default).Width + S(8);
                    if (w > nameW) nameW = w;
                }
            if (hero != null)
            {
                for (int i = 0; i < hero.Skills.Count; i++)
                {
                    var sk = hero.Skills[i];
                    int idx = i;
                    var rowPanel = new Panel { AutoSize = false, Margin = new Padding(0, S(1), S(8), S(1)) };
                    var lbl = new Label { Text = I18n.TC("skill", sk.Name), AutoSize = false, Width = nameW, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
                    var lvl = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = S(110) };
                    lvl.Items.AddRange(SkillLevelsEn.Select(s => I18n.TC("skilllevel", s)).ToArray());
                    int li = Array.IndexOf(SkillLevelsEn, sk.Level);
                    lvl.SelectedIndex = li < 0 ? 0 : li;
                    lvl.SelectedIndexChanged += (_, _) =>
                    {
                        if (Loading) return;
                        sk.Level = SkillLevelsEn[Math.Max(0, lvl.SelectedIndex)];
                        CommitHero();
                    };
                    var up = RowButton(I18n.T("Move up"), I18n.T("Move up")); up.Enabled = idx > 0;
                    up.Click += (_, _) => { if (Loading) return; SwapSkill(idx, idx - 1); };
                    var down = RowButton(I18n.T("Move down"), I18n.T("Move down")); down.Enabled = idx < hero.Skills.Count - 1;
                    down.Click += (_, _) => { if (Loading) return; SwapSkill(idx, idx + 1); };
                    var del = RowButton(I18n.T("Remove"), I18n.T("Remove"));
                    del.Click += (_, _) => { if (Loading) return; hero.Skills.RemoveAt(idx); RefreshSkills(); CommitHero(); };
                    var menuBtn = RowButton("..", I18n.T("Options"));
                    menuBtn.Click += (_, _) => { if (Loading) return; OpenSkillMenu(menuBtn, idx); };
                    var cells = new Control[] { lbl, lvl, up, down, del, menuBtn };
                    rowPanel.Controls.AddRange(cells);
                    int x = 0;
                    foreach (var c in cells) { c.Location = new Point(x, 0); x += c.Width + S(4); }
                    rowPanel.Width = x;
                    rowPanel.Height = lvl.PreferredHeight + S(2);
                    SkillRows.Controls.Add(rowPanel);
                }
            }
            SkillAddCombo.Items.Clear();
            SkillAddEn.Clear();
            if (Sf != null)
            {
                var owned = new HashSet<string>(Current?.Skills.Select(s => s.Name) ?? Enumerable.Empty<string>());
                foreach (var s in Sf.V.Skills)
                    if (!owned.Contains(s)) { SkillAddCombo.Items.Add(DataNames.Display("skill", s)); SkillAddEn.Add(s); }
            }
            SkillAddCombo.SelectedIndex = SkillAddCombo.Items.Count > 0 ? 0 : -1;
            SkillAddBtn.Enabled = SkillAddCombo.Items.Count > 0;
        }
        finally { Loading = was; }
    }

    private void SwapSkill(int i, int j)
    {
        var hero = Current;
        if (hero == null) return;
        (hero.Skills[i], hero.Skills[j]) = (hero.Skills[j], hero.Skills[i]);
        RefreshSkills();
        CommitHero();
    }

    // Row options menu, mirroring h3sed skills.py make_item_menu: change skill, swap slots.
    private static void ShowTransientMenu(ContextMenuStrip? menu, Button anchor)
    {
        if (menu == null) return;
        Control owner = anchor.FindForm() ?? (Control)anchor;
        menu.Closed += (_, _) =>
        {
            // WinForms still uses the menu after Closed returns from an item click.
            // Dispose it on the next UI message instead of during OnItemClicked.
            if (!owner.IsHandleCreated || owner.IsDisposed) return;
            try
            {
                owner.BeginInvoke((MethodInvoker)(() => menu.Dispose()));
            }
            catch (InvalidOperationException)
            {
                // The owner can be disposed while the menu is closing.
            }
        };
        menu.Show(anchor, new Point(0, anchor.Height));
    }

    private void OpenSkillMenu(Button anchor, int row) => ShowTransientMenu(BuildSkillMenu(row), anchor);

    private ContextMenuStrip? BuildSkillMenu(int row)
    {
        var hero = Current;
        if (hero == null || Sf == null) return null;
        var menu = new ContextMenuStrip();
        var changeItem = new ToolStripMenuItem(I18n.T("Change skill to") + " ..");
        var swapItem = new ToolStripMenuItem(I18n.TF("Swap {0} with", I18n.T("skill slot")) + " ..");
        menu.Items.AddRange(new ToolStripItem[] { changeItem, swapItem });

        var owned = new HashSet<string>(hero.Skills.Select(s => s.Name));
        var changeMenu = new ToolStripDropDownMenu();
        changeItem.DropDown = changeMenu;
        foreach (var skill in Sf.V.Skills.OrderBy(s => I18n.TC("skill", s), StringComparer.CurrentCultureIgnoreCase))
        {
            var it = changeMenu.Items.Add(I18n.TC("skill", skill));
            if (owned.Contains(skill)) it.Enabled = false;
            string name = skill;
            it.Click += (_, _) =>
            {
                if (Loading || row >= hero.Skills.Count) return;
                hero.Skills[row].Name = name;
                RefreshSkills();
                CommitHero();
            };
        }
        if (changeMenu.Items.Count == 0) changeItem.Enabled = false;

        var swapMenu = new ToolStripDropDownMenu();
        swapItem.DropDown = swapMenu;
        for (int i = 0; i < hero.Skills.Count; i++)
        {
            var sk = hero.Skills[i];
            var it = swapMenu.Items.Add((i + 1) + ". " + I18n.TC("skill", sk.Name) + "	(" + I18n.TC("skilllevel", sk.Level) + ")");
            if (i == row) it.Enabled = false;
            int target = i;
            it.Click += (_, _) => SwapSkill(row, target);
        }
        if (swapMenu.Items.Count == 0) swapItem.Enabled = false;
        return menu;
    }

    private Button RowButton(string glyph, string tip)
    {
        var b = new Button { Text = glyph, AutoSize = true, Padding = new Padding(S(8), 0, S(8), 0), Margin = new Padding(S(3), 0, 0, 0) };
        Tips.SetToolTip(b, tip);
        return b;
    }

    // Maps each equipment location to its artifact category, e.g. "helm" -> "helm".
    private static List<(string Location, string Slot)> SlotToLocations(VersionData v) =>
        v.EquipmentSlots.Select(kv => (kv.Key, kv.Value)).ToList();

    // Locations taken by combination artifacts, as {reserved location: primary location}.
    private static Dictionary<string, string> ReservedLocations(Hero hero, VersionData v)
    {
        var reserved = new Dictionary<string, string>();
        foreach (var (loc, slot) in v.EquipmentSlots)
        {
            var art = hero.Equipment.TryGetValue(loc, out var a) ? a : null;
            if (art == null || !v.ArtifactSlotsMap.TryGetValue(art, out var slots)) continue;
            for (int i = 1; i < slots.Count; i++)
                foreach (var (loc2, slot2) in v.EquipmentSlots)
                    if (slot2 == slots[i] && !reserved.ContainsKey(loc2) && loc2 != loc) { reserved[loc2] = loc; break; }
        }
        return reserved;
    }

    private static string ArtifactLabel(VersionData v, string? name)
    {
        if (string.IsNullOrEmpty(name)) return I18n.T("<blank>");
        var label = I18n.T(name!);
        if (v.CombinationArtifacts.ContainsKey(name!)) label += "  (" + I18n.T("combined artifact") + ")";
        return label;
    }

    /// <summary>Slot group names as literals so the i18n extractor can find them.</summary>
    private static string CategoryLabel(string slot) => slot switch
    {
        "helm" => I18n.T("Helm"),
        "cloak" => I18n.T("Cloak"),
        "neck" => I18n.T("Neck"),
        "weapon" => I18n.T("Weapon"),
        "shield" => I18n.T("Shield"),
        "armor" => I18n.T("Armor"),
        "feet" => I18n.T("Feet"),
        "hand" => I18n.T("Hand"),
        "side" => I18n.T("Side slots"),
        "scroll" => I18n.T("Scrolls"),
        "inventory" => I18n.T("Inventory"),
        _ => slot,
    };

    /// <summary>Plain artifact name for messages, without the combination marker menus add.</summary>
    private static string ArtifactName(string? name) => string.IsNullOrEmpty(name) ? I18n.T("<blank>") : I18n.T(name!);

    /// <summary>Warning text for a blocked placement, laid out like h3sed's format_conflict.</summary>
    private string PlacementMessage(VersionData v, IDictionary<string, string?> eq, string artifact, string? location,
        Dictionary<string, List<string>> conflicts)
    {
        var slots = v.ArtifactSlotsMap.TryGetValue(artifact, out var s) ? s : new List<string>();
        var lines = new List<string>();
        foreach (var (slot, owners) in conflicts)
        {
            int needed = slots.Skip(1).Count(x => x == slot);
            string countStr = needed > 1 ? "; " + I18n.TF("need {0} free", needed) : "";
            var counts = new Dictionary<string, int>();
            foreach (var owner in owners) counts[owner] = counts.TryGetValue(owner, out var c) ? c + 1 : 1;
            var items = new List<string>();
            foreach (var owner in owners.Distinct())
            {
                string name = ArtifactName(eq.TryGetValue(owner, out var a) ? a : null);
                items.Add(counts[owner] > 1 ? name + " x " + counts[owner] : name);
            }
            lines.Add("- " + CategoryLabel(slot) + " (" + I18n.TF("by {0}", string.Join(", ", items)) + ")" + countStr);
        }
        string head = I18n.TF("Cannot equip {0} on {1}, required slot taken", ArtifactName(artifact),
            location != null ? SlotLabel(location) : "");
        return lines.Count == 0 ? head : head + "\n\n" + string.Join("\n", lines);
    }

    // Kept for the headless tests: the last refusal shown to the user.
    private string LastPlacementError = "";

    /// <summary>Refuses an equipment change that would leave an artifact without the slots it
    /// needs, warning the user the way h3sed does. Returns false when the change was rejected.</summary>
    private bool GuardPlacement(Hero hero, string? artifact, string? location, string? swapArtifact = null, string? swapLocation = null)
    {
        var v = Sf!.V;
        var probe = new Dictionary<string, string?>(hero.Equipment);
        if (swapLocation != null) probe[swapLocation] = null;
        if (location != null) probe[location] = null;
        var check = Placement.Check(v, probe, artifact, location);
        string? message = check.Ok ? null : check.Error ?? PlacementMessage(v, probe, artifact!, location, check.Conflicts);
        if (message == null && swapArtifact != null && swapLocation != null)
        {
            var probe2 = new Dictionary<string, string?>(probe);
            if (location != null) probe2[location] = artifact;
            var second = Placement.Check(v, probe2, swapArtifact, swapLocation);
            if (!second.Ok) message = second.Error ?? PlacementMessage(v, probe2, swapArtifact, swapLocation, second.Conflicts);
        }
        if (message == null) return true;
        LastPlacementError = message;
        if (!Headless) MessageBox.Show(this, message, "h3sed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;
    }

    // Row options menu, mirroring h3sed equipment.py make_item_menu.
    private void OpenEquipMenu(Button anchor, string location) => ShowTransientMenu(BuildEquipMenu(location), anchor);

    private ContextMenuStrip? BuildEquipMenu(string location)
    {
        var hero = Current;
        if (hero == null || Sf == null) return null;
        var v = Sf.V;
        var reserved = ReservedLocations(hero, v);
        string? slot = v.EquipmentSlotToGroup.TryGetValue(location, out var g) ? g : null;
        var equipped = hero.Equipment.TryGetValue(location, out var e) ? e : null;
        var menu = new ContextMenuStrip();

        var sendItem = new ToolStripMenuItem(I18n.TF("Send {0}", I18n.T("to inventory")));
        sendItem.Enabled = equipped != null && hero.Inventory.Any(x => x == null);
        sendItem.Click += (_, _) =>
        {
            if (Loading) return;
            var inv = (string?[])hero.Inventory.Clone();
            int free = Array.IndexOf(inv, null);
            if (equipped == null || free < 0) return;
            (hero.Equipment[location], inv[free]) = (inv[free], equipped);
            hero.Inventory = CompactInventory(inv);
            RefreshHeroEditorsAfterInventoryChange();
        };
        var equipItem = new ToolStripMenuItem((equipped != null ? I18n.T("Swap inventory") : I18n.T("Equip from inventory")) + " ..");
        menu.Items.AddRange(new ToolStripItem[] { sendItem, equipItem });

        if (slot != null)
        {
            var equipMenu = new ToolStripDropDownMenu();
            equipItem.DropDown = equipMenu;
            if (!reserved.ContainsKey(location))
                for (int i = 0; i < hero.Inventory.Length; i++)
                {
                    var art = hero.Inventory[i];
                    if (art == null) continue;
                    if (!v.ArtifactSlotsMap.TryGetValue(art, out var slots) || slots.Count == 0 || slots[0] != slot) continue;
                    var it = equipMenu.Items.Add((i + 1) + ":	" + ArtifactLabel(v, art));
                    int index = i;
                    it.Click += (_, _) =>
                    {
                        if (Loading) return;
                        var inv = (string?[])hero.Inventory.Clone();
                        if (!GuardPlacement(hero, inv[index], location)) return;
                        (hero.Equipment[location], inv[index]) = (inv[index], hero.Equipment[location]);
                        hero.Inventory = CompactInventory(inv);
                        RefreshHeroEditorsAfterInventoryChange();
                    };
                }
            if (equipMenu.Items.Count == 0) equipItem.Enabled = false;

            var sameSlot = v.EquipmentSlots.Where(kv => kv.Value == slot).Select(kv => kv.Key).ToList();
            if (sameSlot.Count > 1)
            {
                var swapItem = new ToolStripMenuItem(I18n.TF("Swap {0}", I18n.T("with location")) + " ..");
                var swapMenu = new ToolStripDropDownMenu();
                swapItem.DropDown = swapMenu;
                menu.Items.Add(swapItem);
                foreach (var loc2 in sameSlot)
                {
                    var art2 = hero.Equipment.TryGetValue(loc2, out var a2) ? a2 : null;
                    string label = SlotLabel(loc2) + ":	" +
                        (art2 == null && reserved.TryGetValue(loc2, out var owner)
                            ? I18n.TF("<taken by {0}>", ArtifactLabel(v, hero.Equipment.TryGetValue(owner, out var oa) ? oa : null))
                            : ArtifactLabel(v, art2));
                    var it = new ToolStripMenuItem(label);
                    if (loc2 == location) it.Enabled = false;
                    string target = loc2;
                    it.Click += (_, _) =>
                    {
                        if (Loading) return;
                        var incoming = hero.Equipment.TryGetValue(target, out var inArt) ? inArt : null;
                        var outgoing = hero.Equipment.TryGetValue(location, out var outArt) ? outArt : null;
                        if (!GuardPlacement(hero, incoming, location, outgoing, target)) return;
                        (hero.Equipment[location], hero.Equipment[target]) = (hero.Equipment[target], hero.Equipment[location]);
                        RefreshHeroEditorsAfterInventoryChange();
                    };
                    swapMenu.Items.Add(it);
                }
                if (!sameSlot.Any(l => hero.Equipment.TryGetValue(l, out var a) && a != null)) swapItem.Enabled = false;
            }
        }
        return menu;
    }

    // Row options menu, mirroring h3sed inventory.py make_item_menu.
    private void OpenInvMenu(Button anchor, int row) => ShowTransientMenu(BuildInvMenu(row), anchor);

    private ContextMenuStrip? BuildInvMenu(int row)
    {
        var hero = Current;
        if (hero == null || Sf == null || row >= hero.Inventory.Length) return null;
        var v = Sf.V;
        var inv = hero.Inventory;
        var onRow = inv[row];
        var reserved = ReservedLocations(hero, v);
        var menu = new ContextMenuStrip();

        var setItem = new ToolStripMenuItem(I18n.T("Set artifact by category") + " ..");
        var equipItem = new ToolStripMenuItem(I18n.T("Swap with equipment slot") + " ..");
        menu.Items.AddRange(new ToolStripItem[] { setItem, equipItem });

        if (onRow != null && v.CombinationArtifacts.ContainsKey(onRow))
        {
            var it = menu.Items.Add(I18n.TF("Disassemble {0}", I18n.T("combination artifact")));
            it.Click += (_, _) => ComboArtifact(row, false);
        }
        else if (onRow != null)
        {
            var combo = v.CombinationArtifacts.FirstOrDefault(kv => kv.Value.Contains(onRow));
            if (combo.Key != null && combo.Value.All(c => inv.Contains(c)))
            {
                var sub = new ToolStripDropDownMenu();
                var item = new ToolStripMenuItem(I18n.TF("Assemble {0}", I18n.T("combination artifact"))) { DropDown = sub };
                menu.Items.Add(item);
                var it = sub.Items.Add(I18n.T(combo.Key));
                it.Click += (_, _) => ComboArtifact(row, true);
            }
        }
        menu.Items.Add(new ToolStripSeparator());
        var blankItem = menu.Items.Add(I18n.T("Insert blank"));
        blankItem.Click += (_, _) => { if (!Loading) { hero.Inventory = InsertBlank(inv, row); RefreshHeroEditorsAfterInventoryChange(); } };
        var dropItem = menu.Items.Add(I18n.T("Remove row"));
        dropItem.Click += (_, _) => { if (!Loading) { hero.Inventory = RemoveRowAt(inv, row); RefreshHeroEditorsAfterInventoryChange(); } };

        var moveItem = new ToolStripMenuItem(I18n.TF("Move {0}", I18n.T("to inventory")) + " ..");
        var moveMenu = new ToolStripDropDownMenu();
        moveItem.DropDown = moveMenu;
        menu.Items.Add(moveItem);
        foreach (var (dir, key) in new[] { (-1, "top"), (1, "bottom") })
        {
            var it = moveMenu.Items.Add(I18n.T(key));
            int d = dir;
            it.Click += (_, _) => { if (!Loading) { hero.Inventory = MoveRow(inv, row, d); RefreshHeroEditorsAfterInventoryChange(); } };
        }
        var swapItem = new ToolStripMenuItem(I18n.TF("Swap {0}", I18n.T("with inventory slot")) + " ..");
        var swapMenu = new ToolStripDropDownMenu();
        swapItem.DropDown = swapMenu;
        menu.Items.Add(swapItem);
        for (int i = 0; i < inv.Length; i++)
        {
            var it = swapMenu.Items.Add((i + 1) + ":	" + ArtifactLabel(v, inv[i]));
            if (i == row) it.Enabled = false;
            int target = i;
            it.Click += (_, _) =>
            {
                if (Loading) return;
                var arr = (string?[])inv.Clone();
                (arr[row], arr[target]) = (arr[target], arr[row]);
                hero.Inventory = arr;
                RefreshHeroEditorsAfterInventoryChange();
            };
        }

        // Set by category: categories of equipped slots first, then scroll/inventory/combined.
        var categories = new List<string>();
        foreach (var loc in hero.Equipment.Keys)
        {
            var art = hero.Equipment[loc];
            if (art != null && v.ArtifactSlotsMap.TryGetValue(art, out var s) && s.Count > 0 && !categories.Contains(s[0])) categories.Add(s[0]);
        }
        foreach (var extra in new[] { "scroll", "inventory", "combined" }) if (!categories.Contains(extra)) categories.Add(extra);
        var setMenu = new ToolStripDropDownMenu();
        setItem.DropDown = setMenu;
        foreach (var category in categories)
        {
            var candidates = GetCategoryArtifacts(v, category);
            if (candidates.Count == 0) continue;
            candidates = candidates.OrderBy(a => ArtifactLabel(v, a), StringComparer.CurrentCultureIgnoreCase).ToList();
            var sub = new ToolStripDropDownMenu();
            var head = new ToolStripMenuItem(I18n.T(category)) { DropDown = sub };
            bool rowInCategory = (onRow != null && v.ArtifactSlotsMap.TryGetValue(onRow, out var rs) && rs.Count > 0 && rs[0] == category)
                || (category == "scroll" && v.ArtifactsByCategory.TryGetValue("scroll", out var sc) && onRow != null && sc.Contains(onRow))
                || (category == "combined" && onRow != null && v.CombinationArtifacts.ContainsKey(onRow));
            if (rowInCategory) head.Font = new Font(head.Font, FontStyle.Bold);
            setMenu.Items.Add(head);
            foreach (var cand in candidates)
            {
                var it = new ToolStripMenuItem(ArtifactLabel(v, cand));
                if (cand == onRow) it.Font = new Font(it.Font, FontStyle.Bold);
                string name = cand;
                it.Click += (_, _) =>
                {
                    if (Loading) return;
                    var arr = (string?[])inv.Clone();
                    arr[row] = name;
                    hero.Inventory = arr;
                    RefreshHeroEditorsAfterInventoryChange();
                };
                sub.Items.Add(it);
            }
        }
        if (setMenu.Items.Count == 0) setItem.Enabled = false;

        // Swap with equipment slot: matching locations for the artifact, or all locations when blank.
        var equipMenu = new ToolStripDropDownMenu();
        equipItem.DropDown = equipMenu;
        List<string> candidateLocations;
        if (onRow != null && v.ArtifactSlotsMap.TryGetValue(onRow, out var ownSlots) && ownSlots.Count > 0)
            candidateLocations = v.EquipmentSlots.Where(kv => kv.Value == ownSlots[0]).Select(kv => kv.Key).ToList();
        else if (onRow == null) candidateLocations = hero.Equipment.Keys.ToList();
        else candidateLocations = new List<string>();
        foreach (var loc in candidateLocations)
        {
            if (!hero.Equipment.ContainsKey(loc)) continue;
            var art2 = hero.Equipment[loc];
            string label = SlotLabel(loc) + ":	" +
                (art2 == null && reserved.TryGetValue(loc, out var owner)
                    ? I18n.TF("<taken by {0}>", ArtifactLabel(v, hero.Equipment.TryGetValue(owner, out var oa) ? oa : null))
                    : ArtifactLabel(v, art2));
            var it = equipMenu.Items.Add(label);
            string target = loc;
            it.Click += (_, _) =>
            {
                if (Loading) return;
                var arr = (string?[])inv.Clone();
                if (!GuardPlacement(hero, arr[row], target)) return;
                (hero.Equipment[target], arr[row]) = (arr[row], hero.Equipment[target]);
                hero.Inventory = CompactInventory(arr);
                RefreshHeroEditorsAfterInventoryChange();
            };
        }
        if (equipMenu.Items.Count == 0) equipItem.Enabled = false;
        return menu;
    }

    private List<string> GetCategoryArtifacts(VersionData v, string category)
    {
        var list = new List<string>();
        if (category == "combined") { list.AddRange(v.CombinationArtifacts.Keys); return list; }
        if (v.ArtifactsByCategory.TryGetValue(category, out var arts)) list.AddRange(arts);
        if (category == "inventory")
            list = list.Where(a => v.ArtifactSlotsMap.TryGetValue(a, out var s) && s.Count > 0 && s[0] == "inventory").ToList();
        if (category == "side" && v.ArtifactsByCategory.TryGetValue("scroll", out var scrolls))
            list = list.Where(a => !scrolls.Contains(a)).ToList();
        return list;
    }

    private static string?[] CompactInventory(string?[] inv)
    {
        var arr = new string?[inv.Length];
        int k = 0;
        foreach (var x in inv) if (x != null) arr[k++] = x;
        return arr;
    }

    private static string?[] InsertBlank(string?[] inv, int row)
    {
        var arr = new string?[inv.Length];
        int k = 0;
        for (int i = 0; i < inv.Length - 1; i++) arr[k++] = i == row ? null : inv[i];
        arr[k] = inv[inv.Length - 1];
        return arr;
    }

    private static string?[] RemoveRowAt(string?[] inv, int row)
    {
        var list = inv.ToList();
        list.RemoveAt(row);
        list.Add(null);
        return list.ToArray();
    }

    private static string?[] MoveRow(string?[] inv, int row, int direction)
    {
        var list = inv.ToList();
        var current = list[row];
        list.RemoveAt(row);
        if (direction > 0)
        {
            int last = -1;
            for (int i = list.Count - 1; i >= 0; i--) if (list[i] != null) { last = i; break; }
            list[last + 1] = current;
        }
        else list.Insert(0, current);
        return list.ToArray();
    }

    private void ComboArtifact(int row, bool assemble)
    {
        var hero = Current;
        if (hero == null || Sf == null || row >= hero.Inventory.Length) return;
        var v = Sf.V;
        var inv = hero.Inventory;
        var onRow = inv[row];
        if (onRow == null) return;
        var arr = (string?[])inv.Clone();
        if (!assemble)
        {
            if (!v.CombinationArtifacts.TryGetValue(onRow, out var components) || components.Count == 0) return;
            if (components.Count + inv.Count(x => x != null) - 1 > inv.Length)
            {
                StatusLabel.Text = I18n.T("Inventory too full");
                return;
            }
            arr[row] = components[0];
            arr = CompactInventory(arr);
            var list = arr.ToList();
            foreach (var c in components.Skip(1)) { int free = list.IndexOf(null); if (free < 0) break; list[free] = c; }
            hero.Inventory = list.ToArray();
        }
        else
        {
            var kv = v.CombinationArtifacts.FirstOrDefault(e => e.Value.Contains(onRow));
            if (kv.Key == null) return;
            var components = new List<string>(kv.Value);
            arr[row] = kv.Key;
            hero.Inventory = CompactInventory(arr);
        }
        RefreshHeroEditorsAfterInventoryChange();
    }

    private void RefreshHeroEditorsAfterInventoryChange()
    {
        if (Current == null) return;
        ShowHero(Current);
        CommitHero();
    }

    // ---------------- commits ----------------

    private void CommitHero()
    {
        if (Current == null || Loading) return;
        try
        {
            Current.Realize();
            RefreshStats();
            MarkRow(HeroList, Current);
            Unsaved = true;
            StatusLabel.Text = I18n.TF("Changes pending for {0}", Current);
        }
        catch (Exception e)
        {
            if (Headless) throw;
            MessageBox.Show(this, e.Message, I18n.T("Invalid value"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void CommitTown()
    {
        if (CurrentTown == null || Loading) return;
        MarkRow(TownList, CurrentTown);
        Unsaved = true;
        StatusLabel.Text = I18n.TF("Changes pending for {0}", CurrentTown);
    }

    private static void MarkRow(ListView list, NamedEntity e)
    {
        foreach (ListViewItem item in list.Items)
            if (ReferenceEquals(item.Tag, e))
                item.BackColor = e.IsChanged() ? Color.LightYellow : SystemColors.Window;
    }

    private static string TLevel(string level) => level switch
    {
        "Basic" => I18n.T("Basic"), "Advanced" => I18n.T("Advanced"), "Expert" => I18n.T("Expert"), _ => level,
    };

    private void RefreshStats()
    {
        if (Current == null) return;
        var s = Current.Stats;
        NumAttack.Value = Clamp(NumAttack, s.Attack); NumDefense.Value = Clamp(NumDefense, s.Defense);
        NumPower.Value = Clamp(NumPower, s.Power); NumKnowledge.Value = Clamp(NumKnowledge, s.Knowledge);
        NumExp.Value = Clamp(NumExp, s.Exp); NumLevel.Value = Clamp(NumLevel, s.Level);
        NumMana.Value = Clamp(NumMana, s.ManaLeft);
        NumMoveTotal.Value = Clamp(NumMoveTotal, s.MovementTotal); NumMoveLeft.Value = Clamp(NumMoveLeft, s.MovementLeft);
        ChkSpellbook.Checked = s.Spellbook; ChkAmmo.Checked = s.Ammo; ChkTent.Checked = s.Tent;
            LoadedBallista = s.Ballista;
            string machine = string.IsNullOrEmpty(s.Ballista) ? "" : I18n.TC("machine", s.Ballista);
            int mi = ComboBallista.Items.IndexOf(machine);
            bool tempItem = false;
            if (mi < 0 && machine != "") { ComboBallista.Items.Add(machine); mi = ComboBallista.Items.Count - 1; tempItem = true; }
            if (!tempItem && ComboBallista.Items.Count > 3) ComboBallista.Items.RemoveAt(ComboBallista.Items.Count - 1);
            ComboBallista.SelectedIndex = mi < 0 ? 0 : mi;
    }

    private static decimal Clamp(NumericUpDown n, long value) =>
        Math.Max(n.Minimum, Math.Min(n.Maximum, value));

    // ---------------- file actions ----------------

    private void SetEmptyState(bool empty)
    {
        TbSave.Enabled = TbSaveAs.Enabled = !empty;
        Tabs.Enabled = TownTabs.Enabled = !empty;
        PlayerTabs.Enabled = !empty;
        HeroList.Enabled = TownList.Enabled = PlayerList.Enabled = ListTabs.Enabled = !empty;
        if (empty)
        {
            MapNameLabel.Text = I18n.T("Map") + ":";
            MapVersionLabel.Text = I18n.T("Game version") + ":";
            MapDesc.Text = "";
            SetMapInfo(null, "", "", "", "", "");
        }
    }

    /// <summary>One call fills or blanks the whole facts column; an empty save shows the
    /// row names with no values, matching how the map name and version rows behave.</summary>
    private void SetMapInfo(string? difficulty, string grail, string date, string size, string levels, string program)
    {
        string[] keys = { I18n.T("Program"), I18n.T("Difficulty"), I18n.T("Grail"), I18n.T("Date"), I18n.T("Map size"), I18n.T("Levels") };
        string[] values = { program, difficulty ?? "", grail, date, size, levels };
        for (int i = 0; i < keys.Length; i++)
        {
            MapInfoKeyLabels[i].Text = keys[i] + ":";
            MapInfoValueLabels[i].Text = values[i];
        }
        LayoutMapInfo();
    }

    private void FillMapInfo(Savefile sf)
    {
        string size = sf.GetMapData("size");
        string levels = sf.GetMapData("levels");
        string difficulty = sf.GetMapData("difficulty");
        if (difficulty.Length > 0) difficulty = DataNames.Display("difficulty", difficulty);
        var (heroGrails, townGrails) = sf.GrailCounts();
        string grail = heroGrails + " / " + townGrails;
        SetMapInfo(difficulty, grail,
            FormatMapDate(sf.GetMapData("month"), sf.GetMapData("week"), sf.GetMapData("day")),
            FormatMapSize(size), levels, sf.GetMapData("game"));
    }

    private static string FormatMapDate(string month, string week, string day) =>
        month.Length == 0 ? "" : I18n.TF("Month {0}, Week {1}, Day {2}", month, week, day);

    private static string FormatMapSize(string size) => size.Length == 0 ? "" : size + " × " + size;

    /// <summary>
    /// Savegames store LF-only line endings, but the native multiline TextBox only
    /// breaks lines on CRLF; normalize before assigning to one.
    /// </summary>
    private static string NormalizeNewlines(string s) =>
        s.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");

    private void DoOpen()
    {
        using var dlg = new OpenFileDialog
        {
            Title = I18n.T("Open savegame"),
            Filter = I18n.T("Heroes 3 savegames") + "|*.GM1;*.CGM|" + I18n.T("All files") + "|*.*",
        };
        if (FilePath.Length > 0) dlg.InitialDirectory = Path.GetDirectoryName(FilePath);
        if (dlg.ShowDialog(this) == DialogResult.OK) OpenFile(dlg.FileName);
    }

    private void OpenFile(string path)
    {
        try
        {
            var sf = new Savefile(path);
            Sf = sf; FilePath = path;
            Unsaved = false;
            Text = AppTitle + " - " + Path.GetFileName(path);
            MapNameLabel.Text = I18n.T("Map") + ": " + sf.GetMapData("name");
            MapVersionLabel.Text = I18n.T("Game version") + ": " + sf.GetMapData("game");
            MapDesc.Text = NormalizeNewlines(sf.GetMapData("desc"));
            PopulateDataTabs();
            // Both lists are filled through their own filter defaults: the hero list leaves 中立 off,
            // the town list keeps every faction ticked (user: 让城镇列表保留中立).
            RebuildFactionFilter(0);
            PopulateHeroList();
            RebuildFactionFilter(1);
            PopulateTownList();
            PopulatePlayerList();
            ShowTown(null);
            SetEmptyState(false);
            FillMapInfo(sf);
            StatusLabel.Text = StatusLine(path);
        }
        catch (Exception e)
        {
            if (Headless) throw;
            MessageBox.Show(this, e.Message, I18n.T("Failed to open savegame"),
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ApplyStats()
    {
        if (Current == null) return;
        try
        {
            foreach (var (key, _) in PrimaryFields)
            {
                var n = key switch { "attack" => NumAttack, "defense" => NumDefense, "power" => NumPower, _ => NumKnowledge };
                Current.UpdatePrimaryAttribute(key, (int)n.Value);
            }
            Current.Stats.Set("exp", (long)NumExp.Value);
            Current.Stats.Set("level", (int)NumLevel.Value);
            Current.Stats.Set("mana_left", (int)NumMana.Value);
            Current.Stats.Set("movement_left", (long)NumMoveLeft.Value);
            Current.Stats.Set("spellbook", ChkSpellbook.Checked);
            Current.Stats.Set("ammo", ChkAmmo.Checked);
            Current.Stats.Set("tent", ChkTent.Checked);
            var picked = ComboBallista.SelectedItem?.ToString() ?? "";
            Current.Stats.Set("ballista",
                picked == I18n.T(LoadedBallista) ? LoadedBallista :
                ComboBallista.SelectedIndex switch { 1 => "Ballista", 2 => "Cannon", _ => "" });
            Current.Realize();
            MarkRow(HeroList, Current);
            StatusLabel.Text = I18n.TF("Changes pending for {0}", Current);
        }
        catch (Exception e)
        {
            if (Headless) throw;
            MessageBox.Show(this, e.Message, I18n.T("Invalid value"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void DoSave()
    {
        if (Sf == null) return;
        WriteTo(FilePath);
    }

    /// <summary>h3sed on_refill_movement: top remaining movement up to the hero total.</summary>
    private void RefillMovement()
    {
        if (Current == null) return;
        long total = Current.Stats.MovementTotal;
        if (Current.Stats.MovementLeft > total) return;
        NumMoveLeft.Value = Math.Min(NumMoveLeft.Maximum, total);
        ApplyStats();
    }

    /// <summary>
    /// h3sed on_refill_mana: spell points = 10 * knowledge, multiplied by the
    /// Intelligence skill bonus when the hero has that skill.
    /// </summary>
    private void RefillMana()
    {
        if (Current == null) return;
        double value = 10.0 * Current.Stats.Knowledge;
        var intel = Current.Skills.FirstOrDefault(s => s.Name == "Intelligence");
        if (intel != null && Current.V.DataRanges.TryGetValue("Intelligence", out var mult))
        {
            int li = Current.V.SkillLevels.IndexOf(intel.Level);
            if (li >= 0 && li < mult.Length) value *= mult[li];
        }
        long v = (long)value;
        if (Current.Stats.ManaLeft >= v) return;
        NumMana.Value = Math.Min(NumMana.Maximum, v);
        ApplyStats();
    }

    private void DoSaveAs()
    {
        if (Sf == null) return;
        using var dlg = new SaveFileDialog
        {
            Title = I18n.T("Save savegame as"),
            Filter = I18n.T("Heroes 3 savegames") + "|*.GM1;*.CGM|" + I18n.T("All files") + "|*.*",
            FileName = Path.GetFileName(FilePath),
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        if (WriteTo(dlg.FileName)) FilePath = dlg.FileName;
    }

    private bool WriteTo(string target)
    {
        if (Sf == null) return false;
        try
        {
            var backup = Savefile.CreateDailyBackup(target);
            Sf.Realize();
            Sf.Write(target);
            Text = AppTitle + " - " + Path.GetFileName(target);
            PopulateHeroList();
            PopulateTownList();
            PopulatePlayerList();
            Unsaved = false;
            StatusLabel.Text = StatusLine(target) + (backup != null ? " (" + I18n.TF("backup: {0}", backup) + ")" : "");
            return true;
        }
        catch (Exception e)
        {
            if (Headless) throw;
            MessageBox.Show(this, e.Message, I18n.T("Failed to save"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    /// <summary>Status bar line: file, version, counts, plus the file's save time and size on disk.</summary>
    private string StatusLine(string path)
    {
        var fi = new FileInfo(path);
        return I18n.TF("{0} | version {1} | {2} heroes, {3} towns | saved {4}, {5}",
            Path.GetFileName(path), Sf!.VersionName, Sf.Heroes.Count, Sf.Towns.Count,
            fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"), FormatSize(fi.Length));
    }

    private static string FormatSize(long bytes)
    {
        if (bytes >= 1024 * 1024) return (bytes / 1048576.0).ToString("0.0") + " MB";
        return Math.Max(1, bytes / 1024) + " KB";
    }

    // ---------------- test hooks ----------------

    public int[] TestHeroWidths() => HeroList.Columns.Cast<ColumnHeader>().Select(c => c.Width).ToArray();
    public int TestSplitX() { try { return MainSplit?.SplitterDistance ?? -1; } catch (InvalidOperationException) { return -1; } }

    public bool TestBuildingChainOnlyChecked() => BuildingChainOnly.Checked;
    public void TestSetBuildingChainOnly(bool value) => BuildingChainOnly.Checked = value;
    public string TestDesc() => MapDesc.Text.Replace("\r\n", "<CRLF>").Replace("\n", "<LF>").Replace("\r", "<CR>");

    public void TestEdit(int attackDelta, string target)
    {
        NumAttack.Value = Math.Min(NumAttack.Maximum, NumAttack.Value + attackDelta);
        ApplyStats();
        if (!WriteTo(target)) throw new InvalidOperationException("save failed");
    }

    /// <summary>Exercise every editable area once, then save to target for verification.</summary>
    public void TestEditAll(string target)
    {
        if (Sf == null) throw new InvalidOperationException("no savefile loaded");
        TestSelectHero(0);
        var hero = Current!;
        var v = hero.V;
        var free = v.Skills.FirstOrDefault(s => hero.Skills.All(e => e.Name != s));
        if (free != null) hero.Skills.Add(new SkillEntry { Name = free, Level = "Expert" });
        hero.Army[0].Name = v.Creatures[0];
        hero.Army[0].Count = 7;
        if (hero.Equipment.ContainsKey("helm") && v.ArtifactsByCategory.TryGetValue("helm", out var helms) && helms.Count > 0)
            hero.Equipment["helm"] = helms[0];
        if (v.ArtifactsByCategory.TryGetValue("inventory", out var inv) && inv.Count > 0 && hero.Inventory.Length > 0)
            hero.Inventory[0] = inv[0];
        var sp = v.Spells.FirstOrDefault(s => !hero.Spells.Contains(s));
        if (sp != null) { hero.Spells.Add(sp); hero.Spells.Sort(StringComparer.Ordinal); }
        hero.Realize();
        if (Sf.Towns.Count > 0)
        {
            var town = Sf.Towns[0];
            town.Army[0].Name = town.V.Creatures[0];
            town.Army[0].Count = 3;
        }
        PopulateHeroList();
        PopulateTownList();
        PopulatePlayerList();
        if (!WriteTo(target)) throw new InvalidOperationException("save failed");
    }

    /// <summary>
    /// Drives every editor through the same control events a user triggers, then saves.
    /// End-to-end persistence check: each edit must appear in the written file.
    /// </summary>
    public void TestDriveEditors(string target)
    {
        if (Sf == null) throw new InvalidOperationException("no savefile loaded");
        TestSelectHero(0);
        var hero = Current!;
        NumAttack.Value = Clamp(NumAttack, hero.Stats.Attack + 3);
        NumMana.Value = Clamp(NumMana, 40);
        NumMoveLeft.Value = Clamp(NumMoveLeft, 500);
        ChkSpellbook.Checked = true;
        ComboBallista.SelectedIndex = 1;
        ApplyStats();
        // Also check the translated combo maps back to the English model value.
        ComboBallista.SelectedIndex = 2;
        ApplyStats();
        // The refill buttons must commit on their own click, like h3sed does.
        RefillMana();
        RefillMovement();
        if (SkillRows.Controls.Count > 0 && SkillRows.Controls[0] is Panel skillRow &&
            skillRow.Controls.OfType<ComboBox>().FirstOrDefault() is { } lvl && lvl.Items.Count > 2)
            lvl.SelectedIndex = 2;
        HeroArmy.TestPick(0, 1, 7);
        var helm = EquipCombos.Values.FirstOrDefault();
        if (helm != null) { TestFillCombo(helm); helm.SelectedIndex = Math.Min(1, helm.Items.Count - 1); }
        if (InvCombos.Count > 0) { var inv = InvCombos[0]; TestFillCombo(inv); inv.SelectedIndex = Math.Min(1, inv.Items.Count - 1); }
        for (int i = 0; i < SpellBox.Items.Count; i++)
            if (!SpellBox.GetItemChecked(i)) { SpellBox.SetItemChecked(i, true); break; }
        if (Sf.Towns.Count > 0) { ShowTown(Sf.Towns[0]); TownArmy.TestPick(0, 1, 3); }
        if (!WriteTo(target)) throw new InvalidOperationException("save failed");
    }

    public void TestSelectTab(int index) { if (index >= 0 && index < Tabs.TabPages.Count) Tabs.SelectedIndex = index; }

    /// <summary>Builds every row menu headlessly and exercises menu actions, verifying persistence.</summary>
    public string TestRowMenus(string target)
    {
        if (Sf == null) throw new InvalidOperationException("no savefile loaded");
        var sb = new System.Text.StringBuilder();
        int hi = 0;
        for (int i = 0; i < Sf.Heroes.Count; i++)
            if (Sf.Heroes[i].Inventory.Any(x => x != null) && Sf.Heroes[i].Skills.Count >= 2) { hi = i; break; }
        TestSelectHero(hi);
        var hero = Current!;
        sb.Append("army=" + HeroArmy.TestMenuItemCount(0) + " ");
        sb.Append("skills=" + (BuildSkillMenu(0)?.Items.Count ?? -1) + " ");
        var firstLoc = Sf.V.EquipmentLocations.FirstOrDefault() ?? "";
        sb.Append("equip=" + (BuildEquipMenu(firstLoc)?.Items.Count ?? -1) + " ");
        sb.Append("inv=" + (BuildInvMenu(0)?.Items.Count ?? -1) + " ");
        HeroArmy.TestMenuActions();
        sb.Append("army0=" + hero.Army[0].Name + "x" + hero.Army[0].Count + " ");
        if (!WriteTo(target)) throw new InvalidOperationException("save failed");
        var re = new Savefile(target);
        sb.Append("file_army0=" + re.Heroes[hi].Army[0].Name + "x" + re.Heroes[hi].Army[0].Count);
        return sb.ToString();
    }

    /// <summary>Lists the labels of every row options menu so regressions can check the exact items.</summary>
    public string TestMenuLabels()
    {
        if (Sf == null) throw new InvalidOperationException("no savefile loaded");
        int hi = 0;
        for (int i = 0; i < Sf.Heroes.Count; i++)
            if (Sf.Heroes[i].Inventory.Any(x => x != null)) { hi = i; break; }
        TestSelectHero(hi);
        string Labels(ContextMenuStrip? m) => m == null ? "-" : string.Join(" | ", m.Items.Cast<ToolStripItem>().Select(i => i.Text));
        var firstLoc = Sf.V.EquipmentLocations.FirstOrDefault() ?? "";
        return "inv=[" + Labels(BuildInvMenu(0)) + "] equip=[" + Labels(BuildEquipMenu(firstLoc)) +
               "] skills=[" + Labels(BuildSkillMenu(0)) + "] army=[" + HeroArmy.TestMenuLabels(0) + "]";
    }

    /// <summary>Exercises the equipment guard through the real dropdowns: a combination artifact
    /// needs every slot it occupies, and a slot held by one stays closed to other artifacts.</summary>
    public string TestEquipGuard(string? target = null)
    {
        if (Sf == null) throw new InvalidOperationException("no savefile loaded");
        var v = Sf.V;
        if (!v.CombinationArtifacts.ContainsKey("Admiral's Hat")) return "version has no Admiral's Hat";
        var sb = new System.Text.StringBuilder();

        // A free helm whose second slot is taken must refuse the combination artifact.
        int blocked = -1;
        for (int i = 0; i < Sf.Heroes.Count; i++)
        {
            var h = Sf.Heroes[i];
            if (h.Equipment.TryGetValue("helm", out var helm) && helm == null &&
                h.Equipment.TryGetValue("neck", out var neck) && neck != null) { blocked = i; break; }
        }
        if (blocked < 0) sb.Append("case1=no-hero ");
        else
        {
            TestSelectHero(blocked);
            var hero = Current!;
            string before = hero.Equipment["helm"] ?? "null";
            LastPlacementError = "";
            if (!EquipCombos.TryGetValue("helm", out var helmCombo)) sb.Append("case1=no-combo ");
            else
            {
                TestFillCombo(helmCombo);
                int idx = helmCombo.Items.IndexOf(ComboDisplay("Admiral's Hat"));
                if (idx < 0) sb.Append("case1=no-item ");
                else helmCombo.SelectedIndex = idx;
                sb.Append("case1_kept=" + ((hero.Equipment["helm"] ?? "null") == before) +
                          " msg=[" + LastPlacementError.Replace("\n", " / ") + "]" +
                          " case1_helm_enabled=" + helmCombo.Enabled + " ");
            }
        }

        // Wearing the combination artifact must then close the slot it reserves.
        int free = -1;
        for (int i = 0; i < Sf.Heroes.Count; i++)
        {
            var h = Sf.Heroes[i];
            if (h.Equipment.TryGetValue("helm", out var helm) && helm == null &&
                h.Equipment.TryGetValue("neck", out var neck) && neck == null) { free = i; break; }
        }
        if (free < 0) { sb.Append("case2=no-hero"); return sb.ToString(); }
        TestSelectHero(free);
        var hero2 = Current!;
        if (!EquipCombos.TryGetValue("helm", out var helm2) || !EquipCombos.TryGetValue("neck", out var neck2))
            return sb.Append("case2=no-combo").ToString();
        TestFillCombo(helm2);
        TestFillCombo(neck2);
        helm2.SelectedIndex = helm2.Items.IndexOf(ComboDisplay("Admiral's Hat"));
        bool worn = (hero2.Equipment["helm"] ?? "") == "Admiral's Hat";
        LastPlacementError = "";
        bool tried = false;
        for (int i = 0; i < neck2.Items.Count; i++)
        {
            string name = neck2.Items[i]?.ToString() ?? "";
            if (v.ArtifactSlotsMap.TryGetValue(ChoiceToModel(name), out var slots) && slots.Count > 0 && slots[0] == "neck")
            { neck2.SelectedIndex = i; tried = true; break; }
        }
        sb.Append("case2_worn=" + worn + " case2_tried=" + tried +
                  " case2_neck_kept_null=" + ((hero2.Equipment["neck"] ?? "null") == "null") +
                  " msg=[" + LastPlacementError.Replace("\n", " / ") + "]");
        // The slot the combination artifact reserves is closed until it is taken off again.
        bool neckDisabled = !neck2.Enabled;
        string takenLabel = neck2.Items.Count > 0 ? neck2.Items[0]?.ToString() ?? "" : "";
        helm2.SelectedIndex = 0;
        bool neckEnabled = neck2.Enabled;
        sb.Append(" case2_neck_disabled=" + neckDisabled + " label=[" + takenLabel + "]" +
                  " case2_reenabled=" + neckEnabled + " case2_helm_cleared=" +
                  ((hero2.Equipment["helm"] ?? "null") == "null"));
        // Case 3: with the combination artifact worn again, the backpack menu must refuse to move
        // a neck artifact into the slot it reserves.
        helm2.SelectedIndex = helm2.Items.IndexOf(ComboDisplay("Admiral's Hat"));
        string? neckArtifact = v.ArtifactsByCategory.TryGetValue("neck", out var neckArts) && neckArts.Count > 0 ? neckArts[0] : null;
        if (neckArtifact == null) sb.Append(" case3=no-artifact");
        else
        {
            var inv3 = (string?[])hero2.Inventory.Clone();
            inv3[0] = neckArtifact;
            hero2.Inventory = inv3;
            ShowHero(hero2);
            LastPlacementError = "";
            var menu = BuildInvMenu(0);
            var swapItem = menu?.Items.Cast<ToolStripMenuItem>()
                .FirstOrDefault(i => i.DropDown != null && i.DropDown.Items.Cast<ToolStripItem>()
                    .Any(c => c.Text!.StartsWith(SlotLabel("neck"), StringComparison.Ordinal)));
            var neckItem = swapItem?.DropDown?.Items.Cast<ToolStripItem>()
                .FirstOrDefault(i => i.Text!.StartsWith(SlotLabel("neck"), StringComparison.Ordinal));
            if (neckItem == null)
                sb.Append(" case3=no-item art=" + neckArtifact +
                          " swap=" + (swapItem?.Text ?? "-") +
                          " sub=[" + string.Join(" | ", swapItem?.DropDown?.Items.Cast<ToolStripItem>().Select(i => i.Text!) ?? Array.Empty<string>()) + "]");
            else
            {
                neckItem.PerformClick();
                sb.Append(" case3_refused=" + ((hero2.Equipment["neck"] ?? "null") == "null") +
                          " case3_item_kept=" + ((hero2.Inventory[0] ?? "null") == neckArtifact) +
                          " msg=[" + LastPlacementError.Replace("\n", " / ") + "]");
            }
        }

        // Case 4: sending the combination artifact to the backpack frees the slots it reserved.
        var inv4 = (string?[])hero2.Inventory.Clone();
        if (inv4.Length > 1) inv4[1] = null;
        hero2.Inventory = inv4;
        ShowHero(hero2);
        var equipMenu = BuildEquipMenu("helm");
        var sendItem = equipMenu?.Items.Cast<ToolStripMenuItem>()
            .FirstOrDefault(i => i.Text!.Contains(I18n.T("to inventory"), StringComparison.Ordinal));
        if (sendItem == null) sb.Append(" case4=no-send-item");
        else
        {
            sendItem.PerformClick();
            sb.Append(" case4_sent=" + ((hero2.Equipment["helm"] ?? "null") == "null") +
                      " case4_in_backpack=" + hero2.Inventory.Contains("Admiral's Hat") +
                      " case4_neck_enabled=" + neck2.Enabled +
                      " case4_neck_text=[" + (neck2.Items.Count > 0 ? neck2.Items[0]?.ToString() ?? "" : "") + "]");
        }
        // The accepted change must survive a save and a reload.
        if (!string.IsNullOrEmpty(target))
        {
            if (!WriteTo(target)) throw new InvalidOperationException("save failed");
            var re = new Savefile(target);
            sb.Append(" file_helm=" + (re.Heroes[free].Equipment.TryGetValue("helm", out var worn2) ? worn2 ?? "null" : "?"));
        }
        return sb.ToString();
    }

    /// <summary>Reports the backpack dropdown pool: how many artifacts it offers, whether
    /// combination artifacts are among them, and how they are labelled.</summary>
    public string TestInventoryPool()
    {
        if (Current == null) return "no hero selected";
        if (InvCombos.Count == 0) return "no inventory combos";
        var combo = InvCombos[0];
        string[] pool = combo.Tag as string[] ?? combo.Items.Cast<object>().Select(o => (string)o).ToArray();
        var combos = new List<string> { "Angelic Alliance", "Wizard's Well", "Cornucopia", "Ring of the Magi" };
        int found = combos.Count(n => pool.Contains(ComboDisplay(n)));
        string sample = ComboDisplay("Angelic Alliance");
        var cur = Current.Inventory.Length > 0 ? Current.Inventory[0] : null;
        // Picking the labelled entry must store the plain artifact name.
        TestFillCombo(combo);
        int pick = combo.Items.IndexOf(sample);
        string stored = "-";
        if (pick >= 0 && Current.Inventory.Length > 0)
        {
            combo.SelectedIndex = pick;
            stored = Current.Inventory[0] ?? "null";
        }
        // The equipment dropdowns must map the labelled entry back the same way.
        string equipCheck = "-";
        var eq = EquipCombos.FirstOrDefault(kv => Current.Equipment.TryGetValue(kv.Key, out var art) && art != null && ComboDisplayNames.ContainsKey(art));
        if (eq.Value != null)
        {
            TestFillCombo(eq.Value);
            string loaded = Current.Equipment[eq.Key]!;
            int keep = eq.Value.SelectedIndex;
            eq.Value.SelectedIndex = 0;
            eq.Value.SelectedIndex = keep;
            string after = Current.Equipment[eq.Key] ?? "null";
            equipCheck = eq.Key + ":" + loaded + "->" + after + (after == loaded ? " ok" : " MISMATCH");
        }
        return "pool=" + pool.Length + " combos_offered=" + found + "/" + combos.Count +
               " marked=[" + sample + "] has_current=" + (cur == null ? "-" : (pool.Contains(ComboDisplay(cur)) ? "yes" : "no")) +
               " picked_stored=" + stored + " equip_roundtrip=" + equipCheck;
    }

    /// <summary>Checks the war machine combo: unknown artifacts stay out of the default list,
    /// show as a temporary item for the loaded hero, and survive an untouched apply.</summary>
    public string TestBallistaCombo(string target)
    {
        if (Sf == null) throw new InvalidOperationException("no savefile loaded");
        var sb = new System.Text.StringBuilder();
        TestSelectHero(0);
        sb.Append("default_items=" + ComboBallista.Items.Count + " ");
        int d = -1;
        for (int i = 0; i < Sf.Heroes.Count; i++)
            if (Sf.Heroes[i].Stats.Ballista == "Disguise") { d = i; break; }
        if (d < 0) { sb.Append("no-disguise-hero "); }
        else
        {
            TestSelectHero(d);
            sb.Append("disguise_items=" + ComboBallista.Items.Count +
                " sel=" + ComboBallista.SelectedItem + " ");
            ApplyStats();
            sb.Append("after_apply=" + Sf.Heroes[d].Stats.Ballista + " ");
        }
        int c = -1;
        for (int i = 0; i < Sf.Heroes.Count; i++)
            if (Sf.Heroes[i].Stats.Ballista == "Cannon") { c = i; break; }
        if (c >= 0)
        {
            TestSelectHero(c);
            ComboBallista.SelectedIndex = 1;
            ApplyStats();
            sb.Append("cannon_to_ballista=" + Sf.Heroes[c].Stats.Ballista +
                " changed=" + Sf.Heroes[c].IsChanged() + " ");
        }
        if (!WriteTo(target)) throw new InvalidOperationException("save failed");
        var re = new Savefile(target);
        sb.Append("file_disguise=" + (d < 0 ? "n/a" : re.Heroes[d].Stats.Ballista) +
            " file_cannon=" + (c < 0 ? "n/a" : re.Heroes[c].Stats.Ballista) +
            " name_c=" + Sf.Heroes[c].Name + "/" + re.Heroes[c].Name);
        return sb.ToString();
    }

    /// <summary>Times tab switches (first show vs later) for first-click performance checks.</summary>
    public string TestClickDebug()
    {
        var sb = new System.Text.StringBuilder();
        void Go(int page, string tag)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Tabs.SelectedIndex = page;
            for (int i = 0; i < 5; i++) Application.DoEvents();
            sw.Stop();
            sb.Append(tag).Append('=').Append(sw.ElapsedMilliseconds).Append("ms ");
        }
        Go(5, "inv1"); Go(0, "away"); Go(5, "inv2"); Go(4, "equip1"); Go(3, "army1");
        return sb.ToString();
    }

    /// <summary>Selecting a ListView row does not raise events before the handle exists; drive ShowHero directly.</summary>
    public void TestSelectHero(int index)
    {
        var hero = Sf!.Heroes[index];
        SelectListRow(HeroList, hero);
        ShowHero(hero);
    }

    public void TestSelectTown(int index, int tab = 1)
    {
        if (ListTabs.SelectedIndex != 1) ListTabs.SelectedIndex = 1;
        var town = Sf!.Towns[index];
        SelectListRow(TownList, town);
        ShowTown(town);
        TownTabs.SelectedIndex = Math.Clamp(tab, 0, TownTabs.TabCount - 1);
    }

    /// <summary>The test hooks number heroes and towns by their place in the save, which is what every
    /// script already assumes. The visible lists can be filtered (nobody's rows are off by default), so
    /// they are not a numbering the hooks can use; this only highlights the row when it happens to show.</summary>
    public int TestHeroCount() => Sf?.Heroes.Count ?? 0;

    public int TestTownCount() => Sf?.Towns.Count ?? 0;

    static void SelectListRow(ListView list, object tag)
    {
        for (int i = 0; i < list.Items.Count; i++)
            if (ReferenceEquals(list.Items[i].Tag, tag)) { list.Items[i].Selected = true; return; }
    }

    public string TestTownDump()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var t in Sf!.Towns)
        {
            sb.AppendLine($"town: {t.Name} type={t.Profile.Type} fac={t.Profile.Faction} ({t.Profile.X},{t.Profile.Y},{t.Profile.Z}) span={t.SpanStart}..{t.SpanEnd} len={t.Bytes.Length}");
            int n = Math.Min(184, Math.Max(0, t.Bytes.Length - 8));
            sb.AppendLine("  b8: " + Convert.ToHexString(t.Bytes, 8, n));
            sb.AppendLine($"  buildings: off={t.BuildingsOff} built={t.Buildings:X16} avail={t.BuildingsAvail:X16}");
            var (std, sp, dw) = BuildingRows(t);
            var built = std.Concat(sp).Concat(dw).Where(p => (t.Buildings >> p.Key & 1L) != 0).Select(p => p.Key + ":" + p.Value);
            sb.AppendLine("  built: " + string.Join(" | ", built));
            string Flat(List<KeyValuePair<int, string>> rows) =>
                string.Join(" | ", rows.Select(r => r.Key + ":" + r.Value.Replace('\u3000', '.')));
            sb.AppendLine("  std: " + Flat(std));
            sb.AppendLine("  town-specific: " + Flat(sp));
            sb.AppendLine("  dwellings: " + Flat(dw));
        }
        return sb.ToString();
    }

    /// <summary>Hook: flip one building of a town, save to a copy and report the masks ("townIndex:bit:outfile").</summary>
    public string TestToggleBuilding(string spec)
    {
        if (Sf == null) throw new InvalidOperationException("no savefile loaded");
        var parts = spec.Split(':', 3);   // the output path carries its own drive colon
        if (parts.Length != 3) throw new InvalidOperationException("want townIndex:bit:outfile, got " + spec);
        int bit = int.Parse(parts[1]);
        var town = Sf.Towns[int.Parse(parts[0])];
        bool built = (town.Buildings >> bit & 1L) == 0;
        town.SetBuilding(bit, built);
        town.Serialize();
        if (!WriteTo(parts[2])) throw new InvalidOperationException("save failed");
        return town.Name + " bit " + bit + " -> " + built + " built=" + town.Buildings.ToString("X16") +
               " avail=" + town.BuildingsAvail.ToString("X16");
    }


    /// <summary>Hook: tell the building picture the width of the panel it is meant to fit, since a form
    /// that was never shown does not lay its tabs out and the picture would keep the tiny width it was
    /// designed with.</summary>
    public void TestGraphPanelWidth(int width) => BuildingGraph.TestPanelWidth(width);

    /// <summary>Draw the town picture into a file at a chosen size and scroll position, so the drawing can be
    /// looked at without showing a window.</summary>
    public void TestRenderGraph(string path, int width, int height, int scrollX, int scrollY)
        => BuildingGraph.TestRender(path, width, height, scrollX, scrollY);

    /// <summary>Draw the whole town picture, at whatever size it came out, into a file of its own.</summary>
    public void TestRenderGraphFull(string path) => BuildingGraph.TestRenderFull(path);

    /// <summary>Which engine really placed the current picture, for the screenshot log.</summary>
    public string TestGraphEngineName() => BuildingGraph.EngineIsMsagl ? "msagl" : "hand";

    /// <summary>Where every box of the current picture went, "name x,y,w,h" one per line, so a comparison
    /// against the reference program can be made by numbers rather than by eye.</summary>
    public string TestGraphBoxReport() => BuildingGraph.TestBoxReport();

    /// <summary>Hook: print where the picture of one town places its crossing arcs and junction dots
    /// ("townIndex:bit"), drawn into memory at the given size so the places match a saved picture.</summary>
    public string TestCrossMarks(string spec, int width, int height)
    {
        if (Sf == null) throw new InvalidOperationException("no savefile loaded");
        var parts = spec.Split(':', 2);
        if (parts.Length < 2) throw new InvalidOperationException("want townIndex:bit, got " + spec);
        var town = Sf.Towns[int.Parse(parts[0])];
        ShowTown(town);
        BuildingGraphBit = int.Parse(parts[1]);
        ShowBuildingGraph();
        _ = BuildingGraph.Handle;
        return BuildingGraph.TestCrossMarks(width, height);
    }

    /// <summary>Hook: print the boxes and rows of a town's whole picture, with one bit marked out, or, with
    /// ":down", the model's dependents, or, with ":geom", whether that picture is laid out the way it should
    /// be ("townIndex:bit[:down|:geom]"). The default prints exactly what the picture is built from, so a
    /// row placed wrongly or an arrow missing fails here.</summary>
    public string TestBuildingGraph(string spec)
    {
        if (Sf == null) throw new InvalidOperationException("no savefile loaded");
        var parts = spec.Split(':', 3);
        if (parts.Length < 2) throw new InvalidOperationException("want townIndex:bit[:down], got " + spec);
        var town = Sf.Towns[int.Parse(parts[0])];
        ShowTown(town);
        int bit = int.Parse(parts[1]), race = town.Profile.Type ?? -1;
        // The bit is only marked out now, since the picture always holds the whole town. Drawing it is what
        // fills the model, so a fault in that code fails here and not only when the user looks.
        BuildingGraphBit = bit;
        ShowBuildingGraph();
        // Building the picture's window belongs to what is being tested: reading Handle does it now rather
        // than on the next paint, so a failure lands in the test output instead of in a dialog.
        _ = BuildingGraph.Handle;
        int placed = BuildingGraph.PlacedBoxes;
        if (parts.Length > 2 && parts[2] == "down")
        {
            var lines = new List<string>();
            void Flat(TreeNode n, int depth)
            {
                lines.Add(new string('.', depth) + n.Text);
                foreach (TreeNode child in n.Nodes) Flat(child, depth + 1);
            }
            foreach (var n in GraphNodes(race, town.Buildings, bit, true)) Flat(n, 0);
            return "bit " + bit + " dependents " + town.Name + "\n" + string.Join("\n", lines);
        }
        if (parts.Length > 2 && parts[2] == "geom")
            return "bit " + bit + " geometry " + BuildingGraph.TestGeometry();
        return "bit " + bit + " graph " + town.Name + " boxes=" + GraphItems.Count +
               " placed=" + placed + " edges=" + GraphEdges.Count + "\n" + GraphLines();
    }

    /// <summary>Hook: run the click of one box in the picture, so the automatic building of premises and the
    /// demolition cascade run exactly as they do under the mouse ("townIndex:bit[:off][:chain]").</summary>
    public string TestClickBuilding(string spec)
    {
        if (Sf == null) throw new InvalidOperationException("no savefile loaded");
        var parts = spec.Split(':');
        if (parts.Length < 2) throw new InvalidOperationException("want townIndex:bit[:off][:chain], got " + spec);
        TestSelectTown(int.Parse(parts[0]), 2);
        int bit = int.Parse(parts[1]);
        bool on = !parts.Skip(2).Contains("off");
        BuildingChainOnly.Checked = parts.Skip(2).Contains("chain");
        if (!GraphItems.Any(n => n.Bit == bit)) throw new InvalidOperationException("no box for bit " + bit);
        ApplyBuildingToggle(bit, on);
        // The picture has to follow the click, and the boxes it holds afterwards are part of what has to
        // stay right.
        return "bit " + bit + (on ? " on" : " off") + " built=" + CurrentTown!.Buildings.ToString("X16") +
               " boxes=" + GraphItems.Count + " status=" + StatusLabel.Text + "\n" + GraphLines();
    }

    /// <summary>Hook: report the premises of one bit and the mask after building them and it ("townIndex:bit").</summary>
    public string TestBuildingPrereq(string spec)
    {
        if (Sf == null) throw new InvalidOperationException("no savefile loaded");
        var parts = spec.Split(':', 2);
        if (parts.Length != 2) throw new InvalidOperationException("want townIndex:bit, got " + spec);
        var town = Sf.Towns[int.Parse(parts[0])];
        int bit = int.Parse(parts[1]), race = town.Profile.Type ?? -1;
        var tb = GameData.TownBuildings;
        var miss = tb.MissingPrereqs(race, town.Buildings, bit);
        var deps = tb.Dependents(race, town.Buildings, bit);
        foreach (var p in miss) town.SetBuilding(p, true);
        town.SetBuilding(bit, true);
        return town.Name + " type=" + race + " bit " + bit + " missing=[" + string.Join(",", miss) +
               "] needs_removal=[" + string.Join(",", deps) + "] built=" + town.Buildings.ToString("X16");
    }

    /// <summary>Hook: print every box of one town's building picture as text, one line per box with its row,
    /// bit and box state ("townIndex"). This is the picture the user sees, not the tables behind it, so a
    /// building put in the wrong row or a box that is not ticked fails here instead of only on screen.</summary>
    public string TestBuildingTree(string spec)
    {
        if (Sf == null) throw new InvalidOperationException("no savefile loaded");
        TestSelectTown(int.Parse(spec), 2);
        var lines = GraphItems
            .OrderBy(n => n.Level).ThenBy(n => n.Bit)
            .Select(n => new string('.', n.Level) + (n.Built ? "[x] " : "[ ] ") + n.Bit + " " + n.Name);
        // The picture itself is reported too: the boxes it placed show the data reached the drawing code
        // rather than stopping in the model.
        return CurrentTown?.Name + " boxes=" + GraphItems.Count + " edges=" + GraphEdges.Count +
               " placed=" + BuildingGraph.PlacedBoxes + "\n" + string.Join("\n", lines);
    }

    /// <summary>Hook: report which building rule book is live and, unless asked for auto, switch it
    /// to another game version. The report lists the edges the two books disagree about, so a check can
    /// see both the automatic choice made for the open save and the result of a chosen version. The
    /// town picture and the tree built after this call follow whichever book is live.</summary>
    public string TestPrereqTables(string versionKey)
    {
        var tb = GameData.TownBuildings;
        if (versionKey.Trim() != "auto") tb.UseVersion(versionKey.Trim());
        // Race:bit pairs where the HotA book and the original one state different premises. Reading
        // them back is what proves the choice works; the numbers are the save-format building bits.
        var probes = new (int Race, int Bit)[] { (1, 36), (2, 34), (2, 35), (2, 41), (3, 41), (5, 36), (8, 37) };
        var lines = probes.Select(p => "  " + p.Race + ":" + p.Bit + "=[" +
            string.Join(",", tb.Prereqs.TryGetValue(p.Race, out var m) && m.TryGetValue(p.Bit, out var ps) ? ps : Array.Empty<int>()) + "]");
        return "asked=" + versionKey + " save_version=" + (Sf?.VersionKey ?? "-") +
               " classic=" + tb.UsesClassicPrereqs + "\n" + string.Join("\n", lines);
    }

    // ---------------- army editor control ----------------

    private sealed class ArmyEditor : TableLayoutPanel
    {
        private readonly ComboBox[] Combos = new ComboBox[7];
        private readonly NumericUpDown[] Counts = new NumericUpDown[7];
        private readonly ToolTip Tips = new();
        // Creature pool is pushed into each combo only when its dropdown first opens.
        private object[]? Pool;
        private string?[] PoolEn = Array.Empty<string?>();
        private readonly bool[] Filled = new bool[7];
        private ArmyStack[] Data = Array.Empty<ArmyStack>();
        private bool Loading;
        private VersionData? V;
        private long CountMax = uint.MaxValue;
        public Action? OnCommit;

        protected override void Dispose(bool disposing)
        {
            if (disposing) Tips.Dispose();
            base.Dispose(disposing);
        }

        public ArmyEditor()
        {
            // No Dock: a docked panel is stretched to the host's width, so the column widths get squeezed
            // and the AutoScroll host around this editor never reports a width to scroll to. Sizing to
            // content and leaving it anchored top-left is what makes the horizontal scrollbar appear.
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            ColumnCount = 7; RowCount = 7;
            for (int c = 0; c < 7; c++) ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (int i = 0; i < 7; i++)
            {
                int idx = i;
                Controls.Add(new Label { Text = (i + 1).ToString(), AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Left, Padding = new Padding(0, S(5), S(6), 0) }, 0, i);
                Combos[i] = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = S(220), Anchor = AnchorStyles.Top | AnchorStyles.Left };
                Counts[i] = new NumericUpDown { Minimum = 0, Maximum = uint.MaxValue, Width = S(110), Anchor = AnchorStyles.Top | AnchorStyles.Left };
                Combos[i].SelectedIndexChanged += (_, _) => Apply(idx);
                Combos[i].Items.Add(I18n.T("(none)"));
                Combos[i].SelectedIndex = 0;
                int slot = i;
                Combos[i].DropDown += (_, _) => FillSlot(slot);
                Counts[i].ValueChanged += (_, _) => Apply(idx);
                var up = Btn(I18n.T("Move up")); up.Enabled = i > 0;
                up.Click += (_, _) => MoveStack(idx, -1);
                var down = Btn(I18n.T("Move down")); down.Enabled = i < 6;
                down.Click += (_, _) => MoveStack(idx, 1);
                var del = Btn(I18n.T("Remove"));
                del.Click += (_, _) => Clear(idx);
                var menu = Btn(".."); Tips.SetToolTip(menu, I18n.T("Options"));
                menu.Click += (_, _) => OpenRowMenu(menu, idx);
                Controls.Add(Combos[i], 1, i);
                Controls.Add(Counts[i], 2, i);
                Controls.Add(up, 3, i);
                Controls.Add(down, 4, i);
                Controls.Add(del, 5, i);
                Controls.Add(menu, 6, i);
            }
        }

        private Button Btn(string text)
        {
            var b = new Button { Text = text, AutoSize = true, Padding = new Padding(S(8), 0, S(8), 0), Anchor = AnchorStyles.Top | AnchorStyles.Left };
            Tips.SetToolTip(b, text);
            return b;
        }

        public void PopulateCreatures(VersionData v)
        {
            V = v;
            if (v.DataRanges.TryGetValue("army.count", out var range) && range.Length > 1) CountMax = (long)range[1];
            var items = new List<object> { I18n.T("(none)") };
            var keys = new List<string?> { null };
            foreach (var c in v.Creatures) { items.Add(DataNames.Display("creature", c)); keys.Add(c); }
            Pool = items.ToArray();
            PoolEn = keys.ToArray();
            Array.Fill(Filled, false);
            for (int i = 0; i < 7; i++)
            {
                var c = Combos[i];
                c.BeginUpdate();
                c.Items.Clear();
                c.Items.Add(Pool[0]);
                c.EndUpdate();
                c.SelectedIndex = 0;
            }
        }

        private void FillSlot(int slot)
        {
            if (Filled[slot] || Pool == null) return;
            Filled[slot] = true;
            var combo = Combos[slot];
            var cur = combo.SelectedItem;
            Loading = true;
            try
            {
                combo.BeginUpdate();
                combo.Items.Clear();
                combo.Items.AddRange(Pool);
                if (cur != null && combo.Items.IndexOf(cur) < 0) combo.Items.Add(cur);
                int ix = cur == null ? 0 : combo.Items.IndexOf(cur);
                combo.SelectedIndex = ix < 0 ? 0 : ix;
                combo.EndUpdate();
            }
            finally { Loading = false; }
        }

        /// <summary>User-path simulation: open the dropdown (fill), pick an item, set a count.</summary>
        public void TestPick(int slot, int itemIndex, long count)
        {
            FillSlot(slot);
            Combos[slot].SelectedIndex = Math.Min(itemIndex, Combos[slot].Items.Count - 1);
            Counts[slot].Value = Clamp(Counts[slot], count);
        }

        public void Show(ArmyStack[] army)
        {
            Loading = true;
            Data = army;
            for (int i = 0; i < 7; i++)
            {
                var st = i < army.Length ? army[i] : new ArmyStack();
                Combos[i].SelectedIndex = 0;
                if (!st.IsEmpty && st.Name != null)
                {
                    string disp = DataNames.Display("creature", st.Name);
                    int idx = Combos[i].Items.IndexOf(disp);
                    if (idx < 0) { Combos[i].Items.Add(disp); idx = Combos[i].Items.Count - 1; }
                    Combos[i].SelectedIndex = idx;
                }
                Counts[i].Value = Clamp(Counts[i], st.IsEmpty ? 0 : st.Count);
            }
            Loading = false;
        }

        private void Apply(int i)
        {
            if (Loading || Data.Length == 0) return;
            var st = Data[Math.Min(i, Data.Length - 1)];
            string? name = Combos[i].SelectedIndex <= 0 ? null : KeyAt(i, Combos[i].SelectedIndex);
            long cnt = (long)Counts[i].Value;
            if (name == null || cnt == 0) { st.Name = null; st.Count = 0; }
            else { st.Name = name; st.Count = cnt; }
            OnCommit?.Invoke();
        }

        /// <summary>Model name for a dropdown entry: pool-aligned while the full pool is shown,
        /// reverse-mapped from the display text for entries appended for unknown stacks.</summary>
        private string KeyAt(int combo, int itemIndex)
        {
            if (Filled[combo] && itemIndex < PoolEn.Length) return PoolEn[itemIndex] ?? "";
            return DataNames.Model("creature", Combos[combo].Items[itemIndex]!.ToString()!);
        }

        private void MoveStack(int i, int delta)
        {
            if (Loading || Data.Length == 0) return;
            int j = i + delta;
            if (j < 0 || j >= Data.Length) return;
            (Data[i].Name, Data[j].Name) = (Data[j].Name, Data[i].Name);
            (Data[i].Count, Data[j].Count) = (Data[j].Count, Data[i].Count);
            Show(Data);
            OnCommit?.Invoke();
        }

        private void Clear(int i)
        {
            if (Loading || Data.Length == 0 || i >= Data.Length) return;
            Data[i].Name = null;
            Data[i].Count = 0;
            Show(Data);
            OnCommit?.Invoke();
        }

        // Row options menu, mirroring h3sed army.py make_item_menu: grade, set by town, swap, round.
        private void OpenRowMenu(Button anchor, int row) => ShowTransientMenu(BuildRowMenu(row), anchor);

        public string TestMenuLabels(int row)
        {
            var m = BuildRowMenu(row);
            return m == null ? "-" : string.Join(" | ", m.Items.Cast<ToolStripItem>().Select(i => i.Text));
        }

        private ContextMenuStrip? BuildRowMenu(int row)
        {
            if (V == null || Loading || Data.Length == 0) return null;
            var cur = row < Data.Length ? Data[row] : null;
            string? slotCreature = cur?.Name;
            var menu = new ContextMenuStrip();

            string? upgradeTo = null, downgradeTo = null, slotTown = null;
            var creatureTowns = new Dictionary<string, string>();
            foreach (var (town, levels) in V.CreatureLevels)
                foreach (var levelCreatures in levels)
                {
                    int li = slotCreature == null ? -1 : levelCreatures.IndexOf(slotCreature);
                    if (li >= 0)
                    {
                        slotTown = town;
                        if (li > 0) downgradeTo = levelCreatures[li - 1];
                        if (li < levelCreatures.Count - 1) upgradeTo = levelCreatures[li + 1];
                    }
                    foreach (var c in levelCreatures) creatureTowns[c] = town;
                }
            var neutrals = V.Creatures.Where(c => !creatureTowns.ContainsKey(c)).OrderBy(c => c, StringComparer.CurrentCultureIgnoreCase).ToList();

            var gradeItem = new ToolStripMenuItem(I18n.T("Upgrade/downgrade to") + " ..");
            var townItem = new ToolStripMenuItem(I18n.T("Set by town") + " ..");
            var swapItem = new ToolStripMenuItem(I18n.TF("Swap {0} with", I18n.T("army slot")) + " ..");
            var roundItem = new ToolStripMenuItem(I18n.T("Round army count to") + " ..");
            menu.Items.AddRange(new ToolStripItem[] { gradeItem, townItem, swapItem, roundItem });

            var gradeMenu = new ToolStripDropDownMenu();
            gradeItem.DropDown = gradeMenu;
            foreach (var c in new[] { upgradeTo, downgradeTo })
            {
                if (c == null) continue;
                var it = gradeMenu.Items.Add(I18n.TF(c == upgradeTo ? "Upgrade to {0}" : "Downgrade to {0}", I18n.TC("creature", c)));
                string name = c;
                it.Click += (_, _) => ChangeName(row, name);
            }

            var townMenu = new ToolStripDropDownMenu();
            townItem.DropDown = townMenu;
            foreach (var town in V.CreatureLevels.Keys.OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase).Append("neutral"))
            {
                var sub = new ToolStripDropDownMenu();
                var head = new ToolStripMenuItem(I18n.TC("town", town)) { DropDown = sub };
                if (town == slotTown) head.Font = new Font(head.Font, FontStyle.Bold);
                townMenu.Items.Add(head);
                var lists = town == "neutral" ? new List<List<string>> { neutrals }
                                              : (V.CreatureLevels.TryGetValue(town, out var lv) ? lv : new List<List<string>>());
                bool first = true;
                foreach (var levelCreatures in lists)
                {
                    if (!first) sub.Items.Add(new ToolStripSeparator());
                    first = false;
                    foreach (var c in levelCreatures)
                    {
                        var it = new ToolStripMenuItem(I18n.TC("creature", c));
                        if (c == slotCreature) it.Font = new Font(it.Font, FontStyle.Bold);
                        string name = c;
                        it.Click += (_, _) => ChangeName(row, name);
                        sub.Items.Add(it);
                    }
                }
            }

            var swapMenu = new ToolStripDropDownMenu();
            swapItem.DropDown = swapMenu;
            for (int s = 0; s < Data.Length; s++)
            {
                var st = Data[s];
                string label = (s + 1) + ". " + (st.Name != null ? I18n.TC("creature", st.Name) + " : " + st.Count : I18n.T("<blank>"));
                var it = swapMenu.Items.Add(label);
                if (s == row) it.Enabled = false;
                int target = s;
                it.Click += (_, _) => SwapTo(row, target);
            }

            var roundMenu = new ToolStripDropDownMenu();
            roundItem.DropDown = roundMenu;
            foreach (int number in new[] { 10, 100, 1000 })
            {
                foreach (bool down in new[] { true, false })
                {
                    var it = roundMenu.Items.Add(I18n.TF(down ? "Lower {0}" : "Upper {0}", number));
                    int n = number; bool d = down;
                    it.Click += (_, _) => RoundCounts(row, n, d);
                }
                roundMenu.Items.Add(new ToolStripSeparator());
            }
            roundMenu.Items.RemoveAt(roundMenu.Items.Count - 1);

            gradeItem.Enabled = slotCreature != null && (upgradeTo != null || downgradeTo != null);
            roundItem.Enabled = slotCreature != null;
            return menu;
        }

        private void ChangeName(int row, string name)
        {
            if (Loading || row >= Data.Length) return;
            FillSlot(row);
            string disp = DataNames.Display("creature", name);
            int idx = Combos[row].Items.IndexOf(disp);
            if (idx < 0) { Combos[row].Items.Add(disp); idx = Combos[row].Items.Count - 1; }
            Combos[row].SelectedIndex = idx;   // Apply() stores the name and commits
        }

        public int TestMenuItemCount(int row) => BuildRowMenu(row)?.Items.Count ?? -1;

        public string TestMenuActions()
        {
            if (V == null || Data.Length == 0) return "no-data";
            var first = V.Creatures[0];
            ChangeName(0, first);
            string name = Data[0].Name ?? "-";
            long count = Data[0].Count;
            Counts[0].Value = Clamp(Counts[0], 698);
            RoundCounts(0, 100, false);
            return "name=" + name + " set_count=698 rounded=" + Data[0].Count + " committed=" + (count > 0);
        }

        private void SwapTo(int i, int j)
        {
            if (Loading || i == j || i >= Data.Length || j >= Data.Length) return;
            (Data[i].Name, Data[j].Name) = (Data[j].Name, Data[i].Name);
            (Data[i].Count, Data[j].Count) = (Data[j].Count, Data[i].Count);
            Show(Data);
            OnCommit?.Invoke();
        }

        private void RoundCounts(int row, int number, bool down)
        {
            if (Loading || row >= Data.Length) return;
            var st = Data[row];
            if (st.Name == null || st.Count == 0) return;
            long count = st.Count;
            if (count % number != 0 && (!down || count > number))
                count += (down ? 0 : number) - (count % number);
            count = Math.Clamp(count, 1, CountMax);
            Counts[row].Value = Clamp(Counts[row], count);   // Apply() commits
        }
    }
}


