using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class ExtensibilityTests
{
    [Fact]
    public void HandBuiltPipelineRunsCustomFrontendColorFitterAndCurvePass()
    {
        var frontend = new OnePixelFrontend();
        var recolor = new RecolorToBlue();
        var curvePass = new RecordingCurvePass();
        var pipeline = new Pipeline(
            frontend,
            [recolor],
            FitMode.Pixel,
            FitParams.FromDegrees(60, 4, 10, 45),
            [curvePass],
            [],
            new SvgWriter { Shorthands = false });
        var image = new ColorImage(1, 1);
        image.SetPixel(0, 0, Color.White);

        var document = pipeline.Run(image);

        Assert.Equal(1, frontend.SegmentCalls);
        Assert.Equal(1, recolor.Calls);
        Assert.Equal(1, curvePass.Calls);
        Assert.Single(document.Shapes);
        Assert.Equal(new Color(0, 0, 255), document.Shapes[0].Paint.Color);
        Assert.Contains("<path d=", pipeline.Writer.Write(document));
    }

    private sealed class OnePixelFrontend : IFrontend
    {
        public int SegmentCalls { get; private set; }

        public Segmentation Segment(ColorImage image)
        {
            SegmentCalls++;
            var mask = new BinaryImage(1, 1);
            mask.SetPixel(0, 0, true);
            var result = new Segmentation(1, 1);
            result.Layers.Add(new Layer(Paint.Solid(Color.Black), new RegionMask(mask, new PointI32(0, 0))));
            return result;
        }

        public Segmentation SegmentWithProgress(ColorImage image, PipelineContext context)
        {
            context.Check();
            var result = Segment(image);
            context.Report(Phase.Segment, 1f);
            return result;
        }
    }

    private sealed class RecolorToBlue : IColorFitter
    {
        public int Calls { get; private set; }

        public void Fit(Segmentation segmentation)
        {
            Calls++;
            foreach (var layer in segmentation.Layers) layer.Paint = Paint.Solid(new Color(0, 0, 255));
        }
    }

    private sealed class RecordingCurvePass : ICurvePass
    {
        public int Calls { get; private set; }

        public void Apply(VectorDoc document) => Calls++;
    }
}
