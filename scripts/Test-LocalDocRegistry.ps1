<#
.SYNOPSIS
    Validates the local (Git-ignored) engineering records against their own registry (DOC-INTERNAL-QUALITY
    rules 1, 2, 3 and 6; local corpus of the 2026-10-17 amendment, item K).

.DESCRIPTION
    The corpus is the ticket workspace PLAN; its registry sits beside it,
    PLAN\DOCUMENT_REGISTRY.jsonl, and is ignored with it. The tracked registry
    (dev\DOCUMENT_REGISTRY.jsonl, scripts\Test-DocRegistry.ps1) indexes tracked documents only. temp\ is
    scratch output and belongs to neither corpus.

    One JSON object per line:
      path      relative to the corpus folder; a glob (*, ?, **) may stand for a family of files
      topic, area, triggers (array), role (source or render; a render names its generator)
      frozen    true for a frozen archive (item Q): its files are still covered, the links inside them are
                not judged, and links into it from outside must resolve

    Checks: every Markdown and HTML file of the corpus matches exactly one record; every record without a
    glob names an existing file; neither registry names a file the other holds; in every file that is not
    frozen, each relative link, image and anchor resolves on disk and no image is remote. External links
    use HTTPS (plain http only to this machine or the local network).

.PARAMETER Root
    The repository root to judge. Default: this script's repository.

.NOTES
    Exit codes (CHECK-VERDICT): 0 pass; 1 defects found, or a corpus with no registry; 2 could not verify -
    this checkout holds no local corpus (a fresh clone) or the check itself failed.
#>
[CmdletBinding()]
param([string]$Root = '')
$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'Test-LocalDocRegistry' 2 'the check could not complete' }
$Root = [IO.Path]::GetFullPath($Root).TrimEnd('\', '/')
$corpusRel = 'PLAN'
$corpus = [IO.Path]::GetFullPath((Join-Path $Root $corpusRel))
Write-Subject 'Test-LocalDocRegistry' "local engineering records in $corpusRel; $(Get-TreeLabel $Root)"
if (!(Test-FileDoPath -Path $corpus -PathType Container)) { Exit-Verdict 'Test-LocalDocRegistry' 2 'no local corpus in this checkout' }
$registry = Join-Path $corpus 'DOCUMENT_REGISTRY.jsonl'
if (!(Test-FileDoPath -Path $registry -PathType Leaf)) { Exit-Verdict 'Test-LocalDocRegistry' 1 "the local corpus has no registry ($corpusRel/DOCUMENT_REGISTRY.jsonl)" }

$problems = [Collections.Generic.List[string]]::new()
function Problem([string]$message) { $problems.Add($message) }
function ConvertTo-PathPattern([string]$glob) {
    $pattern = [regex]::Escape($glob).Replace('\*\*', '.*').Replace('\*', '[^/]*').Replace('\?', '[^/]')
    [regex]::new("^$pattern`$", 'IgnoreCase')
}

$records = @(Read-FileDoLines -Path $registry -MaxBytes '8MB' | Where-Object { $_.Trim() } | ForEach-Object { $_ | ConvertFrom-Json })
if (!$records.Count) { Exit-Verdict 'Test-LocalDocRegistry' 2 'empty registry' }
$pathKindCache = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::OrdinalIgnoreCase)
$literalPaths = @(foreach ($r in $records) {
    if ($r.path -and $r.path -notmatch '[*?]' -and $r.path -notmatch '(^/|\\|(^|/)\.\.(/|$)|:)') {
        [IO.Path]::GetFullPath((Join-Path $corpus $r.path))
    }
})
$literalPaths = @($literalPaths | Sort-Object -Unique)
if ($literalPaths.Count -gt 0) {
    foreach ($row in (Test-FileDoPaths -Path $literalPaths).paths) {
        $pathKindCache[[IO.Path]::GetFullPath($row.path)] = if ($row.exists) { [string]$row.kind } else { 'none' }
    }
}
function Get-LocalPathKind([string]$p) {
    $fp = [IO.Path]::GetFullPath($p)
    if ($pathKindCache.ContainsKey($fp)) { return $pathKindCache[$fp] }
    $row = (Test-FileDoPaths -Path @($fp)).paths[0]
    $kind = if ($row.exists) { [string]$row.kind } else { 'none' }
    $pathKindCache[$fp] = $kind
    return $kind
}
$seen = @{}
$rules = [Collections.Generic.List[object]]::new()
foreach ($r in $records) {
    foreach ($field in 'path', 'topic', 'area', 'triggers', 'role') {
        if (!$r.$field) { Problem "record '$($r.path)' lacks $field" }
    }
    if (!$r.path) { continue }
    if ($seen.ContainsKey($r.path)) { Problem "duplicate record: $($r.path)"; continue }
    $seen[$r.path] = $true
    if ($r.path -match '(^/|\\|(^|/)\.\.(/|$)|:)') { Problem "non-portable path: $($r.path)"; continue }
    if ($r.role -notin 'source', 'render') { Problem "invalid role: $($r.path)" }
    if ($r.role -eq 'render' -and !$r.generator) { Problem "render lacks generator: $($r.path)" }
    if ($r.triggers -isnot [array]) { Problem "triggers must be an array: $($r.path)" }
    if ($r.path -notmatch '[*?]' -and (Get-LocalPathKind (Join-Path $corpus $r.path)) -ne 'file') { Problem "declared file missing: $($r.path)" }
    $rules.Add([pscustomobject]@{ Record = $r; Pattern = (ConvertTo-PathPattern $r.path); Frozen = [bool]$r.frozen })
}

