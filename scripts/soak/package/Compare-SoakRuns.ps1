<#
.SYNOPSIS
    Generates or re-generates an offline soak report and optionally compares it against a baseline report.
.DESCRIPTION
    Thin wrapper around soak\New-SoakReport.ps1 for comparing repeated runs on an external machine.
    Compatible with Windows PowerShell 5.1 and PowerShell 7.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$RunDir,

    [string]$BaselineReport = '',

    [string]$OutDir = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$reportScript = Join-Path $PSScriptRoot 'soak\New-SoakReport.ps1'
if (-not (Test-Path -LiteralPath $reportScript -PathType Leaf)) {
    Write-Error ("Missing report generator: {0}" -f $reportScript)
    exit 2
}

$argsMap = @{
    RunDir = $RunDir
}
if (-not [string]::IsNullOrWhiteSpace($BaselineReport)) {
    $argsMap['BaselineReport'] = $BaselineReport
}
if (-not [string]::IsNullOrWhiteSpace($OutDir)) {
    $argsMap['OutDir'] = $OutDir
}

& $reportScript @argsMap
exit $LASTEXITCODE
