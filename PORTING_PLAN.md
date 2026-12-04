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
The 1.0.0 tree contains a root LICENSE with MIT terms. Workspace package metadata declares MIT OR Apache-2.0, while this tag has MIT license text at the root. Record both facts for review. Do not choose a target license or copy notices until the metadata/file relationship and applicable upstream attribution are reviewed. Dependencies need separate review; this is not a legal conclusion.

## Proposed C# structure
- src/VTracer/: public configuration, pipeline contracts, intermediate representations, stages, and errors.
- tests/VTracer.Tests/: behavioral tests, fixtures, and SVG/render comparisons.
- docs/: architecture map, parity decisions, and baseline notes.
- VTracer.sln: library and test projects.

## Milestones
1. Inventory public API, modules, fixtures, and licensing/attribution.
2. Design the C# API and map each pipeline stage and extensibility contract.
3. Port data models and deterministic stages with focused parity tests.
4. Port segmentation/composition, curve fitting, optimization, and SVG output.
5. Compare C# behavior to Rust expectations and document intentional differences.

## First-phase non-goals
No C# implementation yet; no CLI, Python, Node, or web wrapper; no image decoding; no redesign or optimization; no license choice before review; no upstream changes.
## QA approach

Use the matching Rust release tests as behavioral reference while porting. Translate test intent and fixtures into C# tests, preserve edge cases, and compare numeric or geometric outputs with explicit, source-informed tolerances. Keep C# tests separate from the Rust suite; passing Rust tests alone does not establish C# parity.


## License readiness proposal

Working profile: MIT OR Apache-2.0, matching the pinned VTracer workspace declaration inherited by the core crate. The pinned root LICENSE contains MIT text, but no core LICENSE-APACHE; the Apache text is webapp-scoped. Follow the manifest's declared dual profile and include the standard Apache-2.0 text with the root MIT text in target notice materials; document the source packaging gap. Preserve applicable notices for the VisionCortex, flo_curves 0.8.0, and roots 0.0.8 dependency chain.
Pinned evidence: [workspace manifest](https://github.com/visioncortex/vtracer/blob/f045d9e93ad89cbd0339d998a5337d3c8d937a75/Cargo.toml), [core crate manifest](https://github.com/visioncortex/vtracer/blob/f045d9e93ad89cbd0339d998a5337d3c8d937a75/crates/vtracer/Cargo.toml), [root MIT text](https://github.com/visioncortex/vtracer/blob/f045d9e93ad89cbd0339d998a5337d3c8d937a75/LICENSE). Cargo's SPDX expression semantics are documented [here](https://doc.rust-lang.org/cargo/reference/manifest.html#the-license-and-license-file-fields). This is a proposal, not a legal conclusion.
