using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class OptimizerTests
{
    [Fact]
    public void QuantizePassRoundsAllPathCoordinatesAwayFromZero()
    {
        var document = Document(
            new PathCmd.MoveTo(new(1.25, -1.25)),
            new PathCmd.CubicTo(new(2.16, 3.44), new(4.55, 5.65), new(6.04, 7.96)));

        new QuantizePass(1).Run(document);

        var commands = document.Shapes[0].Path.SubPaths[0].Commands;
        Assert.Equal(new PathCmd.MoveTo(new(1.3, -1.3)), commands[0]);
        Assert.Equal(new PathCmd.CubicTo(new(2.2, 3.4), new(4.6, 5.7), new(6.0, 8.0)), commands[1]);
    }

    [Fact]
    public void CleanupPassDropsDuplicateAndCollinearPointsAndEmptyShapes()
    {
        var document = Document(
            new PathCmd.MoveTo(new(0, 0)),
            new PathCmd.LineTo(new(1, 0)),
            new PathCmd.LineTo(new(2, 0)),
            new PathCmd.LineTo(new(2, 0)),
            new PathCmd.LineTo(new(2, 3)),
            new PathCmd.Close());
        var emptyPath = new MultiPath();
        document.Shapes.Add(new Shape(Paint.Solid(Color.White), emptyPath));

        new CleanupPass().Run(document);

        Assert.Single(document.Shapes);
        Assert.Equal(new PathCmd.LineTo(new(2, 0)), document.Shapes[0].Path.SubPaths[0].Commands[1]);
        Assert.Equal(new PathCmd.LineTo(new(2, 3)), document.Shapes[0].Path.SubPaths[0].Commands[2]);
        Assert.Equal(4, document.Shapes[0].Path.SubPaths[0].Commands.Count);
    }

    private static VectorDoc Document(params PathCmd[] commands)
    {
        var subPath = new SubPath();
        foreach (var command in commands) subPath.Commands.Add(command);
        var path = new MultiPath();
        path.Add(subPath);
        var doc = new VectorDoc(10, 10);
        doc.Shapes.Add(new Shape(Paint.Solid(Color.Black), path));
        return doc;
    }
}
