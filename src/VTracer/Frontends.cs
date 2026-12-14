using VisionCortex;
using VisionCortex.ColorClusters;

namespace VTracer;

/// <summary>A frontend turns raster input into ordered paint layers.</summary>
public interface IFrontend
{
    Segmentation Segment(ColorImage image);
    Segmentation SegmentWithProgress(ColorImage image, PipelineContext context);
}

public abstract record Threshold
{
    private Threshold() { }
    public sealed record Fixed(byte Value) : Threshold;
    public sealed record Adaptive(uint Window, double T) : Threshold;

    public static Threshold Default => new Fixed(128);
    public static Threshold AdaptiveDefault => new Adaptive(0, 15.0);
}

/// <summary>Thresholds pixels to dark foreground and emits black connected regions.</summary>
public sealed class BinaryFrontend : IFrontend
{
    public Threshold Threshold { get; set; } = Threshold.Default;
    public bool Diagonal { get; set; }
    public ulong MinArea { get; set; }

    public Segmentation Segment(ColorImage image) => SegmentCore(image);

    public Segmentation SegmentWithProgress(ColorImage image, PipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Check();
        var segmentation = SegmentCore(image);
        context.Check();
        context.Report(Phase.Segment, 1f);
        return segmentation;
    }

    private Segmentation SegmentCore(ColorImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.Width == 0 || image.Height == 0) throw VTracerException.EmptyImage();
        var binary = Threshold switch
        {
            Threshold.Fixed fixedThreshold => image.ToBinaryImage(c => Intensity(c) < fixedThreshold.Value),
            Threshold.Adaptive adaptive => AdaptiveBradleyRoth(image, adaptive.Window, adaptive.T),
            _ => throw new InvalidOperationException("Unknown threshold mode."),
        };
        var clusters = binary.ToClusters(Diagonal);
        var segmentation = new Segmentation(checked((uint)image.Width), checked((uint)image.Height));
        foreach (var cluster in clusters.Items)
        {
            if ((ulong)cluster.Size < MinArea) continue;
            var offset = new PointI32(cluster.Rect.Left, cluster.Rect.Top);
            segmentation.Layers.Add(new Layer(Paint.Solid(Color.Black), new RegionMask(cluster.ToBinaryImage(), offset)));
        }
        return segmentation;
    }

    private static uint Intensity(Color color) => ((uint)color.R + color.G + color.B) / 3;

    private static BinaryImage AdaptiveBradleyRoth(ColorImage image, uint window, double t)
    {
        var width = image.Width;
        var height = image.Height;
        var table = SummedAreaTable.FromColorImage(image);
        var side = window == 0 ? Math.Max(Math.Min(width, height) / 8, 1) : checked((int)window);
        var half = side / 2;
        var factor = 1.0 - Math.Clamp(t, 0.0, 100.0) / 100.0;
        var output = new BinaryImage(width, height);
        for (var y = 0; y < height; y++)
        {
            var y0 = Math.Max(y - half, 0);
            var y1 = Math.Min(y + half, height - 1);
            for (var x = 0; x < width; x++)
            {
                var x0 = Math.Max(x - half, 0);
                var x1 = Math.Min(x + half, width - 1);
                var count = (double)(x1 - x0 + 1) * (y1 - y0 + 1);
                var sum = table.GetRegionSum(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
                var value = Intensity(image.GetPixel(x, y));
                output.SetPixel(x, y, value * count <= sum * factor);
            }
        }
        return output;
    }
}

/// <summary>Hierarchical RGB clustering frontend used by the classic VTracer pipeline.</summary>
public sealed class ColorClusterFrontend : IFrontend
{
    private static readonly Color[] KeyCandidates =
    [
        new(255, 0, 0), new(0, 255, 0), new(0, 0, 255),
        new(255, 255, 0), new(0, 255, 255), new(255, 0, 255),
    ];
    private const uint HierarchicalMax = uint.MaxValue;
    private const int BatchSize = 25600;

    public int ColorPrecisionLoss { get; set; } = 2;
    public int LayerDifference { get; set; } = 16;
    public ulong GoodMinArea { get; set; }

