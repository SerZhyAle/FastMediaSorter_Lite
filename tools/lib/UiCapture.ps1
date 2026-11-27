# Shared helpers for UI kit layout, capture and gallery scripts.
# Library only: caller scripts dot-source tools/lib/Verdict.ps1 themselves.

function Split-UiList {
    param($Values)
    @($Values | Where-Object { $_ } | ForEach-Object { "$_" -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
}

function Get-UiWindowPrograms {
    [ordered]@{
        viewer  = @('settings', 'files', 'editor', 'ask', 'hotkeys', 'spike-text')
        manager = @('share-main', 'scheduled-manager', 'exchange-server')
        fixture = @('kit-fixture')
    }
}

function Get-UiWindowProgram {
    param([Parameter(Mandatory)][string]$WindowId)
    $programs = Get-UiWindowPrograms
    foreach ($prog in $programs.Keys) {
        if ($WindowId -in $programs[$prog]) { return $prog }
    }
    throw "unknown window id: $WindowId"
}

function Get-UiCaptureName {
    param(
        [Parameter(Mandatory)][string]$Window,
        [Parameter(Mandatory)][string]$Entry,
        [Parameter(Mandatory)][string]$State,
        [Parameter(Mandatory)][string]$Set,
        [Parameter(Mandatory)][string]$Language,
        [Parameter(Mandatory)][string]$Theme,
        [Parameter(Mandatory)][int]$Scale,
        [Parameter(Mandatory)][string]$UiProfile
    )
    $safeState = $State -replace ':', '-'
    $fields = @($Window, $Entry, $safeState, $Set, $Language, $Theme, "$Scale", $UiProfile)
    foreach ($f in $fields) {
        if ([string]::IsNullOrWhiteSpace($f) -or $f.Contains('__')) {
            throw "invalid capture name field: '$f'"
        }
    }
    ($fields -join '__') + '.png'
}

function ConvertFrom-UiCaptureName {
    param([Parameter(Mandatory)][string]$FileName)
    $leaf = [System.IO.Path]::GetFileName($FileName)
    if ($leaf -notmatch '\.png$') { return $null }
    $stem = $leaf.Substring(0, $leaf.Length - 4)
    $parts = $stem.Split([string[]]@('__'), [System.StringSplitOptions]::None)
    if ($parts.Count -ne 8) { return $null }
    foreach ($p in $parts) {
        if ([string]::IsNullOrWhiteSpace($p)) { return $null }
    }
    if ($parts[6] -notmatch '^\d+$') { return $null }
    if ($parts[7] -notin 'compact', 'ordinary') { return $null }
    [pscustomobject]@{
        window   = $parts[0]
        entry    = $parts[1]
        state    = $parts[2]
        set      = $parts[3]
        language = $parts[4]
        theme    = $parts[5]
        scale    = [int]$parts[6]
        profile  = $parts[7]
    }
}

function Invoke-UiTestHost {
    param(
        [Parameter(Mandatory)][string]$ProjectPath,
        [Parameter(Mandatory)][string]$Filter,
        [Parameter(Mandatory)][string]$Variable,
        [Parameter(Mandatory)][string]$RequestPath,
        [Parameter(Mandatory)][string]$LogPath,
        [switch]$NoBuild
    )
    $dotnetArgs = @('test', $ProjectPath, '-v', 'minimal', '--nologo', '--filter', $Filter)
    if ($NoBuild) { $dotnetArgs += '--no-build' }
    [System.Environment]::SetEnvironmentVariable($Variable, $RequestPath, 'Process')
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & dotnet @dotnetArgs *> $LogPath
    }
    finally {
        $ErrorActionPreference = $prevEap
        [System.Environment]::SetEnvironmentVariable($Variable, $null, 'Process')
    }
    if (Test-Path -LiteralPath $LogPath) {
        return Get-Content -LiteralPath $LogPath -Raw
    }
    return ''
}
