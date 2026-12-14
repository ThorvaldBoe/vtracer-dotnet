using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class ColorClusterFrontendTests
{
    [Fact]
    public void SegmentsUniformImageIntoItsMeanColor()
    {
        var image = new ColorImage(2, 2);
        for (var y = 0; y < 2; y++)
            for (var x = 0; x < 2; x++) image.SetPixel(x, y, new Color(20, 70, 120));

        var segmentation = new ColorClusterFrontend { GoodMinArea = 0 }.Segment(image);

        Assert.Single(segmentation.Layers);
        Assert.Equal(Paint.Solid(new Color(20, 70, 120)), segmentation.Layers[0].Paint);
        Assert.Equal(4UL, segmentation.Layers[0].Mask.Area);
        Assert.Equal(new PointI32(0, 0), segmentation.Layers[0].Mask.Offset);
    }

    [Fact]
    public void KeyingDiscardsTransparentPixelsAndKeepsSolidColorRegions()
    {
        var image = new ColorImage(4, 2);
        for (var y = 0; y < image.Height; y++)
            for (var x = 0; x < image.Width; x++) image.SetPixel(x, y, new Color(0, 80, 180));
        image.SetPixel(0, 0, new Color(0, 0, 0, 0));

        var segmentation = new ColorClusterFrontend { GoodMinArea = 0 }.Segment(image);

        Assert.NotEmpty(segmentation.Layers);
        Assert.DoesNotContain(segmentation.Layers, layer => layer.Paint.Color == Color.Red);
        Assert.Contains(segmentation.Layers, layer => layer.Paint.Color == new Color(0, 80, 180));
    }

    [Fact]
    public void ReportsIncrementalClusteringProgress()
    {
        var image = new ColorImage(1, 1);
        image.SetPixel(0, 0, Color.Black);
        var updates = new List<Progress>();

        new ColorClusterFrontend().SegmentWithProgress(image, new PipelineContext(new CancelToken(), updates.Add));

        Assert.All(updates, update => Assert.Equal(Phase.Segment, update.Phase));
        Assert.Equal(0f, updates[0].Fraction);
        Assert.Equal(1f, updates[^1].Fraction);
        Assert.Equal(updates.OrderBy(static update => update.Fraction).Select(static update => update.Fraction), updates.Select(static update => update.Fraction));
    }
}
