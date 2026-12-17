using VisionCortex;

namespace VTracer;

internal static partial class GradientFitter
{
    private const int RegionEdgeThreshold = 12;
    private const int MaximumRegions = 64;

    // Separate hard color edges and transparent boundaries before fitting. Any region
    // that cannot be represented faithfully causes the entire image to use normal tracing.
    public static VectorDoc? TryFitRegions(ColorImage image, PipelineContext context, bool preserveAlpha)
    {
        int width = image.Width, height = image.Height;
        if (width < 2 || height < 2 || (long)width * height > 4_000_000) return null;
        int count = checked(width * height);
        var pixels = new Color[count];
        var labels = new int[count];
        Array.Fill(labels, -1);
        for (int p = 0; p < count; p++)
        {
            if ((p & 4095) == 0) context.Check();
            pixels[p] = image.GetPixelAt(p);
            if (!preserveAlpha && pixels[p].A is > 0 and < 255) return null;
            if (pixels[p].A == 0) labels[p] = -2;
        }

        var queue = new int[count];
        var regions = new List<List<int>>();
        for (int seed = 0; seed < count; seed++)
        {
            if (labels[seed] != -1) continue;
            if (regions.Count == MaximumRegions) return null;
            int id = regions.Count, head = 0, tail = 0;
            var region = new List<int>();
            regions.Add(region);
            labels[seed] = id;
            queue[tail++] = seed;
            while (head < tail)
            {
                if ((head & 4095) == 0) context.Check();
                int p = queue[head++], x = p % width, y = p / width;
                region.Add(p);
                if (x > 0) Visit(p - 1);
                if (x + 1 < width) Visit(p + 1);
                if (y > 0) Visit(p - width);
                if (y + 1 < height) Visit(p + width);
                void Visit(int next)
                {
                    if (labels[next] != -1 || pixels[p].A != pixels[next].A ||
                        ChannelDistance(pixels[p], pixels[next]) > RegionEdgeThreshold) return;
                    labels[next] = id;
                    queue[tail++] = next;
                }
            }
        }

        var paints = new (Color Solid, GradientPaint? Gradient)[regions.Count];
        bool hasGradient = false;
        for (int id = 0; id < regions.Count; id++)
        {
            context.Check();
            var region = regions[id];
            var mean = new Regression();
            foreach (int p in region) mean.Add(0, pixels[p]);
            var (solid, _, _) = mean.Solve();
            if (Accept(region, pixels, _ => 0, solid, solid))
            {
                paints[id] = (solid, null);
                continue;
            }
            if (region.Count < 64) return null;
            var gradient = RegionalLinear(region, pixels, width);
            if (gradient is null) gradient = RegionalRadial(region, pixels, width, context);
            if (gradient is null) return null;
            paints[id] = (gradient.StartColor, gradient);
            hasGradient = true;
        }
        if (!hasGradient) return null;

        var doc = new VectorDoc((uint)width, (uint)height);
        var fitter = new VisionCortexCurveFitter(FitMode.Pixel, default);
        for (int id = 0; id < regions.Count; id++)
        {
            context.Check();
            var region = regions[id];
            int left = width, top = height, right = -1, bottom = -1;
            foreach (int p in region)
            {
                int x = p % width, y = p / width;
                left = Math.Min(left, x); right = Math.Max(right, x);
                top = Math.Min(top, y); bottom = Math.Max(bottom, y);
            }
            var mask = new BinaryImage(right - left + 1, bottom - top + 1);
            foreach (int p in region) mask.SetPixel(p % width - left, p / width - top, true);
            var path = new MultiPath();
            foreach (var sub in fitter.FitRegion(new RegionMask(mask, new PointI32(left, top)))) path.Add(sub);
            var color = paints[id].Solid;
            byte alpha = pixels[region[0]].A;
            if (!path.IsEmpty) doc.Shapes.Add(new Shape(Paint.Solid(new Color(color.R, color.G, color.B, alpha)), path)
                { Gradient = paints[id].Gradient });
        }
        return doc;
    }

