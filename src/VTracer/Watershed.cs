using VisionCortex;

namespace VTracer;

/// <summary>Hierarchical watershed segmentation based on a minimum spanning tree of the pixel grid.</summary>
public sealed class WatershedFrontend : IFrontend
{
    public uint Detail { get; set; } = 128;
    public int MinArea { get; set; } = 16;

    public Segmentation Segment(ColorImage image) => WatershedHierarchy.Build(image).Cut(image, Detail, MinArea);

    public Segmentation SegmentWithProgress(ColorImage image, PipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Check();
        context.Report(Phase.Segment, 0f);
        var result = Segment(image);
        context.Check();
        context.Report(Phase.Segment, 1f);
        return result;
    }
}

/// <summary>Reusable image-dependent watershed tree. Call <see cref="Cut"/> to produce detail-specific segmentations.</summary>
public sealed class WatershedHierarchy
{
    private const int BoundarySnapSweeps = 4;
    private const int BoundarySnapSlack = 16;
    private const int SnapFragmentMax = BoundarySnapSweeps * BoundarySnapSweeps;
    private readonly int _width;
    private readonly int _height;
    private readonly (int A, int B)[] _edges;
    private readonly ulong[] _persistence;
    private readonly int[] _order;

    private WatershedHierarchy(int width, int height, (int A, int B)[] edges, ulong[] persistence, int[] order)
    {
        _width = width; _height = height; _edges = edges; _persistence = persistence; _order = order;
    }

    public static WatershedHierarchy Build(ColorImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.Width == 0 || image.Height == 0) throw VTracerException.EmptyImage();
        int w = image.Width, h = image.Height, n = checked(w * h);
        if (n == 1) return new(w, h, [], [], []);

