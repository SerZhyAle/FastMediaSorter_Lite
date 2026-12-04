# Shared helpers for UI kit layout, capture and gallery scripts.
# Library only: caller scripts dot-source tools/lib/Verdict.ps1 themselves.

function Split-UiList {
    param($Values)
    @($Values | Where-Object { $_ } | ForEach-Object { "$_" -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
}

function Get-UiWindowPrograms {
    [ordered]@{
        viewer  = @('settings', 'files', 'editor', 'ask', 'hotkeys')
        manager = @('share-main', 'scheduled-manager', 'scheduled-history', 'exchange-server')
        fixture = @('kit-fixture')
    }
}

function Get-UiWindowProgram {
    param([Parameter(Mandatory)][string]$WindowId)
    if ($WindowId -eq 'viewer') { return 'viewer' }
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

# What the layout walk did not judge, by name (KIT_API 7.6: never dropped), from the rows of its summary file: one
# line per window, entry and state with the sets and the scene count, and one line per entry that got no scene at
# all. Scenes and Entries are the two counts of the verdict detail.
function Get-UiNotApplicableReport {
    param([object[]]$Rows)
    $lines = [System.Collections.Generic.List[string]]::new()
    $scenes = 0
    $entries = 0
    foreach ($row in @($Rows | Where-Object { $_ })) {
        $name = if ($row.entry -eq '-') { $row.window } else { "$($row.window)/$($row.entry)" }
        $skipped = @($row.notApplicableScenes | Where-Object { $_ })
        if (-not $skipped.Count) {
            if ($row.notApplicable) {
                $why = if ($row.entry -eq '-') { 'no page or dialog' } else { 'no scene in the requested sets' }
                $lines.Add("NOT APPLICABLE ${name}: $why")
                $entries++
            }
            continue
        }
        foreach ($group in ($skipped | Group-Object -Property state)) {
            $count = [int]($group.Group | Measure-Object -Property scenes -Sum).Sum
            $sets = @($group.Group | ForEach-Object { $_.set } | Sort-Object -Unique) -join ', '
            $scenes += $count
            $lines.Add("NOT APPLICABLE $name state $($group.Name) (sets $sets): $count scenes")
        }
    }
    [pscustomobject]@{ Lines = $lines.ToArray(); Scenes = $scenes; Entries = $entries }
}

function Invoke-UiTestHost {
    param(
        [Parameter(Mandatory)][string]$ProjectPath,
        [Parameter(Mandatory)][string]$Filter,
        [Parameter(Mandatory)][string]$Variable,
        [Parameter(Mandatory)][string]$RequestPath,
        [Parameter(Mandatory)][string]$LogPath,
        [switch]$NoBuild,
        [ref]$ExitCode
    )
    $dotnetArgs = @('test', $ProjectPath, '-v', 'minimal', '--nologo', '--filter', $Filter)
    if ($NoBuild) { $dotnetArgs += '--no-build' }
    [System.Environment]::SetEnvironmentVariable($Variable, $RequestPath, 'Process')
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & dotnet @dotnetArgs *> $LogPath
        if ($null -ne $ExitCode) { $ExitCode.Value = $LASTEXITCODE }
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
