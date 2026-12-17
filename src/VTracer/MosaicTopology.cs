using VisionCortex;

namespace VTracer;

public readonly record struct RegionId(uint Value)
{
    public static RegionId Outside => new(uint.MaxValue);
    public bool IsOutside => Value == uint.MaxValue;
}

/// <summary>A flattened topmost-paint partition used by mosaic composition.</summary>
public sealed class LabelMap
{
    public uint Width { get; }
    public uint Height { get; }
    public uint[] Labels { get; }
    public IReadOnlyList<Paint> Paints { get; private set; }

    private LabelMap(uint width, uint height, uint[] labels, IReadOnlyList<Paint> paints)
    { Width = width; Height = height; Labels = labels; Paints = paints; }

    public uint Label(int x, int y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height) return uint.MaxValue;
        return Labels[y * (int)Width + x];
    }

    public static LabelMap FromSegmentation(Segmentation segmentation)
    {
        ArgumentNullException.ThrowIfNull(segmentation);
        int width = checked((int)segmentation.Width), height = checked((int)segmentation.Height);
        var labels = Enumerable.Repeat(uint.MaxValue, checked(width * height)).ToArray();
        var paints = segmentation.Layers.Select(static layer => layer.Paint).ToArray();
        for (int id = 0; id < segmentation.Layers.Count; id++)
        {
            var mask = segmentation.Layers[id].Mask;
            for (int y = 0; y < mask.Image.Height; y++)
                for (int x = 0; x < mask.Image.Width; x++)
                    if (mask.Image.GetPixel(x, y))
                    {
                        int px = mask.Offset.X + x, py = mask.Offset.Y + y;
                        if ((uint)px < (uint)width && (uint)py < (uint)height) labels[py * width + px] = (uint)id;
                    }
        }
        return new LabelMap(segmentation.Width, segmentation.Height, labels, paints);
    }

    public void MergeSimilar(int maximumDifference)
    {
        int count = Paints.Count;
        if (maximumDifference < 0 || count < 2) return;
        var area = new long[count];
        foreach (uint id in Labels) if (id != uint.MaxValue) area[id]++;
        var sums = new long[count][];
        for (int id = 0; id < count; id++)
        {
            var color = Paints[id].Color;
            sums[id] = [color.R * area[id], color.G * area[id], color.B * area[id]];
        }
        var pairs = new HashSet<(uint A, uint B)>();
        int width = (int)Width, height = (int)Height;
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
        {
            uint a = Label(x, y);
            if (a == uint.MaxValue) continue;
            if (x + 1 < width) AddPair(a, Label(x + 1, y));
            if (y + 1 < height) AddPair(a, Label(x, y + 1));
        }
        void AddPair(uint a, uint b) { if (b != uint.MaxValue && a != b) pairs.Add(a < b ? (a, b) : (b, a)); }
        int Difference(uint a, uint b)
        {
            int d = 0;
            for (int channel = 0; channel < 3; channel++)
                d += (int)Math.Abs(sums[a][channel] / Math.Max(1, area[a]) - sums[b][channel] / Math.Max(1, area[b]));
            return d;
        }
        var ordered = pairs.OrderBy(pair => Difference(pair.A, pair.B)).ThenBy(static pair => pair.A).ThenBy(static pair => pair.B).ToArray();
        var parent = Enumerable.Range(0, count).Select(static i => (uint)i).ToArray();
        uint Find(uint id)
        {
            while (parent[id] != id) { parent[id] = parent[parent[id]]; id = parent[id]; }
            return id;
        }
        bool changed;
        do
        {
            changed = false;
            foreach (var (left, right) in ordered)
            {
                uint a = Find(left), b = Find(right);
                if (a == b || Difference(a, b) > maximumDifference) continue;
                parent[b] = a;
                for (int channel = 0; channel < 3; channel++) sums[a][channel] += sums[b][channel];
                area[a] += area[b];
                changed = true;
            }
        } while (changed);
        var remap = Enumerable.Repeat(uint.MaxValue, count).ToArray();
        var paints = new List<Paint>();
        for (int i = 0; i < Labels.Length; i++)
        {
            uint id = Labels[i];
            if (id == uint.MaxValue) continue;
            uint root = Find(id);
            if (remap[root] == uint.MaxValue)
            {
                remap[root] = (uint)paints.Count;
                long n = Math.Max(1, area[root]);
                paints.Add(Paint.Solid(new Color((byte)(sums[root][0] / n), (byte)(sums[root][1] / n), (byte)(sums[root][2] / n))));
            }
            Labels[i] = remap[root];
        }
        Paints = paints;
    }
}

