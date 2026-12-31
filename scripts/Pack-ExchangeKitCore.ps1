<#
.SYNOPSIS
    Packs the Sza.ExchangeKit.Core package into the local feed and verifies it (FMSWIN-1357).

.DESCRIPTION
    The pack step of the WinForms-free, QR-decoder-free, worker-free core exchange package
    (multi-targeted across net48, net8.0-windows, and net10.0-windows), reusing
    scripts/lib/KitPackImmutability.ps1 (FMSWIN-1314) and scripts/lib/KitLibraryGate.ps1 (FMSWIN-1388)
    and modelled on scripts/Pack-FileEngineKit.ps1 and scripts/Pack-ExchangeKit.ps1:
    copies the root LICENSE to dist\nuget\LICENSE.txt, writes dist\nuget\exchangekitcore\sza-library.json
    (LIBRARY-PACKAGE 0.1/0.2: DEVICE-EXCHANGE 1.63, ANYWHERE-ACCESS 1.1, REMOTE-CONTROL 0.45,
    BROADCAST-RESOURCE 1.1), resolves any prior Sza.ExchangeKit.Core baseline package in dist\nuget\
    (clean-checkout safe unless -RequireBaseline is supplied), packs src/ExchangeKitCore at its
    YY.MMDD.HHmm version into a temporary stage directory, verifies the nuspec, MIT LICENSE.txt,
    sza-library.json, all three TFM DLLs (lib/net48/, lib/net8.0-windows*/, lib/net10.0-windows*/),
    zero WinForms/WPF references, zero ZXing.Net dependencies/entries, and zero fms-share-worker.exe
    or buildTransitive entries, runs the canon library gate (tools/harness/libraries/pack-gate.ps1 in
    strict mode when canon env vars, -VectorResults, or -RequireGate are active; CI-safe local
    manifest/nuspec validation fallback otherwise), enforces same-version immutability before
    committing to dist\nuget with a .sha256 sidecar, and clears only sza.exchangekit.core/<version>
    from the NuGet global-packages cache on install or dev-only overwrite.

.NOTES
    Exit codes:
      0 - packed (or existing identical package kept, or verified with -VerifyOnly), hashed, verified and cache-synced;
      1 - the pack, the hash, the cache-bust, the immutability guard, the baseline check, the library gate or a verification step failed;
      2 - could not verify (missing project, LICENSE, dotnet, -PackagePath, required gate input, or unexpected error).
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$Configuration = 'Release',
    [switch]$VerifyOnly,
    [string]$PackagePath = '',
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
    Write-Host "Pack-ExchangeKitCore: COULD NOT VERIFY (the pack could not complete)"
    exit 2
}

$Root = [IO.Path]::GetFullPath($Root)
$kitProject = Join-Path $Root 'src\ExchangeKitCore\Sza.ExchangeKit.Core.vbproj'
$licenceSource = Join-Path $Root 'LICENSE'
$feed = Join-Path $Root 'dist\nuget'
$logDir = Join-Path $Root 'temp'

function Get-ProjectVersion([string]$ProjectPath) {
    if (-not (Test-FileDoPath -Path $ProjectPath -PathType Leaf)) { return $null }
    $xml = [xml](Read-FileDoText -Path $ProjectPath)
    return ($xml.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1)
}

