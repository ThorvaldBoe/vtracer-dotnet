param(
    [int] $Attempts = 12,
    [int] $DelaySeconds = 15
)

$ErrorActionPreference = 'Stop'
$tempBase = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$root = Join-Path $tempBase ("VTracer.NuGetSmoke-" + [guid]::NewGuid().ToString('N'))
$oldPackages = $env:NUGET_PACKAGES
New-Item -ItemType Directory -Path $root | Out-Null
try {
    $project = Join-Path $root 'Smoke.csproj'
    @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Roots.NET" Version="[0.1.0-preview.1]" />
    <PackageReference Include="FloCurves.NET" Version="[0.1.0-preview.1]" />
    <PackageReference Include="VisionCortex.NET" Version="[0.1.0-preview.1]" />
    <PackageReference Include="VTracer.NET" Version="[0.1.0-preview.1]" />
  </ItemGroup>
</Project>
'@ | Set-Content -LiteralPath $project -Encoding utf8
    @'
using VTracer;
using VisionCortex;
var image = ColorImage.FromRgbaBytes(2, 2, new byte[] {
    20, 30, 40, 255, 20, 30, 40, 255, 20, 30, 40, 255, 20, 30, 40, 255
});
var svg = new Config().Build().ToSvg(image);
if (!svg.Contains("<svg", StringComparison.Ordinal)) throw new InvalidOperationException("No SVG root was emitted.");
Console.WriteLine($"Public NuGet consumer produced {svg.Length} SVG characters.");
'@ | Set-Content -LiteralPath (Join-Path $root 'Program.cs') -Encoding utf8

    $env:NUGET_PACKAGES = Join-Path $root '.packages'
    $restored = $false
    for ($attempt = 1; $attempt -le $Attempts; $attempt++) {
        & dotnet restore $project --source https://api.nuget.org/v3/index.json --no-cache -p:NuGetAudit=false
        if ($LASTEXITCODE -eq 0) { $restored = $true; break }
        if ($attempt -lt $Attempts) { Start-Sleep -Seconds $DelaySeconds }
    }
    if (-not $restored) { throw 'NuGet.org-only restore did not succeed.' }
    & dotnet run --project $project --configuration Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Public package consumer failed.' }
}
finally {
    $env:NUGET_PACKAGES = $oldPackages
    if (Test-Path -LiteralPath $root) {
        $resolvedRoot = (Resolve-Path -LiteralPath $root).Path
        $prefix = $tempBase.TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
        if (-not $resolvedRoot.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing to remove path outside temporary directory: $resolvedRoot"
        }
        Remove-Item -LiteralPath $resolvedRoot -Recurse -Force
    }
}
