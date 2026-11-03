using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using H3sed.Core;

namespace H3sed.Gui;

/// <summary>What a chosen building depends on, drawn as a graph rather than as indented lines: one box per
/// building, an arrow from each box to the one that needs it, and the levels of prerequisites running top
/// down, so the box that was picked sits at the bottom of its own picture and everything above it has to
/// exist first. Nothing past the picked building is drawn. Each level is a row of boxes of its own and the
/// whole row is centered in the panel. An arrow that has to pass several levels runs through a narrow blank
/// slot kept free in every row it crosses. An arrow takes the route with the fewest turns it can: straight
/// down out of one box, one sideways run in the gap above the box that needs it, and straight down into
/// that box, and only where that straight part would have to cross a box is it stepped sideways instead.
/// Several arrows may well lie on top of one another, which is what keeps the drawing quiet. When the
/// picture is wider than the panel it scrolls sideways. Every measure comes from the screen DPI.</summary>
public sealed class BuildingGraphView : Panel
{
    /// <summary>One box: the building, how deep it sits in the chain of prerequisites, and what to show.</summary>
    public sealed record Node(int Bit, int Level, string Name, bool Built, bool Picked);

    /// <summary>A box was clicked, with its building bit, so the caller can move the rest of the form to
    /// the same building.</summary>
    public event Action<int>? NodeClicked;

    /// <summary>How many boxes the last ShowModel placed. A test hook reads this to be sure the data really
    /// reached the picture and was laid out, rather than only being handed over.</summary>
    public int PlacedBoxes => Boxes.Count;

    private static readonly Color OffColour = Color.FromArgb(120, 120, 120);
    private static readonly Color BuiltColour = Color.FromArgb(30, 30, 30);
    private static readonly Color LineColour = Color.FromArgb(95, 95, 95);
    private static readonly Color PickColour = Color.FromArgb(150, 0, 0);

    // The process is DPI-aware, so this reads the real screen DPI, the way MainForm.DpiScale does, and it
    // is valid before the first window exists. The name avoids Scale, which would hide Control.Scale.
    private static readonly float DpiRatio = InitRatio();

    private static float InitRatio()
    {
        try { using var g = Graphics.FromHwnd(IntPtr.Zero); return Math.Max(1f, g.DpiY / 96f); }
        catch { return 1f; }
    }

    private static int S(int designPx) => (int)Math.Round(designPx * DpiRatio);

    /// <summary>The word put in a box next to the building name, saying whether that building is standing
    /// in the save yet. The line style says the same thing, but a word is easier to take in than having
    /// to work out what a line meant.</summary>
    private static string Marker(bool built) => built ? I18n.T("built") : I18n.T("not built");