public readonly record struct SegmentReference(int Segment, bool Forward);

public sealed class BoundaryNode(PointI32 corner)
{
    public PointI32 Corner { get; } = corner;
    public SegmentReference?[] Outgoing { get; } = new SegmentReference?[4];
}

public sealed record BoundarySegment(IReadOnlyList<PointI32> Points, int? StartNode, int? EndNode,
    uint LeftRegion, uint RightRegion, byte FirstDirection, byte LastDirection)
{
    public bool IsRing => StartNode is null;
}

/// <summary>Topological graph of unique unit-lattice boundaries between labels.</summary>
public sealed class BoundaryGraph
{
    private static readonly (int X, int Y)[] Direction = [(0, -1), (1, 0), (0, 1), (-1, 0)];
    private readonly LabelMap _map;
    private readonly int _width, _height;
    private readonly int[] _nodeAt;
    private readonly bool[] _visitedVertical, _visitedHorizontal;
    private readonly List<BoundaryNode> _nodes = [];
    private readonly List<BoundarySegment> _segments = [];

    private BoundaryGraph(LabelMap map)
    {
        _map = map; _width = checked((int)map.Width); _height = checked((int)map.Height);
        _nodeAt = Enumerable.Repeat(-1, (_width + 1) * (_height + 1)).ToArray();
        _visitedVertical = new bool[(_width + 1) * _height];
        _visitedHorizontal = new bool[_width * (_height + 1)];
    }

    public IReadOnlyList<BoundaryNode> Nodes => _nodes;
    public IReadOnlyList<BoundarySegment> Segments => _segments;

    public static BoundaryGraph Extract(LabelMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var graph = new BoundaryGraph(map);
        graph.Classify(); graph.TraceNodeSegments(); graph.TraceRings();
        return graph;
    }

    private int CornerIndex(int x, int y) => y * (_width + 1) + x;
    private byte EdgeMask(int x, int y)
    {
        uint nw = _map.Label(x - 1, y - 1), ne = _map.Label(x, y - 1), sw = _map.Label(x - 1, y), se = _map.Label(x, y);
        byte mask = 0;
        if (nw != ne) mask |= 1;
        if (ne != se) mask |= 2;
        if (sw != se) mask |= 4;
        if (nw != sw) mask |= 8;
        return mask;
    }
    private (uint Left, uint Right) SidePixels(int x, int y, int d)
    {
        uint nw = _map.Label(x - 1, y - 1), ne = _map.Label(x, y - 1), sw = _map.Label(x - 1, y), se = _map.Label(x, y);
        return d switch { 0 => (nw, ne), 1 => (ne, se), 2 => (se, sw), 3 => (sw, nw), _ => throw new ArgumentOutOfRangeException(nameof(d)) };
    }
    private (bool Vertical, int Index) EdgeSlot(int x, int y, int d) => d switch
    {
        0 => (true, (y - 1) * (_width + 1) + x),
        1 => (false, y * _width + x),
        2 => (true, y * (_width + 1) + x),
        3 => (false, y * _width + x - 1),
        _ => throw new ArgumentOutOfRangeException(nameof(d)),
    };
    private bool IsVisited(int x, int y, int d)
    {
        var (vertical, index) = EdgeSlot(x, y, d);
        return vertical ? _visitedVertical[index] : _visitedHorizontal[index];
    }
    private void MarkVisited(int x, int y, int d)
    {
        var (vertical, index) = EdgeSlot(x, y, d);
        if (vertical) _visitedVertical[index] = true; else _visitedHorizontal[index] = true;
    }
    private void Classify()
    {
        for (int y = 0; y <= _height; y++) for (int x = 0; x <= _width; x++)
            if (System.Numerics.BitOperations.PopCount(EdgeMask(x, y)) >= 3)
            {
                _nodeAt[CornerIndex(x, y)] = _nodes.Count;
                _nodes.Add(new BoundaryNode(new PointI32(x, y)));
            }
    }
    private int? NodeAt(int x, int y)
    {
        int id = _nodeAt[CornerIndex(x, y)];
        return id < 0 ? null : id;
    }
    private (List<PointI32> Points, int LastDirection, int EndX, int EndY) Walk(int x0, int y0, int direction)
    {
        var points = new List<PointI32> { new(x0, y0) };
        int x = x0, y = y0, d = direction;
        while (true)
        {
            MarkVisited(x, y, d);
            x += Direction[d].X; y += Direction[d].Y;
            points.Add(new PointI32(x, y));
            byte mask = EdgeMask(x, y);
            if (System.Numerics.BitOperations.PopCount(mask) >= 3 || x == x0 && y == y0) return (points, d, x, y);
            int reverse = (d + 2) % 4;
            for (int candidate = 0; candidate < 4; candidate++)
                if (candidate != reverse && (mask & (1 << candidate)) != 0) { d = candidate; break; }
        }
    }
    private void TraceNodeSegments()
    {
        for (int nodeId = 0; nodeId < _nodes.Count; nodeId++)
        {
            var corner = _nodes[nodeId].Corner; int x = corner.X, y = corner.Y;
            byte mask = EdgeMask(x, y);
            for (int direction = 0; direction < 4; direction++)
            {
                if ((mask & (1 << direction)) == 0 || IsVisited(x, y, direction)) continue;
                var side = SidePixels(x, y, direction);
                var walk = Walk(x, y, direction);
                int endNode = NodeAt(walk.EndX, walk.EndY) ?? throw new InvalidOperationException("A node segment ended away from a node.");
                int id = _segments.Count;
                _segments.Add(new BoundarySegment(walk.Points, nodeId, endNode, side.Left, side.Right, (byte)direction, (byte)walk.LastDirection));
                _nodes[nodeId].Outgoing[direction] = new SegmentReference(id, true);
                _nodes[endNode].Outgoing[(walk.LastDirection + 2) % 4] = new SegmentReference(id, false);
            }
        }
    }
    private void TraceRings()
    {
        for (int y = 0; y <= _height; y++) for (int x = 0; x <= _width; x++)
        {
            byte mask = EdgeMask(x, y);
            for (int direction = 0; direction < 4; direction++)
            {
                if ((mask & (1 << direction)) == 0 || IsVisited(x, y, direction)) continue;
                var side = SidePixels(x, y, direction);
                var walk = Walk(x, y, direction);
                _segments.Add(new BoundarySegment(walk.Points, null, null, side.Left, side.Right, (byte)direction, 0));
            }
        }
    }
}

