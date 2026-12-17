using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class WatershedTests
{
    [Fact]
    public void PersistenceRadixSortMatchesStableComparisonSort()
    {
        var sort = typeof(WatershedHierarchy).GetMethod("SortPersistence",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var random = new Random(713);
        foreach (int length in new[] { 0, 1, 255, 256, 1024, 8192 })
        foreach (int bits in new[] { 0, 8, 24, 40, 64 })
        {
            var values = new ulong[length];
            for (int i = 0; i < length; i++)
            {
                ulong raw = ((ulong)(uint)random.NextInt64(0, 1L << 32) << 32) |
                    (uint)random.NextInt64(0, 1L << 32);
                values[i] = bits == 64 ? raw : raw & ((1UL << bits) - 1);
                if (i % 5 == 0) values[i] = 0;
            }
            var expected = Enumerable.Range(0, length).OrderBy(i => values[i]).ToArray();
            Assert.Equal(expected, (int[])sort.Invoke(null, [values])!);
        }
    }

    [Fact]
    public void UniformImageAtZeroDetailProducesOneFullCanvasLayer()
    {
        var image = new ColorImage(3, 2);
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++) image.SetPixel(x, y, new Color(32, 80, 120));

        var hierarchy = WatershedHierarchy.Build(image);
        var segmentation = hierarchy.Cut(image, 0);

        Assert.Single(segmentation.Layers);
        Assert.Equal(6UL, segmentation.Layers[0].Mask.Area);
        Assert.Equal(new Color(32, 80, 120), segmentation.Layers[0].Paint.Color);
    }

    [Fact]
    public void HighDetailCutRetainsPixelScaleRegionsAndFullCanvasCoverage()
    {
        var image = new ColorImage(3, 1);
        image.SetPixel(0, 0, Color.Black);
        image.SetPixel(1, 0, new Color(127, 127, 127));
        image.SetPixel(2, 0, Color.White);
        var hierarchy = WatershedHierarchy.Build(image);

        var segmentation = hierarchy.Cut(image, 255);

        Assert.True(segmentation.Layers.Count >= 2);
        Assert.Equal(3UL, segmentation.Layers[0].Mask.Area);
        Assert.Equal(3UL, segmentation.Layers.TakeLast(2).Aggregate(0UL, (sum, layer) => sum + layer.Mask.Area));
    }

    [Fact]
    public void ConfigCanBuildWatershedPipeline()
    {
        var pipeline = new Config { Clustering = Clustering.Watershed, FilterSpeckle = 0 }.Build();
        var image = new ColorImage(4, 4);
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++) image.SetPixel(x, y, new Color(25, 50, 75));

        var doc = pipeline.Run(image);

        Assert.NotEmpty(doc.Shapes);
        Assert.Equal(new Color(25, 50, 75), doc.Shapes[0].Paint.Color);
    }

    [Fact]
    public void MinimumAreaAbsorbsSmallAdjacentRegions()
    {
        var image = new ColorImage(3, 1);
        image.SetPixel(0, 0, Color.Black);
        image.SetPixel(1, 0, new Color(120, 120, 120));
        image.SetPixel(2, 0, Color.White);
        var segmentation = WatershedHierarchy.Build(image).Cut(image, 255, minArea: 2);

        Assert.Single(segmentation.Layers);
        Assert.Equal(3UL, segmentation.Layers[0].Mask.Area);
    }

    [Fact]
    public void AntialiasedNoisyEdgeSnapsToOneCrossingPerColumn()
    {
        const int width = 32, height = 16;
        var image = new ColorImage(width, height);
        double Edge(int x) => 6.0 + 0.2 * x;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                double t = Math.Clamp((y + 0.5 - Edge(x)) / 4.0 + 0.5, 0.0, 1.0);
                int value = (int)Math.Round(t * 200.0);
                if (t > 0.0 && t < 1.0) value += (x * 7 + y * 13) % 5 - 2;
                byte channel = (byte)Math.Clamp(value, 0, 255);
                image.SetPixel(x, y, new Color(channel, channel, channel));
            }
        var segmentation = new WatershedFrontend { Detail = 26, MinArea = 1 }.Segment(image);
        var labels = Flatten(segmentation);

        Assert.Equal(2, labels.Distinct().Count());
        for (int x = 0; x < width; x++)
        {
            var crossing = Enumerable.Range(1, height - 1).Where(y => labels[y * width + x] != labels[(y - 1) * width + x]).ToArray();
            Assert.Single(crossing);
            Assert.InRange(Math.Abs(crossing[0] - Edge(x)), 0.0, 1.5);
        }
    }

    [Fact]
    public void BoundarySnapKeepsAColorCorrectNotchInTheRealRegion()
    {
        var image = MakeImage(16, 16, (x, y) => (x, y) == (7, 7)
            ? new Color(190, 190, 190)
            : x < 8 ? Color.Black : new Color(200, 200, 200));
        var labels = Flatten(new WatershedFrontend { Detail = 26, MinArea = 1 }.Segment(image));

        Assert.Equal(2, labels.Distinct().Count());
        Assert.Equal(labels[7 * 16 + 7], labels[7 * 16 + 8]);
        Assert.NotEqual(labels[7 * 16 + 7], labels[7 * 16 + 6]);
    }

    [Fact]
    public void SnappedWatershedDoesNotLeaveTinyDetachedPatches()
    {
        const int width = 64, height = 64;
        var image = new ColorImage(width, height);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int value = x < 30 ? 40 : x > 33 ? 220 : 40 + (x - 30) * 45;
                value += (x * 17 + y * 31) % 7 - 3;
                byte channel = (byte)Math.Clamp(value, 0, 255);
                image.SetPixel(x, y, new Color(channel, channel, channel));
            }
        var labels = Flatten(new WatershedFrontend { Detail = 128, MinArea = 16 }.Segment(image));

        Assert.All(ComponentSizes(labels, width, height), size => Assert.True(size >= 16, $"Detached component has {size} pixels."));
    }

    [Fact]
    public void FlatImageAndTwoToneImagePreserveWatershedStackInvariants()
    {
        var flat = MakeImage(24, 16, (_, _) => new Color(90, 120, 150));
        foreach (uint detail in new uint[] { 0, 128, 255 })
        {
            var one = new WatershedFrontend { Detail = detail, MinArea = 0 }.Segment(flat);
            Assert.Single(one.Layers);
            AssertStack(one, 1);
        }

        var twoTone = MakeImage(32, 20, (x, _) => x < 16 ? new Color(220, 40, 40) : new Color(40, 60, 220));
        var segmentation = new WatershedFrontend { Detail = 128, MinArea = 0 }.Segment(twoTone);
        Assert.Equal(3, segmentation.Layers.Count);
        AssertStack(segmentation, 2);
        Assert.Equal(16UL * 20, segmentation.Layers[1].Mask.Area);
        Assert.Equal(16UL * 20, segmentation.Layers[2].Mask.Area);
    }

    [Fact]
    public void DetailIsMonotoneAndMinimumAreaAbsorbsSmallBasins()
    {
        var gradient = MakeImage(64, 48, (x, y) =>
        {
            int value = 128 + (int)(Math.Sin(x * 4) * 40 + Math.Cos(y * 3) * 40);
            return new Color((byte)Math.Clamp(value + x / 16 * 20, 0, 255),
                (byte)Math.Clamp(value + y / 12 * 25, 0, 255), 128);
        });
        int previous = 0;
        foreach (uint detail in new uint[] { 0, 64, 128, 192, 255 })
        {
            var segmentation = new WatershedFrontend { Detail = detail, MinArea = 0 }.Segment(gradient);
            int count = Regions(segmentation);
            Assert.True(count >= previous, $"detail {detail}: {count} regions followed {previous}");
            AssertStack(segmentation, count);
            previous = count;
        }
        Assert.True(previous > 1);

        var fleck = MakeImage(40, 30, (x, y) =>
            x is >= 4 and < 7 && y is >= 4 and < 7 ? new Color(10, 200, 10)
            : x is >= 20 and < 32 && y is >= 10 and < 22 ? new Color(200, 30, 30)
            : new Color(240, 240, 240));
        var keep = new WatershedFrontend { Detail = 255, MinArea = 0 }.Segment(fleck);
        var absorb = new WatershedFrontend { Detail = 255, MinArea = 16 }.Segment(fleck);
        Assert.True(Regions(keep) > Regions(absorb));
        Assert.Equal(2, Regions(absorb));
        AssertStack(absorb, 2);
    }

    [Fact]
    public void CachedHierarchyAndSessionRecutsMatchOneShotSegmentation()
    {
        var image = MakeImage(48, 32, (x, y) => new Color((byte)((x * 5 + y * 3) % 200), (byte)(x / 8 * 30), (byte)(y / 8 * 40)));
        var hierarchy = WatershedHierarchy.Build(image);
        foreach (uint detail in new uint[] { 64, 128, 200 })
        {
            var recut = hierarchy.Cut(image, detail, 16);
            var oneShot = new WatershedFrontend { Detail = detail, MinArea = 16 }.Segment(image);
            Assert.Equal(Flatten(oneShot), Flatten(recut));
        }
        var session = new Session(image);
        foreach (uint detail in new uint[] { 128, 200, 64 })
        {
            var config = new Config { Clustering = Clustering.Watershed, WatershedDetail = detail };
            Assert.Equal(config.Build().ToSvg(image), session.RenderSvg(config));
        }
    }

    [Fact]
    public void RepeatedWatershedSegmentationIsDeterministic()
    {
        var image = MakeImage(48, 32, (x, y) => new Color(
            (byte)((x * 7 + y * 13) % 256), (byte)((x * 3) % 256), (byte)((y * 5) % 256)));
        var frontend = new WatershedFrontend { Detail = 160, MinArea = 4 };

        var first = frontend.Segment(image);
        var second = frontend.Segment(image);

        Assert.Equal(Flatten(first), Flatten(second));
        Assert.Equal(first.Layers.Count, second.Layers.Count);
        for (int i = 0; i < first.Layers.Count; i++)
        {
            Assert.Equal(first.Layers[i].Paint, second.Layers[i].Paint);
            Assert.Equal(first.Layers[i].Mask.Offset, second.Layers[i].Mask.Offset);
            Assert.Equal(first.Layers[i].Mask.Area, second.Layers[i].Mask.Area);
        }
    }

    [Fact]
    public void CutoutMergeToleranceTracksDetailAndTheJustNoticeableDifferenceFloor()
    {
        ColorImage Halves(Color left, Color right) => MakeImage(32, 20, (x, _) => x < 16 ? left : right);
        Config Cutout(uint detail) => new()
        {
            Clustering = Clustering.Watershed,
            Hierarchical = Hierarchical.Cutout,
            WatershedDetail = detail,
            FilterSpeckle = 0,
        };

        var close = Halves(new Color(100, 100, 100), new Color(104, 104, 104));
        Assert.Single(Cutout(128).Build().Run(close).Shapes);
        Assert.Equal(2, Cutout(255).Build().Run(close).Shapes.Count);
        var indistinguishable = Halves(new Color(0x86, 0x33, 0x39), new Color(0x86, 0x32, 0x38));
        Assert.Single(Cutout(255).Build().Run(indistinguishable).Shapes);
    }

    [Fact]
    public void DiagonalTouchCreatesFourBasinsAndNestedRegionsKeepTheirHole()
    {
        var checker = MakeImage(16, 16, (x, y) => (x / 8 + y / 8) % 2 == 0
            ? new Color(30, 30, 30) : new Color(220, 220, 220));
        var checkerSeg = new WatershedFrontend { Detail = 255, MinArea = 0 }.Segment(checker);
        var labels = Flatten(checkerSeg);
        Assert.Equal(4, Regions(checkerSeg));
        Assert.NotEqual(labels[2 * 16 + 2], labels[10 * 16 + 10]);
        Assert.NotEqual(labels[2 * 16 + 10], labels[10 * 16 + 2]);
        AssertStack(checkerSeg, 4);

        var nested = MakeImage(32, 32, (x, y) =>
        {
            bool ring = x is >= 4 and < 28 && y is >= 4 and < 28;
            bool core = x is >= 10 and < 22 && y is >= 10 and < 22;
            return core ? new Color(130, 130, 130) : ring ? new Color(40, 40, 40) : new Color(230, 230, 230);
        });
        var seg = new WatershedFrontend { Detail = 255, MinArea = 0 }.Segment(nested);
        var nestedLabels = Flatten(seg);
        Assert.Equal(3, Regions(seg));
        Assert.NotEqual(nestedLabels[1 * 32 + 1], nestedLabels[6 * 32 + 6]);
        Assert.NotEqual(nestedLabels[6 * 32 + 6], nestedLabels[16 * 32 + 16]);
        AssertStack(seg, 3);
        var config = new Config { Clustering = Clustering.Watershed, Hierarchical = Hierarchical.Cutout,
            WatershedDetail = 255, FilterSpeckle = 0 };
        var doc = config.Build().Run(nested);
        Assert.Equal(3, doc.Shapes.Count);
        Assert.Equal(2, doc.Shapes.Single(shape => shape.Paint.Color == new Color(40, 40, 40)).Path.SubPaths.Count);
    }

    [Fact]
    public void VolumeExtinctionKeepsVividSmallBasinAndRampsKeepPlateauMeans()
    {
        var image = MakeImage(48, 32, (x, y) =>
            x is >= 4 and < 7 && y is >= 4 and < 7 ? Color.Black
            : x is >= 20 and < 30 && y is >= 10 and < 20 ? new Color(132, 132, 132)
            : new Color(128, 128, 128));
        var segmentation = new WatershedFrontend { Detail = 26, MinArea = 0 }.Segment(image);
        Assert.Equal(2, Regions(segmentation));
        var labels = Flatten(segmentation);
        int dot = labels[5 * 48 + 5];
        Assert.Equal(9, labels.Count(label => label == dot));
        Assert.Equal(labels[0], labels[15 * 48 + 25]);

        byte Level(int x) => x switch
        {
            <= 19 => 40, 20 => 69, 21 => 99, <= 41 => 128, 42 => 157, 43 => 187, _ => 216,
        };
        var ramps = MakeImage(64, 16, (x, _) => { byte v = Level(x); return new Color(v, v, v); });
        var rampSeg = new WatershedFrontend { Detail = 40, MinArea = 4 }.Segment(ramps);
        Assert.Equal(3, Regions(rampSeg));
        var means = rampSeg.Layers.Reverse().Take(3).Select(layer => layer.Paint.Color.R).OrderBy(static value => value).ToArray();
        int[] expected = [40, 128, 216];
        for (int i = 0; i < expected.Length; i++) Assert.InRange(Math.Abs(means[i] - expected[i]), 0, 20);
    }

    [Fact]
    public void SinglePixelRowsAndColumnsSplitAndIdenticalPaletteFacesMerge()
    {
        var one = MakeImage(1, 1, (_, _) => new Color(7, 8, 9));
        AssertStack(new WatershedFrontend { Detail = 128, MinArea = 0 }.Segment(one), 1);
        var row = MakeImage(16, 1, (x, _) => x < 8 ? Color.Black : Color.White);
        var rowSeg = new WatershedFrontend { Detail = 128, MinArea = 0 }.Segment(row);
        Assert.Equal(2, Regions(rowSeg)); AssertStack(rowSeg, 2);
        var column = MakeImage(1, 16, (_, y) => y < 8 ? Color.Black : Color.White);
        var columnSeg = new WatershedFrontend { Detail = 128, MinArea = 0 }.Segment(column);
        Assert.Equal(2, Regions(columnSeg)); AssertStack(columnSeg, 2);

        var image = MakeImage(32, 32, (x, y) => y < 16
            ? x < 16 ? new Color(200, 200, 200) : new Color(20, 20, 20)
            : new Color(180, 180, 180));
        var config = new Config
        {
            Clustering = Clustering.Watershed, Hierarchical = Hierarchical.Cutout,
            WatershedDetail = 255, FilterSpeckle = 0, Palette = [Color.White, Color.Black],
        };
        Assert.Equal(2, config.Build().Run(image).Shapes.Count);
    }

    private static int[] Flatten(Segmentation segmentation)
    {
        int width = checked((int)segmentation.Width), height = checked((int)segmentation.Height);
        var labels = Enumerable.Repeat(-1, width * height).ToArray();
        for (int region = 0; region < segmentation.Layers.Count; region++)
        {
            var mask = segmentation.Layers[region].Mask;
            for (int y = 0; y < mask.Image.Height; y++)
                for (int x = 0; x < mask.Image.Width; x++)
                    if (mask.Image.GetPixel(x, y)) labels[(mask.Offset.Y + y) * width + mask.Offset.X + x] = region;
        }
        return labels;
    }

    private static int Regions(Segmentation segmentation) => Flatten(segmentation).Distinct().Count();

    private static void AssertStack(Segmentation segmentation, int regions)
    {
        int width = (int)segmentation.Width, height = (int)segmentation.Height;
        var bottom = segmentation.Layers[0].Mask;
        Assert.Equal((width, height), (bottom.Image.Width, bottom.Image.Height));
        Assert.Equal((ulong)(width * height), bottom.Area);
        Assert.True(segmentation.Layers.Count <= 2 * Math.Max(regions, 1) - 1);
        var labels = Flatten(segmentation);
        Assert.DoesNotContain(-1, labels);
        Assert.Equal(regions, labels.Distinct().Count());
        int firstFinal = segmentation.Layers.Count - regions;
        Assert.All(labels.Distinct(), label => Assert.True(label >= firstFinal));
    }

    private static ColorImage MakeImage(int width, int height, Func<int, int, Color> colorAt)
    {
        var image = new ColorImage(width, height);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++) image.SetPixel(x, y, colorAt(x, y));
        return image;
    }

    private static List<int> ComponentSizes(int[] labels, int width, int height)
    {
        var seen = new bool[labels.Length];
        var sizes = new List<int>();
        var queue = new Queue<int>();
        for (int start = 0; start < labels.Length; start++)
        {
            if (seen[start]) continue;
            int region = labels[start], size = 0;
            seen[start] = true; queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int pixel = queue.Dequeue(); size++;
                int x = pixel % width, y = pixel / width;
                Visit(x > 0 ? pixel - 1 : -1); Visit(x + 1 < width ? pixel + 1 : -1);
                Visit(y > 0 ? pixel - width : -1); Visit(y + 1 < height ? pixel + width : -1);
                void Visit(int next)
                {
                    if (next < 0 || seen[next] || labels[next] != region) return;
                    seen[next] = true; queue.Enqueue(next);
                }
            }
            sizes.Add(size);
        }
        return sizes;
    }
}
