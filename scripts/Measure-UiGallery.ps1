<#
.SYNOPSIS
Reads pixels from the pictures of a UI reference gallery: side-by-side crops, colour counts and ink extents.

.DESCRIPTION
A read-only measuring aid for a gallery study (FMSWIN-0573). It never changes a picture and it reports numbers,
not a verdict. All coordinates are device pixels of the source PNG; divide by (scale / 100) for units.

  -Mode Crop    : cuts -Rect out of every -Name, enlarges it by -Zoom and stacks the crops with labels into -Out.
  -Mode Colours : prints the most frequent colours inside -Rect of every -Name.
  -Mode Ink     : prints the bounding box of the pixels inside -Rect that differ from the rect's dominant colour.

-Name is a picture file name inside -Dir, with or without ".png". -Rect is "x,y,width,height".

Exit codes: 0 = measured, 2 = a picture or the folder is missing, or an argument is unusable.

.EXAMPLE
pwsh -NoProfile -File scripts\Measure-UiGallery.ps1 -Mode Ink -Dir temp\FMSWIN-0572\gallery2 -Name share-main__live__default__live__ru__light__100__compact -Rect 193,80,300,22
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Crop', 'Colours', 'Ink')][string]$Mode,
    [Parameter(Mandatory)][string]$Dir,
    [Parameter(Mandatory)][string[]]$Name,
    [Parameter(Mandatory)][string]$Rect,
    [ValidateRange(1, 16)][int]$Zoom = 4,
    [string]$Out,
    [ValidateRange(1, 32)][int]$Top = 6
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

function Stop-Unusable([string]$Message) {
    Write-Error $Message -ErrorAction Continue
    exit 2
}

# "pwsh -File" hands a comma-separated list over as one string.
$Name = @($Name | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$parts = @($Rect -split ',' | ForEach-Object { [int]$_ })
if ($parts.Count -ne 4) { Stop-Unusable "Rect must be x,y,width,height: $Rect" }
if ($Mode -eq 'Crop' -and -not $Out) { Stop-Unusable 'Mode Crop needs -Out.' }
if (-not (Test-FileDoPath -Path $Dir -PathType Container)) { Stop-Unusable "No such folder: $Dir" }

$resolvedDir = Resolve-FileDoPath -Path $Dir
$pictures = foreach ($n in $Name) {
    $file = if ($n.EndsWith('.png')) { $n } else { "$n.png" }
    $path = Join-Path $resolvedDir $file
    if (-not (Test-FileDoPath -Path $path -PathType Leaf)) { Stop-Unusable "No such picture: $path" }
    [pscustomobject]@{ Label = ($file -replace '__default__live', '' -replace '__compact\.png$', ''); Path = $path }
}

function Get-ClippedRect($Bitmap) {
    $area = [System.Drawing.Rectangle]::new($parts[0], $parts[1], $parts[2], $parts[3])
    $area.Intersect([System.Drawing.Rectangle]::new(0, 0, $Bitmap.Width, $Bitmap.Height))
    if ($area.Width -le 0 -or $area.Height -le 0) { Stop-Unusable "Rect $Rect lies outside the picture." }
    $area
}

function Get-ColourCounts($Bitmap, $Area) {
    $counts = @{}
    for ($y = $Area.Top; $y -lt $Area.Bottom; $y++) {
        for ($x = $Area.Left; $x -lt $Area.Right; $x++) {
            $key = $Bitmap.GetPixel($x, $y).ToArgb() -band 0xFFFFFF
            $counts[$key] = 1 + [int]$counts[$key]
        }
    }
    $counts
}

if ($Mode -eq 'Crop') {
    $labelHeight = 18
    $width = [Math]::Max($parts[2] * $Zoom, 520)
    $step = $parts[3] * $Zoom + $labelHeight + 6
    $sheet = [System.Drawing.Bitmap]::new($width, $step * @($pictures).Count)
    $graphics = [System.Drawing.Graphics]::FromImage($sheet)
    $graphics.Clear([System.Drawing.Color]::Magenta)
    $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
    $font = [System.Drawing.Font]::new('Consolas', 10)
    $top0 = 0
    foreach ($picture in $pictures) {
        $source = [System.Drawing.Bitmap]::new($picture.Path)
        $area = Get-ClippedRect $source
        $graphics.FillRectangle([System.Drawing.Brushes]::White, 0, $top0, $width, $labelHeight)
        $graphics.DrawString($picture.Label, $font, [System.Drawing.Brushes]::Black, 2, $top0 + 1)
        $target = [System.Drawing.Rectangle]::new(0, $top0 + $labelHeight, $area.Width * $Zoom, $area.Height * $Zoom)
        $graphics.DrawImage($source, $target, $area, [System.Drawing.GraphicsUnit]::Pixel)
        $source.Dispose()
        $top0 += $step
    }
    $outPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
    $outParent = Split-Path -Parent $outPath
    if ($outParent) { [void](New-FileDoDirectory -Path $outParent) }
    $sheet.Save($outPath, [System.Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose(); $sheet.Dispose()
    "written: $outPath"
    exit 0
}

foreach ($picture in $pictures) {
    $source = [System.Drawing.Bitmap]::new($picture.Path)
    $area = Get-ClippedRect $source
    $counts = Get-ColourCounts $source $area
    $ordered = @($counts.GetEnumerator() | Sort-Object Value -Descending)
    if ($Mode -eq 'Colours') {
        $list = $ordered | Select-Object -First $Top | ForEach-Object { '#{0:X6} x{1}' -f $_.Key, $_.Value }
        '{0}: {1}' -f $picture.Label, ($list -join ', ')
    }
    else {
        $ground = $ordered[0].Key
        $left = [int]::MaxValue; $upper = [int]::MaxValue; $right = -1; $lower = -1
        for ($y = $area.Top; $y -lt $area.Bottom; $y++) {
            for ($x = $area.Left; $x -lt $area.Right; $x++) {
                if (($source.GetPixel($x, $y).ToArgb() -band 0xFFFFFF) -ne $ground) {
                    if ($x -lt $left) { $left = $x }
                    if ($x -gt $right) { $right = $x }
                    if ($y -lt $upper) { $upper = $y }
                    if ($y -gt $lower) { $lower = $y }
                }
            }
        }
        if ($right -lt 0) { '{0}: no ink on #{1:X6}' -f $picture.Label, $ground }
        else { '{0}: ink x={1}..{2} y={3}..{4} on #{5:X6}' -f $picture.Label, $left, $right, $upper, $lower, $ground }
    }
    $source.Dispose()
}
exit 0
