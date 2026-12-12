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
VTracer directly uses flo_curves 0.8.0. VisionCortex 0.9.3 in the same stack uses flo_curves 0.3.1, which depends on roots 0.0.6; flo_curves 0.8.0 uses roots 0.0.8. Keep both curve and root baselines distinct pending API and behavior comparison.

## Licensing and attribution
The target applies MIT OR Apache-2.0, following the pinned VTracer workspace declaration inherited by the core crate. The pinned root contains MIT text but no core LICENSE-APACHE; this target includes the standard Apache-2.0 text and records that source packaging gap. The dependency graph's separate notices and version duplication are documented in THIRD_PARTY_NOTICES.md.

## Proposed C# structure
## Proposed C# structure
- src/VTracer/: public configuration, pipeline contracts, intermediate representations, stages, and errors.
- tests/VTracer.Tests/: behavioral tests, fixtures, and SVG/render comparisons.
- docs/: architecture map, parity decisions, and baseline notes.
- VTracer.sln: library and test projects.

## Milestones
1. [x] Inventory public API, modules, fixtures, and licensing/attribution.
2. [x] Map core public contracts and dependency boundary; use VisionCortex 0.9.3 types for image, color, and point geometry. flo_curves 0.8.0 remains the direct VTracer curve-fitting dependency while VisionCortex carries its own flo_curves 0.3.1 behavior.
3. [in progress] Port data models and deterministic stages with focused parity tests. Implemented slices add configuration/presets and segment keys, the segmentation/vector IR, fixed/adaptive binary and hierarchical color-cluster frontends, identity/fixed-palette/adjacent-layer color fitters, direct flo_curves curve simplification, coordinate quantization and geometry cleanup, cancellation/progress contracts, SVG serialization, and end-to-end stacked pixel/polygon/spline paths with separate segment/finish entry points.
4. Port segmentation/composition, curve fitting, optimization, and SVG output.
5. Compare C# behavior to Rust expectations and document intentional differences.

## First-phase non-goals
No CLI, Python, Node, or web wrapper; no image decoding; no redesign or unrelated optimization; no additional license changes without source and attribution review; no upstream changes.
## QA approach

Use the matching Rust release tests as behavioral reference while porting. Translate test intent and fixtures into C# tests, preserve edge cases, and compare numeric or geometric outputs with explicit, source-informed tolerances. Keep C# tests separate from the Rust suite; passing Rust tests alone does not establish C# parity.

## Current implementation status

The initial .NET solution and test project are present. Configuration defaults/presets/segment keys, the public segmentation and vector IR, fixed/adaptive binary and hierarchical color-cluster frontends, identity/fixed-palette/adjacent-layer color fitters, direct flo_curves curve simplification, quantization and cleanup optimizers, SVG path encoding, cancellation/progress contracts, and end-to-end stacked pixel/polygon/spline paths are implemented. Automatic palette selection, watershed clustering, and mosaic composition remain pending. All 32 authored C# tests passed in a temporary validation project that compiled the VTracer sources against the existing VisionCortex and flo_curves assemblies. The standard project restore/build remains blocked by the sibling VisionCortex checkout: its untracked `ShapeEncoding.cs` has an invalid semicolon after the `Seq` accessor (CS1597 at line 15), and restore attempts to write into its read-only `obj` directory. That checkout and the temporary validation project were not changed or retained.


## License and notice files applied

Applied profile: MIT OR Apache-2.0. The repository now contains LICENSE and THIRD_PARTY_NOTICES.md, plus LICENSE-MIT and LICENSE-APACHE. The notice file records the pinned source evidence and third-party material that must be carried forward. No C# implementation has been added.
