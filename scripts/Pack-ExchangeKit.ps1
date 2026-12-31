<#
.SYNOPSIS
    Packs the Sza.ExchangeKit package into the local feed and reads it back (FMSWIN-0900).

.DESCRIPTION
    The pack step of the exchange client package, modelled on scripts/Pack-UiKit.ps1: packs
    src/ExchangeKit (layered on top of Sza.ExchangeKit.Core via ProjectReference, keeping the
    3 WinForms/QR files, CoreTypeForwards, public host surface, and prebuilt share worker) at its
    package version with the MIT licence into dist\nuget - the local feed folder, git-ignored, the
    only destination - writes the package's SHA-256 beside it (<package>.nupkg.sha256), verifies the
    produced package by reading its nuspec and entries back (id, version, licence expression, the
    licence text, sza-library.json, exact Sza.ExchangeKit.Core dependency pin, worker + targets,
    lib/net10.0-windows*/Sza.ExchangeKit.dll, and zero bundled Sza.ExchangeKit.Core.dll), runs the
    canon library gate (tools/harness/libraries/pack-gate.ps1 when canon env vars, -VectorResults,
    or -RequireGate are active; CI-safe local manifest/nuspec validation fallback otherwise so
    Run-ExchangeKitSample.ps1 and Run-ScheduledKitSample.ps1 stay runnable without canon tooling),
    then enforces the shared immutability guard (FMSWIN-1314) before placing the package into
    dist\nuget and clears the exact Sza.ExchangeKit/<version> entry from the NuGet global packages
    cache on install or dev-only overwrite.

    Packs into a temporary stage folder first and refuses (exit 1) to overwrite an existing
    Sza.ExchangeKit.<version>.nupkg in dist\nuget or in NuGet's global-packages cache when its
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
    Write-Host "Pack-ExchangeKit: COULD NOT VERIFY (the pack could not complete)"
    exit 2
}

$Root = [IO.Path]::GetFullPath($Root)
Write-Host "Pack-ExchangeKit: packing Sza.ExchangeKit into the local feed at $Root"

$kitProject = Join-Path $Root 'src\ExchangeKit\Sza.ExchangeKit.vbproj'
$coreProject = Join-Path $Root 'src\ExchangeKitCore\Sza.ExchangeKit.Core.vbproj'
$licenceSource = Join-Path $Root 'LICENSE'
if (-not (Test-FileDoPath -Path $kitProject -PathType Leaf)) {
    Write-Host 'Pack-ExchangeKit: COULD NOT VERIFY (src/ExchangeKit/Sza.ExchangeKit.vbproj is missing)'
    exit 2
}
if (-not (Test-FileDoPath -Path $coreProject -PathType Leaf)) {
    Write-Host 'Pack-ExchangeKit: COULD NOT VERIFY (src/ExchangeKitCore/Sza.ExchangeKit.Core.vbproj is missing)'
    exit 2
}
if (-not (Test-FileDoPath -Path $licenceSource -PathType Leaf)) {
    Write-Host 'Pack-ExchangeKit: COULD NOT VERIFY (LICENSE is missing at the repository root)'
    exit 2
}
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host 'Pack-ExchangeKit: COULD NOT VERIFY (dotnet is not on PATH)'
    exit 2
}
$feed = Join-Path $Root 'dist\nuget'
if (-not (Test-FileDoPath -Path $feed -PathType Container)) { [void](New-FileDoDirectory -Path $feed) }
$logDir = Join-Path $Root 'temp'
if (-not (Test-FileDoPath -Path $logDir -PathType Container)) { [void](New-FileDoDirectory -Path $logDir) }

# 1. the licence text, as the generated copy the project packs from the feed folder
Copy-FileDoItem -Source $licenceSource -Destination (Join-Path $feed 'LICENSE.txt') -Replace -Permanent

# 2. the versions the projects declare, sza-library.json manifest, and the package (staged before touching the feed)
$version = ([xml](Read-FileDoText -Path $kitProject)).Project.PropertyGroup |
    ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1
