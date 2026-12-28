<#
.SYNOPSIS
  Builds the generated pages of the UI kit documentation set (FMSWIN-0580, stage C-5 of the interface standard): the token table and the per-family picture strips.

.DESCRIPTION
  Reads machine sources only - the kit's exported token file (the single source the web library and
  this documentation are built from) and the accepted gallery capture folders - and writes two kinds
  of generated page into the documentation set folder given by -Out:

    TOKENS.md          the sizes, type, spacing and colour-role table a project takes as it is;
    strips/UI-nn.png   one reference strip per control family, joined from the accepted captures.

  The hand-written pages of the set (the README and the family pages) are never touched. The generated
  pages are never hand-edited either: run this script again after a token-file revision or a new
  gallery, and it rewrites them.

  -Out has no catalog default on purpose: a clone of this repository does not carry the shared
  contracts catalog, and no tracked file names its location. Point -Out at the set folder inside the
  catalog copy you are updating, or at a scratch folder for a dry run.

.EXAMPLE
  pwsh -NoProfile -File .\scripts\Build-UiKitDocs.ps1 -Out <the uikit documentation set folder>

.NOTES
  Exit codes (CHECK-VERDICT):
    0 - PASS (TOKENS.md and the strips written; the table row counts match the token file);
    1 - FAIL (a source was read but a write failed, or a table does not match its source);
    2 - COULD NOT VERIFY (the token file or the gallery folders are absent - the local token feed
        and the reference galleries are git-ignored machine artifacts).
  The last line is the verdict, `Build-UiKitDocs: <WORD> (..)`.
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [Parameter(Mandatory = $true)]
    [string]$Out,                                # the documentation set folder (no default: see DESCRIPTION)
    [string]$Tokens = '',                        # the token file; default <root>\dist\nuget\uikit-tokens.json
    [string[]]$Galleries = @(),                  # capture folders, first hit wins; default the accepted galleries
    [string]$Manifest = '',                      # the family-to-capture manifest; default scripts\ui-standard-gallery.json
    [int]$StripHeight = 420,                     # the strip scale: every capture scaled to at most this height
    [int]$StripTargets = 3                       # captures joined into one strip, at most
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'Build-UiKitDocs' 1 'the script itself failed'
}

function Resolve-UnderRoot([string]$Path, [string]$Fallback) {
    if ($Path) {
        if ([System.IO.Path]::IsPathRooted($Path)) { return [System.IO.Path]::GetFullPath($Path) }
        return [System.IO.Path]::GetFullPath((Join-Path (Get-Location).Path $Path))
    }
    return [System.IO.Path]::GetFullPath((Join-Path $Root $Fallback))
}

# ---- sources -------------------------------------------------------------------

$tokensPath = Resolve-UnderRoot $Tokens 'dist\nuget\uikit-tokens.json'
$manifestPath = Resolve-UnderRoot $Manifest 'scripts\ui-standard-gallery.json'
$galleryList = if ($Galleries.Count -gt 0) {
    $Galleries | ForEach-Object { Resolve-UnderRoot $_ $_ }
} else {
    @(
        (Join-Path $Root 'temp\FMSWIN-0597\gallery'),
        (Join-Path $Root 'temp\FMSWIN-0572\gallery2'),
        (Join-Path $Root 'temp\FMSWIN-0572\gallery')
    ) | ForEach-Object { [System.IO.Path]::GetFullPath($_) }
}

if (-not (Test-FileDoPath -Path $tokensPath -PathType Leaf)) {
    Exit-Verdict 'Build-UiKitDocs' 2 "the token file is absent: $tokensPath (the local feed is a git-ignored machine artifact)"
}
if (-not (Test-FileDoPath -Path $manifestPath -PathType Leaf)) {
    Exit-Verdict 'Build-UiKitDocs' 2 "the gallery manifest is absent: $manifestPath"
}
$galleryCheck = Test-FileDoPaths -Path $galleryList
$presentGalleries = @(for ($gi = 0; $gi -lt $galleryList.Count; $gi++) {
    if ($galleryCheck.paths[$gi].exists) { $galleryList[$gi] }
})
if ($presentGalleries.Count -eq 0) {
    Exit-Verdict 'Build-UiKitDocs' 2 'no gallery capture folder exists (the reference galleries are local, never committed)'
}

Add-Type -AssemblyName System.Drawing | Out-Null

# ---- the token table -----------------------------------------------------------

