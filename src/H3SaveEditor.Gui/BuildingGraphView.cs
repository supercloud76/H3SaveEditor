using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using H3SaveEditor.Core;

namespace H3SaveEditor.Gui;

/// <summary>Every building a town can have, drawn as the building tree of the rule books: one box per
/// building, an arrow from each box to the one that needs it, and the build order running top down. Each
/// level is a row of boxes of its own, and an upgrade sits in the same row as the building it upgrades,
/// which is what keeps a town's whole tree on a handful of rows instead of dozens. Boxes are placed so
/// that a chain of buildings lines up in one vertical column: every box is pulled under the middle of the
/// boxes that point to it, and where two boxes in a row want the same place the one with more arrows keeps
/// it and the other slides the shortest way clear. An arrow takes the route with the fewest turns it can:
/// straight down out of one box, one sideways run in the gap above the box that needs it, and straight down
/// into that box; only where that straight part would cross a box is it stepped sideways through a narrow
/// blank slot kept free in the rows it crosses. Several arrows may well lie on one another, which is what
/// keeps the drawing quiet. The fill colour of a box says what kind of building it is - hall, fort, guild,
/// market, dwelling - and the box inside it is a checkbox saying whether that building stands in the save.
/// Clicking a box turns that building on or off. When the picture is wider than the panel it scrolls
/// sideways, and the whole picture is centred. Every measure comes from the screen DPI.</summary>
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
    public sealed record Node(int Bit, int Level, string Name, bool Built, bool Picked, Kind Kind = Kind.Special);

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

    // The process is DPI-aware, so this reads the real screen DPI, the way MainForm.DpiScale does, and it
    // is valid before the first window exists. The name avoids Scale, which would hide Control.Scale.
    private static readonly float DpiRatio = InitRatio();

    private static float InitRatio()
    {
        try { using var g = Graphics.FromHwnd(IntPtr.Zero); return Math.Max(1f, g.DpiY / 96f); }
        catch { return 1f; }
    }

    private static int S(int designPx) => (int)Math.Round(designPx * DpiRatio);

    /// <summary>The checkbox in a box. It is the same size in every box so that the ticks line up down a
    /// column, which is how the eye reads at a glance which chains are already built.</summary>
    private static int CheckSize() => S(16);

    private List<Node> Items = new();
    private List<(int From, int To)> Edges = new();
    private string EmptyText = "";
    private Font? BoldFace;
    private Dictionary<int, Rectangle> Boxes = new();
    private List<List<Point>> ArrowPaths = new();
    // The kind each arrow was drawn from, index for index with ArrowPaths. An arrow
    // wears the colour of the building it starts at, the way the rule-book charts do.
    private List<Kind> ArrowKinds = new();
    // How wide the picture was made last time, so a test can check that the whole picture is centred.
    private int CanvasWidth;
    private bool Laying;

    public BuildingGraphView()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        AutoScroll = true;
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
        ArrowKinds = new List<Kind>();
        if (Items.Count == 0)
        {
            AutoScrollMinSize = new Size(0, 0);
            return;
        }

        var items = Items.Select(n => n with { Level = Math.Max(0, n.Level) }).ToList();
        var byBit = items.ToDictionary(n => n.Bit);

        // Step one: one row per level. An arrow that spans more than one level is given a blank slot in every
        // row it crosses, so the part of the arrow that drops down runs through that empty space instead of
        // through a box. A blank slot is numbered negative; a real building is its bit, which is never
        // negative, so the two can never be mixed up.
        var rows = new SortedDictionary<int, List<int>>();
        var before = new Dictionary<int, List<int>>();
        var after = new Dictionary<int, List<int>>();
        var routes = new List<(int From, int To, int FromLevel, int[] Slots)>();
        int nextSlot = -1;

        void OpenRow(int level)
        {
            if (!rows.TryGetValue(level, out var list)) rows[level] = list = new List<int>();
        }

        void Join(int from, int to)
        {
            if (!before.TryGetValue(to, out var list)) before[to] = list = new List<int>();
            list.Add(from);
            if (!after.TryGetValue(from, out var other)) after[from] = other = new List<int>();
            other.Add(to);
        }

        foreach (var n in items)
        {
            OpenRow(n.Level);
            if (!rows[n.Level].Contains(n.Bit)) rows[n.Level].Add(n.Bit);
        }
        foreach (var (from, to) in Edges)
        {
            if (!byBit.TryGetValue(from, out var a) || !byBit.TryGetValue(to, out var b)) continue;
            if (b.Level <= a.Level)
            {
                // A building and the stage it upgrades share a row, so their arrow runs sideways between the
                // two boxes; it needs no corridor, and keeping it out of the slot bookkeeping is what stops a
                // row from being widened by an arrow that never leaves it.
                routes.Add((from, to, a.Level, Array.Empty<int>()));
                continue;
            }
            var chain = new List<int>();
            int previous = from;
            for (int level = a.Level + 1; level < b.Level; level++)
            {
                OpenRow(level);
                int slot = nextSlot--;
                rows[level].Add(slot);
                Join(previous, slot);
                chain.Add(slot);
                previous = slot;
            }
            Join(previous, to);
            chain.Add(to);
            routes.Add((from, to, a.Level, chain.ToArray()));
        }
        var levels = rows.Keys.ToList();

        // Step two: order each row by the average place of the boxes it is joined to, sweeping downwards and
        // then upwards, which keeps the arrows short and untangled. A box or slot with nothing joined to it
        // keeps the place it already has. The two stages of an upgrade are held as one unit through every
        // sweep: the base leads and the upgraded stage rides immediately after it, so the averaging can
        // never split a pair or turn it round, and the arrow between the two stays the short straight
        // sideways run the picture is meant to show.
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

        // Step three: measure every box and every blank slot. A box is the checkbox plus the name, so the
        // picture is wide enough for a tick without covering the first letters of the building.
        int pad = S(6), gapX = S(14), marginX = S(16), headroom = S(14);
        int checkW = CheckSize() + S(6);
        var wide = new Dictionary<int, int>();
        var tall = new Dictionary<int, int>();
        foreach (var list in rows.Values)
            foreach (var id in list)
            {
                if (!byBit.TryGetValue(id, out var n))
                {
                    wide[id] = S(12);
                    tall[id] = 0;
                    continue;
                }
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

        // Step four: the height of the empty band between two rows. It only ever carries sideways runs that
        // are allowed to lie on one another, so one height fits every band.
        int GapHeight(int level) => S(28);

        int RowWidth(int level)
        {
            var list = rows[level];
            return list.Sum(id => wide[id]) + gapX * Math.Max(0, list.Count - 1);
        }

        int RowHeight(int level)
        {
            int height = 0;
            foreach (var id in rows[level]) height = Math.Max(height, tall[id]);
            return height;
        }

        // Step five: where each box sits inside its row. Step two only decided the order; here every box is
        // pulled under the middle of the boxes that point to it, and a box with nothing pointing to it keeps
        // the place it has. Two boxes that want the same place are sorted out one at a time: the first keeps
        // what it asked for and the next starts just clear of it, and afterwards a box is only ever moved
        // left, never right, so a push is never passed along the row. That is what makes a chain of
        // buildings into one vertical column, with a straight drop for the arrow in it. An upgrade pair is
        // one cell of this step, not two: the pair is moved, measured and packed as one whole, so the two
        // boxes never drift apart and their arrow stays the short run across the gap between them.
        var cellsOfRow = new Dictionary<int, List<List<int>>>();
        foreach (var level in levels)
        {
            var row = rows[level];
            var cells = new List<List<int>>();
            for (int k = 0; k < row.Count; k++)
                if (pairUp.TryGetValue(row[k], out var up) && k + 1 < row.Count && row[k + 1] == up)
                {
                    cells.Add(new List<int> { row[k], up });
                    k++;
                }
                else cells.Add(new List<int> { row[k] });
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
                var at = new int[list.Count];
                int previous = int.MinValue / 4;
                for (int k = 0; k < list.Count; k++)
                {
                    at[k] = Math.Max(want[k], previous);
                    previous = at[k] + CellWide(list[k]) + gapX;
                }
                for (int k = list.Count - 1; k >= 0; k--)
                {
                    int lower = k == 0 ? marginX : at[k - 1] + CellWide(list[k - 1]) + gapX;
                    int slack = k == list.Count - 1 ? int.MaxValue / 4 : at[k + 1] - CellWide(list[k]) - gapX;
                    at[k] = Math.Min(Math.Max(want[k], lower), Math.Max(lower, slack));
                }
                for (int k = 0; k < list.Count; k++) PutCell(list[k], at[k]);
            }
        }

        // The picture is centred as a whole, not row by row: centring each row on its own is what pulled a
        // vertical chain apart into a zigzag. The real boxes are what gets centred, and the picture is made
        // wide enough that the blank slots an arrow runs through stay inside it.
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
        if (minReal == int.MaxValue) { minReal = minAll; maxReal = maxAll; }
        int widestRow = 0;
        foreach (var level in levels) widestRow = Math.Max(widestRow, RowWidth(level));
        int canvas = Math.Max(maxAll - minAll + 2 * marginX, Math.Max(widestRow + 2 * marginX, ClientSize.Width));
        int shift = (canvas - (maxReal - minReal)) / 2 - minReal;
        if (minAll + shift < 0) shift = -minAll;
        if (maxAll + shift + marginX > canvas) canvas = maxAll + shift + marginX;
        CanvasWidth = canvas;

        var topOfRow = new Dictionary<int, int>();
        var heightOfRow = new Dictionary<int, int>();
        int rowTop = headroom;
        for (int i = 0; i < levels.Count; i++)
        {
            int level = levels[i];
            if (i > 0) rowTop += GapHeight(level);
            int height = RowHeight(level);
            foreach (var id in rows[level])
            {
                middle[id] += shift;
                if (byBit.ContainsKey(id))
                    Boxes[id] = new Rectangle(left[id] + shift, rowTop, wide[id], height);
            }
            topOfRow[level] = rowTop;
            heightOfRow[level] = height;
            rowTop += height;
        }

        // Whether a straight line down at one x between two heights stays clear of every box. Touching a top
        // or a bottom edge is not crossing, so the box a line starts from and the one it ends at are never
        // counted against it.
        bool StraightDown(int x, int fromY, int toY)
        {
            var a = new Point(x, fromY);
            var b = new Point(x, toY);
            foreach (var r in Boxes.Values)
                if (ThroughBox(a, b, r)) return false;
            return true;
        }

        // Step six: the fewest turns there can be. An upgrade and the building it upgrades share a row, so
        // that arrow is one straight sideways run in the gap between the two boxes. Anything else goes
        // straight down out of one box, one sideways run in the empty band above the box that needs it, and
        // straight down into that box; that straight part is only taken when it does not cross a box, and
        // where it would, the line is stepped sideways instead, through the blank slots kept free in the rows
        // it passes. Every arrow uses the middle of a band, so lines that come out alike simply coincide,
        // which is what keeps the drawing quiet.
        foreach (var e in routes)
        {
            var path = new List<Point>();
            if (Boxes.TryGetValue(e.From, out var from) && Boxes.TryGetValue(e.To, out var to))
            {
                int startX = from.X + from.Width / 2, endX = to.X + to.Width / 2;
                if (from.Y == to.Y)
                {
                    int y = from.Y + from.Height / 2;
                    if (to.X >= from.X) { path.Add(new Point(from.Right - 1, y)); path.Add(new Point(to.X, y)); }
                    else { path.Add(new Point(from.X, y)); path.Add(new Point(to.Right - 1, y)); }
                }
                else if (e.Slots.Length == 0)
                {
                    // Only one row lies between the two boxes, so the band above the lower box is certain to
                    // be empty and the line cannot cross anything.
                    int bandY = topOfRow[byBit[e.To].Level] - GapHeight(byBit[e.To].Level) / 2;
                    path.Add(new Point(startX, from.Bottom));
                    path.Add(new Point(startX, bandY));
                    path.Add(new Point(endX, bandY));
                    path.Add(new Point(endX, to.Top));
                }
                else
                {
                    int lastLevel = e.FromLevel + e.Slots.Length;
                    int bandY = topOfRow[lastLevel] - GapHeight(lastLevel) / 2;
                    path.Add(new Point(startX, from.Bottom));
                    if (StraightDown(startX, from.Bottom, bandY))
                    {
                        path.Add(new Point(startX, bandY));
                        path.Add(new Point(endX, bandY));
                    }
                    else
                    {
                        int runX = startX;
                        for (int i = 0; i < e.Slots.Length; i++)
                        {
                            int level = e.FromLevel + 1 + i;
                            int y = topOfRow[level] - GapHeight(level) / 2;
                            path.Add(new Point(runX, y));
                            path.Add(new Point(middle[e.Slots[i]], y));
                            runX = middle[e.Slots[i]];
                        }
                        path.Add(new Point(endX, bandY));
                    }
                    path.Add(new Point(endX, to.Top));
                }
            }
            ArrowPaths.Add(path);
            ArrowKinds.Add(Items.First(n => n.Bit == e.From).Kind);
        }

        int bottom = topOfRow[levels[levels.Count - 1]] + heightOfRow[levels[levels.Count - 1]];
        var needed = new Size(canvas, Math.Max(0, bottom + headroom));
        // Writing the scroll size makes Windows move the scroll thumb, so writing it when nothing changed is
        // what makes a thumb being dragged jump around. Only write it when the picture really changed size.
        if (AutoScrollMinSize != needed) AutoScrollMinSize = needed;
    }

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
        if (Items.Count == 0)
        {
            var area = new Rectangle(S(12), S(10), Math.Max(S(60), ClientSize.Width - S(24)), S(80));
            TextRenderer.DrawText(g, EmptyText, Font, area, OffColour,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return;
        }
        for (int i = 0; i < ArrowPaths.Count; i++) Arrow(g, ArrowPaths[i], ArrowKinds[i], dx, dy);
        int pad = S(6), side = CheckSize();
        foreach (var n in Items)
        {
            if (!Boxes.TryGetValue(n.Bit, out var box)) continue;
            var r = new Rectangle(box.X + dx, box.Y + dy, box.Width, box.Height);
            // The fill says what kind of building this is and nothing else; the box inside it is a checkbox,
            // which is what says whether it stands in the save. The picked box keeps a thick dark edge so it
            // can still be found after a click.
            g.FillRectangle(KindBrush[(int)n.Kind], r);
            using var edge = new Pen(n.Picked ? PickColour : EdgeOf(n.Kind),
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
    }

    /// <summary>Draw the picture into a file of its own at a chosen size and scroll position, which is how a
    /// test looks at the drawing: a control inside a form that was never shown does not paint itself, and
    /// this is also the only way to see the picture as it looks after a bar was dragged.</summary>
    public void TestRender(string path, int width, int height, int scrollX, int scrollY)
    {
        using var bmp = new Bitmap(Math.Max(1, width), Math.Max(1, height));
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(BackColor);
            DrawPicture(g, -scrollX, -scrollY);
        }
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    /// <summary>An arrow made of the lines PlaceBoxes worked out, moved to where the picture is scrolled to,
    /// with its point at the end of the last part, whichever way that runs: down into a building below, or
    /// sideways into the stage an upgrade turns into.</summary>
    private void Arrow(Graphics g, List<Point> path, Kind kind, int dx, int dy)
    {
        if (path.Count < 2) return;
        // Points repeat where an arrow goes straight down through its slots; drawing those would add nothing.
        var kept = new List<Point>();
        foreach (var p in path)
        {
            var moved = new Point(p.X + dx, p.Y + dy);
            if (kept.Count == 0 || kept[kept.Count - 1] != moved) kept.Add(moved);
        }
        if (kept.Count < 2) return;
        using var pen = new Pen(EdgeOf(kind), Math.Max(1, S(1)));
        var points = kept.ToArray();
        g.DrawLines(pen, points);
        var tip = points[points.Length - 1];
        var back = points[points.Length - 2];
        int head = Math.Max(4, S(5));
        // The triangle has to point the way the line was going, or an arrow that runs sideways into an
        // upgrade looks like it points down into the row below.
        Point[] head_points;
        if (back.X == tip.X)
        {
            bool down = tip.Y > back.Y;
            int y = down ? -head : head;
            head_points = new[]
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
            head_points = new[]
            {
                tip,
                new Point(tip.X + x, tip.Y - head / 2),
                new Point(tip.X + x, tip.Y + head / 2),
            };
        }
        g.FillPolygon(Brushes.Gray, head_points);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        // The picture is placed in content coordinates, so the click has to be moved the same way.
        var p = new Point(e.X - AutoScrollPosition.X, e.Y - AutoScrollPosition.Y);
        foreach (var n in Items)
            if (Boxes.TryGetValue(n.Bit, out var r) && r.Contains(p))
            {
                NodeClicked?.Invoke(n.Bit);
                return;
            }
    }

    /// <summary>Say whether the layout just worked out is the one the picture is meant to show: boxes apart
    /// from each other, no arrow running through a box, and the whole picture centred in the panel. How many
    /// turns all the arrows take together is reported too, since few turns is what the routing is for. A
    /// test reads this instead of looking at the screen. "ok" means none of it was wrong.</summary>
    public string TestGeometry()
    {
        var faults = new List<string>();
        var placed = Boxes.Values.ToList();
        for (int i = 0; i < placed.Count; i++)
            for (int k = i + 1; k < placed.Count; k++)
                if (placed[i].IntersectsWith(placed[k])) faults.Add("boxes_overlap");

        // Lying on one another is allowed now, so the same height twice is not a fault. What is counted
        // instead is how often the arrows have to turn: that is the thing the routing is meant to keep low.
        int turns = 0;
        foreach (var drawn in ArrowPaths)
        {
            var path = new List<Point>();
            foreach (var p in drawn)
                if (path.Count == 0 || path[path.Count - 1] != p) path.Add(p);
            for (int i = 0; i + 1 < path.Count; i++)
                foreach (var r in placed)
                    if (ThroughBox(path[i], path[i + 1], r))
                    {
                        var bit = Boxes.First(kv => kv.Value == r).Key;
                        faults.Add("arrow_through_a_box box " + bit + " (" + r.X + "," + r.Y + ") seg "
                            + path[i].X + "," + path[i].Y + " to " + path[i + 1].X + "," + path[i + 1].Y);
                        break;
                    }
            for (int i = 1; i + 1 < path.Count; i++)
                if ((path[i - 1].X == path[i].X) != (path[i].X == path[i + 1].X)) turns++;
        }

        // Centring is done for the picture as a whole, so that is what is checked, and a few pixels either
        // way is not worth a complaint: the odd box is a pixel wider than another because of its letters.
        if (placed.Count > 0)
            if (Math.Abs(placed.Min(r => r.X) - (CanvasWidth - placed.Max(r => r.Right))) > S(8))
                faults.Add("picture_not_centred");

        return faults.Count == 0
            ? "ok boxes=" + placed.Count + " arrows=" + ArrowPaths.Count + " turns=" + turns + " width=" + CanvasWidth
            : string.Join(" ", faults.Distinct()) + " boxes=" + placed.Count;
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
