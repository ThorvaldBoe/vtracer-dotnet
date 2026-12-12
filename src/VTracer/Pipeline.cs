using VisionCortex;

namespace VTracer;

/// <summary>A built VTracer pipeline for segmentation, geometry creation, and SVG output.</summary>
public sealed class Pipeline(IFrontend frontend, IReadOnlyList<IColorFitter> colorFitters, FitMode fitMode, IReadOnlyList<IOptimizerPass> optimizers, SvgWriter writer)
{
    public IFrontend Frontend { get; } = frontend ?? throw new ArgumentNullException(nameof(frontend));
    public IReadOnlyList<IColorFitter> ColorFitters { get; } = colorFitters ?? throw new ArgumentNullException(nameof(colorFitters));
    public FitMode FitMode { get; } = fitMode;
    public IReadOnlyList<IOptimizerPass> Optimizers { get; } = optimizers ?? throw new ArgumentNullException(nameof(optimizers));
    public SvgWriter Writer { get; } = writer ?? throw new ArgumentNullException(nameof(writer));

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
        var doc = new VectorDoc(segmentation.Width, segmentation.Height);
        foreach (var layer in segmentation.Layers)
        {
            var compound = Cluster.ImageToPaths(layer.Mask.Image,
                FitMode == FitMode.Polygon ? PathSimplifyMode.Polygon : PathSimplifyMode.None);
            var multiPath = new MultiPath();
            foreach (var path in compound)
            {
                if (path.Count == 0) continue;
                var subPath = new SubPath();
                var first = path[0];
                subPath.Commands.Add(new PathCmd.MoveTo(new(first.X + layer.Mask.Offset.X, first.Y + layer.Mask.Offset.Y)));
                var pointCount = path.Count;
                if (pointCount > 1 && path[0] == path[^1]) pointCount--;
                for (var i = 1; i < pointCount; i++)
                {
                    var point = path[i];
                    subPath.Commands.Add(new PathCmd.LineTo(new(point.X + layer.Mask.Offset.X, point.Y + layer.Mask.Offset.Y)));
                }
                subPath.Commands.Add(new PathCmd.Close());
                multiPath.Add(subPath);
            }
            if (!multiPath.IsEmpty) doc.Shapes.Add(new Shape(layer.Paint, multiPath));
        }
        return doc;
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
