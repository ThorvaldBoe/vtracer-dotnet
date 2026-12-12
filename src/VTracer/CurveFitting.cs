using VisionCortex;

namespace VTracer;

/// <summary>Fits one region mask into closed contours in document coordinates.</summary>
public interface ICurveFitter
{
    IReadOnlyList<SubPath> FitRegion(RegionMask mask);
}

/// <summary>Uses VisionCortex tracing to implement VTracer's pixel, polygon, and spline fitters.</summary>
public sealed class VisionCortexCurveFitter(FitMode mode, FitParams parameters) : ICurveFitter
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
        foreach (var component in mask.Image.ToClusters(diagonal: false).Items)
        {
            var offset = new PointI32(checked(mask.Offset.X + component.Rect.Left),
                checked(mask.Offset.Y + component.Rect.Top));
            var compound = Cluster.ImageToCompoundPath(offset, component.ToBinaryImage(), simplifyMode,
                Parameters.CornerThresholdRadians, Parameters.LengthThreshold, Parameters.MaxIterations,
                Parameters.SpliceThresholdRadians);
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
        return result;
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
