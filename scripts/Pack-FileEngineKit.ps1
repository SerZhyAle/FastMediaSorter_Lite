<#
.SYNOPSIS
    Packs the Sza.FileEngineKit package into the local feed and runs E6 read-back verification (FMSWIN-1283).

.DESCRIPTION
    The pack step of the shared Windows FileDO engine client package (WINDOWS-FILE-ENGINE v0.1 rule 11,
    conformance E6), reusing scripts/lib/KitLibraryGate.ps1 (FMSWIN-1388) and modelled on
    scripts/Pack-ScheduledKit.ps1 and scripts/Pack-ExchangeKit.ps1:
    copies the root LICENSE to dist\nuget\LICENSE.txt, writes dist\nuget\fileenginekit\sza-library.json
    via Write-KitLibraryManifest (SIBLING-INVOCATION 0.7, WINDOWS-FILE-ENGINE 0.1), resolves the previous
    release baseline via Resolve-KitBaselinePackage (-RequireBaseline) for .NET SDK package validation,
    packs src/FileEngineKit (multi-targeted across net48, net8.0-windows, and net10.0-windows) at its
    package version with the MIT licence into dist\nuget - the local feed folder, git-ignored, the only
    destination - writes the package's SHA-256 sidecar (<package>.nupkg.sha256 in "<hash>  <filename>\n"
    format), verifies the produced package by reading back its sidecar, nuspec, packed LICENSE.txt, all
    three target-framework DLLs, absence of WinForms/WPF framework references, and absence of
    external/copyleft dependencies, runs the canon library gate strictly (tools/harness/libraries/pack-gate.ps1
    via Invoke-KitLibraryPackGate -RequireGate), then clears the exact sza.fileenginekit/<version> folder
    from the NuGet global-packages cache on install or dev-only overwrite.

    Immutability guard (FMSWIN-1314): packs into a temporary stage folder first, runs E6 read-back
    verification and strict pack-gate.ps1 enforcement before touching dist\nuget, and refuses (exit 1)
    to overwrite an existing Sza.FileEngineKit.<version>.nupkg in dist\nuget or in NuGet's
    global-packages cache when its content differs, unless -AllowOverwriteSameVersion is passed
    (dev-only override).

    With -VerifyOnly, skips copying LICENSE, dotnet pack, baseline resolution, the immutability guard,
    pack-gate.ps1, and cache-busting and runs the E6 read-back verification against an existing .nupkg
    and its .sha256 sidecar (optionally overridden with -PackagePath).

.NOTES
    Exit codes:
      0 - packed (or existing identical package kept, or verified with -VerifyOnly), hashed, E6-verified and cache-synced;
      1 - the pack, the hash, the cache-bust, the immutability guard, the baseline check, pack-gate.ps1 or an E6 verification check failed;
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
    [switch]$RequireGate
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\KitPackImmutability.ps1')
. (Join-Path $PSScriptRoot 'lib\KitLibraryGate.ps1')
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }

trap {
    Write-Host "  $($_.Exception.Message)"
    Write-Host "Pack-FileEngineKit: COULD NOT VERIFY (the pack could not complete)"
    exit 2
}

$Root = [IO.Path]::GetFullPath($Root)
$kitProject = Join-Path $Root 'src\FileEngineKit\Sza.FileEngineKit.vbproj'
$licenceSource = Join-Path $Root 'LICENSE'
$feed = Join-Path $Root 'dist\nuget'
$logDir = Join-Path $Root 'temp'

function Get-ProjectVersion([string]$ProjectPath) {
    if (-not (Test-FileDoPath -Path $ProjectPath -PathType Leaf)) { return $null }
    $xml = [xml](Read-FileDoText -Path $ProjectPath)
    return ($xml.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1)
}