function Test-ExchangeKitCorePackage {
    param(
        [Parameter(Mandatory)][string]$TargetNupkg,
        [Parameter(Mandatory)][string]$ExpectedVer,
        [Parameter(Mandatory)][string]$ScratchRoot,
        [string]$SidecarPath = '',
        [string]$ExpectedHash = ''
    )
    $problems = [System.Collections.Generic.List[string]]::new()
    $targetName = [IO.Path]::GetFileName($TargetNupkg)

    if ($SidecarPath) {
        if (-not (Test-FileDoPath -Path $SidecarPath -PathType Leaf)) {
            $problems.Add("the .sha256 sidecar file is missing ($SidecarPath)")
        } else {
            $shaRaw = Read-FileDoText -Path $SidecarPath
            $shaMatch = [regex]::Match($shaRaw, '\A([0-9a-f]{64})  ([^\r\n]+)\n\z')
            if (-not $shaMatch.Success) {
                $problems.Add('the .sha256 sidecar does not match "<64-hex>  <filename>\n"')
            } else {
                if ($shaMatch.Groups[2].Value -cne $targetName) {
                    $problems.Add("the .sha256 sidecar names '$($shaMatch.Groups[2].Value)', expected '$targetName'")
                }
                if ($ExpectedHash -and $shaMatch.Groups[1].Value -cne $ExpectedHash) {
                    $problems.Add('the .sha256 file does not match the package')
                }
            }
        }
    }

    $entries = @(Get-FileDoArchiveEntries -Path $TargetNupkg)
    $fileEntries = @($entries | Where-Object { -not $_.isDir } | ForEach-Object {
        [pscustomobject]@{
            rawPath = [string]$_.path
            path    = ([string]$_.path).Replace('\', '/')
            name    = [string]$_.name
        }
    })
    $entryPaths = @($fileEntries | ForEach-Object { $_.path })
    $nuspecEntry = @($fileEntries | Where-Object { $_.name -like '*.nuspec' }) | Select-Object -First 1
    $licenceEntry = @($fileEntries | Where-Object { $_.path -ceq 'LICENSE.txt' }) | Select-Object -First 1
    $inspectScratch = Join-Path $ScratchRoot ("pack-exchangekitcore-inspect-" + [guid]::NewGuid().ToString('N').Substring(0, 8))

    try {
        if (-not $nuspecEntry) {
            $problems.Add('no nuspec inside the package')
        } else {
            $nuspecOut = Join-Path $inspectScratch 'package.nuspec'
            Expand-FileDoArchiveEntry -ArchivePath $TargetNupkg -EntryPath $nuspecEntry.rawPath -Destination $nuspecOut -Replace
            $nuspec = [xml](Read-FileDoText -Path $nuspecOut)
            $id = $nuspec.package.metadata.id
            $packedVersion = $nuspec.package.metadata.version
            $license = $nuspec.package.metadata.license
            $licenseText = if ($license -is [string]) { $license } elseif ($license) { $license.InnerText } else { '' }
            $licenseType = if ($license -and $license -is [System.Xml.XmlElement]) { $license.GetAttribute('type') } else { '' }

            if ($id -cne 'Sza.ExchangeKit.Core') { $problems.Add("nuspec id is '$id'") }
            if ($packedVersion -cne $ExpectedVer) { $problems.Add("nuspec version is '$packedVersion', expected '$ExpectedVer'") }
            if (-not $license -or $licenseText -cne 'MIT') {
                $problems.Add("licence expression is '$licenseText'")
            } elseif ($licenseType -and $licenseType -cne 'expression') {
                $problems.Add("licence type is '$licenseType', expected 'expression'")
            }

            foreach ($fr in $nuspec.GetElementsByTagName('frameworkReference')) {
                $frName = $fr.GetAttribute('name')
                if ($frName -match 'WindowsDesktop|WindowsForms|WPF') {
                    $problems.Add("forbidden WinForms/WPF frameworkReference '$frName'")
                }
            }

            foreach ($fa in $nuspec.GetElementsByTagName('frameworkAssembly')) {
                $faName = $fa.GetAttribute('assemblyName')
                if ($faName -match 'Windows\.Forms|PresentationCore|PresentationFramework|WindowsBase|System\.Xaml') {
                    $problems.Add("forbidden WinForms/WPF frameworkAssembly '$faName'")
                }
            }

            foreach ($dep in $nuspec.GetElementsByTagName('dependency')) {
                $depId = $dep.GetAttribute('id')
                if ($depId -match '(?i)zxing') {
                    $problems.Add("forbidden ZXing dependency '$depId'")
                }
                if ($depId -match '(?i)(WindowsForms|WindowsDesktop|PresentationFramework)') {
                    $problems.Add("forbidden UI dependency '$depId'")
                }
            }
        }

        if (-not $licenceEntry) {
            $problems.Add("'LICENSE.txt' is not inside the package")
        } else {
            $licOut = Join-Path $inspectScratch 'LICENSE.txt'
            Expand-FileDoArchiveEntry -ArchivePath $TargetNupkg -EntryPath $licenceEntry.rawPath -Destination $licOut -Replace
            $licenceContent = Read-FileDoText -Path $licOut
            if (-not $licenceContent.StartsWith('MIT License', [StringComparison]::Ordinal)) {
                $problems.Add("packed 'LICENSE.txt' does not start with 'MIT License'")
            }
        }

        if (-not ($entryPaths | Where-Object { $_ -ceq 'sza-library.json' })) {
            $problems.Add("'sza-library.json' is not inside the package")
        }

        foreach ($tfmCheck in @(
            @{ label = 'lib/net48/Sza.ExchangeKit.Core.dll'; pattern = '^lib/net48/Sza\.ExchangeKit\.Core\.dll$' },
            @{ label = 'lib/net8.0-windows*/Sza.ExchangeKit.Core.dll'; pattern = '^lib/net8\.0-windows[^/]*/Sza\.ExchangeKit\.Core\.dll$' },
            @{ label = 'lib/net10.0-windows*/Sza.ExchangeKit.Core.dll'; pattern = '^lib/net10\.0-windows[^/]*/Sza\.ExchangeKit\.Core\.dll$' }
        )) {
            if (-not ($entryPaths | Where-Object { $_ -match $tfmCheck.pattern })) {
                $problems.Add("'$($tfmCheck.label)' is not inside the package")
            }
        }

        foreach ($ep in $entryPaths) {
            if ($ep -match '(?i)fms-share-worker') {
                $problems.Add("forbidden share worker entry '$ep' inside Core package")
            }
            if ($ep -match '(?i)zxing') {
                $problems.Add("forbidden ZXing entry '$ep' inside Core package")
            }
            if ($ep -match '(?i)^buildTransitive/') {
                $problems.Add("forbidden buildTransitive entry '$ep' inside Core package")
            }
        }
    } finally {
        Remove-FileDoItem -Path $inspectScratch -Permanent -IgnoreErrors
    }

    return @($problems)
}

if ($VerifyOnly) {
    $expectedVersion = Get-ProjectVersion $kitProject
    if (-not $expectedVersion) {
        Write-Host 'Pack-ExchangeKitCore: COULD NOT VERIFY (src/ExchangeKitCore/Sza.ExchangeKit.Core.vbproj declares no Version)'
        exit 2
    }
    $packageVersion = Get-NuGetVersion $expectedVersion
    $nupkgPath = if ($PackagePath) { [IO.Path]::GetFullPath($PackagePath) } else { Join-Path $feed "Sza.ExchangeKit.Core.$packageVersion.nupkg" }
    if (-not (Test-FileDoPath -Path $nupkgPath -PathType Leaf)) {
        Write-Host "Pack-ExchangeKitCore: COULD NOT VERIFY (package file is missing: $nupkgPath)"
        exit 2
    }
    if (-not (Test-FileDoPath -Path $logDir -PathType Container)) { [void](New-FileDoDirectory -Path $logDir) }
    $hash = Get-FileDoSha256 -Path $nupkgPath
    $nupkgName = [IO.Path]::GetFileName($nupkgPath)
    Write-Host "Pack-ExchangeKitCore: verifying $nupkgName"
    $problems = @(Test-ExchangeKitCorePackage -TargetNupkg $nupkgPath -ExpectedVer $packageVersion -ScratchRoot $logDir -SidecarPath "$nupkgPath.sha256" -ExpectedHash $hash)
    if ($problems.Count -gt 0) {
        foreach ($problem in $problems) { Write-Host "  $problem" }
        Write-Host "Pack-ExchangeKitCore: FAIL ($nupkgName)"
        exit 1
    }
    Write-Host "Pack-ExchangeKitCore: verified $nupkgName (id Sza.ExchangeKit.Core, version $packageVersion, licence MIT, 3 TFMs, zero WinForms/ZXing/worker, sha256 $hash)"
    exit 0
}

Write-Host "Pack-ExchangeKitCore: packing Sza.ExchangeKit.Core into the local feed at $Root"
if (-not (Test-FileDoPath -Path $kitProject -PathType Leaf)) {
    Write-Host 'Pack-ExchangeKitCore: COULD NOT VERIFY (src/ExchangeKitCore/Sza.ExchangeKit.Core.vbproj is missing)'
    exit 2
}
if (-not (Test-FileDoPath -Path $licenceSource -PathType Leaf)) {
    Write-Host 'Pack-ExchangeKitCore: COULD NOT VERIFY (LICENSE is missing at the repository root)'
    exit 2
}
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host 'Pack-ExchangeKitCore: COULD NOT VERIFY (dotnet is not on PATH)'
    exit 2
}
if (-not (Test-FileDoPath -Path $feed -PathType Container)) { [void](New-FileDoDirectory -Path $feed) }
if (-not (Test-FileDoPath -Path $logDir -PathType Container)) { [void](New-FileDoDirectory -Path $logDir) }

