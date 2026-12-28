<#
.SYNOPSIS
    Disposable synthetic media corpus generator for the portable viewer soak runner (FMSWIN-1026).

.DESCRIPTION
    Compatible with Windows PowerShell 5.1 and PowerShell 7. Zero repository imports.
    Generates deterministic PNG, JPEG, BMP images across two sets (set-a, set-b), a large
    image folder (large), and a synthetic PCM WAV file using built-in .NET APIs only.
    When -IncludeVideo is set, generates a short MP4 if ffmpeg is on PATH; otherwise records
    an explicit unavailable entry in corpus-manifest.json without failing.

    Safety: writes a .fms-soak-corpus.json marker and refuses to overwrite or delete any
    non-empty directory that lacks that marker.
#>

Set-StrictMode -Version Latest

$script:SoakCorpusMarkerName = '.fms-soak-corpus.json'

function New-SoakSyntheticImage {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][int]$Width,
        [Parameter(Mandatory = $true)][int]$Height,
        [Parameter(Mandatory = $true)][string]$Format,
        [Parameter(Mandatory = $true)][int]$Seed,
        [Parameter(Mandatory = $true)][string]$Label
    )
    Add-Type -AssemblyName System.Drawing
    $rng = New-Object System.Random($Seed)
    $bmp = New-Object System.Drawing.Bitmap($Width, $Height)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $c1 = [System.Drawing.Color]::FromArgb(255, $rng.Next(20, 210), $rng.Next(20, 210), $rng.Next(20, 210))
        $c2 = [System.Drawing.Color]::FromArgb(255, $rng.Next(20, 210), $rng.Next(20, 210), $rng.Next(20, 210))
        $rect = New-Object System.Drawing.Rectangle(0, 0, $Width, $Height)
        $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, $c1, $c2, [single]($rng.Next(0, 360)))
        try {
            $g.FillRectangle($brush, $rect)
        } finally {
            $brush.Dispose()
        }

        $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(95, 255, 255, 255), [single][Math]::Max(1, [int]($Width / 640)))
        try {
            $stepX = [Math]::Max(16, [int]($Width / 8))
            $stepY = [Math]::Max(16, [int]($Height / 6))
            for ($x = 0; $x -lt $Width; $x += $stepX) { $g.DrawLine($pen, $x, 0, $x, $Height) }
            for ($y = 0; $y -lt $Height; $y += $stepY) { $g.DrawLine($pen, 0, $y, $Width, $y) }
        } finally {
            $pen.Dispose()
        }

        $font = New-Object System.Drawing.Font('Arial', [single][Math]::Max(12, [int]($Height / 12)), [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
        try {
            $g.DrawString($Label, $font, [System.Drawing.Brushes]::White, [single]([int]($Width * 0.08)), [single]([int]($Height * 0.42)))
        } finally {
            $font.Dispose()
        }
    } finally {
        $g.Dispose()
    }

    try {
        switch ($Format.ToLowerInvariant()) {
            'png' { $bmp.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png) }
            'bmp' { $bmp.Save($Path, [System.Drawing.Imaging.ImageFormat]::Bmp) }
            'jpg' {
                $codec = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq 'image/jpeg' } | Select-Object -First 1
                $ep = New-Object System.Drawing.Imaging.EncoderParameters(1)
                $ep.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter([System.Drawing.Imaging.Encoder]::Quality, [long]85)
                try {
                    $bmp.Save($Path, $codec, $ep)
                } finally {
                    $ep.Dispose()
                }
            }
            default { throw "Unsupported synthetic image format: $Format" }
        }
    } finally {
        $bmp.Dispose()
    }
}

function New-SoakToneWav {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [int]$Seconds = 2,
        [int]$SampleRate = 22050
    )
    $dataLen = $SampleRate * 2 * $Seconds
    $fs = New-Object System.IO.FileStream($Path, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
    $bw = New-Object System.IO.BinaryWriter($fs)
    try {
        $bw.Write([System.Text.Encoding]::ASCII.GetBytes('RIFF'))
        $bw.Write([int](36 + $dataLen))
        $bw.Write([System.Text.Encoding]::ASCII.GetBytes('WAVEfmt '))
        $bw.Write([int]16)
        $bw.Write([int16]1)
        $bw.Write([int16]1)
        $bw.Write([int]$SampleRate)
        $bw.Write([int]($SampleRate * 2))
        $bw.Write([int16]2)
        $bw.Write([int16]16)
        $bw.Write([System.Text.Encoding]::ASCII.GetBytes('data'))
        $bw.Write([int]$dataLen)
        $totalSamples = $SampleRate * $Seconds
        for ($i = 0; $i -lt $totalSamples; $i++) {
            $envelope = if (($i % $SampleRate) -lt [int]($SampleRate * 0.15)) { 10000.0 } else { 0.0 }
            $val = [int16]($envelope * [Math]::Sin(2.0 * [Math]::PI * 440.0 * $i / $SampleRate))
            $bw.Write($val)
        }
    } finally {
        $bw.Dispose()
        $fs.Dispose()
    }
}

