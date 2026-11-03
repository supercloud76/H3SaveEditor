using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace H3sed.Gui;

/// <summary>What a chosen building depends on, drawn as a graph rather than as indented lines: one box per
/// building, an arrow from each box to the one that needs it, and levels running top down, so the box that
/// was picked sits at the bottom of its own picture and everything above it has to exist first. Nothing
/// past the picked building is drawn. Boxes are placed for the width the panel has and wrap into more rows,
/// and the picture scrolls when it does not fit. Every measure comes from the screen DPI.</summary>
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

    private List<Node> Items = new();
    private List<(int From, int To)> Edges = new();
    private string EmptyText = "";
    private Font? BoldFace;
    private Dictionary<int, Rectangle> Boxes = new();
    private bool Laying;

    public BuildingGraphView()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        AutoScroll = true;
        BackColor = SystemColors.Window;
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

    /// <summary>Place the boxes level by level in reading order, wrapping to the width available. The name
    /// avoids Layout, which is an event every control already has. The
    /// positions stay in content coordinates and OnPaint shifts them by the scroll position.</summary>
    private void PlaceBoxes()
    {
        Boxes = new Dictionary<int, Rectangle>();
        int pad = S(6), gapX = S(12), gapY = S(30), left = S(12);
        int y = S(10), rowH = 0;
        int right = Math.Max(left + S(80), ClientSize.Width) - S(14);
        foreach (var group in Items.GroupBy(n => n.Level).OrderBy(g => g.Key))
        {
            int x = left;
            foreach (var n in group.OrderBy(m => m.Bit))
            {
                var face = n.Picked ? BoldFace ?? Font : Font;
                var size = TextRenderer.MeasureText(n.Name, face, new Size(0, 0),
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                int w = Math.Max(S(48), size.Width + 2 * pad);
                int h = Math.Max(S(24), size.Height + 2 * pad);
                if (x > left && x + w > right) { y += rowH + S(10); rowH = 0; x = left; }
                Boxes[n.Bit] = new Rectangle(x, y, w, h);
                x += w + gapX;
                rowH = Math.Max(rowH, h);
            }
            y += rowH + gapY;
            rowH = 0;
        }
        AutoScrollMinSize = new Size(0, Math.Max(0, y));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
        if (Items.Count == 0)
        {
            var area = new Rectangle(S(12), S(10), Math.Max(S(60), ClientSize.Width - S(24)), S(80));
            TextRenderer.DrawText(g, EmptyText, Font, area, OffColour,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return;
        }
        foreach (var (from, to) in Edges) Arrow(g, from, to);
        foreach (var n in Items)
        {
            if (!Boxes.TryGetValue(n.Bit, out var r)) continue;
            g.FillRectangle(Brushes.White, r);
            using var edge = new Pen(n.Picked ? PickColour : n.Built ? BuiltColour : OffColour,
                n.Picked ? Math.Max(2, S(2)) : 1);
            if (!n.Built && !n.Picked) edge.DashStyle = DashStyle.Dash;
            g.DrawRectangle(edge, r.X, r.Y, r.Width - 1, r.Height - 1);
            TextRenderer.DrawText(g, n.Name, n.Picked ? BoldFace ?? Font : Font, r,
                n.Built || n.Picked ? SystemColors.WindowText : OffColour,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>An arrow from one box to the box that needs it: down, across, down, with the head touching
    /// the top of the target.</summary>
    private void Arrow(Graphics g, int from, int to)
    {
        if (!Boxes.TryGetValue(from, out var a) || !Boxes.TryGetValue(to, out var b)) return;
        using var pen = new Pen(LineColour, Math.Max(1, S(1)));
        int sx = a.X + a.Width / 2, sy = a.Bottom;
        int tx = b.X + b.Width / 2, ty = b.Top;
        if (ty > sy)
        {
            int mid = sy + (ty - sy) / 2;
            g.DrawLines(pen, new[] { new Point(sx, sy), new Point(sx, mid), new Point(tx, mid), new Point(tx, ty) });
        }
        else g.DrawLine(pen, sx, sy, tx, ty);
        int head = Math.Max(4, S(5));
        g.FillPolygon(Brushes.Gray, new[]
        {
            new Point(tx, ty),
            new Point(tx - head / 2, ty - head),
            new Point(tx + head / 2, ty - head),
        });
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        var p = new Point(e.X - AutoScrollPosition.X, e.Y - AutoScrollPosition.Y);
        foreach (var n in Items)
            if (Boxes.TryGetValue(n.Bit, out var r) && r.Contains(p))
            {
                NodeClicked?.Invoke(n.Bit);
                return;
            }
    }
}