        int edgeCount = checked((w - 1) * h + w * (h - 1));
        var candidates = new (int A, int B, byte Weight)[edgeCount];
        var pixels = new Color[n];
        for (int p = 0; p < n; p++) pixels[p] = image.GetPixelAt(p);
        var offsets = new int[256];
        int id = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int p = y * w + x;
                if (x + 1 < w) Add(p, p + 1);
                if (y + 1 < h) Add(p, p + w);
            }
        void Add(int a, int b)
        {
            byte weight = Difference(pixels[a], pixels[b]);
            candidates[id++] = (a, b, weight);
            offsets[weight]++;
        }
        // Stable counting sort preserves the original row-major order for equal weights.
        int position = 0;
        for (int weight = 0; weight < offsets.Length; weight++)
        {
            int count = offsets[weight]; offsets[weight] = position; position += count;
        }
        var sorted = new (int A, int B, byte Weight)[edgeCount];
        foreach (var edge in candidates) sorted[offsets[edge.Weight]++] = edge;

        int nodes = checked(2 * n - 1), root = nodes - 1;
        var parent = Enumerable.Repeat(-1, nodes).ToArray();
        var altitude = new byte[nodes];
        var children = new (int A, int B)[n - 1];
        var mst = new (int A, int B)[n - 1];
        var uf = new UnionFind(n);
        var componentNode = Enumerable.Range(0, n).ToArray();
        int next = n, k = 0;
        foreach (var edge in sorted)
        {
            int a = uf.Find(edge.A), b = uf.Find(edge.B);
            if (a == b) continue;
            children[k] = (componentNode[a], componentNode[b]);
            mst[k] = (edge.A, edge.B);
            altitude[next] = edge.Weight;
            parent[componentNode[a]] = next; parent[componentNode[b]] = next;
            uf.Link(a, b); componentNode[a] = next++;
            k++;
        }
        var area = new ulong[nodes];
        Array.Fill(area, 1UL, 0, n);
        var volume = new ulong[nodes];
        for (int i = 0; i < root; i++)
        {
            int p = parent[i];
            area[p] += area[i];
            volume[i] = checked(volume[i] + area[i] * (ulong)(altitude[p] - altitude[i]));
            volume[p] += volume[i];
        }
        var corrected = (ulong[])volume.Clone();
        for (int i = n; i < nodes; i++)
            if (i != root && altitude[i] == altitude[parent[i]])
                corrected[i] = Math.Max(corrected[children[i - n].A], corrected[children[i - n].B]);
        var persistence = new ulong[n - 1];
        for (int i = 0; i < persistence.Length; i++)
            persistence[i] = Math.Min(corrected[children[i].A], corrected[children[i].B]);
        var order = SortPersistence(persistence);
        return new(w, h, mst, persistence, order);
    }

    private static int[] SortPersistence(ulong[] values)
    {
        // Stable radix passes retain ascending node index for equal persistence.
        var order = new int[values.Length];
        ulong usedBits = 0;
        for (int i = 0; i < values.Length; i++) { order[i] = i; usedBits |= values[i]; }
        if (values.Length < 256)
        {
            Array.Sort(order, (a, b) =>
            {
                int comparison = values[a].CompareTo(values[b]);
                return comparison != 0 ? comparison : a.CompareTo(b);
            });
            return order;
        }
        var scratch = new int[values.Length];
        Span<int> counts = stackalloc int[256];
        for (int shift = 0; (usedBits >> shift) != 0; shift += 8)
        {
            counts.Clear();
            foreach (int index in order) counts[(int)((values[index] >> shift) & 255)]++;
            int offset = 0;
            for (int i = 0; i < counts.Length; i++)
            {
                int count = counts[i]; counts[i] = offset; offset += count;
            }
            foreach (int index in order) scratch[counts[(int)((values[index] >> shift) & 255)]++] = index;
            (order, scratch) = (scratch, order);
            if (shift == 56) break;
        }
        return order;
    }

    public Segmentation Cut(ColorImage image, uint detail, int minArea = 0)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.Width != _width || image.Height != _height) throw new ArgumentException("Image dimensions do not match the cached hierarchy.", nameof(image));
        if (minArea < 0) throw new ArgumentOutOfRangeException(nameof(minArea));
        int n = checked(_width * _height);
        var uf = new UnionFind(n);
        if (_edges.Length > 0)
        {
            int target = Math.Clamp((int)Math.Min(Math.Round(Math.Pow(2.0, detail / 25.5)), int.MaxValue), 1, _edges.Length);
            ulong level = _persistence[_order[_order.Length - target]];
            foreach (int edgeIndex in _order)
            {
                if (_persistence[edgeIndex] > level) break;
                uf.Link(uf.Find(_edges[edgeIndex].A), uf.Find(_edges[edgeIndex].B));
            }
        }
        var compact = new Dictionary<int, int>();
        var labels = new int[n];
        var areas = new List<int>();
        var sums = new List<long[]>();
        for (int p = 0; p < n; p++)
        {
            int r = uf.Find(p);
            if (!compact.TryGetValue(r, out int region))
            {
                region = compact.Count; compact.Add(r, region); areas.Add(0); sums.Add(new long[3]);
            }
            labels[p] = region; areas[region]++;
            var c = image.GetPixel(p % _width, p / _width);
            sums[region][0] += c.R; sums[region][1] += c.G; sums[region][2] += c.B;
        }
        SnapBoundaries(image, labels, areas, sums);
        if (minArea > 1 && areas.Count > 1)
        {
            var regionUf = new UnionFind(areas.Count);
            var adjacency = new List<(int A, int B)>();
            for (int p = 0; p < n; p++)
            {
                int x = p % _width, y = p / _width;
                if (x + 1 < _width && labels[p] != labels[p + 1]) adjacency.Add((labels[p], labels[p + 1]));
                if (y + 1 < _height && labels[p] != labels[p + _width]) adjacency.Add((labels[p], labels[p + _width]));
            }
            while (true)
            {
                var best = new (long Difference, int Target)[areas.Count];
                Array.Fill(best, (long.MaxValue, -1));
                foreach (var (left, right) in adjacency)
                {
                    int a = regionUf.Find(left), b = regionUf.Find(right);
                    if (a == b) continue;
                    Consider(a, b); Consider(b, a);
                }
                bool merged = false;
                for (int region = 0; region < areas.Count; region++)
                {
                    if (regionUf.Find(region) != region || areas[region] >= minArea || best[region].Target < 0) continue;
                    int target = regionUf.Find(best[region].Target);
                    if (target == region) continue;
                    regionUf.Link(target, region);
                    areas[target] += areas[region];
                    for (int channel = 0; channel < 3; channel++) sums[target][channel] += sums[region][channel];
                    merged = true;
                }
                if (!merged) break;
                for (int p = 0; p < n; p++) labels[p] = regionUf.Find(labels[p]);

                void Consider(int small, int neighbor)
                {
                    if (areas[small] >= minArea) return;
                    long difference = 0;
                    for (int channel = 0; channel < 3; channel++)
                        difference += Math.Abs(sums[small][channel] / areas[small] - sums[neighbor][channel] / areas[neighbor]);
                    if (difference < best[small].Difference || difference == best[small].Difference && neighbor < best[small].Target)
                        best[small] = (difference, neighbor);
                }
            }
            var remap = new Dictionary<int, int>();
            for (int p = 0; p < n; p++)
            {
                int root = labels[p];
                if (!remap.TryGetValue(root, out int compactId)) { compactId = remap.Count; remap.Add(root, compactId); }
                labels[p] = compactId;
            }
            areas = Enumerable.Range(0, remap.Count).Select(_ => 0).ToList();
            sums = Enumerable.Range(0, remap.Count).Select(_ => new long[3]).ToList();
            for (int p = 0; p < n; p++)
            {
                int region = labels[p]; areas[region]++;
                var c = image.GetPixel(p % _width, p / _width);
                sums[region][0] += c.R; sums[region][1] += c.G; sums[region][2] += c.B;
            }
        }
        var segmentation = new Segmentation((uint)_width, (uint)_height);
        var canvas = new BinaryImage(_width, _height);
        for (int y = 0; y < _height; y++) for (int x = 0; x < _width; x++) canvas.SetPixel(x, y, true);
        segmentation.Layers.Add(new Layer(Paint.Solid(Mean(Enumerable.Range(0, areas.Count), areas, sums)), new RegionMask(canvas, default)));
        if (areas.Count == 1) return segmentation;

        int k = areas.Count, treeRoot = 2 * k - 2;
        var children = new List<(int A, int B)>(k - 1);
        var treeArea = new long[2 * k - 1];
        var treeSum = new long[2 * k - 1][];
        for (int i = 0; i < k; i++) { treeArea[i] = areas[i]; treeSum[i] = sums[i]; }
        var treeUf = new UnionFind(k);
        var representative = Enumerable.Range(0, k).ToArray();
        int nextNode = k;
        foreach (int edgeIndex in _order)
        {
            int aLeaf = labels[_edges[edgeIndex].A], bLeaf = labels[_edges[edgeIndex].B];
            if (aLeaf == bLeaf) continue;
            int a = treeUf.Find(aLeaf), b = treeUf.Find(bLeaf);
            if (a == b) continue;
            int left = representative[a], right = representative[b];
            children.Add((left, right));
            treeArea[nextNode] = treeArea[left] + treeArea[right];
            treeSum[nextNode] = [treeSum[left][0] + treeSum[right][0], treeSum[left][1] + treeSum[right][1], treeSum[left][2] + treeSum[right][2]];
            treeUf.Link(a, b); representative[a] = nextNode++;
        }
        if (nextNode != 2 * k - 1) throw new InvalidOperationException("Watershed region merge tree is disconnected.");
        var pixelsByLeaf = Enumerable.Range(0, k).Select(_ => new List<int>()).ToArray();
        for (int p = 0; p < n; p++) pixelsByLeaf[labels[p]].Add(p);
        int budget = checked(3 * n);
        for (int node = treeRoot - 1; node >= k; node--)
        {
            if (treeArea[node] > budget) continue;
            budget -= (int)treeArea[node];
            segmentation.Layers.Add(new Layer(Paint.Solid(Mean(treeSum[node], treeArea[node])), MakeNodeMask(node, k, children, pixelsByLeaf)));
        }
        for (int region = 0; region < k; region++)
            segmentation.Layers.Add(new Layer(Paint.Solid(Mean(treeSum[region], treeArea[region])), MakeNodeMask(region, k, children, pixelsByLeaf)));
        return segmentation;
    }

    private RegionMask MakeNodeMask(int node, int leaves, List<(int A, int B)> children, List<int>[] pixelsByLeaf)
    {
        var leafSet = new HashSet<int>();
        var stack = new Stack<int>(); stack.Push(node);
        while (stack.Count > 0)
        {
            int current = stack.Pop();
            if (current < leaves) leafSet.Add(current);
            else { var pair = children[current - leaves]; stack.Push(pair.A); stack.Push(pair.B); }
        }
        int x0 = _width, y0 = _height, x1 = -1, y1 = -1;
        foreach (int leaf in leafSet)
            foreach (int p in pixelsByLeaf[leaf]) { int x = p % _width, y = p / _width; x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
        var image = new BinaryImage(x1 - x0 + 1, y1 - y0 + 1);
        foreach (int leaf in leafSet)
            foreach (int p in pixelsByLeaf[leaf]) image.SetPixel(p % _width - x0, p / _width - y0, true);
        return new RegionMask(image, new PointI32(x0, y0));
    }

    private static Color Mean(IEnumerable<int> regions, List<int> areas, List<long[]> sums)
    {
        long area = 0, r = 0, g = 0, b = 0;
        foreach (int i in regions) { area += areas[i]; r += sums[i][0]; g += sums[i][1]; b += sums[i][2]; }
        return new((byte)(r / area), (byte)(g / area), (byte)(b / area));
    }
    private static Color Mean(long[] sum, long area) => new((byte)(sum[0] / area), (byte)(sum[1] / area), (byte)(sum[2] / area));

    private void SnapBoundaries(ColorImage image, int[] labels, List<int> areas, List<long[]> sums)
    {
        if (areas.Count < 2) return;
        int n = labels.Length;
        for (int sweep = 0; sweep < BoundarySnapSweeps; sweep++)
        {
            var means = new int[areas.Count][];
            for (int r = 0; r < areas.Count; r++) means[r] = [
                (int)(sums[r][0] / areas[r]), (int)(sums[r][1] / areas[r]), (int)(sums[r][2] / areas[r])];
            var flips = new List<(int Pixel, int Target)>();
            var neighbors = new int[4];
            for (int p = 0; p < n; p++)
            {
                int x = p % _width, y = p / _width, own = labels[p];
                neighbors[0] = labels[x > 0 ? p - 1 : p];
                neighbors[1] = labels[x + 1 < _width ? p + 1 : p];
                neighbors[2] = labels[y > 0 ? p - _width : p];
                neighbors[3] = labels[y + 1 < _height ? p + _width : p];
                if (neighbors[0] == own && neighbors[1] == own && neighbors[2] == own && neighbors[3] == own) continue;
                var color = image.GetPixel(x, y);
                int cr = color.R, cg = color.G, cb = color.B;
                int Distance(int region) => Math.Abs(cr - means[region][0]) + Math.Abs(cg - means[region][1]) + Math.Abs(cb - means[region][2]);
                bool Mixture(int a, int b) =>
                    Math.Abs(means[a][0] - means[b][0]) + Math.Abs(means[a][1] - means[b][1]) + Math.Abs(means[a][2] - means[b][2])
                    >= Distance(a) + Distance(b) - BoundarySnapSlack;
                int best = own, bestDistance = Distance(own);
                foreach (int candidate in neighbors)
                {
                    if (candidate == own) continue;
                    int distance = Distance(candidate);
                    if (distance >= bestDistance) continue;
                    bool valid = Mixture(own, candidate);
                    if (!valid)
                        foreach (int flank in neighbors)
                            if (flank != own && flank != candidate && Mixture(flank, candidate)) { valid = true; break; }
                    if (valid) { best = candidate; bestDistance = distance; }
                }
                if (best != own) flips.Add((p, best));
            }
            if (flips.Count == 0) break;
            foreach (var (pixel, target) in flips)
            {
                int source = labels[pixel];
                if (areas[source] <= 1) continue;
                var color = image.GetPixel(pixel % _width, pixel / _width);
                labels[pixel] = target; areas[source]--; areas[target]++;
                sums[source][0] -= color.R; sums[source][1] -= color.G; sums[source][2] -= color.B;
                sums[target][0] += color.R; sums[target][1] += color.G; sums[target][2] += color.B;
            }
        }
        AbsorbSnappedFragments(image, labels, areas, sums);
    }

    private void AbsorbSnappedFragments(ColorImage image, int[] labels, List<int> areas, List<long[]> sums)
    {
        var visited = new int[labels.Length];
        var component = new List<int>(SnapFragmentMax + 1);
        var rim = new List<int>();
        for (int start = 0; start < labels.Length; start++)
        {
            if (visited[start] != 0) continue;
            int label = labels[start];
            int stamp = start + 1;
            component.Clear(); rim.Clear(); component.Add(start); visited[start] = stamp;
            bool tooLarge = false;
            for (int cursor = 0; cursor < component.Count && !tooLarge; cursor++)
            {
                int pixel = component[cursor], x = pixel % _width, y = pixel / _width;
                Visit(x > 0 ? pixel - 1 : -1);
                Visit(x + 1 < _width ? pixel + 1 : -1);
                Visit(y > 0 ? pixel - _width : -1);
                Visit(y + 1 < _height ? pixel + _width : -1);
                void Visit(int next)
                {
                    if (next < 0) return;
                    if (labels[next] != label) { rim.Add(labels[next]); return; }
                    if (visited[next] != 0)
                    {
                        if (visited[next] != stamp) tooLarge = true;
                        return;
                    }
                    visited[next] = stamp;
                    component.Add(next);
                    if (component.Count > SnapFragmentMax) tooLarge = true;
                }
            }
            if (tooLarge || component.Count > SnapFragmentMax || component.Count >= areas[label] || rim.Count == 0) continue;
            var fragmentSum = new long[3];
            foreach (int pixel in component)
            {
                var color = image.GetPixel(pixel % _width, pixel / _width);
                fragmentSum[0] += color.R; fragmentSum[1] += color.G; fragmentSum[2] += color.B;
            }
            int target = -1;
            long best = long.MaxValue;
            foreach (int region in rim)
            {
                long difference = MeanDifference(fragmentSum, component.Count, sums[region], areas[region]);
                if (difference < best || difference == best && region < target)
                { target = region; best = difference; }
            }
            foreach (int pixel in component)
            {
                var color = image.GetPixel(pixel % _width, pixel / _width);
                labels[pixel] = target; areas[label]--; areas[target]++;
                sums[label][0] -= color.R; sums[label][1] -= color.G; sums[label][2] -= color.B;
                sums[target][0] += color.R; sums[target][1] += color.G; sums[target][2] += color.B;
            }
        }
    }

    private static long MeanDifference(long[] a, int areaA, long[] b, int areaB) =>
        Math.Abs(a[0] / areaA - b[0] / areaB) + Math.Abs(a[1] / areaA - b[1] / areaB) + Math.Abs(a[2] / areaA - b[2] / areaB);
    private static byte Difference(Color a, Color b) => (byte)Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));

    private sealed class UnionFind(int count)
    {
        private readonly int[] _parent = Enumerable.Range(0, count).ToArray();
        public int Find(int x) { while (_parent[x] != x) { _parent[x] = _parent[_parent[x]]; x = _parent[x]; } return x; }
        public void Link(int a, int b) { if (a != b) _parent[b] = a; }
    }
}