function New-SoakCorpus {
    param(
        [Parameter(Mandatory = $true)][string]$CorpusDir,
        [Parameter(Mandatory = $true)][string]$RunDir,
        [int]$FileCount = 12,
        [int]$Seed = 1026,
        [int]$LargeWidth = 1920,
        [int]$LargeHeight = 1080,
        [switch]$IncludeVideo,
        [string]$ManifestPath = ''
    )
    if ($FileCount -lt 4) { $FileCount = 4 }
    if ($LargeWidth -lt 64) { $LargeWidth = 64 }
    if ($LargeHeight -lt 64) { $LargeHeight = 64 }

    $fullCorpus = [System.IO.Path]::GetFullPath($CorpusDir)
    if (-not (Test-SoakSafeCorpusPath -CorpusDir $fullCorpus -RunDir $RunDir)) {
        throw "Refusing unsafe corpus path: $fullCorpus"
    }

    $markerPath = Join-Path $fullCorpus $script:SoakCorpusMarkerName
    if ([System.IO.Directory]::Exists($fullCorpus)) {
        $existing = @(Get-ChildItem -LiteralPath $fullCorpus -Force -ErrorAction SilentlyContinue)
        if ($existing.Count -gt 0 -and -not [System.IO.File]::Exists($markerPath)) {
            throw "Refusing to overwrite non-empty unmarked directory: $fullCorpus"
        }
        if ($existing.Count -gt 0 -and [System.IO.File]::Exists($markerPath)) {
            foreach ($item in $existing) {
                Remove-Item -LiteralPath $item.FullName -Recurse -Force
            }
        }
    } else {
        [void][System.IO.Directory]::CreateDirectory($fullCorpus)
    }

    $marker = [ordered]@{
        marker     = 'fms-soak-corpus/v1'
        seed       = $Seed
        createdUtc = [DateTime]::UtcNow.ToString('o', [Globalization.CultureInfo]::InvariantCulture)
    }
    Write-SoakJsonAtomic -Path $markerPath -Object $marker

    $setADir = Join-Path $fullCorpus 'set-a'
    $setBDir = Join-Path $fullCorpus 'set-b'
    $largeDir = Join-Path $fullCorpus 'large'
    foreach ($d in @($setADir, $setBDir, $largeDir)) {
        [void][System.IO.Directory]::CreateDirectory($d)
    }

    $half = [int][Math]::Floor($FileCount / 2)
    $formats = @('png', 'jpg', 'bmp')
    $filesList = New-Object System.Collections.Generic.List[object]

    for ($i = 0; $i -lt $half; $i++) {
        $fmt = $formats[$i % $formats.Count]
        $w = if (($i % 2) -eq 0) { 320 } else { 480 }
        $h = if (($i % 2) -eq 0) { 240 } else { 320 }
        $name = ('a-{0:d3}.{1}' -f ($i + 1), $fmt)
        $path = Join-Path $setADir $name
        New-SoakSyntheticImage -Path $path -Width $w -Height $h -Format $fmt -Seed ($Seed * 100 + $i) -Label "SOAK A $($i + 1)"
        $fi = Get-Item -LiteralPath $path
        $filesList.Add([ordered]@{
            relativePath = "set-a/$name"
            kind         = 'image'
            format       = $fmt
            bytes        = [int64]$fi.Length
            sha256       = Get-SoakFileSha256 -Path $path
        })
    }

    for ($i = 0; $i -lt ($FileCount - $half); $i++) {
        $fmt = $formats[($i + 1) % $formats.Count]
        $w = if (($i % 2) -eq 0) { 400 } else { 360 }
        $h = if (($i % 2) -eq 0) { 300 } else { 240 }
        $name = ('b-{0:d3}.{1}' -f ($i + 1), $fmt)
        $path = Join-Path $setBDir $name
        New-SoakSyntheticImage -Path $path -Width $w -Height $h -Format $fmt -Seed ($Seed * 200 + $i) -Label "SOAK B $($i + 1)"
        $fi = Get-Item -LiteralPath $path
        $filesList.Add([ordered]@{
            relativePath = "set-b/$name"
            kind         = 'image'
            format       = $fmt
            bytes        = [int64]$fi.Length
            sha256       = Get-SoakFileSha256 -Path $path
        })
    }

    $largeName = 'large-001.png'
    $largePath = Join-Path $largeDir $largeName
    New-SoakSyntheticImage -Path $largePath -Width $LargeWidth -Height $LargeHeight -Format 'png' -Seed ($Seed * 300 + 1) -Label "SOAK LARGE ${LargeWidth}x${LargeHeight}"
    $lfi = Get-Item -LiteralPath $largePath
    $filesList.Add([ordered]@{
        relativePath = "large/$largeName"
        kind         = 'image'
        format       = 'png'
        bytes        = [int64]$lfi.Length
        sha256       = Get-SoakFileSha256 -Path $largePath
    })

    $wavName = 'tone-001.wav'
    $wavPath = Join-Path $setADir $wavName
    New-SoakToneWav -Path $wavPath -Seconds 2
    $wfi = Get-Item -LiteralPath $wavPath
    $filesList.Add([ordered]@{
        relativePath = "set-a/$wavName"
        kind         = 'audio'
        format       = 'wav'
        bytes        = [int64]$wfi.Length
        sha256       = Get-SoakFileSha256 -Path $wavPath
    })

    $videoStatus = [ordered]@{ requested = [bool]$IncludeVideo; status = 'skipped'; reason = 'not requested'; relativePath = $null }
    if ($IncludeVideo) {
        $ffmpeg = Get-Command ffmpeg -ErrorAction SilentlyContinue
        if (-not $ffmpeg) {
            $videoStatus.status = 'unavailable'
            $videoStatus.reason = 'ffmpeg not found on PATH'
        } else {
            $vidName = 'clip-001.mp4'
            $vidPath = Join-Path $setBDir $vidName
            & $ffmpeg.Source -y -loglevel error -f lavfi -i 'testsrc=duration=2:size=320x240:rate=15' -c:v libx264 -pix_fmt yuv420p $vidPath 2>$null
            if ($LASTEXITCODE -eq 0 -and (Test-Path -LiteralPath $vidPath -PathType Leaf)) {
                $vfi = Get-Item -LiteralPath $vidPath
                $filesList.Add([ordered]@{
                    relativePath = "set-b/$vidName"
                    kind         = 'video'
                    format       = 'mp4'
                    bytes        = [int64]$vfi.Length
                    sha256       = Get-SoakFileSha256 -Path $vidPath
                })
                $videoStatus.status = 'generated'
                $videoStatus.reason = $null
                $videoStatus.relativePath = "set-b/$vidName"
            } else {
                $videoStatus.status = 'unavailable'
                $videoStatus.reason = "ffmpeg exited with code $LASTEXITCODE"
            }
        }
    }

    $totalBytes = [int64]0
    foreach ($entry in $filesList) { $totalBytes += [int64]$entry.bytes }

    $manifest = [ordered]@{
        schema     = 'fms-soak-corpus/v1'
        seed       = $Seed
        createdUtc = [DateTime]::UtcNow.ToString('o', [Globalization.CultureInfo]::InvariantCulture)
        fileCount  = $filesList.Count
        totalBytes = $totalBytes
        folders    = @('set-a', 'set-b', 'large')
        video      = $videoStatus
        files      = @($filesList.ToArray())
    }

    if (-not $ManifestPath) { $ManifestPath = Join-Path $RunDir 'corpus-manifest.json' }
    Write-SoakJsonAtomic -Path $ManifestPath -Object $manifest

    return [pscustomobject]@{
        CorpusDir    = $fullCorpus
        ManifestPath = $ManifestPath
        Manifest     = $manifest
        Folders      = @('set-a', 'set-b', 'large')
        Files        = @($filesList | ForEach-Object { [string]$_.relativePath })
    }
}

function Remove-SoakCorpus {
    param([Parameter(Mandatory = $true)][string]$CorpusDir)
    $full = [System.IO.Path]::GetFullPath($CorpusDir)
    if (-not [System.IO.Directory]::Exists($full)) { return $false }
    $markerPath = Join-Path $full $script:SoakCorpusMarkerName
    if (-not [System.IO.File]::Exists($markerPath)) {
        throw "Refusing to delete unmarked directory (missing $script:SoakCorpusMarkerName): $full"
    }
    Remove-Item -LiteralPath $full -Recurse -Force
    return $true
}
