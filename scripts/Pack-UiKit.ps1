<#
.SYNOPSIS
    Packs the Sza.UiKit package into the local feed and reads it back (FMSWIN-0576).

.DESCRIPTION
    The pack step of the kit package: regenerates the token file (scripts/Export-UiKitTokens.ps1,
    which also validates its shape), packs src/UiKit at its package version with the MIT licence
    into dist\nuget - the local feed folder, git-ignored, the only destination (owner decision
    Q523-8: nothing is published anywhere else) - verifies the produced package by reading
    its nuspec and entries back (id, version, licence expression, the licence text and the token
    file inside the package), runs the canon library gate (tools/harness/libraries/pack-gate.ps1
    when canon env vars, -VectorResults, or -RequireGate are active; CI-safe local manifest/nuspec
    validation fallback otherwise so build.ps1 and release.yml stay runnable without canon
    tooling), then builds the reference gallery application (src/UiKitGallery,
    FMSWIN-0576 P3) as one framework-dependent single-file exe and places it beside the package
    with the glyph set it loads at run time, so what another project takes shows what the kit holds,
    then clears the exact Sza.UiKit/<version> entry from the NuGet global packages cache on install
    or dev-only overwrite.

    Immutability guard (FMSWIN-1314): packs into a temporary stage folder first and refuses (exit 1)
    to overwrite an existing Sza.UiKit.<version>.nupkg in dist\nuget or in NuGet's global-packages
    cache when its content differs, unless -AllowOverwriteSameVersion is passed (dev-only override).
    Identical or timestamp-only-different repacks keep the existing feed package and cache untouched.

.NOTES
    Exit codes:
      0 - packed (or existing identical package kept), verified and cache-synced;
      1 - the pack, the gallery build, the cache-bust, the immutability guard, the library gate or a verification step failed;
      2 - could not verify (a project, a tool, dotnet, or required gate input is missing).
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
. (Join-Path $PSScriptRoot 'lib\Freshness.ps1')
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }

trap {
    Write-Host "  $($_.Exception.Message)"
    Write-Host "Pack-UiKit: COULD NOT VERIFY (the pack could not complete)"
    exit 2
}

$Root = [IO.Path]::GetFullPath($Root)
Write-Host "Pack-UiKit: packing Sza.UiKit into the local feed at $Root"

$kitProject = Join-Path $Root 'src\UiKit\Sza.UiKit.vbproj'
$galleryProject = Join-Path $Root 'src\UiKitGallery\UiKitGallery.vbproj'
$glyphsDir = Join-Path $Root 'assets\glyphs'
$exportScript = Join-Path $PSScriptRoot 'Export-UiKitTokens.ps1'
if (-not (Test-FileDoPath -Path $kitProject -PathType Leaf) -or
    -not (Test-FileDoPath -Path $exportScript -PathType Leaf)) {
    Write-Host 'Pack-UiKit: COULD NOT VERIFY (src/UiKit or scripts/Export-UiKitTokens.ps1 is missing)'
    exit 2
}
if (-not (Test-FileDoPath -Path $galleryProject -PathType Leaf) -or
    -not (Test-FileDoPath -Path $glyphsDir -PathType Container)) {
    Write-Host 'Pack-UiKit: COULD NOT VERIFY (src/UiKitGallery or assets/glyphs is missing)'
    exit 2
}
$feed = Join-Path $Root 'dist\nuget'
if (-not (Test-FileDoPath -Path $feed -PathType Container)) { [void](New-FileDoDirectory -Path $feed) }

