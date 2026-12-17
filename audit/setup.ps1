param(
    [string]$Ports = 'C:/Code/rust-library-ports',
    [string]$RustRepo = '',
    [switch]$AllowNetwork
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$build = Join-Path $PSScriptRoot '.build'
New-Item -ItemType Directory -Force $build, "$build/flo", "$build/vision", "$build/vtracer" | Out-Null
$pin = 'f045d9e93ad89cbd0339d998a5337d3c8d937a75'
if (!$RustRepo) { $RustRepo = "$Ports/upstream/vtracer" }
if (!(Test-Path "$build/upstream/crates/vtracer/Cargo.toml")) {
    & git -C "$RustRepo" archive --format=zip --output="$build/pinned.zip" $pin
    if ($LASTEXITCODE) { throw 'git archive failed' }
    Expand-Archive "$build/pinned.zip" "$build/upstream" -Force
}
if (!(Test-Path "$build/snapshot/flo")) {
    $expected = (Get-Content "$PSScriptRoot/dependencies.json" -Raw | ConvertFrom-Json).archive_sha256
    if ((Get-FileHash "$PSScriptRoot/dependencies.zip" -Algorithm SHA256).Hash.ToLowerInvariant() -ne $expected) { throw 'Dependency snapshot hash mismatch' }
    Expand-Archive "$PSScriptRoot/dependencies.zip" "$build/snapshot" -Force
}
$flo = "$build/snapshot/flo"
$vision = "$build/snapshot/vision"
foreach ($p in @($flo, $vision)) { if (!(Test-Path $p)) { throw "Missing source: $p" } }
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>
  <ItemGroup><Compile Include="$flo/**/*.cs" Exclude="$flo/**/obj/**;$flo/**/bin/**" /></ItemGroup>
</Project>
"@ | Set-Content -Encoding utf8 "$build/flo/Flo.csproj"
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>
  <ItemGroup><Compile Include="$vision/**/*.cs" Exclude="$vision/**/obj/**;$vision/**/bin/**" /><ProjectReference Include="../flo/Flo.csproj" /></ItemGroup>
</Project>
"@ | Set-Content -Encoding utf8 "$build/vision/Vision.csproj"
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>
  <ItemGroup><Compile Include="$root/src/VTracer/**/*.cs" Exclude="$root/src/VTracer/**/obj/**;$root/src/VTracer/**/bin/**" /><ProjectReference Include="../vision/Vision.csproj" /></ItemGroup>
</Project>
"@ | Set-Content -Encoding utf8 "$build/vtracer/VTracer.csproj"
Push-Location $PSScriptRoot
try {
    & dotnet build harness-dotnet -c Release -m:1
    if ($LASTEXITCODE) { throw '.NET build failed' }
    if (!(Test-Path 'harness-rust/Cargo.lock')) { Copy-Item "$build/upstream/Cargo.lock" 'harness-rust/Cargo.lock' }
    $cargoArgs = @('build', '--locked', '--release', '--manifest-path', 'harness-rust/Cargo.toml', '--target-dir', '.build/rust-target')
    if (!$AllowNetwork) { $cargoArgs += '--offline' }
    & cargo @cargoArgs
    if ($LASTEXITCODE) { throw 'Rust build failed; use -AllowNetwork if dependencies are not cached' }
} finally { Pop-Location }
