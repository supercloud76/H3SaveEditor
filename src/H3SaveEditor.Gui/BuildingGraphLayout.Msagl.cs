using System.Drawing;
using Microsoft.Msagl.Core.Geometry.Curves;
using Microsoft.Msagl.Core.Layout;
using Microsoft.Msagl.Layout.Layered;
using Microsoft.Msagl.Miscellaneous;
using MsaglPoint = Microsoft.Msagl.Core.Geometry.Point;

namespace H3SaveEditor.Gui;

/// <summary>One reference-mode route in drawing order: transformed points for straight parts plus the
/// Bezier and elliptical arcs kept as real curves, so the picture can paint exactly what MSAGL routed
/// instead of a polyline that cuts their corners.</summary>
internal readonly struct RefEdgeCurve
{
    internal readonly Microsoft.Msagl.Core.Geometry.Curves.ICurve Curve;
    internal readonly int FromBit;
    // The colour the edge and its head are painted, resolved while the graph is still laid out at design
    // size. Drawing then only has to multiply by the scale, which is what keeps a line glued to its boxes.
    internal readonly System.Drawing.Color Color;
    // Where the routed line ends and where its arrowhead tip sits, in the same unscaled MSAGL frame.
    internal readonly Microsoft.Msagl.Core.Geometry.Point Tail;
    internal readonly Microsoft.Msagl.Core.Geometry.Point Tip;
    internal RefEdgeCurve(Microsoft.Msagl.Core.Geometry.Curves.ICurve curve, int fromBit,
        System.Drawing.Color color, Microsoft.Msagl.Core.Geometry.Point tail, Microsoft.Msagl.Core.Geometry.Point tip)
    {
        Curve = curve;
        FromBit = fromBit;
        Color = color;
        Tail = tail;
        Tip = tip;
    }
}


