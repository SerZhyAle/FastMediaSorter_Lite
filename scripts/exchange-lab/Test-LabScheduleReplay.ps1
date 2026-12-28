<#
.SYNOPSIS
    Scenario F8-03 replay-idempotency and restart-ring runner for sealed remote schedule requests.

.DESCRIPTION
    Sends sealed DEVICE-EXCHANGE `schedule-request` envelopes as the lab agent (via `lib\schedule-box.mjs`
    over the FMS_Web agent-client modules, read-only with respect to the vault and trust store).

    Three modes:
      -SelfTest   Offline check (under 2 s): runs `schedule-box.mjs self-test` against real FMS_Web E2E
                  sealing/opening and an in-memory replay ring, then verifies CLI guards and run-folder
                  artifact round-trip without touching nodes, leases, or the network.
      ReplayLeg   Default mode (-Target, -OperationId, optional -RequestId, -MissingOperationId, -Node,
                  -Restart): creates a run folder, sends a delete with fixed/random requestId saving the
                  sealed envelope, replays it before restart (expects cached ok), deletes a missing
                  operation (expects refused/not-found), optionally restarts Share Manager on -Node, polls
                  `list`, and replays the identical saved envelope after restart (expects truthful
                  refused/not-found).
      -Send       Ad-hoc single send or replay (-ReplayEnvelope or -Target with -Verb/-PayloadJson, optional
                  -OperationId, -RequestId, -Form, -Times, -SaveEnvelope).

.NOTES
    Only the lab agent of the node map is used, never an owner's account. Check `meta.json`, `step-NN.json`,
    `verdict.json`, `summary.md`, and `findings.json` in the run folder after live runs.

    Exit codes (CHECK-VERDICT): 0 PASS; 1 FAIL; 2 COULD NOT VERIFY (missing node map, agent client,
    node.exe, -Node with -Restart, unreachable/ambiguous target, or unexpected error).
    Last line: `Test-LabScheduleReplay: <WORD> (..)`.
#>
[CmdletBinding(PositionalBinding = $false, DefaultParameterSetName = 'ReplayLeg')]
param(
    [Parameter(Mandatory, ParameterSetName = 'SelfTest')][switch]$SelfTest,

    [Parameter(Mandatory, ParameterSetName = 'Send')][switch]$Send,

    [Parameter(Mandatory, ParameterSetName = 'ReplayLeg')]
    [Parameter(ParameterSetName = 'Send')]
    [string]$Target = '',

    [Parameter(Mandatory, ParameterSetName = 'ReplayLeg')]
    [Parameter(ParameterSetName = 'Send')]
    [string]$OperationId = '',

    [Parameter(ParameterSetName = 'ReplayLeg')]
    [string]$MissingOperationId = '',

    [Parameter(ParameterSetName = 'ReplayLeg')]
    [string]$Node = '',

    [Parameter(ParameterSetName = 'ReplayLeg')]
    [switch]$Restart,

    [Parameter(ParameterSetName = 'Send')]
    [ValidateSet('places', 'list', 'save', 'delete', 'run', 'history')]
    [string]$Verb = 'list',

    [Parameter(ParameterSetName = 'Send')]
    [string]$PayloadJson = '',

    [Parameter(ParameterSetName = 'Send')]
    [ValidateSet('plain', 'moved', 'other-key', 'other-from')]
    [string]$Form = 'plain',

    [Parameter(ParameterSetName = 'Send')]
    [ValidateRange(1, 20)]
    [int]$Times = 1,

    [Parameter(ParameterSetName = 'Send')]
    [string]$SaveEnvelope = '',

    [Parameter(ParameterSetName = 'Send')]
    [string]$ReplayEnvelope = '',

    [string]$RequestId = '',
    [int]$WaitMs = 20000,
    [string]$LabRoot = '',
    [string]$AgentClient = '',
    [string]$RunFolder = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $repoRoot 'scripts\lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\Lab.ps1')
$me = 'Test-LabScheduleReplay'
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict $me 2 'the run itself failed' }

