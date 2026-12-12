using VisionCortex;

namespace VTracer;

/// <summary>Fitted geometry for one shared mosaic boundary.</summary>
public abstract record FittedGeometry
{
    /// <summary>Polyline points in traversal order; open-segment endpoints must remain pinned.</summary>
    public sealed record Polyline(PointF64[] Points) : FittedGeometry;

    /// <summary>Cubic chain in traversal order; adjacent curves share endpoints.</summary>
    public sealed record Beziers(PointF64[][] Curves) : FittedGeometry;
}

/// <summary>Fits shared cutout boundaries once so both adjacent regions reuse identical geometry.</summary>
public interface IMosaicSegmentFitter
{
    FittedGeometry FitOpen(BoundarySegment segment);
    FittedGeometry FitRing(BoundarySegment segment);
}
