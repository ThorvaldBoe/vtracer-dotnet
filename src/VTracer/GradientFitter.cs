using VisionCortex;

namespace VTracer;

// Fits simple opaque full-canvas ramps. Complex images fall back to the normal pipeline.
internal static partial class GradientFitter
{
    private const double MaximumMeanError = 5;
    private const int StripCount = 16;

    private sealed class Regression
    {
        private double _n, _t, _tt;
        private readonly double[] _y = new double[3], _ty = new double[3], _yy = new double[3];
        public void Add(double t, Color color)
        {
            _n++; _t += t; _tt += t * t;
            AddChannel(0, color.R); AddChannel(1, color.G); AddChannel(2, color.B);
            void AddChannel(int i, double y) { _y[i] += y; _ty[i] += t * y; _yy[i] += y * y; }
        }
        public (Color Start, Color End, double Error) Solve()
        {
            var start = new byte[3]; var end = new byte[3];
            double error = 0, denominator = _n * _tt - _t * _t;
            for (int i = 0; i < 3; i++)
            {
                double slope = denominator > 1e-9 ? (_n * _ty[i] - _t * _y[i]) / denominator : 0;
                double intercept = (_y[i] - slope * _t) / _n;
                start[i] = Quantize(intercept); end[i] = Quantize(intercept + slope);
                double a = start[i], b = end[i] - a;
                error += _yy[i] - 2 * a * _y[i] - 2 * b * _ty[i] +
                    a * a * _n + 2 * a * b * _t + b * b * _tt;
            }
            return (new Color(start[0], start[1], start[2]), new Color(end[0], end[1], end[2]), Math.Max(0, error));
        }
    }

    private static byte Quantize(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);

    public static VectorDoc? TryFit(ColorImage image, PipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(image);
        int width = image.Width, height = image.Height;
        if (width < 2 || height < 2) return null;
        int count = checked(width * height);
        var pixels = new Color[count];
        int minR = 255, minG = 255, minB = 255, maxR = 0, maxG = 0, maxB = 0;
        for (int p = 0; p < count; p++)
        {
            if ((p & 4095) == 0) context.Check();
            var c = image.GetPixelAt(p);
            if (c.A != 255) return null;
            pixels[p] = c;
            minR = Math.Min(minR, c.R); minG = Math.Min(minG, c.G); minB = Math.Min(minB, c.B);
            maxR = Math.Max(maxR, c.R); maxG = Math.Max(maxG, c.G); maxB = Math.Max(maxB, c.B);
        }
        if (Math.Max(maxR - minR, Math.Max(maxG - minG, maxB - minB)) < 24) return null;

        var horizontal = LinearStrips(pixels, width, height, horizontal: true);
        var vertical = LinearStrips(pixels, width, height, horizontal: false);
        var best = horizontal.Error <= vertical.Error ? horizontal : vertical;
        if (best.Error <= 2) return best.Document;

        var radial = Radial(pixels, width, height, context);
        if (radial.Error < best.Error) best = radial;
        return best.Error <= MaximumMeanError ? best.Document : null;
    }

    private static (VectorDoc Document, double Error) LinearStrips(Color[] pixels, int width, int height, bool horizontal)
    {
        int across = horizontal ? height : width, along = horizontal ? width : height;
        int strips = Math.Min(StripCount, across);
        var doc = new VectorDoc((uint)width, (uint)height);
        double error = 0;
        for (int strip = 0; strip < strips; strip++)
        {
            int lo = strip * across / strips, hi = (strip + 1) * across / strips;
            var regression = new Regression();
            for (int cross = lo; cross < hi; cross++) for (int pos = 0; pos < along; pos++)
            {
                int p = horizontal ? cross * width + pos : pos * width + cross;
                regression.Add((pos + 0.5) / along, pixels[p]);
            }
            var (start, end, _) = regression.Solve();
            for (int cross = lo; cross < hi; cross++) for (int pos = 0; pos < along; pos++)
            {
                int p = horizontal ? cross * width + pos : pos * width + cross;
                error += Difference(pixels[p], start, end, (pos + 0.5) / along);
            }
            var gradient = new LinearGradientPaint(new(0, 0), horizontal ? new(width, 0) : new(0, height), start, end);
            doc.Shapes.Add(Rectangle(horizontal ? 0 : lo, horizontal ? lo : 0,
                horizontal ? width : hi, horizontal ? hi : height, gradient));
        }
        return (doc, error / (width * height));
    }

    private static (VectorDoc Document, double Error) Radial(Color[] pixels, int width, int height, PipelineContext context)
    {
        int stride = Math.Max(1, (int)Math.Ceiling(Math.Sqrt((double)width * height / 4096)));
        var samples = new List<(double X, double Y, Color Color)>();
        for (int y = 0; y < height; y += stride) for (int x = 0; x < width; x += stride)
            samples.Add((x + 0.5, y + 0.5, pixels[y * width + x]));
        double bestScore = double.PositiveInfinity, bestX = 0, bestY = 0, bestRadius = 0;
        for (int iy = 2; iy <= 6; iy++) for (int ix = 2; ix <= 6; ix++)
        {
            context.Check();
            double cx = width * ix / 8.0, cy = height * iy / 8.0;
            var distances = samples.Select(s => Math.Sqrt((s.X - cx) * (s.X - cx) + (s.Y - cy) * (s.Y - cy))).ToArray();
            for (int step = 12; step <= 42; step++)
            {
                double radius = Math.Max(width, height) * step / 40.0;
                var regression = new Regression();
                for (int i = 0; i < samples.Count; i++) regression.Add(Math.Min(1, distances[i] / radius), samples[i].Color);
                double score = regression.Solve().Error;
                if (score < bestScore) { bestScore = score; bestX = cx; bestY = cy; bestRadius = radius; }
            }
        }
        double T(double x, double y) => Math.Min(1, Math.Sqrt((x - bestX) * (x - bestX) + (y - bestY) * (y - bestY)) / bestRadius);
        var final = new Regression();
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            final.Add(T(x + 0.5, y + 0.5), pixels[y * width + x]);
        var (start, end, _) = final.Solve();
        double error = 0;
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            error += Difference(pixels[y * width + x], start, end, T(x + 0.5, y + 0.5));
        var doc = new VectorDoc((uint)width, (uint)height);
        doc.Shapes.Add(Rectangle(0, 0, width, height, new RadialGradientPaint(new(bestX, bestY), bestRadius, start, end)));
        return (doc, error / (width * height));
    }

    private static double Difference(Color source, Color start, Color end, double t) =>
        (Math.Abs(source.R - (start.R + t * (end.R - start.R))) +
         Math.Abs(source.G - (start.G + t * (end.G - start.G))) +
         Math.Abs(source.B - (start.B + t * (end.B - start.B)))) / 3;

    private static Shape Rectangle(int left, int top, int right, int bottom, GradientPaint gradient)
    {
        var sub = new SubPath();
        sub.Commands.Add(new PathCmd.MoveTo(new(left, top)));
        sub.Commands.Add(new PathCmd.LineTo(new(right, top)));
        sub.Commands.Add(new PathCmd.LineTo(new(right, bottom)));
        sub.Commands.Add(new PathCmd.LineTo(new(left, bottom)));
        sub.Commands.Add(new PathCmd.Close());
        var path = new MultiPath(); path.Add(sub);
        return new Shape(Paint.Solid(gradient.StartColor), path) { Gradient = gradient };
    }
}
