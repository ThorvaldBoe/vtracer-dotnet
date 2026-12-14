# vtracer-dotnet

Independent C# port of [the upstream Rust repository](https://github.com/visioncortex/vtracer).

The C# port targets VTracer 1.0.0 at commit `f045d9e93ad89cbd0339d998a5337d3c8d937a75`. It supports end-to-end stacked and cutout pipelines with binary, hierarchical color-cluster, and watershed segmentation; fixed/adaptive thresholding; pixel/polygon/spline contours; fixed palettes and automatic palette reduction with pooled thin-mark inks; direct `flo_curves` curve simplification; coordinate quantization and cleanup; reusable interactive sessions; cancellation/progress; and compact SVG serialization. C# tests cover every pinned Rust test module's behavior, render all 17 upstream SVG snapshots, and check stacked/cutout raster equivalence and seam behavior. All 105 .NET tests pass; the pinned Rust suite passes all 87 unit/integration tests and 3 doctests.

The library currently references the sibling [VisionCortex .NET port](../visioncortex-dotnet/src/VisionCortex/VisionCortex.csproj) for image, color, and geometry primitives. License profile: MIT OR Apache-2.0. See [LICENSE](LICENSE), [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md), and [PORTING_PLAN.md](PORTING_PLAN.md).
