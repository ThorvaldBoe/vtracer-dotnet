param(
    [string]$FeedPath = (Join-Path $PSScriptRoot '..\.local-nuget-feed')
)

$ErrorActionPreference = 'Stop'
$resolvedFeed = (Resolve-Path -LiteralPath $FeedPath).Path

$packages = @(
    [pscustomobject]@{
        Id = 'Roots.NET'; Assembly = 'Roots'; License = 'BSD-2-Clause AND MIT'
        Dependencies = @{}
        RequiredEntries = @('README.md', 'THIRD_PARTY_NOTICES.md', 'LICENSE/LICENSE', 'LICENSES/MIT-Brent.txt')
    }
    [pscustomobject]@{
        Id = 'FloCurves.NET'; Assembly = 'FloCurves'; License = 'Apache-2.0 AND BSD-2-Clause'
        Dependencies = @{}
        RequiredEntries = @('README.md', 'THIRD_PARTY_NOTICES.md', 'LICENSE/LICENSE', 'LICENSES/roots-BSD-2-Clause.txt')
    }
    [pscustomobject]@{
        Id = 'VisionCortex.NET'; Assembly = 'VisionCortex'; License = 'MIT OR Apache-2.0'
        Dependencies = @{ 'FloCurves.NET' = '0.1.0-preview.1' }
        RequiredEntries = @('README.md', 'THIRD_PARTY_NOTICES.md', 'LICENSE/LICENSE', 'LICENSE-MIT/LICENSE-MIT', 'LICENSE-APACHE/LICENSE-APACHE')
    }
    [pscustomobject]@{
        Id = 'VTracer.NET'; Assembly = 'VTracer'; License = 'MIT OR Apache-2.0'
        Dependencies = @{ 'VisionCortex.NET' = '0.1.0-preview.1'; 'FloCurves.NET' = '0.1.0-preview.1' }
        RequiredEntries = @('README.md', 'THIRD_PARTY_NOTICES.md', 'LICENSE/LICENSE', 'LICENSE-MIT/LICENSE-MIT', 'LICENSE-APACHE/LICENSE-APACHE')
    }
)

foreach ($package in $packages) {
    $version = '0.1.0-preview.1'
    $archivePath = Join-Path $resolvedFeed "$($package.Id).$version.nupkg"
    if (-not (Test-Path -LiteralPath $archivePath -PathType Leaf)) {
        throw "Package archive is missing: $archivePath"
    }

    $archive = [System.IO.Compression.ZipFile]::OpenRead($archivePath)
    try {
        $entries = @{}
        foreach ($entry in $archive.Entries) {
            $entries[$entry.FullName] = $entry
        }

        $nuspecEntry = @($archive.Entries | Where-Object { $_.FullName.EndsWith('.nuspec', [StringComparison]::OrdinalIgnoreCase) }) | Select-Object -First 1
        if ($null -eq $nuspecEntry) { throw "$($package.Id): missing .nuspec" }
        $reader = [System.IO.StreamReader]::new($nuspecEntry.Open())
        $xml = [System.Xml.XmlDocument]::new()
        try { $xml.LoadXml($reader.ReadToEnd()) } finally { $reader.Dispose() }

        $metadata = $xml.SelectSingleNode("//*[local-name()='metadata']")
        if ($null -eq $metadata) { throw "$($package.Id): missing metadata" }
        $id = $metadata.SelectSingleNode("./*[local-name()='id']").InnerText
        $actualVersion = $metadata.SelectSingleNode("./*[local-name()='version']").InnerText
        $licenseNode = $metadata.SelectSingleNode("./*[local-name()='license']")
        $readme = $metadata.SelectSingleNode("./*[local-name()='readme']").InnerText
        $repositoryNode = $metadata.SelectSingleNode("./*[local-name()='repository']")
        if ($id -ne $package.Id) { throw "Expected package ID $($package.Id), found $id" }
        if ($actualVersion -ne $version) { throw "$($package.Id): unexpected version $actualVersion" }
        if ($null -eq $licenseNode -or $licenseNode.GetAttribute('type') -ne 'expression' -or $licenseNode.InnerText -ne $package.License) {
            throw "$($package.Id): license expression is missing or incorrect"
        }
        if ($readme -ne 'README.md' -or -not $entries.ContainsKey($readme)) {
            throw "$($package.Id): packaged README is missing or not configured in the nuspec"
        }
        if ($null -eq $repositoryNode -or [string]::IsNullOrWhiteSpace($repositoryNode.GetAttribute('url'))) {
            throw "$($package.Id): repository URL is missing"
        }

        $frameworkGroup = $metadata.SelectSingleNode(".//*[local-name()='group'][@targetFramework='net10.0']")
        if ($null -eq $frameworkGroup) { throw "$($package.Id): no net10.0 dependency group" }
        $actualDependencies = @{}
        foreach ($dependency in $frameworkGroup.SelectNodes(".//*[local-name()='dependency']")) {
            $actualDependencies[$dependency.GetAttribute('id')] = $dependency.GetAttribute('version')
        }
        if ($actualDependencies.Count -ne $package.Dependencies.Count) {
            throw "$($package.Id): expected $($package.Dependencies.Count) dependencies, found $($actualDependencies.Count)"
        }
        foreach ($dependencyId in $package.Dependencies.Keys) {
            if ($actualDependencies[$dependencyId] -ne $package.Dependencies[$dependencyId]) {
                throw "$($package.Id): dependency $dependencyId has unexpected version"
            }
        }

        $assemblyPath = "lib/net10.0/$($package.Assembly).dll"
        if (-not $entries.ContainsKey($assemblyPath)) { throw "$($package.Id): missing $assemblyPath" }
        foreach ($entryName in $package.RequiredEntries) {
            if (-not $entries.ContainsKey($entryName)) { throw "$($package.Id): missing package content $entryName" }
            if ($entries[$entryName].Length -eq 0) { throw "$($package.Id): package content $entryName is empty" }
        }

        Write-Output "PASS $($package.Id) $version — license, net10.0 assembly, dependencies, README, notices, and license files"
    }
    finally {
        $archive.Dispose()
    }
}