/// <summary>The other layout engine for the building picture: instead of ordering rows and packing bands by
/// hand, the boxes are handed to Microsoft MSAGL's layered (Sugiyama) layouter, which decides the layers,
/// the order inside them and the edge routes. What that produces is then read back into exactly the two
/// things the drawing needs: where every box sits, and the flat-and-upright polyline of every arrow.</summary>
public static class BuildingGraphLayoutMsagl
{
    /// <summary>Source bits of the edges step six had to discard because MSAGL routed them through a box.
    /// Empty after a clean run; the geometry test reads it to report how much of the graph survived.</summary>
    /// <summary>Lay the picture out with MSAGL and fill boxes and arrows. Returns false when the layout could
    /// not be run at all, in which case nothing was written and the caller keeps its own engine's result.
    /// The panel width only nudges the aspect ratio: MSAGL decides how wide and tall it wants to be.</summary>
    public static bool TryPlace(
        IReadOnlyList<BuildingGraphView.Node> items,
        IReadOnlyList<(int From, int To)> edges,
        Font font,
        int layoutWidth,
        Func<int, int> scale,
        bool referenceMode,
        out Dictionary<int, Rectangle> boxes,
        out List<List<Point>> arrowPaths,
        out List<string?> arrowFills,
        out int canvasWidth,
        out int canvasHeight,
        out List<int> droppedEdges)
    {
        boxes = new Dictionary<int, Rectangle>();
        arrowPaths = new List<List<Point>>();
        arrowFills = new List<string?>();
        canvasWidth = 0;
        canvasHeight = 0;
        droppedEdges = new List<int>();
        BuildingGraphView.MsaglRefCurves = new List<RefEdgeCurve>();
        if (items.Count == 0) return true;
        double s = referenceMode ? 1.25 : 1.0;
        double sRef = s;
        Func<int, int> scaleD = v => (int)Math.Round(v * s);

        // Step one: measure every box the way the hand engine does - the checkbox plus the name, with a
        // floor on the size so a short name still reads as a box.
        int pad = scaleD(6), gapX = referenceMode ? 26 : scale(14);
        // The reference program frames its picture with a 48 pixel margin on all sides; matching that keeps
        // the whole layout, not just its shape, the same size.
        int marginX = referenceMode ? 48 : scale(16), headroom = referenceMode ? 48 : scale(14);
        int checkW = BuildingGraphView.CheckSizePublic() + scaleD(6);
        using var boldFont = new Font(font, FontStyle.Bold);
        var wide = new Dictionary<int, int>();
        var tall = new Dictionary<int, int>();
        foreach (var n in items)
        {
            using var designFont = referenceMode
                ? new Font("Arial", 15f, FontStyle.Bold, GraphicsUnit.Pixel)
                : null;
            var face = designFont ?? (n.Picked ? boldFont : font);
            var size = TextRenderer.MeasureText(n.Name, face, new Size(0, 0),
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            if (referenceMode)
            {
                wide[n.Bit] = Math.Max(120, size.Width + 52);
                tall[n.Bit] = 40;
            }
            else
            {
                wide[n.Bit] = Math.Max(scale(64), size.Width + checkW + 2 * pad);
                tall[n.Bit] = Math.Max(scale(24), size.Height + 2 * pad);
            }
        }

        // Step two: hand the graph to MSAGL. Every edge whose ends are the same colour gets an up-down
        // constraint, which is what makes a chain of buildings (the mage guilds, the hall stages, an
        // upgraded dwelling) stack into one straight column instead of spreading sideways.
        var geomGraph = new GeometryGraph();
        var msaglNodes = new Dictionary<int, Node>();
        foreach (var n in items)
        {
            var mNode = new Node(CurveFactory.CreateRectangle(wide[n.Bit], tall[n.Bit], new MsaglPoint()));
            mNode.UserData = n;
            geomGraph.Nodes.Add(mNode);
            msaglNodes[n.Bit] = mNode;
        }
        var routes = new List<(int From, int To)>();
        var edgeList = new List<Edge>();
        foreach (var (from, to) in edges)
        {
            if (!msaglNodes.TryGetValue(from, out var u) || !msaglNodes.TryGetValue(to, out var v)) continue;
            if (u == v) continue;
            var mEdge = new Edge(u, v);
            mEdge.EdgeGeometry.TargetArrowhead = new Arrowhead
            {
                Length = referenceMode ? 11 : scale(11),
                Width = referenceMode ? 8 : scale(8),
            };
            edgeList.Add(mEdge);
            routes.Add((from, to));
        }
        foreach (var e in edgeList) geomGraph.Edges.Add(e);

        try
        {
            var settings = new SugiyamaLayoutSettings
            {
                LayerSeparation = referenceMode ? 50 : scale(44),
                NodeSeparation = gapX,

                AspectRatio = referenceMode ? 1.75 : Math.Clamp((double)layoutWidth / 900.0, 1.0, 2.4),
                EdgeRoutingSettings =
                {
                    EdgeRoutingMode = referenceMode
                        ? Microsoft.Msagl.Core.Routing.EdgeRoutingMode.Rectilinear
                        : MsaglRoutingFromEnv(),
                    CornerRadius = 0,
                    Padding = referenceMode ? 6 : scale(6),
                },
            };
            var byBit = items.ToDictionary(n => n.Bit);
            // The reference program stacks same-class chains (mage guilds, hall stages, upgraded dwellings)
            // into one straight column with an up-down constraint per edge. We match that: in reference mode
            // the grouping is the rule-book class; elsewhere the coarser Kind.
            foreach (var (from, to) in routes)
                if ((!referenceMode && byBit[from].Kind == byBit[to].Kind ||
                     referenceMode && byBit[from].MermaidClass == byBit[to].MermaidClass) &&
                    msaglNodes.TryGetValue(from, out var u) && msaglNodes.TryGetValue(to, out var v))
                {
                    if (referenceMode) settings.AddUpDownConstraint(u, v);
                    else settings.AddUpDownVerticalConstraint(u, v);
                }
            LayoutHelpers.CalculateLayout(geomGraph, settings, null);
            geomGraph.UpdateBoundingBox();
        }
        catch (Exception)
        {
            return false;
        }

        // Step three: read the result back. MSAGL counts upwards, the screen counts downwards, so every y
        // is flipped around the top of the bounding box. The picture is then centred in the panel, and the
        // canvas grows when the layout is wider than the panel can hold.
        var bbox = geomGraph.BoundingBox;
        if (double.IsNaN(bbox.Left) || items.Count != msaglNodes.Count) return false;
        int contentW = (int)Math.Ceiling(bbox.Width);
        int canvas;
        int shiftX;
        int designMarginX = marginX, designHeadroom = headroom;
        int referenceShiftScreen = 0;
        if (referenceMode)
        {
            int contentScreen = (int)Math.Ceiling(bbox.Width * s);
            canvas = Math.Max(layoutWidth, contentScreen + 2 * designMarginX);
            referenceShiftScreen = (canvas - contentScreen) / 2;
            shiftX = (int)Math.Round(referenceShiftScreen / s - bbox.Left);
        }
        else
        {
            canvas = Math.Max(layoutWidth, contentW + 2 * marginX);
            shiftX = marginX + (canvas - 2 * marginX - contentW) / 2 - (int)Math.Floor(bbox.Left);
        }
        if (referenceMode)
        {
            BuildingGraphView.MsaglRefScale = s;
            BuildingGraphView.MsaglRefBboxLeft = bbox.Left;
            BuildingGraphView.MsaglRefBboxTop = bbox.Top;
            BuildingGraphView.MsaglRefShiftX = referenceShiftScreen;
            BuildingGraphView.MsaglRefHeadroom = designHeadroom;
        }

        foreach (var mNode in geomGraph.Nodes)
        {
            var n = (BuildingGraphView.Node)mNode.UserData!;
            var r = mNode.BoundingBox;
            int x = referenceMode
                ? (int)Math.Round(r.Left - bbox.Left + referenceShiftScreen / s)
                : (int)Math.Round(r.Left) + shiftX;
            int y = referenceMode
                ? (int)Math.Round(bbox.Top - r.Top + designHeadroom / s)
                : headroom + (int)Math.Round(bbox.Top - r.Bottom);
            boxes[n.Bit] = new Rectangle(x, y, wide[n.Bit], tall[n.Bit]);
        }

        // Step four: read every route back as screen points. MSAGL's rectilinear router returns its lines in
        // two shapes: a plain line when the route is one straight run, and a rounded corner path otherwise
        // - a Curve whose samples follow flat runs joined by short quarter-round bends at the corners. Both
        // are sampled here; the rounding is small enough that pulling each sample onto the axis its
        // neighbour already fixed leaves only the route's real corners. MSAGL also leaves both ends of an
        // edge inside their boxes, which step five trims away.
        var arrowFrom = new List<int>();
        var arrowTo = new List<int>();
        var arrowEdge = new List<Edge>();
        var refCurves = new List<RefEdgeCurve>();
        foreach (var e in edgeList)
        {
            var from = (BuildingGraphView.Node)e.Source.UserData!;
            var to = (BuildingGraphView.Node)e.Target.UserData!;
            if (!boxes.TryGetValue(from.Bit, out _) || !boxes.TryGetValue(to.Bit, out _)) continue;
            var path = new List<Point>();
            var curve = e.Curve;
            if (curve is Polyline pl)
                // A polyline yields its own points, the last repeated as the end: exactly what a line needs.
                foreach (var pp in pl)
                    AddPoint(path, ToScreen(pp * sRef, (int)Math.Round(shiftX * s), bbox.Top * sRef, (int)Math.Round(headroom * s)));
            else if (curve != null)
            {
                int steps = Math.Max(16, (int)Math.Ceiling(curve.Length / 3.0));
                for (double par = curve.ParStart, step = (curve.ParEnd - curve.ParStart) / steps;
                     par <= curve.ParEnd + 1e-9; par += step)
                    AddPoint(path, ToScreen(curve[Math.Min(par, curve.ParEnd)] * sRef, (int)Math.Round(shiftX * s), bbox.Top * sRef, (int)Math.Round(headroom * s)));
            }
            if (path.Count < 2) continue;
            if (referenceMode && curve != null)
            {
                // The reference program hands its renderer the same transformed coordinates it uses for
                // the boxes: MSAGL counts upwards, so every y is flipped around the bounding-box top and
                // shifted. Cloning the curve into that frame here lets the drawing code use it directly,
                // which is what makes the lines land exactly where their boxes do.
                var headCurve = e.EdgeGeometry?.TargetArrowhead;
                var tailPt = curve.End;
                if (curve is Curve comp && comp.Segments.Count > 0) tailPt = comp.Segments[comp.Segments.Count - 1].End;
                var tipPt = headCurve != null ? headCurve.TipPosition : tailPt;
                var edgeColour = from.FillHex is { Length: > 0 } fh ? BuildingGraphView.HexColourPublic(fh) : Color.Empty;
                if (edgeColour.IsEmpty) edgeColour = BuildingGraphView.KindFillPublic((int)from.Kind);
                refCurves.Add(new RefEdgeCurve(curve, from.Bit, edgeColour, tailPt, tipPt));
            }
            arrowPaths.Add(path);
            arrowFills.Add(from.FillHex);
            arrowFrom.Add(from.Bit);
            arrowTo.Add(to.Bit);
            arrowEdge.Add(e);
        }

        // Step five: pull each line's ends out of the boxes it joins and straighten its last stretch so the
        // arrow points the way an arrow should. Doing this after the sampling matters: a route that starts
        // inside its source box - which the router always does - would otherwise have its first few samples
        // read as a diagonal crossing the box they sit in. The trimming moves those samples onto the border,
        // where they belong, and only then is the line judged.
        var allBoxes = boxes.Values.ToList();
        BoxesForLift = allBoxes;
        if (referenceMode)
        {
            // The reference program paints exactly what MSAGL routed: no trimming, no flattening, no
            // drop-a-crossing-line pass. The sampled polylines are kept only so the panel still knows how
            // tall and wide the picture is; the drawing itself uses refCurves.
            BuildingGraphView.MsaglRefCurves = refCurves;
            // The boxes keep their design-unit frame: the drawing multiplies them by the same scale as
            // the curves, which is what keeps a line glued to its box. Scaling them here would double-
            // apply the factor and send every arrow past its target.
            foreach (var path in arrowPaths)
                for (int i = 0; i < path.Count; i++)
                    path[i] = new Point((int)Math.Round(path[i].X * s), (int)Math.Round(path[i].Y * s));
            canvasHeight = (int)Math.Ceiling(bbox.Height * s + 2 * designHeadroom);
            canvasWidth = canvas;
            return true;
        }

        for (int d = 0; d < arrowPaths.Count; d++)
        {
            TrimToBoxes(arrowPaths[d], boxes[arrowFrom[d]], boxes[arrowTo[d]], allBoxes);
            var head = arrowEdge[d].EdgeGeometry.TargetArrowhead;
            if (head != null)
                AddPoint(arrowPaths[d], ToScreen(head.TipPosition * sRef, shiftX, bbox.Top * sRef, headroom));
        }

        // Step six: make every line out of whole columns and whole rows. MSAGL rounds its bends over half a
        // layer gap, which leaves staircases - gentle ones near the root, where a dozen routes leave at once,
        // and shallow diagonals elsewhere. The drawing only knows how to draw runs, so each part that is
        // shallower than 45 degrees becomes one straight flat run and each steeper part one upright run;
        // the rounding simply disappears and the line keeps its shape. An end point anchored on a box border
        // never slides: the flattening moves the other end of that stretch instead, so an arrow that leaves
        // or arrives on the flat stays glued to the edge it was trimmed to. Then each line is judged against
        // every box: one that still dips through a box has its buried stretch lifted to a clear lane above
        // the row it cuts, and if even that cannot free it - a route that leaves the root at an angle no
        // flattening can square away, or one that lands on a box from the side - the line is dropped rather
        // than drawn wrong. The hand engine never needs any of this because its routes are built around the
        // boxes from the start.
        for (int d = 0; d < arrowPaths.Count; d++)
            FlattenRuns(arrowPaths[d], boxes[arrowFrom[d]], boxes[arrowTo[d]]);

        var boxTops = allBoxes.Select(r => r.Y).Distinct().OrderBy(y => y).ToArray();
        // KEEP mode draws exactly what MSAGL routed: the drop loop keeps its two repair passes but loses
        // the third, which is where a line still crossing a box would be deleted. Every arrow stays.
        bool keepAll = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("H3SED_MSAGL_KEEP"));
        var dropped = new List<int>();
        for (int pass = 0; pass < (keepAll ? 2 : 3); pass++)
            for (int d = arrowPaths.Count - 1; d >= 0; d--)
            {
                var path = arrowPaths[d];
                if (path.Count < 2)
                {
                    dropped.Add(arrowFrom[d]);
                    arrowPaths.RemoveAt(d);
                    arrowFills.RemoveAt(d);
                    arrowEdge.RemoveAt(d);
                    continue;
                }
                if (!ThroughBox(path, allBoxes)) continue;
                bool lifted = LiftAboveRow(path, boxTops);
                if (lifted && !ThroughBox(path, allBoxes)) continue;
                if (pass == 2)
                {
                    dropped.Add(arrowFrom[d]);
                    arrowPaths.RemoveAt(d);
                    arrowFills.RemoveAt(d);
                    arrowEdge.RemoveAt(d);
                    if (d < refCurves.Count) refCurves.RemoveAt(d);
                }
            }
        droppedEdges = dropped;
        BuildingGraphView.MsaglRefCurves = refCurves;
        canvasWidth = canvas;
        return true;
    }

