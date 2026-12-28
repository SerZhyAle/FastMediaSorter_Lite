<#
.SYNOPSIS
    Generates the test content of the exchange lab from a seed, with a manifest of sizes and SHA-256 so
    every receiver checks what it got byte for byte (FMSWIN-0724 D3). Nothing is collected: no owner data,
    nothing copyrighted.

.DESCRIPTION
    Kinds (one folder each under -Out):
      photos           JPEG pictures with the seed, the number, a synthetic time and orientation marks
      photo-large      one large JPEG (2000x1500 small, 6000x4000 full)
      video-timecode   MP4 with a burnt-in frame time code and a beeping tone (ffmpeg; skipped without it)
      audio-tone       WAV, 1 kHz beep every second, a long beep every tenth: the sound is its own clock
      docs-13          a text in each of the 13 languages (UTF-8), one UTF-16 file, one Markdown file
      names-13         files named in the 13 languages, right-to-left, long, odd characters, emoji
      tree-deep        nested folders (8 small, 24 full), a file at each level
      tree-wide        one folder of many small files (300 small, 3000 full)
      large-file       one pseudo-random file (16 MiB small, 2 GiB + 1 byte full: past the 32-bit edge)
      clipboard-bounds texts at the chunk payload bound of item U (1048575) and at -ClipboardBytes, each side
      clipboard-file   a small picture and a small text meant to travel through the clipboard
      notes            note texts in the 13 languages and two at the clear-payload bound of item FH (131072)
      schedules        lab-neutral schedule definitions (copy and move within the lab folder)
      ticket-text      ticket texts, one naming no project
      ticket-voice     a voice-only ticket as WAV (Windows speech; skipped without it)
      settings-sample  an illustrative settings file for the settings-standard scenarios

    Every kind is deterministic for a seed except video-timecode and ticket-voice, whose bytes depend on
    the tool's version; the manifest marks each file. -Verify <folder> checks a received copy against the
    manifest by relative path and prints one line per file.

.NOTES
    Exit codes (CHECK-VERDICT): 0 generated (or verified) in full; 1 a verified file differs or is missing;
    2 could not verify or generate (bad output folder, a required tool failed). Skipped tool-dependent kinds
    are named on the verdict line. Last line: `New-LabContent: <WORD> (..)`.
