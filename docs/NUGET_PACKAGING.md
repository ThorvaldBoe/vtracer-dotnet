# Local NuGet packaging

The four libraries use coordinated preview packages while the public API and package contents are reviewed:

| Package | Version | License metadata | Package dependencies |
|---|---|---|---|
| `Roots.NET` | `0.1.0-preview.1` | `BSD-2-Clause AND MIT` | None |
| `FloCurves.NET` | `0.1.0-preview.1` | `Apache-2.0 AND BSD-2-Clause` | None |
| `VisionCortex.NET` | `0.1.0-preview.1` | `MIT OR Apache-2.0` | `FloCurves.NET 0.1.0-preview.1` |
| `VTracer.NET` | `0.1.0-preview.1` | `MIT OR Apache-2.0` | `VisionCortex.NET 0.1.0-preview.1`, `FloCurves.NET 0.1.0-preview.1` |

The local feed is ignored by Git and the local packaging workflow does not publish. The coordinated preview is now available on NuGet.org; see [the release record](PREVIEW_RELEASE.md).

The `NuGet package chain` GitHub Actions workflow checks out the four repositories, builds this same feed, runs the clean consumer, then runs the four Release suites. Pull requests use the `codex/nuget-packages` refs for the three dependency repositories so the coordinated package changes can be validated before merge. Pushes to `main` use dependency `main` refs. Manual runs allow each dependency ref to be selected.

## Build the local feed

From the VTracer.NET repository, run:

```powershell
./tools/Pack-LocalNuGet.ps1 `
  -RootsProject C:/path/to/roots-dotnet/src/Roots/Roots.csproj `
  -FloCurvesProject C:/path/to/flo-curves-dotnet/src/FloCurves/FloCurves.csproj `
  -VisionCortexProject C:/path/to/visioncortex-dotnet/src/VisionCortex/VisionCortex.csproj
```

The script restores and packs in dependency order into `.local-nuget-feed`, then restores and builds the VTracer web app against that feed. It finishes by restoring, building, and running a clean sample consumer with an isolated NuGet cache and the local feed as its only package source. The VisionCortex and VTracer `NuGet.Config` files point at the shared local feed; the pack script uses the VTracer config for the full chain.

## Package review before publication

Inspect each `.nupkg` archive and its generated `.nuspec`. Check the target framework, package ID/version, dependency versions, README, license expression, and `THIRD_PARTY_NOTICES.md`. To repeat the clean consumer check after package changes, run `./tools/Test-LocalNuGetConsumer.ps1`. Public publishing remains a separate release decision after package contents, API stability, source attribution, and end-to-end behavior have been reviewed.

## Validation checkpoint — 2026-12-14

The four Release suites pass on the packaging branches: Roots 29/29, Flow Curves 1,969/1,969, VisionCortex 299/299, and VTracer 105/105. The local feed restores and builds the VTracer web app with zero warnings or errors. A fresh sample project restored using only the local feed, with an isolated package cache, built with zero warnings or errors, and converted a 2×2 RGBA image to a 270-character SVG. This validates the package dependency chain without publishing packages.