    /// <summary>
    /// Turn every stretch of the line into a run along one axis: a part shallower than 45 degrees collapses
    /// to one flat run, a steeper part to one upright run. MSAGL rounds each bend over half a layer gap, and
    /// near the root - where a dozen routes leave at once - those arcs stretch into gentle staircases dozens
    /// of pixels long. Collapsing them is what the picture wants anyway: the route keeps its corners and only
    /// loses the rounding. Each end is anchored first and never moves afterwards: it stays on the border of
    /// the box it joins, so flattening always pushes towards the middle of the line. Repeated until nothing
    /// changes, because squashing one part can line its neighbour up to squash as well.
    /// </summary>
    private static void FlattenRuns(List<Point> path, Rectangle from, Rectangle to)
    {
        if (path.Count < 3) return;

        // Which exit each end was trimmed through, read while the line is still as TrimToBoxes left it: true
        // for a sideways exit (same height as its box, clear of a side), false for a vertical one. An end that
        // matches neither - or a path too short to judge - is not trusted and may move.
        bool StartSideways() => path[0].Y >= from.Top && path[0].Y <= from.Bottom
            && (path[0].X < from.Left || path[0].X > from.Right);
        bool EndSideways() => path[^1].Y >= to.Top && path[^1].Y <= to.Bottom
            && (path[^1].X < to.Left || path[^1].X > to.Right);
        bool startVertical = path.Count >= 3 && !StartSideways();
        bool endVertical = path.Count >= 3 && !EndSideways();

        AnchorEnds(path, from, to);
        CollapseNearAxis(path);
        for (int i = path.Count - 2; i >= 1; i--)
        {
            var a = path[i - 1]; var b = path[i]; var c = path[i + 1];
            if (b == a || b == c || (a.X == b.X && b.X == c.X) || (a.Y == b.Y && b.Y == c.Y)) path.RemoveAt(i);
        }

        // MSAGL curve rounding leaves shallow staircases: alternating flat/upright steps whose overall slope is
        // below 45 degrees. Cut each such staircase to two corners through its midpoint when that point is free, so
        // the squash loop below has nothing diagonal left to fold. Interior points only; the ends stay anchored.
        for (int attempt = path.Count - 3; attempt >= 1 && path.Count >= 4; attempt--)
        {
            int start = -1;
            for (int s = 1; s + 1 < path.Count; s++)
                if (path[s].X != path[s + 1].X && path[s].Y != path[s + 1].Y) { start = s; break; }
            if (start < 0 || start > attempt) break;
            int end = start + 1;
            while (end + 1 < path.Count && path[end].X != path[end + 1].X && path[end].Y != path[end + 1].Y) end++;
            var a0 = path[start - 1]; var b0 = path[end];
            int spanDx = Math.Abs(b0.X - a0.X), spanDy = Math.Abs(b0.Y - a0.Y);
            if (spanDx == 0 || spanDy == 0) continue;
            if (spanDy > spanDx) continue; // steep: the squash loop keeps the vertical stretch instead
            int mx = (a0.X + b0.X) / 2, my = (a0.Y + b0.Y) / 2;
            bool blocked = false;
            foreach (var bb in BoxesForLift)
            {
                var rc = new Rectangle(bb.Left - 1, bb.Top - 1, bb.Width + 2, bb.Height + 2);
                if (rc.Contains(new Point(mx, my))) { blocked = true; break; }
            }
            if (blocked) continue;
            var repl = new List<Point> { new Point(a0.X, my), new Point(b0.X, my) };
            path.RemoveRange(start, end - start + 1);
            path.InsertRange(start, repl);
        }

        // Diagonal runs are folded one at a time: a shallow stretch (dy <= dx) becomes horizontal at the lower
        // y unless an anchored end says otherwise; a steep stretch becomes vertical at the leftmost x unless an
        // anchored end pins its x. Collapsing one run can make its neighbours collinear, so keep looping until
        // every segment is axis-aligned.
        int guard = 0;
        while (guard++ < 400)
        {
            bool changed = false;
            for (int i = 0; i + 1 < path.Count; i++)
            {
                var a = path[i]; var b = path[i + 1];
                if (a == b) continue;
                int dx = Math.Abs(a.X - b.X), dy = Math.Abs(a.Y - b.Y);
                if (dx == 0 || dy == 0) continue;
                bool aFixed = i == 0 && startVertical;
                bool bFixed = i + 1 == path.Count - 1 && endVertical;
                if (dy <= dx)
                {
                    int y = aFixed ? a.Y : bFixed ? b.Y : Math.Max(a.Y, b.Y);
                    path[i] = new Point(a.X, y); path[i + 1] = new Point(b.X, y);
                }
                else
                {
                    // A sideways exit pins its end's x; a vertical exit lets the stretch move sideways only if
                    // it is the other end that is pinned. With neither pinned, collapse to the leftmost x.
                    int x = bFixed ? b.X : aFixed && !endVertical ? a.X : aFixed ? Math.Min(a.X, b.X) : Math.Min(a.X, b.X);
                    path[i] = new Point(x, a.Y); path[i + 1] = new Point(x, b.Y);
                }
                changed = true;
            }
            if (!changed) break;
            bool anyDiag = false;
            for (int i = 0; i + 1 < path.Count; i++)
                if (path[i].X != path[i + 1].X && path[i].Y != path[i + 1].Y) { anyDiag = true; break; }
            if (!anyDiag) break;
        }
    }

