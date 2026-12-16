# VTracer C# Porting Plan

Upstream: [visioncortex/vtracer](https://github.com/visioncortex/vtracer)  
Baseline: release tag 1.0.0, commit f045d9e93ad89cbd0339d998a5337d3c8d937a75.

## Responsibilities and modules
VTracer converts decoded raster color images into SVG through a staged, extensible pipeline. The core has color fitting, composition, configuration, errors, curve fitting, frontends, intermediate representations, mosaic composition, optimization, pipeline orchestration, progress, cached sessions, geometry simplification, and SVG serialization. Image decoding belongs to wrappers, not the core library.

## Initial source scope
Original supplied snapshot (counting method unspecified): 3,900 production LOC, 2,653 test LOC, 87 tests.

Rechecked Rust source inventory at the pinned tag using raw physical line counts:

| Source area | Rust files | Physical lines |
|---|---:|---:|
| `crates/vtracer/src/` | 29 | 6,420 |
| `crates/vtracer/tests/` | 11 | 2,313 |

The static test-attribute count for the library crate is 87 (31 under `src/`, 56 under `tests/`). Physical lines include blank lines, comments, documentation, and inline unit tests; this is a transparent file-line inventory, not normalized production/test SLOC. Test attributes were counted statically; the Rust suite was not run. Six additional test attributes in other workspace crates are outside this library scope.

Use the Rust tests as behavioral QA: preserve segmentation, color, geometry, and output edge cases; port fixtures and assertions; compare SVG structure and rendered results where applicable; set explicit image and numeric tolerances. The matching suite guides port parity but is not proof of C# correctness.

## Dependencies and duplicated versions
Pinned Rust sources remain flo_curves 0.8.0 for VTracer and flo_curves 0.3.1 / roots 0.0.6 for VisionCortex. The harmonized .NET stack selects the published flo_curves 0.8.1 fitting surface and roots 0.0.8; retain the original source pins as provenance and behavioral reference, not as a requirement to keep duplicated .NET dependency surfaces.

## Cross-project roadmap

This section is the high-level roadmap for the four .NET repositories. Each repository's `PORTING_PLAN.md` remains the detailed record of its source baseline, API coverage, parity evidence, and open technical issues. Update this roadmap when a phase changes state or the dependency/runtime direction changes.

| Phase | Status | Exit condition |
|---|---|---|
| 1. Pin upstream baselines, map dependency surfaces, and record licenses/notices | Complete for the current port scope; keep records current as code is added | Every ported component has an identified source version/commit and its applicable notices are represented in the distribution plan |
| 2. Complete Roots.NET for the dependency surface | Complete per project status | Both versioned APIs needed by the stack are available and their source-derived checks pass |
| 3. Complete Flow Curves.NET for the VisionCortex/VTracer consumer scope | Complete for the shared 0.8.1 consumer surface; full upstream parity is paused | The fitter API required by both consumers is available through the published 0.8.1 surface; simplify legacy versioned APIs only where consumer compatibility evidence supports it |
| 4. Finish VisionCortex.NET | Paused beyond the VTracer-required surface | Implement and validate additional VisionCortex modules only when they are needed by the dependency migration, VTracer, or a separately prioritized release goal; broad upstream parity is deferred |
| 5. Finish VTracer.NET against the harmonized dependency stack | Complete; .NET 10 port and major performance milestone reached | VTracer pipeline stages are implemented and validated against its pinned Rust baseline; the combined .NET 10 package consumer builds with the harmonized dependencies and its critical performance issue is fixed |
| 6. Harmonize the Flow Curves dependency used by VisionCortex.NET and VTracer.NET | Complete; published flo_curves 0.8.1 is shared by both consumers | Use the 0.8.1 API in VTracer and VisionCortex's consumer-required fitter; preserve the pinned Rust 0.8.0 / 0.3.1 provenance separately, simplify obsolete versioned APIs and Roots dependencies where safe, update notices, and validate both consumers and performance-sensitive workloads together |
| 7. Move the .NET projects from .NET 8 to .NET 10 | Complete; all four library/test projects target .NET 10 and their Release suites pass | All four solutions target the selected .NET 10 target framework and their documented validation passes |
| 8. Package and consume the libraries through NuGet | Complete; four coordinated local preview packages are consumed through `PackageReference` | Build Roots.NET, FloCurves.NET, VisionCortex.NET, and VTracer.NET packages; replace cross-repository project/assembly references with package references; verify package metadata, transitive versions, license/notice inclusion, and a clean consumer from the local feed. The merged `NuGet package chain` workflow passes on `main`. Public publishing remains part of the separate release decision in phase 9 |
| 9. Prepare the release surface | Complete; coordinated preview packages are published | Review each public API scope and its known limits; provide and compile package examples; verify license/notice metadata and actual `.nupkg` contents; confirm the clean consumer and end-to-end CI pass. Stable release and prefix reservation remain separate decisions; see [the release-surface review](docs/RELEASE_SURFACE_REVIEW.md) |
| 10. Build a browser-based VTracer test app | Complete; local VTracer Studio is implemented and validated | Run locally, load an image, set conversion options, convert with VTracer, inspect the SVG preview, and download the SVG. The ASP.NET Core app serves its small static UI and API together for later website adaptation. |

The first combined VTracer build is complete, and the latest milestone includes a major performance fix. Published flo_curves 0.8.1 is selected as the common .NET target at release commit `1f21e6b525269d2538cea351003df8adca6caf3f`. Its consumer-relevant fitter changes increase the iteration budget, repeat Newton reparameterization with an early-stop condition, clamp fitted parameters, and add predicted-t support; these changes affect fitted output and are applied to the consumer-required surface. VTracer's direct cubic fitting call and VisionCortex's two consumer callsites use `FloCurves.V0_8_1.Bezier.CurveFitting`. Full upstream parity work in Flow Curves and VisionCortex is paused; resume it only when it blocks a required consumer capability or is explicitly prioritized. Keep the original pinned Rust versions as source and parity evidence, and carry the 0.8.1 Apache-2.0 provenance in the dependency notices.

Cross-project decisions to preserve:
- Keep pinned Rust versions as source-provenance records, but do not preserve duplicate .NET APIs or dependency versions solely to mirror the Rust version split.
- Use published flo_curves 0.8.1 (release commit `1f21e6b525269d2538cea351003df8adca6caf3f`) as the common .NET target; keep pinned Rust 0.8.0 and VisionCortex 0.3.1 / roots 0.0.6 records for source provenance and baseline evidence.
- Simplify or remove obsolete versioned .NET API surfaces, including Roots wrappers where safe; retain source provenance and required notices for adapted code.
- Treat a dependency-version change as both an API and behavior migration; update the project reference, parity evidence, source provenance, and third-party notices together.
- Keep .NET 10 as a separate migration after the first complete stack build so failures remain attributable to one change at a time.

## Licensing and attribution
The target applies MIT OR Apache-2.0, following the pinned VTracer workspace declaration inherited by the core crate. The pinned root contains MIT text but no core LICENSE-APACHE; this target includes the standard Apache-2.0 text and records that source packaging gap. The dependency graph's separate notices and version duplication are documented in THIRD_PARTY_NOTICES.md.

## Proposed C# structure
- src/VTracer/: public configuration, pipeline contracts, intermediate representations, stages, and errors.
- tests/VTracer.Tests/: behavioral tests, fixtures, and SVG/render comparisons.
- docs/: architecture map, parity decisions, and baseline notes.
- VTracer.sln: library and test projects.

## Milestones
1. [x] Inventory public API, modules, fixtures, and licensing/attribution.
2. [x] Map core public contracts and dependency boundary; use VisionCortex 0.9.3 types for image, color, and point geometry. The pinned Rust baselines use flo_curves 0.8.0 for VTracer 1.0.0 and 0.3.1 for VisionCortex 0.9.3; both harmonized .NET consumers use the shared flo_curves 0.8.1 fitting API.
3. [x] Port data models and deterministic stages with focused parity tests: configuration/presets and segment keys, the segmentation/vector IR, fixed/adaptive binary, hierarchical color-cluster and watershed frontends, color fitters, direct flo_curves curve simplification, coordinate quantization and geometry cleanup, cancellation/progress contracts, cached sessions, and SVG serialization.
4. [x] Port segmentation/composition, curve fitting, optimization, and SVG output, including end-to-end stacked and cutout pixel/polygon/spline paths, injectable pipeline stages, and separate segment/finish entry points.
5. [x] Compare C# behavior to Rust expectations. Every pinned Rust test module has C# behavioral coverage; all 17 upstream golden outputs pass rendered comparisons, all 105 C# tests pass, and all 87 pinned Rust unit/integration tests plus 3 doctests pass. Differences and out-of-scope wrappers are recorded above.

## First-phase non-goals
No CLI, Python, Node, or web wrapper; no image decoding; no redesign or unrelated optimization; no additional license changes without source and attribution review; no upstream changes.
## QA approach

Use the matching Rust release tests as behavioral reference while porting. Translate test intent and fixtures into C# tests, preserve edge cases, and compare numeric or geometric outputs with explicit, source-informed tolerances. Keep C# tests separate from the Rust suite; passing Rust tests alone does not establish C# parity. The locked Rust suite was run from the pinned upstream checkout with Cargo output directed into a temporary target-local build directory: all 87 unit/integration tests and all 3 doctests passed. The target-local build directory was removed afterward, and the upstream checkout remained clean.

## Current implementation status

The initial .NET solution and test project are present. Configuration defaults/presets/segment keys, the public segmentation and vector IR, fixed/adaptive binary, hierarchical color-cluster, and watershed frontends, identity/fixed/automatic-palette/adjacent-layer color fitters, direct flo_curves curve simplification, quantization and cleanup optimizers, SVG path encoding, cancellation/progress contracts, cached interactive sessions, injectable region and mosaic segment curve fitting, and end-to-end stacked and cutout pixel/polygon/spline paths are implemented. Cutout composition flattens the visible layer partition, builds a shared boundary graph, and fits each common boundary once before composing closed region paths. Automatic palette selection votes for visible interior fills and pools thin-mark inks using cross-section backgrounds and histogram peaks. The watershed port builds a deterministic minimum spanning tree with volume persistence, supports cached detail cuts, performs mixture-gated boundary snapping, repairs small detached fragments, absorbs undersized regions, and emits a bounded stack of ancestor layers. At the initial project-reference checkpoint, all 105 authored C# tests passed against the sibling VisionCortex and flo_curves targets. After the NuGet migration, the merged `NuGet package chain` workflow validates the packaged stack on `main` and passes the four Release suites. Coverage includes custom frontend/color-fitter/curve-pass composition in a hand-built pipeline; ink-support thresholds, fill-before-ink palette slot ordering, repeated blend rejection, thin-stroke support thresholds, and palette budgets; noisy watershed edges, genuine color notches preserved during boundary snapping, speckle-sized detached patches, deterministic watershed segmentation, single and nested rings, holes, checkerboards, fixed-threshold monotonicity, adaptive thresholding under uneven lighting, T-junction and degree-four pinch topology, disconnected and diagonal regions, uncovered outside pixels, randomized small-map cutout cases with pixel-center raster checks, monotone watershed recuts, area absorption, thin rows/columns, session parameter walks against one-shot rendering, monotone progress and callback cancellation, stacked/cutout interior equivalence across fit modes, backdrop show-through checks, optimization-level output-size checks, injected region and mosaic fitter dispatch, relative and absolute SVG path behavior across holes, spline simplification and anchor bounds, curve-pass corner/arc/ring invariants, mosaic color unions with area-weighted running means, outside and nonadjacent region separation, cutout gradient aggregation, pinned spline junctions, and rendered comparisons against all 17 pinned upstream golden SVGs. The golden comparisons exposed and drove fixes for disconnected contours after palette unions and missing staircase reduction in mosaic spline fitting; the progress checks also prompted monotone clamping around the VisionCortex progress estimate. Every pinned Rust test module now has corresponding C# behavioral coverage; the suites are not one-to-one because several Rust fixtures share C# cases and the C# suite adds extra edge-case checks. The complete pinned Rust suite also passes: 87 unit/integration tests and 3 doctests. At the initial .NET 8 checkpoint, the standard solution restore, build, and test passed against the sibling VisionCortex and flo_curves project checkouts; that run changed no sibling source files.


## .NET 10 migration — 2026-12-14

All library and test projects in Roots, Flow Curves, VisionCortex, and VTracer target `net10.0`; the local VTracer web app also targets `net10.0`. The package-chain workflow builds all four packages from the coordinated repositories and validates them together on `main`. It also runs Release suites for Roots (29/29), Flow Curves (1,969/1,969), VisionCortex (299/299), and VTracer (105/105).

## License and notice files applied

Applied profile: MIT OR Apache-2.0. The repository contains LICENSE and THIRD_PARTY_NOTICES.md, plus LICENSE-MIT and LICENSE-APACHE. The notice file records the pinned source evidence and third-party material that must be carried forward; update it when the implemented dependency stack changes.

## NuGet preview packaging — 2026-12-14

The first package pass uses `Roots.NET`, `FloCurves.NET`, `VisionCortex.NET`, and `VTracer.NET` at the coordinated development version `0.1.0-preview.1`. Packages are built to a local feed for validation; no package has been published. VisionCortex consumes FloCurves.NET, while VTracer consumes VisionCortex.NET and FloCurves.NET. The VTracer web app is switched to consume VTracer.NET. Each package carries its repository README, license texts, and `THIRD_PARTY_NOTICES.md`; each uses license metadata matching its own repository's license findings. The four Release suites pass (29, 1,969, 299, and 105 tests respectively), and a fresh-cache consumer restored solely from the local feed and converted an image to SVG. The `NuGet package chain` workflow bootstraps the feed from the three dependency repositories before testing and uses the coordinated package branches for pull request validation. See `docs/NUGET_PACKAGING.md` for local feed setup and validation steps.

## Local VTracer Studio — 2026-12-16

The .NET 10 web app consumes the VTracer.NET preview package and serves its UI and trace API locally. The source picker and drag-and-drop use the same image decoder as the bundled sample. The UI exposes trace options, progress, SVG preview, and download. See [Studio instructions](apps/VTracer.Web/README.md).

The Release build passed with no warnings or errors. In desktop Chrome, the bundled PNG was placed through the file input change handler, Polygon mode was selected, conversion completed, the 128 × 128 SVG preview rendered, and the downloaded SVG contained vector paths. Chrome automation could not operate the native file chooser; the standard picker remains available for manual selection. Public hosting requires a separate deployment decision.

## Public preview release — 2026-12-16

The four .NET 10 packages at `0.1.0-preview.1` were pushed to NuGet.org through the scoped trusted publisher. The [publishing run](https://github.com/ThorvaldBoe/vtracer-dotnet/actions/runs/49904477244) confirmed all four pushes. Its immediate restore check ran before indexing finished; a later isolated NuGet.org-only restore and SVG conversion passed. See [the release record](docs/PREVIEW_RELEASE.md).
