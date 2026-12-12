# Third-party notices and dependency provenance

This repository is the independent C# port target for [VTracer](https://github.com/visioncortex/vtracer), baseline 1.0.0 at commit f045d9e93ad89cbd0339d998a5337d3c8d937a75. The port has begun and currently references the sibling VisionCortex .NET project for shared value types; no Rust source is copied into this repository. This inventory records source provenance and the dependency chain; update it as ported or bundled components are selected.

## Upstream dependency chain

| Component | Rust baseline and source | Declared license | Relationship and target notice |
|---|---|---|---|
| VisionCortex | 0.9.3, commit 0062088c89645aac76c00e066deb7e8f53980dd7 ([source](https://github.com/visioncortex/visioncortex/tree/0062088c89645aac76c00e066deb7e8f53980dd7)) | MIT OR Apache-2.0 | Direct dependency; its third-party notices are in [visioncortex-dotnet](https://github.com/ThorvaldBoe/visioncortex-dotnet/blob/main/THIRD_PARTY_NOTICES.md). |
| flo_curves | 0.8.0, commit 59e235e20cf1d2de919d257a9eead53f49671128 ([source](https://github.com/Logicalshift/flo_curves/tree/59e235e20cf1d2de919d257a9eead53f49671128)) | Apache-2.0 | Direct dependency; license text is in [flo-curves-dotnet](https://github.com/ThorvaldBoe/flo-curves-dotnet/blob/main/LICENSE). |
| roots | 0.0.8, commit 3caf9740f66aa213468136dea7a59d04a33cc0a7 ([source](https://github.com/vorot/roots/tree/3caf9740f66aa213468136dea7a59d04a33cc0a7)) | BSD-2-Clause | Transitive through flo_curves 0.8.0; license text is in [roots-dotnet](https://github.com/ThorvaldBoe/roots-dotnet/blob/main/LICENSE). |
| flo_curves | 0.3.1, commit fccd933942532562557be2a61a706ebc0a1f1888 ([source](https://github.com/Logicalshift/flo_curves/tree/fccd933942532562557be2a61a706ebc0a1f1888)) | Apache-2.0 | Used by VisionCortex; the published package file listing contains no bundled LICENSE file. |
| roots | 0.0.6, commit d086482984f5cf6704130aa181ba4efaf87dadb5 ([source](https://github.com/vorot/roots/tree/d086482984f5cf6704130aa181ba4efaf87dadb5)) | BSD-2-Clause | Transitive through VisionCortex -> flo_curves 0.3.1. |

## Test-only rendering and upstream fixtures

The test project uses Svg.Skia 5.2.1 and SkiaSharp.NativeAssets.Win32 4.148.0 (MIT) to render SVG snapshots; these are development-only dependencies and are not referenced by the VTracer library. `tests/VTracer.Tests/Fixtures/UpstreamVTracer1.0.0/` contains 17 generated SVG golden outputs copied from `visioncortex/vtracer` tag 1.0.0, commit `f045d9e93ad89cbd0339d998a5337d3c8d937a75`, under `crates/vtracer/tests/goldens/`. The upstream workspace declares MIT OR Apache-2.0; its root MIT notice is retained in [LICENSE-MIT](LICENSE-MIT). These are generated test snapshots; no Rust implementation source is included.

Keep flo_curves 0.3.1 / roots 0.0.6 distinct from flo_curves 0.8.0 / roots 0.0.8. Do not collapse versions before reviewing API and behavior.

The Rust dependency sources are separate projects, not vendored into this target at this stage. In any aggregate distribution, ship or link the notices for the dependency packages actually included. The eight VisionCortex third-party attributions and source-module mappings are recorded in the VisionCortex target's notice file.