    // Snap runs that are almost axis-aligned: a stretch within one pixel of vertical joins a single x, and one

    // within one pixel of horizontal joins a single y. Done before the corner merge so rounding wobble does not

    // hide a staircase from it.

    private static void CollapseNearAxis(List<Point> path)

    {

        for (int i = 0; i + 1 < path.Count; i++)

        {

            var a = path[i]; var b = path[i + 1];

            if (a == b) continue;

            if (Math.Abs(a.X - b.X) <= 1 && Math.Abs(a.Y - b.Y) >= 2) { int x = (a.X + b.X) / 2; path[i] = new Point(x, a.Y); path[i + 1] = new Point(x, b.Y); }

            else if (Math.Abs(a.Y - b.Y) <= 1 && Math.Abs(a.X - b.X) >= 2) { int y = (a.Y + b.Y) / 2; path[i] = new Point(a.X, y); path[i + 1] = new Point(b.X, y); }

        }

    }


    // True when the point at this index is an end of the line and already sits on the border of its own box.
    private static bool Anchored(List<Point> path, int i, Rectangle from, Rectangle to)
    {
        if (i != 0 && i != path.Count - 1) return false;
        var r = i == 0 ? from : to;
        var q = path[i];
        return (q.Y == r.Top || q.Y == r.Bottom) && r.Left <= q.X && q.X <= r.Right
            || (q.X == r.Left || q.X == r.Right) && r.Top <= q.Y && q.Y <= r.Bottom;
    }

