<#
.SYNOPSIS
    Packs the Sza.UiKit package into the local feed and reads it back (FMSWIN-0576).

.DESCRIPTION
    The pack step of the kit package: regenerates the token file (tools/Export-UiKitTokens.ps1,
    which also validates its shape), packs src/UiKit at its package version with the MIT licence
    into dist\nuget - the local feed folder, git-ignored, the only destination (owner decision
    Q523-8: nothing is published anywhere else) - verifies the produced package by reading
    its nuspec and entries back (id, version, licence expression, the licence text and the token
    file inside the package), then builds the reference gallery application (src/UiKitGallery,
    FMSWIN-0576 P3) as one framework-dependent single-file exe and places it beside the package
    with the glyph set it loads at run time, so what another project takes shows what the kit holds.

.NOTES
    Exit codes:
      0 - packed and verified (the nupkg and the gallery exe are in dist\nuget with the expected shape);
      1 - the pack, the gallery build or a verification step failed;
      2 - could not verify (a project, a tool or dotnet is missing).
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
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
    Write-Host 'Pack-UiKit: COULD NOT VERIFY (src/UiKit or tools/Export-UiKitTokens.ps1 is missing)'
    exit 2
}
if (-not (Test-Path -LiteralPath $galleryProject -PathType Leaf) -or
    -not (Test-Path -LiteralPath $glyphsDir -PathType Container)) {
    Write-Host 'Pack-UiKit: COULD NOT VERIFY (src/UiKitGallery or assets/glyphs is missing)'
    exit 2
}
$feed = Join-Path $Root 'dist\nuget'
if (-not (Test-Path -LiteralPath $feed -PathType Container)) { New-Item -Path $feed -ItemType Directory | Out-Null }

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
Copy-Item -LiteralPath $licenceSource -Destination $licenceCopy -Force

# 3. the package
& dotnet pack $kitProject -c $Configuration -o $feed --nologo -v q | Out-Null
if ($LASTEXITCODE -ne 0) {
    Write-Host "Pack-UiKit: FAIL (dotnet pack exited with $LASTEXITCODE)"
    exit 1
}

# 4. read the produced package back: nuspec fields and the packed entries
Add-Type -AssemblyName System.IO.Compression.FileSystem
$nupkg = Get-ChildItem -LiteralPath $feed -Filter 'Sza.UiKit.*.nupkg' -File |
    Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
if (-not $nupkg) {
    Write-Host 'Pack-UiKit: FAIL (no Sza.UiKit.*.nupkg in the feed)'
    exit 1
}
$problems = [System.Collections.Generic.List[string]]::new()
$zip = [IO.Compression.ZipFile]::OpenRead($nupkg.FullName)
try {
    $nuspecEntry = @($zip.Entries | Where-Object { $_.Name -like '*.nuspec' }) | Select-Object -First 1
    if (-not $nuspecEntry) {
        $problems.Add('no nuspec inside the package')
    } else {
        $reader = New-Object IO.StreamReader($nuspecEntry.Open())
        try { $nuspec = [xml]$reader.ReadToEnd() } finally { $reader.Dispose() }
        $id = $nuspec.package.metadata.id
        $version = $nuspec.package.metadata.version
        $license = $nuspec.package.metadata.license
        if ($id -cne 'Sza.UiKit') { $problems.Add("nuspec id is '$id'") }
        if (-not $version) { $problems.Add('the nuspec carries no version') }
        if (-not $license -or $license.InnerText -cne 'MIT') { $problems.Add("licence expression is '$($license.InnerText)'") }
    }
    foreach ($expected in @('LICENSE.txt', 'content/uikit-tokens.json')) {
        if (-not ($zip.Entries | Where-Object { $_.FullName -ceq $expected })) {
            $problems.Add("'$expected' is not inside the package")
        }
    }
    $licenceEntry = @($zip.Entries | Where-Object { $_.FullName -ceq 'LICENSE.txt' }) | Select-Object -First 1
    if ($licenceEntry) {
        $reader = New-Object IO.StreamReader($licenceEntry.Open())
        try { $licenceText = $reader.ReadToEnd() } finally { $reader.Dispose() }
        if (-not $licenceText.StartsWith('MIT License', [StringComparison]::Ordinal)) {
            $problems.Add("the packed licence text does not start with 'MIT License'")
        }
    }
} finally {
    $zip.Dispose()
}
if ($problems.Count -gt 0) {
    foreach ($problem in $problems) { Write-Host "  $problem" }
    Write-Host "Pack-UiKit: FAIL ($($nupkg.Name))"
    exit 1
}

# 5. the gallery application (FMSWIN-0576 criterion 6): one framework-dependent single-file exe,
#    placed beside the package with the glyph set it loads through the host
$galleryOut = Join-Path $Root 'temp\uikit-gallery-publish'
if (Test-Path -LiteralPath $galleryOut) { Remove-Item -LiteralPath $galleryOut -Recurse -Force }
& dotnet publish $galleryProject -c $Configuration -r win-x64 --self-contained false -p:PublishSingleFile=true --nologo -v q -o $galleryOut | Out-Null
if ($LASTEXITCODE -ne 0) {
    Write-Host "Pack-UiKit: FAIL (dotnet publish of the gallery exited with $LASTEXITCODE)"
    exit 1
}
$galleryExe = Join-Path $galleryOut 'UiKitGallery.exe'
if (-not (Test-Path -LiteralPath $galleryExe -PathType Leaf)) {
    Write-Host 'Pack-UiKit: FAIL (the gallery publish produced no UiKitGallery.exe)'
    exit 1
}
Copy-Item -LiteralPath $galleryExe -Destination (Join-Path $feed 'UiKitGallery.exe') -Force
$feedGlyphs = Join-Path $feed 'glyphs'
if (-not (Test-Path -LiteralPath $feedGlyphs -PathType Container)) { New-Item -Path $feedGlyphs -ItemType Directory | Out-Null }
Get-ChildItem -LiteralPath $glyphsDir -Filter '*.svg' -File |
    ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $feedGlyphs $_.Name) -Force }
$glyphCount = (Get-ChildItem -LiteralPath $feedGlyphs -Filter '*.svg' -File).Count
if ($glyphCount -lt 1) {
    Write-Host 'Pack-UiKit: FAIL (no glyph svg was copied beside the gallery exe)'
    exit 1
}
if (-not (Test-Path -LiteralPath (Join-Path $feed 'UiKitGallery.exe') -PathType Leaf)) {
    Write-Host 'Pack-UiKit: FAIL (UiKitGallery.exe is not beside the package)'
    exit 1
}

Write-Host "Pack-UiKit: packed $($(Get-Item $nupkg.FullName).Name) (id Sza.UiKit, licence MIT, licence text and uikit-tokens.json inside)"
Write-Host "Pack-UiKit: placed UiKitGallery.exe beside the package with $glyphCount glyphs"
exit 0
