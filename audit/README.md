# VTracer comparative audit

See [STABILIZATION.md](../docs/STABILIZATION.md) for subsequent fixes, randomized timing, independent rendering and larger-image benchmarks. Additional image provenance is recorded in [extended-sources.json](extended-sources.json).

See [REPORT.md](REPORT.md) for conclusions and prioritized issues. The conversion artifacts are in [results](results/). The [audit table](results/audit-table.tsv), [paired table](results/paired.tsv), and [scorecards](results/scorecards.tsv) cover every conversion. Contact sheets are in [results/sheets](results/sheets/) and enlarged comparisons in [results/focus](results/focus/).

## Reproduce on Windows

Requirements are PowerShell, Git, Python 3, .NET SDK 10, Rust with Cargo supporting edition 2024, and access to the pinned Rust commit. The .NET rendering harness uses NuGet packages pinned in its project. Cargo dependencies are locked in `harness-rust/Cargo.lock`. The first build may need network access to restore dependencies.

From the repository root, use an existing Rust checkout containing the commit, or clone it locally.

```powershell
git clone https://github.com/visioncortex/vtracer.git audit/.build/rust-origin
./audit/run.ps1 -Build -RustRepo (Resolve-Path audit/.build/rust-origin).Path -AllowNetwork
python audit/verify.py
```

On the audit host the Rust checkout was already available at `C:/Code/rust-library-ports/upstream/vtracer`. With cached Cargo dependencies, omit `-AllowNetwork`. NuGet uses its normal configured sources. The setup extracts a Git archive of commit `f045d9e93ad89cbd0339d998a5337d3c8d937a75` into `.build` and builds the isolated harnesses in Release. The .NET build compiles this checkout's production source against the included, hash-checked dependency source snapshot. No sibling checkout is modified. The snapshot includes working-tree changes in the Flow Curves dependency. Its file hashes and original Git state are in [dependencies.json](dependencies.json).

To rerun after building, use `./audit/run.ps1`. The script regenerates fixtures, runs both implementations, renders all SVGs, creates sheets, records startup timings and rebuilds the tables. Use `python audit/verify.py --record` after an intentional rerun to refresh the asset hashes, then run `python audit/verify.py`. Timings and raster encoding can vary by host. Review changed visual results before retaining scores.

### Independent comparator

Potrace 1.16 is optional for reruns. Obtain the official Windows distribution from [Potrace](https://potrace.sourceforge.net/), extract it outside the tracked files, and pass its executable path.

```powershell
./audit/run.ps1 -Potrace 'C:/path/to/potrace.exe'
```

The audit used the official 1.16 Windows archive, SHA-256 `63699F9885B5ED053977FD94452A7BDBB77EE62B77BF28A3F17B2F14B9B9C65D`. Potrace is GPL-licensed and is not bundled. The script thresholds the same raw inputs and runs `potrace -s -t 15 --flat --resolution 72 -o output.svg input.pbm`. It strips the external document declaration and normalizes physical dimensions to pixels for rendering. See [Potrace](https://potrace.sourceforge.net/) for licensing and options. If omitted, the existing ten independent outputs remain available.

## Inputs and outputs

- [sources.json](sources.json) records original fixture hashes, the built-in image-generation prompt, and the licensed photograph source. The selected generated image is [fixtures/generated-forest.png](fixtures/generated-forest.png). Its seed was unavailable. The exact bitmap is included.
- [generate.py](generate.py) defines the deterministic synthetic images, coverage sampling and noise seeds. Its job matrix defines every setting. The two photo inputs are resized to 256 pixels wide by the pinned Skia renderer in the preparation step. The decoded images used for tracing are saved in `results/sources`.
- [harness-dotnet](harness-dotnet/) and [harness-rust](harness-rust/) implement the matched measurements. Inputs are straight RGBA bytes. Neither tracer decodes PNG or JPEG internally.
- [results/dotnet](results/dotnet/) and [results/rust](results/rust/) contain the actual SVGs and raw timing samples. [results/rendered](results/rendered/) contains source-size PNG renders. [results/potrace](results/potrace/) contains independent binary SVGs.
- [summarize.py](summarize.py) builds the tables. [scorecards.py](scorecards.py) records visual judgments and structural proxies. A `visual_basis` of `inferred` marks a provisional rating carried from a reviewed case.

The dependency snapshot is a reproducibility aid. Its licenses and notices are in the archive. [snapshot-deps.py](snapshot-deps.py) can capture a different source state, which changes the experiment. Avoid running it when reproducing the recorded results.
