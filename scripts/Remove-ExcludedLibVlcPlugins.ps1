<#
.SYNOPSIS
    Removes the excluded copyleft LibVLC plugins and lua/ script tree defined in
    scripts/libvlc-plugin-policy.json from one or more libvlc\ directories (FMSWIN-1266).

.DESCRIPTION
    MSBuild PreserveNewest never deletes previously-copied files from an existing bin\Release
    tree, and packagers copying from bin\Release or staging archives must never leak excluded
    GPL plugins into any package shape. This helper reads scripts/libvlc-plugin-policy.json and
    removes every excluded plugin DLL and excluded directory from each architecture subfolder
    (win-x64, win-x86) under -LibVlcDir (or directly under -RootDir\libvlc).
#>
[CmdletBinding()]
param(
    [string]$LibVlcDir = '',
    [string]$RootDir = '',
    [switch]$Quiet
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

$policyPath = Join-Path $PSScriptRoot 'libvlc-plugin-policy.json'
if (-not (Test-FileDoPath -Path $policyPath -PathType Leaf)) {
    throw "LibVLC plugin policy not found: $policyPath"
}
$policy = Read-FileDoText -Path $policyPath -MaxBytes '1MB' | ConvertFrom-Json

$targetLibVlc = $LibVlcDir
if (-not $targetLibVlc -and $RootDir) {
    $targetLibVlc = Join-Path $RootDir 'libvlc'
}
if (-not $targetLibVlc) {
    throw 'Pass -LibVlcDir or -RootDir.'
}
if (-not (Test-FileDoPath -Path $targetLibVlc -PathType Container)) {
    if (-not $Quiet) { Write-Host "LibVLC folder not present (nothing to prune): $targetLibVlc" }
    exit 0
}

$archRoots = @()
foreach ($arch in @('win-x64', 'win-x86')) {
    $cand = Join-Path $targetLibVlc $arch
    if (Test-FileDoPath -Path $cand -PathType Container) { $archRoots += $cand }
}
if ($archRoots.Count -eq 0 -and (Test-FileDoPath -Path (Join-Path $targetLibVlc 'plugins') -PathType Container)) {
    $archRoots = @($targetLibVlc)
}

$removed = 0
foreach ($archRoot in $archRoots) {
    foreach ($relFile in @($policy.excludedPlugins)) {
        $full = Join-Path $archRoot ($relFile -replace '/', '\')
        if (Test-FileDoPath -Path $full -PathType Leaf) {
            Remove-FileDoItem -Path $full -Permanent
            $removed++
            if (-not $Quiet) { Write-Host "  Removed excluded LibVLC plugin: $full" }
        }
    }
    foreach ($relDir in @($policy.excludedDirectories)) {
        $fullDir = Join-Path $archRoot ($relDir -replace '/', '\')
        if (Test-FileDoPath -Path $fullDir -PathType Container) {
            Remove-FileDoItem -Path $fullDir -Permanent
            $removed++
            if (-not $Quiet) { Write-Host "  Removed excluded LibVLC folder: $fullDir" }
        }
    }
    # Remove empty plugins\lua folder if it remains after deleting liblua_plugin.dll.
    $luaPluginDir = Join-Path $archRoot 'plugins\lua'
    if (Test-FileDoPath -Path $luaPluginDir -PathType Container) {
        if (@(Get-FileDoFiles -Path $luaPluginDir -Limit 1).Count -eq 0) {
            Remove-FileDoItem -Path $luaPluginDir -Permanent
        }
    }
}

if (-not $Quiet) {
    Write-Host "LibVLC plugin prune complete ($removed item(s) removed under $targetLibVlc)."
}
