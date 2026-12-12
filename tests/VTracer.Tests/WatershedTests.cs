using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class WatershedTests
{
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