function Test-FileEngineKitPackage {
    param(
        [Parameter(Mandatory)][string]$TargetNupkg,
        [Parameter(Mandatory)][string]$SidecarPath,
        [Parameter(Mandatory)][string]$ExpectedVer,
        [Parameter(Mandatory)][string]$ExpectedHash,
        [Parameter(Mandatory)][string]$ScratchRoot
    )
    $problems = [System.Collections.Generic.List[string]]::new()
    $targetName = [IO.Path]::GetFileName($TargetNupkg)

    if (-not (Test-FileDoPath -Path $SidecarPath -PathType Leaf)) {
        $problems.Add("the .sha256 sidecar file is missing ($SidecarPath)")
    } else {
        $shaRaw = Read-FileDoText -Path $SidecarPath
        $shaMatch = [regex]::Match($shaRaw, '\A([0-9a-f]{64})  ([^\r\n]+)\n\z')
        if (-not $shaMatch.Success) {
            $problems.Add('the .sha256 sidecar does not match "<64-hex>  <filename>\n"')
        } else {
            $readHash = $shaMatch.Groups[1].Value
            $readName = $shaMatch.Groups[2].Value
            if ($readName -cne $targetName) {
                $problems.Add("the .sha256 sidecar names '$readName', expected '$targetName'")
            }
            if ($readHash -cne $ExpectedHash) {
                $problems.Add('the .sha256 file does not match the package')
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
    $inspectScratch = Join-Path $ScratchRoot ("pack-fileenginekit-inspect-" + [guid]::NewGuid().ToString('N').Substring(0, 8))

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

            if ($id -cne 'Sza.FileEngineKit') { $problems.Add("nuspec id is '$id'") }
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
                } else {
                    $problems.Add("unexpected frameworkReference '$frName'")
                }
            }

            foreach ($fa in $nuspec.GetElementsByTagName('frameworkAssembly')) {
                $faName = $fa.GetAttribute('assemblyName')
                if ($faName -ieq 'System.Web.Extensions') { continue }
                if ($faName -match 'Windows\.Forms|PresentationCore|PresentationFramework|WindowsBase|System\.Xaml') {
                    $problems.Add("forbidden WinForms/WPF frameworkAssembly '$faName'")
                } else {
                    $problems.Add("unexpected frameworkAssembly '$faName'")
                }
            }

            foreach ($dep in $nuspec.GetElementsByTagName('dependency')) {
                $depId = $dep.GetAttribute('id')
                $depVer = $dep.GetAttribute('version')
                $problems.Add("unexpected external dependency '$depId' ($depVer)")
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

        foreach ($tfmCheck in @(
            @{ label = 'lib/net48/Sza.FileEngineKit.dll'; pattern = '^lib/net48/Sza\.FileEngineKit\.dll$' },
            @{ label = 'lib/net8.0-windows*/Sza.FileEngineKit.dll'; pattern = '^lib/net8\.0-windows[^/]*/Sza\.FileEngineKit\.dll$' },
            @{ label = 'lib/net10.0-windows*/Sza.FileEngineKit.dll'; pattern = '^lib/net10\.0-windows[^/]*/Sza\.FileEngineKit\.dll$' }
        )) {
            if (-not ($entryPaths | Where-Object { $_ -match $tfmCheck.pattern })) {
                $problems.Add("'$($tfmCheck.label)' is not inside the package")
            }
        }
    } finally {
        Remove-FileDoItem -Path $inspectScratch -Permanent -IgnoreErrors
    }

    return @($problems)
}

if ($VerifyOnly) {
    $expectedVersion = Get-ProjectVersion $kitProject
    if (-not $expectedVersion) { $expectedVersion = '0.1.0' }
    $packageVersion = Get-NuGetVersion $expectedVersion
    if ($PackagePath) {
        $nupkgPath = [IO.Path]::GetFullPath($PackagePath)
    } else {
        if (-not (Test-FileDoPath -Path $kitProject -PathType Leaf)) {
            Write-Host 'Pack-FileEngineKit: COULD NOT VERIFY (src/FileEngineKit/Sza.FileEngineKit.vbproj is missing)'
            exit 2
        }
        $nupkgPath = Join-Path $feed "Sza.FileEngineKit.$packageVersion.nupkg"
    }
    if (-not (Test-FileDoPath -Path $nupkgPath -PathType Leaf)) {
        Write-Host "Pack-FileEngineKit: COULD NOT VERIFY (package file is missing: $nupkgPath)"
        exit 2
    }
    if (-not (Test-FileDoPath -Path $logDir -PathType Container)) { [void](New-FileDoDirectory -Path $logDir) }
    $shaPath = "$nupkgPath.sha256"
    $hash = Get-FileDoSha256 -Path $nupkgPath
    $nupkgName = [IO.Path]::GetFileName($nupkgPath)
    Write-Host "Pack-FileEngineKit: verifying $nupkgName (E6 read-back)"
    $problems = @(Test-FileEngineKitPackage -TargetNupkg $nupkgPath -SidecarPath $shaPath -ExpectedVer $packageVersion -ExpectedHash $hash -ScratchRoot $logDir)
    if ($problems.Count -gt 0) {
        foreach ($problem in $problems) { Write-Host "  $problem" }
        Write-Host "Pack-FileEngineKit: FAIL ($nupkgName)"
        exit 1
    }
    Write-Host "Pack-FileEngineKit: verified $nupkgName (id Sza.FileEngineKit, version $packageVersion, licence MIT, 3 TFMs, zero UI/external deps, sha256 $hash)"
    exit 0
}

Write-Host "Pack-FileEngineKit: packing Sza.FileEngineKit into the local feed at $Root"
if (-not (Test-FileDoPath -Path $kitProject -PathType Leaf)) {
    Write-Host 'Pack-FileEngineKit: COULD NOT VERIFY (src/FileEngineKit/Sza.FileEngineKit.vbproj is missing)'
    exit 2
}
if (-not (Test-FileDoPath -Path $licenceSource -PathType Leaf)) {
    Write-Host 'Pack-FileEngineKit: COULD NOT VERIFY (LICENSE is missing at the repository root)'
    exit 2
}
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host 'Pack-FileEngineKit: COULD NOT VERIFY (dotnet is not on PATH)'
    exit 2
}
if (-not (Test-FileDoPath -Path $feed -PathType Container)) { [void](New-FileDoDirectory -Path $feed) }
if (-not (Test-FileDoPath -Path $logDir -PathType Container)) { [void](New-FileDoDirectory -Path $logDir) }