# Item K: the tracked registry holds nothing of this folder.
$tracked = Join-Path $Root 'dev/DOCUMENT_REGISTRY.jsonl'
if (Test-FileDoPath -Path $tracked -PathType Leaf) {
    foreach ($line in (Read-FileDoLines -Path $tracked -MaxBytes '8MB')) {
        if ($line -match '"path"\s*:\s*"((?:PLAN|docs/specifications)/[^"]*)"') { Problem "the tracked registry names a local file: $($Matches[1])" }
    }
}

$documents = [Collections.Generic.List[object]]::new()
foreach ($entry in (Get-FileDoFiles -Path $corpus)) {
    $file = $entry.fullPath
    $pathKindCache[[IO.Path]::GetFullPath($file)] = 'file'
    $extension = [IO.Path]::GetExtension($file)
    if ($extension -ne '.md' -and $extension -ne '.html') { continue }
    $rel = $file.Substring($corpus.Length + 1).Replace('\', '/')
    $matched = @($rules | Where-Object { $_.Pattern.IsMatch($rel) })
    if ($matched.Count -eq 0) { Problem "undeclared document: $rel"; continue }
    if ($matched.Count -gt 1) { Problem "declared by $($matched.Count) records: $rel" }
    $documents.Add([pscustomobject]@{ Rel = $rel; Full = $file; Frozen = $matched[0].Frozen })
}

function Get-Prose([string]$text, [bool]$markdown) {
    if (!$markdown) { return [regex]::Replace($text, '(?is)<(script|style|pre|code)\b.*?</\1\s*>|<!--.*?-->', '') }
    $kept = [Collections.Generic.List[string]]::new()
    $fence = ''; $length = 0
    foreach ($line in ($text -split '\r?\n')) {
        if ($line -match '^\s*(`{3,}|~{3,})') {
            $mark = $Matches[1]
            if (!$fence) { $fence = $mark.Substring(0, 1); $length = $mark.Length; continue }
            if ($mark.StartsWith($fence) -and $mark.Length -ge $length -and $line.Trim() -eq $mark) { $fence = ''; continue }
        }
        if (!$fence) { $kept.Add($line) }
    }
    $text = $kept -join "`n"
    return [regex]::Replace($text, '(`+)[^\r\n]*?\1', '')
}

$docTextCache = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::OrdinalIgnoreCase)
function Warm-LocalDocTextCache([string[]]$paths) {
    $missing = [Collections.Generic.List[string]]::new()
    $seenWarm = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($p in $paths) {
        if ([string]::IsNullOrWhiteSpace($p)) { continue }
        $fp = [IO.Path]::GetFullPath($p)
        if (-not $docTextCache.ContainsKey($fp) -and $seenWarm.Add($fp)) { $missing.Add($fp) }
    }
    if ($missing.Count -eq 0) { return }
    $loaded = Read-FileDoTexts -Path $missing.ToArray() -MaxBytes '16MB'
    foreach ($kv in $loaded.GetEnumerator()) { $docTextCache[$kv.Key] = $kv.Value }
}
function Read-LocalDocText([string]$path) {
    $fp = [IO.Path]::GetFullPath($path)
    if (-not $docTextCache.ContainsKey($fp)) { $docTextCache[$fp] = Read-FileDoText -Path $fp -MaxBytes '16MB' }
    return $docTextCache[$fp]
}