    // Slide each end of the line onto the border of the box it joins, keeping the direction of the run that
    // follows it: a start below its box drops up to the bottom edge at the same x, a start beside its box
    // runs across to the nearer side at the same y. The mirror image for the end.
    private static void AnchorEnds(List<Point> path, Rectangle from, Rectangle to)
    {
        if (path.Count < 2) return;

        var q = path[0];
        if (!OnBorder(q, from))
        {
            Point? fixedPoint = null;
            if (q.Y > from.Bottom && from.Left <= q.X && q.X <= from.Right)
                fixedPoint = new Point(q.X, from.Bottom);
            else if (q.X < from.Left && from.Top <= q.Y && q.Y <= from.Bottom)
                fixedPoint = new Point(from.Left, q.Y);
            else if (q.X > from.Right && from.Top <= q.Y && q.Y <= from.Bottom)
                fixedPoint = new Point(from.Right, q.Y);
            if (fixedPoint.HasValue) path[0] = fixedPoint.Value;
        }

        var z = path[path.Count - 1];
        if (!OnBorder(z, to))
        {
            Point? fixedPoint = null;
            if (z.Y < to.Top && to.Left <= z.X && z.X <= to.Right)
                fixedPoint = new Point(z.X, to.Top);
            else if (z.X < to.Left && to.Top <= z.Y && z.Y <= to.Bottom)
                fixedPoint = new Point(to.Left, z.Y);
            else if (z.X > to.Right && to.Top <= z.Y && z.Y <= to.Bottom)
                fixedPoint = new Point(to.Right, z.Y);
            if (fixedPoint.HasValue) path[path.Count - 1] = fixedPoint.Value;
        }
    }

