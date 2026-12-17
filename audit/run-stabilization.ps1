param([string]$Potrace = "", [string]$RustRepo = "", [switch]$Build, [switch]$AllowNetwork)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
if ($Build -or !(Test-Path "$root/.build/rust-target/release/vtracer-audit.exe")) {
    & "$root/setup.ps1" -RustRepo $RustRepo -AllowNetwork:$AllowNetwork
}
& dotnet build "$root/harness-dotnet" -c Release -m:1
if ($LASTEXITCODE) { throw "Harness build failed" }
$dll = "$root/harness-dotnet/bin/Release/net10.0/Audit.dll"
$rust = "$root/.build/rust-target/release/vtracer-audit.exe"
& dotnet $dll prepare $root
if ($LASTEXITCODE) { throw "Preparation failed" }
& python "$root/generate.py"
if ($LASTEXITCODE) { throw "Fixture generation failed" }
$run = "$root/.build/stabilization-" + (Get-Date -Format "yyyyMMdd-HHmmss") + "-" + [Guid]::NewGuid().ToString("N")
foreach ($name in @("cases", "water")) {
    New-Item -ItemType Directory -Force "$run/$name/.build" | Out-Null
    Copy-Item "$root/.build/inputs" "$run/$name/.build/inputs" -Recurse
}
Copy-Item "$root/.build/jobs.tsv" "$run/cases/.build/jobs.tsv"
Get-Content "$root/.build/jobs.tsv" | Where-Object { $_ -match '^id\t|\twater\t' } |
    Set-Content -Encoding utf8NoBOM "$run/water/.build/jobs.tsv"
$previousFilter = $env:VTRACER_AUDIT_FILTER
try {
    $env:VTRACER_AUDIT_FILTER = '^(forest|luciano|thin|holes|junction|checker)-color-cutout-(polygon|pixel)$'
    & dotnet $dll run "$run/cases" 1 3
    if ($LASTEXITCODE) { throw "Polygon benchmark failed" }
    & dotnet $dll render "$run/cases"
    if ($LASTEXITCODE) { throw "Rendering failed" }
    & dotnet $dll gradient-bench "$run/cases"
    if ($LASTEXITCODE) { throw "Gradient benchmark failed" }
    if ($Potrace) { & dotnet $dll thin-bench "$run/cases" $Potrace }
    else { & dotnet $dll thin-bench "$run/cases" }
    if ($LASTEXITCODE) { throw "Thin-line benchmark failed" }
    $env:VTRACER_AUDIT_FILTER = 'water$'
    foreach ($round in @(1, 2, 3)) {
        & dotnet $dll run "$run/water" 2 7
        if ($LASTEXITCODE) { throw "Watershed .NET benchmark failed" }
        Copy-Item "$run/water/results/dotnet/timings.tsv" "$run/water/crop$round-dotnet.tsv"
        & $rust "$run/water" 2 7
        if ($LASTEXITCODE) { throw "Watershed Rust benchmark failed" }
        Copy-Item "$run/water/results/rust/timings.tsv" "$run/water/crop$round-rust.tsv"
    }
    & python "$root/summarize-stabilization.py" "$run/water" crop
    if ($LASTEXITCODE) { throw "Summary failed" }
} finally { $env:VTRACER_AUDIT_FILTER = $previousFilter }
Write-Output "Results: $run"
