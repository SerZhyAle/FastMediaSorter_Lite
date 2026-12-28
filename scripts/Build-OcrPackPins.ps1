<#
.SYNOPSIS
    Records the OCR language pack pin manifest the on-demand download path verifies against.

.DESCRIPTION
    FMSWIN-0629, OCR-OVERLAY 1.5 A.3: a pack the product downloads on demand must come from a
    source pinned to an exact recorded revision, and its bytes must match a digest recorded for
    that language and tier before recognition ever sees the file. This script captures that
    manifest: it downloads every catalogued language model from the two pinned tessdata
    revisions, records SHA-256 and the exact byte size, and regenerates
    src/Ocr/OcrPackPins.vb - a render target: regenerate it, never hand-edit it.

    The revisions are the same two commits scripts/Prepare-OcrOfflinePayload.ps1 pins the offline
    payload to, so a pack downloaded on demand is byte-identical to the one the installer
    bundles in the same release. Where scripts/tessdata.sha256 already records a digest (the 33
    offline languages), the recorded bytes must agree with it or the run fails - the two
    manifests describe the same artifacts. Moving to a newer upstream commit means changing
    the revisions here AND regenerating this file AND, for the 33 offline languages, every
    line of scripts/tessdata.sha256 together.

    The codes are the Tesseract identifiers of OcrTranslateSettings.TessSingleLanguage - the
    product's catalogued set; ben and urd download on demand only (the offline payload does
    not bundle them).

    Cache: scripts/ocr-cache/<tier>/ (the persistent cache the offline payload builds share). A
    cached file whose digest matches scripts/tessdata.sha256 is not fetched again; anything
    else is downloaded and verified. Nothing is written outside the cache and the one output
    file.

.PARAMETER FastRevision
    The exact tessdata_fast commit. Default: the recorded pin. Never a branch name.

.PARAMETER BestRevision
    The exact tessdata_best commit. Default: the recorded pin.

.PARAMETER Codes
    The Tesseract codes to record. Default: the catalogued set.

.NOTES
    Exit codes: 0 - the manifest was written; 1 - refused or failed (a download that did not
    verify, an unknown revision, or a disagreement with scripts/tessdata.sha256). Under
    $ErrorActionPreference 'Stop' a terminating error reaches the trap below, which prints
    the message and exits 1.
#>
[CmdletBinding()]
param(
    [string]$FastRevision = '87416418657359cb625c412a48b6e1d6d41c29bd',
    [string]$BestRevision = 'e12c65a915945e4c28e237a9b52bc4a8f39a0cec',
    [string[]]$Codes = @(
        'eng', 'rus', 'ukr', 'bel', 'deu', 'fra', 'spa', 'ita', 'por', 'nld',
        'pol', 'ces', 'slk', 'swe', 'nor', 'dan', 'fin', 'tur', 'ell', 'bul',
        'ron', 'hun', 'jpn', 'kor', 'chi_sim', 'chi_tra', 'ara', 'heb', 'hin',
        'tha', 'vie', 'ind', 'fas', 'ben', 'urd'
    )
)

$ErrorActionPreference = 'Stop'
# The progress stream redraws per chunk and multiplies a large download's wall time.
$ProgressPreference = 'SilentlyContinue'
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

$repoRoot = Split-Path -Parent $PSScriptRoot
$cacheRoot = Join-Path $PSScriptRoot 'ocr-cache'
$outputPath = Join-Path $repoRoot 'src\Ocr\OcrPackPins.vb'
$offlineManifest = Join-Path $PSScriptRoot 'tessdata.sha256'

