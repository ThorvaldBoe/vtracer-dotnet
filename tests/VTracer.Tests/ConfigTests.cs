using Xunit;

namespace VTracer.Tests;

public sealed class ConfigTests
{
    [Fact]
    public void DefaultOptionsMatchVTracer100()
    {
        var config = new Config();

        Assert.Equal(Clustering.ColorCluster, config.Clustering);
        Assert.Equal(Hierarchical.Stacked, config.Hierarchical);
        Assert.Equal(4UL, config.FilterSpeckle);
        Assert.Equal(6, config.ColorPrecision);
        Assert.Equal(16, config.LayerDifference);
        Assert.Equal(FitMode.Spline, config.Mode);
        Assert.Equal(60, config.CornerThreshold);
        Assert.Equal(4.0, config.LengthThreshold);
        Assert.Equal(10UL, config.MaxIterations);
        Assert.Equal(45, config.SpliceThreshold);
        Assert.Null(config.Simplify);
        Assert.Equal(2U, config.PathPrecision);
        Assert.Equal(1, config.Optimize);
        Assert.Equal(128, config.BinaryThreshold);
        Assert.Equal(15.0, config.BinaryAdaptiveT);
        Assert.Equal(128U, config.WatershedDetail);
    }

    [Fact]
    public void PresetsChangeOnlyTheirDocumentedFields()
    {
        var bw = Config.FromPreset(Preset.Bw);
        var poster = Config.FromPreset(Preset.Poster);
        var photo = Config.FromPreset(Preset.Photo);

        Assert.Equal(Clustering.Binary, bw.Clustering);
        Assert.Equal(6, bw.ColorPrecision);
        Assert.Equal(8, poster.ColorPrecision);
        Assert.Equal(4UL, poster.FilterSpeckle);
        Assert.Equal(10UL, photo.FilterSpeckle);
        Assert.Equal(8, photo.ColorPrecision);
        Assert.Equal(48, photo.LayerDifference);
        Assert.Equal(180, photo.CornerThreshold);
        Assert.Equal(4.0, photo.LengthThreshold);
    }

    [Fact]
    public void SegmentKeyIncludesSegmentationOptionsAndIgnoresRenderingOptions()
    {
        var config = new Config();
        var original = config.SegmentKey();
        config.Mode = FitMode.Pixel;
        config.PathPrecision = 5;
        config.Palette.Add(VisionCortex.Color.Black);
        Assert.Equal(original, config.SegmentKey());

        config.BinaryThreshold++;
        Assert.NotEqual(original, config.SegmentKey());
    }

    [Theory]
    [InlineData("color-cluster", Clustering.ColorCluster)]
    [InlineData("color", Clustering.ColorCluster)]
    [InlineData("bw", Clustering.Binary)]
    [InlineData("BW", Clustering.Binary)]
    [InlineData("watershed", Clustering.Watershed)]
    public void ParsesClusteringNames(string input, Clustering expected) => Assert.Equal(expected, Config.ParseClustering(input));

    [Fact]
    public void UnknownNamesRetainHelpfulErrorMessages()
    {
        var error = Assert.Throws<FormatException>(() => Config.ParseFitMode("smooth"));
        Assert.Equal("unknown fit mode smooth", error.Message);
    }

    [Fact]
    public void BuildSupportsWatershedAndReportsUnportedCompositing()
    {
        var pipeline = new Config { Clustering = Clustering.Watershed, Mode = FitMode.Pixel }.Build();
        Assert.IsType<WatershedFrontend>(pipeline.Frontend);

        var error = Assert.Throws<VTracerException>(() => new Config { Hierarchical = Hierarchical.Cutout }.Build());
        Assert.Equal(ErrorKind.Unsupported, error.Kind);
        Assert.Equal("unsupported: hierarchical mode Cutout", error.Message);
    }

    [Fact]
    public void BuildAddsDirectFloCurvesSimplificationWhenRequested()
    {
        var pipeline = new Config { Simplify = 1.5 }.Build();
        Assert.Single(pipeline.CurvePasses);
    }
}