# 1. copy the root MIT licence text into the feed folder where the project packs it
Copy-FileDoItem -Source $licenceSource -Destination (Join-Path $feed 'LICENSE.txt') -Replace -Permanent

# 2. locate the project Version, write sza-library.json, resolve baseline, and pack into a temporary stage directory first
$expectedVersion = Get-ProjectVersion $kitProject
if (-not $expectedVersion) {
    Write-Host 'Pack-FileEngineKit: FAIL (the project declares no Version)'
    exit 1
}
$fileEngineKitContracts = @(
    [ordered]@{ id = 'SIBLING-INVOCATION'; version = '0.7' }
    [ordered]@{ id = 'WINDOWS-FILE-ENGINE'; version = '0.1' }
)
# The LIBRARY-PACKAGE manifest packed at the package root.
$manifestRes = Write-KitLibraryManifest -FeedDir $feed -KitSlug 'fileenginekit' -LibraryId 'Sza.FileEngineKit' `
    -Version $expectedVersion -Root $Root -SourceCommit $SourceCommit -Contracts $fileEngineKitContracts `
    -ScriptLabel 'Pack-FileEngineKit'
if (-not $manifestRes.Ok) {
    Write-Host "Pack-FileEngineKit: COULD NOT VERIFY ($($manifestRes.Error))"
    exit 2
}