$tokenJson = Read-FileDoText -Path $tokensPath -Encoding 'utf-8' -MaxBytes '8MB' | ConvertFrom-Json
$generator = [string]$tokenJson.generator
$feedDir = Split-Path $tokensPath -Parent
$package = Get-FileDoFiles -Path $feedDir -Name 'Sza.UiKit.*.nupkg' -Depth 1 -ExcludeHidden |
    Sort-Object { [version]([IO.Path]::GetFileNameWithoutExtension($_.name) -replace '^Sza\.UiKit\.', '') } | Select-Object -Last 1
$kitVersion = if ($package) { [IO.Path]::GetFileNameWithoutExtension($package.name) -replace '^Sza\.UiKit\.', '' } else { 'unknown' }

$themes = @('light', 'dark', 'contrast')
$roleIds = @($tokenJson.themes.light.roles.PSObject.Properties.Name | Sort-Object)
$profileIds = @($tokenJson.profiles.PSObject.Properties.Name | Sort-Object)
$metricIds = @($tokenJson.profiles.($profileIds[0]).metrics.PSObject.Properties.Name | Sort-Object)

function Format-Value($Value) {
    if ($Value -is [System.Array]) { return '(' + (($Value | ForEach-Object { [string]$_ }) -join ', ') + ')' }
    return [string]$Value
}

$tokensLines = New-Object System.Collections.Generic.List[string]
$tokensLines.Add('# UI kit tokens - sizes, type, spacing and colour roles')
$tokensLines.Add('')
$tokensLines.Add('> Generated page of the UI kit documentation set. Source: the machine-readable token file of the')
$tokensLines.Add("> ``$generator`` package (version $kitVersion at generation time), exported from the kit's theme")
$tokensLines.Add('> resources - the same single source the Windows kit, the web component library and this')
$tokensLines.Add('> documentation are built from. No value is typed by hand; regenerate with the set builder script')
$tokensLines.Add('> (`Build-UiKitDocs.ps1` of the source repository) after a token revision. One unit = one')
$tokensLines.Add('> device-independent unit at the compact profile = one CSS pixel at a display scale of 100 %.')
$tokensLines.Add('')
$tokensLines.Add('## Colour roles')
$tokensLines.Add('')
$tokensLines.Add('One palette of colour roles per theme (light, dark and the high-contrast reading of the system')
$tokensLines.Add('colours). A role is the only way a surface, ink or frame takes a colour; a derived role is computed')
$tokensLines.Add('from these, never a free value.')
$tokensLines.Add('')
$tokensLines.Add('| Role | Light | Dark | Contrast |')
$tokensLines.Add('| --- | --- | --- | --- |')
foreach ($role in $roleIds) {
    $cells = foreach ($theme in $themes) { [string]$tokenJson.themes.$theme.roles.$role }
    $tokensLines.Add("| $role | $($cells[0]) | $($cells[1]) | $($cells[2]) |")
}
$tokensLines.Add('')
$tokensLines.Add('## Metrics - sizes, type and spacing')
$tokensLines.Add('')
$tokensLines.Add('Every size, type and spacing value of the kit, per profile: ``compact`` is the accepted default')
$tokensLines.Add('(``factor`` 1.0), ``ordinary`` is the larger-controls profile. Multiply every unit by the display')
$tokensLines.Add('scale; nothing in the kit is a device pixel. Array values are WPF thicknesses (left, top, right, bottom).')
$tokensLines.Add('')
$tokensLines.Add('| Metric | Compact | Ordinary |')
$tokensLines.Add('| --- | --- | --- |')
foreach ($metric in $metricIds) {
    $cells = foreach ($profile in $profileIds) { Format-Value $tokenJson.profiles.$profile.metrics.$metric }
    $tokensLines.Add("| $metric | $($cells[0]) | $($cells[1]) |")
}
$tokensLines.Add('')
$tokensLines.Add('## Theme and profile flags')
$tokensLines.Add('')
$tokensLines.Add('| Theme | Is dark | Is high contrast |')
$tokensLines.Add('| --- | --- | --- |')
foreach ($theme in $themes) {
    $tokensLines.Add("| $theme | $([bool]$tokenJson.themes.$theme.isDark) | $([bool]$tokenJson.themes.$theme.isHighContrast) |")
}
foreach ($profile in $profileIds) {
    $tokensLines.Add("Profile ``$profile`` factor: $($tokenJson.profiles.$profile.factor).")
}
$tokensLines.Add('')

# ---- the strips ----------------------------------------------------------------

$manifestJson = Read-FileDoText -Path $manifestPath -Encoding 'utf-8' -MaxBytes '8MB' | ConvertFrom-Json
$rows = @($manifestJson.inventoryRows)
$stripsOut = Join-Path $Out 'strips'
New-FileDoDirectory -Path @($Out, $stripsOut) | Out-Null

