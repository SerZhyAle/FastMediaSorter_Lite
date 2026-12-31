# Resume ledger of tests/Integration/ReleaseVisualGate.ps1 (FMSWIN-1618). The ledger belongs to one -EvidenceDir
# and one candidate build: a unit recorded as passed is not run again, a changed build discards every record.
# Units: forms/viewer, forms/manager, captures, and one unit per layout window and entry.
# Callers load scripts/lib/FileDoCli.ps1 and scripts/lib/Freshness.ps1 first.

# Every LayoutWalk window but the test fixture. "hotkeys" is a settings page, walked under settings.
$VisualLayoutWindows = @('settings', 'files', 'editor', 'ask', 'share-main', 'scheduled-manager', 'scheduled-history', 'exchange-server',
    'external-control', 'photo-compare', 'my-devices', 'offered-screen')
$VisualCommandUnits = [ordered]@{
    'forms/viewer'  = 'Viewer UI forms (Kind=UiForm)'
    'forms/manager' = 'Share Manager UI forms (Kind=UiForm)'
    'captures'      = 'Shown kit-window captures'
}

# Hash of what the checks judge: the programs and libraries of every directory, and the listed extra files.
function Get-VisualBuildHash([string[]]$Directories, [string[]]$Files = @()) {
    $lines = [Collections.Generic.List[string]]::new()
    $index = 0
    foreach ($directory in $Directories) {
        foreach ($file in @(Get-FreshnessTree $directory)) {
            if ($file -notmatch '\.(exe|dll)$') { continue }
            $lines.Add("$index|$(Get-FreshnessRelative $directory $file)|$(Get-FreshnessHash $file)")
        }
        $index++
    }
    foreach ($file in $Files) { $lines.Add("file|$([IO.Path]::GetFileName($file))|$(Get-FreshnessHash $file)") }
    $lines.Sort([StringComparer]::Ordinal)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [Convert]::ToHexString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($lines -join "`n"))).ToLowerInvariant() }
    finally { $sha.Dispose() }
}

function New-VisualLedger([string]$Build) {
    return [pscustomobject]@{ schema = 1; build = $Build; attempts = 0; passed = @(); layout = [pscustomobject]@{} }
}

# A missing, unreadable or foreign-build ledger yields an empty one.
function Read-VisualLedger([string]$Path, [string]$Build) {
    if (Test-FileDoPath -Path $Path -PathType Leaf) {
        try {
            $ledger = Read-FileDoText -Path $Path -MaxBytes '8MB' | ConvertFrom-Json
            if ($ledger.schema -eq 1 -and $ledger.build -ceq $Build) { return $ledger }
            $fresh = New-VisualLedger $Build
            $fresh.attempts = [int]$ledger.attempts
            return $fresh
        } catch { return (New-VisualLedger $Build) }
    }
    return (New-VisualLedger $Build)
}

function Save-VisualLedger([string]$Path, $Ledger) {
    [void](Write-FileDoText -Path $Path -Text (($Ledger | ConvertTo-Json -Depth 8) + "`n") -Replace)
}

# A layout window is complete when its entries are known and every one of them passed.
function Test-VisualLayoutWindow($Ledger, [string]$Window) {
    $known = $Ledger.layout.PSObject.Properties[$Window]
    if (-not $known -or -not @($known.Value).Count) { return $false }
    foreach ($entry in @($known.Value)) { if (@($Ledger.passed) -cnotcontains "layout/$Window/$entry") { return $false } }
    return $true
}

