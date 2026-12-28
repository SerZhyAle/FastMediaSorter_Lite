<#
.SYNOPSIS
  Builds the owner's static HTML gallery page from a folder of kit window captures.
  Contract: specification 05 slice 05-M (ticket FMSWIN-0393).
.EXAMPLE
  pwsh -NoProfile -File .\scripts\Build-UiGallery.ps1 -Dir .\temp\ui-captures
#>
[CmdletBinding()]
param(
    [string]$Dir = (Join-Path (Split-Path $PSScriptRoot -Parent) 'temp\ui-captures'),
    [string]$Out,
    [string]$Title = 'Снимки окон',
    [string]$Expect,
    [string]$ReferenceManifest
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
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

$refObj = $null
$targetLookup = @{}
$rowFamilyMap = @{}
if ($ReferenceManifest) {
    $refPath = if ([System.IO.Path]::IsPathRooted($ReferenceManifest)) { $ReferenceManifest } else { Join-Path (Get-Location).Path $ReferenceManifest }
    $refPath = [System.IO.Path]::GetFullPath($refPath)
    if (-not (Test-FileDoPath -Path $refPath -PathType Leaf)) {
        Exit-Verdict 'Build-UiGallery' 2 "reference manifest not found: $refPath"
    }
    $refObj = Read-FileDoText -Path $refPath -Encoding 'utf-8' -MaxBytes '8MB' | ConvertFrom-Json
    foreach ($ir in @($refObj.inventoryRows)) {
        $rowFamilyMap[[string]$ir.id] = [string]$ir.family
    }
    foreach ($t in @($refObj.targets)) {
        $tState = if ($t.state) { [string]$t.state } else { 'default' }
        $tk = "$($t.window)|$($t.entry)|$tState"
        $tRows = @($t.rows | ForEach-Object { [string]$_ })
        $tFams = @($tRows | ForEach-Object { $rowFamilyMap[$_] } | Where-Object { $_ } | Sort-Object -Unique)
        $targetLookup[$tk] = [pscustomobject]@{
            kind     = [string]$t.kind
            rows     = $tRows
            families = $tFams
        }
    }
    if (-not $PSBoundParameters.ContainsKey('Title')) {
        $Title = 'Эталонная галерея интерфейса'
    }
}

$treeLabel = Get-TreeLabel $root
Write-Subject 'Build-UiGallery' "$resolvedDir; $treeLabel"

if (-not (Test-FileDoPath -Path $resolvedDir -PathType Container)) {
    Exit-Verdict 'Build-UiGallery' 2 "no capture under $resolvedDir"
}

$pngs = @(Get-FileDoFiles -Path $resolvedDir -Name '*.png' -ExcludeHidden | Sort-Object fullPath)
if ($pngs.Count -eq 0) {
    Exit-Verdict 'Build-UiGallery' 2 "no capture under $resolvedDir"
}

function Read-PngDimensions([string]$filePath) {
    # native: 24-byte binary PNG header read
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
$nonProduct = [System.Collections.Generic.List[string]]::new()
$records = [System.Collections.Generic.List[object]]::new()
$presentKeys = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
$buildsSeen = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)

$sidecarPaths = @($pngs | ForEach-Object { [System.IO.Path]::ChangeExtension($_.fullPath, '.json') })
$sidecarExists = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
if ($sidecarPaths.Count -gt 0) {
    $sidecarCheck = Test-FileDoPaths -Path $sidecarPaths
    for ($si = 0; $si -lt $sidecarPaths.Count; $si++) {
        if ($sidecarCheck.paths[$si].exists -and $sidecarCheck.paths[$si].kind -eq 'file') {
            [void]$sidecarExists.Add($sidecarPaths[$si])
        }
    }
}

foreach ($png in $pngs) {
    $parsed = ConvertFrom-UiCaptureName -FileName $png.name
    if ($null -eq $parsed) {
        $bad.Add($png.fullPath)
        continue
    }

    $rel = [System.IO.Path]::GetRelativePath($outDir, $png.fullPath) -replace '\\', '/'
    $dims = Read-PngDimensions $png.fullPath
    $kind = 'review'
    $buildNumber = ''
    $sidecar = [System.IO.Path]::ChangeExtension($png.fullPath, '.json')
    if ($sidecarExists.Contains($sidecar)) {
        try {
            $meta = Read-FileDoText -Path $sidecar -Encoding 'utf-8' | ConvertFrom-Json
            if ($meta -and $meta.host) { $kind = "$($meta.host)" }
            if ($meta -and $meta.build) { $buildNumber = "$($meta.build)" }
        } catch {
            $kind = 'review'
        }
    }

    if ($refObj -and $kind -ne 'product-exe') {
        $nonProduct.Add("$($png.name) (host=$kind)")
        continue
    }
    if ($buildNumber) { [void]$buildsSeen.Add($buildNumber) }

    $tk = "$($parsed.window)|$($parsed.entry)|$($parsed.state)"
    $tInfo = $targetLookup[$tk]
    if (-not $tInfo) {
        $tInfo = $targetLookup["$($parsed.window)|$($parsed.entry)|default"]
    }
    $rRows = if ($tInfo) { @($tInfo.rows) } else { @() }
    $rFams = if ($tInfo) { @($tInfo.families) } else { @() }
    $rKind = if ($tInfo) { $tInfo.kind } else { 'page' }

    $key = "$($parsed.window)|$($parsed.entry)|$($parsed.state)|$($parsed.set)|$($parsed.language)|$($parsed.theme)|$($parsed.scale)|$($parsed.profile)"
    [void]$presentKeys.Add($key)

    $records.Add([ordered]@{
        file       = $rel
        window     = $parsed.window
        entry      = $parsed.entry
        state      = $parsed.state
        set        = $parsed.set
        language   = $parsed.language
        theme      = $parsed.theme
        scale      = $parsed.scale
        profile    = $parsed.profile
        kind       = $kind
        targetKind = $rKind
        build      = $buildNumber
        rows       = $rRows
        families   = $rFams
        width      = $dims[0]
        height     = $dims[1]
        missing    = $false
    })
}

if ($bad.Count -gt 0) {
    foreach ($b in $bad) { Write-Host "  $b" }
    Exit-Verdict 'Build-UiGallery' 1 "$($bad.Count) files outside the capture name form"
}
if ($nonProduct.Count -gt 0) {
    foreach ($np in $nonProduct) { Write-Host "  $np" }
    Exit-Verdict 'Build-UiGallery' 1 "$($nonProduct.Count) captures are not from the built program (product-exe required)"
}

$missingCount = 0
function Add-MissingIfAbsent($w, $en, $st, $s, $lang, $th, $sc, $prof, $tKind = 'page', $tRows = @(), $tFams = @()) {
    $key = "$w|$en|$st|$s|$lang|$th|$sc|$prof"
    if ($presentKeys.Contains($key)) { return }
    [void]$presentKeys.Add($key)
    $entrySwitch = if ($tKind -eq 'dialog') { '-Dialog' } else { '-Page' }
    $cmd = "scripts\Capture-UiWindow.ps1 -Window $w $entrySwitch $en -Theme $th -Scale $sc -Language $lang -Set $s"
    if ($s -eq 'live' -or $refObj) { $cmd += ' -Shown' }
    if ($st -ne 'default') { $cmd += " -State $st" }
    if ($prof -ne 'compact') { $cmd += " -Profile $prof" }
    $records.Add([ordered]@{
        file       = ''
        window     = $w
        entry      = $en
        state      = $st
        set        = $s
        language   = $lang
        theme      = $th
        scale      = [int]$sc
        profile    = $prof
        kind       = 'missing'
        targetKind = $tKind
        build      = ''
        rows       = @($tRows)
        families   = @($tFams)
        width      = 0
        height     = 0
        missing    = $true
        command    = $cmd
    })
    $script:missingCount++
}

if ($refObj) {
    $mSet = if ($refObj.matrix.set) { [string]$refObj.matrix.set } else { 'live' }
    $mProf = if ($refObj.matrix.profile) { [string]$refObj.matrix.profile } else { 'compact' }
    foreach ($t in @($refObj.targets)) {
        $tw = [string]$t.window
        $te = [string]$t.entry
        $ts = if ($t.state) { [string]$t.state } else { 'default' }
        $tKind = if ($t.kind) { [string]$t.kind } else { 'page' }
        $tRows = @($t.rows | ForEach-Object { [string]$_ })
        $tFams = @($tRows | ForEach-Object { $rowFamilyMap[$_] } | Where-Object { $_ } | Sort-Object -Unique)
        foreach ($lang in @($refObj.matrix.languages)) {
            foreach ($th in @($refObj.matrix.themes)) {
                foreach ($sc in @($refObj.matrix.scales)) {
                    Add-MissingIfAbsent $tw $te $ts $mSet ([string]$lang) ([string]$th) ([int]$sc) $mProf $tKind $tRows $tFams
                }
            }
        }
    }
} elseif ($Expect) {
    $expPath = if ([System.IO.Path]::IsPathRooted($Expect)) { $Expect } else { Join-Path (Get-Location).Path $Expect }
    if (-not (Test-FileDoPath -Path $expPath -PathType Leaf)) {
        Exit-Verdict 'Build-UiGallery' 2 "expected file not found: $expPath"
    }
    $expRows = @(Read-FileDoText -Path $expPath -Encoding 'utf-8' -MaxBytes '8MB' | ConvertFrom-Json)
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

$referencePayload = if ($refObj) {
    [ordered]@{
        enabled       = $true
        ticket        = [string]$refObj.ticket
        families      = @($refObj.families)
        inventoryRows = @($refObj.inventoryRows)
        notCaptured   = @($refObj.notCaptured)
        builds        = @($buildsSeen | Sort-Object)
    }
} else {
    [ordered]@{ enabled = $false }
}

$templatePath = Join-Path $PSScriptRoot 'ui-gallery.template.html'
if (-not (Test-FileDoPath -Path $templatePath -PathType Leaf)) {
    Exit-Verdict 'Build-UiGallery' 2 "template missing: $templatePath"
}

$html = Read-FileDoText -Path $templatePath -Encoding 'utf-8' -MaxBytes '8MB'
$jsonData = ConvertTo-Json -InputObject @($records) -Depth 6 -Compress
$jsonData = $jsonData.Replace('<', '\u003c')
$refData = ConvertTo-Json -InputObject $referencePayload -Depth 8 -Compress
$refData = $refData.Replace('<', '\u003c')
$generated = "$(Get-Date -Format 'yyyy-MM-dd HH:mm'); $treeLabel"

$html = $html.Replace('{{TITLE}}', [System.Net.WebUtility]::HtmlEncode($Title))
$html = $html.Replace('{{GENERATED}}', [System.Net.WebUtility]::HtmlEncode($generated))
$html = $html.Replace('{{DATA}}', $jsonData)
$html = $html.Replace('{{REFERENCE}}', $refData)

New-FileDoDirectory -Path $outDir | Out-Null
[void](Write-FileDoText -Path $outPath -Text $html -Replace -Encoding 'utf-8')

$presentCount = $records.Count - $missingCount
if ($missingCount -gt 0) {
    Exit-Verdict 'Build-UiGallery' 0 "$presentCount captures, $missingCount missing, $outPath"
}
Exit-Verdict 'Build-UiGallery' 0 "$presentCount captures, $outPath"