# dotnet prints its compiler errors on stdout, so a quiet run that discards stdout fails with
# nothing but an exit code. Keep the output of each step in temp\ and, on a failure, show the
# error lines (or the tail when none matches) with the path of the full text.
$logDir = Join-Path $Root 'temp'
if (-not (Test-FileDoPath -Path $logDir -PathType Container)) { [void](New-FileDoDirectory -Path $logDir) }
function Write-StepFailure([string]$step, [object[]]$output, [string]$logName) {
    $log = Join-Path $logDir $logName
    $text = @($output | ForEach-Object { "$_" })
    [void](Write-FileDoText -Path $log -Text (($text -join [Environment]::NewLine) + [Environment]::NewLine) -Encoding 'utf-8' -Replace)
    $shown = @($text | Where-Object { $_ -match '\berror\b' } | Select-Object -Unique -First 20)
    if ($shown.Count -eq 0) { $shown = @($text | Select-Object -Last 20) }
    foreach ($line in $shown) { Write-Host "  $line" }
    Write-Host "  full output: $log"
    Write-Host "Pack-UiKit: FAIL ($step exited with $LASTEXITCODE)"
}

# 1. the token file, regenerated and shape-checked before it is packed
& pwsh -NoProfile -File $exportScript -Root $Root
if ($LASTEXITCODE -ne 0) {
    Write-Host "Pack-UiKit: FAIL (Export-UiKitTokens exited with $LASTEXITCODE)"
    exit 1
}

# 2. the licence text, as the generated copy the project packs from the feed folder
$licenceSource = Join-Path $Root 'LICENSE'
$licenceCopy = Join-Path $feed 'LICENSE.txt'
if (-not (Test-FileDoPath -Path $licenceSource -PathType Leaf)) {
    Write-Host 'Pack-UiKit: COULD NOT VERIFY (LICENSE is missing at the repository root)'
    exit 2
}
Copy-FileDoItem -Source $licenceSource -Destination $licenceCopy -Replace -Permanent

# 3. the package version declared by the project, sza-library.json manifest, and the package itself (staged before touching the feed)
$expectedVersion = ([xml](Read-FileDoText -Path $kitProject)).Project.PropertyGroup |
    ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1
if (-not $expectedVersion) {
    Write-Host 'Pack-UiKit: FAIL (src/UiKit/Sza.UiKit.vbproj declares no Version)'
    exit 1
}
$uiKitContracts = @(
    [ordered]@{ id = 'WINDOWS-UI'; version = '0.16' }
    [ordered]@{ id = 'APP-SETTINGS'; version = '0.10' }
    [ordered]@{ id = 'APP-STYLE'; version = '0.17' }
    [ordered]@{ id = 'INPUT-CHORD'; version = '0.8' }
    [ordered]@{ id = 'ICON-SET'; version = '0.55' }
    [ordered]@{ id = 'ICON-RENDER'; version = '0.29' }
    [ordered]@{ id = 'CONTEXT-HELP'; version = '0.11' }
    [ordered]@{ id = 'ABOUT-PAGE'; version = '1.1' }
)
$manifestRes = Write-KitLibraryManifest -FeedDir $feed -KitSlug 'uikit' -LibraryId 'Sza.UiKit' `
    -Version $expectedVersion -Root $Root -SourceCommit $SourceCommit -Contracts $uiKitContracts `
    -ScriptLabel 'Pack-UiKit'
