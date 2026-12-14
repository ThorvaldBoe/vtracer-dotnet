using VisionCortex;
using Xunit;

namespace VTracer.Tests;

/// <summary>Raster checks for the seam and stacked/cutout invariants in upstream equivalence tests.</summary>
public sealed class CompositionEquivalenceTests
{
    private const int SamplesPerAxis = 4;

    [Theory]
    [InlineData(FitMode.Spline)]
    [InlineData(FitMode.Polygon)]
    [InlineData(FitMode.Pixel)]
    public void ColorClusterStackedAndCutoutAgreeAwayFromBoundaries(FitMode mode) => AssertEquivalent(mode, Clustering.ColorCluster);

    [Theory]
    [InlineData(FitMode.Pixel)]
    [InlineData(FitMode.Spline)]
    public void WatershedStackedAndCutoutAgreeAwayFromBoundaries(FitMode mode) => AssertEquivalent(mode, Clustering.Watershed);

    [Theory]
    [InlineData(Clustering.ColorCluster)]
    [InlineData(Clustering.Watershed)]
    public void StackedOutputDoesNotShowTheBackdropThroughInteriorSeams(Clustering clustering)
    {
        var image = Blobs(96, 96);
        var document = new Config
        {
            Clustering = clustering,
            Hierarchical = Hierarchical.Stacked,
            Mode = FitMode.Spline,
        }.Build().Run(image);

        var onWhite = Rasterize(document, Color.White);
        var onBlack = Rasterize(document, Color.Black);
        int showThrough = 0;
        for (int y = 1; y < image.Height - 1; y++)
            for (int x = 1; x < image.Width - 1; x++)
            {
                int index = y * image.Width + x;
                if (Difference(onWhite[index], onBlack[index]) > 8) showThrough++;
            }

        Assert.True(showThrough == 0, $"{clustering} stacked output leaked {showThrough} backdrop pixels.");
    }

    private static void AssertEquivalent(FitMode mode, Clustering clustering)
    {
        const int width = 96, height = 96;
        var image = Blobs(width, height);
        var stacked = new Config
        {
            Clustering = clustering,
            Hierarchical = Hierarchical.Stacked,
            Mode = mode,
        }.Build().Run(image);
        var cutout = new Config
        {
            Clustering = clustering,
            Hierarchical = Hierarchical.Cutout,
            Mode = mode,
        }.Build().Run(image);

        var a = Rasterize(stacked, Color.White);
        var b = Rasterize(cutout, Color.White);
        var boundary = BoundaryBand(a, b, width, height, radius: 2);
        int interiorMismatches = 0;
        for (int i = 0; i < a.Length; i++)
            if (!boundary[i] && Difference(a[i], b[i]) > 40) interiorMismatches++;

        Assert.True(interiorMismatches == 0,
            $"{clustering}/{mode}: {interiorMismatches} pixels differ outside the two-pixel boundary band.");
    }

    private static ColorImage Blobs(int width, int height)
    {
        var discs = new (double X, double Y, double Radius, Color Color)[]
        {
            (28, 30, 18, new Color(210, 60, 60)),
            (64, 40, 20, new Color(60, 160, 90)),
            (44, 68, 16, new Color(70, 90, 200)),
        };
        var image = new ColorImage(width, height);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                Color color = new(235, 230, 225);
                foreach (var (cx, cy, radius, paint) in discs)
                {
                    double dx = x - cx, dy = y - cy;
                    if (dx * dx + dy * dy <= radius * radius) color = paint;
                }
                image.SetPixel(x, y, color);
            }
        return image;
    }

    private static Color[] Rasterize(VectorDoc document, Color background)
    {
        int width = checked((int)document.Width), height = checked((int)document.Height);
        var pixels = new Color[width * height];
        var flattened = document.Shapes.Select(shape => (shape.Paint.Color, Paths: shape.Path.SubPaths.Select(Flatten).ToArray())).ToArray();
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int red = 0, green = 0, blue = 0;
                for (int sy = 0; sy < SamplesPerAxis; sy++)
                    for (int sx = 0; sx < SamplesPerAxis; sx++)
                    {
                        double px = x + (sx + 0.5) / SamplesPerAxis;
                        double py = y + (sy + 0.5) / SamplesPerAxis;
                        Color paint = background;
                        foreach (var shape in flattened)
                            if (shape.Paths.Sum(path => Winding(path, px, py)) != 0) paint = shape.Color;
                        red += paint.R;
                        green += paint.G;
                        blue += paint.B;
                    }
                int sampleCount = SamplesPerAxis * SamplesPerAxis;
                pixels[y * width + x] = new Color(Average(red, sampleCount), Average(green, sampleCount), Average(blue, sampleCount));
            }
        return pixels;
    }

    private static (double X, double Y)[] Flatten(SubPath path)
    {
        var points = new List<(double X, double Y)>();
        (double X, double Y) current = default;
        foreach (var command in path.Commands)
            switch (command)
            {
                case PathCmd.MoveTo move:
                    current = (move.Point.X, move.Point.Y);
                    points.Add(current);
                    break;
                case PathCmd.LineTo line:
                    current = (line.Point.X, line.Point.Y);
                    points.Add(current);
                    break;
                case PathCmd.CubicTo cubic:
                    var start = current;
                    var c1 = (cubic.Control1.X, cubic.Control1.Y);
                    var c2 = (cubic.Control2.X, cubic.Control2.Y);
                    var end = (cubic.End.X, cubic.End.Y);
                    for (int step = 1; step <= 24; step++)
                    {
                        double t = step / 24.0, u = 1 - t;
                        points.Add((u * u * u * start.X + 3 * u * u * t * c1.X + 3 * u * t * t * c2.X + t * t * t * end.X,
                            u * u * u * start.Y + 3 * u * u * t * c1.Y + 3 * u * t * t * c2.Y + t * t * t * end.Y));
                    }
                    current = end;
                    break;
            }
        return points.ToArray();
    }

    private static int Winding((double X, double Y)[] points, double x, double y)
    {
        int winding = 0;
        for (int i = 0; i < points.Length; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Length];
            double cross = (b.X - a.X) * (y - a.Y) - (x - a.X) * (b.Y - a.Y);
            if (a.Y <= y && b.Y > y && cross > 0) winding++;
            else if (a.Y > y && b.Y <= y && cross < 0) winding--;
        }
        return winding;
    }

    private static bool[] BoundaryBand(Color[] a, Color[] b, int width, int height, int radius)
    {
        var edges = new bool[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int index = y * width + x;
                if ((x + 1 < width && (Difference(a[index], a[index + 1]) > 24 || Difference(b[index], b[index + 1]) > 24))
                    || (y + 1 < height && (Difference(a[index], a[index + width]) > 24 || Difference(b[index], b[index + width]) > 24)))
                    edges[index] = true;
            }
        var band = new bool[edges.Length];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                for (int dy = -radius; dy <= radius && !band[y * width + x]; dy++)
                    for (int dx = -radius; dx <= radius; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx >= 0 && ny >= 0 && nx < width && ny < height && edges[ny * width + nx])
                        {
                            band[y * width + x] = true;
                            break;
                        }
                    }
        return band;
    }

    private static byte Average(int sum, int count) => (byte)Math.Round(sum / (double)count, MidpointRounding.AwayFromZero);

    private static int Difference(Color a, Color b) => Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));
}