public static class MosaicComposer
{
    private static readonly int[] TurnOrder = [1, 0, 3];
    private const double SplineFitError = 10.0;

    /// <summary>Compose a seam-free partition using the exact shared pixel-corner polylines.</summary>
    public static VectorDoc ComposePixel(Segmentation segmentation, int mergeDifference = 16) =>
        Compose(segmentation, FitMode.Pixel, default, mergeDifference);

    public static VectorDoc Compose(Segmentation segmentation, FitMode mode, FitParams fitParams, int mergeDifference = 16,
        IReadOnlyList<ICurvePass>? curvePasses = null, IMosaicSegmentFitter? segmentFitter = null)
    {
        var map = LabelMap.FromSegmentation(segmentation);
        map.MergeSimilar(mergeDifference);
        var graph = BoundaryGraph.Extract(map);
        var fitted = graph.Segments.Select(segment =>
        {
            var geometry = segmentFitter is null
                ? Fit(segment, mode, fitParams, segment.IsRing)
                : segment.IsRing ? segmentFitter.FitRing(segment) : segmentFitter.FitOpen(segment);
            if (geometry is null) throw new InvalidOperationException("A mosaic segment fitter returned null geometry.");
            if (curvePasses is not null)
                foreach (var pass in curvePasses) geometry = ApplyPass(geometry, pass, segment.IsRing);
            return geometry;
        }).ToArray();
        var contours = Enumerable.Range(0, map.Paints.Count).Select(_ => new List<List<SegmentReference>>()).ToArray();
        var used = new bool[graph.Segments.Count, 2];
        for (int segmentId = 0; segmentId < graph.Segments.Count; segmentId++)
        {
            var segment = graph.Segments[segmentId];
            if (segment.IsRing) continue;
            for (int orientation = 0; orientation < 2; orientation++)
            {
                bool forward = orientation == 0;
                uint region = forward ? segment.LeftRegion : segment.RightRegion;
                if (region == uint.MaxValue || used[segmentId, orientation]) continue;
                var start = new SegmentReference(segmentId, forward);
                var contour = new List<SegmentReference>();
                var current = start;
                while (true)
                {
                    used[current.Segment, current.Forward ? 0 : 1] = true;
                    contour.Add(current);
                    var currentSegment = graph.Segments[current.Segment];
                    int nodeId = current.Forward ? currentSegment.EndNode!.Value : currentSegment.StartNode!.Value;
                    int directionIn = current.Forward ? currentSegment.LastDirection : (currentSegment.FirstDirection + 2) % 4;
                    var corner = graph.Nodes[nodeId].Corner;
                    int nextDirection = Successor(map, corner.X, corner.Y, directionIn, region);
                    current = graph.Nodes[nodeId].Outgoing[nextDirection]
                        ?? throw new InvalidOperationException("Boundary successor was not registered on its graph node.");
                    if (current == start) break;
                    if (contour.Count > graph.Segments.Count * 2) throw new InvalidOperationException("Boundary contour failed to close.");
                }
                contours[region].Add(contour);
            }
        }
        for (int segmentId = 0; segmentId < graph.Segments.Count; segmentId++)
        {
            var segment = graph.Segments[segmentId];
            if (!segment.IsRing) continue;
            if (segment.LeftRegion != uint.MaxValue)
                contours[segment.LeftRegion].Add([new SegmentReference(segmentId, true)]);
            if (segment.RightRegion != uint.MaxValue)
                contours[segment.RightRegion].Add([new SegmentReference(segmentId, false)]);
        }
        var document = new VectorDoc(segmentation.Width, segmentation.Height);
        for (int region = 0; region < contours.Length; region++)
        {
            var path = new MultiPath();
            foreach (var contour in contours[region])
            {
                var subPath = new SubPath();
                foreach (var reference in contour)
                {
                    Emit(fitted[reference.Segment], reference.Forward, subPath);
                }
                if (!subPath.IsEmpty) { subPath.Commands.Add(new PathCmd.Close()); path.Add(subPath); }
            }
            if (!path.IsEmpty) document.Shapes.Add(new Shape(map.Paints[region], path));
        }
        return document;
    }