if (-not $manifestRes.Ok) {
    Write-Host "Pack-UiKit: COULD NOT VERIFY ($($manifestRes.Error))"
    exit 2
}
$baselineRes = Resolve-KitBaselinePackage -FeedDir $feed -PackageId 'Sza.UiKit' `
    -CurrentVersion $expectedVersion -RequireBaseline:$RequireBaseline -ScriptLabel 'Pack-UiKit'
if (-not $baselineRes.Ok) {
    Write-Host "Pack-UiKit: FAIL ($($baselineRes.Error))"
    exit 1
}
$baselineMsBuildArgs = @($baselineRes.MsBuildArgs)
$stageDir = Join-Path $logDir ("pack-uikit-stage-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
$inspectScratch = Join-Path $logDir ("pack-uikit-inspect-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
$commit = $null
# Taken before the build, so an edit during the pack reads as stale afterwards (FMSWIN-1617).
$sourceStamp = ConvertTo-KitStampText (Get-KitSourceStamp $Root)
$packageVersion = Get-NuGetVersion $expectedVersion
$nupkgName = "Sza.UiKit.$packageVersion.nupkg"
try {
    [void](New-FileDoDirectory -Path $stageDir)
    # FMSWIN-1441: build from scratch with the SDK compiler first. Visual Studio MSBuild (the solution
    # build in build.ps1) leaves its own, byte-different DLL in bin\ that an incremental pack would take
    # as up to date, and the immutability guard below would then refuse the unchanged version.
    $stepOutput = & dotnet build $kitProject -c $Configuration --no-incremental --nologo -v q
    if ($LASTEXITCODE -ne 0) {
        Write-StepFailure 'dotnet build' $stepOutput 'pack-uikit-build.log'
        exit 1
    }
    $stepOutput = & dotnet pack $kitProject -c $Configuration -o $stageDir @baselineMsBuildArgs --nologo -v q
    if ($LASTEXITCODE -ne 0) {
        Write-StepFailure 'dotnet pack' $stepOutput 'pack-uikit-pack.log'
        exit 1
    }

    # 4. read the staged package back, check immutability against feed and global-packages cache, then commit
    $stagedNupkg = Join-Path $stageDir $nupkgName
    if (-not (Test-FileDoPath -Path $stagedNupkg -PathType Leaf)) {
        Write-Host "Pack-UiKit: FAIL (no $nupkgName in the staging folder)"
        exit 1
    }
    $stagedFull = Resolve-FileDoPath -Path $stagedNupkg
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
        $version = $nuspec.package.metadata.version
        $license = $nuspec.package.metadata.license
        if ($id -cne 'Sza.UiKit') { $problems.Add("nuspec id is '$id'") }
        if ($version -cne $packageVersion) { $problems.Add("nuspec version is '$version', the package is '$packageVersion'") }
        if (-not $license -or $license.InnerText -cne 'MIT') { $problems.Add("licence expression is '$($license.InnerText)'") }
    }
    foreach ($expected in @('LICENSE.txt', 'content/uikit-tokens.json', 'sza-library.json')) {
        if (-not ($entryPaths | Where-Object { $_ -ceq $expected })) {
            $problems.Add("'$expected' is not inside the package")
        }
    }
    $licenceEntry = @($entries | Where-Object { -not $_.isDir -and $_.path -ceq 'LICENSE.txt' }) | Select-Object -First 1
    if ($licenceEntry) {
        $licOut = Join-Path $inspectScratch 'LICENSE.txt'
        Expand-FileDoArchiveEntry -ArchivePath $stagedFull -EntryPath $licenceEntry.path -Destination $licOut -Replace
        $licenceText = Read-FileDoText -Path $licOut
        if (-not $licenceText.StartsWith('MIT License', [StringComparison]::Ordinal)) {
            $problems.Add("the packed licence text does not start with 'MIT License'")
        }
    }
    if ($problems.Count -gt 0) {
        foreach ($problem in $problems) { Write-Host "  $problem" }
        Write-Host "Pack-UiKit: FAIL ($nupkgName)"
        exit 1
    }

    # 4b. canon library gate (strict when -RequireGate, canon env vars, or -VectorResults are supplied;
    #     CI-safe local manifest/nuspec validation fallback otherwise for build.ps1 and release.yml)
    $requireStrict = [bool]($RequireGate -or $HarnessRoot -or $env:SZA_HARNESS_ROOT -or $CatalogRoot -or $env:SZA_CONTRACTS_ROOT -or $VectorResults)
    $gateRes = Invoke-KitLibraryPackGate -PackagePath $stagedFull -PublishedDir $feed `
        -ExpectedLibraryId 'Sza.UiKit' -ExpectedVersion $expectedVersion `
        -ExpectedSourceCommit $manifestRes.SourceCommit `
        -VectorResults $VectorResults -HarnessRoot $HarnessRoot -CatalogRoot $CatalogRoot `
        -ScratchRoot $inspectScratch `
        -RequireGate:$requireStrict -AllowMissingExternalGate:(-not $requireStrict) `
        -ScriptLabel 'Pack-UiKit'
    if (-not $gateRes.Ok) {
        if ($gateRes.ExitCode -eq 2) {
            Write-Host "Pack-UiKit: COULD NOT VERIFY ($($gateRes.Error))"
            exit 2
        }
        Write-Host "Pack-UiKit: FAIL ($($gateRes.Error))"
        exit 1
    }

    $globalPackages = Get-NuGetGlobalPackagesDir -ScriptLabel 'Pack-UiKit'
    if (-not $globalPackages) { exit 1 }

    $guard = Invoke-KitPackImmutabilityGuard -PackageId 'Sza.UiKit' -Version $packageVersion `
        -ProjectRelPath 'src/UiKit/Sza.UiKit.vbproj' -StagedNupkgPath $stagedFull `
        -FeedDir $feed -GlobalPackagesDir $globalPackages -ScriptLabel 'Pack-UiKit' `
        -AllowOverwriteSameVersion:$AllowOverwriteSameVersion
    $commit = Complete-KitPackCommit -GuardResult $guard -StagedNupkgPath $stagedFull `
        -GlobalPackagesDir $globalPackages -PackageId 'Sza.UiKit' -Version $packageVersion `
        -ScriptLabel 'Pack-UiKit'
    if (-not $commit.Ok) { exit 1 }
} finally {
    Remove-FileDoItem -Path $inspectScratch -Permanent -IgnoreErrors
    Remove-FileDoItem -Path $stageDir -Permanent -IgnoreErrors
}
$hash = $commit.Sha256
[void](Write-FileDoText -Path (Join-Path $feed "$nupkgName.sources") -Text $sourceStamp -Encoding 'utf-8' -Replace)

