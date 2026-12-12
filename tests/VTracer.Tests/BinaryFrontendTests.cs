using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class BinaryFrontendTests
{
    [Fact]
    public void FixedThresholdUsesIntegerMeanAndStrictlyLessThan()
    {
        var image = Image(
            new Color(126, 126, 126), Color.White, new Color(127, 127, 127), new Color(128, 128, 128));

        var segmentation = new BinaryFrontend { Threshold = new Threshold.Fixed(128) }.Segment(image);

        Assert.Equal(2, segmentation.Layers.Count);
        Assert.Equal(1UL, segmentation.Layers[0].Mask.Area);
        Assert.Equal(new PointI32(0, 0), segmentation.Layers[0].Mask.Offset);
        Assert.Equal(new PointI32(3, 0), segmentation.Layers[1].Mask.Offset);
        Assert.All(segmentation.Layers, layer => Assert.Equal(Paint.Solid(Color.Black), layer.Paint));
    }

    [Fact]
    public void FiltersSmallComponentsAndCanJoinDiagonalPixels()
    {
        var image = new ColorImage(2, 2);
        image.SetPixel(0, 0, Color.Black);
        image.SetPixel(1, 0, Color.White);
        image.SetPixel(0, 1, Color.White);
        image.SetPixel(1, 1, Color.Black);
        var separate = new BinaryFrontend { Threshold = new Threshold.Fixed(128) }.Segment(image);
        var joined = new BinaryFrontend { Threshold = new Threshold.Fixed(128), Diagonal = true }.Segment(image);
        var filtered = new BinaryFrontend { Threshold = new Threshold.Fixed(128), Diagonal = true, MinArea = 3 }.Segment(image);

        Assert.Equal(2, separate.Layers.Count);
        Assert.Single(joined.Layers);
        Assert.Equal(2UL, joined.Layers[0].Mask.Area);
        Assert.Empty(filtered.Layers);
    }

    [Fact]
    public void RejectsEmptyImagesAndReportsCompletion()
    {
        Assert.Equal(ErrorKind.EmptyImage, Assert.Throws<VTracerException>(() => new BinaryFrontend().Segment(new ColorImage(0, 2))).Kind);

        var updates = new List<Progress>();
        var result = new BinaryFrontend().SegmentWithProgress(Image(new Color(0, 0, 0)), new PipelineContext(new CancelToken(), updates.Add));

        Assert.Single(result.Layers);
        Assert.Equal(new Progress(Phase.Segment, 1f), Assert.Single(updates));
    }

    [Fact]
    public void AdaptiveThresholdDefaultsAndClampsSensitivity()
    {
        var allGray = Image(new Color(100, 100, 100), new Color(100, 100, 100));
        var threshold = new BinaryFrontend { Threshold = new Threshold.Adaptive(0, 15) };

        Assert.Empty(threshold.Segment(allGray).Layers);
        Assert.Equal(2UL, new BinaryFrontend { Threshold = new Threshold.Adaptive(1, -20) }.Segment(allGray).Layers[0].Mask.Area);
    }

    private static ColorImage Image(params Color[] colors)
    {
        var image = new ColorImage(colors.Length, 1);
        for (var x = 0; x < colors.Length; x++) image.SetPixel(x, 0, colors[x]);
        return image;
    }
}
