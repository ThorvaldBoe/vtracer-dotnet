# Third-party notices and dependency provenance

This repository is the independent C# port of [VTracer](https://github.com/visioncortex/vtracer), baseline 1.0.0 at commit f045d9e93ad89cbd0339d998a5337d3c8d937a75. The NuGet package depends on VisionCortex.NET and FloCurves.NET for shared geometry and curve fitting. No Rust implementation source is copied into this repository. This inventory records source provenance and the dependency chain; update it if the port or bundled components change.

## Upstream dependency chain

| Component | Rust baseline and source | Declared license | Relationship and target notice |
|---|---|---|---|
| VisionCortex | 0.9.3, commit 0062088c89645aac76c00e066deb7e8f53980dd7 ([source](https://github.com/visioncortex/visioncortex/tree/0062088c89645aac76c00e066deb7e8f53980dd7)) | MIT OR Apache-2.0 | Direct dependency; its third-party notices are in [visioncortex-dotnet](https://github.com/ThorvaldBoe/visioncortex-dotnet/blob/main/THIRD_PARTY_NOTICES.md). |
| flo_curves | 0.8.0, commit 59e235e20cf1d2de919d257a9eead53f49671128 ([source](https://github.com/Logicalshift/flo_curves/tree/59e235e20cf1d2de919d257a9eead53f49671128)) | Apache-2.0 | Pinned VTracer 1.0.0 Rust dependency and parity baseline. The harmonized .NET consumer uses the 0.8.1 fitter surface below. |
| flo_curves | 0.8.1, release commit 1f21e6b525269d2538cea351003df8adca6caf3f ([source](https://github.com/Logicalshift/flo_curves/tree/1f21e6b525269d2538cea351003df8adca6caf3f)) | Apache-2.0 | Selected common .NET fitting API for VisionCortex and VTracer; license text is in [flo-curves-dotnet](https://github.com/ThorvaldBoe/flo-curves-dotnet/blob/main/LICENSE). |
| roots | 0.0.8, commit 3caf9740f66aa213468136dea7a59d04a33cc0a7 ([source](https://github.com/vorot/roots/tree/3caf9740f66aa213468136dea7a59d04a33cc0a7)) | BSD-2-Clause | Transitive through the pinned flo_curves 0.8.0 baseline and the selected 0.8.1 release; license text is in [roots-dotnet](https://github.com/ThorvaldBoe/roots-dotnet/blob/main/LICENSE). |
| flo_curves | 0.3.1, commit fccd933942532562557be2a61a706ebc0a1f1888 ([source](https://github.com/Logicalshift/flo_curves/tree/fccd933942532562557be2a61a706ebc0a1f1888)) | Apache-2.0 | Pinned VisionCortex 0.9.3 Rust dependency and parity baseline; the published package file listing contains no bundled LICENSE file. |
| roots | 0.0.6, commit d086482984f5cf6704130aa181ba4efaf87dadb5 ([source](https://github.com/vorot/roots/tree/d086482984f5cf6704130aa181ba4efaf87dadb5)) | BSD-2-Clause | Transitive through the pinned VisionCortex 0.9.3 -> flo_curves 0.3.1 Rust dependency. |

## Test-only rendering and upstream fixtures

The test project uses Svg.Skia 5.2.1 and SkiaSharp.NativeAssets.Win32 4.148.0 (MIT) to render SVG snapshots; these are development-only dependencies and are not referenced by the VTracer library. `tests/VTracer.Tests/Fixtures/UpstreamVTracer1.0.0/` contains 17 generated SVG golden outputs copied from `visioncortex/vtracer` tag 1.0.0, commit `f045d9e93ad89cbd0339d998a5337d3c8d937a75`, under `crates/vtracer/tests/goldens/`. The upstream workspace declares MIT OR Apache-2.0; its root MIT notice is retained in [LICENSE-MIT](LICENSE-MIT). These are generated test snapshots; no Rust implementation source is included.

The original Rust version split is retained above for provenance and parity references. The harmonized .NET stack uses the published flo_curves 0.8.1 fitting surface and roots 0.0.8; it does not preserve duplicate .NET APIs solely to mirror the source split.

The Rust dependency sources are separate projects, not vendored into this target at this stage. In any aggregate distribution, ship or link the notices for the dependency packages actually included. The eight VisionCortex third-party attributions and source-module mappings are recorded in the VisionCortex target's notice file.
