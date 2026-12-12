using System.Globalization;
using System.Text;
using VisionCortex;

namespace VTracer;

/// <summary>Writes VectorDoc as SVG using VTracer's compact path encoding rules.</summary>
public sealed class SvgWriter
{
    public bool Relative { get; init; } = true;
    public bool Shorthands { get; init; } = true;
    public uint? Precision { get; init; } = 2;

    public string Write(VectorDoc doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var output = new StringBuilder();
        output.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        output.Append("<!-- Generator: visioncortex VTracer 1.0.0 -->\n");
        output.Append(CultureInfo.InvariantCulture, $"<svg version=\"1.1\" xmlns=\"http://www.w3.org/2000/svg\" width=\"{doc.Width}\" height=\"{doc.Height}\">\n");

        if (Shorthands)
        {
            for (var i = 0; i < doc.Shapes.Count;)
            {
                var fill = Fill(doc.Shapes[i]);
                var end = i + 1;
                while (end < doc.Shapes.Count && Fill(doc.Shapes[end]) == fill) end++;
                if (end - i > 1)
                {
                    output.Append("<g fill=\"").Append(fill).Append("\">\n");
                    for (var j = i; j < end; j++) WritePath(output, doc.Shapes[j], false);
                    output.Append("</g>\n");
                }
                else WritePath(output, doc.Shapes[i], true);
                i = end;
            }
        }
        else
        {
            foreach (var shape in doc.Shapes) WritePath(output, shape, true);
        }

        return output.Append("</svg>\n").ToString();
    }

    private void WritePath(StringBuilder output, Shape shape, bool includeFill)
    {
        var data = Encode(shape.Path);
        if (data.Length == 0) return;
        output.Append("<path d=\"").Append(data).Append('"');
        if (includeFill) output.Append(" fill=\"").Append(Fill(shape)).Append('"');
        output.Append("/>\n");
    }

    private static string Fill(Shape shape) => shape.Paint.Color.ToHexString();

    private string Encode(MultiPath path)
    {
        var emitter = new Emitter(Relative, Shorthands, Precision);
        foreach (var subPath in path.SubPaths)
            foreach (var command in subPath.Commands)
                switch (command)
                {
                    case PathCmd.MoveTo move: emitter.MoveTo(move.Point); break;
                    case PathCmd.LineTo line: emitter.LineTo(line.Point); break;
                    case PathCmd.CubicTo cubic: emitter.CubicTo(cubic.Control1, cubic.Control2, cubic.End); break;
                    case PathCmd.Close: emitter.Close(); break;
                }
        return emitter.ToString();
    }

    private sealed class Emitter(bool relative, bool shorthands, uint? precision)
    {
        private readonly StringBuilder _output = new();
        private PointF64 _current;
        private PointF64 _subPathStart;
        private PointF64? _previousCubicControl2;
        private bool _started;

        public override string ToString() => _output.ToString();
        public void Close()
        {
            _output.Append('Z');
            _current = _subPathStart;
            _previousCubicControl2 = null;
        }

        public void MoveTo(PointF64 point)
        {
            var absolute = "M" + Coord(point);
            if (!_started) _output.Append(absolute);
            else _output.Append(relative ? Shorter(absolute, "m" + CoordDelta(point)) : absolute);
            _started = true;
            _current = _subPathStart = point;
            _previousCubicControl2 = null;
        }

        public void LineTo(PointF64 point)
        {
            var candidates = new List<string>();
            if (shorthands)
            {
                if (point.Y == _current.Y)
                {
                    candidates.Add("H" + Num(point.X));
                    if (relative) candidates.Add("h" + Num(point.X - _current.X));
                }
                if (point.X == _current.X)
                {
                    candidates.Add("V" + Num(point.Y));
                    if (relative) candidates.Add("v" + Num(point.Y - _current.Y));
                }
            }
            candidates.Add("L" + Coord(point));
            if (relative) candidates.Add("l" + CoordDelta(point));
            _output.Append(Shortest(candidates));
            _current = point;
            _previousCubicControl2 = null;
        }

        public void CubicTo(PointF64 c1, PointF64 c2, PointF64 end)
        {
            var candidates = new List<string>();
            if (shorthands && _previousCubicControl2 is { } previous)
            {
                var reflection = new PointF64(2 * _current.X - previous.X, 2 * _current.Y - previous.Y);
                if (Math.Abs(reflection.X - c1.X) < 1e-6 && Math.Abs(reflection.Y - c1.Y) < 1e-6)
                {
                    candidates.Add("S" + CoordList(c2, end));
                    if (relative) candidates.Add("s" + DeltaList(c2, end));
                }
            }
            candidates.Add("C" + CoordList(c1, c2, end));
            if (relative) candidates.Add("c" + DeltaList(c1, c2, end));
            _output.Append(Shortest(candidates));
            _current = end;
            _previousCubicControl2 = c2;
        }

        private string Num(double value)
        {
            if (precision is { } p)
            {
                var factor = Math.Pow(10, p);
                value = Math.Round(value * factor, MidpointRounding.AwayFromZero) / factor;
            }
            if (value == 0) return "0";
            var format = precision is { } digits ? "F" + digits.ToString(CultureInfo.InvariantCulture) : "G";
            var text = value.ToString(format, CultureInfo.InvariantCulture);
            if (text.Contains('.')) text = text.TrimEnd('0').TrimEnd('.');
            if (text.StartsWith("0.", StringComparison.Ordinal)) text = text[1..];
            else if (text.StartsWith("-0.", StringComparison.Ordinal)) text = "-" + text[2..];
            return text;
        }

        private string Coord(PointF64 p) => Join(Num(p.X), Num(p.Y));
        private string CoordDelta(PointF64 p) => Join(Num(p.X - _current.X), Num(p.Y - _current.Y));
        private string CoordList(params PointF64[] points) => Join(points.SelectMany(static p => new[] { p.X, p.Y }).Select(Num).ToArray());
        private string DeltaList(params PointF64[] points) => Join(points.SelectMany(p => new[] { p.X - _current.X, p.Y - _current.Y }).Select(Num).ToArray());
        private static string Join(params string[] numbers) => string.Concat(numbers.Select((n, i) => (i > 0 && !n.StartsWith("-", StringComparison.Ordinal) ? "," : "") + n));
        private static string Shorter(string a, string b) => b.Length < a.Length ? b : a;
        private static string Shortest(IEnumerable<string> values) => values.OrderBy(static value => value.Length).FirstOrDefault() ?? "";
    }
}
