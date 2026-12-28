<#
Checks registry versions against contract pointer Version cells and index rows.
A pending or not-applicable row with no version in either registry cell claims nothing: it is not compared and
the verdict line names it.
The canon's contract-lag.ps1 is taken from -LagScript, else from SZA_HARNESS_ROOT, else from the newest sza
plugin installed in the Claude plugin cache, else from the Codex plugin cache.
Exit codes: 0 pass, 1 mismatch, 2 could not verify.
#>
[CmdletBinding()]
param(
    [string]$PointersRoot = (Join-Path (Split-Path $PSScriptRoot -Parent) 'dev/contracts'),
    [string]$LagScript,
    [string]$CatalogRoot
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib/Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib/FileDoCli.ps1')
try {
    if (-not $LagScript) {
        if ($env:SZA_HARNESS_ROOT) { $LagScript = Join-Path (Split-Path (Split-Path $env:SZA_HARNESS_ROOT -Parent) -Parent) 'tools/contract-lag.ps1' }
        else {
            # Newest installed plugin version, compared as versions (the lookup of scripts/harness.ps1).
            $LagScript = Get-FileDoDirectories -Path (Join-Path $HOME '.claude/plugins/cache/sza-unified-rules/sza') -Depth 1 |
                Where-Object { ($_.name -as [version]) -and (Test-FileDoPath -Path (Join-Path $_.fullPath 'tools/contract-lag.ps1') -PathType Leaf) } |
                Sort-Object { [version]$_.name } -Descending |
                Select-Object -First 1 |
                ForEach-Object { Join-Path $_.fullPath 'tools/contract-lag.ps1' }
            if (-not $LagScript) {
                $candidates = @(Get-FileDoFiles -Path (Join-Path $HOME '.codex/plugins/cache') -Name 'contract-lag.ps1' | Select-Object -ExpandProperty fullPath)
                if ($candidates.Count -eq 1) { $LagScript = $candidates[0] }
            }
        }
    }
    if (-not $LagScript -or -not (Test-FileDoPath -Path $LagScript -PathType Leaf)) { throw 'canon contract-lag.ps1 not found; supply -LagScript' }
    if (-not (Test-FileDoPath -Path (Join-Path $PointersRoot 'README.md') -PathType Leaf)) { throw 'pointer index not found' }
    $argsList = @('-NoProfile', '-File', $LagScript, '-Product', 'fms-lite', '-Json')
    if ($CatalogRoot) { $argsList += @('-CatalogRoot', $CatalogRoot) }
    # Native self-process executable lookup for re-invoking the current PowerShell host.
    $json = & (Get-Process -Id $PID).Path @argsList
    if ($LASTEXITCODE -ne 0) { throw "contract-lag failed with exit $LASTEXITCODE" }
    $rows = @((($json -join "`n") | ConvertFrom-Json).rows)
    if (-not $rows.Count) { throw 'registry returned no rows' }
    $index = @(Read-FileDoLines -Path (Join-Path $PointersRoot 'README.md') -Encoding 'utf-8')
    $map = @{}
    foreach ($file in (Get-FileDoFiles -Path $PointersRoot -Name '*.md' -Depth 1)) {
        if ($file.name -in @('README.md', 'NO-ROLE.md')) { continue }
        $lines = @(Read-FileDoLines -Path $file.fullPath -Encoding 'utf-8')
        $idLine = @($lines | Where-Object { $_ -match '^\|\s*\*\*Ids?\*\*\s*\|' })
        if ($idLine.Count -ne 1) { continue }
        foreach ($match in [regex]::Matches($idLine[0], '`([^`]+)`')) {
            $id = $match.Groups[1].Value
            if ($map.ContainsKey($id)) { throw "duplicate pointer for $id" }
            $map[$id] = @{ File = $file.name; Lines = $lines }
        }
    }
    $issues = [Collections.Generic.List[string]]::new()
    $unversioned = [Collections.Generic.List[string]]::new()
    foreach ($row in $rows) {
        $id = [string]$row.contract
        $version = [string]$row.synced
        # REGISTRY section 2: "-" in both version cells is a valid row (pending, or declared not applicable).
        if ($id -and -not $version -and [string]$row.state -in 'pending', 'n/a' -and [string]$row.raw -in '', '-') { $unversioned.Add($id); continue }
        if (-not $id -or $version -notmatch '^\d+\.\d+(\.\d+)?$') { $issues.Add("unreadable registry version for $id"); continue }
        $entry = $map[$id]
        if (-not $entry) {
            $noRole = @($index | Where-Object { $_ -match '^\|.*\]\(NO-ROLE\.md\)' -and $_.Contains('`' + $id + '`') })
            if ($noRole.Count -eq 1) { $entry = @{ File = 'NO-ROLE.md'; Lines = @() } }
            else { $issues.Add("missing pointer for $id"); continue }
        }
        $pattern = '(?<![\d.])' + [regex]::Escape($version) + '(?![\d.])'
        $escaped = [regex]::Escape($entry.File)
        $indexRows = @($index | Where-Object { $_ -match ("^\|.*\]\($escaped\)") })
        if ($indexRows.Count -ne 1 -or $indexRows[0] -notmatch $pattern) { $issues.Add("$id $version absent from index row $($entry.File)") }
        if ($entry.File -ne 'NO-ROLE.md') {
            $versions = @($entry.Lines | Where-Object { $_ -match '^\|\s*\*\*Version\*\*\s*\|' })
            if ($versions.Count -ne 1 -or $versions[0] -notmatch $pattern) { $issues.Add("$id $version absent from Version cell $($entry.File)") }
        }
    }
    if ($issues.Count) { $issues | ForEach-Object { Write-Host "  $_" }; Exit-Verdict 'Test-ContractPointers' 1 "$($issues.Count) mismatches" }
    $detail = "$($rows.Count - $unversioned.Count) registry rows checked"
    if ($unversioned.Count) { $detail += "; no version yet, not compared: $($unversioned -join ', ')" }
    Exit-Verdict 'Test-ContractPointers' 0 $detail
} catch { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'Test-ContractPointers' 2 'inputs unavailable or unreadable' }
