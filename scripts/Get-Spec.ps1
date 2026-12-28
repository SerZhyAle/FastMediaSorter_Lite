<#
.SYNOPSIS
    Answers the questions an agent asks of the specification ledger without reading it whole.

.DESCRIPTION
    The ledger is the ticket catalog: PLAN\spec-catalog.jsonl (current), spec-catalog-archive.jsonl
    (closed) and spec-catalog-burned-ids.jsonl (ids never to be reused). One JSON record per line.

    -Next        the next free ticket id (re-read on every call: parallel sessions take ids)
    -Id X        the record of one ticket, its file and where it lives (active or DONE\).
                 X is FMSWIN-0231, an L id, or a bare number (231 means FMSWIN-0231)
    -Find text   tickets whose title, name or status note contains the text (case-insensitive, first 25)
    -List        the newest tickets, compact (-Top N, default 30)

.EXAMPLE
    pwsh -NoProfile -File scripts\Get-Spec.ps1 -Next
    pwsh -NoProfile -File scripts\Get-Spec.ps1 -Id FMSWIN-0231
    pwsh -NoProfile -File scripts\Get-Spec.ps1 -Find exchange -Top 10

.NOTES
    Read-only. Exit 0 answered, 2 could not answer (catalog missing, or -Id is not a ticket id).
#>
[CmdletBinding()]
param(
    [switch]$Next,
    [string]$Id,
    [string]$Find,
    [switch]$List,
    [int]$Top = 30,
    [int]$NoteWidth = 420
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
$root = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $root 'PLAN'
$catalog = Join-Path $dir 'spec-catalog.jsonl'
if (-not (Test-FileDoPath -Path $catalog -PathType Leaf)) { Write-Host "Get-Spec: catalog missing: $catalog"; exit 2 }

function Read-Records([string]$name) {
    $path = Join-Path $dir $name
    if (-not (Test-FileDoPath -Path $path -PathType Leaf)) { return }
    foreach ($l in @(Read-FileDoLines -Path $path -Encoding 'utf-8' -MaxBytes '16MB')) {
        if ($l.Trim()) { $l | ConvertFrom-Json }
    }
}

function Short([string]$s, [int]$n) { if ($s.Length -le $n) { $s } else { $s.Substring(0, $n) + ' [..]' } }
function Get-Title($r) { if ($r.title) { $r.title } else { $r.name } }
# FMSWIN ids above the older L ids, each by number
function Get-Order($r) { '{0}{1:D8}' -f [int]($r.id -like 'FMSWIN-*'), [int]($r.id -replace '\D') }

$rows = @(Read-Records 'spec-catalog.jsonl') + @(Read-Records 'spec-catalog-archive.jsonl')

if ($Next) {
    $max = 0
    foreach ($r in $rows + @(Read-Records 'spec-catalog-burned-ids.jsonl')) {
        if ($r.id -match '^FMSWIN-(\d+)$') { $max = [Math]::Max($max, [int]$Matches[1]) }
    }
    Write-Host ("next free ticket: FMSWIN-{0:D4} (highest in the catalog is {1}; spec-draft allocates the id)" -f ($max + 1), $max)
    exit 0
}

if ($Id) {
    if ($Id -match '^(?:FMSWIN-)?(\d{1,6})$') { $key = 'FMSWIN-{0:D4}' -f [int]$Matches[1] }
    elseif ($Id -match '^L\d+$') { $key = $Id.ToUpperInvariant() }
    else { Write-Host "Get-Spec: '$Id' is not a ticket id (FMSWIN-0231, 231 or an L id)"; exit 2 }

    $r = $rows | Where-Object { $_.id -eq $key } | Select-Object -First 1
    $files = @(foreach ($d in @($dir, (Join-Path $dir 'DONE'))) {
            Get-FileDoFiles -Path $d -Name "${key}_*.md" -Depth 1 -ExcludeHidden
        })
    if (-not $r -and -not $files) { Write-Host "ticket ${key} - not in the catalog and no file"; exit 0 }
    if ($r) {
        Write-Host "ticket ${key}  $(Get-Title $r)"
        Write-Host "  status: $($r.status)   priority: $($r.priority)   updated: $($r.updated)"
        if ($r.statusNote) { Write-Host "  note: $(Short $r.statusNote 900)" }
    }
    foreach ($f in $files) {
        $parentName = [IO.Path]::GetFileName([IO.Path]::GetDirectoryName($f.fullPath))
        $where = if ($parentName -eq 'DONE') { 'DONE\' } else { 'active' }
        Write-Host ("  file: {0}  ({1:N0} B, {2})" -f $f.fullPath.Replace($root + '\', ''), [int64]$f.sizeBytes, $where)
    }
    exit 0
}

if ($Find) {
    $pattern = [regex]::Escape($Find)
    $hit = @($rows | Where-Object { $_.title -match $pattern -or $_.name -match $pattern -or $_.statusNote -match $pattern })
    Write-Host "$($hit.Count) ticket(s) match '$Find'"
    foreach ($r in $hit | Sort-Object { Get-Order $_ } -Descending | Select-Object -First ([Math]::Min($Top, 25))) {
        Write-Host ("{0}  {1}  {2}" -f $r.id, $r.status, (Short (Get-Title $r) 90))
        if ($r.statusNote) { Write-Host ("     {0}" -f (Short $r.statusNote $NoteWidth)) }
    }
    exit 0
}

# default and -List: newest tickets, compact
Write-Host "$($rows.Count) catalog tickets; newest $Top (use -Id X for one ticket, -Find text, -Next)"
foreach ($r in $rows | Sort-Object { Get-Order $_ } -Descending | Select-Object -First $Top) {
    Write-Host ("{0}  {1}  {2}" -f $r.id, $r.status, (Short (Get-Title $r) 100))
}
exit 0
