using VisionCortex;

namespace VTracer;

/// <summary>A built VTracer pipeline for segmentation, geometry creation, and SVG output.</summary>
public sealed class Pipeline(IFrontend frontend, IReadOnlyList<IColorFitter> colorFitters, FitMode fitMode, FitParams fitParams, IReadOnlyList<ICurvePass> curvePasses, IReadOnlyList<IOptimizerPass> optimizers, SvgWriter writer, Hierarchical compositingMode = Hierarchical.Stacked, int mergeDifference = 16)
{
    public IFrontend Frontend { get; } = frontend ?? throw new ArgumentNullException(nameof(frontend));
    public IReadOnlyList<IColorFitter> ColorFitters { get; } = colorFitters ?? throw new ArgumentNullException(nameof(colorFitters));
    public FitMode FitMode { get; } = fitMode;
    public FitParams FitParams { get; } = fitParams;
    public IReadOnlyList<ICurvePass> CurvePasses { get; } = curvePasses ?? throw new ArgumentNullException(nameof(curvePasses));
    public IReadOnlyList<IOptimizerPass> Optimizers { get; } = optimizers ?? throw new ArgumentNullException(nameof(optimizers));
    public SvgWriter Writer { get; } = writer ?? throw new ArgumentNullException(nameof(writer));
    public Hierarchical CompositingMode { get; } = compositingMode;
    public int MergeDifference { get; } = mergeDifference;

    public VectorDoc Run(ColorImage image) => RunWithProgress(image, new CancelToken());

    public VectorDoc RunWithProgress(ColorImage image, CancelToken cancel, Action<Progress>? onProgress = null)
    {
        var context = new PipelineContext(cancel, onProgress);
        var segmentation = Frontend.SegmentWithProgress(image, context);
        return FinishCore(Clone(segmentation), context);
    }

    public Segmentation Segment(ColorImage image) => Frontend.Segment(image);

    public Segmentation SegmentWithProgress(ColorImage image, CancelToken cancel, Action<Progress>? onProgress = null) =>
        Frontend.SegmentWithProgress(image, new PipelineContext(cancel, onProgress));

    public VectorDoc Finish(Segmentation segmentation) => FinishWithProgress(segmentation, new CancelToken());

    public VectorDoc FinishWithProgress(Segmentation segmentation, CancelToken cancel, Action<Progress>? onProgress = null)
    {
        ArgumentNullException.ThrowIfNull(segmentation);
        return FinishCore(Clone(segmentation), new PipelineContext(cancel, onProgress));
    }

    public string ToSvg(ColorImage image) => Writer.Write(Run(image));

    private VectorDoc FinishCore(Segmentation segmentation, PipelineContext context)
    {
        foreach (var fitter in ColorFitters)
        {
            context.Check();
            fitter.Fit(segmentation);
        }

        context.Check();
        var doc = Compose(segmentation);
        if (CompositingMode == Hierarchical.Stacked)
            foreach (var pass in CurvePasses)
            {
                context.Check();
                pass.Apply(doc);
            }
        context.Report(Phase.Compose, 1f);
        var total = Math.Max(Optimizers.Count, 1);
        for (var index = 0; index < Optimizers.Count; index++)
        {
            context.Check();
            Optimizers[index].Run(doc);
            context.Report(Phase.Optimize, (index + 1f) / total);
        }
        context.Report(Phase.Optimize, 1f);
        return doc;
    }

    private VectorDoc Compose(Segmentation segmentation)
    {
        if (CompositingMode == Hierarchical.Cutout)
            return MosaicComposer.Compose(segmentation, FitMode, FitParams, MergeDifference, CurvePasses);
        var doc = new VectorDoc(segmentation.Width, segmentation.Height);
        foreach (var layer in segmentation.Layers)
        {
            var mode = FitMode switch
            {
                FitMode.Pixel => PathSimplifyMode.None,
                FitMode.Polygon => PathSimplifyMode.Polygon,
                FitMode.Spline => PathSimplifyMode.Spline,
                _ => throw new ArgumentOutOfRangeException(),
            };
            // ImageToCompoundPath expects one connected foreground component. A
            // palette fit can union non-adjacent layers into a mask with several
            // islands; trace each island so a merge never drops later contours.
            foreach (var component in layer.Mask.Image.ToClusters(diagonal: false).Items)
            {
                var offset = new PointI32(checked(layer.Mask.Offset.X + component.Rect.Left),
                    checked(layer.Mask.Offset.Y + component.Rect.Top));
                var compound = Cluster.ImageToCompoundPath(offset, component.ToBinaryImage(), mode,
                    FitParams.CornerThresholdRadians, FitParams.LengthThreshold, FitParams.MaxIterations,
                    FitParams.SpliceThresholdRadians);
                var multiPath = new MultiPath();
                foreach (var element in compound.Paths)
                {
                    switch (element)
                    {
                        case CompoundPathElement.IntegerPath integerPath:
                            multiPath.Add(Polyline(integerPath.Value.Path.Select(static p => new PointF64(p.X, p.Y)).ToArray()));
                            break;
                        case CompoundPathElement.FloatPath floatPath:
                            multiPath.Add(Polyline(floatPath.Value.Path.ToArray()));
                            break;
                        case CompoundPathElement.SplinePath splinePath:
                            multiPath.Add(Beziers(splinePath.Value));
                            break;
                    }
                }
                if (!multiPath.IsEmpty) doc.Shapes.Add(new Shape(layer.Paint, multiPath));
            }
        }
        return doc;
    }

    private static SubPath Polyline(IReadOnlyList<PointF64> points)
    {
        var subPath = new SubPath();
        if (points.Count < 2) return subPath;
        var pointCount = points.Count;
        if (points[0] == points[^1]) pointCount--;
        subPath.Commands.Add(new PathCmd.MoveTo(points[0]));
        for (var i = 1; i < pointCount; i++) subPath.Commands.Add(new PathCmd.LineTo(points[i]));
        subPath.Commands.Add(new PathCmd.Close());
        return subPath;
    }

    private static SubPath Beziers(Spline spline)
    {
        var subPath = new SubPath();
        if (spline.IsEmpty || (spline.Points.Count - 1) % 3 != 0) return subPath;
        subPath.Commands.Add(new PathCmd.MoveTo(spline.Points[0]));
        for (var i = 1; i + 2 < spline.Points.Count; i += 3)
            subPath.Commands.Add(new PathCmd.CubicTo(spline.Points[i], spline.Points[i + 1], spline.Points[i + 2]));
        subPath.Commands.Add(new PathCmd.Close());
        return subPath;
    }

    private static Segmentation Clone(Segmentation source)
    {
        var clone = new Segmentation(source.Width, source.Height);
        foreach (var layer in source.Layers)
            clone.Layers.Add(new Layer(layer.Paint,
                new RegionMask(layer.Mask.Image.Clone(), layer.Mask.Offset)));
        return clone;
    }
}

public readonly record struct FitParams(
    double CornerThresholdRadians,
    double LengthThreshold,
    int MaxIterations,
    double SpliceThresholdRadians)
{
    public static FitParams FromDegrees(int cornerThreshold, double lengthThreshold, ulong maxIterations, int spliceThreshold) =>
        new(cornerThreshold / 180.0 * Math.PI, lengthThreshold, checked((int)maxIterations), spliceThreshold / 180.0 * Math.PI);
}
