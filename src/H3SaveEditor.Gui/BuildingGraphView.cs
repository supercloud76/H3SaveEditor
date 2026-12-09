using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using H3SaveEditor.Core;

namespace H3SaveEditor.Gui;

/// <summary>Every building a town can have, drawn as the building tree of the rule books: one box per
/// building, an arrow from each box to the one that needs it, and the build order running top down. Boxes
/// of one kind - the colour a box wears - are kept together, and a stage of the tree that is too wide for
/// the panel is split into a second band of boxes under the first instead of running sideways out of it,
/// so the picture stays where it can be read and only ever grows taller. Boxes are placed so that a
/// chain of buildings lines up in one vertical column: every box is pulled under the middle of the boxes
/// that point to it, and where two boxes in one band want the same place the one with more arrows keeps
/// it and the other slides the shortest way clear. An arrow takes the route with the fewest turns it
/// can: straight down out of one box, one sideways run in the empty band between two rows, and straight
/// down into the box below; where a straight part would cross a box it steps sideways through the space
/// between boxes instead. Several lines may well lie on one another, which keeps the drawing quiet, and
/// where two lines do genuinely cross, the line that goes across breaks into a small hop over the other
/// so a crossing is never mistaken for a joint. The fill colour of a box says what kind of building it
/// is - hall, fort, guild, market, dwelling, special - and the box inside it is a checkbox saying whether
/// that building stands in the save; clicking a box turns that building on or off. The picture scrolls
/// when it is taller than the panel, and the whole picture is centred. Every measure comes from the
/// screen DPI.</summary>
public sealed class BuildingGraphView : Panel
{
    /// <summary>What kind of building a box is: the only thing the fill colour says now that the checkbox
    /// carries "built or not". The groups are the ones the rule-book trees colour, so a coloured blob in
    /// the picture is the same building type a player recognises from the town screen.</summary>
    public enum Kind
    {
        Root,       // village hall, grail: what every town starts with
        Hall,       // tavern, town hall, city hall, capitol
        Defence,    // fort, citadel, castle
        Guild,      // mage guild levels
        Market,     // marketplace and resource silo
        Craft,      // blacksmith, moat, shipyard
        Special,    // town-specific buildings
        Dwelling,   // creature dwellings and their upgrades
    }

    /// <summary>One box: the building, how deep it sits in the chain of prerequisites, and what to show.</summary>
    public sealed record Node(int Bit, int Level, string Name, bool Built, bool Picked, Kind Kind = Kind.Special, string? FillHex = null, string MermaidClass = "");

    /// <summary>A box was clicked, with its building bit, so the caller can build or demolish that building.</summary>
    public event Action<int>? NodeClicked;

    /// <summary>How many boxes the last ShowModel placed. A test hook reads this to be sure the data really
    /// reached the picture and was laid out, rather than only being handed over.</summary>
    public int PlacedBoxes => Boxes.Count;

    // The eight fills, in the order of Kind. They are the rule-book colours: mid-strength so that black
    // text stays readable on all of them, and each family a clearly different hue, because the colour is
    // the only thing left that says what a box is.
    private static readonly Color[] KindFill =
    {
        Color.FromArgb(197, 197, 197),   // Root
        Color.FromArgb(248, 168, 74),    // Hall
        Color.FromArgb(243, 112, 112),   // Defence
        Color.FromArgb(154, 140, 222),   // Guild
        Color.FromArgb(206, 138, 226),   // Market
        Color.FromArgb(118, 177, 232),   // Craft
        Color.FromArgb(106, 203, 232),   // Special
        Color.FromArgb(110, 213, 120),   // Dwelling
    };
    private static readonly SolidBrush[] KindBrush = KindFill.Select(c => new SolidBrush(c)).ToArray();
    private static readonly Color OffColour = Color.FromArgb(120, 120, 120);
    private static readonly Color LineColour = Color.FromArgb(95, 95, 95);
    private static readonly Color PickColour = Color.FromArgb(20, 20, 20);
    private static readonly SolidBrush CheckFaceBrush = new SolidBrush(Color.White);
    private static readonly Pen CheckEdgePen = new(Color.FromArgb(90, 90, 90), 1f);
    private static readonly Pen CheckMarkPen = new(Color.FromArgb(20, 60, 20), 1f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };

    private static Color EdgeOf(Kind kind) => ControlPaint.Dark(KindFill[(int)kind], 0.22f);

    /// <summary>The rule-book fill colour of the box an arrow leaves from, or null when the graph
    /// did not name one and the group colour has to stand in.</summary>
    private string? FillOf(int bit) => Items.FirstOrDefault(n => n.Bit == bit)?.FillHex;

    // A box or arrow wears the colour of the building it starts from: the exact rule-book hex when
    // the Mermaid picture named one, and otherwise the default for that kind.
    private static SolidBrush BrushOf(Node n) => HexBrush(n.FillHex) ?? KindBrush[(int)n.Kind];
    private static Color PenOf(Node n) => ControlPaint.Dark(HexColour(n.FillHex) ?? KindFill[(int)n.Kind], 0.22f);

    internal static Color HexColourPublic(string hex) => HexColour(hex) ?? Color.Gray;
    internal static Color KindFillPublic(int kind) => KindFill[kind];

    static Color? HexColour(string? hex)
    {
        if (hex is not { Length: 6 }) return null;
        var digits = hex.Select(FromHex).ToArray();
        if (digits.Any(d => d < 0)) return null;
        return Color.FromArgb(digits[0] * 16 + digits[1],
            digits[2] * 16 + digits[3], digits[4] * 16 + digits[5]);
    }

    static int FromHex(char c) => c >= (char)48 && c <= (char)57 ? c - (char)48
        : c >= (char)97 && c <= (char)102 ? c - (char)97 + 10
        : c >= (char)65 && c <= (char)70 ? c - (char)65 + 10 : -1;

    static readonly Dictionary<string, SolidBrush> HexBrushes = new(StringComparer.Ordinal);
    static SolidBrush? HexBrush(string? hex)
    {
        var c = HexColour(hex);
        if (c == null) return null;
        if (!HexBrushes.TryGetValue(hex!, out var b)) HexBrushes[hex!] = b = new SolidBrush(c.Value);
        return b;
    }

    // The process is DPI-aware, so this reads the real screen DPI, the way MainForm.DpiScale does, and it
    // is valid before the first window exists. The name avoids Scale, which would hide Control.Scale.
    private static readonly float DpiRatio = InitRatio();

    private static float InitRatio()
    {
        try { using var g = Graphics.FromHwnd(IntPtr.Zero); return Math.Max(1f, g.DpiY / 96f); }
        catch { return 1f; }
    }

    internal static int S(int designPx) => (int)Math.Round(designPx * DpiRatio);

    internal static float Sf(float designPx) => designPx * (float)DpiRatio;

    /// <summary>The checkbox in a box. It is the same size in every box so that the ticks line up down a
    /// column, which is how the eye reads at a glance which chains are already built.</summary>
    private static int CheckSize() => S(16);

    /// <summary>The checkbox width for the other engine's measurer, which lives outside this class.</summary>
    internal static int CheckSizePublic() => CheckSize();

    // Which placement engine builds the picture. MSAGL is tried first when asked for with
    // H3SED_GRAPH_ENGINE=msagl; on any failure the hand engine below still lays the picture out.
    // H3SED_GRAPH_ENGINE picks the engine. The MSAGL build defaults to msagl; H3SED_GRAPH_ENGINE=hand
    // switches this same executable back to the hand engine for comparison.
    private static readonly bool UseMsagl =
        Environment.GetEnvironmentVariable("H3SED_GRAPH_ENGINE") switch
        {
            "hand" => false,
            "msagl" => true,
            _ => DefaultMsagl,
        };
    const bool DefaultMsagl = true;

    // Reference mode draws the MSAGL result as the standalone testdraw program does.
    // does. The layout call uses the reference settings (fixed separations, Rectilinear routing, no
    // same-kind vertical constraint), every edge keeps its raw MSAGL curve, and the picture paints those
    // curves as routed - diagonals and rounded bends included, through any box they cross - with no hop
    // arcs, no joint dots, and no trimming or flattening. The geometry test skips its rules in this mode.
    // It is the default MSAGL drawing; H3SED_GRAPH_REF=0 retains the previous routing for comparison.
    public static readonly bool GraphRefMode = Environment.GetEnvironmentVariable("H3SED_GRAPH_REF") != "0";

    // The routed MSAGL curves of the last reference-mode layout; DrawPictureReference paints them.
    // Set by the layout engine only when reference mode is on.
    // DrawPictureReference paints them.
    internal static List<RefEdgeCurve> MsaglRefCurves = new();

    // The MSAGL frame the reference picture was laid out in: the bounding box of the layout and the
    // shift that put it inside the margins. Drawing maps every curve through these so the lines land
    // on the same pixels as the boxes.
    internal static double MsaglRefScale = 1.0;
    internal static double MsaglRefBboxLeft;
    internal static double MsaglRefBboxTop;
    internal static int MsaglRefShiftX;
    internal static int MsaglRefHeadroom;
    internal static Dictionary<int, Rectangle> MsaglRefBoxes = new();
    internal static int MsaglRefCanvasHeight;

    // Which engine really placed the picture last: true when MSAGL's result was accepted, false when the hand
    // engine made it (asked for, or after MSAGL failed or had to drop an arrow). Tests read this.
    [System.ComponentModel.Browsable(false)]
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool EngineIsMsagl { get; private set; }