#>
[CmdletBinding()]
param(
    [int]$Seed = -1,
    [ValidateSet('small', 'full')][string]$Profile = '',
    [string]$Out = '',
    [string[]]$Kinds = @(),
    [long]$ClipboardBytes = 2097152,
    [string]$LabRoot = '',
    [string]$Verify = '',
    [string]$Manifest = '',
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$watch = [Diagnostics.Stopwatch]::StartNew()
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $repoRoot 'scripts\lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\Lab.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'New-LabContent' 2 'the generator itself failed' }

$lab = Resolve-LabRoot $LabRoot
$map = Get-LabNodeMap $lab
if ($Seed -lt 0) { $Seed = if ($map -and $map.lab -and $null -ne $map.lab.contentSeed) { [int]$map.lab.contentSeed } else { 724 } }
if (-not $Profile) { $Profile = if ($map -and $map.lab -and $map.lab.contentProfile) { $map.lab.contentProfile } else { 'small' } }
if (-not $Out) { $Out = Join-Path $lab "content\seed-$Seed-$Profile" }
$Out = [IO.Path]::GetFullPath($Out)
$utf8 = [Text.UTF8Encoding]::new($false)

function Get-FileSha([string]$Path) { Get-FileDoSha256 -Path $Path }

# --- verify a received copy ---
if ($Verify) {
    if (-not $Manifest) { $Manifest = Join-Path $Out 'manifest.json' }
    Write-Subject 'New-LabContent' "received copy $Verify against $Manifest"
    if (-not (Test-FileDoPath -Path $Manifest -PathType Leaf)) { Exit-Verdict 'New-LabContent' 2 "no manifest: $Manifest" }
    $m = (Read-LabJson $Manifest).Data
    $verifyHashes = Get-FileDoDirSha256Map -Path $Verify
    $bad = 0; $ok = 0; $missing = 0
    foreach ($f in $m.files) {
        $p = Join-Path $Verify ($f.path -replace '/', '\')
        if (-not $verifyHashes.ContainsKey($f.path) -and -not (Test-FileDoPath -Path $p -PathType Leaf)) { $missing++; Write-Host "  missing  $($f.path)"; continue }
        $sha = if ($verifyHashes.ContainsKey($f.path)) { $verifyHashes[$f.path] } else { Get-FileSha $p }
        if ($sha -eq $f.sha256) { $ok++ } else { $bad++; Write-Host "  differs  $($f.path) ($((Get-FileDoInfo -Path $p).sizeBytes) bytes, expected $($f.bytes))" }
    }
    $detail = "$ok same, $bad differ, $missing missing of $($m.files.Count)"
    if ($bad -or $missing) { Exit-Verdict 'New-LabContent' 1 $detail }
    Exit-Verdict 'New-LabContent' 0 $detail
}

Write-Subject 'New-LabContent' "content set seed $Seed, profile $Profile -> $Out"
$outExists = Test-FileDoPath -Path $Out -PathType Container
$outExistingFiles = if ($outExists) { @(Get-FileDoFiles -Path $Out -Depth 1) } else { @() }
$outExistingDirs = if ($outExists) { @(Get-FileDoDirectories -Path $Out -Depth 1) } else { @() }
if ($outExists -and ($outExistingFiles.Count -gt 0 -or $outExistingDirs.Count -gt 0)) {
    if (-not $Force) { Exit-Verdict 'New-LabContent' 2 "output folder is not empty (pass -Force to regenerate it): $Out" }
    # only a folder this generator made is cleared: it must hold its manifest
    if (-not (Test-FileDoPath -Path (Join-Path $Out 'manifest.json') -PathType Leaf)) { Exit-Verdict 'New-LabContent' 2 "refusing to clear a folder without a lab manifest: $Out" }
    foreach ($ef in $outExistingFiles) { Remove-FileDoItem -Path $ef.fullPath -Permanent }
    foreach ($ed in $outExistingDirs) { Remove-FileDoItem -Path $ed.fullPath -Permanent }
}

$small = ($Profile -eq 'small')
$all = @('photos', 'photo-large', 'video-timecode', 'audio-tone', 'docs-13', 'names-13', 'tree-deep', 'tree-wide', 'large-file', 'clipboard-bounds', 'clipboard-file', 'notes', 'schedules', 'ticket-text', 'ticket-voice', 'settings-sample')
if (-not $Kinds.Count) { $Kinds = $all }
foreach ($k in $Kinds) { if ($k -notin $all) { Exit-Verdict 'New-LabContent' 2 "unknown kind '$k'" } }
$toolDependent = @{}
$skipped = [Collections.Generic.List[object]]::new()

# One call makes the folders of all kinds: every FileDO call is a process start (FMSWIN-1194).
New-FileDoDirectory -Path (@($Out) + @($Kinds | Select-Object -Unique | ForEach-Object { Join-Path $Out $_ })) | Out-Null
function Write-Text([string]$Path, [string]$Text) { [void](Write-FileDoText -Path $Path -Text $Text -Replace -Encoding 'utf-8') }
# One seeded generator per kind, so adding a kind never shifts another kind's bytes.
function New-KindRandom([string]$Kind) {
    $h = 17; foreach ($c in $Kind.ToCharArray()) { $h = (($h * 31) + [int]$c) % 1000003 }
    return [Random]::new($Seed * 1000003 + $h)
}

$sentences = [ordered]@{
    ru = 'Тестовый файл лаборатории обмена. Зерно {0}. Фото домашнего компьютера на телефоне.'
    en = 'A test file of the exchange lab. Seed {0}. Photos of the home computer, seen on the phone.'
    uk = 'Тестовий файл лабораторії обміну. Зерно {0}. Фото домашнього комп''ютера на телефоні.'
    de = 'Testdatei des Austauschlabors. Startwert {0}. Fotos des Heimcomputers auf dem Telefon.'
    it = 'File di prova del laboratorio di scambio. Seme {0}. Foto del computer di casa sul telefono.'
    es = 'Archivo de prueba del laboratorio de intercambio. Semilla {0}. Fotos del ordenador de casa en el teléfono.'
    fr = 'Fichier de test du laboratoire d''échange. Graine {0}. Photos de l''ordinateur de la maison sur le téléphone.'
    pt = 'Arquivo de teste do laboratório de troca. Semente {0}. Fotos do computador de casa no telefone.'
    ar = 'ملف اختبار لمختبر التبادل. البذرة {0}. صور الكمبيوتر المنزلي على الهاتف.'
    hi = 'विनिमय प्रयोगशाला की परीक्षण फ़ाइल। बीज {0}। घर के कंप्यूटर की तस्वीरें फ़ोन पर।'
    bn = 'বিনিময় পরীক্ষাগারের পরীক্ষামূলক ফাইল। বীজ {0}। ফোনে বাড়ির কম্পিউটারের ছবি।'
    ur = 'تبادلہ لیب کی آزمائشی فائل۔ بیج {0}۔ گھر کے کمپیوٹر کی تصاویر فون پر۔'
    zh = '交换实验室测试文件。种子 {0}。手机上的家用电脑照片。'
}
$baseTime = [datetime]::new(2026, 1, 1, 9, 0, 0)

# --- pictures ---
function New-LabPicture([string]$Path, [int]$W, [int]$H, [Random]$Rng, [string]$Title, [string]$Sub) {
    Add-Type -AssemblyName System.Drawing
    $bmp = [Drawing.Bitmap]::new($W, $H)
    $g = [Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'
        $c1 = [Drawing.Color]::FromArgb(255, $Rng.Next(30, 200), $Rng.Next(30, 200), $Rng.Next(30, 200))
        $c2 = [Drawing.Color]::FromArgb(255, $Rng.Next(30, 200), $Rng.Next(30, 200), $Rng.Next(30, 200))
        $brush = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(0, 0, $W, $H), $c1, $c2, 35.0)
        $g.FillRectangle($brush, 0, 0, $W, $H); $brush.Dispose()
        $pen = [Drawing.Pen]::new([Drawing.Color]::FromArgb(90, 255, 255, 255), [Math]::Max(1, $W / 640))
        for ($x = 0; $x -lt $W; $x += [int]($W / 8)) { $g.DrawLine($pen, $x, 0, $x, $H) }
        for ($y = 0; $y -lt $H; $y += [int]($H / 6)) { $g.DrawLine($pen, 0, $y, $W, $y) }
        $pen.Dispose()
        # orientation marks: a filled corner top-left, an arrow up - a rotated or mirrored picture shows it
        $mark = [int]($H / 8)
        $g.FillRectangle([Drawing.Brushes]::White, 0, 0, $mark, $mark)
        $g.FillPolygon([Drawing.Brushes]::Yellow, [Drawing.Point[]]@([Drawing.Point]::new($W - $mark, $mark), [Drawing.Point]::new($W - [int]($mark / 2), 0), [Drawing.Point]::new($W, $mark)))
        $font = [Drawing.Font]::new('Segoe UI', [single]([Math]::Max(10, $H / 9)), [Drawing.FontStyle]::Bold, [Drawing.GraphicsUnit]::Pixel)
        $font2 = [Drawing.Font]::new('Consolas', [single]([Math]::Max(8, $H / 16)), [Drawing.FontStyle]::Regular, [Drawing.GraphicsUnit]::Pixel)
        $g.DrawString($Title, $font, [Drawing.Brushes]::White, [single]($mark * 1.3), [single]($H * 0.35))
        $g.DrawString($Sub, $font2, [Drawing.Brushes]::White, [single]($mark * 1.3), [single]($H * 0.6))
        $font.Dispose(); $font2.Dispose()
    } finally { $g.Dispose() }
    $codec = [Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
    $ep = [Drawing.Imaging.EncoderParameters]::new(1)
    $ep.Param[0] = [Drawing.Imaging.EncoderParameter]::new([Drawing.Imaging.Encoder]::Quality, [long]88)
    if ($Path -like '*.png') { $bmp.Save($Path, [Drawing.Imaging.ImageFormat]::Png) } else { $bmp.Save($Path, $codec, $ep) }
    $ep.Dispose(); $bmp.Dispose()
}

# --- WAV ---
function Write-ToneWav([string]$Path, [int]$Seconds) {
    $rate = 48000
    $second = [byte[]]::new($rate * 2); $marker = [byte[]]::new($rate * 2)
    for ($i = 0; $i -lt $rate; $i++) {
        $s = [Math]::Sin(2 * [Math]::PI * 1000 * $i / $rate)
        $a = if ($i -lt ($rate / 10)) { [int](12000 * $s) } else { 0 }
        $b = if ($i -lt ($rate / 2)) { [int](12000 * $s) } else { 0 }
        [BitConverter]::GetBytes([int16]$a).CopyTo($second, $i * 2)
        [BitConverter]::GetBytes([int16]$b).CopyTo($marker, $i * 2)
    }
    $dataLen = $rate * 2 * $Seconds
    # Native File.Create/BinaryWriter: streams binary PCM WAV bytes directly.
    $fs = [IO.File]::Create($Path); $bw = [IO.BinaryWriter]::new($fs)
    try {
        $bw.Write([Text.Encoding]::ASCII.GetBytes('RIFF')); $bw.Write([int](36 + $dataLen)); $bw.Write([Text.Encoding]::ASCII.GetBytes('WAVEfmt '))
        $bw.Write([int]16); $bw.Write([int16]1); $bw.Write([int16]1); $bw.Write([int]$rate); $bw.Write([int]($rate * 2)); $bw.Write([int16]2); $bw.Write([int16]16)
        $bw.Write([Text.Encoding]::ASCII.GetBytes('data')); $bw.Write([int]$dataLen)
        for ($s = 0; $s -lt $Seconds; $s++) { if ($s % 10 -eq 0) { $bw.Write($marker) } else { $bw.Write($second) } }
    } finally { $bw.Dispose() }
}

# --- a deterministic incompressible file of exact length ---
function Write-PseudoRandomFile([string]$Path, [long]$Length, [Random]$Rng) {
    $block = [byte[]]::new(1048576); $Rng.NextBytes($block)
    # Native FileStream: writes 1 MiB buffered binary blocks (up to 2 GiB + 1 byte).
    $fs = [IO.FileStream]::new($Path, 'Create', 'Write', 'None', 1048576)
    try {
        $written = [long]0; $i = [long]0
        while ($written -lt $Length) {
            [BitConverter]::GetBytes($i).CopyTo($block, 0)
            $n = [int][Math]::Min([long]$block.Length, $Length - $written)
            $fs.Write($block, 0, $n); $written += $n; $i++
        }
    } finally { $fs.Dispose() }
}

# A UTF-8 text of exactly $Bytes bytes; with -Straddle a two-byte letter crosses the last boundary.
function New-ExactText([long]$Bytes, [string]$Head, [switch]$Straddle) {
    # the fill is ASCII, so one character is one byte
    $fill = 'abcdefghijklmnopqrstuvwxyz0123456789 '
    $tail = if ($Straddle) { 2 } else { 0 }
    $n = [int]($Bytes - $tail - $utf8.GetByteCount($Head))
    if ($n -lt 0) { return $Head.Substring(0, [int]$Bytes) }
    $body = ($fill * ([Math]::Ceiling($n / $fill.Length) + 1)).Substring(0, $n)
    $text = $Head + $body
    if ($Straddle) { $text += 'Ж' }
    return $text
}

$kindSeconds = [ordered]@{}
foreach ($kind in $Kinds) {
    $rng = New-KindRandom $kind
    $dir = Join-Path $Out $kind
    $kindStart = $watch.Elapsed.TotalSeconds
    switch ($kind) {
        'photos' {
            $n = if ($small) { 6 } else { 40 }
            $w = if ($small) { 640 } else { 1920 }; $h = if ($small) { 360 } else { 1080 }
            for ($i = 1; $i -le $n; $i++) {
                $t = $baseTime.AddMinutes($i * 7)
                New-LabPicture (Join-Path $dir ('IMG_{0}_{1:D3}.jpg' -f $t.ToString('yyyyMMdd_HHmmss'), $i)) $w $h $rng "LAB $Seed #$i" ("{0}  seed {1}" -f $t.ToString('yyyy-MM-dd HH:mm:ss'), $Seed)
            }
            New-LabPicture (Join-Path $dir 'screenshot_lab.png') $w $h $rng "PNG $Seed" 'lossless'
        }
        'photo-large' {
            $w = if ($small) { 2000 } else { 6000 }; $h = if ($small) { 1500 } else { 4000 }
            New-LabPicture (Join-Path $dir "LARGE_${w}x${h}.jpg") $w $h $rng "LARGE $Seed" "${w} x ${h}"
        }
        'video-timecode' {
            $ff = (Get-Command ffmpeg -ErrorAction SilentlyContinue).Source
            if (-not $ff) { $skipped.Add(@{ kind = $kind; reason = 'ffmpeg not found' }); continue }
            $toolDependent[$kind] = "ffmpeg $((& $ff -hide_banner -version 2>$null | Select-Object -First 1) -replace '^ffmpeg version (\S+).*', '$1')"
            $specs = if ($small) { @(@{ S = '640x360'; D = 10 }) } else { @(@{ S = '1280x720'; D = 60 }, @{ S = '1920x1080'; D = 20 }) }
            foreach ($sp in $specs) {
                $font = "fontfile='C\:/Windows/Fonts/consola.ttf'"
                $vf = "drawtext=${font}:timecode='00\:00\:00\:00':rate=30:fontsize=h/8:fontcolor=white:box=1:boxcolor=black@0.6:x=w/20:y=h/20,drawtext=${font}:text='LAB $Seed':fontsize=h/12:fontcolor=yellow:x=w/20:y=h-h/6"
                $file = Join-Path $dir ("timecode_{0}_{1}s.mp4" -f $sp.S, $sp.D)
                & $ff -hide_banner -loglevel error -y -f lavfi -i "testsrc2=size=$($sp.S):rate=30:duration=$($sp.D)" -f lavfi -i "sine=frequency=1000:beep_factor=4:sample_rate=48000:duration=$($sp.D)" -vf $vf -c:v libx264 -preset veryfast -threads 1 -pix_fmt yuv420p -g 30 -c:a aac -b:a 128k -shortest -fflags +bitexact -flags:v +bitexact -flags:a +bitexact -map_metadata -1 $file
                if ($LASTEXITCODE -ne 0 -or -not (Test-FileDoPath -Path $file -PathType Leaf)) { throw "ffmpeg failed for $file" }
            }
        }
        'audio-tone' { Write-ToneWav (Join-Path $dir ("tone_1khz_{0}s.wav" -f $(if ($small) { 20 } else { 120 }))) $(if ($small) { 20 } else { 120 }) }
        'docs-13' {
            foreach ($l in $sentences.Keys) { Write-Text (Join-Path $dir "$l.txt") (($sentences[$l] -f $Seed) + "`n") }
            [void](Write-FileDoText -Path (Join-Path $dir 'utf16-ru.txt') -Text (($sentences['ru'] -f $Seed) + "`r`n") -Replace -Encoding 'utf-16le' -Bom)
            $md = "# Exchange lab`n`n" + (($sentences.Keys | ForEach-Object { "- **$_** - " + ($sentences[$_] -f $Seed) }) -join "`n") + "`n"
            Write-Text (Join-Path $dir 'all-languages.md') $md
        }
        'names-13' {
            $names = @('Holiday photos', 'Отпуск в горах', 'Відпустка в Карпатах', 'Größe und Übergröße', 'Perché così', 'Año nuevo, mañana', 'Été à la plage', 'Ação e coração',
                'صور العطلة', 'छुट्टी की तस्वीरें', 'ছুটির ছবি', 'چھٹی کی تصاویر', '假期照片', 'صور 2026 photos mixed', 'name with  two spaces', 'dots.in.the.name.v1.2',
                '.hidden-file', 'hash#percent%amp&plus+', 'apostrophe''s file', ([char]::ConvertFromUtf32(0x1F4F7) + ' camera'), ('long-' + ('x' * 190)))
            $i = 0
            foreach ($nm in $names) { $i++; Write-Text (Join-Path $dir "$nm.txt") ("name $i of the names set, seed $Seed`n") }
        }
        'tree-deep' {
            $depth = if ($small) { 8 } else { 24 }
            $deepest = $dir
            for ($d = 1; $d -le $depth; $d++) { $deepest = Join-Path $deepest ("level-{0:D2}" -f $d) }
            New-FileDoDirectory -Path $deepest | Out-Null
            $p = $dir
            for ($d = 1; $d -le $depth; $d++) { $p = Join-Path $p ("level-{0:D2}" -f $d); Write-Text (Join-Path $p "at-level-$d.txt") "depth $d, seed $Seed`n" }
        }
        'tree-wide' {
            $n = if ($small) { 300 } else { 3000 }
            $buf = [byte[]]::new(1024)
            # Native WriteAllBytes loop: generates 300-3000 binary files without per-file process spawns.
            for ($i = 1; $i -le $n; $i++) { $rng.NextBytes($buf); [IO.File]::WriteAllBytes((Join-Path $dir ("f{0:D5}.bin" -f $i)), $buf) }
        }
        'large-file' {
            $len = if ($small) { [long]16MB } else { [long]2GB + 1 }
            Write-PseudoRandomFile (Join-Path $dir ("large_{0}.bin" -f $len)) $len $rng
        }
        'clipboard-bounds' {
            $chunk = 1048575   # the largest payload of one relay chunk (DEVICE-EXCHANGE item U: flag byte + payload <= 1048576)
            $sizes = [ordered]@{ 'one-byte' = 1; 'chunk-payload-minus-1' = $chunk - 1; 'chunk-payload' = $chunk; 'chunk-payload-plus-1' = $chunk + 1; 'limit-minus-1' = $ClipboardBytes - 1; 'limit' = $ClipboardBytes; 'limit-plus-1' = $ClipboardBytes + 1 }
            foreach ($k in $sizes.Keys) { Write-Text (Join-Path $dir "text-$k-$($sizes[$k]).txt") (New-ExactText $sizes[$k] "lab $Seed $k ") }
            # 1048576 bytes: the last letter takes bytes 1048574 and 1048575, one in each chunk
            Write-Text (Join-Path $dir "text-straddle-chunk-edge-$($chunk + 1).txt") (New-ExactText ($chunk + 1) "lab $Seed straddle " -Straddle)
            Write-Text (Join-Path $dir 'text-13-languages.txt') ((($sentences.Keys | ForEach-Object { $sentences[$_] -f $Seed }) -join "`n") + "`n")
            Write-Text (Join-Path $dir 'text-link.txt') "https://example.org/lab/$Seed"
            Write-Text (Join-Path $dir 'README.txt') "Clipboard payloads. chunk-payload = 1048575, the largest payload of one relay chunk (DEVICE-EXCHANGE item U); the straddle file puts a two-byte letter across that edge; limit = $ClipboardBytes, the clipboardBytes the lab sets on its spare account (item BZ). Each file holds exactly the bytes its name says, UTF-8.`n"
        }
        'clipboard-file' {
            New-LabPicture (Join-Path $dir 'clip-picture.png') 320 240 $rng "CLIP $Seed" 'to the clipboard'
            Write-Text (Join-Path $dir 'clip-note.txt') ("clipboard file, seed $Seed`n")
        }
        'notes' {
            foreach ($l in $sentences.Keys) { Write-Text (Join-Path $dir "note-$l.txt") (($sentences[$l] -f $Seed) + "`n") }
            Write-Text (Join-Path $dir 'note-bound-131072.txt') (New-ExactText 131072 "lab $Seed note at the bound ")
            Write-Text (Join-Path $dir 'note-bound-plus-1-131073.txt') (New-ExactText 131073 "lab $Seed note above the bound ")
            Write-Text (Join-Path $dir 'conflict-a.txt') "shopping: bread, milk (edited on the phone)`n"
            Write-Text (Join-Path $dir 'conflict-b.txt') "shopping: bread, eggs (edited on the PC)`n"
        }
        'schedules' {
            $defs = @(
                [ordered]@{ name = 'lab copy photos every hour'; operation = 'copy'; source = '<lab folder>/inbox/photos'; target = '<lab folder>/sorted/photos'; filter = '*.jpg'; every = 'PT1H'; seed = $Seed }
                [ordered]@{ name = 'lab move documents daily'; operation = 'move'; source = '<lab folder>/inbox/docs'; target = '<lab folder>/sorted/docs'; filter = '*.txt'; every = 'P1D'; at = '03:00'; seed = $Seed }
                [ordered]@{ name = 'lab take photos off the phone'; operation = 'move'; source = '<phone>/DCIM/Lab'; target = '<lab folder on the PC>/from-phone'; filter = '*'; every = 'on-demand'; seed = $Seed }
            )
            $i = 0
            foreach ($d in $defs) { $i++; Write-Text (Join-Path $dir "schedule-$i.json") (($d | ConvertTo-Json -Depth 4) + "`n") }
            Write-Text (Join-Path $dir 'README.txt') "Lab-neutral schedule definitions. A scenario maps each to the target program's own schedule shape (DEVICE-EXCHANGE item FS) and to the lab folder of the node; <..> are filled from the node map.`n"
        }
        'ticket-text' {
            Write-Text (Join-Path $dir 'ticket-fms-win.txt') "The photos from the phone do not appear on the home computer after the update. Seed $Seed.`n"
            Write-Text (Join-Path $dir 'ticket-no-project.txt') "Something is wrong with the sharing, I do not know which program. Seed $Seed.`n"
            Write-Text (Join-Path $dir 'ticket-ru.txt') "Фото с телефона не появляются на домашнем компьютере после обновления. Зерно $Seed.`n"
        }
        'ticket-voice' {
            try {
                $voice = New-Object -ComObject SAPI.SpVoice
                $stream = New-Object -ComObject SAPI.SpFileStream
                $stream.Format.Type = 22   # 22 kHz 16-bit mono
                $file = Join-Path $dir 'ticket-voice-en.wav'
                $stream.Open($file, 3, $false)
                $voice.AudioOutputStream = $stream
                [void]$voice.Speak("The photos from my phone do not show up on the home computer. Lab seed $Seed.")
                $stream.Close()
                $toolDependent[$kind] = "Windows speech: $($voice.Voice.GetDescription())"
            } catch { $skipped.Add(@{ kind = $kind; reason = "Windows speech unavailable: $($_.Exception.Message)" }) }
        }
        'settings-sample' {
            $s = [ordered]@{ note = 'Illustrative only: each program defines its own groups (DEVICE-EXCHANGE settings standard); a scenario changes these values on one device and checks them on another.'; seed = $Seed
                values = [ordered]@{ theme = 'dark'; language = 'uk'; confirmDelete = $false; slideshowSeconds = 7 } }
            Write-Text (Join-Path $dir 'settings-sample.json') (($s | ConvertTo-Json -Depth 4) + "`n")
        }
    }
    $kindSeconds[$kind] = [Math]::Round($watch.Elapsed.TotalSeconds - $kindStart, 2)
    Write-Host ("  {0,-17} {1,6:N2} s" -f $kind, $kindSeconds[$kind])
}

# --- manifest ---
$outHashes = Get-FileDoDirSha256Map -Path $Out
$files = foreach ($f in (Get-FileDoFiles -Path $Out | Where-Object { $_.name -notin @('manifest.json', 'run.json') } | Sort-Object fullPath)) {
    $rel = $f.path
    $kind = $rel.Split('/')[0]
    $sha = if ($outHashes.ContainsKey($rel)) { $outHashes[$rel] } else { Get-FileSha $f.fullPath }
    [ordered]@{ path = $rel; kind = $kind; bytes = [int64]$f.sizeBytes; sha256 = $sha; deterministic = (-not $toolDependent.ContainsKey($kind)) }
}
$files = @($files)
$manifestObj = [ordered]@{ schema = 'fms-exchange-lab-content/1'; seed = $Seed; profile = $Profile; clipboardBytes = $ClipboardBytes; files = $files }
[void](Write-FileDoText -Path (Join-Path $Out 'manifest.json') -Text (($manifestObj | ConvertTo-Json -Depth 6) + "`n") -Replace -Encoding 'utf-8')
$run = [ordered]@{ generated = (Get-Date).ToString('s'); machine = $env:COMPUTERNAME; tools = $toolDependent; skipped = @($skipped); kindSeconds = $kindSeconds; seconds = [Math]::Round($watch.Elapsed.TotalSeconds, 1) }
[void](Write-FileDoText -Path (Join-Path $Out 'run.json') -Text (($run | ConvertTo-Json -Depth 6) + "`n") -Replace -Encoding 'utf-8')

$total = [long]0; foreach ($f in $files) { $total += [long]$f.bytes }
$detail = "$($files.Count) files, $([Math]::Round($total / 1MB, 1)) MiB, seed $Seed $Profile; $([Math]::Round($watch.Elapsed.TotalSeconds, 1)) s"
if ($skipped.Count) { $detail += '; skipped: ' + (($skipped | ForEach-Object { "$($_.kind) ($($_.reason))" }) -join ', ') }
Exit-Verdict 'New-LabContent' 0 $detail