$anchorCache = @{}
function Get-Anchors([string]$path) {
    if ($anchorCache.ContainsKey($path)) { return $anchorCache[$path] }
    $text = Read-LocalDocText $path
    $anchors = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    if ([IO.Path]::GetExtension($path) -eq '.md') {
        $counts = @{}
        $clean = [regex]::Replace($text, '(?ms)^\s*(```|~~~).*?^\s*\1[^\r\n]*', '')
        foreach ($m in [regex]::Matches($clean, '(?m)^ {0,3}#{1,6}\s+(.+?)\s*#*\s*$')) {
            $title = [regex]::Replace($m.Groups[1].Value, '!?\[([^\]]+)\]\([^)]+\)', '$1')
            $title = [Net.WebUtility]::HtmlDecode([regex]::Replace($title, '<[^>]+>', ''))
            $slug = [regex]::Replace($title.ToLowerInvariant(), '[^\p{L}\p{N}\p{M}_\-\s]', '') -replace '\s', '-'
            if ($counts.ContainsKey($slug)) { $counts[$slug]++; $null = $anchors.Add("$slug-$($counts[$slug])") }
            else { $counts[$slug] = 0; $null = $anchors.Add($slug) }
        }
    }
    foreach ($m in [regex]::Matches($text, '(?i)\b(?:id|name)\s*=\s*["'']([^"'']+)["'']')) { $null = $anchors.Add($m.Groups[1].Value) }
    $anchorCache[$path] = $anchors
    return $anchors
}

$linkCount = 0
function Test-Reference($document, [string]$url, [bool]$image) {
    $script:linkCount++
    $url = $url.Trim() -replace '^<|>$', ''
    if (!$url) { return }
    if ($url -match '^(?i)(mailto:|tel:)') { return }
    if ($url -match '^(?i)data:') { return }
    if ($url -match '^(?i)https://') { if ($image) { Problem "$($document.Rel): remote image prevents offline reading: $url" }; return }
    if ($url -match '^(?i)http://(localhost|127\.|10\.|192\.168\.|\[::1\])') { return }
    if ($url -match '^[a-zA-Z][\w+.-]+:|^//') { Problem "$($document.Rel): unsafe or nonportable link: $url"; return }
    $split = $url -split '#', 2
    $target = [Uri]::UnescapeDataString(($split[0] -split '\?', 2)[0])
    $full = if (!$target) { $document.Full }
            elseif ($target.StartsWith('/')) { Join-Path $Root $target.TrimStart('/') }
            else { Join-Path (Split-Path $document.Full -Parent) $target }
    # A source bookmark may carry its line as :12 or :12-20.
    $full = [IO.Path]::GetFullPath(($full -replace '(?<=\.\w+):\d+(-\d+)?$', ''))
    if (!$full.StartsWith($Root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { Problem "$($document.Rel): link outside repository: $url"; return }
    $fullKind = Get-LocalPathKind $full
    if ($fullKind -eq 'none') { Problem "$($document.Rel): missing target: $url"; return }
    if ($split.Count -gt 1 -and $split[1] -and $fullKind -eq 'file' -and
        [IO.Path]::GetExtension($full) -in '.md', '.html' -and $split[1] -notmatch '^L\d+(-L?\d+)?$') {
        if (!(Get-Anchors $full).Contains([Uri]::UnescapeDataString($split[1]))) { Problem "$($document.Rel): missing anchor: $url" }
    }
}

$judged = 0
Warm-LocalDocTextCache @($documents | Where-Object { -not $_.Frozen } | ForEach-Object { $_.Full })
foreach ($document in $documents) {
    if ($document.Frozen) { continue }
    $judged++
    $markdown = $document.Rel -like '*.md'
    $text = Read-LocalDocText $document.Full
    if ($text.IndexOf('](') -lt 0 -and $text.IndexOf(']:') -lt 0 -and $text.IndexOf('<') -lt 0) { continue }
    $prose = Get-Prose $text $markdown
    if ($markdown) {
        foreach ($m in [regex]::Matches($prose, '(!?)\[[^\]\r\n]*\]\(\s*(<[^>\r\n]+>|[^\s)]+)(?:\s+["''][^\r\n]*?["''])?\s*\)')) { Test-Reference $document $m.Groups[2].Value ($m.Groups[1].Value -eq '!') }
        foreach ($m in [regex]::Matches($prose, '(?m)^ {0,3}\[[^\]^\r\n]+\]:\s*(<[^>\r\n]+>|\S+)\s*$')) { Test-Reference $document $m.Groups[1].Value $false }
    }
    foreach ($m in [regex]::Matches($prose, '(?i)<(a|img|link|script)\b[^<>]*?\s(?:href|src)\s*=\s*["'']([^"'']*)["'']')) { Test-Reference $document $m.Groups[2].Value ($m.Groups[1].Value -eq 'img') }
}

$summary = "$($records.Count) records, $($documents.Count) documents ($judged judged for links, $($documents.Count - $judged) frozen), $linkCount links"
if ($problems.Count) {
    $problems | ForEach-Object { Write-Host "  - $_" }
    Exit-Verdict 'Test-LocalDocRegistry' 1 "$($problems.Count) defect(s), $summary"
}
Exit-Verdict 'Test-LocalDocRegistry' 0 $summary
