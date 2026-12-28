<#
.SYNOPSIS
    Starts the disposable exchange fault fixture (cmd/exchange-fault-fixture) for Android conformance checks.

.DESCRIPTION
    Resolves a 64-bit Go toolchain, pins GOARCH=amd64 and CGO_ENABLED=0, and runs
    ./cmd/exchange-fault-fixture from exchange-server/. Forward any fixture flags after the script name
    (for example: -Listen 0.0.0.0:22022 -Control 127.0.0.1:22023 -EmulatorHost 10.0.2.2).
#>
[CmdletBinding()]
param(
    [string]$Listen = '0.0.0.0:22022',
    [string]$Control = '127.0.0.1:22023',
    [string]$EmulatorHost = '10.0.2.2',
    [string]$PublicEndpoint = '',
    [string]$Login = 'fixture',
    [string]$Password = '',
    [string]$AdminPassword = '',
    [string]$DataDir = '',
    [switch]$KeepDir,
    [string]$ReadyFile = ''
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

function Resolve-Go64 {
    $candidates = @()
    foreach ($root in (@($env:ProgramW6432, $env:ProgramFiles) | Where-Object { $_ } | Select-Object -Unique)) {
        $p = Join-Path $root 'Go\bin\go.exe'
        if (Test-FileDoPath -Path $p -PathType Leaf) { $candidates += $p }
    }
    foreach ($c in @(Get-Command go -All -ErrorAction SilentlyContinue)) { $candidates += $c.Source }
    foreach ($c in ($candidates | Select-Object -Unique)) {
        $arch = $null
        try { $arch = (& $c env GOHOSTARCH 2>$null) } catch { }
        if ($arch -eq 'amd64') { return $c }
    }
    return $null
}

$go = Resolve-Go64
if (-not $go) {
    Write-Error 'No 64-bit Go toolchain (GOHOSTARCH=amd64) found.'
    exit 2
}

$repoRoot = Split-Path $PSScriptRoot -Parent
$moduleDir = Join-Path $repoRoot 'exchange-server'

$argsList = @(
    'run', './cmd/exchange-fault-fixture',
    '--listen', $Listen,
    '--control', $Control,
    '--emulator-host', $EmulatorHost,
    '--login', $Login
)
if ($PublicEndpoint) { $argsList += @('--public-endpoint', $PublicEndpoint) }
if ($Password) { $argsList += @('--password', $Password) }
if ($AdminPassword) { $argsList += @('--admin-password', $AdminPassword) }
if ($DataDir) { $argsList += @('--data-dir', $DataDir) }
if ($KeepDir) { $argsList += '--keep-dir' }
if ($ReadyFile) { $argsList += @('--ready-file', $ReadyFile) }

$saved = @{}
foreach ($k in 'GOARCH', 'CGO_ENABLED', 'GOFLAGS') {
    $saved[$k] = [Environment]::GetEnvironmentVariable($k, 'Process')
}

Push-Location $moduleDir
try {
    $env:GOARCH = 'amd64'
    $env:CGO_ENABLED = '0'
    $env:GOFLAGS = '-buildvcs=false'
    # native: interactive foreground Go fixture streaming console output directly.
    & $go @argsList
    exit $LASTEXITCODE
} finally {
    Pop-Location
    foreach ($k in $saved.Keys) {
        [Environment]::SetEnvironmentVariable($k, $saved[$k], 'Process')
    }
}
