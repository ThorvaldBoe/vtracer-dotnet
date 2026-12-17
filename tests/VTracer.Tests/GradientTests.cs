using System.Text;
using SkiaSharp;
using Svg.Skia;
using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class GradientTests
{
    [Fact]
    public void FitsConstantOpacityGradientWhenAlphaIsPreserved()
    {
        var image = new ColorImage(80, 40);
        for (int y = 0; y < 40; y++) for (int x = 0; x < 80; x++)
            image.SetPixel(x, y, x >= 8 && x < 72 && y >= 5 && y < 35
                ? new Color((byte)(20 + 3 * (x - 8)), 60, 90, 128) : new Color(0, 0, 0, 0));
        var pipeline = new Config { FitGradients = true, AlphaHandling = AlphaHandling.Preserve }.Build();
        var doc = pipeline.Run(image);
        Assert.Contains(doc.Shapes, s => s.Gradient is LinearGradientPaint && s.Paint.Color.A == 128);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(pipeline.Writer.Write(doc)));
        using var renderer = new SKSvg();
        using var bitmap = new SKBitmap(80, 40, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent); canvas.DrawPicture(renderer.Load(stream)!); canvas.Flush();
        Assert.Equal(0, bitmap.GetPixel(0, 0).Alpha);
        Assert.InRange(bitmap.GetPixel(30, 20).Alpha, 127, 129);
    }

    [Fact]
    public void FitsSeparateDiagonalAndRadialObjectsWithTransparentHoles()
    {
        const int width = 160, height = 100;
        var image = new ColorImage(width, height);
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
        {
            if (x >= 4 && x < 72 && y >= 8 && y < 92 && !(x >= 25 && x < 40 && y >= 35 && y < 50))
            {
                double t = ((x - 4) + (y - 8)) / 150.0;
                image.SetPixel(x, y, new Color((byte)(30 + 200 * t), 30, (byte)(220 - 180 * t)));
            }
            else if (x >= 88 && x < 156 && y >= 12 && y < 88)
            {
                double r = Math.Min(1, Math.Sqrt(Math.Pow(x + .5 - 122, 2) + Math.Pow(y + .5 - 50, 2)) / 34);
                image.SetPixel(x, y, new Color(20, (byte)(30 + 200 * r), 90));
            }
            else if (x >= 76 && x < 84 && y >= 30 && y < 70)
                image.SetPixel(x, y, new Color(240, 210, 10));
            else image.SetPixel(x, y, new Color(0, 0, 0, 0));
        }
        var pipeline = new Config { FitGradients = true }.Build();
        var doc = pipeline.Run(image);
        Assert.Contains(doc.Shapes, s => s.Gradient is LinearGradientPaint);
        Assert.Contains(doc.Shapes, s => s.Gradient is RadialGradientPaint);
        Assert.Contains(doc.Shapes, s => s.Gradient is null);
        Assert.InRange(doc.Shapes.Count, 3, 4);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(pipeline.Writer.Write(doc)));
        using var renderer = new SKSvg();
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent); canvas.DrawPicture(renderer.Load(stream)!); canvas.Flush();
        double error = 0;
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
        {
            var a = image.GetPixel(x, y); var b = bitmap.GetPixel(x, y);
            Assert.Equal(a.A, b.Alpha);
            if (a.A != 0) error += (Math.Abs(a.R - b.Red) + Math.Abs(a.G - b.Green) + Math.Abs(a.B - b.Blue)) / 3.0;
        }
        Assert.InRange(error / (width * height), 0, 3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnalyticRampsMeetQualityAndShapeBudget(bool radial)
    {
        const int width = 160, height = 120;
        var image = new ColorImage(width, height);
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
        {
            double u = (x + .5) / width, v = (y + .5) / height;
            double r = Math.Sqrt((u - .5) * (u - .5) + ((v - .5) * height / width) * ((v - .5) * height / width));
            byte q = (byte)Math.Min(255, (int)(255 * r / .55));
            image.SetPixel(x, y, radial ? new Color(q, 80, (byte)(255 - q))
                : new Color((byte)(255 * u), (byte)(255 * v), (byte)(255 * (1 - u))));
        }
        var pipeline = new Config { FitGradients = true }.Build();
        var doc = pipeline.Run(image);
        Assert.InRange(doc.Shapes.Count, 1, 20);
        Assert.All(doc.Shapes, shape => Assert.NotNull(shape.Gradient));
        string svg = pipeline.Writer.Write(doc);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
        using var renderer = new SKSvg();
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent); canvas.DrawPicture(renderer.Load(stream)!); canvas.Flush();
        double error = 0;
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
        {
            var a = image.GetPixel(x, y); var b = bitmap.GetPixel(x, y);
            Assert.Equal(255, b.Alpha);
            error += (Math.Abs(a.R - b.Red) + Math.Abs(a.G - b.Green) + Math.Abs(a.B - b.Blue)) / 3.0;
        }
        Assert.InRange(error / (width * height), 0, 5);
    }

    [Fact]
    public void ComplexInputFallsBackToSolidTracing()
    {
        var image = new ColorImage(32, 32);
        for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
            image.SetPixel(x, y, ((x / 2 + y / 2) & 1) == 0 ? Color.Black : Color.White);
        string baseline = new Config().Build().ToSvg(image);
        string fitted = new Config { FitGradients = true }.Build().ToSvg(image);
        Assert.Equal(baseline, fitted);
        Assert.DoesNotContain("Gradient", baseline);
    }
}
