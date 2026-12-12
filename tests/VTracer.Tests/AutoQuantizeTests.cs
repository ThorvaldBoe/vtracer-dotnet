using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class AutoQuantizeTests
{
    [Fact]
    public void PaletteVotesForPaintsWithInteriorSupport()
    {
        var segmentation = new Segmentation(4, 4);
        segmentation.Layers.Add(FullLayer(Color.Black, 4, 4));
        var right = new BinaryImage(2, 4);
        for (int y = 0; y < 4; y++) for (int x = 0; x < 2; x++) right.SetPixel(x, y, true);
        segmentation.Layers.Add(new Layer(Paint.Solid(Color.White), new RegionMask(right, new PointI32(2, 0))));

        var palette = new AutoQuantize(2).Palette(segmentation);

        Assert.Equal(2, palette.Count);
        Assert.Contains(Color.Black, palette);
        Assert.Contains(Color.White, palette);
    }

    [Fact]
    public void PaletteBudgetIsHonoredAndConfigBuildsAutoFitter()
    {
        var segmentation = new Segmentation(4, 4);
        segmentation.Layers.Add(FullLayer(Color.Black, 4, 4));
        var palette = new AutoQuantize(1).Palette(segmentation);

        Assert.Single(palette);
        var pipeline = new Config { MaxColors = 1 }.Build();
        Assert.IsType<AutoQuantize>(pipeline.ColorFitters[0]);
        Assert.IsType<MergeAdjacent>(pipeline.ColorFitters[1]);
    }

    private static Layer FullLayer(Color color, int width, int height)
    {
        var mask = new BinaryImage(width, height);
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++) mask.SetPixel(x, y, true);
        return new Layer(Paint.Solid(color), new RegionMask(mask, default));
    }
}
