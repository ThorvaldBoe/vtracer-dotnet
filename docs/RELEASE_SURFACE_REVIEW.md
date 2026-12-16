# Release surface review

Review date: 2026-12-15  
Scope: prepare the four .NET packages for a future release. This review does not publish packages or establish a stable API commitment.

## Public API and compatibility

| Package | Reviewed consumer surface | Compatibility and scope |
|---|---|---|
| Roots.NET | Versioned `Roots.V0_0_6` and `Roots.V0_0_8` analytical/numerical APIs; the public `Roots<T>` result exposes sorted roots through `Values`. The baseline comparison and Rust-test map cover source distinctions. | Keep baseline-specific behavior separate. Broader API and numerical details are documented in the project audit files. |
| FloCurves.NET | Versioned `FloCurves.V0_3_1` and `FloCurves.V0_8_0` surfaces, plus `FloCurves.V0_8_1.Bezier.CurveFitting` for the shared consumer fitter. The repository contains versioned public-surface inventories and method-level parity notes. | Published 0.8.1 is the consumer target for VTracer and VisionCortex. Broad upstream parity is intentionally paused; known gaps and source provenance remain documented. |
| VisionCortex.NET | The module-by-module Rust-to-C# mapping and public declarations are recorded in `docs/PUBLIC_API_AUDIT.md`; the VTracer-specific surface is separately mapped. | The VTracer-required surface is implemented. Broader parity remains paused. The package consumes FloCurves.NET through NuGet. |
| VTracer.NET | The documented user path is `Config` → `Build()` → `Pipeline.ToSvg(ColorImage)`; `Pipeline` also exposes segmentation/finish, progress, and cancellation, while `Session` supports reusable segmentation. The public README now shows the basic conversion path. | Input is decoded RGBA pixel data; file decoding belongs to the caller. Extension points for frontends, fitters, curve passes, and optimizer passes remain public. |

All four packages target .NET 10 only. The coordinated package version is `0.1.0-preview.1`; the preview surface may still evolve. The package READMEs describe the target framework, installation reference, a small usage example, source/API documentation, and license information. The examples are written against the actual package APIs.

## Package metadata, dependency, and notice review

| Package | License expression | Package dependencies | Required package contents |
|---|---|---|---|
| Roots.NET | `BSD-2-Clause AND MIT` | None | README, third-party notices, BSD license, and the separate Brent MIT license |
| FloCurves.NET | `Apache-2.0 AND BSD-2-Clause` | None | README, third-party notices, Apache license, and BSD-2-Clause roots notice for adapted root-solving routines |
| VisionCortex.NET | `MIT OR Apache-2.0` | FloCurves.NET `0.1.0-preview.1` | README, third-party notices, and both license texts |
| VTracer.NET | `MIT OR Apache-2.0` | VisionCortex.NET and FloCurves.NET `0.1.0-preview.1` | README, third-party notices, and both license texts |

The package projects set package ID/version, description, authors, repository URL, license expression, and `PackageReadmeFile`. The VTracer package audit script inspects each generated `.nupkg` and checks its ID/version, `net10.0` assembly, dependencies, license expression, repository metadata, README, required licenses, and third-party notices.

The first archive inspection found that FloCurves.NET's package omitted the separate BSD-2-Clause license text referenced by its notice inventory. The FloCurves package project now packs that file, the package license expression includes both Apache-2.0 and BSD-2-Clause, and the archive audit makes the license inclusion a required check.

## Examples and end-to-end validation

The four README quick-start examples were combined in a temporary consumer project. It restored from only the local package feed using an isolated package cache, built with zero warnings and errors, and ran successfully: the root solver returned 1 and 2, Flow Curves fit two cubics, VisionCortex emitted a closed boundary, and VTracer produced an SVG.

The merged [`NuGet package chain` workflow run 10](https://github.com/ThorvaldBoe/vtracer-dotnet/actions/runs/49414700729) passed on `main` after the README, package audit, and compound-license changes. It rebuilt the feed and clean consumer, verified all four package archives, and passed the Release suites: Roots 29/29, Flow Curves 1,969/1,969, VisionCortex 299/299, and VTracer 105/105.

## Release boundaries

The coordinated `0.1.0-preview.1` packages are published on NuGet.org and a fresh public-feed consumer passed after indexing. Stable-version selection and any prefix reservation remain future decisions. See [the release record](PREVIEW_RELEASE.md). Full FloCurves/VisionCortex parity is not a release prerequisite for the current VTracer-required surface; the known scope and remaining parity work stay visible in the linked porting plans.
