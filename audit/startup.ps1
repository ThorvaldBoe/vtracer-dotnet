$ErrorActionPreference = 'Stop'
$net = (Resolve-Path "$PSScriptRoot/harness-dotnet/bin/Release/net10.0/Audit.exe").Path
$rust = (Resolve-Path "$PSScriptRoot/.build/rust-target/release/vtracer-audit.exe").Path
$rows = foreach ($i in 1..7) {
    foreach ($impl in @('dotnet','rust')) {
        $sw = [Diagnostics.Stopwatch]::StartNew()
        if ($impl -eq 'dotnet') { & $net startup } else { & $rust --startup }
        if ($LASTEXITCODE) { throw "$impl startup failed" }
        $sw.Stop()
        [pscustomobject]@{impl=$impl; rep=$i; wall_ms=$sw.Elapsed.TotalMilliseconds.ToString('F4',[Globalization.CultureInfo]::InvariantCulture)}
    }
}
New-Item -ItemType Directory -Force "$PSScriptRoot/results" | Out-Null
$rows | Export-Csv "$PSScriptRoot/results/startup.tsv" -Delimiter "`t" -NoTypeInformation
