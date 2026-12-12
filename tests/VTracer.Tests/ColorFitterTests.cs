using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class ColorFitterTests
{
    [Fact]
    public void IdentityLeavesLayersUnchanged()
    {
        var segmentation = new Segmentation(3, 1);
        segmentation.Layers.Add(Layer(Color.Black, 0));
        segmentation.Layers.Add(Layer(Color.White, 1));
        var before = segmentation.Layers.ToArray();

        new Identity().Fit(segmentation);

        Assert.Equal(before, segmentation.Layers);
    }

    [Fact]
    public void MergeAdjacentUnionsEachSamePaintRunAndKeepsOrder()
    {
        var segmentation = new Segmentation(3, 1);
        segmentation.Layers.Add(Layer(Color.Black, 0));
        segmentation.Layers.Add(Layer(Color.Black, 1));
        segmentation.Layers.Add(Layer(Color.White, 2));
        segmentation.Layers.Add(Layer(Color.Black, 1));

        new MergeAdjacent().Fit(segmentation);

        Assert.Equal(3, segmentation.Layers.Count);
        Assert.Equal(Paint.Solid(Color.Black), segmentation.Layers[0].Paint);
        Assert.Equal(2UL, segmentation.Layers[0].Mask.Area);
        Assert.Equal(new PointI32(0, 0), segmentation.Layers[0].Mask.Offset);
        Assert.Equal(Paint.Solid(Color.White), segmentation.Layers[1].Paint);
        Assert.Equal(Paint.Solid(Color.Black), segmentation.Layers[2].Paint);
        Assert.Equal(1UL, segmentation.Layers[2].Mask.Area);
    }

    [Fact]
    public void FixedPaletteChoosesNearestColorInOkLab()
    {
        var segmentation = new Segmentation(1, 1);
        segmentation.Layers.Add(Layer(new Color(250, 10, 10), 0));

        new FixedPalette([new Color(0, 0, 255), Color.Red]).Fit(segmentation);

        Assert.Equal(Paint.Solid(Color.Red), segmentation.Layers[0].Paint);
    }

    [Fact]
    public void EmptyPaletteDoesNotChangePaints()
    {
        var segmentation = new Segmentation(1, 1);
        segmentation.Layers.Add(Layer(new Color(20, 70, 120), 0));

        new FixedPalette([]).Fit(segmentation);

        Assert.Equal(Paint.Solid(new Color(20, 70, 120)), segmentation.Layers[0].Paint);
    }

    [Fact]
    public void FloCurveSimplificationCollapsesCollinearCubicRunsAndPinsEndpoints()
    {
        static PointF64 At(double t) => new(100 * t, 0);
        static PointF64[] Cubic(double from, double to) =>
        [
            At(from), At(from + (to - from) / 3), At(from + 2 * (to - from) / 3), At(to),
        ];
        var chain = Enumerable.Range(0, 10).Select(i => Cubic(i / 10.0, (i + 1) / 10.0)).ToArray();

        var simplified = new SimplifyCurves(1, Math.PI / 3).SimplifyOpen(chain);

        var curve = Assert.Single(simplified);
        Assert.Equal(new PointF64(0, 0), curve[0]);
        Assert.Equal(new PointF64(100, 0), curve[3]);
    }

    private static Layer Layer(Color color, int x)
    {
        var mask = new BinaryImage(1, 1);
        mask.SetPixel(0, 0, true);
        return new Layer(Paint.Solid(color), new RegionMask(mask, new PointI32(x, 0)));
    }
}
