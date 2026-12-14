using FloCurves;
using FloCurves.V0_8_1.Bezier;
using VisionCortex;

namespace VTracer;

public interface ICurvePass
{
    void Apply(VectorDoc document);
}

/// <summary>Re-fits smooth runs of cubic contours with the direct flo_curves 0.8.1 fitter.</summary>
public sealed class SimplifyCurves(double tolerance, double cornerThreshold) : ICurvePass
{
    public double Tolerance { get; } = tolerance;
    public double CornerThreshold { get; } = cornerThreshold;

    public void Apply(VectorDoc document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (Tolerance <= 0) return;
        foreach (var shape in document.Shapes)
            foreach (var subPath in shape.Path.SubPaths)
                SimplifySubPath(subPath);
    }

    public IReadOnlyList<PointF64[]> SimplifyOpen(IReadOnlyList<PointF64[]> chain) => SimplifyChain(chain, closed: false);
    public IReadOnlyList<PointF64[]> SimplifyRing(IReadOnlyList<PointF64[]> chain) => SimplifyChain(chain, closed: true);

    private void SimplifySubPath(SubPath subPath)
    {
        if (subPath.Commands.Count < 3 || subPath.Commands[0] is not PathCmd.MoveTo start) return;
        var isClosed = subPath.Commands[^1] is PathCmd.Close;
        var chain = new List<PointF64[]>();
        var current = start.Point;
        foreach (var command in subPath.Commands.Skip(1).Take(subPath.Commands.Count - 1 - (isClosed ? 1 : 0)))
        {
            if (command is PathCmd.CubicTo cubic)
            {
                chain.Add([current, cubic.Control1, cubic.Control2, cubic.End]);
                current = cubic.End;
            }
            else return;
        }
        if (chain.Count < 2) return;
        var simplified = SimplifyChain(chain, closed: isClosed);
        if (simplified.Count >= chain.Count) return;

        subPath.Commands.Clear();
        subPath.Commands.Add(new PathCmd.MoveTo(simplified[0][0]));
        foreach (var cubic in simplified)
            subPath.Commands.Add(new PathCmd.CubicTo(cubic[1], cubic[2], cubic[3]));
        if (isClosed) subPath.Commands.Add(new PathCmd.Close());
    }

    private IReadOnlyList<PointF64[]> SimplifyChain(IReadOnlyList<PointF64[]> source, bool closed)
    {
        if (Tolerance <= 0 || source.Count < 2) return source.ToArray();
        var chain = source.Select(static curve => curve.ToArray()).ToList();
        if (closed)
        {
            var seam = Enumerable.Range(0, chain.Count)
                .OrderByDescending(index => BreakAngle(chain[(index + chain.Count - 1) % chain.Count], chain[index]))
                .First();
            chain = chain.Skip(seam).Concat(chain.Take(seam)).ToList();
        }

        var cuts = new List<int> { 0 };
        for (var i = 1; i < chain.Count; i++)
            if (BreakAngle(chain[i - 1], chain[i]) >= CornerThreshold) cuts.Add(i);
        cuts.Add(chain.Count);

        var output = new List<PointF64[]>(chain.Count);
        for (var i = 0; i + 1 < cuts.Count; i++)
        {
            var run = chain.Skip(cuts[i]).Take(cuts[i + 1] - cuts[i]).ToArray();
            if (run.Length < 2) { output.AddRange(run); continue; }
            var refit = RefitRun(run);
            if (refit is { Count: > 0 } && refit.Count < run.Length) output.AddRange(refit);
            else output.AddRange(run);
        }
        return output;
    }

    private IReadOnlyList<PointF64[]>? RefitRun(IReadOnlyList<PointF64[]> run)
    {
        var startTangent = TangentOut(run[0]);
        var endTangent = TangentIn(run[^1]);
        if (startTangent is null || endTangent is null) return null;
        var samples = SampleRun(run);
        var fitted = CurveFitting.FitCurveCubic(
            samples.Select(static point => new Coord2(point.X, point.Y)).ToArray(),
            new Coord2(startTangent.Value.X, startTangent.Value.Y),
            new Coord2(-endTangent.Value.X, -endTangent.Value.Y),
            Tolerance);
        if (fitted.Count == 0) return null;

        PointF64 Convert(Coord2 point) => new(point.X, point.Y);
        var result = fitted.Select(curve => new[]
        {
            Convert(curve.StartPoint), Convert(curve.ControlPoints.Control1),
            Convert(curve.ControlPoints.Control2), Convert(curve.EndPoint),
        }).ToArray();
        result[0][0] = run[0][0];
        result[^1][3] = run[^1][3];
        return result;
    }

    private List<PointF64> SampleRun(IReadOnlyList<PointF64[]> run)
    {
        var spacing = Math.Clamp(Tolerance, 0.25, 1.0);
        var samples = new List<PointF64> { run[0][0] };
        foreach (var curve in run)
        {
            var length = Distance(curve[0], curve[1]) + Distance(curve[1], curve[2]) + Distance(curve[2], curve[3]);
            var count = Math.Clamp((int)Math.Ceiling(length / spacing), 1, 512);
            for (var step = 1; step <= count; step++) samples.Add(CubicAt(curve, (double)step / count));
        }
        return samples;
    }

    private static PointF64 CubicAt(IReadOnlyList<PointF64> curve, double t)
    {
        var u = 1 - t;
        var b0 = u * u * u; var b1 = 3 * u * u * t; var b2 = 3 * u * t * t; var b3 = t * t * t;
        return new(b0 * curve[0].X + b1 * curve[1].X + b2 * curve[2].X + b3 * curve[3].X,
            b0 * curve[0].Y + b1 * curve[1].Y + b2 * curve[2].Y + b3 * curve[3].Y);
    }

    private static PointF64? TangentIn(IReadOnlyList<PointF64> curve) =>
        Direction(curve[2], curve[3]) ?? Direction(curve[1], curve[3]) ?? Direction(curve[0], curve[3]);

    private static PointF64? TangentOut(IReadOnlyList<PointF64> curve) =>
        Direction(curve[0], curve[1]) ?? Direction(curve[0], curve[2]) ?? Direction(curve[0], curve[3]);

    private static PointF64? Direction(PointF64 a, PointF64 b)
    {
        var dx = b.X - a.X; var dy = b.Y - a.Y;
        var length = Math.Sqrt(dx * dx + dy * dy);
        return length < 1e-9 ? null : new(dx / length, dy / length);
    }

    private static double BreakAngle(IReadOnlyList<PointF64> previous, IReadOnlyList<PointF64> next)
    {
        var incoming = TangentIn(previous);
        var outgoing = TangentOut(next);
        if (incoming is not { } a || outgoing is not { } b) return Math.PI;
        return Math.Acos(Math.Clamp(a.X * b.X + a.Y * b.Y, -1.0, 1.0));
    }

    private static double Distance(PointF64 a, PointF64 b)
    {
        var dx = a.X - b.X; var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
