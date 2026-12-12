# vtracer-dotnet

Independent C# porting project for [the upstream Rust repository](https://github.com/visioncortex/vtracer).

The C# port targets VTracer 1.0.0 at commit `f045d9e93ad89cbd0339d998a5337d3c8d937a75`. It currently supports end-to-end stacked pipelines with binary, hierarchical color-cluster, and watershed segmentation; fixed/adaptive thresholding; pixel/polygon/spline contours; fixed palettes and automatic palette reduction from visible layer interiors; direct `flo_curves` curve simplification; coordinate quantization and cleanup; reusable interactive sessions; cancellation/progress; and compact SVG serialization. Mosaic composition and remaining parity details are being ported incrementally; thin-mark ink pooling in automatic palette selection remains pending.

The library currently references the sibling [VisionCortex .NET port](../visioncortex-dotnet/src/VisionCortex/VisionCortex.csproj) for image, color, and geometry primitives. License profile: MIT OR Apache-2.0. See [LICENSE](LICENSE), [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md), and [PORTING_PLAN.md](PORTING_PLAN.md).
