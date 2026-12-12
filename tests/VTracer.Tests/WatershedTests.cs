using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class WatershedTests
{
    [Fact]
    public void UniformImageAtZeroDetailProducesOneFullCanvasLayer()
    {
        var image = new ColorImage(3, 2);
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++) image.SetPixel(x, y, new Color(32, 80, 120));

        var hierarchy = WatershedHierarchy.Build(image);
        var segmentation = hierarchy.Cut(image, 0);

        Assert.Single(segmentation.Layers);
        Assert.Equal(6UL, segmentation.Layers[0].Mask.Area);
        Assert.Equal(new Color(32, 80, 120), segmentation.Layers[0].Paint.Color);
    }

    [Fact]
    public void HighDetailCutRetainsPixelScaleRegionsAndFullCanvasCoverage()
    {
        var image = new ColorImage(3, 1);
        image.SetPixel(0, 0, Color.Black);
        image.SetPixel(1, 0, new Color(127, 127, 127));
        image.SetPixel(2, 0, Color.White);
        var hierarchy = WatershedHierarchy.Build(image);

        var segmentation = hierarchy.Cut(image, 255);

        Assert.True(segmentation.Layers.Count >= 2);
        Assert.Equal(3UL, segmentation.Layers[0].Mask.Area);
        Assert.Equal(3UL, segmentation.Layers.TakeLast(2).Aggregate(0UL, (sum, layer) => sum + layer.Mask.Area));
    }

    [Fact]
    public void ConfigCanBuildWatershedPipeline()
    {
        var pipeline = new Config { Clustering = Clustering.Watershed, FilterSpeckle = 0 }.Build();
        var image = new ColorImage(4, 4);
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++) image.SetPixel(x, y, new Color(25, 50, 75));

        var doc = pipeline.Run(image);

        Assert.NotEmpty(doc.Shapes);
        Assert.Equal(new Color(25, 50, 75), doc.Shapes[0].Paint.Color);
    }

    [Fact]
    public void MinimumAreaAbsorbsSmallAdjacentRegions()
    {
        var image = new ColorImage(3, 1);
        image.SetPixel(0, 0, Color.Black);
        image.SetPixel(1, 0, new Color(120, 120, 120));
        image.SetPixel(2, 0, Color.White);
        var segmentation = WatershedHierarchy.Build(image).Cut(image, 255, minArea: 2);

        Assert.Single(segmentation.Layers);
        Assert.Equal(3UL, segmentation.Layers[0].Mask.Area);
    }
}