    private static bool OnBorder(Point q, Rectangle r) =>
        (q.Y == r.Top || q.Y == r.Bottom) && r.Left <= q.X && q.X <= r.Right
        || (q.X == r.Left || q.X == r.Right) && r.Top <= q.Y && q.Y <= r.Bottom;

    /// <summary>Transform a routed curve into the same screen frame the boxes use: y flipped around the
    /// bounding-box top, x shifted, then offset by headroom. Rather than mutating MSAGL segment
    /// properties (many of them return value-only), the route is kept as its transformed sample points;
    /// rectilinear routes sampled densely reproduce their straight runs exactly.</summary>
    internal static List<MsaglPoint> TransformCurvePoints(ICurve curve, int shiftX, double bboxTop, int headroom)
    {
        var pts = new List<MsaglPoint>();
        // Walk the route segment by segment so every corner lands exactly where MSAGL put it. Uniform
        // sampling was tried first and lost corners to its own spacing, which broke long straight runs
        // into staircases. Lines contribute their ends; anything curved is sampled along that one segment
        // only, dense enough that the bend reads smooth without erasing the runs around it.
        void AddExact(MsaglPoint q)
        {
            var s = ToScreen(q, shiftX, bboxTop, headroom);
            if (pts.Count > 0 && Math.Abs(pts[pts.Count - 1].X - s.X) < 0.01 &&
                Math.Abs(pts[pts.Count - 1].Y - s.Y) < 0.01) return;
            pts.Add(s);
        }
        void Walk(ICurve seg)
        {
            switch (seg)
            {
                case Curve compound:
                    foreach (var sub in compound.Segments) Walk(sub);
                    break;
                case LineSegment line:
                    AddExact(line.Start);
                    AddExact(line.End);
                    break;
                case Polyline poly:
                    foreach (var q in poly) AddExact(q);
                    break;
                default:
                    if (seg != null && seg.Length > 0)
                    {
                        int steps = Math.Max(8, (int)Math.Ceiling(seg.Length / 2.5));
                        for (double par = seg.ParStart, step = (seg.ParEnd - seg.ParStart) / steps;
                             par <= seg.ParEnd + 1e-9; par += step)
                            AddExact(seg[Math.Min(par, seg.ParEnd)]);
                    }
                    break;
            }
        }
        Walk(curve);
        return pts;
    }

    private static MsaglPoint ToScreen(MsaglPoint p, int shiftX, double top, int headroom) =>
        new(p.X + shiftX, Math.Round(top - p.Y) + headroom);

    /// <summary>Add one point unless it repeats the last or lies straight along the run, which is what keeps
    /// every part of a line either flat or upright for the crossing measurement. A sample that wobbles from
    /// the previous point by only a few pixels on one axis - the router's rounding creeping around a bend -
    /// is first pulled onto the other axis, so the bend collapses to its one real corner instead of leaving
    /// a staircase.</summary>
    private static void AddPoint(List<Point> path, MsaglPoint p)
    {
        var q = new Point((int)Math.Round(p.X), (int)Math.Round(p.Y));
        if (path.Count >= 1)
        {
            var last = path[path.Count - 1];
            // Once the line has a direction - the run between its last two points - keep following it: a
            // sample that drifts sideways from that run is rounding a bend, and pulling it back onto the
            // run is what turns the bend's samples into one corner where the direction really changes.
            if (path.Count >= 2)
            {
                var before = path[path.Count - 2];
                if (before.X == last.X && Math.Abs(q.X - last.X) <= 3) q = new Point(last.X, q.Y);
                else if (before.Y == last.Y && Math.Abs(q.Y - last.Y) <= 3) q = new Point(q.X, last.Y);
            }
            else if (Math.Abs(q.X - last.X) <= 1 && Math.Abs(q.Y - last.Y) <= 1) { return; }
            if (q == last) return;
        }
        if (path.Count >= 2)
        {
            var a = path[path.Count - 2]; var b = path[path.Count - 1];
            if ((a.X == b.X && b.X == q.X) || (a.Y == b.Y && b.Y == q.Y)) { path[path.Count - 1] = q; return; }
        }
        path.Add(q);
    }

