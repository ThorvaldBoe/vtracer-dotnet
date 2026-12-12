using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class SimplifyCurvesUnitTests
{
    private static readonly SimplifyCurves Pass = new(1.0, Math.PI / 3.0);

    [Fact]
    public void RightAngleCornerSurvivesAsAnExactSharedAnchor()
    {
        var chain = StraightChain(new PointF64(0, 0), new PointF64(50, 0), 5);
        chain.AddRange(StraightChain(new PointF64(50, 0), new PointF64(50, 50), 5));

        var output = Pass.SimplifyOpen(chain);

        Assert.Equal(2, output.Count);
        Assert.Equal(new PointF64(50, 0), output[0][3]);
        Assert.Equal(new PointF64(50, 0), output[1][0]);
        Assert.Equal(new PointF64(0, 0), output[0][0]);
        Assert.Equal(new PointF64(50, 50), output[1][3]);
    }

    [Fact]
    public void RingSimplificationRotatesItsSeamAndKeepsSquareCorners()
    {
        PointF64[] corners = [new(0, 0), new(60, 0), new(60, 60), new(0, 60)];
        var chain = new List<PointF64[]>();
        for (int i = 0; i < corners.Length; i++)
            chain.AddRange(StraightChain(corners[i], corners[(i + 1) % corners.Length], 3));
        chain = chain.Skip(1).Concat(chain.Take(1)).ToList();

        var output = Pass.SimplifyRing(chain);

        Assert.Equal(4, output.Count);
        Assert.Equal(output[0][0], output[^1][3]);
        var anchors = output.Select(static curve => curve[0]).ToArray();
        Assert.All(corners, corner => Assert.Contains(corner, anchors));
    }

    [Fact]
    public void CircularArcsMergeWithinTheConfiguredTolerance()
    {
        const double radius = 50, tolerance = 0.5;
        const int count = 8;
        double step = Math.PI / 2 / count;
        var chain = Enumerable.Range(0, count).Select(index => Arc(radius, index * step, (index + 1) * step)).ToArray();
        var pass = new SimplifyCurves(tolerance, Math.PI / 3);

        var output = pass.SimplifyOpen(chain);

        Assert.InRange(output.Count, 1, count - 1);
        foreach (var curve in output)
            for (int sample = 0; sample <= 32; sample++)
            {
                var point = CubicAt(curve, sample / 32.0);
                double radialError = Math.Abs(Math.Sqrt(point.X * point.X + point.Y * point.Y) - radius);
                Assert.True(radialError <= tolerance + 0.1, $"Curve deviates {radialError} from the circle.");
            }
    }

    [Fact]
    public void RefitNeverGrowsTheCubicChain()
    {
        var lone = new[] { Arc(50, 0, 1) };
        Assert.Equal(lone, Pass.SimplifyOpen(lone));

        PointF64[][] sCurve =
        [
            [new(0, 0), new(20, 40), new(30, 40), new(50, 0)],
            [new(50, 0), new(70, -40), new(80, -40), new(100, 0)],
        ];
        var tight = new SimplifyCurves(0.01, Math.PI / 3);

        Assert.True(tight.SimplifyOpen(sCurve).Count <= sCurve.Length);
    }

    [Fact]
    public void PolylineGeometryPassesThroughUnchangedForOpenAndRingPaths()
    {
        var open = new SubPath();
        open.Commands.Add(new PathCmd.MoveTo(new(0, 0)));
        open.Commands.Add(new PathCmd.LineTo(new(1, 0)));
        open.Commands.Add(new PathCmd.LineTo(new(2, 0)));
        var ring = new SubPath();
        ring.Commands.Add(new PathCmd.MoveTo(new(0, 0)));
        ring.Commands.Add(new PathCmd.LineTo(new(3, 0)));
        ring.Commands.Add(new PathCmd.LineTo(new(3, 3)));
        ring.Commands.Add(new PathCmd.Close());
        var path = new MultiPath(); path.Add(open); path.Add(ring);
        var document = new VectorDoc(4, 4);
        document.Shapes.Add(new Shape(Paint.Solid(Color.Black), path));
        var before = path.SubPaths.Select(static subPath => subPath.Commands.ToArray()).ToArray();

        Pass.Apply(document);

        Assert.Equal(before[0], path.SubPaths[0].Commands);
        Assert.Equal(before[1], path.SubPaths[1].Commands);
    }

    private static List<PointF64[]> StraightChain(PointF64 start, PointF64 end, int count)
    {
        PointF64 At(double t) => new(start.X + (end.X - start.X) * t, start.Y + (end.Y - start.Y) * t);
        PointF64[] Cubic(double from, double to) =>
        [At(from), At(from + (to - from) / 3), At(from + 2 * (to - from) / 3), At(to)];
        return Enumerable.Range(0, count).Select(index => Cubic((double)index / count, (double)(index + 1) / count)).ToList();
    }

    private static PointF64[] Arc(double radius, double start, double end)
    {
        double handle = 4.0 / 3.0 * Math.Tan((end - start) / 4.0);
        var p0 = new PointF64(radius * Math.Cos(start), radius * Math.Sin(start));
        var p3 = new PointF64(radius * Math.Cos(end), radius * Math.Sin(end));
        return
        [
            p0,
            new PointF64(p0.X - handle * radius * Math.Sin(start), p0.Y + handle * radius * Math.Cos(start)),
            new PointF64(p3.X + handle * radius * Math.Sin(end), p3.Y - handle * radius * Math.Cos(end)),
            p3,
        ];
    }

    private static PointF64 CubicAt(IReadOnlyList<PointF64> curve, double t)
    {
        double u = 1 - t, b0 = u * u * u, b1 = 3 * u * u * t, b2 = 3 * u * t * t, b3 = t * t * t;
        return new(b0 * curve[0].X + b1 * curve[1].X + b2 * curve[2].X + b3 * curve[3].X,
            b0 * curve[0].Y + b1 * curve[1].Y + b2 * curve[2].Y + b3 * curve[3].Y);
    }
}
