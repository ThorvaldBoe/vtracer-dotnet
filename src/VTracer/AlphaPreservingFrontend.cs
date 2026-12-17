using VisionCortex;

namespace VTracer;

/// <summary>
/// Quantizes visible RGBA pixels into disjoint paint masks. Fully opaque images
/// use the ordinary color frontend. Transparent RGB is ignored.
/// </summary>
internal sealed class AlphaPreservingFrontend(IFrontend opaqueFrontend, int colorPrecision) : IFrontend
{
    private sealed class Bucket(Color color, int width, int height)
    {
        public Color Color { get; } = color;
        public List<int> Pixels { get; } = [];
        public int Left = width, Top = height, Right = -1, Bottom = -1;

        public void Add(int index, int x, int y)
        {
            Pixels.Add(index);
            Left = Math.Min(Left, x); Top = Math.Min(Top, y);
            Right = Math.Max(Right, x); Bottom = Math.Max(Bottom, y);
        }
    }

    public Segmentation Segment(ColorImage image) => SegmentCore(image, null);

    public Segmentation SegmentWithProgress(ColorImage image, PipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Check();
        var result = SegmentCore(image, context);
        context.Check();
        context.Report(Phase.Segment, 1f);
        return result;
    }

    private Segmentation SegmentCore(ColorImage image, PipelineContext? context)
    {
        ArgumentNullException.ThrowIfNull(image);
        int width = image.Width, height = image.Height;
        if (width == 0 || height == 0) throw VTracerException.EmptyImage();
        int count = checked(width * height);
        bool opaque = true;
        for (int p = 0; p < count; p++)
        {
            if ((p & 4095) == 0) context?.Check();
            if (image.GetPixelAt(p).A != 255) { opaque = false; break; }
        }
        if (opaque) return context is null ? opaqueFrontend.Segment(image) : opaqueFrontend.SegmentWithProgress(image, context);

        int step = 1 << Math.Clamp(8 - colorPrecision, 0, 7);
        byte Quantize(byte value, int quantum) => (byte)Math.Min(255, ((value + quantum / 2) / quantum) * quantum);
        var lookup = new Dictionary<Color, Bucket>();
        var buckets = new List<Bucket>();
        for (int p = 0; p < count; p++)
        {
            if ((p & 4095) == 0) context?.Check();
            var source = image.GetPixelAt(p);
            if (source.A == 0) continue;
            // Keep the two opacity endpoints exclusive to genuinely transparent
            // and opaque pixels, even at the edges of the quantization range.
            byte alpha = source.A == 255 ? (byte)255 : (byte)Math.Clamp((int)Quantize(source.A, 8), 1, 254);
            if (alpha == 0) continue;
            var color = new Color(Quantize(source.R, step), Quantize(source.G, step), Quantize(source.B, step), alpha);
            if (!lookup.TryGetValue(color, out var bucket))
            {
                bucket = new Bucket(color, width, height);
                lookup.Add(color, bucket); buckets.Add(bucket);
            }
            bucket.Add(p, p % width, p / width);
        }
        var result = new Segmentation((uint)width, (uint)height);
        foreach (var bucket in buckets)
        {
            context?.Check();
            var mask = new BinaryImage(bucket.Right - bucket.Left + 1, bucket.Bottom - bucket.Top + 1);
            foreach (int p in bucket.Pixels)
                mask.SetPixel(p % width - bucket.Left, p / width - bucket.Top, true);
            result.Layers.Add(new Layer(Paint.Solid(bucket.Color), new RegionMask(mask, new PointI32(bucket.Left, bucket.Top))));
        }
        return result;
    }
}