trap {
    Write-Host "  $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

if ($FastRevision -notmatch '^[0-9a-f]{40}$' -or $BestRevision -notmatch '^[0-9a-f]{40}$') {
    throw "A revision must be an exact commit (40 hex chars), never a branch or tag name."
}
if (-not (Test-FileDoPath -Path $offlineManifest)) { throw "Offline digest manifest not found: $offlineManifest" }

# "<sha256>  <set>/<code>.traineddata" per line, '#' comments allowed.
$offlineHashes = @{}
foreach ($line in @(Read-FileDoLines -Path $offlineManifest)) {
    $trimmed = $line.Trim()
    if ($trimmed.Length -eq 0 -or $trimmed.StartsWith('#')) { continue }
    $parts = $trimmed -split '\s+', 2
    if ($parts.Count -ne 2 -or $parts[0] -notmatch '^[0-9a-fA-F]{64}$') { throw "Malformed line in ${offlineManifest}: $line" }
    $offlineHashes[$parts[1].Trim()] = $parts[0].ToLowerInvariant()
}

$cachedTierHashes = @{}
foreach ($tier in @('fast', 'best')) {
    $tierDir = Join-Path $cacheRoot $tier
    $cachedTierHashes[$tier] = if (Test-FileDoPath -Path $tierDir -PathType Container) { Get-FileDoDirSha256Map -Path $tierDir } else { @{} }
}

function Get-RecordedBytes {
    param([string]$Tier, [string]$Code, [string]$Revision)

    $dir = Join-Path $cacheRoot $Tier
    $dest = Join-Path $dir "$Code.traineddata"
    $url = "https://raw.githubusercontent.com/tesseract-ocr/tessdata_$Tier/$Revision/$Code.traineddata"
    [void](New-FileDoDirectory -Path $dir)

    $manifestKey = "$Tier/$Code.traineddata"
    $expected = $null
    if ($offlineHashes.ContainsKey($manifestKey)) { $expected = $offlineHashes[$manifestKey] }

    if (Test-FileDoPath -Path $dest) {
        $tierMap = $cachedTierHashes[$Tier]
        $digest = if ($tierMap -and $tierMap.ContainsKey("$Code.traineddata")) { $tierMap["$Code.traineddata"] } else { Get-FileDoSha256 -Path $dest }
        if ($null -eq $expected -or $digest -eq $expected) {
            Write-Host "  cached  $Tier/$Code"
            return @{ Digest = $digest; Size = (Get-FileDoInfo -Path $dest).sizeBytes }
        }
        Write-Host "  stale cache for $manifestKey - refetching"
        Remove-FileDoItem -Path $dest -Permanent
    }

    $tmp = "$dest.part"
    try {
        if ($null -ne $expected) {
            [void](Invoke-FileDoFetch -Url $url -Destination $tmp -Sha256 $expected -Replace -Timeout '120s')
        } else {
            [void](Invoke-FileDoFetch -Url $url -Destination $tmp -Replace -Timeout '120s')
        }
        $digest = Get-FileDoSha256 -Path $tmp
        if ($null -ne $expected -and $digest -ne $expected) {
            throw "Downloaded $manifestKey does not match scripts\tessdata.sha256 (got $digest, expected $expected)."
        }
        Move-FileDoItem -Source $tmp -Destination $dest -Replace -Permanent
        Write-Host "  fetched $Tier/$Code"
        return @{ Digest = $digest; Size = (Get-FileDoInfo -Path $dest).sizeBytes }
    }
    finally {
        if (Test-FileDoPath -Path $tmp) { Remove-FileDoItem -Path $tmp -Permanent -IgnoreErrors }
    }
}

$pins = New-Object System.Collections.Generic.List[object]
foreach ($code in $Codes) {
    foreach ($tier in @('fast', 'best')) {
        $revision = if ($tier -eq 'fast') { $FastRevision } else { $BestRevision }
        $record = Get-RecordedBytes -Tier $tier -Code $code -Revision $revision
        $pins.Add([pscustomobject]@{
            Tier = $tier; Code = $code; Revision = $revision
            Digest = $record.Digest; Size = $record.Size })
    }
}

$body = New-Object System.Text.StringBuilder
foreach ($pin in $pins) {
    [void]$body.AppendLine("        AddPin(""$($pin.Tier)"", ""$($pin.Code)"", ""$($pin.Digest)"", $($pin.Size))")
}
$addPinCalls = $body.ToString().TrimEnd()

$template = @"
' Generated by scripts\Build-OcrPackPins.ps1 from the pinned revisions below - a render target:
' regenerate it, never hand-edit it (canon invariant 16).
'
' OCR-OVERLAY 1.5 A.3/F112 (FMSWIN-0629): the on-demand language pack source is pinned to an
' exact recorded revision of both data repositories, and every pack's SHA-256 and size are
' recorded with it. The revisions are the same two commits scripts\Prepare-OcrOfflinePayload.ps1
' pins the offline payload to, so a pack downloaded on demand is byte-identical to the one the
' installer bundles. Where scripts\tessdata.sha256 records the same artifact, the digests agree.
'
' Constant status (`OCR-OVERLAY` rule 13, policy row): the revisions and the digest table are
' chosen and recorded, not derived - they say what bytes the product accepts, nothing about
' recognition geometry. A newer upstream pin advances them together, at a release, through the
' tool script.
Option Strict On

Imports System.Collections.Generic

''' <summary>The recorded pin manifest of the on-demand OCR language packs: one revision per
''' tier, and per language and tier the SHA-256 digest and the exact byte size the download
''' path verifies before promotion.</summary>
Friend Module OcrPackPins

    ''' <summary>Pinned tessdata_fast commit (never a branch; advances only at a release).</summary>
    Public Const FastRevision As String = "$FastRevision"
    ''' <summary>Pinned tessdata_best commit (never a branch; advances only at a release).</summary>
    Public Const BestRevision As String = "$BestRevision"

    ''' <summary>The base URL of the fast-tier packs at the pinned revision.</summary>
    Public Const FastBaseUrl As String = "https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/" & FastRevision & "/"
    ''' <summary>The base URL of the best-tier packs at the pinned revision.</summary>
    Public Const BestBaseUrl As String = "https://raw.githubusercontent.com/tesseract-ocr/tessdata_best/" & BestRevision & "/"

    ''' <summary>One recorded pack: its digest and its exact size in bytes.</summary>
    Public NotInheritable Class PackPin
        Public Sub New(digest As String, sizeBytes As Long)
            Me.Digest = digest
            Me.SizeBytes = sizeBytes
        End Sub
        ''' <summary>Lowercase hex SHA-256 of the pack file at the pinned revision.</summary>
        Public ReadOnly Property Digest As String
        ''' <summary>The exact byte size of the pack file at the pinned revision.</summary>
        Public ReadOnly Property SizeBytes As Long
    End Class

    Private ReadOnly allPins As New Dictionary(Of String, PackPin)(StringComparer.Ordinal)

    Sub New()
$addPinCalls
    End Sub

    Private Sub AddPin(tier As String, code As String, digest As String, sizeBytes As Long)
        allPins(tier & ":" & code) = New PackPin(digest, sizeBytes)
    End Sub

    ''' <summary>The recorded pin of one language and tier, or Nothing when the catalogued set
    ''' holds no such pack (a download for it is refused, the runtime precedent).</summary>
    Public Function TryGetPin(code As String, preferBest As Boolean, ByRef pin As PackPin) As Boolean
        Return allPins.TryGetValue(If(preferBest, "best", "fast") & ":" & code, pin)
    End Function

    ''' <summary>The pinned source URL of one language and tier (raw.githubusercontent.com).</summary>
    Public Function PackUrl(code As String, preferBest As Boolean) As String
        Return If(preferBest, BestBaseUrl, FastBaseUrl) & code & ".traineddata"
    End Function

End Module
"@

# One line-ending convention in the output (AppendLine and the template differ otherwise).
$template = ($template -replace "`r?`n", "`r`n") + "`r`n"
[void](Write-FileDoText -Path $outputPath -Text $template -Encoding 'utf-8' -Replace)
Write-Host "OCR pack pin manifest written: $outputPath ($($pins.Count) rows, revisions $FastRevision / $BestRevision)."
exit 0
