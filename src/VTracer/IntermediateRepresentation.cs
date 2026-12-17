using VisionCortex;

namespace VTracer;

/// <summary>The final appearance of a vector shape.</summary>
public readonly record struct Paint(Color Color)
{
    public static Paint Solid(Color color) => new(color);
}

/// <summary>An opaque two-stop gradient in document coordinates.</summary>
public abstract record GradientPaint(Color StartColor, Color EndColor);
public sealed record LinearGradientPaint(PointF64 Start, PointF64 End, Color StartColor, Color EndColor)
    : GradientPaint(StartColor, EndColor);
public sealed record RadialGradientPaint(PointF64 Center, double Radius, Color StartColor, Color EndColor)
    : GradientPaint(StartColor, EndColor);

/// <summary>A drawing command whose coordinates are in full document space.</summary>
public abstract record PathCmd
{
    private PathCmd() { }
    public sealed record MoveTo(PointF64 Point) : PathCmd;
    public sealed record LineTo(PointF64 Point) : PathCmd;
    public sealed record CubicTo(PointF64 Control1, PointF64 Control2, PointF64 End) : PathCmd;
    public sealed record Close : PathCmd;
}

/// <summary>One connected outline, usually beginning with MoveTo and ending with Close.</summary>
public sealed class SubPath
{
    private readonly List<PathCmd> _commands = [];
    public IList<PathCmd> Commands => _commands;
    public bool IsEmpty => _commands.Count == 0;
    public PointF64? Start => _commands.FirstOrDefault() is PathCmd.MoveTo move ? move.Point : null;
}

/// <summary>Several connected outlines, such as an outer ring and its holes.</summary>
public sealed class MultiPath
{
    private readonly List<SubPath> _subpaths = [];
    public IList<SubPath> SubPaths => _subpaths;
    public bool IsEmpty => _subpaths.All(static path => path.IsEmpty);
    public void Add(SubPath subPath)
    {
        ArgumentNullException.ThrowIfNull(subPath);
        if (!subPath.IsEmpty) _subpaths.Add(subPath);
    }
}

/// <summary>A filled shape in paint order.</summary>
public sealed record Shape
{
    public Paint Paint { get; set; }
    public GradientPaint? Gradient { get; init; }
    public MultiPath Path { get; set; }
    public Shape(Paint paint, MultiPath path)
    {
        Paint = paint;
        Path = path ?? throw new ArgumentNullException(nameof(path));
    }
}

/// <summary>The output IR consumed by optimizers and the SVG writer.</summary>
public sealed class VectorDoc(uint width, uint height)
{
    public uint Width { get; } = width;
    public uint Height { get; } = height;
    public IList<Shape> Shapes { get; } = new List<Shape>();
}

/// <summary>A local binary mask for a region, positioned on the full canvas.</summary>
public sealed class RegionMask
{
    public BinaryImage Image { get; }
    public PointI32 Offset { get; }
    public uint Width => checked((uint)Image.Width);
    public uint Height => checked((uint)Image.Height);
    public ulong Area => Image.Area;

    public RegionMask(BinaryImage image, PointI32 offset)
    {
        Image = image ?? throw new ArgumentNullException(nameof(image));
        Offset = offset;
    }

    public RegionMask Union(RegionMask other) => UnionAll([this, other]);

    public static RegionMask UnionAll(IReadOnlyList<RegionMask> masks)
    {
        ArgumentNullException.ThrowIfNull(masks);
        if (masks.Count == 0) return new(new BinaryImage(0, 0), default);

        var left = masks.Min(static mask => mask.Offset.X);
        var top = masks.Min(static mask => mask.Offset.Y);
        var right = masks.Max(static mask => checked(mask.Offset.X + mask.Image.Width));
        var bottom = masks.Max(static mask => checked(mask.Offset.Y + mask.Image.Height));
        var image = new BinaryImage(checked(right - left), checked(bottom - top));
        foreach (var mask in masks)
            for (var y = 0; y < mask.Image.Height; y++)
                for (var x = 0; x < mask.Image.Width; x++)
                    if (mask.Image.GetPixel(x, y))
                        image.SetPixel(checked(mask.Offset.X - left + x), checked(mask.Offset.Y - top + y), true);
        return new(image, new(left, top));
    }
}

/// <summary>A single paint layer over the canvas.</summary>
public sealed record Layer
{
    public Paint Paint { get; set; }
    public RegionMask Mask { get; init; }
    public Layer(Paint paint, RegionMask mask)
    {
        Paint = paint;
        Mask = mask ?? throw new ArgumentNullException(nameof(mask));
    }
}

/// <summary>Ordered frontend output: flat color layers over a raster canvas.</summary>
public sealed class Segmentation(uint width, uint height)
{
    public uint Width { get; } = width;
    public uint Height { get; } = height;
    public IList<Layer> Layers { get; } = new List<Layer>();
}
