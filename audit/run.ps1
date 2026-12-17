param([switch]$Build, [switch]$AllowNetwork, [string]$Ports='C:/Code/rust-library-ports', [string]$RustRepo='',
      [string]$Potrace='')
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
if ($Build) { & "$root/setup.ps1" -Ports $Ports -RustRepo $RustRepo -AllowNetwork:$AllowNetwork }
$dll="$root/harness-dotnet/bin/Release/net10.0/Audit.dll"
$rust="$root/.build/rust-target/release/vtracer-audit.exe"
& dotnet $dll prepare $root
if ($LASTEXITCODE) { throw 'Image preparation failed' }
& python "$root/generate.py"
if ($LASTEXITCODE) { throw 'Fixture generation failed' }
& dotnet $dll decode-bench $root
if ($LASTEXITCODE) { throw 'Decode benchmark failed' }
& dotnet $dll run $root 1 3
if ($LASTEXITCODE) { throw '.NET run failed' }
& $rust $root 1 3
if ($LASTEXITCODE) { throw 'Rust run failed' }
if ($Potrace) {
    & python "$root/potrace.py" $Potrace
    if ($LASTEXITCODE) { throw 'Potrace run failed' }
}
& dotnet $dll render $root
if ($LASTEXITCODE) { throw 'Rendering failed' }
foreach ($command in @('sheets','focus')) {
    & dotnet $dll $command $root
    if ($LASTEXITCODE) { throw "$command failed" }
}
& "$root/startup.ps1"
& python "$root/summarize.py"
if ($LASTEXITCODE) { throw 'Summary failed' }
& python "$root/scorecards.py"
if ($LASTEXITCODE) { throw 'Scorecards failed' }
