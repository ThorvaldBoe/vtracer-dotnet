using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class MosaicTests
{
    [Fact]
    public void FlatteningUsesTheTopmostPaintAtEachPixel()
    {
        var segmentation = new Segmentation(2, 1);
        segmentation.Layers.Add(Layer(Color.Black, 0));
        segmentation.Layers.Add(Layer(Color.White, 1));

        var map = LabelMap.FromSegmentation(segmentation);

        Assert.Equal(new uint[] { 0, 1 }, map.Labels);
        Assert.Equal(uint.MaxValue, map.Label(-1, 0));
        Assert.Equal(uint.MaxValue, map.Label(2, 0));
    }

    [Fact]
    public void MosaicComposesAdjacentRegionsFromOneSharedBoundaryGraph()
    {
        var segmentation = new Segmentation(2, 1);
        segmentation.Layers.Add(Layer(Color.Black, 0));
        segmentation.Layers.Add(Layer(Color.White, 1));

        var document = MosaicComposer.ComposePixel(segmentation, mergeDifference: -1);

        Assert.Equal(2, document.Shapes.Count);
        Assert.All(document.Shapes, shape => Assert.Single(shape.Path.SubPaths));
        Assert.All(document.Shapes, shape => Assert.IsType<PathCmd.Close>(shape.Path.SubPaths[0].Commands[^1]));
    }

    [Fact]
    public void SimilarAdjacentRegionsMergeAndSinglePixelRegionStaysClosed()
    {
        var segmentation = new Segmentation(2, 1);
        segmentation.Layers.Add(Layer(Color.Black, 0));
        segmentation.Layers.Add(Layer(new Color(2, 2, 2), 1));

        var document = MosaicComposer.ComposePixel(segmentation, mergeDifference: 6);

        var shape = Assert.Single(document.Shapes);
        Assert.Equal(new Color(1, 1, 1), shape.Paint.Color);
        Assert.Single(shape.Path.SubPaths);
    }

    [Fact]
    public void MosaicPreservesHoleAndCheckerboardBoundaries()
    {
        var hole = new Segmentation(3, 3);
        hole.Layers.Add(FullLayer(Color.Black, 3, 3));
        hole.Layers.Add(Layer(Color.White, 1, 1));
        var holeDoc = MosaicComposer.ComposePixel(hole, mergeDifference: -1);
        Assert.Equal(2, holeDoc.Shapes.Count);
        Assert.Equal(2, holeDoc.Shapes[0].Path.SubPaths.Count);

        var checker = new Segmentation(2, 2);
        checker.Layers.Add(Layer(Color.Black, (0, 0), (1, 1)));
        checker.Layers.Add(Layer(Color.White, (1, 0), (0, 1)));
        var checkerDoc = MosaicComposer.ComposePixel(checker, mergeDifference: -1);
        Assert.Equal(2, checkerDoc.Shapes.Count);
        Assert.All(checkerDoc.Shapes.SelectMany(shape => shape.Path.SubPaths), path =>
            Assert.IsType<PathCmd.Close>(path.Commands[^1]));
    }

    [Fact]
    public void CutoutConfigurationRunsEndToEndWithTheSelectedFitMode()
    {
        var image = new ColorImage(4, 4);
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++) image.SetPixel(x, y, Color.Black);
        var config = new Config
        {
            Clustering = Clustering.Binary,
            Hierarchical = Hierarchical.Cutout,
            FilterSpeckle = 0,
            Mode = FitMode.Spline,
            Optimize = 0,
        };

        var document = config.Build().Run(image);

        Assert.Single(document.Shapes);
        Assert.NotEmpty(document.Shapes[0].Path.SubPaths[0].Commands);
        Assert.Equal(Hierarchical.Cutout, config.Build().CompositingMode);
    }

    [Fact]
    public void SmallRandomLabelMapsProduceClosedContoursInEveryFitMode()
    {
        var random = new Random(1234);
        var colors = new[] { Color.Black, Color.White, Color.Red, new Color(0, 0, 255) };
        for (int sample = 0; sample < 24; sample++)
        {
            int width = random.Next(1, 6), height = random.Next(1, 6);
            var segmentation = new Segmentation((uint)width, (uint)height);
            var masks = colors.Select(_ => new BinaryImage(width, height)).ToArray();
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
                masks[random.Next(masks.Length)].SetPixel(x, y, true);
            for (int region = 0; region < masks.Length; region++)
                if (masks[region].Area > 0) segmentation.Layers.Add(new Layer(Paint.Solid(colors[region]), new RegionMask(masks[region], default)));

            var expected = LabelMap.FromSegmentation(segmentation);
            var pixelDocument = MosaicComposer.ComposePixel(segmentation, mergeDifference: -1);
            AssertPixelRasterMatches(pixelDocument, expected);
            foreach (FitMode mode in Enum.GetValues<FitMode>())
            {
                var document = MosaicComposer.Compose(segmentation, mode,
                    FitParams.FromDegrees(60, 4, 4, 45), mergeDifference: -1);
                Assert.All(document.Shapes.SelectMany(shape => shape.Path.SubPaths), path =>
                    Assert.IsType<PathCmd.Close>(path.Commands[^1]));
            }
        }
    }

    private static void AssertPixelRasterMatches(VectorDoc document, LabelMap expected)
    {
        for (int y = 0; y < expected.Height; y++)
            for (int x = 0; x < expected.Width; x++)
            {
                var covering = document.Shapes.Where(shape =>
                    shape.Path.SubPaths.Sum(path => Winding(path, x + 0.5, y + 0.5)) != 0).ToArray();
                uint label = expected.Label(x, y);
                if (label == uint.MaxValue)
                {
                    Assert.Empty(covering);
                    continue;
                }
                var shape = Assert.Single(covering);
                Assert.Equal(expected.Paints[(int)label].Color, shape.Paint.Color);
            }
    }

    private static int Winding(SubPath path, double x, double y)
    {
        var points = path.Commands.OfType<PathCmd.MoveTo>().Select(static command => command.Point)
            .Concat(path.Commands.OfType<PathCmd.LineTo>().Select(static command => command.Point)).ToArray();
        int winding = 0;
        for (int i = 0; i < points.Length; i++)
        {
            var a = points[i]; var b = points[(i + 1) % points.Length];
            double cross = (b.X - a.X) * (y - a.Y) - (x - a.X) * (b.Y - a.Y);
            if (a.Y <= y && b.Y > y && cross > 0) winding++;
            else if (a.Y > y && b.Y <= y && cross < 0) winding--;
        }
        return winding;
    }

    private static Layer Layer(Color color, int x)
    {
        var mask = new BinaryImage(1, 1); mask.SetPixel(0, 0, true);
        return new Layer(Paint.Solid(color), new RegionMask(mask, new PointI32(x, 0)));
    }

    private static Layer Layer(Color color, int x, int y)
    {
        var mask = new BinaryImage(1, 1); mask.SetPixel(0, 0, true);
        return new Layer(Paint.Solid(color), new RegionMask(mask, new PointI32(x, y)));
    }

    private static Layer FullLayer(Color color, int width, int height)
    {
        var mask = new BinaryImage(width, height);
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++) mask.SetPixel(x, y, true);
        return new Layer(Paint.Solid(color), new RegionMask(mask, default));
    }

    private static Layer Layer(Color color, params (int X, int Y)[] pixels)
    {
        var mask = new BinaryImage(2, 2);
        foreach (var pixel in pixels) mask.SetPixel(pixel.X, pixel.Y, true);
        return new Layer(Paint.Solid(color), new RegionMask(mask, default));
    }
}
