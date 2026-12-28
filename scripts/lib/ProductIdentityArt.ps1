if (-not (Get-Command Read-FileDoText -ErrorAction SilentlyContinue)) {
    # Bootstrap FileDoCli.ps1 before helpers exist; keep native Test-Path.
    $fileDoCliPath = Join-Path $PSScriptRoot 'FileDoCli.ps1'
    if (Test-Path -LiteralPath $fileDoCliPath -PathType Leaf) { . $fileDoCliPath }
}

# The catalog family vectors use absolute, closed polygon paths (PRODUCT-IDENTITY rule 20).
# Reject new path syntax rather than silently rasterizing a later family version incorrectly.
function Import-IdentityShape([string]$Path, [switch]$AllowCurves) {
    [xml]$svg = Read-FileDoText -Path $Path
    $point = '-?\d+(?:\.\d+)? -?\d+(?:\.\d+)?'
    $segment = if ($AllowCurves) { "(?:L$point|C$point $point $point)" } else { "L$point" }
    $paths = foreach ($node in $svg.DocumentElement.ChildNodes) {
        if ($node.NodeType -eq [Xml.XmlNodeType]::Comment) { continue }
        $data = $node.GetAttribute('d')
        if ($node.LocalName -ne 'path' -or $node.Attributes.Count -ne 2 -or
            $data -cnotmatch "^(?:M$point(?:$segment){2,}Z)+$") {
            throw "Unsupported outline in $Path"
        }
        $geometry = [Drawing.Drawing2D.GraphicsPath]::new([Drawing.Drawing2D.FillMode]::Winding)
        foreach ($command in [regex]::Matches($data, "[ML]$point|C$point $point $point|Z")) {
            $code = $command.Value[0]
            if ($code -eq 'Z') { $geometry.CloseFigure(); continue }
            $coordinates = $command.Value.Substring(1).Split(' ')
            $next = [Drawing.PointF]::new([float]$coordinates[-2], [float]$coordinates[-1])
            switch ($code) {
                'M' { $geometry.StartFigure() }
                'L' { $geometry.AddLine($current, $next) }
                'C' {
                    $first = [Drawing.PointF]::new([float]$coordinates[0], [float]$coordinates[1])
                    $second = [Drawing.PointF]::new([float]$coordinates[2], [float]$coordinates[3])
                    $geometry.AddBezier($current, $first, $second, $next)
                }
            }
            $current = $next
        }
        [pscustomobject]@{ Data = $data; Fill = $node.GetAttribute('fill'); Geometry = $geometry }
    }
    return , @($paths)
}

function Get-IdentityLayers([int]$Size, [string]$Variant, [string]$Tone, [bool]$Plated = $false, [bool]$Tray = $false) {
    $mono = $Tone -in 'mono-light', 'mono-dark'
    $dark = $Tone -eq 'dark'
    $hinted = -not $mono -and -not $Plated -and $Size -in 16, 20, 24, 32
    $form = if ($mono -and -not $Tray -and $Size -ge 48) { 'mono-full' } elseif ($mono) { 'mono' } elseif ($hinted) { "small-$Size" } elseif ($Size -lt 48) { 'small' } else { 'full' }
    if ($dark -and -not $hinted) { $form += '-dark' }
    $ink = if ($mono) { $Tokens['family.' + $Tone.Replace('-', '.')].light }
    $shade = if ($mono) { $ink } else { $Tokens['family.blue.shade'][$Tone] }

    $layers = @($Shapes["masters/mark-$form.svg"].ForEach({
        $fill = $_.Fill
        if ($mono) { $fill = $ink }
        elseif ($dark -and $hinted) { $fill = $DarkColors[$fill] }
        [pscustomobject]@{ Shape = $_; Fill = $fill; Hinted = $hinted }
    }))
    if (-not $Tray -and $Size -ge 48) {
        $layers += @($Shapes['signifiers/win.svg'].ForEach({
            [pscustomobject]@{ Shape = $_; Fill = $shade; Hinted = $false }
        }))
        if ($Variant -ne 'viewer') {
            $fill = if ($Variant -eq 'debug') { $Tokens['family.debug.hue'].light } else { $shade }
            $layers += @($Shapes["badges/$Variant.svg"].ForEach({
                [pscustomobject]@{ Shape = $_; Fill = $fill; Hinted = $false }
            }))
        }
    }
    return $layers
}

function Get-IdentitySvg([int]$Size, [string]$Variant, [switch]$Adaptive, [string]$Tone = 'light') {
    $active = if ($Size -lt 48) { 240 } else { 240 / 0.94 }
    $min = [Math]::Round((432 - $active) / 2, 4)
    $svg = [Collections.Generic.List[string]]::new()
    $svg.Add("<svg xmlns=`"http://www.w3.org/2000/svg`" viewBox=`"$min $min $([Math]::Round($active, 4)) $([Math]::Round($active, 4))`">")
    if ($Adaptive) {
        $svg.Add('<style>.dark{display:none}@media(prefers-color-scheme:dark){.light{display:none}.dark{display:inline}}</style>')
    }
    $tones = if ($Adaptive) { 'light', 'dark' } else { $Tone }
    foreach ($tone in $tones) {
        if ($Adaptive) { $svg.Add("<g class=`"$tone`">") }
        # SVG uses the unhinted optical form; exact pixel hints belong to fixed-size raster frames.
        $formSize = if ($Size -lt 48) { 40 } else { $Size }
        foreach ($layer in (Get-IdentityLayers $formSize $Variant $tone)) {
            $svg.Add("<path fill=`"$($layer.Fill)`" d=`"$($layer.Shape.Data)`"/>")
        }
        if ($Adaptive) { $svg.Add('</g>') }
    }
    $svg.Add('</svg>')
    return , ([Text.Encoding]::UTF8.GetBytes(($svg -join "`n") + "`n"))
}

function New-IdentityBitmap([int]$Size, [string]$Variant, [string]$Tone = 'light', [bool]$Plated = $false, [bool]$Tray = $false) {
    $layers = @(Get-IdentityLayers $Size $Variant $Tone $Plated $Tray)
    $bmp = [Drawing.Bitmap]::new($Size, $Size, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::Half
        if ($Plated) { $g.Clear([Drawing.ColorTranslator]::FromHtml($Tokens['family.background'][$Tone])) }
        $live = if ($Plated) { $Size * 0.60 } elseif ($Size -lt 48) { $Size - 2 } else { $Size * 0.94 }
        $scale = $live / 240
        $translate = $Size / 2.0 - 216 * $scale
        $transform = [Drawing.Drawing2D.Matrix]::new($scale, 0, 0, $scale, $translate, $translate)
        try {
            foreach ($layer in $layers) {
                if ($layer.Hinted) { $g.ResetTransform() } else { $g.Transform = $transform }
                $brush = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($layer.Fill))
                try { $g.FillPath($brush, $layer.Shape.Geometry) } finally { $brush.Dispose() }
            }
        } finally { $transform.Dispose() }
    } catch {
        $bmp.Dispose()
        throw
    } finally { $g.Dispose() }
    return $bmp
}

function Convert-IdentityPng([Drawing.Bitmap]$Bitmap) {
    $stream = [IO.MemoryStream]::new()
    try { $Bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png); return , $stream.ToArray() }
    finally { $stream.Dispose() }
}
