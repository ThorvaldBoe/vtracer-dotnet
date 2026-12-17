# VTracer.NET and Rust 1.0.0 vectorization audit

This report records the original baseline. Subsequent fixes and measured gates are documented in [STABILIZATION.md](../docs/STABILIZATION.md).

## Findings

The .NET port closely matches Rust on many flat images and stacked spline traces. Both preserve the main shapes in the logo, ring, checkerboard and illustration. Neither is an ideal vectorizer for smooth gradients, translucent artwork, or thin diagonal strokes. The largest differences occur in cutout polygon mode. .NET retains more source coverage on the tested photographs and thin grid, but emits substantially more line commands. Rust's smaller output has visible gaps in those cases.

The .NET implementation is slower in most measured jobs. Across 207 configurations, the median of the paired trace-time ratios was **1.39× Rust**, with .NET slower in 171 jobs. The geometric mean was 1.46×. These are descriptive results from one machine and three measured repetitions per job. Small differences on submillisecond cases are noisy.

No production algorithms or upstream Rust files were changed. No earlier .NET version was measured, so the audit cannot establish a historical regression. It does establish specific divergences from the pinned Rust behavior.

## Evidence

| Case | .NET | Rust | Interpretation |
| --- | --- | --- | --- |
| [Tiny cutout polygon](results/sheets/color-cutout-polygon-5.png) | MAE 0.00, 98 commands | MAE 5.44, 22 commands | .NET preserves the lattice diamond; Rust smooths it. |
| [Thin cutout polygon](results/focus/thin-color-cutout-polygon.png) | MAE 2.22, alpha error 0.00 | MAE 8.38, alpha error 37.07 | Rust has visible transparent gaps; .NET retains more grid lines. |
| [Forest cutout polygon](results/focus/forest-color-cutout-polygon.png) | MAE 22.11, 38,939 commands | MAE 31.17, 15,599 commands | Rust has white gaps on the contact sheet. .NET is closer to the opaque source and more complex. |
| [Dog cutout polygon](results/focus/luciano-color-cutout-polygon.png) | MAE 10.70, alpha error 0.006 | MAE 25.57, alpha error 33.16 | Gaps interrupt the face and grass in Rust. |
| [Tiny stacked BW spline](results/focus/tiny-bw-stacked-spline.png) | MAE 12.01 | MAE 11.13 | Both round the small diamond; .NET is slightly farther from the threshold mask. |
| [Gradient](results/sheets/fine-color-1.png) | Default MAE 63.75; fine MAE 2.05 | Same MAEs | Default collapses the ramp to gray. Fine settings preserve it with 900 flat shapes. |
| [Partial alpha](results/focus/alpha-color-cutout-spline.png) | Translucent ring becomes opaque | Same | Both lose the intended opacity. |
| [Thin BW spline](results/focus/thin-bw-stacked-spline.png) | Broken diagonal | Broken diagonal | Potrace preserves more of the diagonal in this example. |

MAE is mean absolute premultiplied RGB error on a 0–255 scale. For BW it is measured against the intended threshold mask, composited on white. Alpha error is separately reported on a 0–255 scale. For BW it measures foreground coverage against the mask. The edge metric samples horizontal source transitions above a summed RGB difference of 90. It is a limited edge indicator. The [paired table](results/paired.tsv) includes raster disagreement above a channel difference of 40 or an alpha difference of 40.

## Prioritized issues

### P1 — .NET cutout polygon fitting differs from Rust

**Confirmed implementation divergence.** `src/VTracer/MosaicTopology.cs` uses `CompressCollinear` in polygon mode. The pinned Rust `mosaic/fit.rs` uses `PathSimplify::limit_penalties`. This explains the larger staircase representation in .NET. The divergence can improve pixel coverage while hurting editability. On the forest, .NET produces 199,183 bytes and 38,939 explicit commands versus 103,090 bytes and 15,599 commands in Rust. The results do not justify blindly adopting the Rust geometry.

Reproduce with `forest-color-cutout-polygon`, `tiny-color-cutout-polygon` and `thin-color-cutout-polygon` in the [paired table](results/paired.tsv). Compare the SVG paths and source-size renders. Test the symmetric penalty simplifier with pinned endpoints, closed rings, T-junctions and diagonal contacts. Assert pixel-center coverage, no new transparent gaps, bounded boundary error and reduced command count. Keep pixel mode exact. Consider a separate exact-lattice option if needed.

### P1 — Cutout polygon coverage loss in the Rust comparator

**Confirmed rendered behavior, cause unverified.** Rust's forest and dog renders have 5.55% and 6.75% fully transparent pixels respectively, despite opaque input. .NET has 0% fully transparent pixels for these cases. The thin grid has 13.81% fully transparent pixels in Rust. This is a comparator issue in the tested configuration and a useful guard for the port.

Reproduce with the three cutout polygon IDs above and `luciano-color-cutout-polygon`. Inspect shared boundary endpoints, closed contours, fill winding and simplification before serialization. Render at 1× and 4× over contrasting backgrounds and compare pixel-center coverage with a second renderer. Determine whether geometry, winding or antialiasing causes each gap. Add an opaque partition test with thin junctions and neighboring irregular regions.

