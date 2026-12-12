using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class PipelineTests
{
    [Fact]
    public void BinaryPixelPipelineProducesSvgAndReportsStages()
    {
        var config = new Config
        {
            Clustering = Clustering.Binary,
            FilterSpeckle = 0,
            Mode = FitMode.Pixel,
            Optimize = 0,
        };
        var image = new ColorImage(1, 1);
        image.SetPixel(0, 0, Color.Black);
        var pipeline = config.Build();
        var progress = new List<Progress>();
        var svg = pipeline.Writer.Write(pipeline.RunWithProgress(image, new CancelToken(), progress.Add));

        Assert.Contains("width=\"1\" height=\"1\"", svg);
        Assert.Contains("<path d=\"M0,0L1,0L1,1L0,1Z\" fill=\"#000000\"/>", svg);
        Assert.Contains(new Progress(Phase.Segment, 1), progress);
        Assert.Contains(new Progress(Phase.Compose, 1), progress);
        Assert.Contains(new Progress(Phase.Optimize, 1), progress);
    }

    [Fact]
    public void FinishKeepsTheCachedSegmentationUnmodified()
    {
        var config = new Config { Clustering = Clustering.Binary, FilterSpeckle = 0, Mode = FitMode.Pixel };
        var image = new ColorImage(1, 1);
        image.SetPixel(0, 0, Color.Black);
        var pipeline = config.Build();
        var segmentation = pipeline.Segment(image);

        var first = pipeline.Finish(segmentation);
        var second = pipeline.Finish(segmentation);

        Assert.Single(first.Shapes);
        Assert.Single(second.Shapes);
        Assert.Single(segmentation.Layers);
    }

    [Fact]
    public void CancellationIsObservedBeforeSegmentationStarts()
    {
        var token = new CancelToken();
        token.Cancel();
        var pipeline = new Config { Clustering = Clustering.Binary, FilterSpeckle = 0, Mode = FitMode.Pixel }.Build();

        var error = Assert.Throws<VTracerException>(() => pipeline.RunWithProgress(new ColorImage(1, 1), token));

        Assert.Equal(ErrorKind.Cancelled, error.Kind);
    }

    [Fact]
    public void CancellationFromTheSegmentationProgressCallbackStopsTheRun()
    {
        var image = Checker(96, 96);
        var cancel = new CancelToken();
        var pipeline = new Config().Build();
        bool sawSegment = false;

        var error = Assert.Throws<VTracerException>(() => pipeline.RunWithProgress(image, cancel, update =>
        {
            if (update.Phase != Phase.Segment) return;
            sawSegment = true;
            cancel.Cancel();
        }));

        Assert.True(sawSegment);
        Assert.Equal(ErrorKind.Cancelled, error.Kind);
    }

    [Fact]
    public void ProgressCompletesWithinBoundsAndMatchesAPlainRun()
    {
        var image = Checker(64, 64);
        var pipeline = new Config().Build();
        var progress = new List<Progress>();

        var withProgress = pipeline.RunWithProgress(image, new CancelToken(), progress.Add);
        var plain = pipeline.Run(image);

        Assert.NotEmpty(progress);
        Assert.All(progress, update => Assert.InRange(update.Fraction, 0f, 1f));
        foreach (var phase in Enum.GetValues<Phase>())
        {
            var fractions = progress.Where(update => update.Phase == phase).Select(update => update.Fraction).ToArray();
            Assert.Equal(fractions.OrderBy(static value => value), fractions);
        }
        Assert.Equal(new Progress(Phase.Optimize, 1f), progress[^1]);
        Assert.Equal(pipeline.Writer.Write(plain), pipeline.Writer.Write(withProgress));
    }

    [Fact]
    public void DefaultConfigBuildsAndWritesSplineCurves()
    {
        var image = new ColorImage(8, 8);
        for (var y = 0; y < image.Height; y++)
            for (var x = 0; x < image.Width; x++) image.SetPixel(x, y, Color.Black);

        var svg = new Config { FilterSpeckle = 0 }.Build().ToSvg(image);

        Assert.Contains("<svg", svg);
        Assert.Contains("<path", svg);
        Assert.Contains('C', svg);
    }

    [Fact]
    public void HigherOptimizationLevelsNeverGrowTheSerializedOutput()
    {
        var image = new ColorImage(48, 48);
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
                image.SetPixel(x, y, (x / 4 + y / 4) % 2 == 0 ? Color.Black : Color.White);

        var sizes = new List<int>();
        foreach (byte level in new byte[] { 0, 1, 2 })
        {
            var config = new Config
            {
                Clustering = Clustering.Binary,
                FilterSpeckle = 0,
                Mode = FitMode.Pixel,
                Optimize = level,
            };
            var svg = config.Build().ToSvg(image);
            Assert.Contains("<svg", svg);
            Assert.Contains("<path", svg);
            sizes.Add(svg.Length);
        }

        Assert.True(sizes[1] <= sizes[0], $"optimization level 1 ({sizes[1]}) exceeded level 0 ({sizes[0]})");
        Assert.True(sizes[2] <= sizes[0], $"optimization level 2 ({sizes[2]}) exceeded level 0 ({sizes[0]})");
    }

    [Fact]
    public void PipelineUsesAnInjectedRegionCurveFitter()
    {
        var fitter = new FixedCurveFitter();
        var pipeline = new Pipeline(new BinaryFrontend(), [], FitMode.Pixel, default, [], [], new SvgWriter(),
            curveFitter: fitter);
        var segmentation = new Segmentation(1, 1);
        var mask = new BinaryImage(1, 1);
        mask.SetPixel(0, 0, true);
        segmentation.Layers.Add(new Layer(Paint.Solid(Color.Black), new RegionMask(mask, default)));

        var document = pipeline.Finish(segmentation);

        Assert.True(fitter.WasCalled);
        var move = Assert.IsType<PathCmd.MoveTo>(Assert.Single(document.Shapes).Path.SubPaths[0].Commands[0]);
        Assert.Equal(new PointF64(7, 8), move.Point);
    }

    [Fact]
    public void CutoutPipelineUsesInjectedOpenAndRingSegmentFitters()
    {
        var fitter = new RecordingSegmentFitter();
        var pipeline = new Pipeline(new BinaryFrontend(), [], FitMode.Pixel, default, [], [], new SvgWriter(),
            Hierarchical.Cutout, -1, mosaicSegmentFitter: fitter);

        pipeline.Finish(SinglePixelSegmentation(Color.Red));
        var split = new Segmentation(2, 1);
        split.Layers.Add(PlacedPixel(Color.Red, 0));
        split.Layers.Add(PlacedPixel(new Color(0, 0, 255), 1));
        pipeline.Finish(split);

        Assert.True(fitter.RingCalls > 0);
        Assert.True(fitter.OpenCalls > 0);
    }

    private static ColorImage Checker(int width, int height)
    {
        var image = new ColorImage(width, height);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                image.SetPixel(x, y, (x / 6 + y / 6) % 2 == 0 ? new Color(210, 60, 60) : new Color(60, 90, 200));
        return image;
    }

    private sealed class FixedCurveFitter : ICurveFitter
    {
        public bool WasCalled { get; private set; }

        public IReadOnlyList<SubPath> FitRegion(RegionMask mask)
        {
            WasCalled = true;
            var path = new SubPath();
            path.Commands.Add(new PathCmd.MoveTo(new PointF64(7, 8)));
            path.Commands.Add(new PathCmd.LineTo(new PointF64(9, 8)));
            path.Commands.Add(new PathCmd.LineTo(new PointF64(9, 10)));
            path.Commands.Add(new PathCmd.Close());
            return [path];
        }
    }

    private sealed class RecordingSegmentFitter : IMosaicSegmentFitter
    {
        public int OpenCalls { get; private set; }
        public int RingCalls { get; private set; }

        public FittedGeometry FitOpen(BoundarySegment segment)
        {
            OpenCalls++;
            return Geometry(segment);
        }

        public FittedGeometry FitRing(BoundarySegment segment)
        {
            RingCalls++;
            return Geometry(segment);
        }

        private static FittedGeometry Geometry(BoundarySegment segment) => new FittedGeometry.Polyline(
            segment.Points.Select(static point => new PointF64(point.X, point.Y)).ToArray());
    }

    private static Segmentation SinglePixelSegmentation(Color color)
    {
        var segmentation = new Segmentation(1, 1);
        segmentation.Layers.Add(PlacedPixel(color, 0));
        return segmentation;
    }

    private static Layer PlacedPixel(Color color, int x)
    {
        var mask = new BinaryImage(1, 1);
        mask.SetPixel(0, 0, true);
        return new Layer(Paint.Solid(color), new RegionMask(mask, new PointI32(x, 0)));
    }
}
