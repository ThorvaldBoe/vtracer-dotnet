# VTracer.NET

A .NET 10 port of [VTracer](https://github.com/visioncortex/vtracer), the raster-to-SVG vectorizer.

## Package status

The candidate package is `VTracer.NET 0.1.0-preview.1`. It depends on `VisionCortex.NET` and `FloCurves.NET`; NuGet restores both transitively. The coordinated packages have been built and validated from a local feed, but none has been published to nuget.org yet.

Planned package reference:

```xml
<PackageReference Include="VTracer.NET" Version="0.1.0-preview.1" />
```

## Quick start

VTracer accepts decoded RGBA pixels; image-file decoding is the responsibility of the calling application.

```csharp
using VTracer;
using VisionCortex;

byte[] rgba =
[
    255, 255, 255, 255,   0, 0, 0, 255,
    0, 0, 0, 255,         255, 255, 255, 255
];

var image = ColorImage.FromRgbaBytes(width: 2, height: 2, rgba);
var config = Config.FromPreset(Preset.Bw);
var svg = config.Build().ToSvg(image);

File.WriteAllText("output.svg", svg);
```

Configure segmentation and fitting with `Config`, or create a pipeline directly. The core supports binary, color-cluster, and watershed segmentation; stacked and cutout composition; pixel, polygon, and spline fitting; progress reporting; cancellation; and reusable segmentation sessions.

## Build and validate from source

```powershell
dotnet test VTracer.sln --configuration Release
```

The current Release suite passes 105 tests. The [porting plan](https://github.com/ThorvaldBoe/vtracer-dotnet/blob/main/PORTING_PLAN.md) and [NuGet packaging guide](https://github.com/ThorvaldBoe/vtracer-dotnet/blob/main/docs/NUGET_PACKAGING.md) record the dependency, parity, and package-validation details.

License metadata is `MIT OR Apache-2.0`. See [LICENSE](https://github.com/ThorvaldBoe/vtracer-dotnet/blob/main/LICENSE) and [third-party notices](https://github.com/ThorvaldBoe/vtracer-dotnet/blob/main/THIRD_PARTY_NOTICES.md).
