<# Contract pointer gate fixtures. Exit 0 if all expected verdicts occur, otherwise 1. #>
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$gate = Join-Path $root 'tools/Test-ContractPointers.ps1'
$dir = Join-Path $root ('temp/FMSWIN-0428-fixture-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir -Force | Out-Null
try {
    $lag = Join-Path $dir 'lag.ps1'
    @'
param($Product, [switch]$Json, $CatalogRoot)
'{"rows":[{"contract":"EXAMPLE","synced":"1.2"}]}'
'@ | Set-Content -LiteralPath $lag -Encoding utf8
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
    Write-Host 'ContractPointerFixtures: PASS (matching, stale pointer, stale index and missing canon)'
    exit 0
} catch { Write-Host "ContractPointerFixtures: FAIL ($($_.Exception.Message))"; exit 1 }
finally { if (Test-Path -LiteralPath $dir) { Remove-Item -LiteralPath $dir -Recurse -Force } }