$scheduleBoxJs = Join-Path $PSScriptRoot 'lib\schedule-box.mjs'
if (-not (Test-FileDoPath -Path $scheduleBoxJs -PathType Leaf)) {
    Exit-Verdict $me 2 "schedule-box.mjs not found: $scheduleBoxJs"
}

function Resolve-ScheduleLabAgentTool($Map, [string]$OverrideClient = '') {
    $client = ''
    $node = ''
    if ($OverrideClient -and (Test-FileDoPath -Path $OverrideClient -PathType Leaf)) {
        $client = [IO.Path]::GetFullPath($OverrideClient)
    } elseif ($Map) {
        $fromMap = Get-LabAgentTool $Map $OverrideClient
        $client = [string]$fromMap.Client
        $node = [string]$fromMap.Node
    }
    if (-not $client) {
        $siblingClient = Join-Path (Split-Path (Split-Path $repoRoot -Parent) -Parent) 'WEB\FastMediaSorter_WEB\agent-client\cli.js'
        if (Test-FileDoPath -Path $siblingClient -PathType Leaf) { $client = [IO.Path]::GetFullPath($siblingClient) }
    }
    if (-not $node) {
        $cmd = Get-Command node -ErrorAction SilentlyContinue
        if ($cmd) { $node = $cmd.Source }
    }
    return @{ Client = $client; Node = $node }
}

function Write-ScheduleReplayVerdict {
    param(
        [Parameter(Mandatory)][string]$Folder,
        [Parameter(Mandatory)][string]$RunId,
        [Parameter(Mandatory)][int]$Code,
        [Parameter(Mandatory)][string]$SummaryText,
        [object[]]$Findings = @()
    )
    $word = Get-VerdictWord $Code
    [void](Write-LabRecord $Folder 'verdict.json' ([ordered]@{
        runId   = $RunId
        verdict = "CHECK-VERDICT: $word"
    }))
    $findingsJson = ConvertTo-Json -InputObject @($Findings) -Depth 12
    [void](Write-FileDoText -Path (Join-Path $Folder 'findings.json') -Text ($findingsJson + "`n") -Replace -Encoding 'utf-8')
    [void](Write-FileDoText -Path (Join-Path $Folder 'summary.md') -Text ($SummaryText.TrimEnd() + "`n") -Replace -Encoding 'utf-8')
}

function Invoke-ScheduleBoxSelfTest([string]$NodeExe, [string]$ClientDir) {
    # Native ProcessStartInfo: captures UTF-8 JSON stdout/stderr in memory with a 10 s timeout.
    $psi = [Diagnostics.ProcessStartInfo]::new($NodeExe)
    $psi.ArgumentList.Add($scheduleBoxJs)
    $psi.ArgumentList.Add('self-test')
    $psi.ArgumentList.Add($ClientDir)
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.StandardOutputEncoding = [Text.Encoding]::UTF8
    $psi.StandardErrorEncoding = [Text.Encoding]::UTF8
    $p = [Diagnostics.Process]::Start($psi)
    $outTask = $p.StandardOutput.ReadToEndAsync()
    $errTask = $p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit(10000)) {
        try { [void](Stop-FileDoProcess -ProcessId $p.Id -Tree -Force -Wait '3s') } catch { $p.Kill($true) }
        throw 'schedule-box.mjs self-test timed out'
    }
    return [pscustomobject]@{
        ExitCode = $p.ExitCode
        Stdout   = $outTask.Result.Trim()
        Stderr   = $errTask.Result.Trim()
    }
}

function Invoke-SelfChild([string[]]$ChildArgs) {
    # Native Get-Process/ProcessStartInfo: self-PID executable path and in-memory UTF-8 stdout/stderr capture.
    $pwsh = (Get-Process -Id $PID).Path
    $psi = [Diagnostics.ProcessStartInfo]::new($pwsh)
    $psi.ArgumentList.Add('-NoProfile')
    $psi.ArgumentList.Add('-File')
    $psi.ArgumentList.Add($PSCommandPath)
    foreach ($a in $ChildArgs) { $psi.ArgumentList.Add($a) }
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.StandardOutputEncoding = [Text.Encoding]::UTF8
    $psi.StandardErrorEncoding = [Text.Encoding]::UTF8
    $p = [Diagnostics.Process]::Start($psi)
    $outTask = $p.StandardOutput.ReadToEndAsync()
    $errTask = $p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit(10000)) {
        try { [void](Stop-FileDoProcess -ProcessId $p.Id -Tree -Force -Wait '3s') } catch { $p.Kill($true) }
        throw 'child guard check timed out'
    }
    return [pscustomobject]@{
        ExitCode = $p.ExitCode
        Stdout   = $outTask.Result.Trim()
        Stderr   = $errTask.Result.Trim()
    }
}

