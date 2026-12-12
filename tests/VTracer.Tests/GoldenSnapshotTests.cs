using System.Text;
using SkiaSharp;
using Svg.Skia;
using VisionCortex;
using Xunit;

namespace VTracer.Tests;

/// <summary>Rendered comparisons against the pinned upstream VTracer 1.0.0 golden SVGs.</summary>
public sealed class GoldenSnapshotTests
{
    [Fact]
    public void SyntheticPipelineCasesMatchTheUpstreamRenderedSnapshots()
    {
        var mismatches = new List<string>();
        foreach (var (name, image, config) in Cases())
        {
            string actualSvg = config.Build().ToSvg(image);
            string fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "UpstreamVTracer1.0.0", name + ".svg");
            if (!File.Exists(fixturePath))
            {
                mismatches.Add($"{name}: missing pinned fixture {fixturePath}");
                continue;
            }

            string expectedSvg = File.ReadAllText(fixturePath);
            string? difference = RenderDifference(expectedSvg, actualSvg, image.Width, image.Height);
            if (difference is not null) mismatches.Add($"{name}: {difference}");
        }

        Assert.True(mismatches.Count == 0, "Rendered upstream golden mismatches:\n" + string.Join("\n", mismatches));
    }

    private static string? RenderDifference(string expectedSvg, string actualSvg, int width, int height)
    {
        using var expected = Render(expectedSvg, width, height);
        using var actual = Render(actualSvg, width, height);
        int differing = 0;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var a = expected.GetPixel(x, y);
                var b = actual.GetPixel(x, y);
                if (Math.Max(Math.Abs(a.Red - b.Red), Math.Max(Math.Abs(a.Green - b.Green), Math.Abs(a.Blue - b.Blue))) > 40)
                    differing++;
            }
        int total = width * height;
        int allowed = Math.Max(total / 200, 8);
        return differing > allowed ? $"{differing}/{total} pixels differ (> {allowed} allowed)" : null;
    }

    private static SKBitmap Render(string source, int width, int height)
    {
        using var svg = new SKSvg();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(source));
        var picture = svg.Load(stream) ?? throw new InvalidDataException("SVG renderer did not produce a picture.");
        var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        canvas.DrawPicture(picture);
        canvas.Flush();
        return bitmap;
    }

    private static IReadOnlyList<(string Name, ColorImage Image, Config Config)> Cases() =>
    [
        ("bands_spline", Bands(), new Config()),
        ("bands_polygon", Bands(), new Config { Mode = FitMode.Polygon }),
        ("bands_pixel", Bands(), new Config { Mode = FitMode.Pixel, Optimize = 0 }),
        ("disc_spline", Disc(), new Config()),
        ("ring_spline", Ring(), new Config()),
        ("checker_spline", Checker(), new Config()),
        ("swatches_color", Swatches(), new Config()),
        ("checker_bw", Checker(), new Config { Clustering = Clustering.Binary }),
        ("bands_palette", Bands(), new Config { Palette = [Color.Black, Color.White], Optimize = 2 }),
        ("swatches_quant4", Swatches(), new Config { MaxColors = 4, Optimize = 2 }),
        ("disc_opt0", Disc(), new Config { Optimize = 0 }),
        ("disc_opt2", Disc(), new Config { Optimize = 2 }),
        ("disc_mosaic_pixel", Disc(), new Config { Hierarchical = Hierarchical.Cutout, Mode = FitMode.Pixel }),
        ("checker_mosaic_polygon", Checker(), new Config { Hierarchical = Hierarchical.Cutout, Mode = FitMode.Polygon, Optimize = 2 }),
        ("disc_mosaic_spline", Disc(), new Config { Hierarchical = Hierarchical.Cutout }),
        ("disc_watershed_spline", Disc(), new Config { Clustering = Clustering.Watershed }),
        ("swatches_watershed_mosaic", Swatches(), new Config { Clustering = Clustering.Watershed, Hierarchical = Hierarchical.Cutout, Mode = FitMode.Polygon }),
    ];

    private static ColorImage Bands()
    {
        Color[] colors = [new(220, 40, 40), new(40, 200, 60), new(50, 60, 220), new(230, 210, 40)];
        return BuildImage(48, 40, (x, _) => colors[x * colors.Length / 48]);
    }

    private static ColorImage Checker() => BuildImage(48, 48, (x, y) => ((x / 8 + y / 8) % 2 == 0)
        ? new Color(20, 20, 20) : new Color(235, 235, 235));

    private static ColorImage Disc() => BuildImage(48, 48, (x, y) =>
    {
        double dx = x - 24, dy = y - 24;
        return dx * dx + dy * dy <= 16 * 16 ? new Color(200, 60, 60) : new Color(240, 240, 240);
    });

    private static ColorImage Ring() => BuildImage(48, 48, (x, y) =>
    {
        double dx = x - 24, dy = y - 24, distance = dx * dx + dy * dy;
        return distance <= 20 * 20 && distance >= 9 * 9 ? new Color(40, 90, 200) : new Color(245, 245, 245);
    });

    private static ColorImage Swatches()
    {
        byte[] steps = [0, 85, 170, 255];
        return BuildImage(48, 48, (x, y) => new Color(steps[Math.Min(x / 12, 3)], steps[Math.Min(y / 12, 3)], 128));
    }

    private static ColorImage BuildImage(int width, int height, Func<int, int, Color> colorAt)
    {
        var image = new ColorImage(width, height);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++) image.SetPixel(x, y, colorAt(x, y));
        return image;
    }
}
