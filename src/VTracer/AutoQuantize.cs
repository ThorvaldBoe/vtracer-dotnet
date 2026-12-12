using VisionCortex;

namespace VTracer;

/// <summary>Selects an image-derived palette from visible layer interiors.</summary>
public sealed class AutoQuantize(ulong maxColors) : IColorFitter
{
    private const double SameColorDistance = 0.05;
    private const int MinimumVotes = 4;
    private const int VoteDivisor = 20_000;

    public ulong MaxColors { get; } = maxColors;

    public IReadOnlyList<Color> Palette(Segmentation segmentation)
    {
        ArgumentNullException.ThrowIfNull(segmentation);
        if (MaxColors == 0 || segmentation.Width == 0 || segmentation.Height == 0) return [];
        int width = checked((int)segmentation.Width), height = checked((int)segmentation.Height);
        var owner = Enumerable.Repeat(-1, checked(width * height)).ToArray();
        var paints = segmentation.Layers.Select(static layer => layer.Paint.Color).ToArray();
        for (int id = 0; id < segmentation.Layers.Count; id++)
        {
            var mask = segmentation.Layers[id].Mask;
            for (int y = 0; y < mask.Image.Height; y++)
                for (int x = 0; x < mask.Image.Width; x++)
                    if (mask.Image.GetPixel(x, y))
                    {
                        int px = mask.Offset.X + x, py = mask.Offset.Y + y;
                        if ((uint)px < (uint)width && (uint)py < (uint)height) owner[py * width + px] = id;
                    }
        }
        var visible = new Dictionary<Color, int>();
        var interior = new Dictionary<Color, int>();
        for (int p = 0; p < owner.Length; p++)
        {
            int id = owner[p];
            if (id < 0) continue;
            var color = paints[id];
            visible[color] = visible.GetValueOrDefault(color) + 1;
            int x = p % width, y = p / width;
            bool inner = true;
            for (int yy = Math.Max(0, y - 1); yy <= Math.Min(height - 1, y + 1) && inner; yy++)
                for (int xx = Math.Max(0, x - 1); xx <= Math.Min(width - 1, x + 1); xx++)
                    if (owner[yy * width + xx] != id) { inner = false; break; }
            if (inner) interior[color] = interior.GetValueOrDefault(color) + 1;
        }
        int budget = (int)Math.Min(MaxColors, int.MaxValue);
        int total = visible.Values.Sum();
        int floor = Math.Max(total / VoteDivisor, MinimumVotes);
        var result = Group(interior).Where(group => group.Votes >= floor).Take(budget).Select(group => group.Color).ToList();
        if (result.Count == 0 && visible.Count > 0)
            result.Add(visible.OrderByDescending(static pair => pair.Value).ThenBy(static pair => pair.Key.R).ThenBy(static pair => pair.Key.G).ThenBy(static pair => pair.Key.B).First().Key);
        return result;
    }

    public void Fit(Segmentation segmentation)
    {
        ArgumentNullException.ThrowIfNull(segmentation);
        var palette = Palette(segmentation);
        if (palette.Count == 0) return;
        new FixedPalette(palette).Fit(segmentation);
    }

    private static List<(Color Color, int Votes)> Group(Dictionary<Color, int> votes)
    {
        var candidates = votes.Select(pair => (Color: pair.Key, Lab: OkLab.FromColor(pair.Key), Votes: pair.Value))
            .OrderBy(static item => item.Votes).ThenBy(static item => item.Color.R).ThenBy(static item => item.Color.G).ThenBy(static item => item.Color.B).ToList();
        var groups = new List<(Color Color, int Votes)>();
        while (candidates.Count > 0)
        {
            var seed = candidates[^1]; candidates.RemoveAt(candidates.Count - 1);
            int total = seed.Votes;
            for (int i = candidates.Count - 1; i >= 0; i--)
                if (seed.Lab.DistanceSquared(candidates[i].Lab) <= SameColorDistance * SameColorDistance)
                {
                    total += candidates[i].Votes;
                    candidates.RemoveAt(i);
                }
            groups.Add((seed.Color, total));
        }
        return groups.OrderByDescending(static group => group.Votes).ThenBy(static group => group.Color.R).ThenBy(static group => group.Color.G).ThenBy(static group => group.Color.B).ToList();
    }
}
