using VisionCortex;

namespace VTracer;

/// <summary>Reuses segmentation while rendering one source image with changing configuration.</summary>
public sealed class Session
{
    private readonly ColorImage _image;
    private (SegmentKey Key, Segmentation Value)? _segmentation;
    private WatershedHierarchy? _watershed;

    public Session(ColorImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        _image = Copy(image);
    }

    /// <summary>A copy of the source image.</summary>
    public ColorImage Image => Copy(_image);

    public VectorDoc Render(Config config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var pipeline = config.Build();
        var key = config.SegmentKey();
        if (_segmentation is not { } cached || cached.Key != key)
            _segmentation = (key, Segment(config, pipeline));
        return pipeline.Finish(_segmentation.Value.Value);
    }

    public string RenderSvg(Config config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var pipeline = config.Build();
        var key = config.SegmentKey();
        if (_segmentation is not { } cached || cached.Key != key)
            _segmentation = (key, Segment(config, pipeline));
        return pipeline.Writer.Write(pipeline.Finish(_segmentation.Value.Value));
    }

    public VectorDoc RenderWithProgress(Config config, CancelToken cancel, Action<Progress>? onProgress = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(cancel);
        var pipeline = config.Build();
        var key = config.SegmentKey();
        if (_segmentation is not { } cached || cached.Key != key)
        {
            Segmentation fresh;
            if (config.Clustering == Clustering.Watershed)
            {
                var context = new PipelineContext(cancel, onProgress);
                context.Check();
                fresh = Segment(config, pipeline);
                context.Check();
                context.Report(Phase.Segment, 1f);
            }
            else fresh = pipeline.SegmentWithProgress(_image, cancel, onProgress);
            _segmentation = (key, fresh);
        }
        return pipeline.FinishWithProgress(_segmentation.Value.Value, cancel, onProgress);
    }

    /// <summary>Drop both caches, forcing the next render to segment the source again.</summary>
    public void Invalidate()
    {
        _segmentation = null;
        _watershed = null;
    }

    private Segmentation Segment(Config config, Pipeline pipeline)
    {
        if (config.Clustering != Clustering.Watershed) return pipeline.Segment(_image);
        _watershed ??= WatershedHierarchy.Build(_image);
        return _watershed.Cut(_image, config.WatershedDetail, checked((int)config.SpeckleArea));
    }

    private static ColorImage Copy(ColorImage source)
    {
        var copy = new ColorImage(source.Width, source.Height);
        for (int y = 0; y < source.Height; y++)
            for (int x = 0; x < source.Width; x++) copy.SetPixel(x, y, source.GetPixel(x, y));
        return copy;
    }
}
