<#
.SYNOPSIS
    Packs the Sza.UiKit package into the local feed and reads it back (FMSWIN-0576).

.DESCRIPTION
    The pack step of the kit package: regenerates the token file (scripts/Export-UiKitTokens.ps1,
    which also validates its shape), packs src/UiKit at its package version with the MIT licence
    into dist\nuget - the local feed folder, git-ignored, the only destination (owner decision
    Q523-8: nothing is published anywhere else) - verifies the produced package by reading
    its nuspec and entries back (id, version, licence expression, the licence text and the token
    file inside the package), then builds the reference gallery application (src/UiKitGallery,
    FMSWIN-0576 P3) as one framework-dependent single-file exe and places it beside the package
    with the glyph set it loads at run time, so what another project takes shows what the kit holds,
    then clears the Sza.UiKit entry from the NuGet global packages cache (FMSWIN-0633): the package
    version is fixed, so a consumer that restored it earlier keeps resolving the stale cached copy
    unless the exact entry is removed after a successful pack.

.NOTES
    Exit codes:
      0 - packed, verified and cache-busted (the nupkg and the gallery exe are in dist\nuget with the expected shape, and the Sza.UiKit entry is gone from the NuGet global packages cache);
      1 - the pack, the gallery build, the cache-bust or a verification step failed;
      2 - could not verify (a project, a tool or dotnet is missing).
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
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
if (-not (Test-Path -LiteralPath $kitProject -PathType Leaf) -or
    -not (Test-Path -LiteralPath $exportScript -PathType Leaf)) {
    Write-Host 'Pack-UiKit: COULD NOT VERIFY (src/UiKit or scripts/Export-UiKitTokens.ps1 is missing)'
    exit 2
}
if (-not (Test-Path -LiteralPath $galleryProject -PathType Leaf) -or
    -not (Test-Path -LiteralPath $glyphsDir -PathType Container)) {
    Write-Host 'Pack-UiKit: COULD NOT VERIFY (src/UiKitGallery or assets/glyphs is missing)'
    exit 2
}
$feed = Join-Path $Root 'dist\nuget'
if (-not (Test-Path -LiteralPath $feed -PathType Container)) { New-Item -Path $feed -ItemType Directory | Out-Null }

