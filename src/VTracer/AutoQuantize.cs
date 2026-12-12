using VisionCortex;

namespace VTracer;

/// <summary>Selects interior fills first, then pooled thin-mark inks, without inventing colors.</summary>
public sealed class AutoQuantize(ulong maxColors) : IColorFitter
{
    private const double Same = 0.05;
    private const double MarkContrast = 0.03;
    private const double InkSnap = 0.15;
    private const double InkSupport = 0.01;
    private const int VoteDivisor = 20_000;
    private const int MinPixels = 4;
    private const double BlendError = 3 * 32 * 32;
    private const int Side = 32;

    public ulong MaxColors { get; } = maxColors;

    public IReadOnlyList<Color> Palette(Segmentation segmentation)
    {
        ArgumentNullException.ThrowIfNull(segmentation);
        if (MaxColors == 0 || segmentation.Width == 0 || segmentation.Height == 0) return [];
        var canvas = new Canvas(segmentation);
        var (visible, interior) = canvas.Votes();
        int total = visible.Values.Sum();
        var palette = Fills(interior, visible, (int)Math.Min(MaxColors, int.MaxValue));
        var peaks = HistogramPeaks(visible);
        return canvas.AddInks(palette, peaks, total, (int)Math.Min(MaxColors, int.MaxValue))
            .Select(static color => color.ToColor()).ToArray();
    }

    public void Fit(Segmentation segmentation)
    {
        ArgumentNullException.ThrowIfNull(segmentation);
        var palette = Palette(segmentation);
        if (palette.Count > 0) new FixedPalette(palette).Fit(segmentation);
    }

    private readonly record struct Swatch(byte R, byte G, byte B) : IComparable<Swatch>
    {
        public byte this[int channel] => channel switch { 0 => R, 1 => G, 2 => B, _ => throw new ArgumentOutOfRangeException(nameof(channel)) };
        public int CompareTo(Swatch other)
        {
            int result = R.CompareTo(other.R);
            if (result != 0) return result;
            result = G.CompareTo(other.G);
            return result != 0 ? result : B.CompareTo(other.B);
        }
        public Color ToColor() => new(R, G, B);
        public OkLab Lab() => OkLab.FromColor(ToColor());
        public static Swatch FromColor(Color color) => new(color.R, color.G, color.B);
    }

    private static bool Near(OkLab a, OkLab b) => a.DistanceSquared(b) <= Same * Same;

    private sealed class Canvas
    {
        private readonly int _width, _height;
        private readonly int[] _owners;
        private readonly Swatch[] _paints;
        private readonly OkLab[] _labs;

        public Canvas(Segmentation segmentation)
        {
            _width = checked((int)segmentation.Width); _height = checked((int)segmentation.Height);
            _owners = Enumerable.Repeat(-1, checked(_width * _height)).ToArray();
            _paints = segmentation.Layers.Select(static layer => Swatch.FromColor(layer.Paint.Color)).ToArray();
            _labs = _paints.Select(static paint => paint.Lab()).ToArray();
            for (int id = 0; id < segmentation.Layers.Count; id++)
            {
                var mask = segmentation.Layers[id].Mask;
                for (int y = 0; y < mask.Image.Height; y++)
                    for (int x = 0; x < mask.Image.Width; x++)
                        if (mask.Image.GetPixel(x, y))
                        {
                            int px = mask.Offset.X + x, py = mask.Offset.Y + y;
                            if ((uint)px < (uint)_width && (uint)py < (uint)_height) _owners[py * _width + px] = id;
                        }
            }
        }

        private bool IsInterior(int id, int x, int y)
        {
            for (int yy = Math.Max(0, y - 1); yy <= Math.Min(_height - 1, y + 1); yy++)
                for (int xx = Math.Max(0, x - 1); xx <= Math.Min(_width - 1, x + 1); xx++)
                    if (_owners[yy * _width + xx] != id) return false;
            return true;
        }

        public (SortedDictionary<Swatch, int> Visible, SortedDictionary<Swatch, int> Interior) Votes()
        {
            var visibleArea = new int[_paints.Length];
            var interiorArea = new int[_paints.Length];
            for (int i = 0; i < _owners.Length; i++)
            {
                int id = _owners[i];
                if (id < 0) continue;
                visibleArea[id]++;
                if (IsInterior(id, i % _width, i / _width)) interiorArea[id]++;
            }
            var visible = new SortedDictionary<Swatch, int>();
            var interior = new SortedDictionary<Swatch, int>();
            for (int id = 0; id < _paints.Length; id++)
            {
                if (visibleArea[id] > 0) visible[_paints[id]] = visible.GetValueOrDefault(_paints[id]) + visibleArea[id];
                if (interiorArea[id] > 0) interior[_paints[id]] = interior.GetValueOrDefault(_paints[id]) + interiorArea[id];
            }
            return (visible, interior);
        }

