using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class SessionTests
{
    [Fact]
    public void RenderingReuseSkipsSegmentationWhenOnlyFitOptionsChange()
    {
        var image = new ColorImage(4, 4);
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++) image.SetPixel(x, y, Color.Black);
        var session = new Session(image);
        var config = new Config { Clustering = Clustering.Binary, FilterSpeckle = 0 };
        var first = new List<Progress>();
        var second = new List<Progress>();

        var firstDoc = session.RenderWithProgress(config, new CancelToken(), first.Add);
        config.Mode = FitMode.Polygon;
        var secondDoc = session.RenderWithProgress(config, new CancelToken(), second.Add);

        Assert.NotEmpty(firstDoc.Shapes);
        Assert.NotEmpty(secondDoc.Shapes);
        Assert.Contains(first, update => update.Phase == Phase.Segment);
        Assert.DoesNotContain(second, update => update.Phase == Phase.Segment);
    }

    [Fact]
    public void InvalidateForcesResegmentation()
    {
        var image = new ColorImage(2, 2);
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++) image.SetPixel(x, y, Color.Black);
        var session = new Session(image);
        var config = new Config { Clustering = Clustering.Binary, FilterSpeckle = 0 };
        session.Render(config);
        session.Invalidate();
        var updates = new List<Progress>();

        session.RenderWithProgress(config, new CancelToken(), updates.Add);

        Assert.Contains(updates, update => update.Phase == Phase.Segment);
    }
}