    private List<Node> Items = new();
    private List<(int From, int To)> Edges = new();
    private string EmptyText = "";
    private Font? BoldFace;
    private Dictionary<int, Rectangle> Boxes = new();
    private List<List<Point>> ArrowPaths = new();
    // How wide the picture was made last time, so a test can check that every row really is centered.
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
            if (!byBit.TryGetValue(from, out var a) || !byBit.TryGetValue(to, out var b) || b.Level <= a.Level)
            {
                routes.Add((from, to, 0, Array.Empty<int>()));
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
        // keeps the place it already has.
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

        for (int pass = 0; pass < 4; pass++)
        {
            bool downwards = pass % 2 == 0;
            for (int i = 0; i < levels.Count; i++)
            {
                int level = downwards ? levels[i] : levels[levels.Count - 1 - i];
                var sorted = rows[level]
                    .Select(id => (id, order: NeighbourPlace(id, downwards)))
                    .OrderBy(t => t.order)
                    .Select(t => t.id)
                    .ToList();
                rows[level] = sorted;
                for (int k = 0; k < sorted.Count; k++) place[sorted[k]] = k;
            }
        }

        // Step three: measure every box and every blank slot.
        int pad = S(6), gapX = S(14), marginX = S(16), headroom = S(14);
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
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                // Room for the word about whether it is built as well: the box is wide enough for the
                // name and the word side by side, so neither is cut off.
                var mark = TextRenderer.MeasureText(Marker(n.Built), Font, new Size(0, 0),
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                wide[id] = Math.Max(S(48), size.Width + mark.Width + S(16) + 2 * pad);
                tall[id] = Math.Max(S(24), Math.Max(size.Height, mark.Height) + 2 * pad);
            }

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

        // Step four: the height of the empty band between two rows. It only ever carries sideways runs that
        // are allowed to lie on one another, so one height fits every band.
        int GapHeight(int level) => S(28);

        // Step five: the picture is as wide as the widest row plus its margins, or as wide as the panel when
        // the panel is wider. Each row is then slid so that the boxes in it sit in the middle of that width,
        // which is what centers the whole drawing instead of leaving it against the left edge. The blank slots
        // are not part of what gets centered, but the picture is wide enough to hold them, so sliding a row
        // never pushes one of them out of view.
        int widestRow = 0;
        foreach (var level in levels) widestRow = Math.Max(widestRow, RowWidth(level));
        int canvas = Math.Max(widestRow + 2 * marginX, ClientSize.Width);
        CanvasWidth = canvas;
        var middle = new Dictionary<int, int>();
        var topOfRow = new Dictionary<int, int>();
        var heightOfRow = new Dictionary<int, int>();
        int top = headroom;
        for (int i = 0; i < levels.Count; i++)
        {
            int level = levels[i];
            if (i > 0) top += GapHeight(level);
            var list = rows[level];
            int height = RowHeight(level);
            var start = new Dictionary<int, int>();
            int x = 0;
            foreach (var id in list)
            {
                start[id] = x;
                x += wide[id] + gapX;
            }
            int leftEdge = int.MaxValue, rightEdge = int.MinValue;
            foreach (var id in list)
                if (byBit.ContainsKey(id))
                {
                    leftEdge = Math.Min(leftEdge, start[id]);
                    rightEdge = Math.Max(rightEdge, start[id] + wide[id]);
                }
            if (leftEdge == int.MaxValue) { leftEdge = 0; rightEdge = x - gapX; }
            int shift = (canvas - (rightEdge - leftEdge)) / 2 - leftEdge;
            foreach (var id in list)
            {
                int at = start[id] + shift;
                if (byBit.ContainsKey(id)) Boxes[id] = new Rectangle(at, top, wide[id], height);
                middle[id] = at + wide[id] / 2;
            }
            topOfRow[level] = top;
            heightOfRow[level] = height;
            top += height;
        }

        // Whether a straight line down at one x between two heights stays clear of every box. Touching a
        // top or a bottom edge is not crossing, so the box a line starts from and the one it ends at are
        // never counted against it.
        bool StraightDown(int x, int top, int bottom)
        {
            var a = new Point(x, top);
            var b = new Point(x, bottom);
            foreach (var r in Boxes.Values)
                if (ThroughBox(a, b, r)) return false;
            return true;
        }

        // Step six: the fewest turns there can be. Straight down out of the box, one sideways run in the empty
        // band above the box that needs it, then straight down into that box. That straight part is only
        // taken when it does not cross another box; where it would, the line is stepped sideways through
        // the blank slots kept free in the rows it passes instead. Every arrow uses the middle of a band,
        // so lines that end up together simply coincide.
        foreach (var e in routes)
        {
            var path = new List<Point>();
            if (e.Slots.Length > 0 && Boxes.TryGetValue(e.From, out var from) && Boxes.TryGetValue(e.To, out var to))
            {
                int startX = from.X + from.Width / 2, endX = to.X + to.Width / 2;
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
                        int slotX = middle[e.Slots[i]];
                        path.Add(new Point(runX, y));
                        path.Add(new Point(slotX, y));
                        runX = slotX;
                    }
                }
                path.Add(new Point(endX, to.Top));
            }
            ArrowPaths.Add(path);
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
        foreach (var path in ArrowPaths) Arrow(g, path, dx, dy);
        foreach (var n in Items)
        {
            if (!Boxes.TryGetValue(n.Bit, out var box)) continue;
            var r = new Rectangle(box.X + dx, box.Y + dy, box.Width, box.Height);
            g.FillRectangle(Brushes.White, r);
            using var edge = new Pen(n.Picked ? PickColour : n.Built ? BuiltColour : OffColour,
                n.Picked ? Math.Max(2, S(2)) : 1);
            if (!n.Built && !n.Picked) edge.DashStyle = DashStyle.Dash;
            g.DrawRectangle(edge, r.X, r.Y, r.Width - 1, r.Height - 1);
            TextRenderer.DrawText(g, n.Name, n.Picked ? BoldFace ?? Font : Font, r,
                n.Built || n.Picked ? SystemColors.WindowText : OffColour,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            // The word about built or not built sits on the right of the box, in the colour of its
            // border, so the two agree about what they are saying.
            TextRenderer.DrawText(g, Marker(n.Built), Font, r, n.Built ? BuiltColour : OffColour,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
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
    /// with its point at the top of the box that needs the building at the other end.</summary>
    private void Arrow(Graphics g, List<Point> path, int dx, int dy)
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
        using var pen = new Pen(LineColour, Math.Max(1, S(1)));
        var points = kept.ToArray();
        g.DrawLines(pen, points);
        var tip = points[points.Length - 1];
        int head = Math.Max(4, S(5));
        g.FillPolygon(Brushes.Gray, new[]
        {
            tip,
            new Point(tip.X - head / 2, tip.Y - head),
            new Point(tip.X + head / 2, tip.Y - head),
        });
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
    /// from each other, no arrow running through a box, and every row centered in the picture. How many turns
    /// all the arrows take together is reported too, since few turns is what the routing is for. A test
    /// reads this instead of looking at the screen. "ok" means none of it was wrong.</summary>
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
                    if (ThroughBox(path[i], path[i + 1], r)) { faults.Add("arrow_through_a_box"); break; }
            for (int i = 1; i + 1 < path.Count; i++)
                if ((path[i - 1].X == path[i].X) != (path[i].X == path[i + 1].X)) turns++;
        }

        foreach (var row in placed.GroupBy(r => r.Y))
            if (Math.Abs(row.Min(r => r.X) - (CanvasWidth - row.Max(r => r.Right))) > 1) faults.Add("row_not_centred");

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
