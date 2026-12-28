<#
.SYNOPSIS
    Packs the Sza.ScheduledKit package into the local feed and reads it back (FMSWIN-0941).

.DESCRIPTION
    The pack step of the scheduled-operations package, modelled on scripts/Pack-ExchangeKit.ps1: packs
    src/ScheduledKit (which compiles the shared delete, scan and src/Resources provider files in place) at its package
    version with the MIT licence into dist\nuget - the local feed folder, git-ignored, the only
    destination - writes the package's SHA-256 beside it (<package>.nupkg.sha256), verifies the
    produced package by reading its nuspec and entries back (id, version, licence expression, the
    licence text, sza-library.json, lib/net10.0-windows*/Sza.ScheduledKit.dll inside and the
    dependencies on Sza.ExchangeKit, Sza.FileEngineKit, SSH.NET and Sza.UiKit, and none on
    Magick.NET), runs the canon
    library gate (tools/harness/libraries/pack-gate.ps1 when canon env vars, -VectorResults, or
    -RequireGate are active; CI-safe local manifest/nuspec validation fallback otherwise so
    Run-ScheduledKitSample.ps1 stays runnable without canon tooling), then enforces the shared
    immutability guard (FMSWIN-1314) before placing the package into dist\nuget and clears the exact
    Sza.ScheduledKit/<version> entry from the NuGet global packages cache on install or dev-only
    overwrite.

    Packs into a temporary stage folder first and refuses (exit 1) to overwrite an existing
    Sza.ScheduledKit.<version>.nupkg in dist\nuget or in NuGet's global-packages cache when its
    content differs, unless -AllowOverwriteSameVersion is passed (dev-only override).

.NOTES
    Exit codes:
      0 - packed (or existing identical package kept), hashed, verified and cache-synced;
      1 - the pack, the hash, the cache-bust, the immutability guard, the library gate or a verification step failed;
      2 - could not verify (the project, LICENSE, dotnet, or required gate input is missing).
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$Configuration = 'Release',
    [switch]$AllowOverwriteSameVersion,
    [string]$VectorResults = '',
    [string]$HarnessRoot = '',
    [string]$CatalogRoot = '',
    [string]$SourceCommit = '',
    [switch]$RequireGate,
    [switch]$RequireBaseline
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\KitPackImmutability.ps1')
. (Join-Path $PSScriptRoot 'lib\KitLibraryGate.ps1')
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }

trap {
    Write-Host "  $($_.Exception.Message)"
    Write-Host "Pack-ScheduledKit: COULD NOT VERIFY (the pack could not complete)"
    exit 2
}

$Root = [IO.Path]::GetFullPath($Root)
Write-Host "Pack-ScheduledKit: packing Sza.ScheduledKit into the local feed at $Root"

$kitProject = Join-Path $Root 'src\ScheduledKit\Sza.ScheduledKit.vbproj'
$licenceSource = Join-Path $Root 'LICENSE'
if (-not (Test-FileDoPath -Path $kitProject -PathType Leaf)) {
    Write-Host 'Pack-ScheduledKit: COULD NOT VERIFY (src/ScheduledKit/Sza.ScheduledKit.vbproj is missing)'
    exit 2
}
if (-not (Test-FileDoPath -Path $licenceSource -PathType Leaf)) {
    Write-Host 'Pack-ScheduledKit: COULD NOT VERIFY (LICENSE is missing at the repository root)'
    exit 2
}
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host 'Pack-ScheduledKit: COULD NOT VERIFY (dotnet is not on PATH)'
    exit 2
}
$feed = Join-Path $Root 'dist\nuget'
if (-not (Test-FileDoPath -Path $feed -PathType Container)) { [void](New-FileDoDirectory -Path $feed) }
$logDir = Join-Path $Root 'temp'
if (-not (Test-FileDoPath -Path $logDir -PathType Container)) { [void](New-FileDoDirectory -Path $logDir) }

# 1. the licence text, as the generated copy the project packs from the feed folder
Copy-FileDoItem -Source $licenceSource -Destination (Join-Path $feed 'LICENSE.txt') -Replace -Permanent

# 2. the version the project declares, sza-library.json manifest, and the package (staged before touching the feed)
$version = ([xml](Read-FileDoText -Path $kitProject)).Project.PropertyGroup |
    ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1
