using VisionCortex;

namespace VTracer;

public interface IOptimizerPass
{
    void Run(VectorDoc document);
}

/// <summary>Rounds document coordinates to a fixed decimal precision.</summary>
public sealed class QuantizePass(uint precision) : IOptimizerPass
{
    public uint Precision { get; } = precision;

    public void Run(VectorDoc document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var factor = Math.Pow(10, Precision);
        PointF64 Round(PointF64 point) => new(
            Math.Round(point.X * factor, MidpointRounding.AwayFromZero) / factor,
            Math.Round(point.Y * factor, MidpointRounding.AwayFromZero) / factor);

        foreach (var shape in document.Shapes)
            foreach (var subPath in shape.Path.SubPaths)
                for (var i = 0; i < subPath.Commands.Count; i++)
                    subPath.Commands[i] = subPath.Commands[i] switch
                    {
                        PathCmd.MoveTo move => new PathCmd.MoveTo(Round(move.Point)),
                        PathCmd.LineTo line => new PathCmd.LineTo(Round(line.Point)),
                        PathCmd.CubicTo cubic => new PathCmd.CubicTo(Round(cubic.Control1), Round(cubic.Control2), Round(cubic.End)),
                        _ => subPath.Commands[i],
                    };
    }
}

/// <summary>Removes duplicate and redundant collinear line segments after quantization.</summary>
public sealed class CleanupPass : IOptimizerPass
{
    private const double CoincidentEpsilon = 1e-6;
    private const double CollinearEpsilon = 1e-4;

    public void Run(VectorDoc document)
    {
        ArgumentNullException.ThrowIfNull(document);
        foreach (var shape in document.Shapes)
        {
            var cleaned = new MultiPath();
            foreach (var subPath in shape.Path.SubPaths)
            {
                var result = Clean(subPath);
                if (result.Commands.Any(static command => command is PathCmd.LineTo or PathCmd.CubicTo)) cleaned.Add(result);
            }
            shape.Path = cleaned;
        }
        for (var i = document.Shapes.Count - 1; i >= 0; i--)
            if (document.Shapes[i].Path.IsEmpty) document.Shapes.RemoveAt(i);
    }

    private static SubPath Clean(SubPath source)
    {
        var output = new SubPath();
        var previous = default(PointF64);
        var last = default(PointF64);
        foreach (var command in source.Commands)
        {
            switch (command)
            {
                case PathCmd.MoveTo move:
                    output.Commands.Add(move);
                    previous = last = move.Point;
                    break;
                case PathCmd.LineTo line:
                    if (Approx(last, line.Point)) break;
                    if (output.Commands.Count > 0 && output.Commands[^1] is PathCmd.LineTo && Collinear(previous, last, line.Point))
                    {
                        output.Commands[^1] = line;
                        last = line.Point;
                        break;
                    }
                    output.Commands.Add(line);
                    previous = last;
                    last = line.Point;
                    break;
                case PathCmd.CubicTo cubic:
                    output.Commands.Add(cubic);
                    previous = last;
                    last = cubic.End;
                    break;
                case PathCmd.Close:
                    output.Commands.Add(command);
                    break;
            }
        }
        return output;
    }

    private static bool Approx(PointF64 a, PointF64 b) => Math.Abs(a.X - b.X) < CoincidentEpsilon && Math.Abs(a.Y - b.Y) < CoincidentEpsilon;

    private static bool Collinear(PointF64 a, PointF64 b, PointF64 c)
    {
        var cross = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        var baseLength = Math.Sqrt(Math.Pow(c.X - a.X, 2) + Math.Pow(c.Y - a.Y, 2));
        return baseLength < CoincidentEpsilon || Math.Abs(cross / baseLength) < CollinearEpsilon;
    }
}