if ($SelfTest) {
    Write-Subject $me 'offline self-test (schedule-box.mjs wire/ring + script guards)'
    $tool = Resolve-ScheduleLabAgentTool $null $AgentClient
    if (-not $tool.Node -or -not $tool.Client) {
        Exit-Verdict $me 2 'the FMS_Web agent client or Node.js was not found'
    }
    $clientDir = Split-Path $tool.Client -Parent
    $nodeRes = Invoke-ScheduleBoxSelfTest $tool.Node $clientDir
    if ($nodeRes.ExitCode -ne 0) {
        if ($nodeRes.Stdout) { Write-Host "  $($nodeRes.Stdout)" }
        if ($nodeRes.Stderr) { Write-Host "  $($nodeRes.Stderr)" }
        Exit-Verdict $me 1 'schedule-box.mjs self-test failed'
    }
    $data = $nodeRes.Stdout | ConvertFrom-Json
    if (-not $data.ok -or [int]$data.checks -ne 5 -or $data.fixedRequestId -ne 'lab-fixed-req-001' -or
        -not $data.preRestartCached -or -not $data.missingOpRefused -or
        -not $data.postRestartRingEmpty -or -not $data.movedRejected) {
        Exit-Verdict $me 1 "unexpected self-test output: $($nodeRes.Stdout)"
    }

    $tempDir = Join-Path ([IO.Path]::GetTempPath()) ("fms-sched-replay-selftest-" + [guid]::NewGuid().ToString('N'))
    $emptyLab = Join-Path $tempDir 'empty-lab'
    $sampleRun = Join-Path $tempDir 'sample-run'
    New-FileDoDirectory -Path @($emptyLab, $sampleRun) | Out-Null
    try {
        # Guard 1: -Restart without -Node exits 2 (COULD NOT VERIFY).
        $g1 = Invoke-SelfChild @('-Target', 'STAGING', '-OperationId', 'op-1', '-Restart', '-LabRoot', $emptyLab)
        if ($g1.ExitCode -ne 2 -or $g1.Stdout -notmatch 'Test-LabScheduleReplay: COULD NOT VERIFY') {
            Exit-Verdict $me 1 "guard 1 failed (exit $($g1.ExitCode)): $($g1.Stdout)"
        }

        # Guard 2: missing nodes.json exits 2 (COULD NOT VERIFY).
        $g2 = Invoke-SelfChild @('-Target', 'STAGING', '-OperationId', 'op-1', '-LabRoot', $emptyLab)
        if ($g2.ExitCode -ne 2 -or $g2.Stdout -notmatch 'Test-LabScheduleReplay: COULD NOT VERIFY') {
            Exit-Verdict $me 1 "guard 2 failed (exit $($g2.ExitCode)): $($g2.Stdout)"
        }

        # Guard 3: run-folder artifact round-trip.
        [void](Write-LabRecord $sampleRun 'meta.json' ([ordered]@{ runId = 'sample-run'; scenario = 'F8-03' }))
        [void](Write-LabRecord $sampleRun 'step-01.json' ([ordered]@{ step = 1; verdict = 'PASS' }))
        Write-ScheduleReplayVerdict -Folder $sampleRun -RunId 'sample-run' -Code 0 -SummaryText '# sample' -Findings @()
        foreach ($f in 'meta.json', 'step-01.json', 'verdict.json', 'summary.md', 'findings.json') {
            if (-not (Test-FileDoPath -Path (Join-Path $sampleRun $f) -PathType Leaf)) {
                Exit-Verdict $me 1 "guard 3 missing artifact: $f"
            }
        }
        $vObj = (Read-LabJson (Join-Path $sampleRun 'verdict.json')).Data
        if ($vObj.verdict -ne 'CHECK-VERDICT: PASS') {
            Exit-Verdict $me 1 "guard 3 bad verdict.json: $($vObj.verdict)"
        }
        $fRaw = (Read-FileDoText -Path (Join-Path $sampleRun 'findings.json') -Encoding 'utf-8').Trim()
        if ($fRaw -ne '[]') {
            Exit-Verdict $me 1 "guard 3 bad findings.json: $fRaw"
        }
    } finally {
        Remove-FileDoItem -Path $tempDir -Permanent -IgnoreErrors
    }

    Write-Host "  wire=$($data.checks) (fixedRequestId=$($data.fixedRequestId), preRestartCached=$($data.preRestartCached), missingOpRefused=$($data.missingOpRefused), postRestartRingEmpty=$($data.postRestartRingEmpty), movedRejected=$($data.movedRejected)), guards=3"
    Exit-Verdict $me 0 "offline self-test passed ($($data.checks) wire checks, 3 script guards)"
}