    private static FittedGeometry Fit(BoundarySegment segment, FitMode mode, FitParams parameters, bool closed)
    {
        var points = segment.Points.Select(static point => new PointF64(point.X, point.Y)).ToArray();
        FittedGeometry fitted;
        if (mode == FitMode.Pixel || points.Length <= (closed ? 4 : 2)) fitted = new FittedGeometry.Polyline(points);
        else if (mode == FitMode.Polygon) fitted = new FittedGeometry.Polyline(SimplifyBoundary(points, closed));
        else if (mode == FitMode.Spline && closed)
        {
            var simplified = PathSimplify.LimitPenalties(new PathI32(segment.Points));
            var smoothPath = simplified.Smooth(parameters.CornerThresholdRadians, 8.0,
                parameters.LengthThreshold, Math.Max(1, parameters.MaxIterations));
            var spline = Spline.FromPathF64(smoothPath, parameters.SpliceThresholdRadians);
            var curves = spline.GetControlPoints().Select(static curve => curve.ToArray()).ToArray();
            fitted = curves.Length == 0 ? new FittedGeometry.Polyline(points) : new FittedGeometry.Beziers(curves);
        }
        else if (mode == FitMode.Spline)
        {
            var simplified = PathSimplify.LimitPenalties(new PathI32(segment.Points));
            if (simplified.Count <= 2)
            {
                fitted = new FittedGeometry.Polyline(simplified.Path.Select(static point => new PointF64(point.X, point.Y)).ToArray());
            }
            else
            {
                var path = simplified.ToPathF64();
                var corners = SubdivideSmooth.FindCorners(simplified, parameters.CornerThresholdRadians, closed: false);
                for (int iteration = 0; iteration < Math.Max(1, parameters.MaxIterations); iteration++)
                {
                    var result = SubdivideSmooth.SubdivideKeepCorners(path, corners, 8.0, parameters.LengthThreshold, closed: false);
                    path = result.Path; corners = result.Corners;
                    if (result.Done) break;
                }
                var splice = SubdivideSmooth.FindSplicePoints(path, parameters.SpliceThresholdRadians, closed: false);
                var cuts = splice.Select((isCut, index) => (isCut, index)).Where(static x => x.isCut).Select(static x => x.index).ToArray();
                var curvesOut = new List<PointF64[]>();
                for (int i = 0; i + 1 < cuts.Length; i++)
                    curvesOut.AddRange(SubdivideSmooth.FitPointsWithBeziers(path.Path.Skip(cuts[i]).Take(cuts[i + 1] - cuts[i] + 1).ToArray(), SplineFitError));
                if (curvesOut.Count == 0) fitted = new FittedGeometry.Polyline(path.Path.ToArray());
                else
                {
                    curvesOut[0][0] = points[0];
                    curvesOut[^1][3] = points[^1];
                    fitted = new FittedGeometry.Beziers(curvesOut.ToArray());
                }
            }
        }
        else throw new ArgumentOutOfRangeException(nameof(mode));
        return fitted;
    }

