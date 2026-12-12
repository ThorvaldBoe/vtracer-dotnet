using VisionCortex;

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
