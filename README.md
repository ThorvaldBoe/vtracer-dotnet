# vtracer-dotnet

Independent C# porting project for [the upstream Rust repository](https://github.com/visioncortex/vtracer).

The C# port targets VTracer 1.0.0 at commit `f045d9e93ad89cbd0339d998a5337d3c8d937a75`. The initial implementation includes VTracer configuration and presets, segmentation and vector document models, the fixed/adaptive binary frontend, shared cancellation/progress contracts, and compact SVG serialization. The remaining pipeline stages are being ported incrementally.

The library currently references the sibling [VisionCortex .NET port](../visioncortex-dotnet/src/VisionCortex/VisionCortex.csproj) for image, color, and geometry primitives. License profile: MIT OR Apache-2.0. See [LICENSE](LICENSE), [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md), and [PORTING_PLAN.md](PORTING_PLAN.md).