    /// <summary>
    /// Turn a line that leaves or enters its box at an angle into one that leaves and enters on the flat.
    /// The router routes to the middle of each node, so near the root - where a dozen routes fan out - most
    /// leave diagonally; the checker can never accept such a start, and no flattening turns it into runs.
    /// So: find the first point outside the source box, move the line's beginning there, and step back out
    /// of the box along a straight drop or run to the border. The target end gets the same treatment from
    /// the other side. If no clean exit exists - the route hugs its box the whole way - the line is marked
    /// empty here and dropped by the caller rather than drawn wrong.
    /// </summary>
    private static void TrimToBoxes(List<Point> path, Rectangle from, Rectangle to, List<Rectangle> allBoxes)
    {
        if (path.Count < 2) return;

        // A route that ends inside its box runs along a row where the two boxes sit side by side: no vertical
        // exit exists anywhere, and any end forced onto a border would drag the line through the box. Such a
        // line is marked empty here and dropped by the caller.
        // Removed blanket early-clear: RectilinearToCenter starts every route inside its source box, so this check used to wipe out all of them before RewriteEnd ever got a chance to find an escape.

        // The source end: MSAGL starts inside its box and leaves at an angle whenever several routes fan out
        // of the same node. Rather than keep that slant, find where the route first escapes below the box,
        // move the start to that x on the bottom edge, and delete everything between. The same trick from the
        // other side for the target end. If no escape exists - the route hugs its box the whole way - the line
        // is marked empty here and dropped by the caller rather than drawn wrong.
        if (!RewriteEnd(path, from, allBoxes, true)) { path.Clear(); return; }
        ((List<Point>)path).Reverse();
        if (!RewriteEnd(path, to, allBoxes, false)) { path.Clear(); return; }
        ((List<Point>)path).Reverse();

        // Points that ended up in one place or straight along a run carry nothing: fold them away so the line
        // keeps only its corners.
        for (int i = path.Count - 2; i >= 1; i--)
        {
            var a = path[i - 1]; var b = path[i]; var c = path[i + 1];
            if (b == a || b == c || (a.X == b.X && b.X == c.X) || (a.Y == b.Y && b.Y == c.Y)) path.RemoveAt(i);
        }
    }

    /// <summary>
    /// Rebuild one end of the line so it leaves/enters its box on the flat. The list is ordered from this end
    /// inwards. Scan forward for the first sample that has fully cleared the box - below it, and to one side
    /// of every other box, with the straight drop from the border staying clear as well; a route that passes
    /// through a neighbour on the way out cannot use that exit. Move the start to (x, border) at that x and
    /// discard the samples behind it. Returns false when no such escape exists.
    /// </summary>
    private static bool RewriteEnd(List<Point> path, Rectangle box, List<Rectangle> allBoxes, bool sourceEnd)
    {
        // First try the vertical escape: the first sample clear below (for a start) or above (for an end,
        // whose list is reversed so the arrow's tip reads as this end), with the straight run from the border
        // at that x not passing through any neighbour. Then the sideways escape: the first sample clear of a
        // side at a height inside the box's band, with the horizontal run to it staying clear. A route whose
        // neighbour boxes block every exit is left for the caller to drop.
        for (int i = 1; i < path.Count; i++)
        {
            var q = path[i];
            bool clearY = sourceEnd ? q.Y > box.Bottom : q.Y < box.Top;
            if (!clearY) continue;
            if (q.X <= box.Left + 1 || q.X >= box.Right - 1) continue; // the escape must be under/over the box, on the flat
            bool blocked = false;
            foreach (var r in allBoxes)
            {
                if (r == box) continue;
                int runTop = Math.Min(box.Bottom, q.Y), runBottom = Math.Max(box.Bottom, q.Y);
                if (r.X < q.X && q.X < r.Right - 1 && r.Y < runBottom && runTop < r.Bottom) { blocked = true; break; }
            }
            if (blocked) continue;
            path[0] = new Point(q.X, sourceEnd ? box.Bottom : box.Top);
            if (i > 1) path.RemoveRange(1, i - 1);
            return true;
        }

        for (int i = 1; i < path.Count; i++)
        {
            var q = path[i];
            if (q.Y < box.Top || q.Y > box.Bottom) continue; // only a sideways exit at the box's own height
            bool left = q.X < box.Left, right = q.X > box.Right;
            if (!left && !right) continue;
            int xEdge = left ? box.Left : box.Right;
            bool blocked = false;
            foreach (var r in allBoxes)
            {
                if (r == box) continue;
                int runLeft = Math.Min(xEdge, q.X), runRight = Math.Max(xEdge, q.X);
                if (r.Y < q.Y && q.Y < r.Bottom - 1 && r.X < runRight && runLeft < r.Right) { blocked = true; break; }
            }
            if (blocked) continue;
            path[0] = new Point(xEdge, q.Y);
            if (i > 1) path.RemoveRange(1, i - 1);
            return true;
        }
        return false;
    }


