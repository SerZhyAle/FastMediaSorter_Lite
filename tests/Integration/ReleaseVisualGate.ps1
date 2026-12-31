<#
.SYNOPSIS
    Runs and records the release UI checks on a stage machine, or self-tests the release gate wiring.

.DESCRIPTION
    The release run transfers only the versioned app stage, prebuilt test outputs, the UI scripts
    and their declared assets. windows-stage.ps1 owns the device lease and releases it on every
    return path. The default invocation is the fast offline regression check.

    A full run takes close to an hour. A caller that cannot wait that long in one call starts it with
    -Run -Detach (a scheduled task on the stage, the lease held) and calls -Collect with the same
    -EvidenceDir until the verdict is no longer "still running"; -Collect releases the lease.

    A second -Run with the same -EvidenceDir resumes it: <EvidenceDir>.ledger.json records what passed for the
    hash of the candidate build, only the rest runs (evidence in <EvidenceDir>-r2, -r3 ..), and the verdict covers
    every attempt. A changed build discards the ledger. -Step (forms, layout, captures), -Window and -Entry narrow
    an attempt; -Entry is a page id or dialog:<id>. A narrowed attempt passes the gate only when nothing else is left.
#>
[CmdletBinding(DefaultParameterSetName = 'SelfTest')]
param(
    [Parameter(ParameterSetName = 'Run', Mandatory)][switch]$Run,
    [Parameter(ParameterSetName = 'SelfTest')][switch]$SelfTest,
    [Parameter(ParameterSetName = 'Collect', Mandatory)][switch]$Collect,
    [Parameter(ParameterSetName = 'Run')][switch]$Detach,
    [Parameter(ParameterSetName = 'Collect')][ValidateRange(0, 480)][int]$WaitSeconds = 420,
    [Parameter(ParameterSetName = 'Run', Mandatory)][ValidatePattern('^\d{2}\.\d{1,2}\.\d{1,2}\.\d{4}$')][string]$Version,
    [Parameter(ParameterSetName = 'Run', Mandatory)][string]$ProductDir,
    [Parameter(ParameterSetName = 'Run', Mandatory)][Parameter(ParameterSetName = 'Collect', Mandatory)][string]$EvidenceDir,
    # One stage of the windows-stage pool for every call; default the first ready one that nobody holds.
    [Parameter(ParameterSetName = 'Run')][string]$Stage = '',
    [Parameter(ParameterSetName = 'Run')][string[]]$Step = @(),
    [Parameter(ParameterSetName = 'Run')][string[]]$Window = @(),
    [Parameter(ParameterSetName = 'Run')][string[]]$Entry = @(),
    [string]$StageScript = $(if ($env:SZA_WINDOWS_STAGE_SCRIPT) { $env:SZA_WINDOWS_STAGE_SCRIPT } else { 'P:\WEB\sza-unified-rules\tools\harness\devices\windows-stage.ps1' })
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. (Join-Path $repoRoot 'scripts\lib\FileDoCli.ps1')
. (Join-Path $repoRoot 'scripts\lib\Freshness.ps1')
. (Join-Path $repoRoot 'scripts\lib\VisualGateLedger.ps1')

function Convert-StageExitToCheckCode([int]$ExitCode) {
    if ($ExitCode -eq 0) { return 0 }
    if ($ExitCode -eq 1) { return 1 }
    # windows-stage uses 2 for could-not-verify and 3 for a busy lease. The CHECK-VERDICT
    # contract has only 0/1/2, so retain the exact stage code in the detail and aggregate as 2.
    return 2
}

function Write-VisualVerdict([int]$Code, [string]$Detail) {
    $word = switch ($Code) { 0 { 'PASS' } 1 { 'FAIL' } default { 'COULD NOT VERIFY' } }
    Write-Output "ReleaseVisualGate: $word ($Detail)"
    exit $Code
}

function Invoke-StageTool([string[]]$Arguments) {
    $selfRes = if (Test-FileDoCliOption -Name 'query processes' -Option '--pid') { Invoke-FileDoJson -Operation 'query processes' -Arguments @('query', 'processes', '--pid', [string]$PID) -AllowExitCodes @(0) } else { $null }
    $pwsh = if ($selfRes -and $selfRes.Ok -and $selfRes.Json.data -and $selfRes.Json.data.PSObject.Properties['processes'] -and @($selfRes.Json.data.processes).Count -gt 0 -and @($selfRes.Json.data.processes)[0].path) { [string](@($selfRes.Json.data.processes)[0].path) } else { (Get-Process -Id $PID).Path }
    $lines = @(& $pwsh -NoLogo -NoProfile -File $StageScript @Arguments 2>&1 | ForEach-Object { "$_" })
    return [pscustomobject]@{ Code = $LASTEXITCODE; Lines = $lines }
}

# The newest build wins: a leftover Release assembly must not stand in for a later Debug one.
function Resolve-TestOutput([string[]]$Candidates) {
    $found = @($Candidates | ForEach-Object { Join-Path $repoRoot $_ } |
        Where-Object { Test-FileDoPath -Path $_ -PathType Leaf } |
        ForEach-Object { Get-FileDoInfo -Path $_ } |
        Sort-Object { [DateTime]::Parse($_.modTime, [Globalization.CultureInfo]::InvariantCulture) } -Descending)
    if ($found.Count) { return $found[0].path }
    return ''
}

# `check` over a pool prints one ready line per stage, each followed by that stage's lease state.
function Select-FreeStage([string[]]$Lines) {
    for ($i = 0; $i -lt $Lines.Count - 1; $i++) {
        if ($Lines[$i] -match '^windows-stage: \[(?<name>[^\]]+)\] .+\(ready\)\s*$') {
            $name = $Matches.name
            if ($Lines[$i + 1] -match '^device-lease: no target is leased') { return $name }
        }
    }
    return ''
}

# Pure verdict resolver shared by Complete-VisualRun and the offline self-test.
function Resolve-VisualRunVerdict([int]$StageExit, [object[]]$Commands, [string]$Stage, [int]$Width, [int]$Height, [int]$Scale, [string]$EvidenceDir) {
    $checkCode = Convert-StageExitToCheckCode $StageExit
    if ($checkCode -ne 0) {
        return [pscustomobject]@{ Code = $checkCode; Detail = "stage visual checks; windows-stage exit $StageExit; evidence $EvidenceDir" }
    }
    if (@($Commands | Where-Object { $_.verdict -ne 'PASS' }).Count -gt 0 -or -not $Commands.Count) {
        return [pscustomobject]@{ Code = 2; Detail = "stage returned incomplete command verdicts; windows-stage exit 0; evidence $EvidenceDir" }
    }
    return [pscustomobject]@{ Code = 0; Detail = "node:$Stage ${Width}x${Height} at ${Scale}%; all visual checks passed; evidence $EvidenceDir" }
}

# The record and the verdict of a finished stage run, the same for a waiting and a collected run.
function Complete-VisualRun($State, [int]$StageExit, [string[]]$StageOutput) {
    $commands = @()
    $remoteSummary = Join-Path $State.evidenceDir 'summary.json'
    if (Test-FileDoPath -Path $remoteSummary -PathType Leaf) {
        try { $commands = @((Read-FileDoText -Path $remoteSummary -MaxBytes '8MB' | ConvertFrom-Json).commands) } catch { $commands = @() }
    }
    $summaryJson = [ordered]@{
        schema = 1
        version = $State.version
        stage = [ordered]@{ id = "node:$($State.stage)"; computer = $State.computer; width = $State.width; height = $State.height; scale = $State.scale }
        checkScope = [ordered]@{
            uiForms = 'All Kind=UiForm tests from viewer net10 and Share Manager'
            layout = 'All kit windows; languages ru,ar; scales 100,175; themes light and contrast'
            captures = "Targets of scripts/ui-standard-gallery.json, shown live app, 100 %; left out: $($State.excludeWindow)"
        }
        stageCommandExitCode = $StageExit
        stageCommandVerdict = if ($StageExit -eq 0) { 'PASS' } elseif ($StageExit -eq 1) { 'FAIL' } else { 'COULD NOT VERIFY' }
        stageRuntimeSetupExitCode = $State.sdkExit
        sdkSetupOutput = @($State.sdkLines)
        commands = $commands
        stageOutput = @($StageOutput)
    } | ConvertTo-Json -Depth 8
    [void](Write-FileDoText -Path (Join-Path (Split-Path -Parent $State.evidenceDir) 'release-visual-summary.json') -Text ($summaryJson + "`n") -Replace)

    $verdict = Resolve-VisualRunVerdict -StageExit $StageExit -Commands $commands -Stage $State.stage -Width $State.width -Height $State.height -Scale $State.scale -EvidenceDir $State.evidenceDir

    $ledger = Read-VisualLedger $State.ledgerPath $State.build
    $rowsPath = Join-Path $State.evidenceDir 'layout-summary.jsonl'
    $rows = @(if (Test-FileDoPath -Path $rowsPath -PathType Leaf) { Read-FileDoLines -Path $rowsPath -MaxBytes '16MB' | Where-Object { $_ -and $_.Trim() } | ForEach-Object { $_ | ConvertFrom-Json } })
    $entriesPath = Join-Path $State.evidenceDir 'layout-entries.json'
    $discovered = if (Test-FileDoPath -Path $entriesPath -PathType Leaf) { Read-FileDoText -Path $entriesPath -MaxBytes '8MB' | ConvertFrom-Json } else { $null }
    $unprovenPath = Join-Path $State.evidenceDir 'layout-unproven.txt'
    $unproven = @(if (Test-FileDoPath -Path $unprovenPath -PathType Leaf) { Read-FileDoLines -Path $unprovenPath -MaxBytes '8MB' | Where-Object { $_ } })
    Add-VisualResult -Ledger $ledger -Commands $commands -Rows $rows -Discovered $discovered -Unproven $unproven -PartialCaptures:([bool]$State.partialCaptures)
    Save-VisualLedger $State.ledgerPath $ledger
    $missing = @(Get-VisualMissing $ledger -Exclude ([string]$State.excludeWindow))
    if ($verdict.Code -eq 0 -and $missing.Count) {
        Write-VisualVerdict 2 "what ran passed, but not yet passed on this build: $($missing -join ', '); run again with the same -EvidenceDir"
    }
    Write-VisualVerdict $verdict.Code $verdict.Detail
}

if (-not $Run -and -not $Collect) {
    $failures = [Collections.Generic.List[string]]::new()
    $releasePath = Join-Path $repoRoot 'scripts\Release.ps1'
    $runAllPath = Join-Path $repoRoot 'scripts\Run-AllTests.ps1'
    $invokeTestsPath = Join-Path $repoRoot 'scripts\Invoke-Tests.ps1'
    $release = Read-FileDoText -Path $releasePath -MaxBytes '8MB'
    $runAll = Read-FileDoText -Path $runAllPath -MaxBytes '8MB'
    $invokeTests = Read-FileDoText -Path $invokeTestsPath -MaxBytes '8MB'
    $realVerdictLib = Join-Path $repoRoot 'scripts\lib\Verdict.ps1'
    . $realVerdictLib

    # --- Layer A: AST and runner isolation checks ---
    $relTokens = $null; $relErrors = $null
    $relAst = [System.Management.Automation.Language.Parser]::ParseFile($releasePath, [ref]$relTokens, [ref]$relErrors)
    if ($relErrors.Count -gt 0) { $failures.Add("Release.ps1 parse errors: $($relErrors.Count)") }
    $badParams = @()
    if ($relAst.ParamBlock) {
        $badParams = @($relAst.ParamBlock.Parameters | ForEach-Object { $_.Name.VariablePath.UserPath } | Where-Object { $_ -match '^(?:Skip)?VisualGate$' })
    }
    if ($badParams.Count -gt 0) { $failures.Add("Release.ps1 exposes forbidden visual-gate switch: $($badParams -join ', ')") }
    if ([regex]::IsMatch($release, '(?m)^\s*\[switch\]\s*\$VisualGate\b|\bif\s*\(\s*\$VisualGate\s*\)')) {
        $failures.Add('Release.ps1 still contains an opt-in $VisualGate switch or guard')
    }

    $buildAt = $release.IndexOf("Invoke-Step `"Local package build", [StringComparison]::Ordinal)
    $artifactAt = $release.IndexOf("Invoke-Step `"The staged packages hold neither conformance verb", [StringComparison]::Ordinal)
    $gateAt = $release.IndexOf("'..\tests\Integration\ReleaseVisualGate.ps1'", [StringComparison]::Ordinal)
    $verdictAt = $release.IndexOf('# --- The verdict', [StringComparison]::Ordinal)
    $tagGuardAt = if ($verdictAt -ge 0) { $release.IndexOf('if ($code -ne 0)', $verdictAt, [StringComparison]::Ordinal) } else { -1 }
    $tagAt = if ($tagGuardAt -ge 0) { $release.IndexOf("Step `"Creating and pushing the tag", $tagGuardAt, [StringComparison]::Ordinal) } else { -1 }
    if ($buildAt -lt 0 -or $artifactAt -le $buildAt -or $gateAt -le $artifactAt -or $verdictAt -le $gateAt -or $tagGuardAt -lt $verdictAt -or $tagAt -le $tagGuardAt) {
        $failures.Add("Release.ps1 ordering invalid (build=$buildAt artifact=$artifactAt gate=$gateAt verdict=$verdictAt guard=$tagGuardAt tag=$tagAt)")
    }

    $raTokens = $null; $raErrors = $null
    $raAst = [System.Management.Automation.Language.Parser]::ParseFile($runAllPath, [ref]$raTokens, [ref]$raErrors)
    if ($raErrors.Count -gt 0) { $failures.Add("Run-AllTests.ps1 parse errors: $($raErrors.Count)") }
    $raCalls = @($raAst.FindAll({
        param($n)
        $n -is [System.Management.Automation.Language.CommandAst] -and
            $n.GetCommandName() -eq 'Invoke-ScriptSuite' -and
            $n.Extent.Text -match 'ReleaseVisualGate\.ps1'
    }, $true))
    if ($raCalls.Count -ne 1) {
        $failures.Add("Run-AllTests.ps1 expected 1 Invoke-ScriptSuite call for ReleaseVisualGate.ps1, found $($raCalls.Count)")
    } else {
        $raText = $raCalls[0].Extent.Text
        if ($raText -match '(?i)(?:[''"]-Run[''"]|[''"]-Collect[''"]|\s-Run\b|\s-Collect\b)') {
            $failures.Add('Run-AllTests.ps1 passes -Run or -Collect to ReleaseVisualGate.ps1')
        }
    }

    $itTokens = $null; $itErrors = $null
    $itAst = [System.Management.Automation.Language.Parser]::ParseFile($invokeTestsPath, [ref]$itTokens, [ref]$itErrors)
    if ($itErrors.Count -gt 0) { $failures.Add("Invoke-Tests.ps1 parse errors: $($itErrors.Count)") }
    $releaseBranch = $itAst.FindAll({
        param($n)
        $n -is [System.Management.Automation.Language.IfStatementAst]
    }, $true) | ForEach-Object {
        $_.Clauses | Where-Object { $_.Item1.Extent.Text -match "\`$Area\s+-eq\s+'release'" } | ForEach-Object { $_.Item2 }
    } | Select-Object -First 1
    if (-not $releaseBranch) {
        $failures.Add("Invoke-Tests.ps1 missing elseif (`$Area -eq 'release') branch")
    } else {
        $itCalls = @($releaseBranch.FindAll({
            param($n)
            $n -is [System.Management.Automation.Language.CommandAst] -and
                $n.GetCommandName() -eq 'Invoke-ChildCheck'
        }, $true))
        if ($itCalls.Count -ne 1) {
            $failures.Add("Invoke-Tests.ps1 release branch expected 1 Invoke-ChildCheck call, found $($itCalls.Count)")
        } else {
            $itCallText = $itCalls[0].Extent.Text
            if ($itCallText -notmatch 'ReleaseVisualGate\.ps1') {
                $failures.Add('Invoke-Tests.ps1 release branch does not invoke ReleaseVisualGate.ps1')
            }
            if ($itCallText -match '(?i)(?:[''"]-Run[''"]|[''"]-Collect[''"]|\s-Run\b|\s-Collect\b)') {
                $failures.Add('Invoke-Tests.ps1 release branch passes -Run or -Collect to ReleaseVisualGate.ps1')
            }
        }
    }

    $self = Read-FileDoText -Path $PSCommandPath -MaxBytes '8MB'
    $runnerAt = $self.IndexOf("`n`$stageRunner = @'", [StringComparison]::Ordinal)
    if ($runnerAt -lt 0) {
        $failures.Add('could not locate $stageRunner template in ReleaseVisualGate.ps1')
    } else {
        $runnerEndAt = $self.IndexOf("`n'@", $runnerAt, [StringComparison]::Ordinal)
        $runnerText = $self.Substring($runnerAt, $runnerEndAt - $runnerAt)
        if ($runnerText -match '-FileDo' -and $runnerText -notmatch "(?m)^\. \(Join-Path \`$workRoot 'scripts\\lib\\FileDoCli\.ps1'\)") {
            $failures.Add('the stage runner calls FileDO helpers without loading scripts\lib\FileDoCli.ps1')
        }
    }

    # --- Layer B: stage exit mapping and Resolve-VisualRunVerdict ---
    $cases = @(
        @{ Stage = 0; Expected = 0 },
        @{ Stage = 1; Expected = 1 },
        @{ Stage = 2; Expected = 2 },
        @{ Stage = 3; Expected = 2 },
        @{ Stage = 124; Expected = 2 },
        @{ Stage = 99; Expected = 2 }
    )
    foreach ($c in $cases) {
        $actual = Convert-StageExitToCheckCode $c.Stage
        if ($actual -ne $c.Expected) {
            $failures.Add("Convert-StageExitToCheckCode($($c.Stage)) expected $($c.Expected), got $actual")
        }
    }
    $fourPass = @(
        [pscustomobject]@{ name = 'a'; verdict = 'PASS' },
        [pscustomobject]@{ name = 'b'; verdict = 'PASS' },
        [pscustomobject]@{ name = 'c'; verdict = 'PASS' },
        [pscustomobject]@{ name = 'd'; verdict = 'PASS' }
    )
    $verdictCases = @(
        @{ Name = 'exit0-4pass';    Exit = 0;   Cmds = $fourPass; Expected = 0 },
        @{ Name = 'exit0-empty';    Exit = 0;   Cmds = @();       Expected = 2 },
        @{ Name = 'exit0-has-fail'; Exit = 0;   Cmds = @([pscustomobject]@{ name = 'a'; verdict = 'PASS' }, [pscustomobject]@{ name = 'b'; verdict = 'FAIL' }); Expected = 2 },
        @{ Name = 'exit0-has-cnv';  Exit = 0;   Cmds = @([pscustomobject]@{ name = 'a'; verdict = 'PASS' }, [pscustomobject]@{ name = 'b'; verdict = 'COULD NOT VERIFY' }); Expected = 2 },
        @{ Name = 'exit1-4pass';    Exit = 1;   Cmds = $fourPass; Expected = 1 },
        @{ Name = 'exit2';          Exit = 2;   Cmds = $fourPass; Expected = 2 },
        @{ Name = 'exit3-busy';     Exit = 3;   Cmds = $fourPass; Expected = 2 },
        @{ Name = 'exit124-tmout';  Exit = 124; Cmds = $fourPass; Expected = 2 }
    )
    foreach ($vc in $verdictCases) {
        $res = Resolve-VisualRunVerdict -StageExit $vc.Exit -Commands $vc.Cmds -Stage 'STAGING' -Width 1920 -Height 1080 -Scale 100 -EvidenceDir 'C:\ev'
        if ($res.Code -ne $vc.Expected) {
            $failures.Add("Resolve-VisualRunVerdict($($vc.Name)) expected $($vc.Expected), got $($res.Code)")
        }
    }

    # --- Layer B2: resume ledger (FMSWIN-1618) ---
    $ledgerScratch = Join-Path ([IO.Path]::GetTempPath()) ("fms-rvg-ledger-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
    try {
        [void](New-FileDoDirectory -Path $ledgerScratch)
        $binary = Join-Path $ledgerScratch 'app.dll'
        $ledgerFile = Join-Path $ledgerScratch 'evidence.ledger.json'
        [void](Write-FileDoText -Path $binary -Text 'one' -Replace)
        $buildOne = Get-VisualBuildHash -Directories @($ledgerScratch)
        $ledger = Read-VisualLedger $ledgerFile $buildOne
        $first = Get-VisualPlan -Ledger $ledger
        if ($first.forms.Count -ne 2 -or $first.layoutWindows.Count -ne 12 -or -not $first.captures) { $failures.Add('ledger: a fresh plan does not run everything') }

        # Everything passes except one settings entry.
        $commands = @($VisualCommandUnits.Values | ForEach-Object { [pscustomobject]@{ name = $_; verdict = 'PASS' } })
        $discovered = [ordered]@{}
        # Not $window: that is the typed -Window parameter of this script.
        $rows = @(foreach ($id in $VisualLayoutWindows) {
            $discovered[$id] = @('one', 'two')
            foreach ($name in 'one', 'two') {
                [pscustomobject]@{ window = $id; entry = $name; scenes = 4; faults = [int]($id -eq 'settings' -and $name -eq 'two'); notApplicable = 0 }
            }
        })
        Add-VisualResult -Ledger $ledger -Commands $commands -Rows $rows -Discovered ([pscustomobject]$discovered)
        Save-VisualLedger $ledgerFile $ledger
        $ledger = Read-VisualLedger $ledgerFile $buildOne
        $retry = Get-VisualPlan -Ledger $ledger
        if ($retry.forms.Count -or $retry.captures -or ($retry.layoutWindows -join ',') -ne 'settings' -or
            @($retry.passed) -cnotcontains 'layout/settings/one' -or @($retry.passed) -ccontains 'layout/settings/two') {
            $failures.Add('ledger: the retry does not run the failed entry only')
        }
        if ((@(Get-VisualMissing $ledger) -join ',') -ne 'layout/settings') { $failures.Add('ledger: missing units are wrong after one failed entry') }

        # The retry passes and merges into the verdict of the run.
        Add-VisualResult -Ledger $ledger -Rows @([pscustomobject]@{ window = 'settings'; entry = 'two'; scenes = 4; faults = 0; notApplicable = 0 })
        if (@(Get-VisualMissing $ledger).Count) { $failures.Add('ledger: a passed retry leaves units missing') }
        if (-not (Get-VisualPlan -Ledger $ledger).empty) { $failures.Add('ledger: a fully passed run still plans work') }

        Add-VisualResult -Ledger $ledger -Unproven @('files/one')
        if ((@(Get-VisualMissing $ledger) -join ',') -ne 'layout/files') { $failures.Add('ledger: an unproven entry stays passed') }
        $narrow = Get-VisualPlan -Ledger (New-VisualLedger $buildOne) -Entry @('one') -Window @('files')
        if ($narrow.forms.Count -or $narrow.captures -or ($narrow.layoutWindows -join ',') -ne 'files') { $failures.Add('ledger: -Window with -Entry does not narrow to layout') }
        $partial = New-VisualLedger $buildOne
        Add-VisualResult -Ledger $partial -Commands $commands -PartialCaptures
        if (@($partial.passed) -ccontains 'captures') { $failures.Add('ledger: narrowed captures were recorded as passed') }

        # A changed build is never reused.
        [void](Write-FileDoText -Path $binary -Text 'two' -Replace)
        $buildTwo = Get-VisualBuildHash -Directories @($ledgerScratch)
        $changed = Read-VisualLedger $ledgerFile $buildTwo
        if ($buildTwo -ceq $buildOne -or @($changed.passed).Count -or (Get-VisualPlan -Ledger $changed).layoutWindows.Count -ne 12) {
            $failures.Add('ledger: results of a different build are reused')
        }
    } catch {
        $failures.Add("ledger self-test threw: $($_.Exception.Message) at line $($_.InvocationInfo.ScriptLineNumber)")
    } finally {
        if (Test-FileDoPath -Path $ledgerScratch) { Remove-FileDoItem -Path $ledgerScratch -Permanent -IgnoreErrors }
    }

    # The stage runner is text until it runs on a stage: parse it here.
    if ($runnerAt -ge 0) {
        $runnerErrors = $null
        [void][System.Management.Automation.Language.Parser]::ParseInput($runnerText.Substring($runnerText.IndexOf("@'") + 2), [ref]$null, [ref]$runnerErrors)
        if ($runnerErrors.Count) { $failures.Add("stage runner parse errors: $($runnerErrors[0].Message)") }
    }

    # --- Layer C: end-to-end execution of real scripts/Release.ps1 in an isolated scratch root ---
    $prevRequireBinary = $env:FMS_REQUIRE_BINARY
    $scratch = Join-Path ([IO.Path]::GetTempPath()) ("fms-rvg-selftest-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
    $rs = $null
    try {
        $scratchScripts = Join-Path $scratch 'scripts'
        $scratchLib = Join-Path $scratchScripts 'lib'
        $scratchMyProj = Join-Path $scratch 'src\My Project'
        [void](New-FileDoDirectory -Path @($scratchLib, $scratchMyProj))
        $scratchRelease = Join-Path $scratchScripts 'Release.ps1'
        [void](Copy-FileDoItem -Source $releasePath -Destination $scratchRelease -Replace -Permanent)
        [void](Copy-FileDoItem -Source (Join-Path (Split-Path -Parent $releasePath) 'lib\ReleaseReceipt.ps1') -Destination (Join-Path $scratchLib 'ReleaseReceipt.ps1') -Replace -Permanent)
        $inputStub = Join-Path $scratch 'input.txt'
        [void](Write-FileDoText -Path $inputStub -Text 'one' -Replace)
        $versionStub = '26.12.25.1500'
        [void](Write-FileDoText -Path (Join-Path $scratchMyProj 'VersionInfo.vb') -Text "<Assembly: AssemblyVersion(`"$versionStub`")>`r`n<Assembly: AssemblyFileVersion(`"$versionStub`")>`r`n" -Replace)

        $verdictStub = @"
. '$($realVerdictLib.Replace("'", "''"))'
function Write-Host {
    param(
        [Parameter(Position = 0, ValueFromPipeline = `$true)]`$Object = '',
        `$ForegroundColor,
        `$BackgroundColor,
        [switch]`$NoNewline
    )
    process {
        if (`$global:RvgHarnessState) {
            `$global:RvgHarnessState.Lines.Add([string]`$Object)
        }
    }
}
function Invoke-ChildCheck([string]`$Script, [string[]]`$Arguments = @()) {
    `$name = [IO.Path]::GetFileNameWithoutExtension(`$Script)
    `$global:RvgHarnessState.Steps.Add([pscustomobject]@{ Name = `$name; Script = `$Script; Args = @(`$Arguments) })
    if (`$name -eq 'Build-OfflineRelease' -and -not `$global:RvgHarnessState.Overrides.ContainsKey(`$name)) {
        `$outputs = Get-ReceiptPackageOutputs (Split-Path (Split-Path `$Script -Parent) -Parent) `$Arguments[1]
        foreach (`$dir in `$outputs.Stages) { [void][IO.Directory]::CreateDirectory(`$dir); [IO.File]::WriteAllText((Join-Path `$dir 'app.exe'), 'stub') }
        foreach (`$file in `$outputs.Files) { [void][IO.Directory]::CreateDirectory((Split-Path `$file -Parent)); [IO.File]::WriteAllText(`$file, 'stub') }
    }
    if (`$global:RvgHarnessState.Overrides.ContainsKey(`$name)) {
        `$ov = `$global:RvgHarnessState.Overrides[`$name]
        `$c = [int]`$ov.Code
        `$na = [bool]`$ov.NotApplicable
        `$v = if (`$ov.Verdict) { [string]`$ov.Verdict } else { "`${name}: `$(if (`$na) { 'NOT APPLICABLE' } else { Get-VerdictWord `$c }) (stub)" }
        return [pscustomobject]@{ Name = `$name; Code = `$c; Verdict = `$v; NotApplicable = `$na }
    }
    `$detail = if (`$name -eq 'Run-AllTests') { 'site-quality covered' } else { 'stub' }
    return [pscustomobject]@{ Name = `$name; Code = 0; Verdict = "`${name}: PASS (`$detail)"; NotApplicable = `$false }
}
"@
        [void](Write-FileDoText -Path (Join-Path $scratchLib 'Verdict.ps1') -Text $verdictStub -Replace)

        $storeStub = @"
function Invoke-StoreChannelCheck([string]`$RepoRoot, [string]`$Version) {
    return [pscustomobject]@{ Mode = 'ready'; Detail = 'stub'; Lines = @(); Evidence = @{} }
}
function Add-StoreChannelEvidence([string]`$Path, [string]`$Tag, `$Evidence) { }
"@
        [void](Write-FileDoText -Path (Join-Path $scratchLib 'StoreChannel.ps1') -Text $storeStub -Replace)

        $ledgerStub = @"
function Invoke-ReleaseLedgerBuild { param(`$RepoRoot, `$Package, `$Flavor, `$Kind, `$Version, `$Artifact) }
function Invoke-ReleaseLedgerPublish { param(`$RepoRoot, `$Key, `$Version, `$State, `$Ref, `$Url) }
"@
        [void](Write-FileDoText -Path (Join-Path $scratchLib 'ReleaseLedgerHook.ps1') -Text $ledgerStub -Replace)

        $iss = [System.Management.Automation.Runspaces.InitialSessionState]::CreateDefault()
        $rs = [runspacefactory]::CreateRunspace($iss)
        $rs.Open()
        $initPs = [PowerShell]::Create()
        $initPs.Runspace = $rs
        [void]$initPs.AddScript(@'
function Write-Warning { param($Message) }
function git {
    $argsList = @($args)
    $i = 0
    if ($argsList.Count -ge 2 -and $argsList[0] -eq '-C') { $i = 2 }
    $cmd = if ($i -lt $argsList.Count) { [string]$argsList[$i] } else { '' }
    $rest = if ($i + 1 -lt $argsList.Count) { @($argsList[($i + 1)..($argsList.Count - 1)]) } else { @() }
    $global:LASTEXITCODE = 0
    switch ($cmd) {
        'rev-parse' {
            if ($rest -contains '--abbrev-ref') { return 'main' }
            if ($rest -contains '--verify') { return '0000000000000000000000000000000000000000' }
        }
        'status' { return $null }
        'ls-files' { if ($global:RvgHarnessState.NoFingerprint) { $global:LASTEXITCODE = 1; return $null }; return 'input.txt' }
        'tag' {
            if ($rest -contains '--list') { return $null }
            if ($rest -contains '-a') {
                $global:RvgHarnessState.TagCreated = $true
                $global:RvgHarnessState.GitOps.Add('git:tag')
                return $null
            }
        }
        'push' {
            $global:RvgHarnessState.TagPushed = $true
            $global:RvgHarnessState.GitOps.Add('git:push')
            return $null
        }
    }
    return $null
}
'@)
        [void]$initPs.Invoke()
        if ($initPs.HadErrors) {
            throw "harness init errors: $(($initPs.Streams.Error | ForEach-Object { $_.ToString() }) -join '; ')"
        }
        $initPs.Dispose()

        $scenarios = @(
            @{
                Name = 'pass-push'
                Args = @{ Version = $versionStub; Push = $true }
                Overrides = @{ ReleaseVisualGate = @{ Code = (Convert-StageExitToCheckCode 0); NotApplicable = $false } }
                ExpectedExit = 0
                VerdictPattern = '^Release-Preflight: PASS \(v26\.12\.25\.1500; 16 of 16 steps passed\)$'
                ExpectTag = $true; ExpectPush = $true; ExpectVisualStep = $true; CheckOrder = $true
            },
            @{
                Name = 'pass-dryrun'
                Args = @{ Version = $versionStub }
                Overrides = @{ ReleaseVisualGate = @{ Code = (Convert-StageExitToCheckCode 0); NotApplicable = $false } }
                ExpectedExit = 0
                VerdictPattern = '^Release-Preflight: PASS \(v26\.12\.25\.1500; 16 of 16 steps passed\)$'
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $true
            },
            @{
                Name = 'visual-fail'
                Args = @{ Version = $versionStub; Push = $true }
                Overrides = @{ ReleaseVisualGate = @{ Code = (Convert-StageExitToCheckCode 1); NotApplicable = $false } }
                ExpectedExit = 1
                VerdictPattern = '^Release-Preflight: FAIL \(.*failed: ReleaseVisualGate'
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $true
            },
            @{
                Name = 'visual-unverifiable'
                Args = @{ Version = $versionStub; Push = $true }
                Overrides = @{ ReleaseVisualGate = @{ Code = (Convert-StageExitToCheckCode 2); NotApplicable = $false } }
                ExpectedExit = 2
                VerdictPattern = '^Release-Preflight: COULD NOT VERIFY \(.*not verified: ReleaseVisualGate'
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $true
            },
            @{
                Name = 'visual-busy'
                Args = @{ Version = $versionStub; Push = $true }
                Overrides = @{ ReleaseVisualGate = @{ Code = (Convert-StageExitToCheckCode 3); NotApplicable = $false } }
                ExpectedExit = 2
                VerdictPattern = '^Release-Preflight: COULD NOT VERIFY \(.*not verified: ReleaseVisualGate'
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $true
            },
            @{
                Name = 'visual-timeout'
                Args = @{ Version = $versionStub; Push = $true }
                Overrides = @{ ReleaseVisualGate = @{ Code = (Convert-StageExitToCheckCode 124); NotApplicable = $false } }
                ExpectedExit = 2
                VerdictPattern = '^Release-Preflight: COULD NOT VERIFY \(.*not verified: ReleaseVisualGate'
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $true
            },
            @{
                Name = 'visual-not-applicable'
                Args = @{ Version = $versionStub; Push = $true }
                Overrides = @{ ReleaseVisualGate = @{ Code = 0; NotApplicable = $true; Verdict = 'ReleaseVisualGate: NOT APPLICABLE (stub)' } }
                ExpectedExit = 2
                VerdictPattern = '^Release-Preflight: COULD NOT VERIFY \(.*not applicable: ReleaseVisualGate'
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $true
            },
            @{
                Name = 'skip-local-check'
                Args = @{ Version = $versionStub; SkipLocalCheck = $true; Push = $true }
                Overrides = @{}
                ExpectedExit = 2
                VerdictPattern = '^Release-Preflight: COULD NOT VERIFY \(.*skipped:.*ReleaseVisualGate'
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $false
            },
            @{
                Name = 'skip-tests'
                Args = @{ Version = $versionStub; SkipTests = $true; Push = $true }
                Overrides = @{ ReleaseVisualGate = @{ Code = (Convert-StageExitToCheckCode 0); NotApplicable = $false } }
                ExpectedExit = 2
                VerdictPattern = '^Release-Preflight: COULD NOT VERIFY \(.*skipped: Run-AllTests'
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $true
            },
            @{
                Name = 'earlier-step-fail'
                Args = @{ Version = $versionStub; Push = $true }
                Overrides = @{ 'Build-SitePages' = @{ Code = 1; NotApplicable = $false } }
                ExpectedExit = 1
                VerdictPattern = '^Release-Preflight: FAIL \(.*failed: Build-SitePages.*not run:.*ReleaseVisualGate'
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $false; ForbidBuild = $true
                # A red cheap gate stops before the tests (FMSWIN-1616).
                ExpectSteps = @('Test-InputFreshness', 'Build-SitePages', 'Sync-IconGlyphs', 'Sync-ExchangeMark', 'Test-FeatureGates', 'Test-SiteQuality')
            },
            @{
                Name = 'build-fail'
                Args = @{ Version = $versionStub; Push = $true }
                Overrides = @{ 'Build-OfflineRelease' = @{ Code = 1; NotApplicable = $false } }
                ExpectedExit = 1
                VerdictPattern = '^Release-Preflight: FAIL \(.*failed: Build-OfflineRelease.*not run:.*ReleaseVisualGate'
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $false
            },
            @{
                Name = 'artifact-check-fail'
                Args = @{ Version = $versionStub; Push = $true }
                Overrides = @{ 'Test-RemoteConformanceAbsent' = @{ Code = 1; NotApplicable = $false } }
                ExpectedExit = 1
                VerdictPattern = '^Release-Preflight: FAIL \(.*failed: Test-RemoteConformanceAbsent.*not run:.*ReleaseVisualGate'
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $false
            },
            # --- receipt and resume (FMSWIN-1619): each KeepReceipt row continues the one before ---
            @{
                Name = 'receipt-dryrun-gate-fail'
                Args = @{ Version = $versionStub }
                Overrides = @{ 'Test-ViewerStartGate' = @{ Code = 1; NotApplicable = $false } }
                ExpectedExit = 1
                VerdictPattern = '^Release-Preflight: FAIL \(.*failed: Test-ViewerStartGate'
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $false
            },
            @{
                Name = 'receipt-failed-step-alone'
                Args = @{ Version = $versionStub }
                Overrides = @{}
                KeepReceipt = $true
                ExpectedExit = 0
                VerdictPattern = '^Release-Preflight: PASS \(.*16 of 16 steps passed'
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $true
                ExpectSteps = @('Test-InputFreshness', 'Test-ViewerStartGate', 'ReleaseVisualGate')
            },
            @{
                Name = 'receipt-push-reuses-candidate'
                Args = @{ Version = $versionStub; Push = $true }
                Overrides = @{}
                KeepReceipt = $true
                ExpectedExit = 0
                VerdictPattern = '^Release-Preflight: PASS \(.*16 of 16 steps passed; 14 reused from the receipt\)$'
                ExpectTag = $true; ExpectPush = $true; ExpectVisualStep = $false
                ExpectSteps = @('Test-InputFreshness')
            },
            @{
                Name = 'receipt-changed-input'
                Args = @{ Version = $versionStub }
                Overrides = @{}
                KeepReceipt = $true
                ChangeInput = $true
                ExpectedExit = 0
                VerdictPattern = '^Release-Preflight: PASS \(v26\.12\.25\.1500; 16 of 16 steps passed\)$'
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $true
                SiteAlone = 0; SiteSource = 'covered by Run-AllTests)'
            },
            # --- site evidence (FMSWIN-1627): anything short of a named covered suite runs the gate on its own ---
            @{
                Name = 'site-resume'
                Args = @{ Version = $versionStub }
                Overrides = @{}
                KeepReceipt = $true
                ExpectedExit = 0
                VerdictPattern = '^Release-Preflight: PASS '
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $false
                ExpectSteps = @('Test-InputFreshness')
                SiteAlone = 0; SiteSource = 'reused from the receipt)'
            },
            @{
                Name = 'site-not-covered'
                Args = @{ Version = $versionStub }
                Overrides = @{ 'Run-AllTests' = @{ Code = 0; Verdict = 'Run-AllTests: PASS (1 passed, skipped: site (not applicable))' } }
                ExpectedExit = 0
                VerdictPattern = '^Release-Preflight: PASS '
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $true
                SiteAlone = 1
            },
            @{
                Name = 'site-no-fingerprint'
                Args = @{ Version = $versionStub }
                Overrides = @{}
                NoFingerprint = $true
                ExpectedExit = 0
                VerdictPattern = '^Release-Preflight: PASS '
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $true
                SiteAlone = 1
            },
            @{
                Name = 'site-seeded-defect'
                Args = @{ Version = $versionStub; Push = $true }
                Overrides = @{ 'Run-AllTests' = @{ Code = 1 }; 'Test-SiteQuality' = @{ Code = 1 } }
                ExpectedExit = 1
                VerdictPattern = '^Release-Preflight: FAIL \(.*failed: Run-AllTests, Test-SiteQuality'
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $false; ForbidBuild = $true
                SiteAlone = 1
            },
            @{
                Name = 'site-seeded-defect-skip-tests'
                Args = @{ Version = $versionStub; SkipTests = $true; Push = $true }
                Overrides = @{ 'Test-SiteQuality' = @{ Code = 1 } }
                ExpectedExit = 1
                VerdictPattern = '^Release-Preflight: FAIL \(.*failed: Test-SiteQuality'
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $false; ForbidBuild = $true
                SiteAlone = 1
            },
            @{
                Name = 'site-unverifiable'
                Args = @{ Version = $versionStub; Push = $true }
                Overrides = @{ 'Run-AllTests' = @{ Code = 2 }; 'Test-SiteQuality' = @{ Code = 2 } }
                ExpectedExit = 2
                VerdictPattern = '^Release-Preflight: COULD NOT VERIFY \(.*not verified: Run-AllTests, Test-SiteQuality'
                ExpectTag = $false; ExpectPush = $false; ExpectVisualStep = $false; ForbidBuild = $true
                SiteAlone = 1
            }
        )

        foreach ($sc in $scenarios) {
            $env:FMS_REQUIRE_BINARY = $null
            $state = [pscustomobject]@{
                Lines      = [Collections.Generic.List[string]]::new()
                Steps      = [Collections.Generic.List[object]]::new()
                GitOps     = [Collections.Generic.List[string]]::new()
                Overrides  = $sc.Overrides
                TagCreated = $false
                TagPushed  = $false
                ExitCode   = $null
                NoFingerprint = [bool]$sc.NoFingerprint
            }
            $rs.SessionStateProxy.SetVariable('RvgHarnessState', $state)
            if (-not $sc.KeepReceipt) {
                foreach ($dir in 'dist', 'temp') {
                    $leftover = Join-Path $scratch $dir
                    if (Test-FileDoPath -Path $leftover) { Remove-FileDoItem -Path $leftover -Permanent }
                }
            }
            if ($sc.ChangeInput) { [void](Write-FileDoText -Path $inputStub -Text 'two' -Replace) }
            $ps = [PowerShell]::Create()
            $ps.Runspace = $rs
            try {
                [void]$ps.AddScript('param($p, $a) $global:LASTEXITCODE = 0; $script:rvgCaught = $null; try { & $p @a } catch { $script:rvgCaught = $_ }; if ($script:rvgCaught) { throw $script:rvgCaught }; $global:RvgHarnessState.ExitCode = $LASTEXITCODE').AddArgument($scratchRelease).AddArgument($sc.Args)
                [void]$ps.Invoke()
                if ($ps.HadErrors -and $ps.Streams.Error.Count -gt 0) {
                    $errText = @($ps.Streams.Error | ForEach-Object { $_.ToString() } | Where-Object { $_ }) -join '; '
                    $failures.Add("scenario '$($sc.Name)' threw PowerShell error: $errText")
                    continue
                }
            } finally {
                $ps.Dispose()
            }

            $verdictLine = [string](@($state.Lines | Where-Object { $_ -match '^Release-Preflight: (PASS|FAIL|COULD NOT VERIFY)' }) | Select-Object -Last 1)
            $stepNames = @($state.Steps | ForEach-Object { $_.Name })
            $visualStep = @($state.Steps | Where-Object { $_.Name -eq 'ReleaseVisualGate' }) | Select-Object -First 1

            if ($state.ExitCode -ne $sc.ExpectedExit) {
                $failures.Add("scenario '$($sc.Name)' exit expected $($sc.ExpectedExit), got $($state.ExitCode) (verdict: $verdictLine)")
            }
            if ($verdictLine -notmatch $sc.VerdictPattern) {
                $failures.Add("scenario '$($sc.Name)' verdict '$verdictLine' did not match '$($sc.VerdictPattern)'")
            }
            if ($state.TagCreated -ne $sc.ExpectTag -or $state.TagPushed -ne $sc.ExpectPush) {
                $failures.Add("scenario '$($sc.Name)' tag/push expected $($sc.ExpectTag)/$($sc.ExpectPush), got $($state.TagCreated)/$($state.TagPushed)")
            }
            if ($sc.ExpectVisualStep -and -not $visualStep) {
                $failures.Add("scenario '$($sc.Name)' did not invoke ReleaseVisualGate")
            }
            if (-not $sc.ExpectVisualStep -and $visualStep) {
                $failures.Add("scenario '$($sc.Name)' unexpectedly invoked ReleaseVisualGate")
            }
            if ($sc.ExpectSteps -and ($stepNames -join ',') -ne ($sc.ExpectSteps -join ',')) {
                $failures.Add("scenario '$($sc.Name)' ran '$($stepNames -join ',')', expected '$($sc.ExpectSteps -join ',')'")
            }
            $siteAlone = @($stepNames | Where-Object { $_ -eq 'Test-SiteQuality' }).Count
            if ($null -ne $sc.SiteAlone -and $siteAlone -ne $sc.SiteAlone) {
                $failures.Add("scenario '$($sc.Name)' ran the site gate on its own $siteAlone times, expected $($sc.SiteAlone)")
            }
            if ($sc.SiteSource -and -not @($state.Lines | Where-Object { $_ -match 'Test-SiteQuality: PASS \(covered by ' -and $_.Contains($sc.SiteSource) }).Count) {
                $failures.Add("scenario '$($sc.Name)' summary does not name the site source '$($sc.SiteSource)'")
            }
            if ($sc.ForbidBuild -and ($stepNames -contains 'Build-OfflineRelease')) {
                $failures.Add("scenario '$($sc.Name)' unexpectedly invoked Build-OfflineRelease after earlier failure")
            }
            if ($sc.CheckOrder -and $visualStep) {
                foreach ($reqArg in '-Run', '-Version', '-ProductDir', '-EvidenceDir') {
                    if ($visualStep.Args -notcontains $reqArg) {
                        $failures.Add("scenario '$($sc.Name)' ReleaseVisualGate missing argument $reqArg")
                    }
                }
                $ordered = @('Build-SitePages', 'Test-FeatureGates', 'Run-AllTests', 'Build-OfflineRelease', 'Test-ArtifactVersion', 'Test-ImageBackendArtifacts', 'Test-HtmlHostArtifacts', 'Test-RemoteConformanceAbsent', 'Test-ViewerStartGate', 'ReleaseVisualGate')
                $prevIdx = -1
                foreach ($name in $ordered) {
                    $idx = [Array]::IndexOf($stepNames, $name)
                    if ($idx -le $prevIdx) {
                        $failures.Add("scenario '$($sc.Name)' step order broken at $name (idx=$idx prev=$prevIdx; steps=$($stepNames -join ','))")
                        break
                    }
                    $prevIdx = $idx
                }
                $gitTagIdx = [Array]::IndexOf(@($state.GitOps), 'git:tag')
                $gitPushIdx = [Array]::IndexOf(@($state.GitOps), 'git:push')
                if ($gitTagIdx -lt 0 -or $gitPushIdx -le $gitTagIdx) {
                    $failures.Add("scenario '$($sc.Name)' git tag/push order invalid ($($state.GitOps -join ','))")
                }
            }
        }
    } finally {
        if ($rs) { $rs.Dispose() }
        $env:FMS_REQUIRE_BINARY = $prevRequireBinary
        if (Test-FileDoPath -Path $scratch) {
            Remove-FileDoItem -Path $scratch -Permanent -IgnoreErrors
        }
    }

    if ($failures.Count -gt 0) {
        Write-VisualVerdict 1 ($failures -join '; ')
    }
    Write-VisualVerdict 0 "$($scenarios.Count) release preflight scenarios, stage-exit/summary verdicts, and AST/runner checks passed; visual PASS is required and non-PASS/skipped/not-run paths block tag creation"
}

$evidenceFull = [IO.Path]::GetFullPath($EvidenceDir, $repoRoot)
$evidenceParent = Split-Path -Parent $evidenceFull
$statePath = Join-Path $evidenceParent 'release-visual-state.json'

if ($Collect) {
    if (-not (Test-FileDoPath -Path $statePath -PathType Leaf)) { Write-VisualVerdict 2 "no detached run is recorded in $statePath" }
    $state = Read-FileDoText -Path $statePath -MaxBytes '8MB' | ConvertFrom-Json
    $reason = @('-Reason', 'run-spec-queue release visual gate')
    # Embedded remote stage script: runs on the stage machine without FileDoCli.
    $poll = @"
`$clock = [Diagnostics.Stopwatch]::StartNew()
while (-not (Test-Path .\visual-checks.exit) -and `$clock.Elapsed.TotalSeconds -lt $WaitSeconds -and (Get-ScheduledTask -TaskName '$($state.work)' -ErrorAction SilentlyContinue).State -eq 'Running') { Start-Sleep -Seconds 10 }
if (Test-Path .\visual-checks.exit) { "VISUAL-GATE-DONE `$(Get-Content .\visual-checks.exit)" }
elseif ((Get-ScheduledTask -TaskName '$($state.work)' -ErrorAction SilentlyContinue).State -eq 'Running') {
    'VISUAL-GATE-RUNNING'
    Select-String -Path .\visual-checks.log -Pattern '^== |: (PASS|FAIL|COULD NOT VERIFY) \(|Passed!|Failed!|^Capture-UiWindow: (PASS|FAIL|COULD)' | Select-Object -Last 8 | ForEach-Object Line
}
else { 'VISUAL-GATE-DIED' }
"@
    $polled = Invoke-StageTool (@('run', '-Stage', $state.stage, '-Work', $state.work, '-Hold', '-Command', $poll, '-TimeoutSeconds', "$($WaitSeconds + 90)") + $reason)
    $polled.Lines | Write-Output
    $done = [string](@($polled.Lines | Where-Object { $_ -match '^VISUAL-GATE-DONE \d+' }) | Select-Object -Last 1)
    $died = @($polled.Lines | Where-Object { $_ -eq 'VISUAL-GATE-DIED' }).Count -gt 0
    if (-not $done -and -not $died) {
        Write-VisualVerdict 2 "still running or the stage did not answer (windows-stage exit $($polled.Code)); the lease of node:$($state.stage) stays held, call -Collect again"
    }
    $runnerExit = if ($done) { [int]($done -replace '^VISUAL-GATE-DONE ', '') } else { 2 }
    $leaf = Split-Path -Leaf $state.evidenceDir
    # Embedded remote stage script: runs on the stage machine without FileDoCli.
    $finish = @"
New-Item -ItemType Directory -Force -Path '.\$leaf' | Out-Null
if (Test-Path .\visual-checks.log) { Copy-Item .\visual-checks.log '.\$leaf\visual-checks.log' }
Unregister-ScheduledTask -TaskName '$($state.work)' -Confirm:`$false -ErrorAction SilentlyContinue
exit $runnerExit
"@
    $collected = Invoke-StageTool (@('run', '-Stage', $state.stage, '-Work', $state.work, '-Base', $repoRoot, '-Command', $finish, '-Pull', $leaf, '-Out', $evidenceParent, '-TimeoutSeconds', '120') + $reason)
    $released = Invoke-StageTool @('release', '-Stage', $state.stage)
    $released.Lines | Write-Output
    Remove-FileDoItem -Path $statePath -Permanent
    $log = Join-Path $state.evidenceDir 'visual-checks.log'
    $lines = if (Test-FileDoPath -Path $log -PathType Leaf) { @(Read-FileDoLines -Path $log -MaxBytes '16MB') } else { @($collected.Lines) }
    $exitCode = if ($runnerExit -eq 0) { $collected.Code } elseif ($runnerExit -eq 1) { 1 } else { 2 }
    Complete-VisualRun $state $exitCode $lines
}

$productFull = [IO.Path]::GetFullPath($ProductDir, $repoRoot)
if (-not (Test-FileDoPath -Path $StageScript -PathType Leaf)) { Write-VisualVerdict 2 "windows-stage.ps1 missing: $StageScript" }
if (-not (Test-FileDoPath -Path (Join-Path $productFull 'FastMediaSorter_LITE.exe') -PathType Leaf)) { Write-VisualVerdict 2 "release viewer missing from $productFull" }
$ledgerPath = "$evidenceFull.ledger.json"
if ((Test-FileDoPath -Path $evidenceFull) -and -not (Test-FileDoPath -Path $ledgerPath -PathType Leaf)) { Write-VisualVerdict 2 "evidence directory already exists without a resume ledger and is preserved: $evidenceFull" }
if (Test-FileDoPath -Path $statePath -PathType Leaf) { Write-VisualVerdict 2 "a detached run is still recorded in $statePath; collect it first" }
$stepList = @($Step -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$windowList = @($Window -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$entryList = @($Entry -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$badSteps = @($stepList | Where-Object { $_ -notin 'forms', 'layout', 'captures' })
if ($badSteps.Count) { Write-VisualVerdict 2 "-Step takes forms, layout, captures; got $($badSteps -join ', ')" }

$liteTests = Resolve-TestOutput @(
    'tests\Lite.Tests\bin\Release\net10.0-windows\Lite.Tests.dll',
    'tests\Lite.Tests\bin\Debug\net10.0-windows\Lite.Tests.dll'
)
$managerTests = Resolve-TestOutput @(
    'tests\Companion.Tests\bin\Release\net10.0-windows10.0.19041\Companion.Tests.dll',
    'tests\Companion.Tests\bin\Debug\net10.0-windows10.0.19041\Companion.Tests.dll'
)
$uiTests = Resolve-TestOutput @(
    'tests\Ui.Tests\bin\Debug\net10.0-windows10.0.19041\Ui.Tests.dll',
    'tests\Ui.Tests\bin\Release\net10.0-windows10.0.19041\Ui.Tests.dll'
)
foreach ($required in @($liteTests, $managerTests, $uiTests)) {
    if (-not $required -or -not (Test-FileDoPath -Path $required -PathType Leaf)) {
        Write-VisualVerdict 2 "required prebuilt UI test input is missing: $required"
    }
}
# A test output older than its sources proves nothing about them (FMSWIN-1617).
$stale = @(
    Get-KitPackageProblems $repoRoot
    Get-TestOutputProblems $repoRoot 'tests\Lite.Tests\Lite.Tests.vbproj' $liteTests
    Get-TestOutputProblems $repoRoot 'tests\Companion.Tests\Companion.Tests.vbproj' $managerTests
    Get-TestOutputProblems $repoRoot 'tests\Ui.Tests\Ui.Tests.vbproj' $uiTests
)
if ($stale.Count) { Write-VisualVerdict 2 "stale input, rebuild first: $($stale -join '; ')" }

$build = Get-VisualBuildHash -Directories @($productFull, (Split-Path -Parent $liteTests), (Split-Path -Parent $managerTests), (Split-Path -Parent $uiTests)) -Files @(Join-Path $repoRoot 'scripts\ui-standard-gallery.json')
$ledger = Read-VisualLedger $ledgerPath $build
# A package built without the exchange server has no exchange-server window to lay out or capture.
$excludeWindow = ''
if ((Read-FileDoText -Path (Join-Path $repoRoot '.github\workflows\release.yml') -MaxBytes '8MB') -match "(?m)^\s*INCLUDE_EXCHANGE\s*:\s*'?false'?") { $excludeWindow = 'exchange-server' }
$plan = Get-VisualPlan -Ledger $ledger -Step $stepList -Window $windowList -Entry $entryList -Exclude $excludeWindow
if ($plan.empty) {
    $missing = @(Get-VisualMissing $ledger -Exclude $excludeWindow)
    if ($missing.Count) { Write-VisualVerdict 2 "the selection has nothing left to run; not yet passed on this build: $($missing -join ', ')" }
    Write-VisualVerdict 0 "every unit already passed on this build; ledger $ledgerPath"
}
# Each attempt keeps its own evidence; the ledger stays beside the first one.
$attemptBase = $evidenceFull
for ($n = 2; Test-FileDoPath -Path $evidenceFull; $n++) { $evidenceFull = "$attemptBase-r$n" }

[void](New-FileDoDirectory -Path (Split-Path -Parent $evidenceFull))
$workName = "fms-release-visual-$Version-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
# The stage folder carries the name of -EvidenceDir, so the pulled evidence lands exactly there.
$workEvidence = Split-Path -Leaf $evidenceFull
if ($workEvidence -in @('assets', 'bin', 'publishing', 'scripts', 'src', 'temp', 'tests')) { Write-VisualVerdict 2 "evidence directory name collides with a pushed folder: $workEvidence" }
$localRunner = Join-Path (Split-Path -Parent $evidenceFull) 'Run-VisualChecks.ps1'
if (Test-FileDoPath -Path $localRunner) { Write-VisualVerdict 2 "stage runner already exists and is preserved: $localRunner" }

$stageRunner = @'
param([string]$ProductDir, [string]$EvidenceDir, [string]$Version, [string]$UiTestAssembly, [string]$LiteTestAssembly, [string]$CompanionTestAssembly, [string]$ExcludeWindow = '', [string]$PlanPath = '')
$ErrorActionPreference = 'Continue'
$env:DOTNET_CLI_UI_LANGUAGE = 'en'
$env:VSLANG = '1033'
$workRoot = (Get-Location).Path
# The runner is its own script on the stage: it sees only what it loads itself (scripts/lib is pushed).
. (Join-Path $workRoot 'scripts\lib\FileDoCli.ps1')
$ProductDir = [IO.Path]::GetFullPath($ProductDir, $workRoot)
$EvidenceDir = [IO.Path]::GetFullPath($EvidenceDir, $workRoot)
$UiTestAssembly = [IO.Path]::GetFullPath($UiTestAssembly, $workRoot)
$records = [Collections.Generic.List[object]]::new()
$failed = $false
$unverified = $false
function Invoke-Recorded([string]$Name, [string]$Command, [scriptblock]$Action, [switch]$RequireTestCount) {
    Write-Output "== $Name =="
    Write-Output "COMMAND: $Command"
    $output = @(& $Action 2>&1 | ForEach-Object { $line = "$_"; [Console]::WriteLine($line); $line })
    $exit = $LASTEXITCODE
    if ($null -eq $exit) { $exit = 0 }
    $detail = ($output -join "`n")
    $count = 0
    foreach ($match in [regex]::Matches($detail, '(?im)(?:Total tests:\s*|Total:\s*|Всего тестов:\s*)(\d+)')) { $count = [Math]::Max($count, [int]$match.Groups[1].Value) }
    $code = if ($exit -eq 0) { 0 } elseif ($exit -eq 1) { 1 } else { 2 }
    if ($RequireTestCount -and $count -lt 1 -and $code -eq 0) { $code = 2 }
    $verdict = switch ($code) { 0 { 'PASS' } 1 { 'FAIL' } default { 'COULD NOT VERIFY' } }
    $records.Add([pscustomobject]@{ name = $Name; command = $Command; exitCode = $exit; tests = $count; verdict = $verdict })
    Write-Output "$Name`: $verdict (exit $exit; tests $count)"
    if ($code -eq 1) { $script:failed = $true }
    if ($code -eq 2) { $script:unverified = $true }
}

New-FileDoDirectory -Path $EvidenceDir | Out-Null
# What this attempt runs; units that already passed on this build are not in it.
$plan = Read-FileDoText -Path ([IO.Path]::GetFullPath($PlanPath, $workRoot)) -MaxBytes '8MB' | ConvertFrom-Json
$liteDll = [IO.Path]::GetFullPath($LiteTestAssembly, $workRoot)
if (@($plan.forms) -contains 'forms/viewer') { Invoke-Recorded 'Viewer UI forms (Kind=UiForm)' 'dotnet vstest Lite.Tests.dll /TestCaseFilter:Kind=UiForm' {
    if (-not (Test-FileDoPath -Path $liteDll -PathType Leaf)) { [Console]::WriteLine('Lite.Tests.dll missing'); $global:LASTEXITCODE = 2; return }
    & dotnet vstest $liteDll '/TestCaseFilter:Kind=UiForm'
} -RequireTestCount }

$companionDll = [IO.Path]::GetFullPath($CompanionTestAssembly, $workRoot)
if (@($plan.forms) -contains 'forms/manager') { Invoke-Recorded 'Share Manager UI forms (Kind=UiForm)' 'dotnet vstest Companion.Tests.dll /TestCaseFilter:Kind=UiForm' {
    if (-not (Test-FileDoPath -Path $companionDll -PathType Leaf)) { [Console]::WriteLine('Companion.Tests.dll missing'); $global:LASTEXITCODE = 2; return }
    & dotnet vstest $companionDll '/TestCaseFilter:Kind=UiForm'
} -RequireTestCount }

$layoutFaults = Join-Path $EvidenceDir 'layout-faults.txt'
$layoutSummary = Join-Path $EvidenceDir 'layout-summary.jsonl'
$layoutBase = [ordered]@{
    pages = @(); dialogs = @(); languages = @('ru', 'ar'); scales = @(100, 175)
    # An empty theme list means light plus the probe's high-contrast block; naming any theme drops that block.
    # Dark is left out: no geometry or accessibility rule reads colour (scripts/Test-KitThemeKeys.ps1 holds the keys).
    sets = @(); states = @(); themes = @(); profile = 'compact'
    extended = $false; faultFile = $layoutFaults; summaryFile = $layoutSummary
}
$layoutWindows = @($plan.layoutWindows)
# Batch large windows across multiple testhost processes: STAGING2 (1.9 GB RAM) hits OutOfMemoryException
# around entry 26 of settings in a single process (FMSWIN-1163). Discovery via /ListTests keeps every
# entry covered automatically with zero hardcoded page or dialog lists.
$batchedWindows = @{ settings = 6 }
if ($layoutWindows.Count) { Invoke-Recorded 'Kit-window layout' 'Test-UiLayout probe; Kind=UiLayout, the planned kit windows and entries (settings batched per 6 entries), ru/ar, 100/175%, light and contrast' {
    # One testhost per window, and smaller entry batches for settings (FMSWIN-1117, FMSWIN-1163).
    # The fault and summary files are appended to, so the verdict below covers every process.
    $failedWindows = @()
    $missingWindows = @()
    $expectedEntries = [ordered]@{}
    $discoveredEntries = [ordered]@{}
    try {
        foreach ($window in $layoutWindows) {
                $listLines = @(& dotnet vstest $UiTestAssembly /ListTests "/TestCaseFilter:Kind=UiLayout&Window=$window" 2>&1 | ForEach-Object { "$_" })
                $listExit = $LASTEXITCODE
                $discovered = [Collections.Generic.List[string]]::new()
                $seenEntries = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
                $unparsedDiscovery = @()
                foreach ($line in $listLines) {
                    if ($line -match '^\s*Ui\.Tests\.LayoutWalk\.[^(\s]+\(entry:\s*"(?<entry>[^"]+)"\)\s*$') {
                        $entryName = $Matches.entry
                        if ($seenEntries.Add($entryName)) { $discovered.Add($entryName) }
                    }
                    elseif ($line -match 'Ui\.Tests\.LayoutWalk\.') {
                        $unparsedDiscovery += $line.Trim()
                    }
                }
                if ($listExit -ne 0 -or $unparsedDiscovery.Count -gt 0) {
                    [Console]::WriteLine("Layout discovery failed: $window (exit $listExit; unparsed $($unparsedDiscovery.Count))")
                    foreach ($bad in $unparsedDiscovery) { [Console]::WriteLine("  UNPARSED: $bad") }
                    $failedWindows += "$window (discovery)"
                    continue
                }
                if ($discovered.Count -lt 1) {
                    [Console]::WriteLine("Layout discovery found 0 entries for $window")
                    $missingWindows += $window
                    continue
                }
                $discoveredEntries[$window] = @($discovered)
                [void](Write-FileDoText -Path (Join-Path $EvidenceDir 'layout-entries.json') -Text (($discoveredEntries | ConvertTo-Json) + "`n") -Replace)
                $selected = [Collections.Generic.List[string]]::new()
                foreach ($name in $discovered) {
                    if (@($plan.passed) -ccontains "layout/$window/$name") { continue }
                    if (@($plan.entries).Count -and @($plan.entries) -cnotcontains $name) { continue }
                    $selected.Add($name)
                }
                if (-not $selected.Count) { continue }
                $discovered = $selected
                $batchSize = if ($batchedWindows.ContainsKey($window)) { [int]$batchedWindows[$window] } else { $discovered.Count }
                $expectedEntries[$window] = @($discovered)
                $totalBatches = [int][Math]::Ceiling($discovered.Count / [double]$batchSize)
                [Console]::WriteLine("Layout batches for $window`: $($discovered.Count) entries in $totalBatches batches (size $batchSize)")
                for ($bi = 0; $bi -lt $totalBatches; $bi++) {
                    $start = $bi * $batchSize
                    $take = [Math]::Min($batchSize, $discovered.Count - $start)
                    $chunk = @($discovered.GetRange($start, $take))
                    $batchPages = [string[]]@($chunk | Where-Object { -not $_.StartsWith('dialog:', [StringComparison]::Ordinal) })
                    $batchDialogs = [string[]]@($chunk | Where-Object { $_.StartsWith('dialog:', [StringComparison]::Ordinal) } | ForEach-Object { $_.Substring(7) })
                    $batchRequest = Join-Path $EvidenceDir "layout-request-$window-batch$($bi + 1).json"
                    $batchJson = [ordered]@{
                        pages = $batchPages; dialogs = $batchDialogs; languages = $layoutBase.languages; scales = $layoutBase.scales
                        sets = $layoutBase.sets; states = $layoutBase.states; themes = $layoutBase.themes; profile = $layoutBase.profile
                        extended = $layoutBase.extended; faultFile = $layoutFaults; summaryFile = $layoutSummary
                    } | ConvertTo-Json
                    [void](Write-FileDoText -Path $batchRequest -Text ($batchJson + "`n") -Replace)
                    $env:FMS_UI_PROBE_REQUEST = $batchRequest
                    [Console]::WriteLine("Layout batch: $window $($bi + 1)/$totalBatches ($($chunk -join ', '))")
                    & dotnet vstest $UiTestAssembly "/TestCaseFilter:Kind=UiLayout&Window=$window"
                    if ($LASTEXITCODE -ne 0) {
                        [Console]::WriteLine("Layout process failed: $window batch $($bi + 1)/$totalBatches (exit $LASTEXITCODE)")
                        $failedWindows += "$window batch $($bi + 1)/$totalBatches"
                        $faulty = @(if (Test-FileDoPath -Path $layoutSummary -PathType Leaf) { Read-FileDoLines -Path $layoutSummary -MaxBytes '16MB' | Where-Object { $_ -and $_.Trim() } | ForEach-Object { $_ | ConvertFrom-Json } | Where-Object { $_.window -ceq $window -and $chunk -ccontains $_.entry -and $_.faults -gt 0 } })
                        # A failure that names no entry proves none of the batch.
                        if (-not $faulty.Count) { [void](Add-FileDoText -Path (Join-Path $EvidenceDir 'layout-unproven.txt') -Text ((($chunk | ForEach-Object { "$window/$_" }) -join "`n") + "`n")) }
                    }
                }
        }
    }
    finally {
        # Non-FS Env: provider.
        Remove-Item Env:FMS_UI_PROBE_REQUEST -ErrorAction SilentlyContinue
    }
    $rows = @()
    if (Test-FileDoPath -Path $layoutSummary -PathType Leaf) { $rows = @(Read-FileDoLines -Path $layoutSummary -MaxBytes '16MB' | Where-Object { $_ -and $_.Trim() } | ForEach-Object { $_ | ConvertFrom-Json }) }
    $faults = @(if (Test-FileDoPath -Path $layoutFaults -PathType Leaf) { Read-FileDoLines -Path $layoutFaults -MaxBytes '16MB' | Where-Object { $_ } })
    $scenes = [int](($rows | Measure-Object -Property scenes -Sum).Sum)
    $missingWindows = @(@($missingWindows) + @($expectedEntries.Keys | Where-Object { $window = $_; -not @($plan.entries).Count -and [int](($rows | Where-Object { $_.window -ceq $window } | Measure-Object -Property scenes -Sum).Sum) -lt 1 }) | Select-Object -Unique)
    $missingEntries = @()
    foreach ($window in @($expectedEntries.Keys)) {
        foreach ($entry in $expectedEntries[$window]) {
            $entryRows = @($rows | Where-Object { $_.window -ceq $window -and $_.entry -ceq $entry })
            $entryScenes = [int](($entryRows | Measure-Object -Property scenes -Sum).Sum)
            $notApplicable = [int](($entryRows | Measure-Object -Property notApplicable -Sum).Sum)
            if ($entryRows.Count -lt 1 -or ($entryScenes -lt 1 -and ($batchedWindows.ContainsKey($window) -or $notApplicable -lt 1))) {
                $missingEntries += "$window/$entry"
            }
        }
    }
    if ($faults.Count -gt 0) { $faults | ForEach-Object { [Console]::WriteLine("LAYOUT FAULT: $_") }; $global:LASTEXITCODE = 1 }
    elseif ($failedWindows.Count -gt 0) { $global:LASTEXITCODE = 1 }
    elseif (-not $expectedEntries.Count -and @($plan.entries).Count) { [Console]::WriteLine("Layout evidence incomplete: no entry matches $(@($plan.entries) -join ', ')"); $global:LASTEXITCODE = 2 }
    elseif ($missingWindows.Count -gt 0 -or $missingEntries.Count -gt 0) {
        if ($missingWindows.Count -gt 0) { [Console]::WriteLine("Layout evidence incomplete: no scenes for $($missingWindows -join ', '); $scenes scenes") }
        if ($missingEntries.Count -gt 0) { [Console]::WriteLine("Layout evidence incomplete: missing entries $($missingEntries -join ', '); $scenes scenes") }
        $global:LASTEXITCODE = 2
    }
    else {
        $entryCounts = (@($expectedEntries.Keys) | ForEach-Object { "$($expectedEntries[$_].Count) $_ entries" }) -join ', '
        $suffix = if ($entryCounts) { "; $entryCounts" } else { '' }
        [Console]::WriteLine("Layout evidence: $($expectedEntries.Count) windows$suffix, $scenes scenes, 0 faults")
        $global:LASTEXITCODE = 0
    }
} }

$captureArgs = @{
    Manifest     = (Join-Path $workRoot 'scripts\ui-standard-gallery.json')
    NoBuild      = $true
    OwnProfile   = $true
    ProductDir   = $ProductDir
    TestAssembly = $UiTestAssembly
    OutDir       = $EvidenceDir
    # STAGING stands at 100 % only; the manifest's 175 % belongs to a multi-monitor lab run.
    Scale        = '100'
    # No release step reads the pictures: one launch per language direction and theme is enough.
    Pairs        = @('ru:light', 'ar:dark')
}
$excluded = @($ExcludeWindow | Where-Object { $_ })
if (@($plan.captureWindows).Count) {
    $manifestWindows = @((Read-FileDoText -Path $captureArgs.Manifest -MaxBytes '8MB' | ConvertFrom-Json).targets | ForEach-Object { [string]$_.window } | Select-Object -Unique)
    $excluded += @($manifestWindows | Where-Object { @($plan.captureWindows) -notcontains $_ })
}
if ($excluded.Count) { $captureArgs.ExcludeWindow = $excluded }
# The installer lays this helper beside the programs; without it the Share Manager offers no hosting page.
$serviceHelper = Join-Path $ProductDir 'install-share-service.ps1'
if (-not (Test-FileDoPath -Path $serviceHelper -PathType Leaf)) {
    $null = Copy-FileDoItem -Source (Join-Path $workRoot 'publishing\installer\install-share-service.ps1') -Destination $serviceHelper
}
# The network and hosting pages exist only with the server consent. The stage account may not have it, so the pushed
# copy carries the machine marker the installer writes; nothing in the account's own settings changes.
$serverMarker = Join-Path $ProductDir 'companion\server-features.enabled'
if (-not (Test-FileDoPath -Path $serverMarker -PathType Leaf)) { [void](Write-FileDoText -Path $serverMarker -Text '' -Replace) }
if ($plan.captures) { Invoke-Recorded 'Shown kit-window captures' 'scripts/Capture-UiWindow.ps1 -Manifest ui-standard-gallery.json' {
    & (Join-Path $workRoot 'scripts\Capture-UiWindow.ps1') @captureArgs
} }

$code = if ($script:failed) { 1 } elseif ($script:unverified) { 2 } else { 0 }
$summary = [ordered]@{
    schema = 1
    version = $Version
    stageWork = (Get-Location).Path
    scope = [ordered]@{
        uiForms = 'All Kind=UiForm tests from viewer net10 and Share Manager'
        layout = 'All kit windows; languages ru,ar; scales 100,175; themes light and contrast'
        captures = "Targets of scripts/ui-standard-gallery.json; shown live app; ru light and ar dark; 100 %; left out: $ExcludeWindow"
    }
    commands = @($records)
    exitCode = $code
}
[void](Write-FileDoText -Path (Join-Path $EvidenceDir 'summary.json') -Text (($summary | ConvertTo-Json -Depth 6) + "`n") -Replace)
if ($code -eq 0) { Write-Output 'ReleaseVisualChecks: PASS'; exit 0 }
elseif ($code -eq 1) { Write-Output 'ReleaseVisualChecks: FAIL'; exit 1 }
else { Write-Output 'ReleaseVisualChecks: COULD NOT VERIFY'; exit 2 }
'@
[void](Write-FileDoText -Path $localRunner -Text $stageRunner -Replace)

if (-not $Stage) {
    $pool = Invoke-StageTool @('check')
    $Stage = Select-FreeStage $pool.Lines
    if (-not $Stage) {
        Remove-FileDoItem -Path $localRunner -Permanent -IgnoreErrors
        Write-VisualVerdict 2 "no ready stage without a lease holder: $($pool.Lines -join ' ') (windows-stage exit $($pool.Code))"
    }
}
$stageCheck = Invoke-StageTool @('check', '-Stage', $Stage)
if ($stageCheck.Code -ne 0) {
    $detail = ($stageCheck.Lines -join ' ') + " (windows-stage exit $($stageCheck.Code))"
    Remove-FileDoItem -Path $localRunner -Permanent -IgnoreErrors
    Write-VisualVerdict (Convert-StageExitToCheckCode $stageCheck.Code) $detail
}
$stageLine = [string](@($stageCheck.Lines | Where-Object { $_ -match '^windows-stage: .+ screen \d+x\d+ at \d+%, session [1-9]' }) | Select-Object -Last 1)
if ($stageLine -notmatch 'screen (?<width>\d+)x(?<height>\d+) at (?<scale>\d+)%') {
    Remove-FileDoItem -Path $localRunner -Permanent -IgnoreErrors
    Write-VisualVerdict 2 "stage $Stage identity, dimensions or scale were not reported: $($stageCheck.Lines -join ' ')"
}
$display = [pscustomobject]@{ line = $stageLine; width = [int]$Matches.width; height = [int]$Matches.height; scale = [int]$Matches.scale }
$computer = if ($stageLine -match '^windows-stage: (?:\[[^\]]+\] )?(?<computer>\S+)') { $Matches.computer } else { 'unknown' }
if ($display.scale -ne 100) {
    Remove-FileDoItem -Path $localRunner -Permanent -IgnoreErrors
    Write-VisualVerdict 2 "stage scale must be 100% for the configured release gate: $stageLine"
}

$relativeProduct = [IO.Path]::GetRelativePath($repoRoot, $productFull).Replace('\', '/')
$relativeUiTests = [IO.Path]::GetRelativePath($repoRoot, $uiTests).Replace('\', '/')
$relativeLiteTests = [IO.Path]::GetRelativePath($repoRoot, $liteTests).Replace('\', '/')
$relativeManagerTests = [IO.Path]::GetRelativePath($repoRoot, $managerTests).Replace('\', '/')
$localPlan = Join-Path $evidenceParent 'visual-plan.json'
[void](Write-FileDoText -Path $localPlan -Text (($plan | ConvertTo-Json -Depth 5) + "`n") -Replace)
$relativePlan = [IO.Path]::GetRelativePath($repoRoot, $localPlan).Replace('\', '/')
$push = @(
    $relativePlan,
    $relativeProduct,
    # Only the output folder of each chosen test DLL: the other configurations are never run.
    [IO.Path]::GetDirectoryName($relativeLiteTests).Replace('\', '/'),
    [IO.Path]::GetDirectoryName($relativeManagerTests).Replace('\', '/'),
    [IO.Path]::GetDirectoryName($relativeUiTests).Replace('\', '/'),
    'scripts/lib',
    'scripts/Capture-UiWindow.ps1',
    'scripts/ui-standard-gallery.json',
    'assets/glyphs',
    'assets/exchange-mark',
    'help-map.json',
    'FastMediaSorter.sln',
    'publishing/installer/install-share-service.ps1',
    ([IO.Path]::GetRelativePath($repoRoot, $localRunner).Replace('\', '/'))
)
$runnerCall = "& .\$(([IO.Path]::GetRelativePath($repoRoot, $localRunner).Replace('\', '/'))) -ProductDir '.\$relativeProduct' -EvidenceDir '.\$workEvidence' -Version '$Version' -UiTestAssembly '.\$relativeUiTests' -LiteTestAssembly '.\$relativeLiteTests' -CompanionTestAssembly '.\$relativeManagerTests' -ExcludeWindow '$excludeWindow' -PlanPath '.\$relativePlan'"
$runArgs = @(
    'run', '-Stage', $Stage, '-Base', $repoRoot, '-Work', $workName,
    '-Push', ($push -join ','),
    '-Command', $runnerCall,
    '-Pull', $workEvidence,
    '-Out', $evidenceParent,
    '-TimeoutSeconds', '7200',
    '-Reason', 'run-spec-queue FMSWIN-1017 release visual gate'
)
$stageRuntime = Invoke-StageTool @('run', '-Stage', $Stage, '-Command', 'dotnet --list-sdks', '-TimeoutSeconds', '60', '-Reason', 'run-spec-queue FMSWIN-1017 inspect stage test runtime')
$hasNet10Sdk = $stageRuntime.Code -eq 0 -and @($stageRuntime.Lines | Where-Object { $_ -match '^\s*10\.\d+\.\d+' }).Count -gt 0
$stageSdk = if ($hasNet10Sdk) {
    [pscustomobject]@{ Code = 0; Lines = @($stageRuntime.Lines) + 'Microsoft.DotNet.SDK.10: present; setup skipped' }
} else {
    Invoke-StageTool @('setup', '-Stage', $Stage, '-Package', 'Microsoft.DotNet.SDK.10', '-Reason', 'run-spec-queue FMSWIN-1017 stage test runtime setup')
}
if ($stageSdk.Code -ne 0) {
    Remove-FileDoItem -Path $localRunner -Permanent -IgnoreErrors
    $setupSummaryJson = [ordered]@{
        schema = 1; version = $Version
        stage = [ordered]@{ id = "node:$Stage"; computer = $computer; width = $display.width; height = $display.height; scale = $display.scale }
        setupExitCode = $stageSdk.Code; setupVerdict = 'COULD NOT VERIFY'; setupOutput = @($stageSdk.Lines)
    } | ConvertTo-Json -Depth 6
    [void](Write-FileDoText -Path (Join-Path (Split-Path -Parent $evidenceFull) 'release-visual-summary.json') -Text ($setupSummaryJson + "`n") -Replace)
    Write-VisualVerdict 2 "stage runtime setup; windows-stage exit $($stageSdk.Code); evidence $evidenceFull"
}
# A program that listens for the first time from a new folder raises the Windows firewall prompt, which keeps the
# foreground, so no tooltip opens under it. A rule made beforehand for the pushed programs keeps the prompt away.
# Embedded remote stage script: runs on the stage machine without FileDoCli.
$firewallCommand = "Get-Process PickerHost -ErrorAction SilentlyContinue | Stop-Process -Force; " +
    "Remove-NetFirewallRule -DisplayName 'FMS visual gate' -ErrorAction SilentlyContinue; " +
    "foreach (`$p in 'companion\fms-share-worker.exe', 'FastMediaSorterCompanion.exe', 'FastMediaSorter_LITE.exe', 'FastMediaSorter_x86.exe') { " +
    "`$null = New-NetFirewallRule -DisplayName 'FMS visual gate' -Direction Inbound -Action Allow -Program (Join-Path (Get-Location).Path ('$($relativeProduct.Replace('/', '\'))\' + `$p)) -ErrorAction Stop }"
$stageFirewall = Invoke-StageTool @('run', '-Stage', $Stage, '-Work', $workName, '-Elevated', '-Command', $firewallCommand, '-TimeoutSeconds', '60', '-Reason', 'run-spec-queue FMSWIN-1017 stage firewall rules')
if ($stageFirewall.Code -ne 0) {
    Remove-FileDoItem -Path $localRunner -Permanent -IgnoreErrors
    Write-VisualVerdict 2 "stage firewall rules were not made; windows-stage exit $($stageFirewall.Code): $($stageFirewall.Lines -join ' ')"
}
$state = [pscustomobject]@{
    version = $Version; stage = $Stage; computer = $computer; width = $display.width; height = $display.height; scale = $display.scale
    work = $workName; evidenceDir = $evidenceFull; excludeWindow = $excludeWindow; sdkExit = $stageSdk.Code; sdkLines = @($stageSdk.Lines)
    ledgerPath = $ledgerPath; build = $build; partialCaptures = [bool]$windowList.Count
}
# Written before the run, so an attempt that dies still leaves an evidence directory that can be resumed.
$ledger.attempts = [int]$ledger.attempts + 1
Save-VisualLedger $ledgerPath $ledger

if ($Detach) {
    $localStarter = Join-Path $evidenceParent 'Start-VisualChecks.ps1'
    if (Test-FileDoPath -Path $localStarter -PathType Leaf) { Write-VisualVerdict 2 "stage starter already exists and is preserved: $localStarter" }
    # Embedded remote stage script: runs on the stage machine without FileDoCli.
    $starter = @"
param([switch]`$Child)
[Console]::OutputEncoding = [Text.UTF8Encoding]::new(`$false)
if (-not `$Child) {
    & (Get-Process -Id `$PID).Path -NoLogo -NoProfile -ExecutionPolicy Bypass -File `$PSCommandPath -Child *> .\visual-checks.log
    Set-Content -LiteralPath .\visual-checks.exit -Value `$LASTEXITCODE
    exit 0
}
$runnerCall
if (`$?) { exit 0 }
if (`$LASTEXITCODE) { exit `$LASTEXITCODE }
exit 1
"@
    [void](Write-FileDoText -Path $localStarter -Text $starter -Replace)
    $relativeStarter = [IO.Path]::GetRelativePath($repoRoot, $localStarter).Replace('\', '/')
    # Embedded remote stage script: runs on the stage machine without FileDoCli.
    $start = @"
Remove-Item .\visual-checks.exit, .\visual-checks.log -ErrorAction SilentlyContinue
`$root = (Get-Location).Path
`$action = New-ScheduledTaskAction -Execute 'conhost.exe' -Argument ('--headless "{0}" -NoProfile -ExecutionPolicy Bypass -File "{1}"' -f (Join-Path `$PSHOME 'pwsh.exe'), (Join-Path `$root '$relativeStarter')) -WorkingDirectory `$root
`$principal = New-ScheduledTaskPrincipal -UserId ([Security.Principal.WindowsIdentity]::GetCurrent().Name) -LogonType Interactive -RunLevel Limited
`$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Seconds 7200)
Register-ScheduledTask -TaskName '$workName' -Action `$action -Principal `$principal -Settings `$settings -Force -ErrorAction Stop | Out-Null
Start-ScheduledTask -TaskName '$workName' -ErrorAction Stop
'VISUAL-GATE-STARTED'
"@
    $started = Invoke-StageTool @('run', '-Stage', $Stage, '-Base', $repoRoot, '-Work', $workName, '-Hold', '-Push', (($push + $relativeStarter) -join ','), '-Command', $start, '-TimeoutSeconds', '300', '-Reason', 'run-spec-queue release visual gate')
    Remove-FileDoItem -Path $localRunner -Permanent -IgnoreErrors
    Remove-FileDoItem -Path $localStarter -Permanent -IgnoreErrors
    if ($started.Code -ne 0 -or @($started.Lines | Where-Object { $_ -eq 'VISUAL-GATE-STARTED' }).Count -eq 0) {
        $null = Invoke-StageTool @('release', '-Stage', $Stage)
        Write-VisualVerdict 2 "detached start failed; windows-stage exit $($started.Code): $($started.Lines -join ' ')"
    }
    [void](Write-FileDoText -Path $statePath -Text (($state | ConvertTo-Json -Depth 4) + "`n") -Replace)
    Write-VisualVerdict 2 "started on node:$Stage, not yet verified; collect with -Collect -EvidenceDir '$EvidenceDir'"
}

$stageRun = Invoke-StageTool $runArgs
Remove-FileDoItem -Path $localRunner -Permanent -IgnoreErrors
Complete-VisualRun $state $stageRun.Code $stageRun.Lines