if ($PSCmdlet.ParameterSetName -eq 'ReplayLeg' -and $Restart -and -not $Node) {
    Exit-Verdict $me 2 '-Restart needs -Node'
}

$lab = Resolve-LabRoot $LabRoot
Write-Subject $me "$(if ($PSCmdlet.ParameterSetName -eq 'Send') { 'Send' } else { "ReplayLeg $Target" }) ($lab)"
$map = Get-LabNodeMap $lab
if (-not $map) { Exit-Verdict $me 2 "no node map in $lab" }
$tool = Resolve-ScheduleLabAgentTool $map $AgentClient
if (-not $tool.Client -or -not $tool.Node) { Exit-Verdict $me 2 'the FMS_Web agent client or Node.js was not found' }
$vault = Get-LabAgentHome $lab $map
$clientDir = Split-Path $tool.Client -Parent
$boxTool = @{ Node = $tool.Node; Client = $scheduleBoxJs }

function Resolve-TargetDeviceId([string]$NameOrId, [string]$RecordRun) {
    $list = Invoke-LabAgentCall -Tool $tool -VaultHome $vault -CliArgs @('targets') -Run $RecordRun -Record '00-targets.json'
    if (-not $list.data -or -not $list.data.targets) { return $null }
    $matches = @($list.data.targets | Where-Object { $_.deviceId -eq $NameOrId -or $_.deviceName -eq $NameOrId })
    if ($matches.Count -ne 1) { return @{ Count = $matches.Count; Device = $null } }
    return @{ Count = 1; Device = $matches[0] }
}

