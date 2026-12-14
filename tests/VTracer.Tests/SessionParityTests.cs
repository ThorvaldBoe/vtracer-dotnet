using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class SessionParityTests
{
    [Fact]
    public void SegmentKeyChangesOnlyWhenSegmentationInputsChange()
    {
        var baseline = new Config();
        var key = baseline.SegmentKey();

        Config[] finishChanges =
        [
            new() { CornerThreshold = 90 },
            new() { Optimize = 0 },
            new() { Hierarchical = Hierarchical.Cutout },
            new() { MaxColors = 4 },
            new() { Mode = FitMode.Polygon, Simplify = 1.5, PathPrecision = 1 },
            new() { Palette = [Color.Black, Color.White] },
        ];
        Assert.All(finishChanges, config => Assert.Equal(key, config.SegmentKey()));

        Config[] segmentationChanges =
        [
            new() { FilterSpeckle = baseline.FilterSpeckle + 4 },
            new() { ColorPrecision = 4 },
            new() { LayerDifference = 32 },
            new() { Clustering = Clustering.Binary },
            new() { Clustering = Clustering.Watershed },
            new() { WatershedDetail = 200 },
            new() { BinaryThreshold = 100 },
            new() { BinaryAdaptive = true },
            new() { BinaryAdaptiveWindow = 11 },
            new() { BinaryAdaptiveT = 12 },
        ];
        Assert.All(segmentationChanges, config => Assert.NotEqual(key, config.SegmentKey()));
    }

    [Fact]
    public void CachedSessionMatchesFreshPipelineThroughoutConfigurationWalk()
    {
        var image = Textured();
        var session = new Session(image);
        var config = new Config();
        Action<Config>[] steps =
        [
            _ => { },
            c => c.CornerThreshold = 90,
            c => c.Mode = FitMode.Polygon,
            c => c.Optimize = 2,
            c => c.Hierarchical = Hierarchical.Cutout,
            c => c.PathPrecision = 1,
            c => c.FilterSpeckle = 6,
            c => c.LayerDifference = 32,
            c => c.ColorPrecision = 5,
            c => c.Clustering = Clustering.Watershed,
            c => c.WatershedDetail = 200,
            c => c.WatershedDetail = 64,
            c => c.Hierarchical = Hierarchical.Stacked,
            c => c.Mode = FitMode.Spline,
            c => c.Clustering = Clustering.Binary,
            c => c.BinaryThreshold = 100,
            c => c.BinaryAdaptive = true,
            c => c.Clustering = Clustering.Watershed,
            c => c.MaxColors = 4,
            c =>
            {
                c.Clustering = Clustering.ColorCluster;
                c.MaxColors = null;
                c.Palette = [Color.Black, Color.White, new Color(200, 40, 40)];
            },
            c => c.FilterSpeckle = 2,
        ];
        string[] names =
        [
            "initial", "corner threshold", "polygon mode", "optimize level", "cutout", "path precision",
            "speckle", "layer difference", "color precision", "watershed", "watershed detail 200",
            "watershed detail 64", "stacked", "spline mode", "binary", "binary threshold", "adaptive binary",
            "watershed cache revisit", "automatic palette", "fixed palette", "speckle again",
        ];

        for (int i = 0; i < steps.Length; i++)
        {
            steps[i](config);
            Assert.True(config.Build().ToSvg(image) == session.RenderSvg(config), $"step `{names[i]}`");
        }
    }

    [Fact]
    public void ProgressRenderMatchesOneShotForEachFrontendAndWarmsTheCache()
    {
        var image = Textured();
        foreach (var clustering in new[] { Clustering.ColorCluster, Clustering.Watershed, Clustering.Binary })
        {
            var config = new Config { Clustering = clustering };
            string oneShot = config.Build().ToSvg(image);
            var session = new Session(image);
            var updates = new List<Progress>();
            var document = session.RenderWithProgress(config, new CancelToken(), updates.Add);
            string progressSvg = config.Build().Writer.Write(document);

            Assert.Equal(oneShot, progressSvg);
            Assert.Equal(oneShot, session.RenderSvg(config));
            Assert.Contains(updates, update => update.Phase == Phase.Segment && update.Fraction == 1f);
        }
    }

    [Fact]
    public void InvalidatedSessionRebuildsToTheSameOutput()
    {
        var image = Textured();
        var config = new Config { Clustering = Clustering.Watershed };
        string expected = config.Build().ToSvg(image);
        var session = new Session(image);

        Assert.Equal(expected, session.RenderSvg(config));
        session.Invalidate();
        Assert.Equal(expected, session.RenderSvg(config));
    }

    private static ColorImage Textured()
    {
        var image = new ColorImage(48, 48);
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
            {
                Color color;
                if (y >= 32)
                {
                    byte gradient = (byte)(60 + x * 3);
                    color = new Color(gradient, gradient, 200);
                }
                else if (x is >= 4 and < 7 && y is >= 4 and < 7) color = new Color(10, 200, 10);
                else color = (x / 16, y / 16) switch
                {
                    (0, _) => new Color(220, 40, 40),
                    (1, _) => new Color(40, 200, 60),
                    _ => new Color(230, 210, 40),
                };
                image.SetPixel(x, y, color);
            }
        return image;
    }
}