if (-not $version) {
    Write-Host 'Pack-ExchangeKit: FAIL (the project declares no Version)'
    exit 1
}
$coreVersion = ([xml](Read-FileDoText -Path $coreProject)).Project.PropertyGroup |
    ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1
if (-not $coreVersion) {
    Write-Host 'Pack-ExchangeKit: FAIL (src/ExchangeKitCore/Sza.ExchangeKit.Core.vbproj declares no Version)'
    exit 1
}
$corePackageVersion = Get-NuGetVersion $coreVersion
$coreNupkgPath = Join-Path $feed "Sza.ExchangeKit.Core.$corePackageVersion.nupkg"
if (-not (Test-FileDoPath -Path $coreNupkgPath -PathType Leaf)) {
    Write-Host "Pack-ExchangeKit: COULD NOT VERIFY (missing $coreNupkgPath; run scripts/Pack-ExchangeKitCore.ps1 first)"
    exit 2
}
$exchangeKitContracts = @(
    [ordered]@{ id = 'DEVICE-EXCHANGE'; version = '1.64' }
    [ordered]@{ id = 'REMOTE-CONTROL'; version = '0.45' }
    [ordered]@{ id = 'ANYWHERE-ACCESS'; version = '1.1' }
    [ordered]@{ id = 'BROADCAST-RESOURCE'; version = '1.1' }
    [ordered]@{ id = 'WORKER-IPC'; version = '0.21' }
    [ordered]@{ id = 'WORKER-LAUNCH'; version = '1.2' }
)
$manifestRes = Write-KitLibraryManifest -FeedDir $feed -KitSlug 'exchangekit' -LibraryId 'Sza.ExchangeKit' `
    -Version $version -Root $Root -SourceCommit $SourceCommit -Contracts $exchangeKitContracts `
    -ScriptLabel 'Pack-ExchangeKit'