if ($PSCmdlet.ParameterSetName -eq 'Send') {
    $ask = [ordered]@{
        waitMs = $WaitMs
        times  = $Times
        form   = $Form
    }
    if ($ReplayEnvelope) {
        if (-not (Test-FileDoPath -Path $ReplayEnvelope -PathType Leaf)) { Exit-Verdict $me 2 "replay envelope not found: $ReplayEnvelope" }
        $ask.replay = [IO.Path]::GetFullPath($ReplayEnvelope)
    } else {
        if (-not $Target) { Exit-Verdict $me 2 '-Send requires -Target unless -ReplayEnvelope is set' }
        $resolved = Resolve-TargetDeviceId $Target $RunFolder
        if ($null -eq $resolved -or $resolved.Count -ne 1) {
            $cnt = if ($null -eq $resolved) { 0 } else { $resolved.Count }
            Exit-Verdict $me 2 "$cnt devices matching '$Target' answer the lab agent"
        }
        $ask.target = [string]$resolved.Device.deviceId
        if ($PayloadJson) {
            $ask.payload = ($PayloadJson | ConvertFrom-Json -Depth 16)
        } else {
            $payloadObj = [ordered]@{ v = 1; verb = $Verb }
            if ($OperationId) { $payloadObj.operationId = $OperationId }
            $ask.payload = $payloadObj
        }
        if ($RequestId) { $ask.requestId = $RequestId }
    }
    if ($SaveEnvelope) { $ask.save = [IO.Path]::GetFullPath($SaveEnvelope) }

    $askJson = $ask | ConvertTo-Json -Compress -Depth 16
    $res = Invoke-LabAgentCall -Tool $boxTool -VaultHome $vault -CliArgs @($clientDir, $askJson) `
        -TimeoutMs ($WaitMs + 20000) -Run $RunFolder -Record $(if ($RunFolder) { 'send.json' } else { '' })
    if (-not $res.data) { Exit-Verdict $me 2 "schedule-box.mjs returned no JSON (exit $($res.ExitCode))" }
    Write-Host ($res.data | ConvertTo-Json -Compress -Depth 16)
    if ($res.ExitCode -ne 0 -or -not $res.data.ok) {
        $reason = if ($res.data.reason) { $res.data.reason } else { "exit $($res.ExitCode)" }
        Exit-Verdict $me 2 "send did not complete: $reason"
    }
    Exit-Verdict $me 0 "sent requestId=$($res.data.requestId), answers=$(@($res.data.answers).Count)"
}

# --- ReplayLeg (F8-03 step 4 and restart failure leg) ---
$run = if ($RunFolder) { $RunFolder } else { New-LabRunFolder $lab 'F8-03' }
if (-not (Test-FileDoPath -Path $run -PathType Container)) { New-FileDoDirectory -Path $run | Out-Null }
$runId = Split-Path -Leaf $run

$resolvedTarget = Resolve-TargetDeviceId $Target $run
if ($null -eq $resolvedTarget -or $resolvedTarget.Count -ne 1) {
    $cnt = if ($null -eq $resolvedTarget) { 0 } else { $resolvedTarget.Count }
    Exit-Verdict $me 2 "$cnt devices matching '$Target' answer the lab agent"
}
$targetId = [string]$resolvedTarget.Device.deviceId
$targetName = [string]$resolvedTarget.Device.deviceName
$missingOp = if ($MissingOperationId) { $MissingOperationId } else { "missing-$(([guid]::NewGuid()).ToString('N'))" }
$envelopePath = Join-Path $run 'sealed-envelope.json'

$meta = [ordered]@{
    runId          = $runId
    scenario       = 'F8-03'
    leg            = 'replay-idempotency and restart-ring leg'
    targetDeviceId = $targetId
    targetName     = $targetName
    node           = $Node
    restart        = [bool]$Restart
    operationId    = $OperationId
    missingOpId    = $missingOp
    requestId      = $RequestId
    startedAt      = (Get-Date).ToString('s')
}
[void](Write-LabRecord $run 'meta.json' $meta)

function Invoke-BoxStep([string]$RecordName, [hashtable]$Ask) {
    $Ask.waitMs = $WaitMs
    $json = $Ask | ConvertTo-Json -Compress -Depth 12
    $r = Invoke-LabAgentCall -Tool $boxTool -VaultHome $vault -CliArgs @($clientDir, $json) `
        -TimeoutMs ($WaitMs + 20000) -Run $run -Record $RecordName
    return $r.data
}

function Get-SingleOpenedAnswer($Result) {
    if (-not $Result -or -not $Result.ok) { return $null }
    $arr = @($Result.answers)
    if ($arr.Count -ne 1) { return $null }
    if (-not $arr[0].opened) { return $null }
    return $arr[0]
}

$failed = [Collections.Generic.List[string]]::new()
$findings = [Collections.Generic.List[object]]::new()
$summaryLines = [Collections.Generic.List[string]]::new()
$summaryLines.Add("# F8-03 replay-idempotency and restart-ring leg")
$summaryLines.Add("")
$summaryLines.Add("Target: $targetName ($targetId); operationId: $OperationId; restart: $([bool]$Restart).")
$summaryLines.Add("")