if (-not $version) {
    Write-Host 'Pack-ScheduledKit: FAIL (the project declares no Version)'
    exit 1
}
$scheduledKitContracts = @(
    [ordered]@{ id = 'SCHEDULED-OPERATIONS'; version = '0.5' }
    [ordered]@{ id = 'CLI-EVENT-STREAM'; version = '0.28' }
)
$manifestRes = Write-KitLibraryManifest -FeedDir $feed -KitSlug 'scheduledkit' -LibraryId 'Sza.ScheduledKit' `
    -Version $version -Root $Root -SourceCommit $SourceCommit -Contracts $scheduledKitContracts `
    -ScriptLabel 'Pack-ScheduledKit'
if (-not $manifestRes.Ok) {
    Write-Host "Pack-ScheduledKit: COULD NOT VERIFY ($($manifestRes.Error))"
    exit 2
}
$baselineRes = Resolve-KitBaselinePackage -FeedDir $feed -PackageId 'Sza.ScheduledKit' `
    -CurrentVersion $version -RequireBaseline:$RequireBaseline -ScriptLabel 'Pack-ScheduledKit'
if (-not $baselineRes.Ok) {
    Write-Host "Pack-ScheduledKit: FAIL ($($baselineRes.Error))"
    exit 1
}
$baselineMsBuildArgs = @($baselineRes.MsBuildArgs)
$stageDir = Join-Path $logDir ("pack-scheduledkit-stage-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
$inspectScratch = Join-Path $logDir ("pack-scheduledkit-inspect-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
$packageVersion = Get-NuGetVersion $version
$nupkgName = "Sza.ScheduledKit.$packageVersion.nupkg"
$commit = $null
$gateMode = ''
try {
    [void](New-FileDoDirectory -Path $stageDir)
    $stepOutput = & dotnet pack $kitProject -c $Configuration -o $stageDir @baselineMsBuildArgs --nologo -v q
    if ($LASTEXITCODE -ne 0) {
        $log = Join-Path $logDir 'pack-scheduledkit-pack.log'
        [void](Write-FileDoText -Path $log -Text ((@($stepOutput | ForEach-Object { "$_" }) -join [Environment]::NewLine) + [Environment]::NewLine) -Encoding 'utf-8' -Replace)
        @($stepOutput | Where-Object { "$_" -match '\berror\b' } | Select-Object -Unique -First 20) | ForEach-Object { Write-Host "  $_" }
        Write-Host "  full output: $log"
        Write-Host "Pack-ScheduledKit: FAIL (dotnet pack exited with $LASTEXITCODE)"
        exit 1
    }

    $stagedNupkg = Join-Path $stageDir $nupkgName
    if (-not (Test-FileDoPath -Path $stagedNupkg -PathType Leaf)) {
        Write-Host "Pack-ScheduledKit: FAIL (no $nupkgName in the staging folder)"
        exit 1
    }
    $stagedFull = Resolve-FileDoPath -Path $stagedNupkg

    # 3. read the staged package back: the nuspec fields, required dependencies and packed entries
    $problems = [System.Collections.Generic.List[string]]::new()
    $entries = @(Get-FileDoArchiveEntries -Path $stagedFull)
    $entryPaths = @($entries | Where-Object { -not $_.isDir } | ForEach-Object { $_.path })
    $nuspecEntry = @($entries | Where-Object { -not $_.isDir -and $_.name -like '*.nuspec' }) | Select-Object -First 1
    if (-not $nuspecEntry) {
        $problems.Add('no nuspec inside the package')
    } else {
        $nuspecOut = Join-Path $inspectScratch 'package.nuspec'
        Expand-FileDoArchiveEntry -ArchivePath $stagedFull -EntryPath $nuspecEntry.path -Destination $nuspecOut -Replace
        $nuspec = [xml](Read-FileDoText -Path $nuspecOut)
        $id = $nuspec.package.metadata.id
        $packedVersion = $nuspec.package.metadata.version
        $license = $nuspec.package.metadata.license
        if ($id -cne 'Sza.ScheduledKit') { $problems.Add("nuspec id is '$id'") }
        if ($packedVersion -cne $packageVersion) { $problems.Add("nuspec version is '$packedVersion', the package is '$packageVersion'") }
        if (-not $license -or $license.InnerText -cne 'MIT') { $problems.Add("licence expression is '$($license.InnerText)'") }
        $dependencyIds = @($nuspec.GetElementsByTagName('dependency') | ForEach-Object { $_.GetAttribute('id') })
        foreach ($required in 'Sza.ExchangeKit', 'Sza.FileEngineKit', 'SSH.NET', 'Sza.UiKit') {
            if ($dependencyIds -notcontains $required) { $problems.Add("the package does not depend on $required") }
        }
        # FMSWIN-1268: an image library with LGPL parts never reaches a host that only schedules files.
        foreach ($forbidden in 'Magick.NET-Q8-x64', 'Magick.NET.Core') {
            if ($dependencyIds -contains $forbidden) { $problems.Add("the package depends on $forbidden; a host that needs image work brings it itself") }
        }
    }
    foreach ($expected in @('LICENSE.txt', 'sza-library.json')) {
        if (-not ($entryPaths | Where-Object { $_ -ceq $expected })) {
            $problems.Add("'$expected' is not inside the package")
        }
    }
    if (-not ($entryPaths | Where-Object { $_ -match '^lib/net10\.0-windows[^/]*/Sza\.ScheduledKit\.dll$' })) {
        $problems.Add("'lib/net10.0-windows*/Sza.ScheduledKit.dll' is not inside the package")
    }
    if ($problems.Count -gt 0) {
        foreach ($problem in $problems) { Write-Host "  $problem" }
        Write-Host "Pack-ScheduledKit: FAIL ($nupkgName)"
        exit 1
    }

    # 3b. canon library gate (strict when -RequireGate, canon env vars, or -VectorResults are supplied;
    #     CI-safe local manifest/nuspec validation fallback otherwise for callers without canon tooling)
    $requireStrict = [bool]($RequireGate -or $HarnessRoot -or $env:SZA_HARNESS_ROOT -or $CatalogRoot -or $env:SZA_CONTRACTS_ROOT -or $VectorResults)
    $gateRes = Invoke-KitLibraryPackGate -PackagePath $stagedFull -PublishedDir $feed `
        -ExpectedLibraryId 'Sza.ScheduledKit' -ExpectedVersion $version `
        -ExpectedSourceCommit $manifestRes.SourceCommit `
        -VectorResults $VectorResults -HarnessRoot $HarnessRoot -CatalogRoot $CatalogRoot `
        -ScratchRoot $inspectScratch `
        -RequireGate:$requireStrict -AllowMissingExternalGate:(-not $requireStrict) `
        -ScriptLabel 'Pack-ScheduledKit'
    if (-not $gateRes.Ok) {
        if ($gateRes.ExitCode -eq 2) {
            Write-Host "Pack-ScheduledKit: COULD NOT VERIFY ($($gateRes.Error))"
            exit 2
        }
        Write-Host "Pack-ScheduledKit: FAIL ($($gateRes.Error))"
        exit 1
    }
    $gateMode = $gateRes.Mode

    # 4. check immutability against feed and global-packages cache, commit, and sync cache version
    $globalPackages = Get-NuGetGlobalPackagesDir -ScriptLabel 'Pack-ScheduledKit'
    if (-not $globalPackages) { exit 1 }

    $guard = Invoke-KitPackImmutabilityGuard -PackageId 'Sza.ScheduledKit' -Version $packageVersion `
        -ProjectRelPath 'src/ScheduledKit/Sza.ScheduledKit.vbproj' -StagedNupkgPath $stagedFull `
        -FeedDir $feed -GlobalPackagesDir $globalPackages -ScriptLabel 'Pack-ScheduledKit' `
        -AllowOverwriteSameVersion:$AllowOverwriteSameVersion
    $commit = Complete-KitPackCommit -GuardResult $guard -StagedNupkgPath $stagedFull `
        -GlobalPackagesDir $globalPackages -PackageId 'Sza.ScheduledKit' -Version $packageVersion `
        -ScriptLabel 'Pack-ScheduledKit'
    if (-not $commit.Ok) { exit 1 }
} finally {
    Remove-FileDoItem -Path $inspectScratch -Permanent -IgnoreErrors
    Remove-FileDoItem -Path $stageDir -Permanent -IgnoreErrors
}

$baselineLabel = if ($baselineRes.Found) { $baselineRes.Version } else { 'none' }
Write-Host "Pack-ScheduledKit: packed $nupkgName (id Sza.ScheduledKit, licence MIT, sza-library.json inside, baseline $baselineLabel, gate $gateMode, sha256 $($commit.Sha256))"
exit 0