$baselineRes = Resolve-KitBaselinePackage -FeedDir $feed -PackageId 'Sza.FileEngineKit' `
    -CurrentVersion $expectedVersion -RequireBaseline -ScriptLabel 'Pack-FileEngineKit'
if (-not $baselineRes.Ok) {
    Write-Host "Pack-FileEngineKit: FAIL ($($baselineRes.Error))"
    exit 1
}
$baselineMsBuildArgs = @($baselineRes.MsBuildArgs)

$stageDir = Join-Path $logDir ("pack-fileenginekit-stage-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
$packageVersion = Get-NuGetVersion $expectedVersion
$nupkgName = "Sza.FileEngineKit.$packageVersion.nupkg"
$commit = $null
try {
    [void](New-FileDoDirectory -Path $stageDir)
    $stepOutput = & dotnet pack $kitProject -c $Configuration -o $stageDir @baselineMsBuildArgs --nologo -v q
    if ($LASTEXITCODE -ne 0) {
        $log = Join-Path $logDir 'pack-fileenginekit-pack.log'
        [void](Write-FileDoText -Path $log -Text ((@($stepOutput | ForEach-Object { "$_" }) -join [Environment]::NewLine) + [Environment]::NewLine) -Encoding 'utf-8' -Replace)
        @($stepOutput | Where-Object { "$_" -match '\berror\b' } | Select-Object -Unique -First 20) | ForEach-Object { Write-Host "  $_" }
        Write-Host "  full output: $log"
        Write-Host "Pack-FileEngineKit: FAIL (dotnet pack exited with $LASTEXITCODE)"
        exit 1
    }

    $stagedNupkg = Join-Path $stageDir $nupkgName
    if (-not (Test-FileDoPath -Path $stagedNupkg -PathType Leaf)) {
        Write-Host "Pack-FileEngineKit: FAIL (no $nupkgName in the staging folder)"
        exit 1
    }

    # 3. E6 read-back verification against the staged package and sidecar before touching the feed
    $stagedSidecar = Write-KitPackageSidecar -NupkgPath $stagedNupkg
    if (-not $stagedSidecar.Ok) {
        Write-Host "Pack-FileEngineKit: FAIL ($($stagedSidecar.Error))"
        exit 1
    }
    $problems = @(Test-FileEngineKitPackage -TargetNupkg $stagedNupkg -SidecarPath "$stagedNupkg.sha256" -ExpectedVer $packageVersion -ExpectedHash $stagedSidecar.Sha256 -ScratchRoot $logDir)
    if ($problems.Count -gt 0) {
        foreach ($problem in $problems) { Write-Host "  $problem" }
        Write-Host "Pack-FileEngineKit: FAIL ($nupkgName)"
        exit 1
    }

    # 3b. the canon library gate: manifest, immutability against the feed, catalog vector results (always strict)
    if (-not $VectorResults) {
        Write-Host 'Pack-FileEngineKit: COULD NOT VERIFY (the library gate needs SZA_HARNESS_ROOT and -VectorResults)'
        exit 2
    }
    $gateRes = Invoke-KitLibraryPackGate -PackagePath $stagedNupkg -PublishedDir $feed `
        -ExpectedLibraryId 'Sza.FileEngineKit' -ExpectedVersion $expectedVersion `
        -ExpectedSourceCommit $manifestRes.SourceCommit `
        -VectorResults $VectorResults -HarnessRoot $HarnessRoot -CatalogRoot $CatalogRoot `
        -ScratchRoot $logDir -RequireGate -ScriptLabel 'Pack-FileEngineKit'
    if (-not $gateRes.Ok) {
        if ($gateRes.ExitCode -eq 2) {
            Write-Host "Pack-FileEngineKit: COULD NOT VERIFY ($($gateRes.Error))"
            exit 2
        }
        Write-Host "Pack-FileEngineKit: FAIL (the library gate exited with $($gateRes.ExitCode))"
        exit 1
    }

    # 4. enforce immutability against feed and global-packages cache, commit, and sync sza.fileenginekit/<version>
    $globalPackages = Get-NuGetGlobalPackagesDir -ScriptLabel 'Pack-FileEngineKit'
    if (-not $globalPackages) { exit 1 }

    $guard = Invoke-KitPackImmutabilityGuard -PackageId 'Sza.FileEngineKit' -Version $packageVersion `
        -ProjectRelPath 'src/FileEngineKit/Sza.FileEngineKit.vbproj' -StagedNupkgPath $stagedNupkg `
        -FeedDir $feed -GlobalPackagesDir $globalPackages -ScriptLabel 'Pack-FileEngineKit' `
        -AllowOverwriteSameVersion:$AllowOverwriteSameVersion
    $commit = Complete-KitPackCommit -GuardResult $guard -StagedNupkgPath $stagedNupkg `
        -GlobalPackagesDir $globalPackages -PackageId 'Sza.FileEngineKit' -Version $packageVersion `
        -ScriptLabel 'Pack-FileEngineKit'
    if (-not $commit.Ok) { exit 1 }
} finally {
    Remove-FileDoItem -Path $stageDir -Permanent -IgnoreErrors
}

Write-Host "Pack-FileEngineKit: packed $nupkgName (id Sza.FileEngineKit, licence MIT, baseline $($baselineRes.Version), gate $($gateRes.Mode), sha256 $($commit.Sha256))"
exit 0
