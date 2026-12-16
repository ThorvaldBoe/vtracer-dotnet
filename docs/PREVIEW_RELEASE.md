# Coordinated preview release

Candidate version: `0.1.0-preview.1`. Target framework: .NET 10. The coordinated preview packages are published on NuGet.org.

## Package notes

- [Roots.NET](https://github.com/ThorvaldBoe/roots-dotnet) provides analytical and numerical polynomial solvers with the 0.0.6 and 0.0.8 source behaviors.
- [FloCurves.NET](https://github.com/ThorvaldBoe/flo-curves-dotnet) provides coordinate, Bézier, path and vectorization operations. The shared consumer fitter follows flo_curves 0.8.1.
- [VisionCortex.NET](https://github.com/ThorvaldBoe/visioncortex-dotnet) provides image, color, geometry and clustering primitives used by VTracer. It depends on FloCurves.NET. Broader upstream parity remains paused.
- [VTracer.NET](https://github.com/ThorvaldBoe/vtracer-dotnet) converts decoded RGBA images to SVG with configurable tracing, progress, cancellation and reusable sessions. The local Studio supports image upload, options, preview and SVG download. Image decoding belongs to the caller of the core library.

The preview API may change. Each package carries its license and third-party notices.

## Availability check

On 2026-12-16 the NuGet.org V3 flat-container index returned HTTP 404 for each of the four IDs above. This establishes that no public version was indexed at the time of the check. Confirm availability and any reserved-prefix restrictions with the publishing account before uploading. Package authors metadata does not establish ownership.

## Publication checklist

1. Confirm the merged NuGet package-chain workflow passes and select exact source commits for all four repositories.
2. Confirm the publishing account can use each ID and decide whether to request a prefix reservation. Use NuGet trusted publishing where available, or a narrowly scoped, short-lived API key.
3. Build and inspect the four coordinated packages from the selected commits. Confirm the license expressions, notices and dependency versions using `tools/Test-NuGetPackageContents.ps1`.
4. Obtain owner approval for public publication. Publish Roots.NET and FloCurves.NET first, then VisionCortex.NET, then VTracer.NET.
5. Restore a clean consumer from NuGet.org alone and run the README examples and an image-to-SVG conversion. Record package URLs and source tags after success.
6. Update the four READMEs and release notes to reflect the published versions.

See [NuGet packaging](NUGET_PACKAGING.md), [release-surface review](RELEASE_SURFACE_REVIEW.md), and [Microsoft's publishing guide](https://learn.microsoft.com/nuget/nuget-org/publish-a-package).

## Candidate validation

The merged [package-chain run](https://github.com/ThorvaldBoe/vtracer-dotnet/actions/runs/49882439549) passed. A separate clean-clone Release build produced all four packages and passed archive metadata checks and the local-feed SVG consumer smoke test.

Source commits used for that build:

- Roots.NET: `bead51899661346af8721591a12003b1b8eadbc3`
- FloCurves.NET: `8df4ee196e9db58bca172270821beac3d2b51744`
- VisionCortex.NET: `49d8e536afe3028aae1d195f130f2bf2ea64db9f`
- VTracer.NET: `46dd9233af75145de633d9c459d7f563ed6cf259`

Publication completed through [the release run](https://github.com/ThorvaldBoe/vtracer-dotnet/actions/runs/49904477244). The initial public restore ran before indexing completed. After indexing, the isolated NuGet.org-only consumer restored all four packages and produced SVG.

## Trusted publishing setup

1. In NuGet.org Trusted Publishing, create a policy for owner `ThorvaldBoe`, repository `vtracer-dotnet`, workflow file `publish-preview.yml`, and environment `nuget-preview`. Select the intended NuGet account or organization and allow new packages.
2. In GitHub, create the `nuget-preview` environment, restrict it to `main`, and configure required reviewers if available. Set the repository variable `NUGET_USER` to the NuGet profile username.
3. Merge this change. Run **Publish coordinated NuGet preview** from `main` with `publish` disabled to validate the pinned build. After owner approval, run it with `publish` enabled. The workflow obtains a short-lived key, publishes in dependency order, and tests a fresh NuGet.org-only consumer.
4. If a push fails partway through, inspect NuGet.org before retrying. Existing versions cannot be overwritten. Publish only the missing packages from the same source commits.

See [NuGet trusted publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing). No API key is stored in the repository.

## Published packages

- [Roots.NET 0.1.0-preview.1](https://www.nuget.org/packages/Roots.NET/0.1.0-preview.1)
- [FloCurves.NET 0.1.0-preview.1](https://www.nuget.org/packages/FloCurves.NET/0.1.0-preview.1)
- [VisionCortex.NET 0.1.0-preview.1](https://www.nuget.org/packages/VisionCortex.NET/0.1.0-preview.1)
- [VTracer.NET 0.1.0-preview.1](https://www.nuget.org/packages/VTracer.NET/0.1.0-preview.1)

All four pushes returned HTTP 201. The fresh-cache consumer was verified after the public indexes became available. No packages were pushed a second time.