# dotnet prints its compiler errors on stdout, so a quiet run that discards stdout fails with
# nothing but an exit code. Keep the output of each step in temp\ and, on a failure, show the
# error lines (or the tail when none matches) with the path of the full text.
$logDir = Join-Path $Root 'temp'
if (-not (Test-Path -LiteralPath $logDir -PathType Container)) { New-Item -Path $logDir -ItemType Directory | Out-Null }
function Write-StepFailure([string]$step, [object[]]$output, [string]$logName) {
    $log = Join-Path $logDir $logName
    $text = @($output | ForEach-Object { "$_" })
    Set-Content -LiteralPath $log -Value $text -Encoding utf8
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
if (-not (Test-Path -LiteralPath $licenceSource -PathType Leaf)) {
    Write-Host 'Pack-UiKit: COULD NOT VERIFY (LICENSE is missing at the repository root)'
    exit 2
}
Copy-FileDoItem -Source $licenceSource -Destination $licenceCopy -Replace -Permanent

# 3. the package
$stepOutput = & dotnet pack $kitProject -c $Configuration -o $feed --nologo -v q
if ($LASTEXITCODE -ne 0) {
    Write-StepFailure 'dotnet pack' $stepOutput 'pack-uikit-pack.log'
    exit 1
}

# 4. read the produced package back: nuspec fields and the packed entries
$nupkg = Get-ChildItem -LiteralPath $feed -Filter 'Sza.UiKit.*.nupkg' -File |
    Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
if (-not $nupkg) {
    Write-Host 'Pack-UiKit: FAIL (no Sza.UiKit.*.nupkg in the feed)'
    exit 1
}
$problems = [System.Collections.Generic.List[string]]::new()
$entries = @(Get-FileDoArchiveEntries -Path $nupkg.FullName)
$entryPaths = @($entries | Where-Object { -not $_.isDir } | ForEach-Object { $_.path })
$nuspecEntry = @($entries | Where-Object { -not $_.isDir -and $_.name -like '*.nuspec' }) | Select-Object -First 1
$inspectScratch = Join-Path $Root ("temp\pack-uikit-inspect-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
try {
    if (-not $nuspecEntry) {
        $problems.Add('no nuspec inside the package')
    } else {
        $nuspecOut = Join-Path $inspectScratch 'package.nuspec'
        Expand-FileDoArchiveEntry -ArchivePath $nupkg.FullName -EntryPath $nuspecEntry.path -Destination $nuspecOut -Replace
        $nuspec = [xml][IO.File]::ReadAllText($nuspecOut)
        $id = $nuspec.package.metadata.id
        $version = $nuspec.package.metadata.version
        $license = $nuspec.package.metadata.license
        if ($id -cne 'Sza.UiKit') { $problems.Add("nuspec id is '$id'") }
        if (-not $version) { $problems.Add('the nuspec carries no version') }
        if (-not $license -or $license.InnerText -cne 'MIT') { $problems.Add("licence expression is '$($license.InnerText)'") }
    }
    foreach ($expected in @('LICENSE.txt', 'content/uikit-tokens.json')) {
        if (-not ($entryPaths | Where-Object { $_ -ceq $expected })) {
            $problems.Add("'$expected' is not inside the package")
        }
    }
    $licenceEntry = @($entries | Where-Object { -not $_.isDir -and $_.path -ceq 'LICENSE.txt' }) | Select-Object -First 1
    if ($licenceEntry) {
        $licOut = Join-Path $inspectScratch 'LICENSE.txt'
        Expand-FileDoArchiveEntry -ArchivePath $nupkg.FullName -EntryPath $licenceEntry.path -Destination $licOut -Replace
        $licenceText = [IO.File]::ReadAllText($licOut)
        if (-not $licenceText.StartsWith('MIT License', [StringComparison]::Ordinal)) {
            $problems.Add("the packed licence text does not start with 'MIT License'")
        }
    }
} finally {
    Remove-FileDoItem -Path $inspectScratch -Permanent -IgnoreErrors
}
if ($problems.Count -gt 0) {
    foreach ($problem in $problems) { Write-Host "  $problem" }
    Write-Host "Pack-UiKit: FAIL ($($nupkg.Name))"
    exit 1
}

# 5. the gallery application (FMSWIN-0576 criterion 6): one framework-dependent single-file exe,
#    placed beside the package with the glyph set it loads through the host
$galleryOut = Join-Path $Root 'temp\uikit-gallery-publish'
if (Test-Path -LiteralPath $galleryOut) { Remove-FileDoItem -Path $galleryOut -Permanent }
$stepOutput = & dotnet publish $galleryProject -c $Configuration -r win-x64 --self-contained false -p:PublishSingleFile=true --nologo -v q -o $galleryOut
if ($LASTEXITCODE -ne 0) {
    Write-StepFailure 'dotnet publish of the gallery' $stepOutput 'pack-uikit-gallery.log'
    exit 1
}
$galleryExe = Join-Path $galleryOut 'UiKitGallery.exe'
if (-not (Test-Path -LiteralPath $galleryExe -PathType Leaf)) {
    Write-Host 'Pack-UiKit: FAIL (the gallery publish produced no UiKitGallery.exe)'
    exit 1
}
Copy-FileDoItem -Source $galleryExe -Destination (Join-Path $feed 'UiKitGallery.exe') -Replace -Permanent
$feedGlyphs = Join-Path $feed 'glyphs'
if (-not (Test-Path -LiteralPath $feedGlyphs -PathType Container)) { New-Item -Path $feedGlyphs -ItemType Directory | Out-Null }
Get-ChildItem -LiteralPath $glyphsDir -Filter '*.svg' -File |
    ForEach-Object { Copy-FileDoItem -Source $_.FullName -Destination (Join-Path $feedGlyphs $_.Name) -Replace -Permanent }
$glyphCount = (Get-ChildItem -LiteralPath $feedGlyphs -Filter '*.svg' -File).Count
if ($glyphCount -lt 1) {
    Write-Host 'Pack-UiKit: FAIL (no glyph svg was copied beside the gallery exe)'
    exit 1
}
if (-not (Test-Path -LiteralPath (Join-Path $feed 'UiKitGallery.exe') -PathType Leaf)) {
    Write-Host 'Pack-UiKit: FAIL (UiKitGallery.exe is not beside the package)'
    exit 1
}

# 6. bust the stale same-version cache entry (FMSWIN-0633): the package version is fixed, so a
#    consumer that restored it earlier keeps resolving the cached copy; delete the exact
#    global-packages entry - the folder dotnet reports, never a computed glob, never the whole
#    cache - so the next restore re-fetches the fresh bits from the local feed
$locals = & dotnet nuget locals global-packages -l
if ($LASTEXITCODE -ne 0) {
    Write-Host 'Pack-UiKit: FAIL (dotnet nuget locals global-packages -l failed)'
    exit 1
}
$globalPackages = $null
foreach ($line in $locals) {
    if ($line -is [string] -and $line.StartsWith('global-packages:', [StringComparison]::Ordinal)) {
        $globalPackages = $line.Substring('global-packages:'.Length).Trim()
    }
}
if (-not $globalPackages) {
    Write-Host 'Pack-UiKit: FAIL (no global-packages folder in the dotnet nuget locals output)'
    exit 1
}
$cacheEntry = Join-Path $globalPackages 'sza.uikit'
if (Test-Path -LiteralPath $cacheEntry -PathType Container) {
    try {
        Remove-FileDoItem -Path $cacheEntry -Permanent
    } catch {
        Write-Host "Pack-UiKit: FAIL (the cached package copy could not be removed: $($_.Exception.Message))"
        exit 1
    }
    if (Test-Path -LiteralPath $cacheEntry -PathType Container) {
        Write-Host "Pack-UiKit: FAIL (the cached package copy is still present at $cacheEntry)"
        exit 1
    }
    Write-Host "Pack-UiKit: cleared the cached package copy at $cacheEntry (same-version repack)"
} else {
    Write-Host "Pack-UiKit: no cached package copy at $cacheEntry"
}

Write-Host "Pack-UiKit: packed $($(Get-Item $nupkg.FullName).Name) (id Sza.UiKit, licence MIT, licence text and uikit-tokens.json inside)"
Write-Host "Pack-UiKit: placed UiKitGallery.exe beside the package with $glyphCount glyphs"
exit 0
