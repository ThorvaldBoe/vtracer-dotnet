param(
    [Parameter(Mandatory = $true)]
    [string] $RootsProject,
    [Parameter(Mandatory = $true)]
    [string] $FloCurvesProject,
    [Parameter(Mandatory = $true)]
    [string] $VisionCortexProject,
    [string] $FeedPath = (Join-Path (Split-Path -Parent $PSScriptRoot) '.local-nuget-feed')
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$nugetConfig = Join-Path $repoRoot 'NuGet.Config'
$vtracerProject = Join-Path $repoRoot 'src/VTracer/VTracer.csproj'
$webProject = Join-Path $repoRoot 'apps/VTracer.Web/VTracer.Web.csproj'
$FeedPath = [IO.Path]::GetFullPath($FeedPath)
New-Item -ItemType Directory -Force -Path $FeedPath | Out-Null

function Invoke-DotNet {
    param([Parameter(Mandatory = $true)][string[]] $Arguments)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments -join ' ') failed with exit code $LASTEXITCODE"
    }
}

function Restore-And-Pack {
    param([Parameter(Mandatory = $true)][string] $Project)
    $Project = [IO.Path]::GetFullPath($Project)
    Invoke-DotNet -Arguments @('restore', $Project, '--configfile', $nugetConfig, '-p:NuGetAudit=false')
    Invoke-DotNet -Arguments @('pack', $Project, '--configuration', 'Release', '--no-restore', '--output', $FeedPath)
}

Restore-And-Pack $RootsProject
Restore-And-Pack $FloCurvesProject
Restore-And-Pack $VisionCortexProject
Restore-And-Pack $vtracerProject

Invoke-DotNet -Arguments @('restore', $webProject, '--configfile', $nugetConfig, '-p:NuGetAudit=false')
Invoke-DotNet -Arguments @('build', $webProject, '--configuration', 'Release', '--no-restore')
& (Join-Path $PSScriptRoot 'Test-LocalNuGetConsumer.ps1') -FeedPath $FeedPath
if ($LASTEXITCODE -ne 0) { throw "Clean package consumer validation failed with exit code $LASTEXITCODE" }

Write-Host "Local NuGet packages and consumer build are ready in $FeedPath"