        private Swatch? Background(int pixel)
        {
            int id = _owners[pixel];
            if (id < 0) return null;
            int x = pixel % _width, y = pixel / _width;
            if (IsInterior(id, x, y)) return null;
            double bestContrast = MarkContrast * MarkContrast;
            Swatch? best = null;
            foreach (var (dx, dy) in new (int X, int Y)[] { (1, 0), (0, 1), (1, 1), (1, -1) })
                foreach (int radius in new[] { 1, 2 })
                {
                    int ax = x + dx * radius, ay = y + dy * radius;
                    int bx = x - dx * radius, by = y - dy * radius;
                    if (!Inside(ax, ay) || !Inside(bx, by)) continue;
                    int a = _owners[ay * _width + ax], b = _owners[by * _width + bx];
                    if (a < 0 || b < 0 || a == id || b == id || !Near(_labs[a], _labs[b])) continue;
                    double contrast = _labs[a].DistanceSquared(_labs[id]);
                    if (contrast <= bestContrast) continue;
                    bestContrast = contrast;
                    best = new Swatch((byte)((_paints[a].R + _paints[b].R) / 2),
                        (byte)((_paints[a].G + _paints[b].G) / 2), (byte)((_paints[a].B + _paints[b].B) / 2));
                }
            return best;
        }

        private bool Inside(int x, int y) => x >= 0 && y >= 0 && x < _width && y < _height;

        public List<Swatch> AddInks(List<Swatch> fills, IReadOnlyList<(int Mass, Swatch Color)> peaks, int total, int budget)
        {
            var palette = fills;
            if (palette.Count >= budget || peaks.Count == 0) return palette;
            var fillLabs = palette.Select(static color => color.Lab()).ToArray();
            bool Taken(OkLab color) => fillLabs.Any(fill => Near(fill, color));
            var flanks = Enumerable.Range(0, _owners.Length).Select(Background).ToArray();
            var support = new SortedDictionary<Swatch, double>();
            var mark = new List<(int Pixel, Swatch Background)>();
            var cache = new Dictionary<Swatch, OkLab>();
            OkLab Cached(Swatch color)
            {
                if (!cache.TryGetValue(color, out var lab)) { lab = color.Lab(); cache.Add(color, lab); }
                return lab;
            }

            for (int start = 0; start < flanks.Length; start++)
            {
                if (flanks[start] is not { } initialBackground) continue;
                flanks[start] = null;
                mark.Clear(); mark.Add((start, initialBackground));
                int inkId = _owners[start];
                Swatch ink = _paints[inkId];
                double strongest = 0;
                for (int cursor = 0; cursor < mark.Count; cursor++)
                {
                    var (pixel, background) = mark[cursor];
                    int owner = _owners[pixel];
                    var paint = _paints[owner];
                    double contrast = Enumerable.Range(0, 3).Sum(channel => Math.Pow(paint[channel] - background[channel], 2));
                    if (contrast > strongest) { strongest = contrast; ink = paint; }
                    var backgroundLab = Cached(background);
                    int x = pixel % _width, y = pixel / _width;
                    for (int yy = Math.Max(0, y - 1); yy <= Math.Min(_height - 1, y + 1); yy++)
                        for (int xx = Math.Max(0, x - 1); xx <= Math.Min(_width - 1, x + 1); xx++)
                        {
                            int next = yy * _width + xx;
                            if (flanks[next] is not { } other || !Near(backgroundLab, Cached(other))) continue;
                            flanks[next] = null; mark.Add((next, other));
                        }
                }
                var inkLab = ink.Lab();
                if (Taken(inkLab)) continue;
                var nearest = peaks.Select(peak => (peak.Color, Distance: peak.Color.Lab().DistanceSquared(inkLab)))
                    .OrderBy(static pair => pair.Distance).ThenBy(static pair => pair.Color).FirstOrDefault();
                if (nearest.Distance > InkSnap * InkSnap || Taken(nearest.Color.Lab())) continue;
                foreach (var (pixel, background) in mark)
                {
                    var paint = _paints[_owners[pixel]];
                    var ray = Enumerable.Range(0, 3).Select(channel => (double)nearest.Color[channel] - background[channel]).ToArray();
                    var offset = Enumerable.Range(0, 3).Select(channel => (double)paint[channel] - background[channel]).ToArray();
                    double norm = ray.Sum(static value => value * value);
                    if (norm == 0) continue;
                    double alpha = Math.Clamp(Enumerable.Range(0, 3).Sum(channel => ray[channel] * offset[channel]) / norm, 0, 1);
                    double error = Enumerable.Range(0, 3).Sum(channel => Math.Pow(offset[channel] - alpha * ray[channel], 2));
                    if (error > BlendError) continue;
                    double coverage = Enumerable.Range(0, 3).Select(channel =>
                    {
                        double headroom = offset[channel] < 0 ? background[channel] : 255 - background[channel];
                        return headroom > 0 ? Math.Abs(offset[channel]) / headroom : 0;
                    }).Max();
                    support[nearest.Color] = support.GetValueOrDefault(nearest.Color) + coverage;
                }
            }
            double floor = Math.Max(total * InkSupport, MinPixels);
            foreach (var entry in support.OrderByDescending(static pair => pair.Value).ThenBy(static pair => pair.Key))
            {
                if (entry.Value < floor || palette.Count == budget) break;
                var lab = entry.Key.Lab();
                if (!palette.Any(color => Near(color.Lab(), lab))) palette.Add(entry.Key);
            }
            return palette;
        }
    }