# 5. the gallery application (FMSWIN-0576 criterion 6): one framework-dependent single-file exe,
#    placed beside the package with the glyph set it loads through the host
$galleryOut = Join-Path $Root 'temp\uikit-gallery-publish'
if (Test-FileDoPath -Path $galleryOut) { Remove-FileDoItem -Path $galleryOut -Permanent }
$stepOutput = & dotnet publish $galleryProject -c $Configuration -r win-x64 --self-contained false -p:PublishSingleFile=true --nologo -v q -o $galleryOut
if ($LASTEXITCODE -ne 0) {
    Write-StepFailure 'dotnet publish of the gallery' $stepOutput 'pack-uikit-gallery.log'
    exit 1
}
$galleryExe = Join-Path $galleryOut 'UiKitGallery.exe'
if (-not (Test-FileDoPath -Path $galleryExe -PathType Leaf)) {
    Write-Host 'Pack-UiKit: FAIL (the gallery publish produced no UiKitGallery.exe)'
    exit 1
}
Copy-FileDoItem -Source $galleryExe -Destination (Join-Path $feed 'UiKitGallery.exe') -Replace -Permanent
$feedGlyphs = Join-Path $feed 'glyphs'
if (-not (Test-FileDoPath -Path $feedGlyphs -PathType Container)) { [void](New-FileDoDirectory -Path $feedGlyphs) }
Get-FileDoFiles -Path $glyphsDir -Depth 1 -Name '*.svg' -ExcludeHidden |
    ForEach-Object { Copy-FileDoItem -Source $_.fullPath -Destination (Join-Path $feedGlyphs $_.name) -Replace -Permanent }
$glyphCount = @(Get-FileDoFiles -Path $feedGlyphs -Depth 1 -Name '*.svg' -ExcludeHidden).Count
if ($glyphCount -lt 1) {
    Write-Host 'Pack-UiKit: FAIL (no glyph svg was copied beside the gallery exe)'
    exit 1
}
if (-not (Test-FileDoPath -Path (Join-Path $feed 'UiKitGallery.exe') -PathType Leaf)) {
    Write-Host 'Pack-UiKit: FAIL (UiKitGallery.exe is not beside the package)'
    exit 1
}

$gateMode = $gateRes.Mode
$baselineLabel = if ($baselineRes.Found) { $baselineRes.Version } else { 'none' }
Write-Host "Pack-UiKit: packed $($nupkgName) (id Sza.UiKit, licence MIT, licence text, uikit-tokens.json and sza-library.json inside, baseline $baselineLabel, gate $gateMode, sha256 $hash)"
Write-Host "Pack-UiKit: placed UiKitGallery.exe beside the package with $glyphCount glyphs"
exit 0