### P1 — .NET watershed performance

**Measured slowdown.** The median paired trace ratio for five watershed cases was 2.71×. For example, the dog watershed trace took 45.2 ms in .NET and 16.7 ms in Rust in the final run. The stage probes in [audit-table.tsv](results/audit-table.tsv) separate segmentation from finishing. The implementations and runtime allocation behavior differ, so the root cause remains open.

Profile `luciano-default-water`, `forest-default-water` and `gradient-default-water` in Release. Compare allocation profiles, graph construction and sorting, recuts and boundary repair. Add a fixed-size benchmark with region counts, allocated bytes and segmentation time. Preserve the deterministic label map and source-quality checks while optimizing.

### P2 — Partial transparency is lost

**Shared limitation.** The `alpha` fixture contains an opaque center, a 96/255-alpha outer band and transparent background. Both implementations render the band opaque. The writers emit RGB fills, and the keying logic handles fully transparent pixels. The color paint representation and clustering need an explicit opacity policy.

Reproduce with `alpha-color-stacked-spline` and `alpha-color-cutout-spline`. Add alpha ramps, zero-alpha pixels with arbitrary RGB, and compositing tests over white and black. Evaluate storing fill opacity and grouping by RGBA. Define how partial alpha interacts with clustering and stacking before changing output.

### P2 — Thin diagonal and small-shape fidelity

**Shared thin-line limitation and a small .NET spline deficit.** The `thin` grid loses portions of its diagonal in BW spline mode. Turning off speckle filtering in `thin-keep-bw-spline` still leaves breaks. Potrace retains a more continuous diagonal in the [four-way sheet](results/sheets/potrace-2.png). The binary frontends use four-connected components by default. Spline fitting and filtering can further affect small components.

For `tiny-bw-stacked-spline`, .NET has 0.88 more MAE than Rust. The two SVGs have different cubic control points. The .NET dependency uses the harmonized 0.8.1 fitter while Rust uses 0.8.0. The dependency version is a plausible contributor, not a proven cause. Test the 16×16 diamond, 1-pixel diagonals and crossings with exact masks, corner bounds and continuity checks. Profile the fitting stages before attributing the difference to a particular dependency.

### P2 — Gradient handling and photographic complexity

**Shared design limitation.** Default color clustering can collapse continuous ramps into a single region. The photo preset gives visible bands and patches; `fine` uses color precision 8 and layer difference 4. On the linear ramp it reduces MAE from 63.75 to 2.05 at the cost of 900 paths and about 96 KB. The radial ramp improves to MAE 1.27 with 154 paths. An eight-color fitter cannot restore variation already removed by segmentation.

Reproduce with `gradient-color-stacked-spline`, `gradient-photo-color`, `gradient-quant8-color` and `gradient-fine-color`. Add analytic linear and radial gradient tests, a path budget and a color-error budget. Consider detecting smooth regions and fitting SVG gradients. The current paint model supports solid fills only. For photos, offer a quality/complexity tradeoff and report path counts. The default forest trace contains 1,250 paths and roughly 416 KB in either implementation.

### P3 — Improve repeatability and quality measurement

The first .NET run includes JIT effects, and a three-sample median is sensitive to GC and scheduling. Add longer isolated benchmarks with allocation counters and randomized implementation order. Measure real PNG/JPEG decoding separately in application wrappers. Add larger source images and a broader set of real scans and photographs. Compare multiple SVG renderers for seam reports.

## Visual judgments

The [scorecards](results/scorecards.tsv) rate fidelity, edges, colors and artifacts on a 1–5 scale, with 5 best. The editability and simplicity columns are structural proxies based on paths and explicit commands. They do not measure how convenient an SVG is to edit in a design application. `sheet` means the setting was reviewed on a contact sheet or crop. `inferred` means the rating was carried from the nearest reviewed setting and needs individual review.

The [stacked spline sheets](results/sheets/color-stacked-spline-1.png) show the broad corpus. The [cutout polygon sheets](results/sheets/color-cutout-polygon-3.png) expose the largest differences. [Enlarged crops](results/focus/) show the relevant edges. The [photo preset](results/sheets/photo-color-1.png), [watershed](results/sheets/default-water-1.png), [adaptive threshold](results/sheets/adaptive-1.png) and [Potrace comparisons](results/sheets/potrace-1.png) show alternative behavior.

Synthetic expectations come from the generating equations and pixel masks. Flat bands and junctions should retain exact fills and coverage. Rings should retain their holes. The grid should retain a continuous diagonal. Smooth ramps should retain variation. Potrace 1.16 provides an independent comparison for ten binary cases, using the same arithmetic RGB threshold and a speckle limit of 15. Its tracing and topology rules differ, and it does not provide a color or photo reference. Its stronger thin-line result is useful evidence, not universal superiority.

## Method and reproducibility