    private static List<Swatch> Fills(SortedDictionary<Swatch, int> interior, SortedDictionary<Swatch, int> visible, int budget)
    {
        int total = visible.Values.Sum();
        int floor = Math.Max(total / VoteDivisor, MinPixels);
        var palette = Group(interior).Where(group => group.Votes >= floor).Take(budget).Select(group => group.Color).ToList();
        if (palette.Count == 0 && visible.Count > 0)
            palette.Add(visible.OrderByDescending(static pair => pair.Value).ThenByDescending(static pair => pair.Key).First().Key);
        return palette;
    }

    private static List<(int Votes, Swatch Color)> Group(SortedDictionary<Swatch, int> votes)
    {
        var candidates = votes.Select(pair => (Color: pair.Key, Lab: pair.Key.Lab(), Votes: pair.Value))
            .OrderBy(static item => item.Votes).ThenBy(static item => item.Color).ToList();
        var groups = new List<(int Votes, Swatch Color)>();
        while (candidates.Count > 0)
        {
            var seed = candidates[^1]; candidates.RemoveAt(candidates.Count - 1);
            int total = seed.Votes;
            for (int i = candidates.Count - 1; i >= 0; i--)
                if (Near(seed.Lab, candidates[i].Lab)) { total += candidates[i].Votes; candidates.RemoveAt(i); }
            groups.Add((total, seed.Color));
        }
        return groups.OrderByDescending(static group => group.Votes).ThenByDescending(static group => group.Color).ToList();
    }

    private static IReadOnlyList<(int Mass, Swatch Color)> HistogramPeaks(SortedDictionary<Swatch, int> visible)
    {
        const int size = Side * Side * Side;
        int Bin(Swatch color) => color.R / 8 * Side * Side + color.G / 8 * Side + color.B / 8;
        var density = new long[size];
        foreach (var (color, mass) in visible) density[Bin(color)] += mass;
        for (int pass = 0; pass < 2; pass++)
            foreach (int stride in new[] { 1, Side, Side * Side })
            {
                var smooth = new long[size];
                for (int i = 0; i < size; i++)
                {
                    int axis = i / stride % Side;
                    int left = axis > 0 ? i - stride : i, right = axis + 1 < Side ? i + stride : i;
                    smooth[i] = density[left] + 2 * density[i] + density[right];
                }
                density = smooth;
            }
        var visited = new bool[size];
        var drain = Enumerable.Range(0, size).ToArray();
        for (int start = 0; start < size; start++)
        {
            if (visited[start] || density[start] == 0) continue;
            var plateau = new List<int> { start }; visited[start] = true;
            int outlet = start;
            for (int cursor = 0; cursor < plateau.Count; cursor++)
            {
                int current = plateau[cursor];
                int r = current / (Side * Side), g = current / Side % Side, b = current % Side;
                for (int rr = Math.Max(0, r - 1); rr <= Math.Min(Side - 1, r + 1); rr++)
                    for (int gg = Math.Max(0, g - 1); gg <= Math.Min(Side - 1, g + 1); gg++)
                        for (int bb = Math.Max(0, b - 1); bb <= Math.Min(Side - 1, b + 1); bb++)
                        {
                            int next = rr * Side * Side + gg * Side + bb;
                            if (density[next] == density[start] && !visited[next]) { visited[next] = true; plateau.Add(next); }
                            if (density[next] > density[outlet]) outlet = next;
                        }
            }
            foreach (int index in plateau) drain[index] = outlet;
        }
        var basins = new SortedDictionary<int, (int Mass, int Distance, int Area, Swatch Color)>();
        foreach (var (color, area) in visible)
        {
            int pos = Bin(color), peak = pos;
            while (drain[peak] != peak) peak = drain[peak];
            int distance = AxisDistance(pos, peak, 1) + AxisDistance(pos, peak, Side) + AxisDistance(pos, peak, Side * Side);
            if (!basins.TryGetValue(peak, out var basin)) basin = (0, int.MaxValue, 0, default);
            basin.Mass += area;
            if (distance < basin.Distance || distance == basin.Distance && (area > basin.Area || area == basin.Area && color.CompareTo(basin.Color) > 0))
                basin = (basin.Mass, distance, area, color);
            basins[peak] = basin;
        }
        return basins.Values.Select(static basin => (basin.Mass, basin.Color))
            .OrderByDescending(static peak => peak.Mass).ThenByDescending(static peak => peak.Color).ToArray();

        static int AxisDistance(int a, int b, int stride) => (int)Math.Pow(Math.Abs(a / stride % Side - b / stride % Side), 2);
    }
}
