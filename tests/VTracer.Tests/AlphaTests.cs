using System.Text;
using SkiaSharp;
using Svg.Skia;
using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class AlphaTests
{
    [Fact]
    public void QuantizationPreservesDistinctOpacityEndpoints()
    {
        var image = new ColorImage(6, 1);
        byte[] alphas = [0, 1, 3, 252, 254, 255];
        for (int x = 0; x < alphas.Length; x++)
            image.SetPixel(x, 0, new Color(80, 120, 160, alphas[x]));
        var segmentation = new Config { AlphaHandling = AlphaHandling.Preserve }.Build().Segment(image);
        var actual = segmentation.Layers.Select(layer => layer.Paint.Color.A).ToArray();
        Assert.DoesNotContain((byte)0, actual);
        Assert.Contains((byte)255, actual);
        Assert.Contains(actual, a => a > 0 && a < 255);
        Assert.Contains((byte)254, actual);
    }

    [Fact]
    public void IncompatibleColorOptionsAreRejected()
    {
        Assert.Throws<VTracerException>(() => new Config
        {
            AlphaHandling = AlphaHandling.Preserve, Hierarchical = Hierarchical.Cutout
        }.Build());
        Assert.Throws<VTracerException>(() => new Config
        {
            AlphaHandling = AlphaHandling.Preserve, MaxColors = 8
        }.Build());
    }

    [Fact]
    public void AlphaRampStaysWithinFourLevels()
    {
        var image = new ColorImage(256, 4);
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 256; x++) image.SetPixel(x, y, new Color(73, 129, 201, (byte)x));
        string svg = new Config { AlphaHandling = AlphaHandling.Preserve, Mode = FitMode.Pixel }.Build().ToSvg(image);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
        using var renderer = new SKSvg();
        using var bitmap = new SKBitmap(256, 4, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent); canvas.DrawPicture(renderer.Load(stream)!); canvas.Flush();
        double black = 0, white = 0;
        for (int x = 0; x < 256; x++)
        {
            var pixel = bitmap.GetPixel(x, 2);
            Assert.InRange(Math.Abs(pixel.Alpha - x), 0, 5);
            double a = x / 255.0, b = pixel.Alpha / 255.0;
            double[] expected = [73, 129, 201], actual = [pixel.Red, pixel.Green, pixel.Blue];
            for (int c = 0; c < 3; c++)
            {
                black += Math.Abs(expected[c] * a - actual[c] * b);
                white += Math.Abs(expected[c] * a + 255 * (1 - a) - actual[c] * b - 255 * (1 - b));
            }
        }
        Assert.InRange(black / (256 * 3), 0, 5);
        Assert.InRange(white / (256 * 3), 0, 5);
    }

    [Fact]
    public void PreservedAlphaMeetsInteriorAndCompositeBounds()
    {
        var image = new ColorImage(40, 12);
        byte[] alphas = [0, 64, 128, 192, 255];
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
                image.SetPixel(x, y, new Color(180, 72, 36, alphas[x / 8]));
        var config = new Config { AlphaHandling = AlphaHandling.Preserve, Mode = FitMode.Pixel, ColorPrecision = 8 };
        string svg = config.Build().ToSvg(image);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
        using var renderer = new SKSvg();
        var picture = renderer.Load(stream)!;
        using var bitmap = new SKBitmap(40, 12, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent); canvas.DrawPicture(picture); canvas.Flush();
        double blackError = 0, whiteError = 0;
        for (int y = 0; y < 12; y++)
            for (int x = 0; x < 40; x++)
            {
                var expected = image.GetPixel(x, y);
                var actual = bitmap.GetPixel(x, y);
                Assert.InRange(Math.Abs(actual.Alpha - expected.A), 0, 5);
                double a = expected.A / 255.0, b = actual.Alpha / 255.0;
                double[] e = [expected.R, expected.G, expected.B], v = [actual.Red, actual.Green, actual.Blue];
                for (int c = 0; c < 3; c++)
                {
                    blackError += Math.Abs(e[c] * a - v[c] * b);
                    whiteError += Math.Abs(e[c] * a + 255 * (1 - a) - v[c] * b - 255 * (1 - b));
                }
            }
        Assert.InRange(blackError / (40 * 12 * 3), 0, 5);
        Assert.InRange(whiteError / (40 * 12 * 3), 0, 5);
    }

    [Fact]
    public void InvisibleRgbDoesNotAffectOutput()
    {
        ColorImage Image(Color hidden)
        {
            var result = new ColorImage(8, 4);
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 8; x++)
                    result.SetPixel(x, y, x < 4 ? hidden : new Color(40, 80, 120, 128));
            return result;
        }
        var pipeline = new Config { AlphaHandling = AlphaHandling.Preserve, Mode = FitMode.Pixel }.Build();
        Assert.Equal(pipeline.ToSvg(Image(new Color(255, 0, 0, 0))),
            pipeline.ToSvg(Image(new Color(0, 255, 0, 0))));
    }

    [Fact]
    public void OpaqueInputUsesLegacyColorFrontend()
    {
        var image = new ColorImage(12, 8);
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 12; x++) image.SetPixel(x, y, x < 6 ? Color.Red : Color.White);
        var legacy = new Config { FilterSpeckle = 0 }.Build().ToSvg(image);
        var preserved = new Config { FilterSpeckle = 0, AlphaHandling = AlphaHandling.Preserve }.Build().ToSvg(image);
        Assert.Equal(legacy, preserved);
    }
}