# What the next attempt has to run: the selection minus what already passed on this build.
function Get-VisualPlan($Ledger, [string[]]$Step = @(), [string[]]$Window = @(), [string[]]$Entry = @(), [string]$Exclude = '') {
    $steps = @($Step | Where-Object { $_ })
    $windows = @($Window | Where-Object { $_ })
    $entries = @($Entry | Where-Object { $_ })
    if (-not $steps.Count) {
        $steps = if ($entries.Count) { @('layout') } elseif ($windows.Count) { @('layout', 'captures') } else { @('forms', 'layout', 'captures') }
    }
    $passed = @($Ledger.passed)
    $forms = @(if ($steps -contains 'forms') { 'forms/viewer', 'forms/manager' | Where-Object { $passed -cnotcontains $_ } })
    $layout = @(if ($steps -contains 'layout') {
        $VisualLayoutWindows | Where-Object { $_ -ne $Exclude -and (-not $windows.Count -or $windows -contains $_) -and -not (Test-VisualLayoutWindow $Ledger $_) }
    })
    $captures = $steps -contains 'captures' -and $passed -cnotcontains 'captures'
    return [pscustomobject]@{
        forms = $forms
        layoutWindows = $layout
        entries = $entries
        passed = @($passed | Where-Object { $_ -clike 'layout/*' })
        captures = [bool]$captures
        captureWindows = $windows
        empty = (-not $forms.Count -and -not $layout.Count -and -not $captures)
    }
}

# Adds what an attempt proved. Commands are summary.json records, Rows the lines of layout-summary.jsonl,
# Discovered the content of layout-entries.json (window -> entry names), Unproven the window/entry names of a
# test process that failed without naming a faulty entry.
function Add-VisualResult($Ledger, [object[]]$Commands = @(), [object[]]$Rows = @(), $Discovered = $null, [string[]]$Unproven = @(), [switch]$PartialCaptures) {
    $passed = [Collections.Generic.List[string]]::new()
    foreach ($unit in @($Ledger.passed)) { $passed.Add([string]$unit) }
    foreach ($unit in $VisualCommandUnits.Keys) {
        if ($unit -eq 'captures' -and $PartialCaptures) { continue }
        $record = @($Commands | Where-Object { $_.name -ceq $VisualCommandUnits[$unit] }) | Select-Object -Last 1
        if (-not $record) { continue }
        [void]$passed.Remove($unit)
        if ($record.verdict -eq 'PASS') { $passed.Add($unit) }
    }
    if ($Discovered) {
        foreach ($property in $Discovered.PSObject.Properties) {
            $Ledger.layout | Add-Member -NotePropertyName $property.Name -NotePropertyValue @($property.Value) -Force
        }
    }
    foreach ($group in @($Rows | Group-Object { "layout/$($_.window)/$($_.entry)" } -CaseSensitive)) {
        [void]$passed.Remove($group.Name)
        $scenes = [int](($group.Group | Measure-Object -Property scenes -Sum).Sum)
        $faults = [int](($group.Group | Measure-Object -Property faults -Sum).Sum)
        # As the runner judges it: a settings entry needs a scene, elsewhere an entry that does not apply is
        # accepted while its window has scenes.
        $window = [string]$group.Group[0].window
        $applies = $scenes -ge 1
        if (-not $applies -and $window -cne 'settings') {
            $applies = [int](($group.Group | Measure-Object -Property notApplicable -Sum).Sum) -ge 1 -and
                (@($Rows | Where-Object { $_.window -ceq $window -and $_.scenes -ge 1 }).Count -gt 0 -or
                 @($passed | Where-Object { $_ -clike "layout/$window/*" }).Count -gt 0)
        }
        if ($applies -and $faults -eq 0) { $passed.Add($group.Name) }
    }
    foreach ($name in @($Unproven | Where-Object { $_ })) { [void]$passed.Remove("layout/$name") }
    $Ledger.passed = @($passed)
}

# What the whole gate still lacks on this build; empty means every unit passed.
function Get-VisualMissing($Ledger, [string]$Exclude = '') {
    foreach ($unit in $VisualCommandUnits.Keys) { if (@($Ledger.passed) -cnotcontains $unit) { $unit } }
    # A window the package leaves out is not walked, so it is never missing.
    foreach ($window in $VisualLayoutWindows) { if ($window -ne $Exclude -and -not (Test-VisualLayoutWindow $Ledger $window)) { "layout/$window" } }
}