# Step 1: initial delete with caller-chosen or generated requestId, saving sealed envelope.
$ask1 = @{
    target  = $targetId
    payload = @{ v = 1; verb = 'delete'; operationId = $OperationId }
    save    = $envelopePath
}
if ($RequestId) { $ask1.requestId = $RequestId }
$res1 = Invoke-BoxStep 'raw-01-delete.json' $ask1
if (-not $res1 -or -not $res1.ok) {
    $reason = if ($res1 -and $res1.reason) { $res1.reason } else { 'no-response' }
    Write-ScheduleReplayVerdict -Folder $run -RunId $runId -Code 2 -SummaryText ("Could not send step 1: $reason")
    Exit-Verdict $me 2 "step 1 did not complete: $reason"
}
$usedRequestId = [string]$res1.requestId
$ans1 = Get-SingleOpenedAnswer $res1
$ok1 = ($null -ne $ans1 -and $ans1.payload.outcome -eq 'ok')
[void](Write-LabRecord $run 'step-01.json' ([ordered]@{
    step      = 1
    do        = 'First sealed schedule-request delete'
    requestId = $usedRequestId
    answers   = @($res1.answers).Count
    ms        = if ($ans1) { $ans1.ms } else { $null }
    outcome   = if ($ans1) { $ans1.payload.outcome } else { $null }
    verdict   = if ($ok1) { 'PASS' } else { 'FAIL' }
}))
if (-not $ok1) {
    $failed.Add('step-01')
    $findings.Add([ordered]@{ step = 1; detail = "expected 1 opened ok answer, got $(ConvertTo-Json -InputObject @($res1.answers) -Compress -Depth 6)" })
}
$summaryLines.Add("1. Initial delete (requestId $usedRequestId): $(if ($ok1) { 'PASS' } else { 'FAIL' }).")

# Step 2: immediate pre-restart replay of identical saved envelope.
$res2 = Invoke-BoxStep 'raw-02-replay-pre.json' @{ replay = $envelopePath }
$ans2 = Get-SingleOpenedAnswer $res2
$ok2 = ($null -ne $ans2 -and $ans2.payload.outcome -eq 'ok' -and [string]$ans2.requestId -eq $usedRequestId)
[void](Write-LabRecord $run 'step-02.json' ([ordered]@{
    step      = 2
    do        = 'Pre-restart replay of identical sealed envelope'
    requestId = $usedRequestId
    answers   = @($res2.answers).Count
    ms        = if ($ans2) { $ans2.ms } else { $null }
    outcome   = if ($ans2) { $ans2.payload.outcome } else { $null }
    verdict   = if ($ok2) { 'PASS' } else { 'FAIL' }
}))
if (-not $ok2) {
    $failed.Add('step-02')
    $findings.Add([ordered]@{ step = 2; detail = "expected cached ok answer for $usedRequestId, got $(ConvertTo-Json -InputObject @($res2.answers) -Compress -Depth 6)" })
}
$summaryLines.Add("2. Pre-restart replay (requestId $usedRequestId): $(if ($ok2) { 'PASS' } else { 'FAIL' }).")

# Step 3: delete a missing operation with fresh requestId.
$res3 = Invoke-BoxStep 'raw-03-missing.json' @{
    target  = $targetId
    payload = @{ v = 1; verb = 'delete'; operationId = $missingOp }
}
$ans3 = Get-SingleOpenedAnswer $res3
$ok3 = ($null -ne $ans3 -and $ans3.payload.outcome -eq 'refused' -and $ans3.payload.reason -eq 'not-found')
[void](Write-LabRecord $run 'step-03.json' ([ordered]@{
    step        = 3
    do          = 'Delete missing operation with fresh requestId'
    requestId   = if ($res3) { $res3.requestId } else { $null }
    operationId = $missingOp
    answers     = @($res3.answers).Count
    ms          = if ($ans3) { $ans3.ms } else { $null }
    outcome     = if ($ans3) { $ans3.payload.outcome } else { $null }
    reason      = if ($ans3) { $ans3.payload.reason } else { $null }
    verdict     = if ($ok3) { 'PASS' } else { 'FAIL' }
}))
if (-not $ok3) {
    $failed.Add('step-03')
    $findings.Add([ordered]@{ step = 3; detail = "expected refused/not-found for missing op, got $(ConvertTo-Json -InputObject @($res3.answers) -Compress -Depth 6)" })
}
$summaryLines.Add("3. Missing-operation delete ($missingOp): $(if ($ok3) { 'PASS' } else { 'FAIL' }).")

