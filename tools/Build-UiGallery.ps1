<#
.SYNOPSIS
  Builds the owner's static HTML gallery page from a folder of kit window captures.
  Contract: specification 05 slice 05-M (ticket FMSWIN-0393).
.EXAMPLE
  pwsh -NoProfile -File .\tools\Build-UiGallery.ps1 -Dir .\temp\ui-captures
#>
[CmdletBinding()]
param(
    [string]$Dir = (Join-Path (Split-Path $PSScriptRoot -Parent) 'temp\ui-captures'),
    [string]$Out,
    [string]$Title = 'Снимки окон',
    [string]$Expect
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\UiCapture.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'Build-UiGallery' 2 'the script itself failed' }

$resolvedDir = if ([System.IO.Path]::IsPathRooted($Dir)) { $Dir } else { Join-Path (Get-Location).Path $Dir }
$resolvedDir = [System.IO.Path]::GetFullPath($resolvedDir)
$outPath = if ($Out) {
    if ([System.IO.Path]::IsPathRooted($Out)) { $Out } else { Join-Path (Get-Location).Path $Out }
} else {
    Join-Path $resolvedDir 'index.html'
}
$outPath = [System.IO.Path]::GetFullPath($outPath)
$outDir = Split-Path $outPath -Parent

$treeLabel = Get-TreeLabel $root
Write-Subject 'Build-UiGallery' "$resolvedDir; $treeLabel"

if (-not (Test-Path -LiteralPath $resolvedDir)) {
    Exit-Verdict 'Build-UiGallery' 2 "no capture under $resolvedDir"
}

$pngs = @(Get-ChildItem -LiteralPath $resolvedDir -Recurse -File -Filter '*.png' | Sort-Object FullName)
if ($pngs.Count -eq 0) {
    Exit-Verdict 'Build-UiGallery' 2 "no capture under $resolvedDir"
}

function Read-PngDimensions([string]$filePath) {
    $fs = [System.IO.File]::OpenRead($filePath)
    try {
        $buf = New-Object byte[] 24
        $read = $fs.Read($buf, 0, 24)
        if ($read -lt 24) { return @(0, 0) }
        $w = ([int]$buf[16] -shl 24) -bor ([int]$buf[17] -shl 16) -bor ([int]$buf[18] -shl 8) -bor [int]$buf[19]
        $h = ([int]$buf[20] -shl 24) -bor ([int]$buf[21] -shl 16) -bor ([int]$buf[22] -shl 8) -bor [int]$buf[23]
        return @($w, $h)
    }
    finally {
        $fs.Dispose()
    }
}

$bad = [System.Collections.Generic.List[string]]::new()
$records = [System.Collections.Generic.List[object]]::new()
$presentKeys = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)

foreach ($png in $pngs) {
    $parsed = ConvertFrom-UiCaptureName -FileName $png.Name
    if ($null -eq $parsed) {
        $bad.Add($png.FullName)
        continue
    }

    $rel = [System.IO.Path]::GetRelativePath($outDir, $png.FullName) -replace '\\', '/'
    $dims = Read-PngDimensions $png.FullName
    $kind = 'review'
    $sidecar = [System.IO.Path]::ChangeExtension($png.FullName, '.json')
    if (Test-Path -LiteralPath $sidecar) {
        try {
            $meta = Get-Content -LiteralPath $sidecar -Raw | ConvertFrom-Json
            if ($meta -and $meta.host) { $kind = "$($meta.host)" }
        } catch {
            $kind = 'review'
        }
    }

    $key = "$($parsed.window)|$($parsed.entry)|$($parsed.state)|$($parsed.set)|$($parsed.language)|$($parsed.theme)|$($parsed.scale)|$($parsed.profile)"
    [void]$presentKeys.Add($key)

    $records.Add([ordered]@{
        file     = $rel
        window   = $parsed.window
        entry    = $parsed.entry
        state    = $parsed.state
        set      = $parsed.set
        language = $parsed.language
        theme    = $parsed.theme
        scale    = $parsed.scale
        profile  = $parsed.profile
        kind     = $kind
        width    = $dims[0]
        height   = $dims[1]
        missing  = $false
    })
}

if ($bad.Count -gt 0) {
    foreach ($b in $bad) { Write-Host "  $b" }
    Exit-Verdict 'Build-UiGallery' 1 "$($bad.Count) files outside the capture name form"
}

