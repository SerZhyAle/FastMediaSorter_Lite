<# Contract pointer gate fixtures. Exit 0 if all expected verdicts occur, otherwise 1. #>
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $root 'scripts/lib/FileDoCli.ps1')
$gate = Join-Path $root 'scripts/Test-ContractPointers.ps1'
$dir = Join-Path $root ('temp/FMSWIN-0428-fixture-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir -Force | Out-Null
try {
    function Write-Lag([string]$Path, [string]$Rows) {
        "param(`$Product, [switch]`$Json, `$CatalogRoot)`n'{`"rows`":[$Rows]}'" | Set-Content -LiteralPath $Path -Encoding utf8
    }
    $good = '{"contract":"EXAMPLE","synced":"1.2"}'
    $lag = Join-Path $dir 'lag.ps1'
    # A pending and a not-applicable row without a version ride along: neither needs a pointer.
    Write-Lag $lag "$good,{`"contract`":`"LATER`",`"synced`":`"`",`"state`":`"pending`",`"raw`":`"-`"},{`"contract`":`"NEVER`",`"synced`":`"`",`"state`":`"n/a`",`"raw`":`"-`"}"
    $pointer = Join-Path $dir 'EXAMPLE.md'
    '| **Id** | `EXAMPLE` |', '| **Version** | 1.2 |' | Set-Content -LiteralPath $pointer -Encoding utf8
    '| [`EXAMPLE.md`](EXAMPLE.md) | `EXAMPLE` | 1.2 |' | Set-Content -LiteralPath (Join-Path $dir 'README.md') -Encoding utf8
    & pwsh -NoProfile -File $gate -PointersRoot $dir -LagScript $lag
    if ($LASTEXITCODE -ne 0) { throw 'matching fixture did not pass' }
    '| **Id** | `EXAMPLE` |', '| **Version** | 1.1 |' | Set-Content -LiteralPath $pointer -Encoding utf8
    & pwsh -NoProfile -File $gate -PointersRoot $dir -LagScript $lag
    if ($LASTEXITCODE -ne 1) { throw 'stale fixture did not fail' }
    '| **Id** | `EXAMPLE` |', '| **Version** | 1.2 |' | Set-Content -LiteralPath $pointer -Encoding utf8
    '| [`EXAMPLE.md`](EXAMPLE.md) | `EXAMPLE` | 1.1 |' | Set-Content -LiteralPath (Join-Path $dir 'README.md') -Encoding utf8
    & pwsh -NoProfile -File $gate -PointersRoot $dir -LagScript $lag
    if ($LASTEXITCODE -ne 1) { throw 'stale index did not fail' }
    & pwsh -NoProfile -File $gate -PointersRoot $dir -LagScript (Join-Path $dir 'absent.ps1')
    if ($LASTEXITCODE -ne 2) { throw 'missing canon was not unverifiable' }
    '| [`EXAMPLE.md`](EXAMPLE.md) | `EXAMPLE` | 1.2 |' | Set-Content -LiteralPath (Join-Path $dir 'README.md') -Encoding utf8
    Write-Lag $lag "$good,{`"contract`":`"GARBLED`",`"synced`":`"`",`"state`":`"pending`",`"raw`":`"1.x`"}"
    & pwsh -NoProfile -File $gate -PointersRoot $dir -LagScript $lag
    if ($LASTEXITCODE -ne 1) { throw 'unreadable version cell did not fail' }
    # Discovery: a throwaway home with two installed versions; only the newer one (2026.1.10 > 2026.1.9) passes.
    $cache = Join-Path $dir 'home/.claude/plugins/cache/sza-unified-rules/sza'
    foreach ($version in '2026.1.9', '2026.1.10') {
        $tools = Join-Path $cache "$version/tools"
        New-Item -ItemType Directory -Path $tools -Force | Out-Null
        Write-Lag (Join-Path $tools 'contract-lag.ps1') $(if ($version -eq '2026.1.10') { $good } else { '{"contract":"EXAMPLE","synced":"1.1"}' })
    }
    $savedProfile = $env:USERPROFILE; $savedHome = $env:HOME; $savedHarness = $env:SZA_HARNESS_ROOT
    try {
        $env:USERPROFILE = Join-Path $dir 'home'; $env:HOME = $env:USERPROFILE; $env:SZA_HARNESS_ROOT = $null
        & pwsh -NoProfile -File $gate -PointersRoot $dir
        if ($LASTEXITCODE -ne 0) { throw 'newest installed canon was not used' }
    } finally { $env:USERPROFILE = $savedProfile; $env:HOME = $savedHome; $env:SZA_HARNESS_ROOT = $savedHarness }
    Write-Host 'ContractPointerFixtures: PASS (matching with versionless rows, stale pointer, stale index, missing canon, unreadable cell and canon discovery)'
    exit 0
} catch { Write-Host "ContractPointerFixtures: FAIL ($($_.Exception.Message))"; exit 1 }
finally { if (Test-Path -LiteralPath $dir) { Remove-FileDoItem -Path $dir -Permanent -IgnoreErrors } }