# 1. copy the root MIT licence text into the feed folder where the project packs it
Copy-FileDoItem -Source $licenceSource -Destination (Join-Path $feed 'LICENSE.txt') -Replace -Permanent

# 2. read project version, write sza-library.json manifest, resolve any baseline, and stage pack
$version = Get-ProjectVersion $kitProject
if (-not $version) {
    Write-Host 'Pack-ExchangeKitCore: FAIL (the project declares no Version)'
    exit 1
}
$coreContracts = @(
    [ordered]@{ id = 'DEVICE-EXCHANGE'; version = '1.64' }
    [ordered]@{ id = 'ANYWHERE-ACCESS'; version = '1.1' }
    [ordered]@{ id = 'REMOTE-CONTROL'; version = '0.45' }
    [ordered]@{ id = 'BROADCAST-RESOURCE'; version = '1.1' }
)
$manifestRes = Write-KitLibraryManifest -FeedDir $feed -KitSlug 'exchangekitcore' -LibraryId 'Sza.ExchangeKit.Core' `
    -Version $version -Root $Root -SourceCommit $SourceCommit -Contracts $coreContracts `
    -ScriptLabel 'Pack-ExchangeKitCore'
if (-not $manifestRes.Ok) {
    Write-Host "Pack-ExchangeKitCore: COULD NOT VERIFY ($($manifestRes.Error))"
    exit 2
}
$baselineRes = Resolve-KitBaselinePackage -FeedDir $feed -PackageId 'Sza.ExchangeKit.Core' `
    -CurrentVersion $version -RequireBaseline:$RequireBaseline -ScriptLabel 'Pack-ExchangeKitCore'
if (-not $baselineRes.Ok) {
    Write-Host "Pack-ExchangeKitCore: FAIL ($($baselineRes.Error))"
    exit 1
}
$baselineMsBuildArgs = @($baselineRes.MsBuildArgs)
$stageDir = Join-Path $logDir ("pack-exchangekitcore-stage-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
$packageVersion = Get-NuGetVersion $version
$nupkgName = "Sza.ExchangeKit.Core.$packageVersion.nupkg"
$commit = $null
$gateMode = ''
try {
    [void](New-FileDoDirectory -Path $stageDir)
    $stepOutput = & dotnet pack $kitProject -c $Configuration -o $stageDir @baselineMsBuildArgs --nologo -v q
    if ($LASTEXITCODE -ne 0) {
        $log = Join-Path $logDir 'pack-exchangekitcore-pack.log'
        [void](Write-FileDoText -Path $log -Text ((@($stepOutput | ForEach-Object { "$_" }) -join [Environment]::NewLine) + [Environment]::NewLine) -Encoding 'utf-8' -Replace)
        @($stepOutput | Where-Object { "$_" -match '\berror\b' } | Select-Object -Unique -First 20) | ForEach-Object { Write-Host "  $_" }
        Write-Host "  full output: $log"
        Write-Host "Pack-ExchangeKitCore: FAIL (dotnet pack exited with $LASTEXITCODE)"
        exit 1
    }

    $stagedNupkg = Join-Path $stageDir $nupkgName
    if (-not (Test-FileDoPath -Path $stagedNupkg -PathType Leaf)) {
        Write-Host "Pack-ExchangeKitCore: FAIL (no $nupkgName in the staging folder)"
        exit 1
    }
    $stagedFull = Resolve-FileDoPath -Path $stagedNupkg

    # 3. read-back verification before touching the feed or global-packages cache
    $problems = @(Test-ExchangeKitCorePackage -TargetNupkg $stagedFull -ExpectedVer $packageVersion -ScratchRoot $logDir)
    if ($problems.Count -gt 0) {
        foreach ($problem in $problems) { Write-Host "  $problem" }
        Write-Host "Pack-ExchangeKitCore: FAIL ($nupkgName)"
        exit 1
    }

    # 3b. check immutability against feed and global-packages cache before gating so identical repacks
    #     (differing only in zip entry timestamps) validate the kept archive through pack-gate.ps1
    $globalPackages = Get-NuGetGlobalPackagesDir -ScriptLabel 'Pack-ExchangeKitCore'
    if (-not $globalPackages) { exit 1 }

    $guard = Invoke-KitPackImmutabilityGuard -PackageId 'Sza.ExchangeKit.Core' -Version $packageVersion `
        -ProjectRelPath 'src/ExchangeKitCore/Sza.ExchangeKit.Core.vbproj' -StagedNupkgPath $stagedFull `
        -FeedDir $feed -GlobalPackagesDir $globalPackages -ScriptLabel 'Pack-ExchangeKitCore' `
        -AllowOverwriteSameVersion:$AllowOverwriteSameVersion
    if ($guard.Action -eq 'refuse') {
        [void](Complete-KitPackCommit -GuardResult $guard -StagedNupkgPath $stagedFull `
            -GlobalPackagesDir $globalPackages -PackageId 'Sza.ExchangeKit.Core' -Version $packageVersion `
            -ScriptLabel 'Pack-ExchangeKitCore')
        exit 1
    }

    # 3c. canon library gate (strict when -RequireGate, canon env vars, or -VectorResults are supplied;
    #     CI-safe local manifest/nuspec validation fallback otherwise)
    $gateTarget = if ($guard.Action -eq 'keep-existing' -and (Test-FileDoPath -Path $guard.FinalNupkgPath -PathType Leaf)) {
        $guard.FinalNupkgPath
    } else {
        $stagedFull
    }
    $requireStrict = [bool]($RequireGate -or $HarnessRoot -or $env:SZA_HARNESS_ROOT -or $CatalogRoot -or $env:SZA_CONTRACTS_ROOT -or $VectorResults)
    $gateRes = Invoke-KitLibraryPackGate -PackagePath $gateTarget -PublishedDir $feed `
        -ExpectedLibraryId 'Sza.ExchangeKit.Core' -ExpectedVersion $version `
        -ExpectedSourceCommit $manifestRes.SourceCommit `
        -VectorResults $VectorResults -HarnessRoot $HarnessRoot -CatalogRoot $CatalogRoot `
        -ScratchRoot $logDir `
        -RequireGate:$requireStrict -AllowMissingExternalGate:(-not $requireStrict) `
        -ScriptLabel 'Pack-ExchangeKitCore'
    if (-not $gateRes.Ok) {
        if ($gateRes.ExitCode -eq 2) {
            Write-Host "Pack-ExchangeKitCore: COULD NOT VERIFY ($($gateRes.Error))"
            exit 2
        }
        Write-Host "Pack-ExchangeKitCore: FAIL ($($gateRes.Error))"
        exit 1
    }
    $gateMode = $gateRes.Mode

    # 4. commit package to feed, write/verify .sha256 sidecar, and sync sza.exchangekit.core/<version>
    $commit = Complete-KitPackCommit -GuardResult $guard -StagedNupkgPath $stagedFull `
        -GlobalPackagesDir $globalPackages -PackageId 'Sza.ExchangeKit.Core' -Version $packageVersion `
        -ScriptLabel 'Pack-ExchangeKitCore'
    if (-not $commit.Ok) { exit 1 }
} finally {
    Remove-FileDoItem -Path $stageDir -Permanent -IgnoreErrors
}

$baselineLabel = if ($baselineRes.Found) { $baselineRes.Version } else { 'none' }
Write-Host "Pack-ExchangeKitCore: packed $nupkgName (id Sza.ExchangeKit.Core, licence MIT, 3 TFMs, sza-library.json inside, zero WinForms/ZXing/worker, baseline $baselineLabel, gate $gateMode, sha256 $($commit.Sha256))"
exit 0
