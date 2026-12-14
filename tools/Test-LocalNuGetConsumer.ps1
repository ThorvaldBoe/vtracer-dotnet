param(
    [string] $FeedPath = (Join-Path (Split-Path -Parent $PSScriptRoot) '.local-nuget-feed')
)

$ErrorActionPreference = 'Stop'
$FeedPath = [IO.Path]::GetFullPath($FeedPath)
if (-not (Test-Path -LiteralPath $FeedPath -PathType Container)) {
    throw "Local package feed does not exist: $FeedPath. Run Pack-LocalNuGet.ps1 first."
}

$tempBase = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$smokeRoot = Join-Path $tempBase ("VTracer.NET.PackageSmoke-" + [guid]::NewGuid().ToString('N'))
$project = Join-Path $smokeRoot 'PackageSmoke.csproj'
$oldPackages = $env:NUGET_PACKAGES
New-Item -ItemType Directory -Path $smokeRoot | Out-Null

try {
    @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="VTracer.NET" Version="0.1.0-preview.1" />
  </ItemGroup>
</Project>
'@ | Set-Content -LiteralPath $project -Encoding utf8

    @'
using VTracer;
using VisionCortex;
var pixels = new byte[] { 20, 30, 40, 255, 20, 30, 40, 255, 20, 30, 40, 255, 20, 30, 40, 255 };
var image = ColorImage.FromRgbaBytes(2, 2, pixels);
var svg = new Config().Build().ToSvg(image);
if (!svg.Contains("<svg", StringComparison.Ordinal)) throw new InvalidOperationException("No SVG root was emitted.");
Console.WriteLine($"Package consumer produced {svg.Length} SVG characters.");
'@ | Set-Content -LiteralPath (Join-Path $smokeRoot 'Program.cs') -Encoding utf8

    $env:NUGET_PACKAGES = Join-Path $smokeRoot '.packages'
    & dotnet restore $project --source $FeedPath -p:NuGetAudit=false
    if ($LASTEXITCODE -ne 0) { throw "Clean consumer restore failed with exit code $LASTEXITCODE" }
    & dotnet build $project --configuration Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw "Clean consumer build failed with exit code $LASTEXITCODE" }
    & dotnet run --project $project --configuration Release --no-build --no-restore
    if ($LASTEXITCODE -ne 0) { throw "Clean consumer run failed with exit code $LASTEXITCODE" }
}
finally {
    $env:NUGET_PACKAGES = $oldPackages
    if (Test-Path -LiteralPath $smokeRoot) {
        $resolvedSmoke = (Resolve-Path -LiteralPath $smokeRoot).Path
        $tempPrefix = $tempBase.TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
        if (-not $resolvedSmoke.StartsWith($tempPrefix, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing to remove a path outside the temporary directory: $resolvedSmoke"
        }
        Remove-Item -LiteralPath $resolvedSmoke -Recurse -Force
    }
}
