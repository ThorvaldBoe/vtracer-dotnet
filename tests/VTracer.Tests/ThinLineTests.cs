using System.Text;
using SkiaSharp;
using Svg.Skia;
using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class ThinLineTests
{
    [Theory]
    [InlineData("diagonal")]
    [InlineData("crossing")]
    [InlineData("ring")]
    public void PreservedLinesMeetRecallAndFalsePositiveBounds(string fixture)
    {
        const int size = 64;
        bool Foreground(int x, int y) => fixture switch
        {
            "diagonal" => x == y,
            "crossing" => x == y || x == size - 1 - y || x == size / 2 || y == size / 2,
            "ring" => x >= 12 && x <= 51 && y >= 12 && y <= 51 &&
                (x == 12 || x == 51 || y == 12 || y == 51),
            _ => false
        };
        var image = new ColorImage(size, size);
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            image.SetPixel(x, y, Foreground(x, y) ? Color.Black : Color.White);
        var config = new Config { Clustering = Clustering.Binary, PreserveThinLines = true };
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(config.Build().ToSvg(image)));
        using var renderer = new SKSvg();
        using var bitmap = new SKBitmap(size, size, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent); canvas.DrawPicture(renderer.Load(stream)!); canvas.Flush();
        int tp = 0, fn = 0, fp = 0, tn = 0;
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            bool actual = bitmap.GetPixel(x, y).Alpha >= 128;
            if (Foreground(x, y)) { if (actual) tp++; else fn++; }
            else { if (actual) fp++; else tn++; }
        }
        Assert.True((double)tp / (tp + fn) >= .95, $"Recall {tp}/{tp + fn}");
        Assert.True((double)fp / (fp + tn) <= .02, $"False positives {fp}/{fp + tn}");
        if (fixture == "ring") Assert.Equal(0, bitmap.GetPixel(32, 32).Alpha);
    }
}