    /// <summary>
    /// Last resort for a line that still threads a box: find the run buried inside one and move it to the
    /// top edge of the highest row whose boxes sit below where the run is, so the line passes over the row
    /// instead of through it. Only an interior stretch - never the ends, which belong to the boxes joined
    /// - is moved, and only when moving it does not bury it in another box. Returns false when no such
    /// lift exists, leaving the caller to drop the line.
    /// </summary>
    private static bool LiftAboveRow(List<Point> path, int[] boxTops)
    {
        for (int i = 1; i + 1 < path.Count - 1; i++)
        {
            var a = path[i]; var b = path[i + 1];
            if (!(a.X == b.X || a.Y == b.Y)) continue;
            foreach (var r in BoxesForLift)
            {
                if (!r.Contains(a) || !r.Contains(b)) continue;
                int left = Math.Min(a.X, b.X), right = Math.Max(a.X, b.X);
                int top = Math.Min(a.Y, b.Y), bottom = Math.Max(a.Y, b.Y);
                bool buriedX = r.X < left && right < r.Right - 1;
                bool buriedY = r.Y < top && bottom < r.Bottom - 1;
                if (!(buriedX || buriedY)) continue;
                // The row this box belongs to: its top edge is the highest boxTop at or below the run.
                int rowTop = -1;
                foreach (int y in boxTops) { if (y <= Math.Min(top, bottom) + 2 && y > rowTop) rowTop = y; }
                if (rowTop < 0) continue;
                int ny = rowTop - 4;   // a clear lane above the row
                var pa = new Point(a.X, ny); var pb = new Point(b.X, ny);
                bool flatRun = true;
                foreach (var q in BoxesForLift)
                    if ((q.Contains(pa) || q.Contains(pb)) && q != r) { flatRun = false; break; }
                if (!flatRun) continue;
                path[i] = pa; path[i + 1] = pb;
                return true;
            }
        }
        return false;
    }

    // Set while placing so LiftAboveRow can see every box without threading it through arguments.
    private static List<Rectangle> BoxesForLift = new();


    /// <summary>
    /// True when any part of the line runs through a box that neither end belongs to. A part counts as flat
    /// when it is axis-aligned within one pixel: MSAGL's rounding leaves parts a pixel off the axis, and
    /// those should read as flat runs rather than diagonals threading a box. Anything steeper has already
    /// been flattened by SquashDiagonals or dropped by the caller.
    /// </summary>
    private static bool ThroughBox(List<Point> path, List<Rectangle> boxes)
    {
        for (int i = 0; i + 1 < path.Count; i++)
        {
            var a = path[i]; var b = path[i + 1];
            if (a == b) continue;
            bool flat = Math.Abs(a.X - b.X) <= 1 || Math.Abs(a.Y - b.Y) <= 1;
            int left = Math.Min(a.X, b.X), right = Math.Max(a.X, b.X);
            int top = Math.Min(a.Y, b.Y), bottom = Math.Max(a.Y, b.Y);
            foreach (var r in boxes)
            {
                if (right <= r.X || r.Right <= left || bottom <= r.Y || r.Bottom <= top) continue;
                bool touchA = r.Contains(a), touchB = r.Contains(b);
                if (touchA && touchB) continue;
                if (!flat) return true;
                bool buriedX = r.X < left && right < r.Right - 1;
                bool buriedY = r.Y < top && bottom < r.Bottom - 1;
                if (buriedX || buriedY) return true;
            }
        }
        return false;
    }


    private static Point SnapOut(Point p, Rectangle from)
    {
        if (p.Y >= from.Bottom - 2 && from.Left <= p.X && p.X <= from.Right)
            return new Point(p.X, from.Bottom);
        if (p.X <= from.Left + 2 && from.Top <= p.Y && p.Y <= from.Bottom)
            return new Point(from.Left, p.Y);
        if (p.X >= from.Right - 2 && from.Top <= p.Y && p.Y <= from.Bottom)
            return new Point(from.Right, p.Y);
        return p;
    }

    private static Point SnapIn(Point p, Rectangle to)
    {
        if (fromAbove(p, to)) return new Point(p.X, to.Bottom);
        if (p.Y >= to.Top && p.Y <= to.Bottom)
            return Math.Abs(p.X - to.Left) <= Math.Abs(p.X - to.Right)
                ? new Point(to.Left, p.Y) : new Point(to.Right, p.Y);
        return p;
    }
    /// <summary>Routing mode picked by H3SED_MSAGL_ROUTING for A/B experiments; default RectilinearToCenter.</summary>
    private static Microsoft.Msagl.Core.Routing.EdgeRoutingMode MsaglRoutingFromEnv()
    {
        var v = Environment.GetEnvironmentVariable("H3SED_MSAGL_ROUTING");
        if (string.IsNullOrEmpty(v)) return Microsoft.Msagl.Core.Routing.EdgeRoutingMode.RectilinearToCenter;
        return Enum.TryParse(v, true, out Microsoft.Msagl.Core.Routing.EdgeRoutingMode m) ? m
            : Microsoft.Msagl.Core.Routing.EdgeRoutingMode.RectilinearToCenter;
    }

    private static bool fromAbove(Point p, Rectangle to) =>
        p.Y >= to.Top - 2 && p.Y <= to.Bottom && to.Left <= p.X && p.X <= to.Right;
}
