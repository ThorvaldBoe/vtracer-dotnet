using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class MosaicTests
{
    [Fact]
    public void PolygonShortcutsPreservePixelCentersAcrossJunctionsAndHoles()
    {
        var random = new Random(713);
        Color[] colors = [Color.Red, Color.White, new Color(0, 0, 255)];
        for (int iteration = 0; iteration < 20; iteration++)
        {
            var labels = Enumerable.Range(0, 64).Select(_ => random.Next(colors.Length)).ToArray();
            var segmentation = FromLabels(8, 8, labels, colors);
            var document = MosaicComposer.Compose(segmentation, FitMode.Polygon, default, -1);
            AssertPixelRasterMatches(document, LabelMap.FromSegmentation(segmentation));
        }
    }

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
    public void BoundaryGraphPreservesTJunctionAndCheckerboardPinchDegrees()
    {
        var tJunction = FromLabels(2, 2, [0, 0, 1, 2], [Color.Red, new Color(0, 255, 0), new Color(0, 0, 255)]);
        var tGraph = BoundaryGraph.Extract(LabelMap.FromSegmentation(tJunction));
        var tNode = Assert.Single(tGraph.Nodes, node => node.Corner == new PointI32(1, 1));
        Assert.Equal(3, tNode.Outgoing.Count(static edge => edge.HasValue));
        AssertPixelRasterMatches(MosaicComposer.ComposePixel(tJunction, -1), LabelMap.FromSegmentation(tJunction));

        var checkerboard = FromLabels(2, 2, [0, 1, 1, 0], [Color.Red, new Color(0, 0, 255)]);
        var checkerGraph = BoundaryGraph.Extract(LabelMap.FromSegmentation(checkerboard));
        var pinch = Assert.Single(checkerGraph.Nodes, node => node.Corner == new PointI32(1, 1));
        Assert.Equal(4, pinch.Outgoing.Count(static edge => edge.HasValue));
        AssertPixelRasterMatches(MosaicComposer.ComposePixel(checkerboard, -1), LabelMap.FromSegmentation(checkerboard));
    }

    [Fact]
    public void SingleRegionBoundaryIsOneClosedRing()
    {
        var segmentation = FromLabels(3, 2, [0, 0, 0, 0, 0, 0], [Color.Red]);
        var graph = BoundaryGraph.Extract(LabelMap.FromSegmentation(segmentation));

        Assert.Empty(graph.Nodes);
        Assert.True(Assert.Single(graph.Segments).IsRing);
        var document = MosaicComposer.ComposePixel(segmentation, -1);
        var shape = Assert.Single(document.Shapes);
        var path = Assert.Single(shape.Path.SubPaths);
        Assert.IsType<PathCmd.Close>(path.Commands[^1]);
        AssertPixelRasterMatches(document, LabelMap.FromSegmentation(segmentation));
    }

    [Fact]
    public void DisconnectedAndDiagonalPatchesKeepTheirDistinctContourTopology()
    {
        var islands = FromLabels(3, 2, [0, 1, 0, 0, 1, 0], [Color.Red, new Color(0, 0, 255)]);
        var islandMap = LabelMap.FromSegmentation(islands);
        var islandDocument = MosaicComposer.ComposePixel(islands, -1);
        Assert.Equal(2, islandDocument.Shapes[0].Path.SubPaths.Count);
        AssertPixelRasterMatches(islandDocument, islandMap);

        var diagonal = FromLabels(2, 2, [0, 1, 1, 0], [Color.Red, new Color(0, 0, 255)]);
        var diagonalMap = LabelMap.FromSegmentation(diagonal);
        var diagonalDocument = MosaicComposer.ComposePixel(diagonal, -1);
        Assert.Single(diagonalDocument.Shapes[0].Path.SubPaths);
        AssertPixelRasterMatches(diagonalDocument, diagonalMap);
    }

    [Fact]
    public void OutsidePixelsRemainUncoveredBesideAnInteriorRegion()
    {
        var segmentation = FromLabels(4, 4,
            [-1, -1, -1, -1,
             -1,  0,  0, -1,
             -1,  0,  0, -1,
             -1, -1, -1, -1], [Color.Red]);
        var map = LabelMap.FromSegmentation(segmentation);
        var document = MosaicComposer.ComposePixel(segmentation, -1);

        Assert.Single(document.Shapes);
        AssertPixelRasterMatches(document, map);
    }

    [Fact]
    public void NestedRegionsRetainTheirConcentricRings()
    {
        var labels = new int[6 * 6];
        for (int y = 0; y < 6; y++)
            for (int x = 0; x < 6; x++)
            {
                int depth = Math.Min(Math.Min(x, y), Math.Min(5 - x, 5 - y));
                labels[y * 6 + x] = depth == 0 ? 0 : depth == 1 ? 1 : 2;
            }
        var segmentation = FromLabels(6, 6, labels,
            [Color.Red, new Color(0, 255, 0), new Color(0, 0, 255)]);
        var expected = LabelMap.FromSegmentation(segmentation);
        var document = MosaicComposer.ComposePixel(segmentation, -1);

        Assert.Equal(3, document.Shapes.Count);
        Assert.Equal(2, document.Shapes[0].Path.SubPaths.Count);
        Assert.Equal(2, document.Shapes[1].Path.SubPaths.Count);
        Assert.Single(document.Shapes[2].Path.SubPaths);
        AssertPixelRasterMatches(document, expected);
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

    [Fact]
    public void SimilarColorMergeUsesAreaWeightedRunningMeans()
    {
        var segmentation = FromLabels(6, 2,
            [0, 0, 1, 1, 2, 2, 0, 0, 1, 1, 2, 2],
            [new Color(100, 100, 100), new Color(106, 106, 106), new Color(220, 220, 220)]);

        var map = LabelMap.FromSegmentation(segmentation);
        map.MergeSimilar(20);

        Assert.Equal(2, map.Paints.Count);
        Assert.Equal(map.Label(0, 0), map.Label(2, 0));
        Assert.NotEqual(map.Label(0, 0), map.Label(4, 0));
        Assert.Equal(new Color(103, 103, 103), map.Paints[(int)map.Label(0, 0)].Color);

        var chain = FromLabels(3, 1, [0, 1, 2],
            [new Color(100, 100, 100), new Color(103, 103, 103), new Color(106, 106, 106)]);
        var running = LabelMap.FromSegmentation(chain);
        running.MergeSimilar(9);

        Assert.Equal(2, running.Paints.Count);
        Assert.Equal(running.Label(0, 0), running.Label(1, 0));
        Assert.NotEqual(running.Label(1, 0), running.Label(2, 0));
        Assert.Equal(new Color(101, 101, 101), running.Paints[(int)running.Label(0, 0)].Color);
    }

    [Fact]
    public void SimilarColorMergeKeepsOutsideAndNonAdjacentRegionsSeparate()
    {
        var separated = FromLabels(3, 1, [0, -1, 1], [Color.Black, Color.Black]);
        var map = LabelMap.FromSegmentation(separated);
        map.MergeSimilar(100);

        Assert.Equal(2, map.Paints.Count);
        Assert.Equal(uint.MaxValue, map.Label(1, 0));
        Assert.NotEqual(map.Label(0, 0), map.Label(2, 0));

        var threshold = FromLabels(3, 1, [0, 1, 2],
            [new Color(100, 100, 100), new Color(100, 100, 100), new Color(101, 101, 101)]);
        var exact = LabelMap.FromSegmentation(threshold);
        exact.MergeSimilar(0);
        Assert.Equal(2, exact.Paints.Count);
        Assert.Equal(exact.Label(0, 0), exact.Label(1, 0));
        Assert.NotEqual(exact.Label(1, 0), exact.Label(2, 0));

        var disabled = LabelMap.FromSegmentation(threshold);
        uint[] labels = disabled.Labels.ToArray();
        disabled.MergeSimilar(-1);
        Assert.Equal(labels, disabled.Labels);
        Assert.Equal(3, disabled.Paints.Count);
    }

    [Fact]
    public void CutoutMergesNearbyGradientFacesToTheirAreaWeightedPaint()
    {
        var segmentation = FromLabels(6, 2,
            [0, 0, 1, 1, 2, 2, 0, 0, 1, 1, 2, 2],
            [new Color(100, 100, 100), new Color(102, 102, 102), new Color(104, 104, 104)]);

        var unmerged = MosaicComposer.ComposePixel(segmentation, mergeDifference: 0);
        var merged = MosaicComposer.ComposePixel(segmentation, mergeDifference: 16);

        Assert.Equal(3, unmerged.Shapes.Count);
        var shape = Assert.Single(merged.Shapes);
        Assert.Equal(new Color(102, 102, 102), shape.Paint.Color);
    }

    [Fact]
    public void SplineBoundariesKeepJunctionAnchorsPinnedThroughCurvePasses()
    {
        var segmentation = FromLabels(4, 4,
            [0, 0, 1, 1,
             0, 0, 1, 1,
             2, 2, 1, 1,
             2, 2, 2, 2],
            [Color.Red, new Color(0, 255, 0), new Color(0, 0, 255)]);
        var graph = BoundaryGraph.Extract(LabelMap.FromSegmentation(segmentation));
        var curves = MosaicComposer.Compose(segmentation, FitMode.Spline,
            FitParams.FromDegrees(60, 4, 10, 45), mergeDifference: -1,
            curvePasses: [new SimplifyCurves(2, Math.PI / 3)]);
        var anchors = curves.Shapes.SelectMany(static shape => shape.Path.SubPaths)
            .SelectMany(static path => path.Commands)
            .Select(command => command switch
            {
                PathCmd.MoveTo move => (PointF64?)move.Point,
                PathCmd.LineTo line => line.Point,
                PathCmd.CubicTo cubic => cubic.End,
                _ => null,
            })
            .Where(static point => point.HasValue)
            .Select(static point => point!.Value)
            .ToHashSet();

        Assert.NotEmpty(graph.Nodes);
        Assert.All(graph.Nodes, node => Assert.Contains(new PointF64(node.Corner.X, node.Corner.Y), anchors));
    }

    private static Segmentation FromLabels(int width, int height, int[] labels, Color[] colors)
    {
        var segmentation = new Segmentation((uint)width, (uint)height);
        for (int region = 0; region < colors.Length; region++)
        {
            var mask = new BinaryImage(width, height);
            for (int i = 0; i < labels.Length; i++)
                if (labels[i] == region) mask.SetPixel(i % width, i / width, true);
            if (mask.Area > 0) segmentation.Layers.Add(new Layer(Paint.Solid(colors[region]), new RegionMask(mask, default)));
        }
        return segmentation;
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