    private List<Node> Items = new();
    private List<(int From, int To)> Edges = new();
    private string EmptyText = "";
    private Font? BoldFace;
    private Dictionary<int, Rectangle> Boxes = new();
    private List<List<Point>> ArrowPaths = new();
    // The kind each arrow was drawn from, index for index with ArrowPaths. An arrow
    // wears the colour of the building it starts at, the way the rule-book charts do.
    private List<string?> ArrowFills = new();
    // The raw MSAGL curves behind an arrow, kept for reference mode: index for index with ArrowFills when
    // the layout ran in that mode, empty otherwise.
    internal List<Microsoft.Msagl.Core.Geometry.Curves.ICurve> MsaglCurves = new();
    // How wide the picture was made last time, so a test can check that the whole picture is centred.
    private int CanvasWidth;
    // The width the picture is measured against. That is the panel's own width, except in a test that
    // cannot show a window: a window that was never shown never lays its tabs out, so a docked panel
    // keeps the small size it was designed with and the picture could only ever be the one wide row a
    // narrow panel gets. Such a test names the width here instead.
    private int? TestWidth;
    int LayoutWidth => TestWidth ?? ClientSize.Width;
    private bool Laying;

    public BuildingGraphView()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        AutoScroll = true;
        // The picture can be wider and taller than the panel, and a scroll bar that only appears once
        // Windows thinks the content overflows is easy to miss - the strip at the bottom right looked cut
        // off with no way to reach it. Keeping both bars shown makes it obvious that the picture scrolls.
        BackColor = SystemColors.Window;
        // The picture is drawn by hand, so Windows moving the old screen content sideways when a scrollbar
        // is dragged is not enough: only the newly uncovered strip would be drawn, and the boxes the picture
        // already showed stay behind as copies. Asking for the whole picture after any scroll is what stops
        // that. The scroll messages also carry the wheel, so scrolling that way stays clean too.
        Scroll += (_, _) => Invalidate();
    }

    /// <summary>Give the picture its content. An empty list draws the placeholder text instead.</summary>
    public void ShowModel(IReadOnlyList<Node> nodes, IReadOnlyList<(int From, int To)> edges, string emptyText)
    {
        Items = nodes.ToList();
        Edges = edges.ToList();
        EmptyText = emptyText;
        PlaceBoxes();
        Invalidate();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        var old = BoldFace;
        BoldFace = new Font(Font, FontStyle.Bold);
        old?.Dispose();
        PlaceBoxes();
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            BoldFace?.Dispose();
            BoldFace = null;
            MsaglRefBoxes.Clear();
            MsaglRefCurves.Clear();
            ItemsStatic.Clear();
        }
        base.Dispose(disposing);
    }

    protected override void OnClientSizeChanged(EventArgs e)
    {
        base.OnClientSizeChanged(e);
        // A scrollbar changes the width, which changes where the boxes fit; the guard stops that from
        // turning into a loop.
        if (Laying) return;
        Laying = true;
        try { PlaceBoxes(); } finally { Laying = false; }
        Invalidate();
    }


    /// <summary>Work out where every box goes and how every arrow is drawn. The name avoids Layout, which is
    /// an event every control already has. The positions stay in content coordinates and OnPaint shifts them
    /// by the scroll position.</summary>
    private void PlaceBoxes()
    {
        Boxes = new Dictionary<int, Rectangle>();
        ArrowPaths = new List<List<Point>>();
        ArrowFills = new List<string?>();
        EngineIsMsagl = false;
        MsaglRefBoxes.Clear();
        MsaglRefCurves.Clear();
        if (Items.Count == 0)
        {
            AutoScrollMinSize = new Size(0, 0);
            return;
        }

        // KEEP shows every MSAGL route, so the result is accepted even with lines still crossing a box.
        if (UseMsagl
            && BuildingGraphLayoutMsagl.TryPlace(Items, Edges, Font, LayoutWidth, S, GraphRefMode,
                   out var msBoxes, out var msPaths, out var msFills, out var msCanvas, out int msCanvasH, out var msDropped)
            && (msDropped.Count == 0 || GraphRefMode || EnvFlag("H3SED_MSAGL_KEEP")))
        {
            EngineIsMsagl = true;
            Boxes = msBoxes;
            ArrowPaths = msPaths;
            ArrowFills = msFills;
            CanvasWidth = msCanvas;
            // The rows the weighing reads are rebuilt from where MSAGL put the boxes: same top is one
            // row, read left to right. The swap loop belongs to the hand engine and is skipped here.
            var msByBit = Items.ToDictionary(n => n.Bit);
            var msRows = new SortedDictionary<int, List<int>>();
            var bandTops = Boxes.Values.Select(r => r.Y).Distinct().OrderBy(y => y).ToList();
            foreach (var kv in Boxes.OrderBy(k => k.Value.Y).ThenBy(k => k.Value.X))
            {
                int band = bandTops.IndexOf(kv.Value.Y);
                if (!msRows.TryGetValue(band, out var list)) msRows[band] = list = new List<int>();
                list.Add(kv.Key);
            }
            Levels = msRows.Keys.ToList();
            Rows = msRows;
            NodesByBit = msByBit;
            // In reference mode the boxes stay in their design-unit frame; scale them to screen
            // pixels here, once, so the picture, its scrollbars and its click targets agree.
            if (GraphRefMode)
            {
                foreach (var msKey in Boxes.Keys.ToList())
                {
                    var mb = Boxes[msKey];
                    MsaglRefBoxes[msKey] = new Rectangle((int)Math.Round(mb.X * MsaglRefScale), (int)Math.Round(mb.Y * MsaglRefScale),
                        (int)Math.Round(mb.Width * MsaglRefScale), (int)Math.Round(mb.Height * MsaglRefScale));
                }
                Boxes = new Dictionary<int, Rectangle>(MsaglRefBoxes);
            }
            int bottom = Boxes.Values.Count == 0 ? 0 : Boxes.Values.Max(r => r.Bottom);
            if (GraphRefMode) bottom = msCanvasH;
            if (GraphRefMode)
                MsaglRefCanvasHeight = Math.Max(msCanvasH,
                    Boxes.Count == 0 ? 0 : Boxes.Values.Max(r => r.Bottom));
            var msNeeded = new Size(msCanvas, Math.Max(0, bottom + S(14)));
            if (AutoScrollMinSize != msNeeded) AutoScrollMinSize = msNeeded;
            ForceBars(msNeeded);
            return;
        }

        var items = Items.Select(n => n with { Level = Math.Max(0, n.Level) }).ToList();
        var byBit = items.ToDictionary(n => n.Bit);

        // Step one: one row per level. An arrow that crosses other rows keeps no space for itself: its
        // line runs down through the free space between the boxes, which step six picks, and a row too
        // wide for the panel is split into bands in step four. The rows start as just the buildings, and
        // every arrow says which boxes point to which, which is what the ordering and the pulling of
        // steps two and five aim a box at.
        var rows = new SortedDictionary<int, List<int>>();
        var before = new Dictionary<int, List<int>>();
        var after = new Dictionary<int, List<int>>();

        void Join(int from, int to)
        {
            if (!before.TryGetValue(to, out var list)) before[to] = list = new List<int>();
            list.Add(from);
            if (!after.TryGetValue(from, out var other)) after[from] = other = new List<int>();
            other.Add(to);
        }

        foreach (var n in items)
        {
            if (!rows.TryGetValue(n.Level, out var list)) rows[n.Level] = list = new List<int>();
            if (!list.Contains(n.Bit)) list.Add(n.Bit);
        }
        var routes = new List<(int From, int To)>();
        foreach (var (from, to) in Edges)
        {
            if (!byBit.TryGetValue(from, out var a) || !byBit.TryGetValue(to, out var b) || b.Level <= a.Level) continue;
            Join(from, to);
            routes.Add((from, to));
        }
        var levels = rows.Keys.ToList();

        // Step two: order each row by the average place of the boxes it is joined to, sweeping downwards and
        // A box with nothing joined to it keeps the place it already has. If two boxes ever do share a
        // row they are held as one unit through every sweep, so the averaging can never split them and
        // their sideways arrow stays the short run it was meant to be.
        var place = new Dictionary<int, double>();
        foreach (var list in rows.Values)
            for (int i = 0; i < list.Count; i++) place[list[i]] = i;

        double NeighbourPlace(int id, bool downwards)
        {
            var joined = downwards ? before : after;
            if (!joined.TryGetValue(id, out var list) || list.Count == 0) return double.MaxValue;
            double total = 0;
            int found = 0;
            foreach (var other in list)
                if (place.TryGetValue(other, out var where)) { total += where; found++; }
            return found == 0 ? double.MaxValue : total / found;
        }

        var pairUp = new Dictionary<int, int>();
        foreach (var (from, to) in Edges)
            if (byBit.TryGetValue(from, out var qa) && byBit.TryGetValue(to, out var qb) && qa.Level == qb.Level
                && !pairUp.ContainsKey(from))
                pairUp[from] = to;

        for (int pass = 0; pass < 4; pass++)
        {
            bool downwards = pass % 2 == 0;
            for (int i = 0; i < levels.Count; i++)
            {
                int level = downwards ? levels[i] : levels[levels.Count - 1 - i];
                var row = rows[level];
                var units = new List<List<int>>();
                var used = new HashSet<int>();
                foreach (var id in row)
                    if (!used.Contains(id) && pairUp.TryGetValue(id, out var up) && row.Contains(up) && used.Add(up))
                    {
                        used.Add(id);
                        units.Add(new List<int> { id, up });
                    }
                foreach (var id in row)
                    if (!used.Contains(id)) { used.Add(id); units.Add(new List<int> { id }); }

                double UnitOrder(List<int> unit)
                {
                    double total = 0;
                    int found = 0;
                    foreach (var m in unit)
                    {
                        double v = NeighbourPlace(m, downwards);
                        if (v != double.MaxValue) { total += v; found++; }
                    }
                    return found == 0 ? double.MaxValue : total / found;
                }

                var kept = new List<int>(row.Count);
                foreach (var unit in units.OrderBy(u => UnitOrder(u)).ThenBy(u => u.Min(m => place[m])))
                    kept.AddRange(unit);
                rows[level] = kept;
                for (int k = 0; k < kept.Count; k++) place[kept[k]] = k;
            }
        }

        // Step three: measure every box. A box is the checkbox plus the name, so the picture is wide
        // enough for a tick without covering the first letters of the building.
        int pad = S(6), gapX = S(14), marginX = S(16), headroom = S(14);
        int checkW = CheckSize() + S(6);
        var wide = new Dictionary<int, int>();
        var tall = new Dictionary<int, int>();
        foreach (var list in rows.Values)
            foreach (var id in list)
            {
                var n = byBit[id];
                var face = n.Picked ? BoldFace ?? Font : Font;
                var size = TextRenderer.MeasureText(n.Name, face, new Size(0, 0),
                    TextRendererFlags(n.Picked));
                wide[id] = Math.Max(S(64), size.Width + checkW + 2 * pad);
                tall[id] = Math.Max(S(24), size.Height + 2 * pad);
            }
            // One width for every real box, the way the rule-book charts draw them. A chain of buildings
            // then stacks into a straight vertical column by itself: the pull of step two aims each box at
            // its parent's middle and, with equal widths, the middles already line up. Different names
            // still set their own heights, which is how a two-line name stays readable.
            int uniform = 0;
            foreach (var (id, wd) in wide)
                if (byBit.ContainsKey(id) && wd > uniform) uniform = wd;
            foreach (var id in wide.Keys.ToList())
                if (byBit.ContainsKey(id)) wide[id] = uniform;

        // Step four: group the boxes by kind, and band the wide stages.
        // A pair unit belongs to the kind of its first real box, and runs of units of one kind become
        // blocks. The blocks are put in the order the positions of step two pull at, with a block that
        // nothing points at keeping its place among the unpointed blocks, so the lines still run as
        // straight as they can while one colour stays in one piece. Blocks are then packed into bands as
        // wide as the panel, a block being cut when it cannot fit; a pair itself is never cut. The bands
        // of one level stack one under another, which is how a wide stage of the tree keeps the picture
        // inside the panel instead of running it out to a sideways bar.
        var pairNeighbour = new Dictionary<int, int>();
        foreach (var (from, to) in pairUp)
        {
            pairNeighbour[from] = to;
            if (!pairNeighbour.ContainsKey(to)) pairNeighbour[to] = from;
        }

        int KindOfUnit(List<int> unit) => (int)byBit[unit[0]].Kind;
        int UnitWidth(List<int> unit)
        {
            int total = 0;
            foreach (var m in unit) total += wide[m];
            return total + gapX * (unit.Count - 1);
        }

        // A band is only worth cutting when two boxes really fit side by side. Below that a cut leaves
        // one box to a band, and an arrow that skips such a band has nowhere to go round the box in it,
        // so the whole level stays on one row and the picture is scrolled sideways instead.
        int room = LayoutWidth - 2 * marginX;
        int avail = room < 2 * uniform + gapX ? int.MaxValue / 4 : room;
        var bandOf = new Dictionary<int, int>();
        var newRows = new SortedDictionary<int, List<int>>();
        int bandNo = 0;
        foreach (var level in levels)
        {
            var row = rows[level];
            var units = new List<List<int>>();
            var usedU = new HashSet<int>();
            for (int k = 0; k < row.Count; k++)
                if (!usedU.Contains(row[k]))
                {
                    var unit = new List<int> { row[k] };
                    usedU.Add(row[k]);
                    if (pairNeighbour.TryGetValue(row[k], out var mate) && !usedU.Contains(mate)
                        && row.IndexOf(mate) == k + 1) { unit.Add(mate); usedU.Add(mate); k++; }
                    units.Add(unit);
                }

            var blocks = new List<(int Kind, List<List<int>> Members)>();
            foreach (var unit in units)
            {
                int kind = KindOfUnit(unit);
                if (blocks.Count > 0 && blocks[blocks.Count - 1].Kind == kind)
                    blocks[blocks.Count - 1].Members.Add(unit);
                else blocks.Add((kind, new List<List<int>> { unit }));
            }
            var pulled = new List<(double At, List<List<int>> Members)>();
            foreach (var block in blocks)
            {
                double total = 0;
                int found = 0;
                foreach (var unit in block.Members)
                    foreach (var m in unit)
                    {
                        double down = NeighbourPlace(m, true), up = NeighbourPlace(m, false);
                        double v = down == double.MaxValue ? up : down;
                        if (v != double.MaxValue) { total += v; found++; }
                    }
                pulled.Add((found == 0 ? double.MaxValue : total / found, block.Members));
            }
            var ordered = pulled
                .OrderBy(p => p.At == double.MaxValue ? 1 : 0)
                .ThenBy(p => p.At == double.MaxValue ? 0.0 : p.At)
                .ToList();

            List<int> band = new();
            int width = -gapX, unitsAt = 0, cut = -1;
            void FlushBand()
            {
                if (band.Count > 0) newRows[bandNo] = band;
                bandNo++;
                band = new List<int>();
                width = -gapX; unitsAt = 0; cut = -1;
            }
            foreach (var pulledBlock in ordered)
                foreach (var unit in pulledBlock.Members)
                {
                    bool pairUnit = unit.Count > 1;
                    if (unitsAt > 0 && width + gapX + UnitWidth(unit) > avail && (!pairUnit || unitsAt > cut))
                        FlushBand();
                    band.AddRange(unit);
                    foreach (var m in unit) bandOf[m] = bandNo;
                    width += gapX + UnitWidth(unit);
                    unitsAt++;
                    if (pairUnit) cut = unitsAt;
                }
            FlushBand();
        }
        rows = newRows;
        levels = rows.Keys.ToList();

        // Everything from here on turns the order of a row into boxes and arrows, so it is kept together
        // in one place: step seven needs to try another order and see the picture that order gives. The
        // empty band between two rows only ever carries sideways runs that are allowed to lie on one
        // another, so one height fits every band. Nothing below changes which building may be built
        // after which, so the arrows say the same thing whichever way the rows are ordered, and only
        // where the lines go is decided again.
        int gapBand = S(28);
        void Place()
        {
            // Step five: where each box sits inside its row. Step two only decided the order; here every box is
            // pulled under the middle of the boxes that point to it, and a box with nothing pointing to it keeps
            // the place it has. Two boxes that want the same place are sorted out one at a time: the first keeps
            // what it asked for and the next starts just clear of it, and afterwards a box is only ever moved
            // left, never right, so a push is never passed along the row. That is what makes a chain of
            // buildings into one vertical column, with a straight drop for the arrow in it. Two boxes that ever
            // do share a row are moved, measured and packed as one whole, so they never drift apart and their
            // arrow stays the short run across the gap between them.
            var cellsOfRow = new Dictionary<int, List<List<int>>>();
            foreach (var level in levels)
            {
                var row = rows[level];
                var cells = new List<List<int>>();
                for (int k = 0; k < row.Count; k++)
                {
                    var cell = new List<int> { row[k] };
                    if (pairNeighbour.TryGetValue(row[k], out var mate) && k + 1 < row.Count && row[k + 1] == mate)
                    { cell.Add(mate); k++; }
                    cells.Add(cell);
                }
                cellsOfRow[level] = cells;
            }

            var left = new Dictionary<int, int>();

            int CellWide(List<int> cell)
            {
                int total = 0;
                for (int k = 0; k < cell.Count; k++) total += wide[cell[k]] + (k > 0 ? gapX : 0);
                return total;
            }

            void PutCell(List<int> cell, int at)
            {
                foreach (var m in cell) { left[m] = at; at += wide[m] + gapX; }
            }

            int CellWant(List<int> cell, bool downwards)
            {
                var joined = downwards ? before : after;
                int total = 0, found = 0;
                foreach (var m in cell)
                    if (joined.TryGetValue(m, out var list))
                        foreach (var other in list)
                            if (left.TryGetValue(other, out var where) && wide.TryGetValue(other, out var otherWidth))
                            { total += where + otherWidth / 2; found++; }
                if (found == 0) return left[cell[0]];
                return Math.Max(marginX, total / found - CellWide(cell) / 2);
            }

            foreach (var level in levels)
            {
                int x = marginX;
                foreach (var cell in cellsOfRow[level])
                {
                    PutCell(cell, x);
                    x += CellWide(cell) + gapX;
                }
            }

            for (int pass = 0; pass < 6; pass++)
            {
                bool downwards = pass % 2 == 0;
                for (int i = 0; i < levels.Count; i++)
                {
                    int level = downwards ? levels[i] : levels[levels.Count - 1 - i];
                    var list = cellsOfRow[level];
                    var want = list.Select(cell => CellWant(cell, downwards)).ToArray();
                    // A band was chosen in step four because its boxes fit the panel side by side, so the
                    // pull may ask for places but may not spread a band past that width: the picture is
                    // meant to grow taller, not wider. The last box of a band therefore has a furthest
                    // place, and every box before it a furthest place that still leaves room for the boxes
                    // after it. A band that is wider than the panel even when packed tight - one very long
                    // name, or a panel too narrow for two boxes - keeps its own packed width instead.
                    var suffix = new int[list.Count];
                    for (int k = list.Count - 1; k >= 0; k--)
                        suffix[k] = CellWide(list[k]) + (k + 1 < list.Count ? gapX + suffix[k + 1] : 0);
                    int rightEdge = marginX + Math.Max(avail, suffix[0]);
                    var at = new int[list.Count];
                    for (int k = 0; k < list.Count; k++)
                    {
                        int lower = k == 0 ? marginX : at[k - 1] + CellWide(list[k - 1]) + gapX;
                        int further = rightEdge - suffix[k];
                        at[k] = Math.Min(Math.Max(want[k], lower), Math.Max(lower, further));
                    }
                    for (int k = list.Count - 1; k >= 0; k--)
                    {
                        int lower = k == 0 ? marginX : at[k - 1] + CellWide(list[k - 1]) + gapX;
                        int slack = k == list.Count - 1 ? rightEdge - suffix[k]
                            : Math.Min(rightEdge - suffix[k], at[k + 1] - CellWide(list[k]) - gapX);
                        at[k] = Math.Min(Math.Max(want[k], lower), Math.Max(lower, slack));
                    }
                    for (int k = 0; k < list.Count; k++) PutCell(list[k], at[k]);
                }
            }

            // The picture is centred as a whole, not row by row: centring each row on its own is what pulled
            // a vertical chain apart into a zigzag. The real boxes are what gets centred, and the picture is
            // never made narrower than the panel, which is what keeps a centred picture centred when a
            // vertical bar appears.
            var middle = new Dictionary<int, int>();
            int minAll = int.MaxValue, maxAll = int.MinValue, minReal = int.MaxValue, maxReal = int.MinValue;
            foreach (var list in rows.Values)
                foreach (var id in list)
                {
                    int edgeRight = left[id] + wide[id];
                    minAll = Math.Min(minAll, left[id]);
                    maxAll = Math.Max(maxAll, edgeRight);
                    middle[id] = left[id] + wide[id] / 2;
                    if (byBit.ContainsKey(id))
                    {
                        minReal = Math.Min(minReal, left[id]);
                        maxReal = Math.Max(maxReal, edgeRight);
                    }
                }
            int canvas = LayoutWidth;
            if (maxAll - minAll + 2 * marginX > canvas) canvas = maxAll - minAll + 2 * marginX;
            int shift = (canvas - (maxReal - minReal)) / 2 - minReal;
            if (minAll + shift < 0) shift = -minAll;
            if (maxAll + shift + marginX > canvas) canvas = maxAll + shift + marginX;
            CanvasWidth = canvas;

            var topOfBand = new Dictionary<int, int>();
            var heightOfBand = new Dictionary<int, int>();
            int rowTop = headroom;
            for (int i = 0; i < levels.Count; i++)
            {
                int band = levels[i];
                if (i > 0) rowTop += gapBand;
                int height = 0;
                foreach (var id in rows[band]) height = Math.Max(height, tall[id]);
                foreach (var id in rows[band])
                {
                    middle[id] += shift;
                    if (byBit.ContainsKey(id))
                        Boxes[id] = new Rectangle(left[id] + shift, rowTop, wide[id], height);
                }
                topOfBand[band] = rowTop;
                heightOfBand[band] = height;
                rowTop += height;
            }

            int bottom = topOfBand[levels[levels.Count - 1]] + heightOfBand[levels[levels.Count - 1]];

            // How many boxes an upright line at one x runs through between two heights. Touching a top or a
            // bottom edge is not crossing, so the box a line starts from and the one it ends at are never
            // counted against it. Zero means the way down is clear.
            int CrossedDown(int x, int fromY, int toY)
            {
                var a = new Point(x, fromY);
                var b = new Point(x, toY);
                int crossed = 0;
                foreach (var r in Boxes.Values)
                    if (ThroughBox(a, b, r)) crossed++;
                return crossed;
            }

            // Places in one row where a line may come down without touching a box: the middle of the space
            // between two neighbouring boxes, and the space at either end of the row. A space too narrow for a
            // line is never offered, so a line never ends up scraping the side of a box.
            List<int> GapPlaces(int level)
            {
                var places = new List<int>();
                if (!rows.TryGetValue(level, out var list)) return places;
                var run = list.Where(id => Boxes.ContainsKey(id)).Select(id => Boxes[id]).OrderBy(r => r.X).ToList();
                if (run.Count == 0) return places;
                int least = S(8);
                for (int i = 0; i + 1 < run.Count; i++)
                {
                    int from = run[i].Right, until = run[i + 1].X;
                    if (until - from > least) places.Add((from + until) / 2);
                }
                if (run[0].X - marginX > least) places.Add((marginX + run[0].X) / 2);
                int lastRight = run[run.Count - 1].Right;
                if (CanvasWidth - marginX - lastRight > least) places.Add((lastRight + CanvasWidth - marginX) / 2);
                return places;
            }

            // Step six: the fewest turns there can be. Two boxes that ever share a band are joined by one
            // straight sideways run in the gap between them. Every other arrow leaves one box straight down
            // and on its way to the box below crosses only the bands in between. Each band it crosses has
            // free space between its boxes, so the line turns in the empty band above and comes down
            // through that space; where several places are clear it takes the nearest, which keeps the
            // turns few and makes lines that come out alike simply coincide. A band that offers nothing
            // clear takes the place crossing the fewest boxes, and step seven reorders the rows until a
            // clear one appears.
            //
            // The boxes and the arrows belong to the order being tried, so a new try starts from nothing:
            // leaving the lines of the try before on the picture is what made the picture look tangled.
            ArrowPaths = new List<List<Point>>();
            ArrowFills = new List<string?>();
            foreach (var (from, to) in routes)
            {
                var path = new List<Point>();
                if (Boxes.TryGetValue(from, out var boxFrom) && Boxes.TryGetValue(to, out var boxTo))
                {
                    int startX = boxFrom.X + boxFrom.Width / 2, endX = boxTo.X + boxTo.Width / 2;
                    if (boxFrom.Y == boxTo.Y)
                    {
                        int y = boxFrom.Y + boxFrom.Height / 2;
                        if (boxTo.X >= boxFrom.X) { path.Add(new Point(boxFrom.Right - 1, y)); path.Add(new Point(boxTo.X, y)); }
                        else { path.Add(new Point(boxFrom.X, y)); path.Add(new Point(boxTo.Right - 1, y)); }
                    }
                    else
                    {
                        path.Add(new Point(startX, boxFrom.Bottom));
                        int runX = startX, runY = boxFrom.Bottom;
                        int bandFrom = bandOf[from], bandTo = bandOf[to];
                        // Down is walked a band at a time. The space between a band's boxes is free, and
                        // the line goes sideways in the empty band above it and down through that space.
                        // A place is taken only when the whole part below it is clear, and of the clear
                        // places the nearest is taken, so the line turns as seldom as it can. Where
                        // nothing is clear the place that crosses the fewest boxes is taken, and step
                        // seven moves the row order until a clear one appears.
                        for (int band = bandFrom + 1; band < bandTo; band++)
                        {
                            int above = topOfBand[band] - gapBand / 2;
                            int below = topOfBand[band + 1] - gapBand / 2;
                            if (below <= runY) continue;
                            int fromY = Math.Max(runY, above);
                            var free = new List<int> { runX };
                            free.AddRange(GapPlaces(band));
                            int chosen = runX, fewest = int.MaxValue;
                            foreach (int x in free.Distinct().OrderBy(x => Math.Abs(x - runX)))
                            {
                                int crossed = CrossedDown(x, fromY, below);
                                if (crossed == 0) { chosen = x; break; }
                                if (crossed < fewest) { fewest = crossed; chosen = x; }
                            }
                            if (chosen != runX)
                            {
                                path.Add(new Point(runX, fromY));
                                path.Add(new Point(chosen, fromY));
                                runX = chosen;
                            }
                            path.Add(new Point(runX, below));
                            runY = below;
                        }
                        // The last turn is made in the empty band above the box the arrow points at,
                        // which is why the drop into that box can never cross anything.
                        int closeY = topOfBand[bandTo] - gapBand / 2;
                        path.Add(new Point(runX, closeY));
                        path.Add(new Point(endX, closeY));
                        path.Add(new Point(endX, boxTo.Top));
                    }
                }
                ArrowPaths.Add(path);
                ArrowFills.Add(FillOf(from));
            }

            var needed = new Size(canvas, Math.Max(0, bottom + headroom));
            // Writing the scroll size makes Windows move the scroll thumb, so writing it when nothing changed is
            // what makes a thumb being dragged jump around. Only write it when the picture really changed size.
            if (AutoScrollMinSize != needed) AutoScrollMinSize = needed;
        ForceBars(needed);
        }

        // The rows as they stand are handed to the measuring below, which reads them from these
        // three fields. A trial swap only changes the order inside a row, which is the same list, so
        // handing them over once here is enough for every weighing that follows.
        Levels = levels;
        Rows = rows;
        NodesByBit = byBit;
        Place();

        // What makes a picture good is weighed in one place, Weigh. An arrow running through the middle
        // of a box is never accepted, so any order that avoids them beats one that has them; after that
        // keeping the boxes of one kind together comes first, because the colour grouping is what the
        // picture is read by; after that fewer crossings, which are drawn with a small hop where they do
        // happen; and only then fewer turns. One broken colour group is worth as much as all the
        // crossings a band could hold, and more than any number of turns.
        static ulong Weigh((int ThroughBoxes, int KindChanges, int Crossings, int Turns, List<string> Faults) picture)
            => ((ulong)(uint)picture.ThroughBoxes << 48) | ((ulong)(uint)picture.KindChanges << 32)
               | ((ulong)(uint)picture.Crossings << 16) | (uint)picture.Turns;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var paired = new HashSet<int>(pairUp.Keys);
        foreach (var other in pairUp.Values) paired.Add(other);
        ulong best = Weigh(MeasurePicture());
        // Trying a swap redraws the picture in the new order, and undoing the swap only puts the order back;
        // the boxes and arrows would then belong to the order that was tried and thrown away. This says
        // whether what is on the screen is the order it should be, so the last thing step seven does, when
        // it is not, is to draw the best order once more.
        bool placed = true;
        while (true)
        {
            bool improved = false;
            foreach (var level in levels)
            {
                var row = rows[level];
                for (int k = 0; k + 1 < row.Count; k++)
                {
                    if (paired.Contains(row[k]) || paired.Contains(row[k + 1])) continue;
                    (row[k], row[k + 1]) = (row[k + 1], row[k]);
                    Place();
                    ulong now = Weigh(MeasurePicture());
                    if (now < best)
                    {
                        best = now;
                        improved = true;
                        placed = true;
                    }
                    else
                    {
                        (row[k], row[k + 1]) = (row[k + 1], row[k]);
                        placed = false;
                    }
                }
                if (clock.ElapsedMilliseconds > 100) break;
            }
            if (!improved || clock.ElapsedMilliseconds > 100) break;
        }
        if (!placed) Place();
        // A swap may be taken back if the picture it makes does not weigh better, so the last thing done
        // here when it was is to draw the best order once more. Swaps are judged by the same Weigh as
        // everything else, so they can never quietly break the colour grouping that step four built:
        // moving one box out of its kind costs the same as some sixty-five thousand crossings would.
    }
    /// <summary>Measure the picture as it now stands: how many arrows run through a box, how often they
    /// turn, and how many times one runs straight across the middle of another. The same three numbers are
    /// what the layout is judged by while it is being worked out, and what a test reads afterwards, so the
    /// picture is weighed in exactly one place. A point is left out when the one before it is the same,
    /// because a line that stops and goes on again has no corner there. Every part of every arrow is kept
    /// with the arrow it belongs to, and the lines are all either flat or upright, so a crossing is one
    /// upright part meeting one flat part well inside both of them: meeting at an end is a joint, which the
    /// picture means to have, and an arrow meeting itself is not two arrows meeting.</summary>
    private (int ThroughBoxes, int KindChanges, int Crossings, int Turns, List<string> Faults) MeasurePicture()
    {
        var drawn = NormalizeArrowPaths(0, 0);
        var placed = Boxes.Values.ToList();
        var faults = new List<string>();

        // An arrow through the middle of a box is the one thing never accepted, and it is reported by name
        // so a test says which box it was.
        int throughBoxes = 0, turns = 0;
        for (int d = 0; d < drawn.Count; d++)
        {
            var path = drawn[d];
            for (int i = 0; i + 1 < path.Count; i++)
                if (path[i].X != path[i + 1].X && path[i].Y != path[i + 1].Y)
                    faults.Add("arrow_part_is_diagonal seg " + path[i].X + "," + path[i].Y + " to " + path[i + 1].X + "," + path[i + 1].Y);
            for (int i = 0; i + 1 < path.Count; i++)
                foreach (var r in placed)
                    if (ThroughBox(path[i], path[i + 1], r))
                    {
                        throughBoxes++;
                        var bit = Boxes.First(kv => kv.Value == r).Key;
                        faults.Add("arrow_through_a_box box " + bit + " (" + r.X + "," + r.Y + ") seg "
                            + path[i].X + "," + path[i].Y + " to " + path[i + 1].X + "," + path[i + 1].Y);
                        break;
                    }
            for (int i = 1; i + 1 < path.Count; i++)
                if ((path[i - 1].X == path[i].X) != (path[i].X == path[i + 1].X)) turns++;
        }

        // A box of one colour next to a box of another is where the eye has to jump. Only neighbours inside
        // one row count; a row that holds nothing is weighed by the next line, and the order of the rows
        // themselves is not a colour change.
        int kindChanges = 0;
        if (Rows != null && NodesByBit != null && Levels != null)
            foreach (var level in Levels)
            {
                var row = Rows[level];
                int prev = -1;
                for (int k = 0; k < row.Count; k++)
                {
                    if (!NodesByBit.TryGetValue(row[k], out var node)) continue;
                    int kind = (int)node.Kind;
                    if (prev >= 0 && kind != prev) kindChanges++;
                    prev = kind;
                }
            }

        int crossings = CrossingHops(BuildSegments(drawn)).Count;
        return (throughBoxes, kindChanges, crossings, turns, faults);
    }


    // The bars AutoScroll brings up only appear when the content overflows, and they vanish again the
    // moment it does not - the picture looked cut off at the bottom right with nothing to drag. These
    // keep both bars visible whenever the picture is bigger than the panel, whatever AutoScroll thinks.
    private bool AlwaysHScroll, AlwaysVScroll;
    private void ForceBars(Size needed)
    {
        int w = ClientSize.Width, h = ClientSize.Height;
        var wantH = new Size(Math.Max(0, needed.Width - w), 0);
        var wantV = new Size(0, Math.Max(0, needed.Height - h));
        bool nh = needed.Width > w, nv = needed.Height > h;
        if (nh == AlwaysHScroll && nv == AlwaysVScroll) return;
        AlwaysHScroll = nh; AlwaysVScroll = nv;
        ApplyForcedBars();
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        // WM_HSCROLL = 0x0114, WM_VSCROLL = 0x0115: AutoScroll turns the bars off again as soon as it
        // recomputes its scroll area, so the flags are put back right after each of those messages.
        if ((m.Msg == 0x0114 || m.Msg == 0x0115) && (AlwaysHScroll || AlwaysVScroll))
            ApplyForcedBars();
    }

    private void ApplyForcedBars()
    {
        const int GWL_STYLE = -16, WS_HSCROLL = 0x00100000, WS_VSCROLL = 0x00200000;
        var old = GetWindowLong(Handle, GWL_STYLE);
        var style = old;
        if (AlwaysHScroll) style |= WS_HSCROLL; else style &= ~WS_HSCROLL;
        if (AlwaysVScroll) style |= WS_VSCROLL; else style &= ~WS_VSCROLL;
        if (style != old)
        {
            SetWindowLong(Handle, GWL_STYLE, style);
            ResizeScrollBars();
        }
    }

    private void ResizeScrollBars()
    {
        const int SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOZORDER = 0x0004,
                  SWP_FRAMECHANGED = 0x0020, SWP_NOACTIVATE = 0x0010;
        SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0,
            SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_FRAMECHANGED | SWP_NOACTIVATE);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int X, int Y, int cx, int cy, uint uFlags);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        DrawPicture(e.Graphics, AutoScrollPosition.X, AutoScrollPosition.Y);
    }

    /// <summary>The flags every piece of text in the picture uses. The bold face, not the flags, is what sets
    /// a picked box apart, so the two are kept apart here rather than pretending the flags do more.</summary>
    private static TextFormatFlags TextRendererFlags(bool picked) =>
        TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

    /// <summary>Put the picture onto a graphics object. The scroll position is added to every coordinate by
    /// hand. Boxes and lines are GDI+, which would follow a Graphics transform, but the words are drawn with
    /// GDI, which does not: with a transform the boxes moved when the picture was scrolled and the words
    /// stayed where they were.</summary>
    private void DrawPicture(Graphics g, int dx, int dy)
    {
        if (GraphRefMode && EngineIsMsagl)
        {
            DrawPictureReference(g, dx, dy);
            return;
        }
        if (Items.Count == 0)
        {
            var area = new Rectangle(S(12), S(10), Math.Max(S(60), ClientSize.Width - S(24)), S(80));
            TextRenderer.DrawText(g, EmptyText, Font, area, OffColour,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return;
        }
        int pad = S(6), side = CheckSize();

        // The lines are normalised once with the scroll offset folded in, so the picture, the crossings
        // between them and the hops over those crossings all share one set of screen coordinates.
        // Folding the offset in here, instead of adding it to the boxes and leaving the lines out, is
        // what keeps the lines stuck to their boxes while the picture is scrolled. Weighing on the exact
        // points that get drawn is still what tells a crossing apart from a joint.
        var drawn = NormalizeArrowPaths(dx, dy);
        var parts = BuildSegments(drawn);
        var hopsOf = new List<List<Point>>(drawn.Count);
        for (int n = 0; n < drawn.Count; n++) hopsOf.Add(new List<Point>());
        foreach (var cross in CrossingHops(parts))
            hopsOf[cross.OnArrow].Add(new Point(cross.X, cross.Y));
        // Work out first where every arrow will really draw its arcs, then let every flat line break
        // at those places: two arrows can lie along one stretch of line, and if only the one whose
        // crossing it is breaks, the other still paints a solid line through the arc. Only the arrow
        // the crossing belongs to draws the arc itself, so one arc stays exactly one arc.
        int hopR = Math.Max(3, S(4));
        var ownArcs = new List<List<Point>>(drawn.Count);
        var allArcs = new List<Point>();
        for (int i = 0; i < drawn.Count; i++)
        {
            var at = PlanArcPositions(drawn[i], hopsOf[i], hopR);
            ownArcs.Add(at);
            foreach (var a in at)
                if (!allArcs.Any(o => o.X == a.X && o.Y == a.Y)) allArcs.Add(a);
        }
        LastDrawnArcs.Clear();
        foreach (var a in allArcs) LastDrawnArcs.Add((a.X, a.Y, hopR));
        // Where two arrows truly meet at a point the dot says so: a shared start where siblings fork,
        // an elbow where one arrow turns and the other runs on, or a T where one ends on the middle
        // of the other. These are the "actual intersections" of the picture, drawn as a point so a
        // joint never reads like the pass-through crossings, which hop instead of joining. A point
        // that already hops is not a joint and gets no dot.
        int dotR = Math.Max(2, hopR - 2);
        var dots = FindJoints(drawn).Where(j => !allArcs.Any(a => a.X == j.X && a.Y == j.Y)).ToList();
        LastDrawnDots.Clear();
        foreach (var j in dots) LastDrawnDots.Add((j.X, j.Y, dotR));
        for (int i = 0; i < ArrowPaths.Count; i++)
            Arrow(g, drawn[i], ownArcs[i], allArcs, ArrowFills[i]);
        foreach (var n in Items)
        {
            if (!Boxes.TryGetValue(n.Bit, out var box)) continue;
            var r = new Rectangle(box.X + dx, box.Y + dy, box.Width, box.Height);
            // The fill says what kind of building this is and nothing else; the box inside it is a checkbox,
            // which is what says whether it stands in the save. The picked box keeps a thick dark edge so it
            // can still be found after a click.
            g.FillRectangle(BrushOf(n), r);
            using var edge = new Pen(n.Picked ? PickColour : PenOf(n),
                n.Picked ? Math.Max(2, S(2)) : Math.Max(1, S(1)));
            g.DrawRectangle(edge, r.X, r.Y, r.Width - 1, r.Height - 1);

            var check = new Rectangle(r.X + pad, r.Y + (r.Height - side) / 2, side, side);
            g.FillRectangle(CheckFaceBrush, check);
            g.DrawRectangle(CheckEdgePen, check.X, check.Y, check.Width - 1, check.Height - 1);
            if (n.Built)
            {
                // A tick drawn by hand rather than a font glyph, so it is the same size at every DPI and
                // needs nothing from the text stack.
                using var mark = new Pen(Color.FromArgb(20, 90, 30), Math.Max(2f, side / 6f))
                { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                var markPoints = new[]
                {
                    new Point(check.X + side / 5, check.Y + side / 2),
                    new Point(check.X + side * 2 / 5, check.Y + side * 3 / 4),
                    new Point(check.X + side * 4 / 5, check.Y + side / 5),
                };
                g.DrawLines(mark, markPoints);
            }
            var text = new Rectangle(check.Right + S(6), r.Y, Math.Max(0, r.Right - pad - (check.Right + S(6))), r.Height);
            TextRenderer.DrawText(g, n.Name, n.Picked ? BoldFace ?? Font : Font, text,
                SystemColors.WindowText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextRendererFlags(n.Picked));
        }
        // The dots go on last, above everything: a joint sits where one line meets another, and that
        // point is often the edge of a box. Drawn before the boxes, every such dot was buried to half
        // a circle under the fill; drawn after, it stays the whole point the picture means to say.
        foreach (var j in dots)
            g.FillEllipse(Brushes.Black, j.X - dotR, j.Y - dotR, 2 * dotR, 2 * dotR);
    }

    /// <summary>Draw the picture the way the reference program does: every edge is painted as MSAGL routed
    /// it, in the colour of the building it leaves from, with an open V arrowhead at the tip; then the boxes
    /// go on top. No hop arcs, no joint dots, and nothing trimmed or flattened first.</summary>
    private void DrawPictureReference(Graphics g, int dx, int dy)
    {
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        ItemsStatic.Clear();
        foreach (var n in Items) ItemsStatic[n.Bit] = n;
        for (int i = 0; i < MsaglRefCurves.Count; i++)
            DrawEdgeReference(g, MsaglRefCurves[i], dx, dy);
        const float referenceScale = 1.25f;
        int pad = (int)Math.Round(10 * referenceScale), side = (int)Math.Round(16 * referenceScale);
        using var referenceFont = new Font("Arial", 14.5f * referenceScale, FontStyle.Bold, GraphicsUnit.Pixel);
        foreach (var n in Items)
        {
            if (!MsaglRefBoxes.TryGetValue(n.Bit, out var box)) continue;
            var r = new Rectangle(box.X + dx, box.Y + dy, box.Width, box.Height);
            g.FillRectangle(BrushOf(n), r);
            using var edge = new Pen(n.Picked ? PickColour : PenOf(n),
                n.Picked ? Math.Max(2, S(2)) : Math.Max(1, S(1)));
            g.DrawRectangle(edge, r.X, r.Y, r.Width - 1, r.Height - 1);
            var check = new Rectangle(r.X + pad, r.Y + (r.Height - side) / 2, side, side);
            g.FillRectangle(CheckFaceBrush, check);
            g.DrawRectangle(CheckEdgePen, check.X, check.Y, check.Width - 1, check.Height - 1);
            if (n.Built)
            {
                using var mark = new Pen(Color.FromArgb(20, 90, 30), Math.Max(2f, side / 6f))
                { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                var markPoints = new[]
                {
                    new Point(check.X + side / 5, check.Y + side / 2),
                    new Point(check.X + side * 2 / 5, check.Y + side * 3 / 4),
                    new Point(check.X + side * 4 / 5, check.Y + side / 5),
                };
                g.DrawLines(mark, markPoints);
            }
            int textX = check.Right + (int)Math.Round(8 * referenceScale);
            var text = new Rectangle(textX, r.Y, Math.Max(0, r.Right - textX), r.Height);
            TextRenderer.DrawText(g, n.Name, referenceFont, text,
                SystemColors.WindowText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
    }

    /// <summary>One edge in the reference style: the curve's own segments - straight lines and true Bezier
    /// bends - stroked in the source colour, then an open V at the arrowhead tip like the reference draws.</summary>
    private static void DrawEdgeReference(Graphics g, RefEdgeCurve edge, int dx, int dy)
    {
        var curve = edge.Curve;
        if (curve == null || curve.Length <= 0) return;
        var color = RefEdgeColour(edge.FromBit);
        // The reference program paints the routed curve itself with Skia: a miter-joined stroke of the
        // source colour, and Bezier bends drawn as real curves. GDI+ GraphicsPath takes the same thing -
        // lines go in as line segments, each Bezier as one AddBezier - so an arc keeps its round shape
        // instead of collapsing into the corners of the polyline that used to approximate it.
        using var path = new System.Drawing.Drawing2D.GraphicsPath
        {
            FillMode = System.Drawing.Drawing2D.FillMode.Winding,
        };
        var start = ToScreenRef(curve.Start, dx, dy);
        path.StartFigure();
        path.AddLine(start, start);
        AppendCurveReference(path, curve, dx, dy);
        using var pen = new Pen(color, (float)(2.4 * MsaglRefScale))
        {
            LineJoin = System.Drawing.Drawing2D.LineJoin.Miter,
            MiterLimit = 8f,
        };
        g.DrawPath(pen, path);

        // The arrowhead matches the reference DrawArrowHead: the line stops at the head base and a filled
        // dart - tip, two barbs, an inner notch - points along the curve end direction.
        var tipPt = ToScreenRef(edge.Tip, dx, dy);
        var tail = ToScreenRef(edge.Tail, dx, dy);
        float vx = tipPt.X - tail.X, vy = tipPt.Y - tail.Y;
        float len = (float)Math.Sqrt(vx * vx + vy * vy);
        if (len < 0.01f) return;
        vx /= len; vy /= len;
        float ux = -vy, uy = vx;
        float alen = ArrowLen(edge), ahalf = alen / 2f;
        var baseC = new PointF(tipPt.X - vx * alen, tipPt.Y - vy * alen);
        g.DrawLine(pen, tail, baseC);
        using var dart = new System.Drawing.Drawing2D.GraphicsPath();
        dart.AddPolygon(new[]
        {
            tipPt,
            new PointF(baseC.X + ux * ahalf, baseC.Y + uy * ahalf),
            new PointF(baseC.X + vx * (float)(2.5 * MsaglRefScale), baseC.Y + vy * (float)(2.5 * MsaglRefScale)),
            new PointF(baseC.X - ux * ahalf, baseC.Y - uy * ahalf),
        });
        using var arrowBrush = new SolidBrush(color);
        g.FillPath(arrowBrush, dart);
    }

    // The MSAGL frame maps to the screen through the recorded transform: x grows right, y grows up,
    // so the y of every point is flipped around the layout bounding-box top before the margin shift.
    private static PointF ToScreenRef(Microsoft.Msagl.Core.Geometry.Point p, int dx, int dy)
    {
        double sx = (p.X - MsaglRefBboxLeft) * MsaglRefScale + MsaglRefShiftX;
        double sy = (MsaglRefBboxTop - p.Y) * MsaglRefScale + MsaglRefHeadroom;
        return new PointF((float)sx + dx, (float)sy + dy);
    }

    /// <summary>Walk an MSAGL curve into a GraphicsPath the way the reference program walks it into an
    /// SKPath: compounds recurse, lines and polyline vertices become line segments, Beziers become one
    /// AddBezier each, and an ellipse - rare, only where the router rounds something - is stepped off in
    /// eight pieces like the reference does.</summary>
    private static void AppendCurveReference(System.Drawing.Drawing2D.GraphicsPath path,
        Microsoft.Msagl.Core.Geometry.Curves.ICurve seg, int dx, int dy)
    {
        switch (seg)
        {
        case Microsoft.Msagl.Core.Geometry.Curves.Curve compound:
            foreach (var sub in compound.Segments) AppendCurveReference(path, sub, dx, dy);
            break;
        case Microsoft.Msagl.Core.Geometry.Curves.LineSegment line:
            path.AddLine(path.GetLastPoint(), ToScreenRef(line.End, dx, dy));
            break;
        case Microsoft.Msagl.Core.Geometry.Curves.CubicBezierSegment bez:
            path.AddBezier(ToScreenRef(bez.Start, dx, dy), ToScreenRef(bez.B(1), dx, dy),
                ToScreenRef(bez.B(2), dx, dy), ToScreenRef(bez.B(3), dx, dy));
            break;
        case Microsoft.Msagl.Core.Geometry.Curves.Polyline poly:
            foreach (var q in poly.Skip(1)) path.AddLine(path.GetLastPoint(), ToScreenRef(q, dx, dy));
            break;
        case Microsoft.Msagl.Core.Geometry.Curves.Ellipse el:
            const int steps = 8;
            for (int i = 1; i <= steps; i++)
            {
                double t = el.ParStart + (el.ParEnd - el.ParStart) * i / steps;
                path.AddLine(path.GetLastPoint(), ToScreenRef(el[Math.Min(t, el.ParEnd)], dx, dy));
            }
            break;
        default:
            if (seg != null && seg.Length > 0)
            {
                int n = Math.Max(8, (int)Math.Ceiling(seg.Length / 2.5));
                for (double par = seg.ParStart, st = (seg.ParEnd - seg.ParStart) / n;
                     par <= seg.ParEnd + 1e-9; par += st)
                    path.AddLine(path.GetLastPoint(), ToScreenRef(seg[Math.Min(par, seg.ParEnd)], dx, dy));
            }
            break;
        }
    }

    /// <summary>The colour a reference-mode edge wears: the rule-book fill of the building it leaves from,
    /// exactly as that box is filled. The reference program colours an edge by its source node's class.</summary>
    // The arrowhead length in screen pixels: the distance from where the routed line stops to
    // where the arrow tip sits, both read through the same frame transform the curves use.
    private static float ArrowLen(RefEdgeCurve edge)
    {
        var t = ToScreenRef(edge.Tail, 0, 0);
        var i = ToScreenRef(edge.Tip, 0, 0);
        return (float)Math.Sqrt((i.X - t.X) * (i.X - t.X) + (i.Y - t.Y) * (i.Y - t.Y));
    }

    private static Color RefEdgeColour(int nodeBit) =>
        ItemsStatic.TryGetValue(nodeBit, out var n) ? HexColour(n.FillHex) ?? KindFill[(int)n.Kind] : EdgeOf(Kind.Special);

    // The buildings of the picture that is being drawn, looked up by bit. Reference mode needs it because an
    // edge knows only the bit it starts from, while its colour has to match that box's fill.
    private static readonly Dictionary<int, Node> ItemsStatic = new();



    /// <summary>The arcs the last drawn picture placed: centre point and radius. Only read by tests;
    /// an automatic check uses it to verify in the saved picture that no line runs under an arc.</summary>
    private readonly List<(int X, int Y, int R)> LastDrawnArcs = new();

    /// <summary>The junction dots the last drawn picture placed: centre point and radius. Only read by
    /// tests; an automatic check uses it to verify in the saved picture that each dot is really there.</summary>
    private readonly List<(int X, int Y, int R)> LastDrawnDots = new();

    /// <summary>Hook: name the width the picture should be measured against. The panel's own width is used
    /// otherwise; see TestWidth for why a test has to say it instead.</summary>
    /// <summary>Hook: box positions of the last layout, for a numeric comparison with the reference program.</summary>
    public string TestBoxReport()
    {
        var byBit = Items.ToDictionary(n => n.Bit);
        return string.Join("\\n", Boxes.OrderBy(k => k.Value.Y).ThenBy(k => k.Value.X)
            .Select(kv => kv.Value.X + "," + kv.Value.Y + "," + kv.Value.Width + "," + kv.Value.Height + " " + byBit[kv.Key].Name));
    }

    public void TestPanelWidth(int width)
    {
        TestWidth = width > 0 ? width : null;
        // The width is the whole input of the banding, so naming it has to lay the picture out again:
        // a test that names it after the town was drawn would otherwise look at the picture the tiny
        // width of an unshown panel had produced.
        PlaceBoxes();
        Invalidate();
    }

    /// <summary>Draw the picture into a file of its own at a chosen size and scroll position, which is how a
    /// test looks at the drawing: a control inside a form that was never shown does not paint itself, and
    /// this is also the only way to see the picture as it looks after a bar was dragged.</summary>
    public void TestRender(string? path, int width, int height, int scrollX, int scrollY)
    {
        using var bmp = new Bitmap(Math.Max(1, width), Math.Max(1, height));
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(BackColor);
            DrawPicture(g, -scrollX, -scrollY);
        }
        if (!string.IsNullOrEmpty(path))
            bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    /// <summary>Hook: draw the whole picture, however tall it is, into a file of its own. The reference-mode
    /// shots need this because MSAGL's fixed aspect ratio makes the picture taller than any panel; clipping it
    /// to a window height would hide half of it.</summary>
    public void TestRenderFull(string? path)
    {
        // The routes MSAGL routed can run outside the boxes' own bounds - a line that leaves the root at an
        // angle wanders wide of it - so the picture is measured by everything in it, not just the boxes.
        if (GraphRefMode && EngineIsMsagl)
        {
            // Reference mode draws from the design-space curves, so the picture height comes from the
            // layout instead of the sampled polylines; the lines can run below the lowest box.
            int rw = Math.Max(1, CanvasWidth);
            using var rbmp = new Bitmap(rw, Math.Max(1, MsaglRefCanvasHeight + S(24)));
            using (var rg = Graphics.FromImage(rbmp))
            {
                rg.Clear(BackColor);
                DrawPicture(rg, 0, 0);
            }
            if (!string.IsNullOrEmpty(path))
                rbmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            return;
        }
        int w = Math.Max(1, CanvasWidth);
        int left = Boxes.Count == 0 ? 0 : Math.Min(Boxes.Values.Min(r => r.X), ArrowPaths.SelectMany(p => p.Select(q => q.X)).DefaultIfEmpty(w).Min());
        int right = Boxes.Count == 0 ? w : Math.Max(Boxes.Values.Max(r => r.Right), ArrowPaths.SelectMany(p => p.Select(q => q.X)).DefaultIfEmpty(0).Max());
        int bottom = Boxes.Count == 0 ? 0 : Math.Max(Boxes.Values.Max(r => r.Bottom), ArrowPaths.SelectMany(p => p.Select(q => q.Y)).DefaultIfEmpty(0).Max());
        w = Math.Max(w, right + S(24));
        int h = Math.Max(1, bottom + S(24));
        if (left < 0) w += -left;
        using var bmp = new Bitmap(w, h);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(BackColor);
            DrawPicture(g, Math.Min(0, left), 0);
        }
        if (!string.IsNullOrEmpty(path))
            bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    /// <summary>Hook: name every arc and junction dot the picture places, as "arc x,y,r" and "dot x,y,r"
    /// lines. The picture is drawn into memory at the named size first, so the positions are exactly
    /// the ones a saved picture of the same size holds, and a check can look at each one in that file.</summary>
    public string TestCrossMarks(int width, int height)
    {
        TestRender(null, width, height, 0, 0);
        return string.Join("\n",
            LastDrawnArcs.Select(a => "arc " + a.X + "," + a.Y + "," + a.R).Concat(
            LastDrawnDots.Select(d => "dot " + d.X + "," + d.Y + "," + d.R)));
    }

    /// <summary>Draw one arrow: the lines PlaceBoxes worked out, already moved to where the picture is
    /// scrolled to, with its point at the end of the last part, whichever way that runs: down into a
    /// building below, or sideways into the stage an upgrade turns into. Where an upright line of another
    /// arrow crosses a flat part of this one, the flat line breaks into a lone half-circle over it,
    /// so a crossing reads as a crossing and never as a joint, and no flat line is left running
    /// through an arc even when two arrows lie along one stretch of it.</summary>
    private static void Arrow(Graphics g, List<Point> path, List<Point> ownArcs, List<Point> allArcs, string? fillHex)
    {
        if (path.Count < 2) return;
        var points = path.ToArray();
        if (points.Length < 2) return;
        using var pen = new Pen(fillHex != null ? ControlPaint.Dark(HexColour(fillHex)!.Value, 0.22f) : EdgeOf(Kind.Special), Math.Max(1, S(1)));
        int r = Math.Max(3, S(4));
        // A flat part must not run through an arc that stands on it, so the stretches the arcs
        // occupy are taken away from the line before it is drawn. Those stretches are kept as
        // left-to-right intervals and the line is laid down in the spaces between them, which
        // works whichever way the arrow travels: stepping from the far edge of a gap only matches
        // a path going right, and a path going left drew straight back across the gap, so the arc
        // ended up sitting on an unbroken line again. The line stops at an arc's own endpoints, so
        // a crossing reads as one lone half-circle with nothing connecting its two ends; upright
        // parts go straight through, since it is the line going across that hops.
        for (int i = 0; i + 1 < points.Length; i++)
        {
            var p = points[i];
            var q = points[i + 1];
            bool flat = p.Y == q.Y;
            if (!flat || allArcs.Count == 0)
            {
                if (p != q) g.DrawLine(pen, p, q);
                continue;
            }
            int lo = Math.Min(p.X, q.X), hi = Math.Max(p.X, q.X);
            // An arc is only ever dropped where it is strictly inside a line. A line that ends right on
            // the crossing - the other arrow turning there, or stopping at the building it points at -
            // still leaves its last few pixels under the arc, and that reads as a line joining the
            // arc's two ends. So the test is whether an arc's own width overlaps this stretch at all.
            var blocked = allArcs
                .Where(h => h.Y == p.Y && h.X + r > lo && h.X - r < hi)
                .Select(h => (Start: h.X - r, End: h.X + r))
                .Distinct()
                .OrderBy(v => v.Start)
                .ToList();
            int at = lo;
            foreach (var (start, end) in blocked)
            {
                if (start > at) g.DrawLine(pen, new Point(at, p.Y), new Point(start, p.Y));
                if (end > at) at = end;
            }
            if (at < hi) g.DrawLine(pen, new Point(at, p.Y), new Point(hi, p.Y));
            foreach (var arc in ownArcs.Where(h => h.Y == p.Y && lo < h.X && h.X < hi))
                g.DrawArc(pen, new RectangleF(arc.X - r, p.Y - r, 2f * r, 2f * r), 180f, -180f);
        }
        var tip = points[points.Length - 1];
        var back = points[points.Length - 2];
        int head = Math.Max(4, S(5));
        // The triangle has to point the way the line was going, or an upgrade looks like it points down
        // into the row below.
        Point[] headPoints;
        if (back.X == tip.X)
        {
            bool down = tip.Y > back.Y;
            int y = down ? -head : head;
            headPoints = new[]
            {
                tip,
                new Point(tip.X - head / 2, tip.Y + y),
                new Point(tip.X + head / 2, tip.Y + y),
            };
        }
        else
        {
            bool right = tip.X > back.X;
            int x = right ? -head : head;
            headPoints = new[]
            {
                tip,
                new Point(tip.X + x, tip.Y - head / 2),
                new Point(tip.X + x, tip.Y + head / 2),
            };
        }
        g.FillPolygon(Brushes.Gray, headPoints);
    }

    /// <summary>The places on this arrow's own flat parts where an arc will really be drawn: the
    /// crossings that survive the rule that arcs nearer to one another than two of them fit are left
    /// out, because two arcs on top of one another read as a smudge. The picture works these out for
    /// every arrow first, so any other line lying along the same stretch can break at the same place
    /// instead of painting a solid line through the arc.</summary>
    private static List<Point> PlanArcPositions(List<Point> path, List<Point> hops, int r)
    {
        var at = new List<Point>();
        if (path.Count < 2 || hops.Count == 0) return at;
        for (int i = 0; i + 1 < path.Count; i++)
        {
            var p = path[i];
            var q = path[i + 1];
            if (p.Y != q.Y) continue;
            var cuts = hops
                .Where(h => h.Y == p.Y && Math.Min(p.X, q.X) < h.X && h.X < Math.Max(p.X, q.X))
                .Select(h => h.X).OrderBy(x => q.X >= p.X ? x : -x).ToList();
            var taken = new List<int>();
            foreach (int x in cuts)
            {
                if (taken.Any(d => Math.Abs(d - x) < r + r + r / 2)) continue;
                taken.Add(x);
                at.Add(new Point(x, p.Y));
            }
        }
        return at;
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        // The picture is placed in content coordinates, so the click has to be moved the same way.
        var p = new Point(e.X - AutoScrollPosition.X, e.Y - AutoScrollPosition.Y);
        foreach (var n in Items)
            if ((GraphRefMode && EngineIsMsagl ? MsaglRefBoxes : Boxes).TryGetValue(n.Bit, out var r) && r.Contains(p))
            {
                NodeClicked?.Invoke(n.Bit);
                return;
            }
    }

    /// <summary>Whether an environment variable is set to anything, which is how the test switches of the
    /// engines and the keeping of a layout with dropped lines are turned on and off.</summary>
    private static bool EnvFlag(string name) =>
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name));

    /// <summary>Say whether the layout just worked out is the one the picture is meant to show: boxes apart
    /// from each other, no arrow running through a box, and the whole picture centred in the panel. The two
    /// numbers the drawing is meant to keep low are reported as well: how often the arrows turn, and how
    /// many places one arrow runs straight across the middle of another. Lying along one another or joining
    /// at an end is allowed, because the picture means to have both; an arrow that crosses the middle of
    /// another is what makes the picture hard to follow. A test reads this instead of looking at the screen.
    /// "ok" means none of it was wrong.</summary>
    public string TestGeometry()
    {
        var faults = new List<string>();
        var placed = Boxes.Values.ToList();
        for (int i = 0; i < placed.Count; i++)
            for (int k = i + 1; k < placed.Count; k++)
                if (placed[i].IntersectsWith(placed[k])) faults.Add("boxes_overlap");
        var measure = MeasurePicture();
        if (!GraphRefMode) faults.AddRange(measure.Faults);

        // Centring is done for the picture as a whole, so that is what is checked, and a few pixels either
        // way is not worth a complaint: the odd box is a pixel wider than another because of its letters.
        if (placed.Count > 0)
            if (Math.Abs(placed.Min(r => r.X) - (CanvasWidth - placed.Max(r => r.Right))) > S(8))
                faults.Add("picture_not_centred");

        var shape = " layout " + string.Join(",", Items.OrderBy(n => n.Level).Select(n => n.Bit + ":" + n.Level))
            + " edges " + string.Join(",", Edges.Select(e => e.From + ">" + e.To));
        return faults.Count == 0
            ? (EngineIsMsagl ? "ok msagl" : "ok hand") + " boxes=" + placed.Count + " arrows=" + ArrowPaths.Count + " turns=" + measure.Turns +
              " crossings=" + measure.Crossings + " width=" + CanvasWidth + " panel=" + LayoutWidth
            : string.Join(" ", faults.Distinct()) + " boxes=" + placed.Count + shape;
    }

    /// <summary>The rows as they stand, kept from the picture while it is being weighed. The order inside a
    /// row is what a swap changes, so this says which row each building is in while the trial is running.</summary>
    private List<int>? Levels;
    private SortedDictionary<int, List<int>>? Rows;
    private Dictionary<int, Node>? NodesByBit;

    /// <summary>Copy every arrow without the points that repeat where a line goes straight on, and move it to
    /// where the picture is drawn. A repeated point is not a corner, and the picture and the crossings
    /// between the lines must be weighed on exactly the points that get drawn.</summary>
    private List<List<Point>> NormalizeArrowPaths(int dx, int dy)
    {
        var drawn = new List<List<Point>>();
        foreach (var path in ArrowPaths)
        {
            var kept = new List<Point>();
            foreach (var p in path)
            {
                var moved = new Point(p.X + dx, p.Y + dy);
                if (kept.Count > 0 && kept[kept.Count - 1] == moved) continue;
                // A point that lies straight along the line between its two neighbours is not a corner:
                // the router sometimes leaves one on a run. Left in, it splits that run into parts, and a
                // line crossing it lands exactly on the split, where neither part spans it strictly, so
                // the crossing would go unnoticed and no hop drawn. Dropping the point keeps the line as
                // one part and draws identically, so a real crossing is seen and given its hop.
                if (kept.Count >= 2)
                {
                    var a = kept[kept.Count - 2]; var b = kept[kept.Count - 1];
                    if ((a.X == b.X && b.X == moved.X) || (a.Y == b.Y && b.Y == moved.Y)) { kept[kept.Count - 1] = moved; continue; }
                }
                kept.Add(moved);
            }
            drawn.Add(kept);
        }
        return drawn;
    }

    /// <summary>Every straight part of every arrow, with the arrow it belongs to. A part is either upright or
    /// flat and is stored by where it lies along its own direction and how far it reaches.</summary>
    private static List<(int Arrow, bool Upright, int Along, int Low, int High)> BuildSegments(List<List<Point>> drawn)
    {
        var parts = new List<(int Arrow, bool Upright, int Along, int Low, int High)>();
        for (int a = 0; a < drawn.Count; a++)
            for (int i = 0; i + 1 < drawn[a].Count; i++)
            {
                Point p = drawn[a][i], q = drawn[a][i + 1];
                if (p.X == q.X) parts.Add((a, true, p.X, Math.Min(p.Y, q.Y), Math.Max(p.Y, q.Y)));
                else if (p.Y == q.Y) parts.Add((a, false, p.Y, Math.Min(p.X, q.X), Math.Max(p.X, q.X)));
            }
        return parts;
    }

    /// <summary>Where one arrow runs straight across the middle of another. The point belongs to the arrow
    /// that is crossed, because it is that line which breaks into a hop over the other. Two of the same
    /// arrow, or two parts lying along one another, are not a crossing; meeting at an end is a joint.</summary>
    private static List<(int OnArrow, int X, int Y)> CrossingHops(List<(int Arrow, bool Upright, int Along, int Low, int High)> parts)
    {
        var hops = new List<(int OnArrow, int X, int Y)>();
        for (int i = 0; i < parts.Count; i++)
            for (int k = 0; k < parts.Count; k++)
            {
                if (i == k || parts[i].Arrow == parts[k].Arrow) continue;
                var up = parts[i];
                var flat = parts[k];
                if (!up.Upright || flat.Upright) continue;
                if (flat.Low < up.Along && up.Along < flat.High && up.Low < flat.Along && flat.Along < up.High)
                    hops.Add((flat.Arrow, up.Along, flat.Along));
            }
        return hops;
    }

    /// <summary>The points where two different arrows truly meet at one place: a shared start where
    /// siblings fork from one building, an elbow where one arrow turns and another runs on, or a T
    /// where one arrow ends on the middle of another. Only an end of an arrow counts on its own
    /// side, so a line that merely runs through a point is left to the crossings above: meeting at
    /// an end is a joint, running through the middle is a crossing that hops.</summary>
    private static List<Point> FindJoints(List<List<Point>> drawn)
    {
        var at = new HashSet<Point>();
        var parts = BuildSegments(drawn);
        for (int a = 0; a < drawn.Count; a++)
            for (int i = 0; i < drawn[a].Count; i++)
            {
                // the first and last points always are ends; a middle point is one when the line bends
                bool end = i == 0 || i == drawn[a].Count - 1
                    || (drawn[a][i - 1].X != drawn[a][i + 1].X && drawn[a][i - 1].Y != drawn[a][i + 1].Y);
                if (!end) continue;
                var p = drawn[a][i];
                foreach (var part in parts)
                {
                    if (part.Arrow == a) continue;
                    if (part.Upright)
                    {
                        if (p.X == part.Along && part.Low <= p.Y && p.Y <= part.High) at.Add(p);
                    }
                    else if (p.Y == part.Along && part.Low <= p.X && p.X <= part.High) at.Add(p);
                }
            }
        return at.OrderBy(v => v.Y).ThenBy(v => v.X).ToList();
    }
    /// <summary>Whether a straight line between two points runs through the inside of a box. Touching an edge
    /// does not count: an arrow starts at the bottom of one box and ends at the top of the next.</summary>
    private static bool ThroughBox(Point a, Point b, Rectangle r)
    {
        int left = r.X, right = r.Right - 1, top = r.Y, bottom = r.Bottom - 1;
        if (a.X == b.X)
        {
            int y1 = Math.Min(a.Y, b.Y), y2 = Math.Max(a.Y, b.Y);
            return left < a.X && a.X < right && Math.Max(y1, top) < Math.Min(y2, bottom);
        }
        if (a.Y == b.Y)
        {
            int x1 = Math.Min(a.X, b.X), x2 = Math.Max(a.X, b.X);
            return top < a.Y && a.Y < bottom && Math.Max(x1, left) < Math.Min(x2, right);
        }
        return true;
    }
}