if (-not $manifestRes.Ok) {
    Write-Host "Pack-ExchangeKit: COULD NOT VERIFY ($($manifestRes.Error))"
    exit 2
}
$baselineRes = Resolve-KitBaselinePackage -FeedDir $feed -PackageId 'Sza.ExchangeKit' `
    -CurrentVersion $version -RequireBaseline:$RequireBaseline -ScriptLabel 'Pack-ExchangeKit'
if (-not $baselineRes.Ok) {
    Write-Host "Pack-ExchangeKit: FAIL ($($baselineRes.Error))"
    exit 1
}
$baselineMsBuildArgs = @($baselineRes.MsBuildArgs)
$stageDir = Join-Path $logDir ("pack-exchangekit-stage-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
$inspectScratch = Join-Path $logDir ("pack-exchangekit-inspect-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
$packageVersion = Get-NuGetVersion $version
$nupkgName = "Sza.ExchangeKit.$packageVersion.nupkg"
$commit = $null
$gateMode = ''
try {
    [void](New-FileDoDirectory -Path $stageDir)
    $stepOutput = & dotnet pack $kitProject -c $Configuration -o $stageDir @baselineMsBuildArgs --nologo -v q
    if ($LASTEXITCODE -ne 0) {
        $log = Join-Path $logDir 'pack-exchangekit-pack.log'
        [void](Write-FileDoText -Path $log -Text ((@($stepOutput | ForEach-Object { "$_" }) -join [Environment]::NewLine) + [Environment]::NewLine) -Encoding 'utf-8' -Replace)
        @($stepOutput | Where-Object { "$_" -match '\berror\b' } | Select-Object -Unique -First 20) | ForEach-Object { Write-Host "  $_" }
        Write-Host "  full output: $log"
        Write-Host "Pack-ExchangeKit: FAIL (dotnet pack exited with $LASTEXITCODE)"
        exit 1
    }

    $stagedNupkg = Join-Path $stageDir $nupkgName
    if (-not (Test-FileDoPath -Path $stagedNupkg -PathType Leaf)) {
        Write-Host "Pack-ExchangeKit: FAIL (no $nupkgName in the staging folder)"
        exit 1
    }
    $stagedFull = Resolve-FileDoPath -Path $stagedNupkg

    # 3. read the staged package back: the nuspec fields and the packed entries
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
        if ($id -cne 'Sza.ExchangeKit') { $problems.Add("nuspec id is '$id'") }
        if ($packedVersion -cne $packageVersion) { $problems.Add("nuspec version is '$packedVersion', the package is '$packageVersion'") }
        if (-not $license -or $license.InnerText -cne 'MIT') { $problems.Add("licence expression is '$($license.InnerText)'") }
        $coreDep = @($nuspec.GetElementsByTagName('dependency') | Where-Object { $_.GetAttribute('id') -ceq 'Sza.ExchangeKit.Core' })
        if ($coreDep.Count -eq 0) {
            $problems.Add("nuspec does not declare a dependency on 'Sza.ExchangeKit.Core'")
        } else {
            foreach ($cd in $coreDep) {
                $cdVer = $cd.GetAttribute('version')
                if ($cdVer -cne "[$corePackageVersion]") {
                    $problems.Add("Sza.ExchangeKit.Core dependency version is '$cdVer', expected exact pin '[$corePackageVersion]'")
                }
            }
        }
        $cecilDep = @($nuspec.GetElementsByTagName('dependency') | Where-Object { $_.GetAttribute('id') -match '(?i)Mono\.Cecil' })
        if ($cecilDep.Count -gt 0) {
            $problems.Add("build-only dependency 'Mono.Cecil' leaked into nuspec")
        }
    }
    foreach ($expected in @('LICENSE.txt', 'sza-library.json', 'tools/fms-share-worker/fms-share-worker.exe', 'tools/fms-share-worker/fms-share-worker.exe.sha256', 'buildTransitive/Sza.ExchangeKit.targets')) {
        if (-not ($entryPaths | Where-Object { $_ -ceq $expected })) {
            $problems.Add("'$expected' is not inside the package")
        }
    }
    $outerDllEntry = @($entries | Where-Object { -not $_.isDir -and (([string]$_.path).Replace('\', '/')) -match '^lib/net10\.0-windows[^/]*/Sza\.ExchangeKit\.dll$' } | Select-Object -First 1)
    if ($outerDllEntry.Count -eq 0) {
        $problems.Add("'lib/net10.0-windows*/Sza.ExchangeKit.dll' is not inside the package")
    } else {
        $dllOut = Join-Path $inspectScratch 'Sza.ExchangeKit.dll'
        Expand-FileDoArchiveEntry -ArchivePath $stagedFull -EntryPath ([string]$outerDllEntry[0].path) -Destination $dllOut -Replace
        $dllBytes = [IO.File]::ReadAllBytes($dllOut)
        $peMs = [IO.MemoryStream]::new($dllBytes)
        $peReader = [Reflection.PortableExecutable.PEReader]::new($peMs)
        try {
            $mr = [Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($peReader)
            $fwdCount = 0
            foreach ($eh in $mr.ExportedTypes) {
                if ($mr.GetExportedType($eh).IsForwarder) { $fwdCount++ }
            }
            if ($fwdCount -lt 101) {
                $problems.Add("Sza.ExchangeKit.dll has only $fwdCount ExportedType forwarders (expected >= 101 to Sza.ExchangeKit.Core)")
            }
        } finally {
            $peReader.Dispose()
            $peMs.Dispose()
        }
    }
    if ($entryPaths | Where-Object { $_ -match '(?i)^lib/.*/Sza\.ExchangeKit\.Core\.dll$' }) {
        $problems.Add("'Sza.ExchangeKit.Core.dll' must not be bundled inside Sza.ExchangeKit lib/")
    }
    if ($entryPaths | Where-Object { $_ -match '(?i)Mono\.Cecil' }) {
        $problems.Add("'Mono.Cecil' must not be bundled inside Sza.ExchangeKit")
    }
    if ($problems.Count -gt 0) {
        foreach ($problem in $problems) { Write-Host "  $problem" }
        Write-Host "Pack-ExchangeKit: FAIL ($nupkgName)"
        exit 1
    }

    # 3b. check immutability against feed and global-packages cache before gating so identical repacks
    #     (differing only in zip entry timestamps) validate the kept archive through pack-gate.ps1
    $globalPackages = Get-NuGetGlobalPackagesDir -ScriptLabel 'Pack-ExchangeKit'
    if (-not $globalPackages) { exit 1 }

    $guard = Invoke-KitPackImmutabilityGuard -PackageId 'Sza.ExchangeKit' -Version $packageVersion `
        -ProjectRelPath 'src/ExchangeKit/Sza.ExchangeKit.vbproj' -StagedNupkgPath $stagedFull `
        -FeedDir $feed -GlobalPackagesDir $globalPackages -ScriptLabel 'Pack-ExchangeKit' `
        -AllowOverwriteSameVersion:$AllowOverwriteSameVersion
    if ($guard.Action -eq 'refuse') {
        [void](Complete-KitPackCommit -GuardResult $guard -StagedNupkgPath $stagedFull `
            -GlobalPackagesDir $globalPackages -PackageId 'Sza.ExchangeKit' -Version $packageVersion `
            -ScriptLabel 'Pack-ExchangeKit')
        exit 1
    }

    # 3c. canon library gate (strict when -RequireGate, canon env vars, or -VectorResults are supplied;
    #     CI-safe local manifest/nuspec validation fallback otherwise for callers without canon tooling)
    $gateTarget = if ($guard.Action -eq 'keep-existing' -and (Test-FileDoPath -Path $guard.FinalNupkgPath -PathType Leaf)) {
        $guard.FinalNupkgPath
    } else {
        $stagedFull
    }
    $requireStrict = [bool]($RequireGate -or $HarnessRoot -or $env:SZA_HARNESS_ROOT -or $CatalogRoot -or $env:SZA_CONTRACTS_ROOT -or $VectorResults)
    $gateRes = Invoke-KitLibraryPackGate -PackagePath $gateTarget -PublishedDir $feed `
        -ExpectedLibraryId 'Sza.ExchangeKit' -ExpectedVersion $version `
        -ExpectedSourceCommit $manifestRes.SourceCommit `
        -VectorResults $VectorResults -HarnessRoot $HarnessRoot -CatalogRoot $CatalogRoot `
        -ScratchRoot $inspectScratch `
        -RequireGate:$requireStrict -AllowMissingExternalGate:(-not $requireStrict) `
        -ScriptLabel 'Pack-ExchangeKit'
    if (-not $gateRes.Ok) {
        if ($gateRes.ExitCode -eq 2) {
            Write-Host "Pack-ExchangeKit: COULD NOT VERIFY ($($gateRes.Error))"
            exit 2
        }
        Write-Host "Pack-ExchangeKit: FAIL ($($gateRes.Error))"
        exit 1
    }
    $gateMode = $gateRes.Mode

    # 4. commit package to feed, write/verify .sha256 sidecar, and sync exact global-packages cache entry
    $commit = Complete-KitPackCommit -GuardResult $guard -StagedNupkgPath $stagedFull `
        -GlobalPackagesDir $globalPackages -PackageId 'Sza.ExchangeKit' -Version $packageVersion `
        -ScriptLabel 'Pack-ExchangeKit'
    if (-not $commit.Ok) { exit 1 }
} finally {
    Remove-FileDoItem -Path $inspectScratch -Permanent -IgnoreErrors
    Remove-FileDoItem -Path $stageDir -Permanent -IgnoreErrors
}

$baselineLabel = if ($baselineRes.Found) { $baselineRes.Version } else { 'none' }
Write-Host "Pack-ExchangeKit: packed $nupkgName (id Sza.ExchangeKit, licence MIT, sza-library.json inside, baseline $baselineLabel, gate $gateMode, sha256 $($commit.Sha256))"
exit 0
