# Stabilization gates

Measurements use the pinned audit fixtures and dependency snapshot in [audit](../audit/README.md). Source images are the quality reference. Release test runs use the packaged dependencies. The audit harness compiles the production source against the pinned source snapshot.

## 1. Shared polygon boundaries

Supported gate: at least 10% fewer explicit SVG commands on forest cutout polygon, no fully transparent pixels on opaque partitions, source premultiplied RGB MAE at most baseline +1 on forest, luciano and thin, and preservation of pixel centers, holes and junctions. Pixel mode remains exact.

The retained simplifier checks pixel-center coverage before accepting a shortcut on a shared boundary. Forest commands fell from 38,939 to 34,722 (10.8%). Forest MAE 22.1114 to 22.8764, luciano 10.7006 to 11.5768, thin 2.2151 to 2.4142. All three have zero fully transparent pixels. Randomized polygon coverage tests and the full Release suite passed (106 tests).

The supported 10% gate passes. The 30% stretch gate remains open. Unconstrained shortcuts reached 26,766 commands (31.3%) but forest and luciano MAE rose to 24.2836 and 13.0657. A bounded tolerance sweep with the coverage constraint did not improve the count. A greedy shortcut experiment reached 32,749 commands but luciano MAE reached 11.8445. The safer result is retained. Further work needs a better shared-boundary optimizer that controls rasterized coverage and anti-aliasing.

Visual review of the forest and dog renders found no new visible junction or hole defects at native size. The randomized winding test checks exact pixel-center coverage. Small antialiasing differences remain along shared edges.


## 2. Watershed performance

Gate: median of five per-case .NET/Rust median trace-time ratios <= 1.5, with at least seven warmed Release repetitions per implementation. Output must retain deterministic segmentation and source quality.

Stable counting sort replaces comparison sorting of byte-weighted edges. Fragment processing avoids repeated list searches and LINQ sorting. Built-in watershed fitting uses up to eight parallel workers and restores layer order. Fresh built-in watershed segmentations avoid an unnecessary clone; public Finish still clones caller-owned input. Full rectangular and single-component masks avoid redundant reconstruction.

A connected-mask Euler-characteristic check identifies hole-free masks. These masks use the public path walker to find the boundary from the first foreground pixel, avoiding the dependency's full-image boundary bitmap allocation and scan. Masks with holes use the existing dependency path. Randomized tests compare spline control points with the dependency. All stacked-spline audit SVGs matched byte for byte.

The initial path-walker experiment measured 1.538×. Stable radix sorting of persistence indices replaces comparison sorting for larger trees. Equal values retain ascending node order. Randomized equivalence tests cover the sorting path, including 64-bit values.

The gate passes on the pooled randomized runs below. Two independent seeds each used five rounds, three warmups and seven measured repetitions per implementation and case. Implementation order and case order were shuffled in each round.

| Case | .NET ms | Rust ms | Ratio | .NET MAD ms |
| --- | ---: | ---: | ---: | ---: |
| landscape | 9.550 | 7.460 | 1.280 | 0.536 |
| gradient | 8.991 | 7.243 | 1.241 | 0.420 |
| radial | 14.034 | 9.875 | 1.421 | 0.836 |
| forest | 37.743 | 24.162 | 1.562 | 5.506 |
| luciano | 35.058 | 21.497 | 1.631 | 3.889 |

Median ratio 1.421. The two seed-specific medians were 1.520 and 1.377. The first seed narrowly missed the gate, and the pooled result is subject to scheduling and GC variability. Individual cases can exceed 1.5×. All five SVGs matched the earlier output byte for byte. Raw samples, allocation estimates and profiling output are in [audit/stabilization/watershed](../audit/stabilization/watershed/). The earlier Euler-only path measured 1.736, and the connected-mask shortcut measured 1.826. A rectangle cache and a custom boundary walker showed no dependable gain and were removed.

The warmed serial spline breakdown in spline-stages.txt puts forest boundary extraction at about 5 ms, smoothing at 2 ms and Bezier fitting at 5–8 ms, alongside about 13 ms for hole discovery before the fast path. The public dependency API already permits bypassing the full boundary scan locally. Further work could profile the path simplifier and FloCurves Bezier fitter, or improve their internal allocation and traversal costs in the dependencies with byte-equivalence tests. No sibling dependency was modified.
A local penalty simplifier was tested and removed. Its isolated interleaved microbenchmark reduced forest penalty time from 1.198 ms to 0.488 ms, but the 3×7 end-to-end median ratio was 1.612×, compared with 1.538× for the retained path. The alternative used a determinant approximation with a threshold fallback, adding numerical risk for a small fraction of total trace time. The microbenchmark and end-to-end samples are retained as penalty-*.tsv and penalty[1-3]-*.tsv.

## 3. Partial alpha

Opt in with `AlphaHandling.Preserve` and stacked color clustering without a palette or color limit. Fully opaque input delegates to the existing frontend. Partially transparent input is grouped into disjoint quantized RGBA masks, with an alpha quantum of 8 and RGB precision controlled by ColorPrecision. Invisible RGB is discarded. SVG writes fill-opacity for translucent paints. Pixel mode gives exact mask geometry, while fitted modes can change edge coverage. This mode is intended for flat art and can produce many masks for photographs.