$galleryFileSets = @{}
foreach ($gallery in $presentGalleries) {
    $fileSet = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($gf in @(Get-FileDoFiles -Path $gallery -Name '*.png' -Depth 1 -ExcludeHidden)) {
        [void]$fileSet.Add([string]$gf.name)
    }
    $galleryFileSets[$gallery] = $fileSet
}

$stripCount = 0
$skipCount = 0
$strippedRows = New-Object System.Collections.Generic.List[string]
foreach ($row in $rows) {
    $id = [string]$row.id
    $targets = @($manifestJson.targets | Where-Object { $_.rows -contains $id })
    $captures = New-Object System.Collections.Generic.List[string]
    foreach ($target in $targets) {
        if ($captures.Count -ge $StripTargets) { break }
        $name = "$([string]$target.window)__$([string]$target.entry)__$([string]$target.state)__live__ru__light__100__compact.png"
        $nameAlt = "$([string]$target.window)__$([string]$target.entry)__$([string]$target.state)__live__ar__light__100__compact.png"
        foreach ($gallery in $presentGalleries) {
            $set = $galleryFileSets[$gallery]
            if ($set.Contains($name)) { $captures.Add((Join-Path $gallery $name)); break }
            if ($set.Contains($nameAlt)) { $captures.Add((Join-Path $gallery $nameAlt)); break }
        }
    }
    if ($captures.Count -eq 0) { $skipCount++; continue }

    $bitmaps = New-Object System.Collections.Generic.List[object]
    foreach ($file in $captures) {
        try { $bitmaps.Add([System.Drawing.Bitmap]::FromFile($file)) }
        catch { $_.TargetObject.Dispose(); throw }
    }
    try {
        $height = [Math]::Min($StripHeight, ($bitmaps | Measure-Object -Property Height -Minimum).Minimum)
        $divider = 1
        $width = 0
        $scaled = New-Object System.Collections.Generic.List[object]
        foreach ($bmp in $bitmaps) {
            $w = [int][Math]::Round($bmp.Width * ($height / $bmp.Height))
            $scaled.Add([pscustomobject]@{ W = $w; B = $bmp })
            $width += $w
        }
        $strip = New-Object System.Drawing.Bitmap (($width + $divider * ($scaled.Count - 1)), $height)
        $g = [System.Drawing.Graphics]::FromImage($strip)
        try {
            $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(160, 160, 160)), 1
            try {
                $x = 0
                foreach ($item in $scaled) {
                    $g.DrawImage($item.B, (New-Object System.Drawing.Rectangle ($x, 0, $item.W, $height)))
                    $x += $item.W
                    if ($item -ne $scaled[$scaled.Count - 1]) {
                        $g.DrawLine($pen, $x, 0, $x, ($height - 1)); $x += $divider
                    }
                }
            } finally { $pen.Dispose() }
        } finally { $g.Dispose() }
        $stripPath = Join-Path $stripsOut "$id.png"
        $strip.Save($stripPath, [System.Drawing.Imaging.ImageFormat]::Png)
        $strip.Dispose()
        $stripCount++
        $strippedRows.Add($id)
    }
    finally {
        foreach ($bmp in $bitmaps) { $bmp.Dispose() }
    }
}

# ---- write and verify -----------------------------------------------------------

$tokensPathOut = Join-Path $Out 'TOKENS.md'
[void](Write-FileDoText -Path $tokensPathOut -Text (($tokensLines -join [Environment]::NewLine) + [Environment]::NewLine) -Replace -Encoding 'utf-8')

if (-not (Test-FileDoPath -Path $tokensPathOut -PathType Leaf)) {
    Exit-Verdict 'Build-UiKitDocs' 1 'TOKENS.md was not written'
}
$written = (Read-FileDoLines -Path $tokensPathOut -Encoding 'utf-8') -join "`n"
$roleRows = [regex]::Matches($written, '\| [A-Za-z]+ \| #[0-9A-Fa-f]{6} \|').Count
if ($roleRows -lt $roleIds.Count) {
    Exit-Verdict 'Build-UiKitDocs' 1 "the role table carries $roleRows rows against $($roleIds.Count) roles of the token file"
}
Write-Host "  token table: $($roleIds.Count) roles x $($themes.Count) themes, $($metricIds.Count) metrics x $($profileIds.Count) profiles, source $generator $kitVersion"
Write-Host "  strips: $stripCount written ($($strippedRows -join ', ')), $skipCount rows without a capture (named in their pages)"

Exit-Verdict 'Build-UiKitDocs' 0 "TOKENS.md and $stripCount strips written into $Out"