The corpus contains 21 images, including 19 deterministic synthetic fixtures, one generated forest image and one licensed dog photograph. It covers logos, icons, bitmap text, line art, flat illustration, gradients, transparency, noisy scans, thin features, a 16×16 image and a 768×24 image. The generated forest is an AI-created texture sample. The photograph is by Angel Luciano, sourced from the pinned upstream sample. Its [Unsplash source](https://unsplash.com/photos/LATYeZyw88c) and [license](https://unsplash.com/license) are recorded in [sources.json](sources.json). The original file and prompt are preserved. Synthetic seeds are in [generate.py](generate.py).

Rust is VTracer 1.0.0 at `f045d9e93ad89cbd0339d998a5337d3c8d937a75`, with locked visioncortex 0.9.3, flo_curves 0.8.0 and 0.3.1, and roots 0.0.8 and 0.0.6. The .NET checkout was `f52f9f8833bbd79fce3f23258599e1e36c45184e`. The VisionCortex source was `310a510075fcbb5c338bd234c58a7223376e1bd1`. Flow Curves was based on `02bf32fc52aec4ace08732de82e44691eb736989` with uncommitted source changes. The exact compiled sources and hashes are bundled in [dependencies.zip](dependencies.zip) and [dependencies.json](dependencies.json). The .NET 0.8.1 fitting surface is used by the port.

The host was Windows NT 10.0.26300, AMD Ryzen 5 2600, 12 logical processors. Builds used .NET SDK 10.0.401, runtime 10.0.12, rustc 1.100.1 and cargo 1.100.1. The renderer was Svg.Skia 5.2.1 with SkiaSharp 4.148.0. The .NET harness compiles the repository source in an isolated net10.0 project using the recorded dependency snapshot. This avoids writing to sibling checkouts.

Each image is prepared once as straight RGBA. The two photographs are decoded and resized by Skia to 256×171 and 256×170. Synthetic PNGs and raw bytes are generated together. Both tracers receive identical raw bytes. No external compositing is applied before tracing. SVGs are rendered at source dimensions on a transparent surface. Contact sheets place them on white. RGB errors use premultiplied values to ignore invisible RGB.

The matrix runs color clustering with stacked and cutout composition and pixel, polygon and spline fitting on every image. Ten images also run BW across those modes. Additional cases exercise adaptive thresholding, watershed, the photo preset, eight-color fitting, fine gradients and disabled speckle filtering. Defaults are the pinned 1.0.0 defaults, including speckle side 4, color precision 6, layer difference 16 and path precision 2. Photo uses side 10, precision 8, difference 48 and corner threshold 180. Fine uses precision 8 and difference 4. Keep sets speckle side 0. Adaptive uses the automatic window and default sensitivity 15. The complete matrix is generated by the script.

Each process warms each job once and measures three repetitions. Trace time measures `Pipeline.Run` / `Pipeline::run` on a prepared image. SVG writing is timed separately. Segment and finish times are additional stage probes, and finish includes cloning the segmentation. .NET's one-shot run also clones the segmentation while Rust consumes it. Decode time here measures raw-file reading and image construction, including the .NET copy. It excludes PNG/JPEG decoding. Build time measures pipeline construction. Startup was measured separately with seven apphost/executable launches, including shell process-launch overhead. Median startup was 125.8 ms for .NET and 16.4 ms for Rust. Trace medians, min/max and median absolute deviation are in the tables. The median within-job MAD/median was approximately 2.9% for .NET and 1.7% for Rust.

The common Skia decoder was also measured separately, with one warmup and five samples per original file. [Decode timings](results/decode-images.tsv) include file access. The forest PNG median was 35.9 ms plus 2.3 ms for resizing. The dog JPEG median was 15.2 ms plus 1.4 ms for resizing. These are shared preparation costs. Bitmap resizing uses Skia's default sampling.

SVG complexity counts bytes, paths, explicit command letters, cubic command letters and subpath moves. Implicit repeated coordinates are excluded. All 414 primary conversions and 10 Potrace conversions completed and rendered successfully. The original SVG and PNG artifacts, raw samples and hashes are retained. See [README.md](README.md) for commands.

## Quality relative to Rust and ideal results

.NET is broadly comparable on stacked color and BW spline examples. It has a small measured disadvantage on the tiny spline and some rounded outlines. Its cutout polygon output is more faithful to the source on the largest coverage failures, with a substantial complexity cost. No systematic .NET visual superiority is established across all inputs.

An ideal result would use a few clean geometric primitives for simple marks, preserve narrow lines and holes, retain alpha, and use smooth color gradients where appropriate. Both implementations rely mainly on solid filled outlines. The best route beyond Rust is to combine source-based coverage tests with shared-boundary fitting, an explicit opacity model, gradient fitting and complexity-aware simplification. Potrace illustrates the value of specialized binary tracing. No comprehensive state-of-the-art comparison for color photographs was performed.

## Limitations

This is a small, mostly synthetic corpus. The photographs are modest in size and one is generated. The size extremes exercise dimensions and topology, not megapixel throughput or memory limits. Ratings are subjective and single-reviewer. Some mode ratings are inferred as labeled. The common renderer can introduce antialiasing artifacts. Three repetitions and fixed implementation order limit timing confidence. The audit does not establish the exact internal cause of every difference. No production fixes were applied.