$missingCount = 0
function Add-MissingIfAbsent($w, $en, $st, $s, $lang, $th, $sc, $prof) {
    $key = "$w|$en|$st|$s|$lang|$th|$sc|$prof"
    if ($presentKeys.Contains($key)) { return }
    [void]$presentKeys.Add($key)
    $cmd = "tools\Capture-UiWindow.ps1 -Window $w -Page $en -Theme $th -Scale $sc -Language $lang -Set $s"
    if ($st -ne 'default') { $cmd += " -State $st" }
    if ($prof -ne 'compact') { $cmd += " -Profile $prof" }
    $records.Add([ordered]@{
        file     = ''
        window   = $w
        entry    = $en
        state    = $st
        set      = $s
        language = $lang
        theme    = $th
        scale    = [int]$sc
        profile  = $prof
        kind     = 'missing'
        width    = 0
        height   = 0
        missing  = $true
        command  = $cmd
    })
    $script:missingCount++
}

if ($Expect) {
    $expPath = if ([System.IO.Path]::IsPathRooted($Expect)) { $Expect } else { Join-Path (Get-Location).Path $Expect }
    if (-not (Test-Path -LiteralPath $expPath)) {
        Exit-Verdict 'Build-UiGallery' 2 "expected file not found: $expPath"
    }
    $expRows = @(Get-Content -LiteralPath $expPath -Raw | ConvertFrom-Json)
    foreach ($e in $expRows) {
        Add-MissingIfAbsent $e.window $e.entry $e.state $e.set $e.language $e.theme $e.scale $e.profile
    }
} else {
    $windows = @($records | ForEach-Object { $_.window } | Sort-Object -Unique)
    foreach ($w in $windows) {
        $wRecs = @($records | Where-Object { $_.window -eq $w -and -not $_.missing })
        $entries = @($wRecs | ForEach-Object { $_.entry } | Sort-Object -Unique)
        $states = @($wRecs | ForEach-Object { $_.state } | Sort-Object -Unique)
        $sets = @($wRecs | ForEach-Object { $_.set } | Sort-Object -Unique)
        $langs = @($wRecs | ForEach-Object { $_.language } | Sort-Object -Unique)
        $themes = @($wRecs | ForEach-Object { $_.theme } | Sort-Object -Unique)
        $scales = @($wRecs | ForEach-Object { $_.scale } | Sort-Object -Unique)
        $profiles = @($wRecs | ForEach-Object { $_.profile } | Sort-Object -Unique)

        foreach ($en in $entries) {
            foreach ($st in $states) {
                foreach ($s in $sets) {
                    foreach ($lang in $langs) {
                        foreach ($th in $themes) {
                            foreach ($sc in $scales) {
                                foreach ($prof in $profiles) {
                                    Add-MissingIfAbsent $w $en $st $s $lang $th $sc $prof
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}

$templatePath = Join-Path $PSScriptRoot 'ui-gallery.template.html'
if (-not (Test-Path -LiteralPath $templatePath)) {
    Exit-Verdict 'Build-UiGallery' 2 "template missing: $templatePath"
}

$html = Get-Content -LiteralPath $templatePath -Raw -Encoding utf8
$jsonData = ConvertTo-Json -InputObject @($records) -Depth 6 -Compress
$jsonData = $jsonData.Replace('<', '\u003c')
$generated = "$(Get-Date -Format 'yyyy-MM-dd HH:mm'); $treeLabel"

$html = $html.Replace('{{TITLE}}', [System.Net.WebUtility]::HtmlEncode($Title))
$html = $html.Replace('{{GENERATED}}', [System.Net.WebUtility]::HtmlEncode($generated))
$html = $html.Replace('{{DATA}}', $jsonData)

New-Item -ItemType Directory -Force $outDir | Out-Null
[System.IO.File]::WriteAllText($outPath, $html, [System.Text.UTF8Encoding]::new($false))

$presentCount = $records.Count - $missingCount
if ($missingCount -gt 0) {
    Exit-Verdict 'Build-UiGallery' 0 "$presentCount captures, $missingCount missing, $outPath"
}
Exit-Verdict 'Build-UiGallery' 0 "$presentCount captures, $outPath"
