using VisionCortex;
using System.Buffers;

namespace VTracer;

/// <summary>Fits one region mask into closed contours in document coordinates.</summary>
public interface ICurveFitter
{
    IReadOnlyList<SubPath> FitRegion(RegionMask mask);
}

/// <summary>Uses VisionCortex tracing to implement VTracer's pixel, polygon, and spline fitters.</summary>
public sealed class VisionCortexCurveFitter(FitMode mode, FitParams parameters, bool preserveSmallShapes = false) : ICurveFitter
{
    public FitMode Mode { get; } = mode;
    public FitParams Parameters { get; } = parameters;

    public IReadOnlyList<SubPath> FitRegion(RegionMask mask)
    {
        ArgumentNullException.ThrowIfNull(mask);
        var simplifyMode = Mode switch
        {
            FitMode.Pixel => PathSimplifyMode.None,
            FitMode.Polygon => PathSimplifyMode.Polygon,
            FitMode.Spline => PathSimplifyMode.Spline,
            _ => throw new ArgumentOutOfRangeException(nameof(Mode)),
        };
        var result = new List<SubPath>();
        var components = mask.Image.ToClusters(diagonal: false).Items;
        if (components.Count == 1)
        {
            var rect = components[0].Rect;
            if (rect.Left == 0 && rect.Top == 0 && rect.Width == mask.Image.Width && rect.Height == mask.Image.Height)
                return FitComponentMask(mask);
        }
        foreach (var component in components)
        {
            var offset = new PointI32(checked(mask.Offset.X + component.Rect.Left),
                checked(mask.Offset.Y + component.Rect.Top));
            if (preserveSmallShapes && Mode == FitMode.Spline)
            {
                var local = component.ToBinaryImage();
                if (local.Area <= 16)
                {
                    foreach (var path in new VisionCortexCurveFitter(FitMode.Pixel, Parameters)
                        .FitRegion(new RegionMask(local, offset))) result.Add(path);
                    continue;
                }
            }
            var compound = Cluster.ImageToCompoundPath(offset, component.ToBinaryImage(), simplifyMode,
                Parameters.CornerThresholdRadians, Parameters.LengthThreshold, Parameters.MaxIterations,
                Parameters.SpliceThresholdRadians);
            AppendPaths(compound, result);
        }
        return result;
    }

    // The mask already has the bounds of its single connected component.
    internal IReadOnlyList<SubPath> FitComponentMask(RegionMask mask)
    {
        if (preserveSmallShapes && Mode == FitMode.Spline && mask.Area <= 16)
            return new VisionCortexCurveFitter(FitMode.Pixel, Parameters).FitRegion(mask);
        // The dependency normally clusters the entire inverted mask to find holes.
        // A scanline pass can establish that no holes exist without building clusters.
        if (Mode == FitMode.Spline && (long)mask.Image.Width * mask.Image.Height >= 1024 &&
            !HasInteriorHoleInConnectedMask(mask.Image))
        {
            // ImageToPath builds a complete boundary bitmap to find its first point.
            // The first foreground pixel in row-major order is always on the boundary.
            PointI32? first = null;
            for (int y = 0; y < mask.Image.Height && first is null; y++)
                for (int x = 0; x < mask.Image.Width; x++)
                    if (mask.Image.GetPixel(x, y)) { first = new PointI32(x, y); break; }
            if (first is null) return [];
            var boundary = new PathI32(new PathWalker(mask.Image, first.Value, true)).Simplify(true);
            var smoothed = boundary.Smooth(Parameters.CornerThresholdRadians, 8.0,
                Parameters.LengthThreshold, Parameters.MaxIterations);
            var spline = Spline.FromPathF64(smoothed, Parameters.SpliceThresholdRadians);
            spline.Offset(new PointF64(mask.Offset.X, mask.Offset.Y));
            return spline.IsEmpty ? [] : [Beziers(spline)];
        }
        var simplifyMode = Mode switch
        {
            FitMode.Pixel => PathSimplifyMode.None,
            FitMode.Polygon => PathSimplifyMode.Polygon,
            FitMode.Spline => PathSimplifyMode.Spline,
            _ => throw new ArgumentOutOfRangeException(nameof(Mode))
        };
        var compound = Cluster.ImageToCompoundPath(mask.Offset, mask.Image, simplifyMode,
            Parameters.CornerThresholdRadians, Parameters.LengthThreshold, Parameters.MaxIterations,
            Parameters.SpliceThresholdRadians);
        var result = new List<SubPath>();
        AppendPaths(compound, result);
        return result;
    }

    private static bool HasInteriorHoleInConnectedMask(BinaryImage image)
    {
        // For a single foreground component, the Euler characteristic with
        // 8-connected foreground and 4-connected background is 1 minus the
        // number of holes. The 2x2 lookup includes the zero-padded border.
        int width = image.Width, height = image.Height;
        var previous = ArrayPool<byte>.Shared.Rent(checked(width + 2));
        var current = ArrayPool<byte>.Shared.Rent(checked(width + 2));
        Array.Clear(previous, 0, width + 2);
        long quarters = 0;
        try
        {
            for (int y = 0; y <= height; y++)
            {
                current[0] = current[width + 1] = 0;
                for (int x = 0; x < width; x++)
                    current[x + 1] = y < height && image.GetPixel(x, y) ? (byte)1 : (byte)0;
                for (int x = 0; x <= width; x++)
                    quarters += (previous[x] | previous[x + 1] << 1 | current[x] << 2 | current[x + 1] << 3) switch
                    {
                        1 or 2 or 4 or 8 => 1,
                        7 or 11 or 13 or 14 => -1,
                        6 or 9 => -2,
                        _ => 0
                    };
                (previous, current) = (current, previous);
            }
            return quarters != 4;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(previous);
            ArrayPool<byte>.Shared.Return(current);
        }
    }

    private static void AppendPaths(CompoundPath compound, List<SubPath> result)
    {
        foreach (var element in compound.Paths)
        {
            var path = element switch
            {
                CompoundPathElement.IntegerPath integerPath => Polyline(integerPath.Value.Path
                    .Select(static point => new PointF64(point.X, point.Y)).ToArray()),
                CompoundPathElement.FloatPath floatPath => Polyline(floatPath.Value.Path.ToArray()),
                CompoundPathElement.SplinePath splinePath => Beziers(splinePath.Value),
                _ => new SubPath(),
            };
            if (!path.IsEmpty) result.Add(path);
        }
    }

    private static SubPath Polyline(IReadOnlyList<PointF64> points)
    {
        var path = new SubPath();
        if (points.Count < 2) return path;
        int count = points.Count - (points[0] == points[^1] ? 1 : 0);
        path.Commands.Add(new PathCmd.MoveTo(points[0]));
        for (int i = 1; i < count; i++) path.Commands.Add(new PathCmd.LineTo(points[i]));
        path.Commands.Add(new PathCmd.Close());
        return path;
    }

    private static SubPath Beziers(Spline spline)
    {
        var path = new SubPath();
        if (spline.IsEmpty || (spline.Points.Count - 1) % 3 != 0) return path;
        path.Commands.Add(new PathCmd.MoveTo(spline.Points[0]));
        for (int i = 1; i + 2 < spline.Points.Count; i += 3)
            path.Commands.Add(new PathCmd.CubicTo(spline.Points[i], spline.Points[i + 1], spline.Points[i + 2]));
        path.Commands.Add(new PathCmd.Close());
        return path;
    }
}
