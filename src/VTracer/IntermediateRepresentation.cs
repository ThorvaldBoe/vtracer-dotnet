using VisionCortex;

namespace VTracer;

/// <summary>The final appearance of a vector shape.</summary>
public readonly record struct Paint(Color Color)
{
    public static Paint Solid(Color color) => new(color);
}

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
public sealed record Shape(Paint Paint, MultiPath Path);

/// <summary>The output IR consumed by optimizers and the SVG writer.</summary>
public sealed class VectorDoc(uint width, uint height)
{
    public uint Width { get; } = width;
    public uint Height { get; } = height;
    public IList<Shape> Shapes { get; } = new List<Shape>();
}

/// <summary>A mask for one color region. Set pixels are represented row-major.</summary>
public sealed class RegionMask
{
    private readonly bool[] _pixels;
    public uint Width { get; }
    public uint Height { get; }
    public IReadOnlyList<bool> Pixels => _pixels;

    public RegionMask(uint width, uint height)
    {
        Width = width;
        Height = height;
        _pixels = new bool[checked((int)((ulong)width * height))];
    }

    public bool Get(uint x, uint y) => _pixels[Index(x, y)];
    public void Set(uint x, uint y, bool value) => _pixels[Index(x, y)] = value;
    public ulong Area => (ulong)_pixels.Count(static pixel => pixel);

    private int Index(uint x, uint y)
    {
        if (x >= Width || y >= Height) throw new ArgumentOutOfRangeException(nameof(x), "Pixel coordinates are outside the region mask.");
        return checked((int)((ulong)y * Width + x));
    }
}

/// <summary>A layer of regions painted over the image canvas.</summary>
public sealed record Layer(Color Color, IList<RegionMask> Regions);

/// <summary>Ordered frontend output: flat color layers over a raster canvas.</summary>
public sealed class Segmentation(uint width, uint height)
{
    public uint Width { get; } = width;
    public uint Height { get; } = height;
    public IList<Layer> Layers { get; } = new List<Layer>();
}
