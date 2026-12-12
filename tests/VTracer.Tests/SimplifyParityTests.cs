using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class SimplifyParityTests
{
    [Fact]
    public void SimplificationReducesSplineAnchorsInStackedMode()
    {
        int before = CubicCount(new Config().Build().Run(Disc(128)));
        int after = CubicCount(new Config { Simplify = 2.0 }.Build().Run(Disc(128)));

        Assert.True(before > 0, "The disc should be traced with cubic curves.");
        Assert.True(after < before, $"Simplification should reduce cubic count ({before} -> {after}).");
    }

    [Fact]
    public void SimplificationReducesSplineAnchorsInCutoutMode()
    {
        int before = CubicCount(new Config { Hierarchical = Hierarchical.Cutout }.Build().Run(Disc(128)));
        int after = CubicCount(new Config { Hierarchical = Hierarchical.Cutout, Simplify = 2.0 }.Build().Run(Disc(128)));

        Assert.True(before > 0, "The disc should be traced with cubic curves.");
        Assert.True(after < before, $"Simplification should reduce cubic count ({before} -> {after}).");
    }

    [Theory]
    [InlineData(FitMode.Pixel)]
    [InlineData(FitMode.Polygon)]
    public void SimplificationLeavesPolylineModesUntouched(FitMode mode)
    {
        var image = Disc(64);
        string before = new Config { Mode = mode }.Build().ToSvg(image);
        string after = new Config { Mode = mode, Simplify = 2.0 }.Build().ToSvg(image);

        Assert.Equal(before, after);
    }

    [Fact]
    public void SplineHandlesStayNearTheirOnCurveShapeBoundsInBothCompositors()
    {
        var image = CityscapeLikeImage();
        var baseConfig = new Config { ColorPrecision = 8, LayerDifference = 28 };
        foreach (var config in new[]
        {
            baseConfig,
            new Config { ColorPrecision = 8, LayerDifference = 28, Hierarchical = Hierarchical.Cutout },
        })
        {
            var document = config.Build().Run(image);
            Assert.NotEmpty(document.Shapes);
            AssertHandlesAnchored(document, margin: 15);
        }
    }

    private static int CubicCount(VectorDoc document) => document.Shapes
        .SelectMany(static shape => shape.Path.SubPaths)
        .SelectMany(static path => path.Commands)
        .Count(static command => command is PathCmd.CubicTo);

    private static ColorImage Disc(int size)
    {
        var image = new ColorImage(size, size);
        double center = size / 2.0, radius = size * 0.4;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                double dx = x + 0.5 - center, dy = y + 0.5 - center;
                image.SetPixel(x, y, dx * dx + dy * dy < radius * radius
                    ? new Color(200, 60, 60) : new Color(240, 240, 240));
            }
        return image;
    }

    private static void AssertHandlesAnchored(VectorDoc document, double margin)
    {
        foreach (var (shape, shapeIndex) in document.Shapes.Select((shape, index) => (shape, index)))
        {
            var onCurve = shape.Path.SubPaths.SelectMany(static path => path.Commands).Select(command => command switch
            {
                PathCmd.MoveTo move => (PointF64?)move.Point,
                PathCmd.LineTo line => line.Point,
                PathCmd.CubicTo cubic => cubic.End,
                _ => null,
            }).Where(static point => point.HasValue).Select(static point => point!.Value).ToArray();
            if (onCurve.Length == 0) continue;
            double minX = onCurve.Min(static point => point.X), maxX = onCurve.Max(static point => point.X);
            double minY = onCurve.Min(static point => point.Y), maxY = onCurve.Max(static point => point.Y);
            foreach (var cubic in shape.Path.SubPaths.SelectMany(static path => path.Commands).OfType<PathCmd.CubicTo>())
                foreach (var handle in new[] { cubic.Control1, cubic.Control2 })
                    Assert.True(handle.X >= minX - margin && handle.X <= maxX + margin
                        && handle.Y >= minY - margin && handle.Y <= maxY + margin,
                        $"shape {shapeIndex}: control point ({handle.X},{handle.Y}) strays outside ({minX},{minY})..({maxX},{maxY}) + {margin}");
        }
    }

    private static ColorImage CityscapeLikeImage()
    {
        const int width = 96, height = 128;
        var image = new ColorImage(width, height);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++) image.SetPixel(x, y, new Color(90, 90, 150));

        Fill(3, 80, 20, 38, new Color(210, 130, 70));
        Fill(25, 68, 19, 50, new Color(170, 80, 66));
        Fill(47, 75, 20, 43, new Color(120, 52, 72));
        Fill(70, 45, 22, 73, new Color(185, 102, 62));

        // A one-pixel maroon strand with a short jog, like the thin skyline
        // feature behind the upstream sparse-slice spline regression.
        for (int y = 10; y < 92; y++) image.SetPixel(54 + (y is >= 24 and < 28 ? 1 : 0), y, new Color(96, 24, 50));
        Fill(52, 22, 3, 8, new Color(96, 24, 50));
        Fill(0, 98, width, height - 98, new Color(42, 48, 66));
        return image;

        void Fill(int x, int y, int rectangleWidth, int rectangleHeight, Color color)
        {
            for (int yy = y; yy < Math.Min(height, y + rectangleHeight); yy++)
                for (int xx = x; xx < Math.Min(width, x + rectangleWidth); xx++) image.SetPixel(xx, yy, color);
        }
    }
}