    private static int ChannelDistance(Color a, Color b) =>
        Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));

    private static bool Accept(List<int> region, Color[] pixels, Func<int, double> position, Color start, Color end)
    {
        double error = 0;
        int outliers = 0;
        foreach (int p in region)
        {
            double t = position(p);
            var c = pixels[p];
            double r = Math.Abs(c.R - (start.R + t * (end.R - start.R)));
            double g = Math.Abs(c.G - (start.G + t * (end.G - start.G)));
            double b = Math.Abs(c.B - (start.B + t * (end.B - start.B)));
            error += (r + g + b) / 3;
            double maximum = Math.Max(r, Math.Max(g, b));
            if (maximum > 48) return false;
            if (maximum > 20) outliers++;
        }
        return error / region.Count <= MaximumMeanError && outliers <= region.Count / 200;
    }

    private static GradientPaint? RegionalLinear(List<int> region, Color[] pixels, int width)
    {
        double n = region.Count, sx = 0, sy = 0, xx = 0, xy = 0, yy = 0;
        var sc = new double[3]; var xc = new double[3]; var yc = new double[3];
        foreach (int p in region)
        {
            double x = p % width + .5, y = p / width + .5;
            sx += x; sy += y; xx += x * x; xy += x * y; yy += y * y;
            var c = pixels[p];
            Add(0, c.R); Add(1, c.G); Add(2, c.B);
            void Add(int i, double v) { sc[i] += v; xc[i] += x * v; yc[i] += y * v; }
        }
        xx -= sx * sx / n; xy -= sx * sy / n; yy -= sy * sy / n;
        double det = xx * yy - xy * xy;
        if (det < 1e-8) return null;
        double aa = 0, ab = 0, bb = 0;
        for (int i = 0; i < 3; i++)
        {
            double u = xc[i] - sx * sc[i] / n, v = yc[i] - sy * sc[i] / n;
            double dx = (yy * u - xy * v) / det, dy = (xx * v - xy * u) / det;
            aa += dx * dx; ab += dx * dy; bb += dy * dy;
        }
        if (aa + bb < 1e-8) return null;
        double angle = .5 * Math.Atan2(2 * ab, aa - bb);
        double ux = Math.Cos(angle), uy = Math.Sin(angle);
        double Project(int p) => (p % width + .5) * ux + (p / width + .5) * uy;
        double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
        foreach (int p in region) { double v = Project(p); lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
        if (hi - lo < 1e-6) return null;
        double T(int p) => (Project(p) - lo) / (hi - lo);
        var regression = new Regression();
        foreach (int p in region) regression.Add(T(p), pixels[p]);
        var (start, end, _) = regression.Solve();
        if (!Accept(region, pixels, T, start, end)) return null;
        return new LinearGradientPaint(new(ux * lo, uy * lo), new(ux * hi, uy * hi), start, end);
    }

    private static GradientPaint? RegionalRadial(List<int> region, Color[] pixels, int width, PipelineContext context)
    {
        int left = width, top = int.MaxValue, right = 0, bottom = 0;
        foreach (int p in region)
        {
            int x = p % width, y = p / width;
            left = Math.Min(left, x); right = Math.Max(right, x);
            top = Math.Min(top, y); bottom = Math.Max(bottom, y);
        }
        double w = right - left + 1, h = bottom - top + 1;
        int stride = Math.Max(1, region.Count / 1024);
        double best = double.PositiveInfinity, cx = 0, cy = 0, radius = 0;
        for (int iy = 1; iy <= 7; iy++) for (int ix = 1; ix <= 7; ix++)
        {
            context.Check();
            double x = left + w * ix / 8, y = top + h * iy / 8;
            var distances = new List<(double Distance, Color Color)>();
            for (int i = 0; i < region.Count; i += stride)
            {
                int p = region[i];
                distances.Add((Math.Sqrt(Math.Pow(p % width + .5 - x, 2) +
                    Math.Pow(p / width + .5 - y, 2)), pixels[p]));
            }
            for (int step = 12; step <= 42; step += 2)
            {
                double r = Math.Max(w, h) * step / 40;
                var regression = new Regression();
                foreach (var sample in distances) regression.Add(Math.Min(1, sample.Distance / r), sample.Color);
                double error = regression.Solve().Error;
                if (error < best) { best = error; cx = x; cy = y; radius = r; }
            }
        }
        double T(int p) => Math.Min(1, Math.Sqrt(Math.Pow(p % width + .5 - cx, 2) +
            Math.Pow(p / width + .5 - cy, 2)) / radius);
        var final = new Regression();
        foreach (int p in region) final.Add(T(p), pixels[p]);
        var (start, end, _) = final.Solve();
        return Accept(region, pixels, T, start, end) ? new RadialGradientPaint(new(cx, cy), radius, start, end) : null;
    }
}