    private static FittedGeometry ApplyPass(FittedGeometry fitted, ICurvePass pass, bool closed)
    {
        var subPath = new SubPath();
        Emit(fitted, true, subPath);
        if (closed && !subPath.IsEmpty) subPath.Commands.Add(new PathCmd.Close());
        var path = new MultiPath(); path.Add(subPath);
        var document = new VectorDoc(1, 1); document.Shapes.Add(new Shape(Paint.Solid(Color.Black), path));
        pass.Apply(document);
        if (document.Shapes.Count == 0 || document.Shapes[0].Path.SubPaths.Count == 0) return fitted;
        var commands = document.Shapes[0].Path.SubPaths[0].Commands;
        if (commands.FirstOrDefault() is not PathCmd.MoveTo move) return fitted;
        var points = new List<PointF64> { move.Point };
        var curves = new List<PointF64[]>();
        var current = move.Point;
        foreach (var command in commands.Skip(1))
        {
            switch (command)
            {
                case PathCmd.LineTo line: points.Add(line.Point); current = line.Point; break;
                case PathCmd.CubicTo cubic:
                    curves.Add([current, cubic.Control1, cubic.Control2, cubic.End]);
                    current = cubic.End; points.Add(current); break;
            }
        }
        return curves.Count > 0 ? new FittedGeometry.Beziers(curves.ToArray()) : new FittedGeometry.Polyline(points.ToArray());
    }

    // Simplify each shared boundary once so adjoining regions use identical edges.
    private static PointF64[] SimplifyBoundary(PointF64[] points, bool closed)
    {
        var line = CompressCollinear(points, closed);
        if (line.Length <= (closed ? 5 : 2)) return line;
        int last = line.Length - 1;
        var keep = new bool[line.Length];
        keep[0] = keep[last] = true;
        var ranges = new Stack<(int Start, int End)>();
        if (closed)
        {
            int split = 1;
            double farthest = -1;
            for (int i = 1; i < last; i++)
            {
                double dx = line[i].X - line[0].X, dy = line[i].Y - line[0].Y;
                double distance = dx * dx + dy * dy;
                if (distance > farthest) { farthest = distance; split = i; }
            }
            keep[split] = true;
            ranges.Push((0, split)); ranges.Push((split, last));
        }
        else ranges.Push((0, last));
        const double toleranceSquared = 0.51;
        while (ranges.TryPop(out var range))
        {
            var a = line[range.Start]; var b = line[range.End];
            double dx = b.X - a.X, dy = b.Y - a.Y, length = dx * dx + dy * dy;
            double maximum = -1;
            int index = -1;
            for (int i = range.Start + 1; i < range.End; i++)
            {
                double t = length == 0 ? 0 : Math.Clamp(((line[i].X - a.X) * dx + (line[i].Y - a.Y) * dy) / length, 0, 1);
                double x = line[i].X - a.X - t * dx, y = line[i].Y - a.Y - t * dy;
                double distance = x * x + y * y;
                if (distance > maximum) { maximum = distance; index = i; }
            }
            if (index < 0) continue;
            if (maximum <= toleranceSquared && PreservesPixelCenters(line, range.Start, range.End)) continue;
            keep[index] = true;
            ranges.Push((range.Start, index)); ranges.Push((index, range.End));
        }
        var result = line.Where((_, i) => keep[i]).ToArray();
        if (closed && result.Length < 4) return line;
        return result;
    }

