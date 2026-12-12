using VisionCortex;

namespace VTracer;

public enum Clustering { ColorCluster, Binary, Watershed }
public enum Hierarchical { Stacked, Cutout }
public enum FitMode { Pixel, Polygon, Spline }
public enum Preset { Bw, Poster, Photo }

/// <summary>Fields that determine whether a cached segmentation can be reused.</summary>
public readonly struct SegmentKey : IEquatable<SegmentKey>
{
    public Clustering Clustering { get; }
    public int ColorPrecision { get; }
    public int LayerDifference { get; }
    public ulong FilterSpeckle { get; }
    public byte BinaryThreshold { get; }
    public bool BinaryAdaptive { get; }
    public uint BinaryAdaptiveWindow { get; }
    public double BinaryAdaptiveT { get; }
    public uint WatershedDetail { get; }

    internal SegmentKey(Config config)
    {
        Clustering = config.Clustering;
        ColorPrecision = config.ColorPrecision;
        LayerDifference = config.LayerDifference;
        FilterSpeckle = config.FilterSpeckle;
        BinaryThreshold = config.BinaryThreshold;
        BinaryAdaptive = config.BinaryAdaptive;
        BinaryAdaptiveWindow = config.BinaryAdaptiveWindow;
        BinaryAdaptiveT = config.BinaryAdaptiveT;
        WatershedDetail = config.WatershedDetail;
    }

    public bool Equals(SegmentKey other) => Clustering == other.Clustering
        && ColorPrecision == other.ColorPrecision
        && LayerDifference == other.LayerDifference
        && FilterSpeckle == other.FilterSpeckle
        && BinaryThreshold == other.BinaryThreshold
        && BinaryAdaptive == other.BinaryAdaptive
        && BinaryAdaptiveWindow == other.BinaryAdaptiveWindow
        && BinaryAdaptiveT == other.BinaryAdaptiveT
        && WatershedDetail == other.WatershedDetail;

    public override bool Equals(object? obj) => obj is SegmentKey other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(
        HashCode.Combine(Clustering, ColorPrecision, LayerDifference, FilterSpeckle),
        HashCode.Combine(BinaryThreshold, BinaryAdaptive, BinaryAdaptiveWindow, BinaryAdaptiveT), WatershedDetail);
    public static bool operator ==(SegmentKey left, SegmentKey right) => left.Equals(right);
    public static bool operator !=(SegmentKey left, SegmentKey right) => !left.Equals(right);
}

/// <summary>VTracer pipeline options. Default values match the 1.0.0 Rust crate.</summary>
public sealed class Config
{
    public Clustering Clustering { get; set; } = Clustering.ColorCluster;
    public Hierarchical Hierarchical { get; set; } = Hierarchical.Stacked;
    public ulong FilterSpeckle { get; set; } = 4;
    public int ColorPrecision { get; set; } = 6;
    public int LayerDifference { get; set; } = 16;
    public FitMode Mode { get; set; } = FitMode.Spline;
    public int CornerThreshold { get; set; } = 60;
    public double LengthThreshold { get; set; } = 4.0;
    public ulong MaxIterations { get; set; } = 10;
    public int SpliceThreshold { get; set; } = 45;
    public double? Simplify { get; set; }
    public uint? PathPrecision { get; set; } = 2;
    public List<Color> Palette { get; set; } = [];
    public ulong? MaxColors { get; set; }
    public byte Optimize { get; set; } = 1;
    public byte BinaryThreshold { get; set; } = 128;
    public bool BinaryAdaptive { get; set; }
    public uint BinaryAdaptiveWindow { get; set; }
    public double BinaryAdaptiveT { get; set; } = 15.0;
    public uint WatershedDetail { get; set; } = 128;

    public static Config FromPreset(Preset preset) => preset switch
    {
        Preset.Bw => new() { Clustering = Clustering.Binary },
        Preset.Poster => new() { ColorPrecision = 8 },
        Preset.Photo => new()
        {
            FilterSpeckle = 10,
            ColorPrecision = 8,
            LayerDifference = 48,
            CornerThreshold = 180,
        },
        _ => throw new ArgumentOutOfRangeException(nameof(preset)),
    };

    public ulong SpeckleArea => checked(FilterSpeckle * FilterSpeckle);
    public SegmentKey SegmentKey() => new(this);

    /// <summary>Assembles the currently ported stages into a runnable pipeline.</summary>
    public Pipeline Build()
    {
        IFrontend frontend = Clustering switch
        {
            Clustering.Binary => new BinaryFrontend
            {
                Threshold = BinaryAdaptive ? new Threshold.Adaptive(BinaryAdaptiveWindow, BinaryAdaptiveT)
                    : new Threshold.Fixed(BinaryThreshold),
                MinArea = SpeckleArea,
            },
            Clustering.ColorCluster => new ColorClusterFrontend
            {
                ColorPrecisionLoss = 8 - this.ColorPrecision,
                LayerDifference = this.LayerDifference,
                GoodMinArea = SpeckleArea,
            },
            Clustering.Watershed => new WatershedFrontend { Detail = WatershedDetail, MinArea = checked((int)SpeckleArea) },
            _ => throw VTracerException.Unsupported($"clustering mode {Clustering}"),
        };
        IColorFitter[] fitters = Palette.Count > 0
            ? [new FixedPalette(Palette), new MergeAdjacent()]
            : MaxColors.HasValue
                ? [new AutoQuantize(MaxColors.Value), new MergeAdjacent()]
                : [new Identity()];
        IOptimizerPass[] optimizers = Optimize == 0
            ? []
            : [new QuantizePass(PathPrecision ?? 2), new CleanupPass()];
        var writer = new SvgWriter
        {
            Relative = Optimize != 0,
            Shorthands = Optimize > 1,
            Precision = PathPrecision,
        };
        var fitParams = FitParams.FromDegrees(CornerThreshold, LengthThreshold, MaxIterations, SpliceThreshold);
        ICurvePass[] curvePasses = Simplify is > 0
            ? [new SimplifyCurves(Simplify.Value, fitParams.CornerThresholdRadians)]
            : [];
        var mergeDifference = Clustering == Clustering.Watershed
            ? (int)Math.Max((255L - WatershedDetail) / 8, 2)
            : LayerDifference;
        return new Pipeline(frontend, fitters, Mode, fitParams, curvePasses, optimizers, writer, Hierarchical, mergeDifference);
    }

    public static Clustering ParseClustering(string value) => value switch
    {
        "color-cluster" or "colorcluster" or "color" => Clustering.ColorCluster,
        "binary" or "bw" or "BW" => Clustering.Binary,
        "watershed" => Clustering.Watershed,
        _ => throw new FormatException($"unknown clustering {value}"),
    };

    public static Hierarchical ParseHierarchical(string value) => value switch
    {
        "stacked" => Hierarchical.Stacked,
        "cutout" => Hierarchical.Cutout,
        _ => throw new FormatException($"unknown hierarchical mode {value}"),
    };

    public static FitMode ParseFitMode(string value) => value switch
    {
        "pixel" or "none" => FitMode.Pixel,
        "polygon" => FitMode.Polygon,
        "spline" => FitMode.Spline,
        _ => throw new FormatException($"unknown fit mode {value}"),
    };

    public static Preset ParsePreset(string value) => value switch
    {
        "bw" => Preset.Bw,
        "poster" => Preset.Poster,
        "photo" => Preset.Photo,
        _ => throw new FormatException($"unknown preset {value}"),
    };
}