Synthetic opaque/translucent/transparent bands and a full 256-level alpha ramp pass the <=5/255 interior alpha error and <=5 black/white composite MAE gates in pixel mode. Hidden RGB invariance and opaque fallback tests pass. The full Release suite passed (110 tests).

## 4. Thin lines

Gate: >=95% foreground recall and <=2% false positives on diagonal and crossing masks, with the ring hole preserved. Compare against Potrace.

Opt in with `PreserveThinLines` and binary clustering. This disables speckle removal and uses shared, pixel-center-preserving polygon boundaries, or exact pixel geometry when Pixel mode is selected. Curve simplification is rejected for this option. Isolated noise is also retained, and the polygon can look angular at high zoom.

The 64×64 diagonal, crossing and ring fixtures achieved 100% foreground recall and 0% false positives at a rendered alpha threshold of 128. Default .NET achieved 0%, 52% and 100% recall respectively, with 3.25% false positives on the crossing. Potrace 1.16 with `-t 0` achieved 81%, 66% and 100% recall, with 0% false positives. The ring hole remains open. Raw SVGs, raster renders and counts are in [audit/stabilization/thin](../audit/stabilization/thin/). The full Release suite passed (113 tests).

For small color or binary shapes, `PreserveSmallShapes` disables speckle removal and retains pixel geometry for spline components of at most 16 pixels. It requires stacked tracing without curve simplification. A rendered 13-pixel color diamond matches the source exactly. Noise is retained under this policy, and clustering settings still control which regions are formed.

## 5. Gradients

Gate: rendered source RGB MAE <=5 using at most 20 paint shapes on each analytic ramp, with solid fallback tested.

Opt in with `FitGradients` for unquantized color clustering. The fitter tests full-canvas linear strips and two-stop radial gradients, then attempts connected regions separated by hard color or opacity edges. Regional fitting supports diagonal linear ramps and radial ramps, transparent holes and constant-opacity regions when `AlphaHandling.Preserve` is enabled. It validates source error and falls back to normal tracing when the regions cannot be fitted. Variable-opacity gradients use the alpha frontend. Regional geometry uses pixel boundaries. The regional pass is limited to 64 regions and four million pixels.

On the audit's 160×120 analytic fixtures, the linear ramp used 16 shapes with rendered MAE 1.6556 and the radial ramp used one shape with MAE 0.3221. Both renders had zero alpha error. The linear result has slight banding across strips. Raw SVGs, renders and metrics are in [audit/stabilization/gradients](../audit/stabilization/gradients/). Tests also render separate diagonal and radial objects with holes and constant opacity. A complex checkerboard falls back to identical solid output.

## 6. Measurement and larger images

Seeded randomized paired runs report process-wide managed allocation estimates for .NET, trace medians and median absolute deviation. Rust allocation counts are unavailable. The separate decode benchmark measures original JPEG decoding outside trace time. The extended corpus adds a CC0 manuscript photograph, NASA's Blue Marble, a public-domain US manuscript reproduction and the full-resolution Luciano photograph. Provenance and hashes are in [extended-sources.json](../audit/extended-sources.json).

The 512- and 1024-pixel long-edge runs cover 16 matched configurations. In this exploratory run, .NET trace medians ranged from 0.39× to 0.89× Rust. Stacked spline renders were visually similar. Cutout polygon renders preserved the Luciano background where the Rust render showed white gaps. Both lose fine manuscript text under the photo preset. On the two 512-pixel manuscript cases, the fine settings reduced .NET source MAE from 8.773 to 4.336 and 15.114 to 9.633 respectively. Fine settings increase memory and tracing cost. See [extended results](../audit/stabilization/extended/) for raw timings, source errors and contact sheets. These timings use one round with one warmup and three repetitions and need longer runs for precise estimates.

Skia SVG and resvg 0.45.1 were compared on ten newly traced cases per implementation. The largest premultiplied RGB MAE between renderers was 0.6184. Native-size .NET opaque cutout examples had no fully transparent pixels in either renderer. Rust's cutout gaps appeared in both renderers and persisted at 4×, supporting a geometry or winding cause. At 4×, .NET had 12 transparent pixels on the Luciano case and zero on the other opaque cases. This tiny residual seam needs further investigation. See [renderer comparison](../audit/stabilization/renderer-comparison.tsv) and [scaled coverage](../audit/stabilization/scaled-coverage.tsv).

## Reproduction

Run `./audit/setup.ps1` with the pinned Rust checkout available, then run `./audit/run-stabilization.ps1`. Pass `-Potrace C:/path/to/potrace.exe` for the independent thin-line comparison. The script writes a new run directory beneath `audit/.build` and prints its location. The audit README describes the pinned source snapshot and fixture provenance.

After preparing the standard audit inputs with `./audit/run.ps1`, run `python audit/randomized-bench.py --filter 'water$' --rounds 5 --warm 3 --repeat 7 --seed 7341` and repeat with seed 9182. Run `python audit/renderer-check.py` for the independent renderer comparison. Run `python audit/extended-bench.py --rounds 1 --warm 1 --repeat 3` for the larger images. Each script creates a new directory under `audit/.build`.

The Release test command is `dotnet test tests/VTracer.Tests/VTracer.Tests.csproj -c Release --no-restore` after restoring packages. The main solution currently contains a sibling VisionCortex project path, so solution-wide testing requires that checkout. The test project covers all VTracer tests.