    // A shortcut must leave every original pixel center on its original side.
    // Scan the closed area between the lattice boundary and the shortcut.
    private static bool PreservesPixelCenters(PointF64[] line, int start, int end)
    {
        double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
        for (int i = start; i <= end; i++)
        {
            minY = Math.Min(minY, line[i].Y); maxY = Math.Max(maxY, line[i].Y);
        }
        int first = (int)Math.Floor(minY), rows = (int)Math.Ceiling(maxY) - first;
        if (rows <= 0) return true;
        if (rows > 4096) return false;
        var crossings = new List<double>?[rows];
        void AddEdge(PointF64 a, PointF64 b)
        {
            if (a.Y == b.Y) return;
            int from = Math.Max(first, (int)Math.Floor(Math.Min(a.Y, b.Y)));
            int to = Math.Min(first + rows, (int)Math.Ceiling(Math.Max(a.Y, b.Y)));
            for (int y = from; y < to; y++)
            {
                double cy = y + 0.5;
                if (cy < Math.Min(a.Y, b.Y) || cy >= Math.Max(a.Y, b.Y)) continue;
                double x = a.X + (cy - a.Y) * (b.X - a.X) / (b.Y - a.Y);
                (crossings[y - first] ??= []).Add(x);
            }
        }
        for (int i = start; i < end; i++) AddEdge(line[i], line[i + 1]);
        AddEdge(line[end], line[start]);
        foreach (var row in crossings)
        {
            if (row is null) continue;
            row.Sort();
            for (int i = 0; i + 1 < row.Count; i += 2)
            {
                double left = row[i], right = row[i + 1];
                if (right - left < 1e-9) continue;
                double center = Math.Ceiling(left - 0.5 - 1e-9) + 0.5;
                if (center <= right + 1e-9) return false;
            }
        }
        return true;
    }

    private static PointF64[] CompressCollinear(PointF64[] points, bool closed)
    {
        if (points.Length <= 3) return points;
        bool repeated = points[0] == points[^1];
        int count = repeated ? points.Length - 1 : points.Length;
        var result = new List<PointF64>(points.Length);
        for (int i = 0; i < count; i++)
        {
            if (!closed && (i == 0 || i == count - 1) || closed && i == 0) { result.Add(points[i]); continue; }
            var previous = points[(i + count - 1) % count];
            var current = points[i];
            var next = points[(i + 1) % count];
            var cross = (current.X - previous.X) * (next.Y - current.Y) - (current.Y - previous.Y) * (next.X - current.X);
            if (Math.Abs(cross) > double.Epsilon) result.Add(current);
        }
        if (closed) result.Add(result[0]);
        return result.ToArray();
    }

    private static void Emit(FittedGeometry geometry, bool forward, SubPath subPath)
    {
        if (geometry is FittedGeometry.Polyline polyline)
        {
            var points = polyline.Points;
            IEnumerable<PointF64> ordered = forward ? points : points.Reverse();
            using var iterator = ordered.GetEnumerator();
            if (!iterator.MoveNext()) return;
            if (subPath.IsEmpty) subPath.Commands.Add(new PathCmd.MoveTo(iterator.Current));
            while (iterator.MoveNext()) subPath.Commands.Add(new PathCmd.LineTo(iterator.Current));
            return;
        }
        var curves = ((FittedGeometry.Beziers)geometry).Curves;
        if (curves.Length == 0) return;
        if (forward)
        {
            if (subPath.IsEmpty) subPath.Commands.Add(new PathCmd.MoveTo(curves[0][0]));
            foreach (var curve in curves) subPath.Commands.Add(new PathCmd.CubicTo(curve[1], curve[2], curve[3]));
        }
        else
        {
            if (subPath.IsEmpty) subPath.Commands.Add(new PathCmd.MoveTo(curves[^1][3]));
            for (int i = curves.Length - 1; i >= 0; i--)
                subPath.Commands.Add(new PathCmd.CubicTo(curves[i][2], curves[i][1], curves[i][0]));
        }
    }

    private static int Successor(LabelMap map, int x, int y, int incomingDirection, uint region)
    {
        foreach (int turn in TurnOrder)
        {
            int direction = (incomingDirection + turn) % 4;
            if (EdgePresent(map, x, y, direction) && LeftRegion(map, x, y, direction) == region) return direction;
        }
        throw new InvalidOperationException("No outgoing boundary edge keeps the current region on the left.");
    }
    private static bool EdgePresent(LabelMap map, int x, int y, int direction)
    {
        uint nw = map.Label(x - 1, y - 1), ne = map.Label(x, y - 1), sw = map.Label(x - 1, y), se = map.Label(x, y);
        return direction switch { 0 => nw != ne, 1 => ne != se, 2 => sw != se, 3 => nw != sw, _ => false };
    }
    private static uint LeftRegion(LabelMap map, int x, int y, int direction) => direction switch
    {
        0 => map.Label(x - 1, y - 1), 1 => map.Label(x, y - 1), 2 => map.Label(x, y), 3 => map.Label(x - 1, y),
        _ => uint.MaxValue,
    };
}
