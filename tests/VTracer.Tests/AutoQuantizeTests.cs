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

    [Fact]
    public void InteriorFillsUsePaletteSlotsBeforeThinInk()
    {
        var segmentation = new Segmentation(40, 24);
        segmentation.Layers.Add(FullLayer(Color.White, 40, 24));
        segmentation.Layers.Add(RectangleLayer(Color.Red, 8, 2, 24, 20));
        segmentation.Layers.Add(RectangleLayer(Color.Black, 12, 12, 16, 1));

        var fillsOnly = new AutoQuantize(2).Palette(segmentation);
        var withInk = new AutoQuantize(3).Palette(segmentation);

        Assert.Equal(2, fillsOnly.Count);
        Assert.Contains(Color.White, fillsOnly);
        Assert.Contains(Color.Red, fillsOnly);
        Assert.DoesNotContain(Color.Black, fillsOnly);
        Assert.Contains(Color.Black, withInk);
    }

    [Fact]
    public void ThinInkIsAddedOnlyWhenPooledCoverageReachesOnePercent()
    {
        var below = InkBars(9);
        var above = InkBars(10);
        var belowPalette = new AutoQuantize(4).Palette(below);
        var abovePalette = new AutoQuantize(4).Palette(above);

        Assert.Single(belowPalette);
        Assert.Equal(2, abovePalette.Count);
        Assert.Equal(Color.White, abovePalette[0]);
        Assert.Equal(Color.Black, abovePalette[1]);
    }

    [Fact]
    public void BoundaryBlendDoesNotWinAPaletteSlotButSolidPatchDoes()
    {
        var seam = new Segmentation(20, 20);
        seam.Layers.Add(RectangleLayer(Color.Red, 0, 0, 9, 20));
        seam.Layers.Add(RectangleLayer(new Color(0, 0, 255), 10, 0, 10, 20));
        seam.Layers.Add(RectangleLayer(new Color(128, 0, 128), 9, 0, 1, 20));
        var seamPalette = new AutoQuantize(8).Palette(seam);
        Assert.Equal(2, seamPalette.Count);
        Assert.Contains(Color.Red, seamPalette);
        Assert.Contains(new Color(0, 0, 255), seamPalette);

        var patch = new Segmentation(20, 20);
        patch.Layers.Add(FullLayer(Color.Red, 20, 20));
        patch.Layers.Add(RectangleLayer(new Color(0, 0, 255), 10, 0, 10, 20));
        patch.Layers.Add(RectangleLayer(new Color(128, 0, 128), 3, 3, 4, 4));
        var patchPalette = new AutoQuantize(8).Palette(patch);
        Assert.Contains(new Color(128, 0, 128), patchPalette);
    }

    [Fact]
    public void RepeatedBoundaryBlendsStayOutOfThePalette()
    {
        var image = new ColorImage(320, 192);
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
            {
                int column = x % 40;
                Color color = column is 0 or 20 ? new Color(128, 0, 128)
                    : column < 20 ? Color.Red : new Color(0, 0, 255);
                image.SetPixel(x, y, color);
            }
        var segmentation = new Config
        {
            ColorPrecision = 8,
            FilterSpeckle = 0,
            LayerDifference = 0,
        }.Build().Segment(image);

        var palette = new AutoQuantize(12).Palette(segmentation);

        Assert.Equal(2, palette.Count);
        Assert.Contains(Color.Red, palette);
        Assert.Contains(new Color(0, 0, 255), palette);
        Assert.DoesNotContain(new Color(128, 0, 128), palette);
    }

    [Fact]
    public void ThinStrokesNeedInteriorPixelsOrOnePercentInkSupport()
    {
        Segmentation Stroke(int height)
        {
            var segmentation = new Segmentation(320, 192);
            segmentation.Layers.Add(FullLayer(Color.White, 320, 192));
            segmentation.Layers.Add(RectangleLayer(Color.Black, 96, 80, 128, height));
            return segmentation;
        }

        var onePixel = new AutoQuantize(12).Palette(Stroke(1));
        var twoPixels = new AutoQuantize(12).Palette(Stroke(2));
        var threePixels = new AutoQuantize(12).Palette(Stroke(3));

        Assert.Equal(new[] { Color.White }, onePixel);
        Assert.Equal(new[] { Color.White }, twoPixels);
        Assert.Contains(Color.Black, threePixels);
    }

    [Fact]
    public void EmptySegmentationProducesNoPalette()
    {
        Assert.Empty(new AutoQuantize(8).Palette(new Segmentation(0, 0)));
        Assert.Empty(new AutoQuantize(8).Palette(new Segmentation(4, 4)));
        Assert.Empty(new AutoQuantize(0).Palette(new Segmentation(4, 4)));
    }

    [Fact]
    public void PaletteNeverExceedsItsBudgetOrInventsPaints()
    {
        var segmentation = new Segmentation(8, 8);
        Color[] colors = [Color.Red, new Color(0, 255, 0), new Color(0, 0, 255), Color.White];
        for (int region = 0; region < colors.Length; region++)
        {
            var mask = new BinaryImage(4, 4);
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++) mask.SetPixel(x, y, true);
            segmentation.Layers.Add(new Layer(Paint.Solid(colors[region]), new RegionMask(mask,
                new PointI32(region % 2 * 4, region / 2 * 4))));
        }

        for (ulong budget = 1; budget <= 4; budget++)
        {
            var palette = new AutoQuantize(budget).Palette(segmentation);
            Assert.NotEmpty(palette);
            Assert.True((ulong)palette.Count <= budget);
            Assert.All(palette, color => Assert.Contains(color, colors));
        }
    }

    private static Layer FullLayer(Color color, int width, int height)
    {
        var mask = new BinaryImage(width, height);
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++) mask.SetPixel(x, y, true);
        return new Layer(Paint.Solid(color), new RegionMask(mask, default));
    }

    private static Layer RectangleLayer(Color color, int x, int y, int width, int height)
    {
        var mask = new BinaryImage(width, height);
        for (int py = 0; py < height; py++) for (int px = 0; px < width; px++) mask.SetPixel(px, py, true);
        return new Layer(Paint.Solid(color), new RegionMask(mask, new PointI32(x, y)));
    }

    private static Segmentation InkBars(int count)
    {
        var image = new ColorImage(320, 192);
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++) image.SetPixel(x, y, Color.White);
        for (int line = 0; line < count; line++)
            for (int x = 128; x < 192; x++) image.SetPixel(x, 28 + line * 12, Color.Black);
        return new Config { ColorPrecision = 8, FilterSpeckle = 0, LayerDifference = 0 }.Build().Segment(image);
    }
}
