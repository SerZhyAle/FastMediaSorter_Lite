<#
.SYNOPSIS
    Renders the site's Open Graph card and the repository social preview.
.DESCRIPTION
    Composes the dark family mark and the Manrope ExtraBold outlines using the family background
    (PRODUCT-IDENTITY rules 6, 24, 27 and 28). The rendition sizes come from scripts/site-facts.json.
    The repository preview is uploaded in the owner's browser as part of the release.
.PARAMETER Check
    Writes nothing. Exit 0 when the images have the declared sizes and match the input stamp, 1 otherwise.
#>
[CmdletBinding()]
param([switch]$Check)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$Art = Join-Path $PSScriptRoot 'lib/ProductIdentityArt.ps1'
. $Art
. (Join-Path $PSScriptRoot 'lib/FileDoCli.ps1')
$Root = Split-Path $PSScriptRoot -Parent
$Icon = Join-Path $Root 'assets/identity/master/mark-dark.svg'
$Wordmark = Join-Path $Root 'assets/identity/master/wordmark.svg'
$Palette = Join-Path $Root 'assets/identity/family/fastmediasorter/tokens.json'
$Stamp = Join-Path $Root 'assets/social-card.json'
$Sizes = (Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'site-facts.json') | ConvertFrom-Json).discoverability.socialCard.sizes
$Tokens = (Get-Content -Raw -LiteralPath $Palette | ConvertFrom-Json -AsHashtable).tokens
$inputs = @($PSCommandPath, $Art | ForEach-Object { [IO.File]::ReadAllText($_).Replace("`r`n", "`n") })
$inputs += @($Icon, $Wordmark, $Palette | ForEach-Object {
    Get-FileDoSha256 -Path $_ -Upper
}) + ($Sizes | ConvertTo-Json -Compress)
$InputsHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($inputs -join "`n"))).ToLowerInvariant()

if ($Check) {
    if (-not [IO.File]::Exists($Stamp) -or
        (Get-Content -Raw -LiteralPath $Stamp | ConvertFrom-Json).inputsSha256 -ne $InputsHash) {
        Write-Host 'New-SocialCard: FAIL (stale input stamp)'
        exit 1
    }
    foreach ($size in $Sizes) {
        $path = Join-Path $Root $size.file
        if (-not [IO.File]::Exists($path)) {
            Write-Host "New-SocialCard: FAIL (missing $($size.file))"
            exit 1
        }
        $image = [Drawing.Image]::FromFile($path)
        try {
            if ($image.Width -ne $size.width -or $image.Height -ne $size.height -or
                ($size.maxBytes -and (Get-Item -LiteralPath $path).Length -ge $size.maxBytes)) {
                Write-Host "New-SocialCard: FAIL (dimension or byte limit of $($size.file))"
                exit 1
            }
        } finally { $image.Dispose() }
    }
    Write-Host "New-SocialCard: the card matches its inputs ($($Sizes.Count) renderings)"
    exit 0
}

$iconShapes = Import-IdentityShape $Icon
$nameShapes = Import-IdentityShape $Wordmark -AllowCurves
$nameBounds = $nameShapes[0].Geometry.GetBounds()
$iconOffset = 216 - (120 / 0.94)
$iconSpan = 240 / 0.94

try {
    foreach ($size in $Sizes) {
        $image = [Drawing.Bitmap]::new($size.width, $size.height, [Drawing.Imaging.PixelFormat]::Format24bppRgb)
        $graphics = [Drawing.Graphics]::FromImage($image)
        try {
            $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
            $graphics.Clear([Drawing.ColorTranslator]::FromHtml($Tokens['family.background'].dark))
            $scale = [Math]::Min($size.width / 1200.0, $size.height / 630.0)
            $x = ($size.width - 1200 * $scale) / 2
            $y = ($size.height - 630 * $scale) / 2
            $iconScale = 272 * $scale / $iconSpan
            $nameScale = 680 * $scale / $nameBounds.Width
            $iconTransform = [Drawing.Drawing2D.Matrix]::new($iconScale, 0, 0, $iconScale,
                $x + 64 * $scale - $iconOffset * $iconScale, $y + 179 * $scale - $iconOffset * $iconScale)
            $nameTransform = [Drawing.Drawing2D.Matrix]::new($nameScale, 0, 0, $nameScale,
                $x + 440 * $scale - $nameBounds.Left * $nameScale,
                $y + 315 * $scale - ($nameBounds.Top + $nameBounds.Height / 2) * $nameScale)
            try {
                $graphics.Transform = $iconTransform
                foreach ($shape in $iconShapes) {
                    $brush = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($shape.Fill))
                    try { $graphics.FillPath($brush, $shape.Geometry) } finally { $brush.Dispose() }
                }
                $graphics.Transform = $nameTransform
                $textBrush = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($Tokens['family.mono.light'].light))
                try { $graphics.FillPath($textBrush, $nameShapes[0].Geometry) } finally { $textBrush.Dispose() }
            } finally { $nameTransform.Dispose(); $iconTransform.Dispose() }

            $bytes = Convert-IdentityPng $image
            if ($size.maxBytes -and $bytes.Length -ge $size.maxBytes) { throw "$($size.file) exceeds its byte limit." }
            [IO.File]::WriteAllBytes((Join-Path $Root $size.file), $bytes)
            Write-Host "  $($size.file) $($size.width)x$($size.height), $($bytes.Length) bytes"
        } finally { $graphics.Dispose(); $image.Dispose() }
    }
} finally {
    foreach ($shape in ($iconShapes + $nameShapes)) { $shape.Geometry.Dispose() }
}

$stampDoc = [ordered]@{
    '_comment' = 'Written by scripts/New-SocialCard.ps1. Never edit by hand.'
    generator = 'scripts/New-SocialCard.ps1'
    inputsSha256 = $InputsHash
    renderings = @($Sizes | ForEach-Object { [ordered]@{ file = $_.file; width = $_.width; height = $_.height } })
}
[IO.File]::WriteAllText($Stamp, (($stampDoc | ConvertTo-Json -Depth 4) -replace "`r`n", "`n") + "`n")
