namespace VTracer;

/// <summary>A color fitter may rewrite paints and merge segmentation layers.</summary>
public interface IColorFitter
{
    void Fit(Segmentation segmentation);
}

/// <summary>Preserves the paints produced by the frontend.</summary>
public sealed class Identity : IColorFitter
{
    public void Fit(Segmentation segmentation) => ArgumentNullException.ThrowIfNull(segmentation);
}

/// <summary>Unions consecutive layers with equal paint without changing paint order.</summary>
public sealed class MergeAdjacent : IColorFitter
{
    public void Fit(Segmentation segmentation)
    {
        ArgumentNullException.ThrowIfNull(segmentation);
        if (segmentation.Layers.Count < 2) return;

        var merged = new List<Layer>(segmentation.Layers.Count);
        var run = new List<Layer>();
        foreach (var layer in segmentation.Layers)
        {
            if (run.Count > 0 && run[0].Paint != layer.Paint)
                Flush(run, merged);
            run.Add(layer);
        }
        Flush(run, merged);
        segmentation.Layers.Clear();
        foreach (var layer in merged) segmentation.Layers.Add(layer);
    }

    private static void Flush(List<Layer> run, List<Layer> output)
    {
        if (run.Count == 0) return;
        if (run.Count == 1)
        {
            output.Add(run[0]);
            run.Clear();
            return;
        }
        var paint = run[0].Paint;
        var union = RegionMask.UnionAll(run.Select(static layer => layer.Mask).ToArray());
        output.Add(new Layer(paint, union));
        run.Clear();
    }
}

/// <summary>Snaps each layer to the nearest fixed palette entry in perceptual OKLab space.</summary>
public sealed class FixedPalette(IReadOnlyList<VisionCortex.Color> colors) : IColorFitter
{
    public IReadOnlyList<VisionCortex.Color> Colors { get; } = colors ?? throw new ArgumentNullException(nameof(colors));

    public void Fit(Segmentation segmentation)
    {
        ArgumentNullException.ThrowIfNull(segmentation);
        if (Colors.Count == 0) return;
        var palette = Colors.Select(OkLab.FromColor).ToArray();
        foreach (var layer in segmentation.Layers)
        {
            var target = OkLab.FromColor(layer.Paint.Color);
            var nearest = 0;
            var nearestDistance = double.PositiveInfinity;
            for (var i = 0; i < palette.Length; i++)
            {
                var distance = target.DistanceSquared(palette[i]);
                if (distance >= nearestDistance) continue;
                nearest = i;
                nearestDistance = distance;
            }
            layer.Paint = Paint.Solid(Colors[nearest]);
        }
    }
}
