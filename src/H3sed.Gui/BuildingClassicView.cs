using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace H3sed.Gui;

/// <summary>The town's buildings drawn the way the building trees in the rule book look: a building this
/// map offers gets a checkbox, a building it does not offer is plain grey text, and neither case is
/// spelled out in words - the tree itself shows which building needs which. Only the label is drawn here
/// (OwnerDrawText); the system paints the tree lines, the +/- marks and the boxes, so the box size and
/// the spacing follow the window's DPI on their own. Tag carries the building bit and StateImageIndex the
/// kind of row, which keeps both trees readable by the same code.</summary>
public sealed class BuildingClassicView : TreeView
{
    /// <summary>Row kinds: no box at all, an empty box, a ticked box.</summary>
    public const int NoBox = -1, BoxOff = 0, BoxOn = 1;

    private static readonly Color OffColour = Color.FromArgb(130, 130, 130);
    private static readonly Color AvailColour = Color.FromArgb(140, 0, 0);

    // The process is DPI-aware, so this reads the real screen DPI; the rest of the form scales the same
    // way (MainForm.DpiScale), and a value computed here is valid before the first handle exists. The
    // name avoids Scale, which would hide Control.Scale.
    private static readonly float DpiRatio = InitScale();

    private static float InitScale()
    {
        try { using var g = Graphics.FromHwnd(IntPtr.Zero); return Math.Max(1f, g.DpiY / 96f); }
        catch { return 1f; }
    }

    private Font? BoldFace;

    /// <summary>A row that owns a box was clicked: the building bit and the state the box should move to.
    /// Rows without a box can only be selected.</summary>
    public event Action<int, bool>? BoxToggled;

    public BuildingClassicView()
    {
        DrawMode = TreeViewDrawMode.OwnerDrawText;
        HideSelection = false;
        // Row height, the bold face and the boxes are set here rather than in OnHandleCreated: changing
        // ItemHeight or the image list while the handle is being built makes the tree recreate its handle,
        // and the window creation that is still running then fails with an invalid handle.
        BoldFace = new Font(Font, FontStyle.Bold);
        ItemHeight = Math.Max(16, S(22));
        StateImageList = BoxStrip();
    }

    private static int S(int designPx) => (int)Math.Round(designPx * DpiRatio);

    public static bool HasBox(TreeNode node) => node.StateImageIndex != NoBox;

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        // The inherited font is only known once the control sits on its parent; the bold face has to
        // follow it. The boxes keep their size, which is already the one this screen asked for.
        var old = BoldFace;
        BoldFace = new Font(Font, FontStyle.Bold);
        old?.Dispose();
    }

    /// <summary>An empty box and a ticked one, both at the size this screen asks for.</summary>
    private static ImageList BoxStrip()
    {
        int side = Math.Max(12, S(15));
        var strip = new ImageList { ColorDepth = ColorDepth.Depth32Bit, ImageSize = new Size(side, side) };
        for (int on = 0; on <= 1; on++)
        {
            // The list keeps this image and only draws it into the native list when the tree is built, so
            // the bitmap has to stay alive until then: releasing it here makes that later read fail with
            // "Parameter is not valid" from ImageList.CreateHandle. The list owns it now and releases it
            // when the tree goes away.
            var bmp = new Bitmap(side, side);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                DrawBox(g, new Rectangle(0, 0, side, side), on == 1);
            }
            strip.Images.Add(bmp);
        }
        return strip;
    }

    protected override void OnDrawNode(DrawTreeNodeEventArgs e)
    {
        if (e.Node is not TreeNode node) return;
        var g = e.Graphics;
        var b = e.Bounds;
        bool on = node.StateImageIndex == BoxOn;
        bool chosen = node == SelectedNode;
        if (chosen)
            g.FillRectangle(SystemBrushes.Highlight, b.X, b.Y, Math.Max(1, b.Width), b.Height);
        Color fore = chosen ? SystemColors.HighlightText
                   : on ? SystemColors.WindowText : node.StateImageIndex == BoxOff ? AvailColour : OffColour;
        TextRenderer.DrawText(g, node.Text, on ? BoldFace ?? Font : Font, b, fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    private static void DrawBox(Graphics g, Rectangle r, bool on)
    {
        g.FillRectangle(Brushes.White, r);
        using (var edge = new Pen(Color.FromArgb(110, 110, 110), Math.Max(1, r.Width / 15)))
            g.DrawRectangle(edge, r.X, r.Y, r.Width - 1, r.Height - 1);
        if (!on) return;
        int w = r.Width;
        using var mark = new Pen(Color.FromArgb(20, 20, 20), Math.Max(1, w / 9))
        { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(mark, new[]
        {
            new Point(r.X + w * 22 / 100, r.Y + w * 52 / 100),
            new Point(r.X + w * 42 / 100, r.Y + w * 72 / 100),
            new Point(r.X + w * 80 / 100, r.Y + w * 24 / 100),
        });
    }

    protected override void OnNodeMouseClick(TreeNodeMouseClickEventArgs e)
    {
        base.OnNodeMouseClick(e);
        if (e.Node?.Tag is not int bit || !HasBox(e.Node)) return;
        BoxToggled?.Invoke(bit, e.Node.StateImageIndex != BoxOn);
    }
}
