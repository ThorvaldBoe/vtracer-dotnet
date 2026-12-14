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
        Assert.Equal(new PointI32(2, 0), segmentation.Layers[1].Mask.Offset);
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

    [Fact]
    public void RaisingFixedThresholdSelectsMoreOfTheCanvas()
    {
        var image = MakeImage(60, 20, (x, _) => (x / 20) switch
        {
            0 => new Color(80, 80, 80),
            1 => new Color(130, 130, 130),
            _ => new Color(180, 180, 180),
        });
        ulong Area(byte value) => new BinaryFrontend { Threshold = new Threshold.Fixed(value) }
            .Segment(image).Layers.Aggregate(0UL, static (sum, layer) => sum + layer.Mask.Area);

        ulong low = Area(100), middle = Area(150), high = Area(200);

        Assert.True(low < middle && middle < high, $"threshold areas should increase, got {low}, {middle}, {high}");
        Assert.Equal(60UL * 20, high);
    }

    [Fact]
    public void AdaptiveThresholdFindsMarksAcrossUnevenLighting()
    {
        const int width = 80, height = 40;
        int Background(int x) => 70 + x * 140 / (width - 1);
        bool IsMark(int x, int y) => (x is >= 16 and < 22 && y is >= 17 and < 23)
            || (x is >= 60 and < 66 && y is >= 17 and < 23);
        var image = MakeImage(width, height, (x, y) =>
        {
            byte value = (byte)Background(x);
            if (IsMark(x, y)) value = (byte)Math.Max(value - 40, 0);
            return new Color(value, value, value);
        });

        var fixedResult = new BinaryFrontend { Threshold = new Threshold.Fixed(128), MinArea = 4 }.Segment(image);
        ulong fixedArea = fixedResult.Layers.Aggregate(0UL, static (sum, layer) => sum + layer.Mask.Area);
        bool fixedFindsBrightSide = fixedResult.Layers.Any(layer => layer.Mask.Offset.X >= width / 2);
        var adaptiveResult = new BinaryFrontend { Threshold = new Threshold.Adaptive(21, 15), MinArea = 4 }.Segment(image);
        ulong adaptiveArea = adaptiveResult.Layers.Aggregate(0UL, static (sum, layer) => sum + layer.Mask.Area);
        bool adaptiveFindsLeft = adaptiveResult.Layers.Any(layer => layer.Mask.Offset.X < width / 2);
        bool adaptiveFindsRight = adaptiveResult.Layers.Any(layer => layer.Mask.Offset.X >= width / 2);

        Assert.False(fixedFindsBrightSide);
        Assert.True(adaptiveFindsLeft && adaptiveFindsRight);
        Assert.True(adaptiveArea > 0);
        Assert.True(adaptiveArea * 3 < fixedArea, $"adaptive {adaptiveArea} should be much smaller than fixed {fixedArea}");
    }

    private static ColorImage Image(params Color[] colors)
    {
        var image = new ColorImage(colors.Length, 1);
        for (var x = 0; x < colors.Length; x++) image.SetPixel(x, 0, colors[x]);
        return image;
    }

    private static ColorImage MakeImage(int width, int height, Func<int, int, Color> colorAt)
    {
        var image = new ColorImage(width, height);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++) image.SetPixel(x, y, colorAt(x, y));
        return image;
    }
}