    public Segmentation Segment(ColorImage image)
    {
        var (prepared, runnerConfig) = Prepare(image);
        return CreateSegmentation(new Runner(runnerConfig, prepared).Run());
    }

    public Segmentation SegmentWithProgress(ColorImage image, PipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var (prepared, runnerConfig) = Prepare(image);
        var builder = new Runner(runnerConfig, prepared).Start();
        context.Report(Phase.Segment, 0f);
        float reported = 0f;
        while (!builder.Tick())
        {
            context.Check();
            // The dependency's second-stage denominator grows as clusters are
            // discovered, so its estimate can briefly regress. Keep the public
            // pipeline progress monotone while preserving the same completion.
            reported = Math.Max(reported, builder.Progress / 100f);
            context.Report(Phase.Segment, reported);
        }
        context.Check();
        var result = CreateSegmentation(builder.Result());
        context.Report(Phase.Segment, 1f);
        return result;
    }

    private (ColorImage Image, RunnerConfig Config) Prepare(ColorImage source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Width == 0 || source.Height == 0) throw VTracerException.EmptyImage();
        var image = ColorImage.FromRgbaBytes(source.Width, source.Height, source.Pixels.ToArray());
        var key = default(Color);
        if (ShouldKeyImage(image))
        {
            key = FindUnusedColor(image);
            for (var y = 0; y < image.Height; y++)
                for (var x = 0; x < image.Width; x++)
                    if (image.GetPixel(x, y).A == 0) image.SetPixel(x, y, key);
        }

        var area = checked(image.Width * image.Height);
        return (image, new RunnerConfig
        {
            Diagonal = LayerDifference == 0,
            Hierarchical = HierarchicalMax,
            BatchSize = BatchSize,
            GoodMinArea = checked((nuint)GoodMinArea),
            GoodMaxArea = checked((nuint)area),
            IsSameColorA = ColorPrecisionLoss,
            IsSameColorB = 1,
            DeepenDiff = LayerDifference,
            HollowNeighbours = 1,
            KeyColor = key,
            KeyingAction = KeyingAction.Discard,
        });
    }

    private static Segmentation CreateSegmentation(VisionCortex.ColorClusters.Clusters clusters)
    {
        var view = clusters.View();
        var segmentation = new Segmentation(view.Width, view.Height);
        for (var index = view.Output.Count - 1; index >= 0; index--)
        {
            var cluster = view.GetCluster(view.Output[index]);
            var image = cluster.ToImageWithHole(view.Width, false);
            var offset = new PointI32(cluster.Rect.Left, cluster.Rect.Top);
            segmentation.Layers.Add(new Layer(Paint.Solid(cluster.ResidueColor), new RegionMask(image, offset)));
        }
        return segmentation;
    }

    private static bool ShouldKeyImage(ColorImage image)
    {
        var threshold = (int)(image.Width * 2f * 0.2f);
        var transparent = 0;
        var rows = new[] { 0, image.Height / 4, image.Height / 2, 3 * image.Height / 4, image.Height - 1 };
        foreach (var y in rows)
            for (var x = 0; x < image.Width; x++)
            {
                if (image.GetPixel(x, y).A == 0) transparent++;
                if (transparent >= threshold) return true;
            }
        return false;
    }

    private static Color FindUnusedColor(ColorImage image)
    {
        var used = new HashSet<int>();
        foreach (var pixel in image.PixelsAsColors()) used.Add((pixel.R << 16) | (pixel.G << 8) | pixel.B);
        foreach (var candidate in KeyCandidates)
            if (!used.Contains((candidate.R << 16) | (candidate.G << 8) | candidate.B)) return candidate;

        for (var r = 0; r < 256; r += 37)
            for (var g = 0; g < 256; g += 37)
                for (var b = 0; b < 256; b += 37)
                {
                    var key = (r << 16) | (g << 8) | b;
                    if (!used.Contains(key)) return new((byte)r, (byte)g, (byte)b);
                }
        throw VTracerException.NoKeyColor();
    }
}
