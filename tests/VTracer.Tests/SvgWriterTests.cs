using VisionCortex;
using Xunit;

namespace VTracer.Tests;

public sealed class SvgWriterTests
{
    [Fact]
    public void WritesDocumentMetadataAndCompactClosedPath()
    {
        var doc = new VectorDoc(10, 10);
        var path = new MultiPath();
        var outline = new SubPath();
        outline.Commands.Add(new PathCmd.MoveTo(new(0, 0)));
        outline.Commands.Add(new PathCmd.LineTo(new(10, 0)));
        outline.Commands.Add(new PathCmd.LineTo(new(10, 10)));
        outline.Commands.Add(new PathCmd.Close());
        path.Add(outline);
        doc.Shapes.Add(new Shape(Paint.Solid(Color.Black), path));

        var svg = new SvgWriter().Write(doc);

        Assert.Contains("<svg version=\"1.1\"", svg);
        Assert.Contains("<path d=\"M0,0H10V10Z\" fill=\"#000000\"/>", svg);
        Assert.EndsWith("</svg>\n", svg);
    }

    [Fact]
    public void GroupsAdjacentShapesWithTheSameColorOnlyWhenShorthandsAreEnabled()
    {
        var doc = new VectorDoc(4, 2);
        doc.Shapes.Add(Rectangle(0, 0, 1, 1, Color.Black));
        doc.Shapes.Add(Rectangle(1, 0, 2, 1, Color.Black));

        var compact = new SvgWriter().Write(doc);
        var plain = new SvgWriter { Shorthands = false }.Write(doc);

        Assert.Contains("<g fill=\"#000000\">", compact);
        Assert.Equal(2, compact.Split("<path ").Length - 1);
        Assert.Equal(0, plain.Split("<g ").Length - 1);
        Assert.Equal(2, plain.Split("fill=\"#000000\"").Length - 1);
    }

    [Fact]
    public void NumberFormattingUsesInvariantCultureAndTrimsZeros()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
            var doc = new VectorDoc(1, 1);
            var path = new MultiPath();
            var subPath = new SubPath();
            subPath.Commands.Add(new PathCmd.MoveTo(new(0.5, -0.5)));
            subPath.Commands.Add(new PathCmd.LineTo(new(1.5, -0.5)));
            path.Add(subPath);
            doc.Shapes.Add(new Shape(Paint.Solid(Color.Black), path));

            Assert.Contains("d=\"M.5-.5h1\"", new SvgWriter().Write(doc));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = previous; }
    }

    [Fact]
    public void AbsoluteModeUsesOnlyAbsolutePathCommands()
    {
        var doc = RectangleDocument();

        var svg = new SvgWriter { Relative = false, Shorthands = false }.Write(doc);

        Assert.Contains("d=\"M0,0L10,0L10,10L0,10Z\"", svg);
        Assert.DoesNotContain("d=\"M0,0l", svg);
    }

    [Fact]
    public void RelativeMovesAfterCloseUseThePreviousSubpathOrigin()
    {
        var outer = new SubPath();
        outer.Commands.Add(new PathCmd.MoveTo(new(40, 40)));
        outer.Commands.Add(new PathCmd.LineTo(new(100, 40)));
        outer.Commands.Add(new PathCmd.LineTo(new(100, 100)));
        outer.Commands.Add(new PathCmd.LineTo(new(40, 100)));
        outer.Commands.Add(new PathCmd.Close());
        var hole = new SubPath();
        hole.Commands.Add(new PathCmd.MoveTo(new(41, 41)));
        hole.Commands.Add(new PathCmd.LineTo(new(51, 41)));
        hole.Commands.Add(new PathCmd.LineTo(new(51, 51)));
        hole.Commands.Add(new PathCmd.LineTo(new(41, 51)));
        hole.Commands.Add(new PathCmd.Close());
        var path = new MultiPath();
        path.Add(outer);
        path.Add(hole);
        var doc = new VectorDoc(100, 100);
        doc.Shapes.Add(new Shape(Paint.Solid(Color.Black), path));

        var absolute = new SvgWriter { Relative = false, Shorthands = false }.Write(doc);
        var relative = new SvgWriter { Relative = true, Shorthands = false }.Write(doc);

        Assert.Contains("d=\"M40,40L100,40L100,100L40,100ZM41,41L51,41L51,51L41,51Z\"", absolute);
        Assert.True(relative.Contains("d=\"M40,40l60,0l0,60l-60,0Zm1,1l10,0l0,10L41,51Z\"", StringComparison.Ordinal), relative);
    }

    private static Shape Rectangle(double left, double top, double right, double bottom, Color color)
    {
        var subPath = new SubPath();
        subPath.Commands.Add(new PathCmd.MoveTo(new(left, top)));
        subPath.Commands.Add(new PathCmd.LineTo(new(right, top)));
        subPath.Commands.Add(new PathCmd.LineTo(new(right, bottom)));
        subPath.Commands.Add(new PathCmd.LineTo(new(left, bottom)));
        subPath.Commands.Add(new PathCmd.Close());
        var path = new MultiPath();
        path.Add(subPath);
        return new Shape(Paint.Solid(color), path);
    }

    private static VectorDoc RectangleDocument()
    {
        var doc = new VectorDoc(10, 10);
        doc.Shapes.Add(Rectangle(0, 0, 10, 10, Color.Black));
        return doc;
    }
}
