using System.Text;
using SkiaSharp;
using Svg.Skia;
using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class SmallShapeTests
{
    [Fact]
    public void SmallColorDiamondRetainsItsSourcePixels()
    {
        const int size = 32;
        var image = new ColorImage(size, size);
        bool Diamond(int x, int y) => Math.Abs(x - 16) + Math.Abs(y - 16) <= 2;
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            image.SetPixel(x, y, Diamond(x, y) ? Color.Black : Color.White);
        string svg = new Config { PreserveSmallShapes = true }.Build().ToSvg(image);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
        using var renderer = new SKSvg();
        using var bitmap = new SKBitmap(size, size, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent); canvas.DrawPicture(renderer.Load(stream)!); canvas.Flush();
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            var actual = bitmap.GetPixel(x, y);
            Assert.Equal(255, actual.Alpha);
            Assert.Equal(Diamond(x, y) ? 0 : 255, (int)actual.Red);
        }
    }

    [Fact]
    public void SmallShapePreservationRejectsIncompatibleModes()
    {
        Assert.Throws<VTracerException>(() => new Config { PreserveSmallShapes = true, Hierarchical = Hierarchical.Cutout }.Build());
        Assert.Throws<VTracerException>(() => new Config { PreserveSmallShapes = true, Simplify = 1 }.Build());
    }

    [Fact]
    public void SmallShapePolicyChangesTheSegmentationCacheKey()
    {
        Assert.NotEqual(new Config().SegmentKey(), new Config { PreserveSmallShapes = true }.SegmentKey());
    }
}