if ($Restart) {
    $winNodeScript = Join-Path $PSScriptRoot 'Invoke-LabWindowsNode.ps1'
    $runCmd = { param($line) & pwsh -NoProfile -File $winNodeScript -Node $Node -Action Command -Line $line -LabRoot $lab 2>&1 | Out-String }
    $quitOut = & $runCmd 'quit'
    if ($LASTEXITCODE -ne 0) {
        Write-Host $quitOut
        Write-ScheduleReplayVerdict -Folder $run -RunId $runId -Code 2 -SummaryText "Share Manager on $Node did not close."
        Exit-Verdict $me 2 "the Share Manager on $Node did not close"
    }
    $startOut = & $runCmd 'setup listen on --yes'
    if ($LASTEXITCODE -ne 0) {
        Write-Host $startOut
        Write-ScheduleReplayVerdict -Folder $run -RunId $runId -Code 2 -SummaryText "Share Manager on $Node did not start again."
        Exit-Verdict $me 2 "the Share Manager on $Node did not start again"
    }

    $back = $null
    foreach ($try in 1..12) {
        $poll = Invoke-BoxStep ("raw-04-list-$try.json") @{
            target  = $targetId
            payload = @{ v = 1; verb = 'list' }
        }
        $pollAns = Get-SingleOpenedAnswer $poll
        if ($null -ne $pollAns -and $pollAns.payload.outcome -eq 'ok') {
            $back = $pollAns
            break
        }
    }
    $ok4 = ($null -ne $back)
    [void](Write-LabRecord $run 'step-04.json' ([ordered]@{
        step    = 4
        do      = 'Restart Share Manager and verify schedule list responds'
        node    = $Node
        ms      = if ($back) { $back.ms } else { $null }
        verdict = if ($ok4) { 'PASS' } else { 'FAIL' }
    }))
    if (-not $ok4) {
        $summaryLines.Add("4. Restart recovery on ${Node}: COULD NOT VERIFY (list did not answer).")
        Write-ScheduleReplayVerdict -Folder $run -RunId $runId -Code 2 -SummaryText ($summaryLines -join "`n")
        Exit-Verdict $me 2 "$targetName did not come back after the restart"
    }
    $summaryLines.Add("4. Restart recovery on $Node (list ok): PASS.")

    # Step 5: post-restart replay of exact saved envelope (ring emptied -> truthful not-found).
    $res5 = Invoke-BoxStep 'raw-05-replay-post.json' @{ replay = $envelopePath }
    $ans5 = Get-SingleOpenedAnswer $res5
    $ok5 = ($null -ne $ans5 -and $ans5.payload.outcome -eq 'refused' -and $ans5.payload.reason -eq 'not-found' -and [string]$ans5.requestId -eq $usedRequestId)
    [void](Write-LabRecord $run 'step-05.json' ([ordered]@{
        step      = 5
        do        = 'Post-restart replay of identical sealed envelope'
        requestId = $usedRequestId
        answers   = @($res5.answers).Count
        ms        = if ($ans5) { $ans5.ms } else { $null }
        outcome   = if ($ans5) { $ans5.payload.outcome } else { $null }
        reason    = if ($ans5) { $ans5.payload.reason } else { $null }
        verdict   = if ($ok5) { 'PASS' } else { 'FAIL' }
    }))
    if (-not $ok5) {
        $failed.Add('step-05')
        $findings.Add([ordered]@{ step = 5; detail = "expected post-restart refused/not-found for $usedRequestId, got $(ConvertTo-Json -InputObject @($res5.answers) -Compress -Depth 6)" })
    }
    $summaryLines.Add("5. Post-restart replay (requestId $usedRequestId): $(if ($ok5) { 'PASS' } else { 'FAIL' }).")
}

$code = if ($failed.Count -eq 0) { 0 } else { 1 }
$summaryLines.Add("")
$summaryLines.Add("Run folder: $run")
Write-ScheduleReplayVerdict -Folder $run -RunId $runId -Code $code -SummaryText ($summaryLines -join "`n") -Findings $findings.ToArray()
if ($code -ne 0) {
    Exit-Verdict $me 1 "failed step(s): $($failed -join ', '); run folder: $run"
}
Exit-Verdict $me 0 "$targetName$(if ($Restart) { ', across a restart' }); run folder: $run"
