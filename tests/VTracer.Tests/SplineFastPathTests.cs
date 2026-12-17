using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class SplineFastPathTests
{
    [Fact]
    public void ConnectedMasksMatchDependencySplineOutput()
    {
        var random = new Random(8517);
        var parameters = FitParams.FromDegrees(60, 4, 10, 45);
        var fitter = new VisionCortexCurveFitter(FitMode.Spline, parameters);
        for (int iteration = 0; iteration < 100; iteration++)
        {
            const int width = 40, height = 32;
            var image = new BinaryImage(width, height);
            for (int y = 0; y < height; y++)
            {
                int left = y == 0 ? 0 : random.Next(0, 12);
                int right = y == height - 1 ? width : width - random.Next(0, 12);
                for (int x = 0; x < width; x++)
                {
                    bool inside = x >= left && x < right;
                    if (iteration % 3 == 0 && x > 14 && x < width - 14 && y > 5 && y < height - 5 && random.Next(12) == 0)
                        inside = false;
                    image.SetPixel(x, y, inside);
                }
            }
            if (image.ToClusters(false).Count != 1) continue;
            var offset = new PointI32(3, 7);
            var actual = fitter.FitRegion(new RegionMask(image, offset));
            var expected = Cluster.ImageToCompoundPath(offset, image, PathSimplifyMode.Spline,
                parameters.CornerThresholdRadians, parameters.LengthThreshold, parameters.MaxIterations,
                parameters.SpliceThresholdRadians);
            var splines = expected.Paths.OfType<CompoundPathElement.SplinePath>().Select(p => p.Value).ToArray();
            Assert.Equal(splines.Length, actual.Count);
            for (int i = 0; i < splines.Length; i++)
            {
                var points = splines[i].Points;
                Assert.Equal(points[0], Assert.IsType<PathCmd.MoveTo>(actual[i].Commands[0]).Point);
                for (int j = 1, command = 1; j + 2 < points.Count; j += 3, command++)
                {
                    var cubic = Assert.IsType<PathCmd.CubicTo>(actual[i].Commands[command]);
                    Assert.Equal(points[j], cubic.Control1);
                    Assert.Equal(points[j + 1], cubic.Control2);
                    Assert.Equal(points[j + 2], cubic.End);
                }
            }
        }
    }
}
