<#
.SYNOPSIS
    Scenario F7-11 on a live target: a doubled, late, early, moved or wrongly sealed request never runs.

.DESCRIPTION
    Sends hand-made REMOTE-CONTROL requests to one device of the lab account as the lab agent (lib\crafted-box.mjs, over
    the modules of the FMS_Web agent client) and looks at what they did. The command is `device volume-set` with a delta:
    a request that ran twice, or ran at all when it must not, moves the volume and cannot hide behind a right answer.

        twice       the same envelope posted twice: it runs once and is answered twice with the same answer (R6)
        restart     -Restart: the target is closed and started, the same envelope again: the same answer, nothing runs (R6)
        past        issuedAt older than its window (R7): expired
        future      issuedAt more than 300 s ahead (R7): expired
        moved       posted under another requestId than it was sealed for (R8): dropped, no answer
        other-key   sealed with a key the target does not trust, under the agent's id (R8): dropped, no answer
        other-from  another device id written in the box than the one that sends it (R8): dropped, no answer
        fresh       the lab agent's honest request still runs after all of these

    The volume is read before the first request and put back at the end.

.NOTES
    Only the lab agent of the node map is used, never an owner's account. The agent needs a grant of the class `safe`
    without a question on the target (Invoke-LabWindowsNode.ps1 -Action Grant). Every answer is kept in the run folder.

    Exit codes (CHECK-VERDICT): 0 every case as the contract says; 1 a request ran that must not, or an answer differs;
    2 could not verify - no node map, no agent, the target is offline or does not let the agent set its volume.
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(Mandatory)][string]$Target,   # the device's name in the lab account
    [string]$Node = '',                      # its id in the node map; needed with -Restart
    [switch]$Restart,
    [string]$LabRoot = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\Lab.ps1')
$me = 'Test-LabReplay'
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict $me 2 'the run itself failed' }

$lab = Resolve-LabRoot $LabRoot
Write-Subject $me "$Target ($lab)"
$map = Get-LabNodeMap $lab
if (-not $map) { Exit-Verdict $me 2 "no node map in $lab" }
if ($Restart -and -not $Node) { Exit-Verdict $me 2 '-Restart needs -Node' }
$tool = Get-LabAgentTool $map
if (-not $tool.Client -or -not $tool.Node) { Exit-Verdict $me 2 'the FMS_Web agent client or Node.js was not found' }
$vault = Get-LabAgentHome $lab $map
$run = New-LabRunFolder $lab 'F7-11-replay'
$crafted = @{ Node = $tool.Node; Client = (Join-Path $PSScriptRoot 'lib\crafted-box.mjs') }
$clientDir = Split-Path $tool.Client -Parent

$list = Invoke-LabAgentCall -Tool $tool -VaultHome $vault -CliArgs @('targets') -Run $run -Record '00-targets.json'
$found = @($list.data.targets | Where-Object { $_.deviceName -eq $Target })
if ($found.Count -ne 1) { Exit-Verdict $me 2 "$($found.Count) devices named '$Target' answer the lab agent" }
$id = $found[0].deviceId

$script:n = 0
function Send([string]$What, [hashtable]$Ask, [int]$WaitMs = 8000) {
    $script:n++
    $Ask.target = $id; $Ask.waitMs = $WaitMs
    $r = Invoke-LabAgentCall -Tool $crafted -VaultHome $vault -CliArgs @($clientDir, ($Ask | ConvertTo-Json -Compress -Depth 6)) `
        -TimeoutMs ($WaitMs + 20000) -Run $run -Record ('{0:00}-{1}.json' -f $script:n, $What)
    return $r.data
}
function Get-Volume([string]$What) {
    $d = Send $What @{ verb = 'device volume-get' }
    if (-not $d -or -not $d.ok -or @($d.answers).Count -lt 1 -or $d.answers[0].status -ne 'done') { return $null }
    return [int]$d.answers[0].data.level
}
function Get-Words($Answer) {
    if ($Answer.clearReason) { return "answered in clear: $($Answer.clearReason)" }
    if ($Answer.notOpened) { return "answer not opened: $($Answer.notOpened)" }
    return "$($Answer.status)/$($Answer.reason) exit $($Answer.exit)"
}

$before = Get-Volume 'volume-before'
if ($null -eq $before -or $before -lt 0) { Exit-Verdict $me 2 "$Target did not tell the lab agent its volume" }
$step = if ($before -ge 50) { -5 } else { 5 }
$script:now = $before
$script:bad = @()
# One case: what was answered, and whether the volume moved by exactly $Moves steps.
function Confirm-Case([string]$Name, $Sent, [bool]$AnswerGood, [int]$Moves) {
    $level = Get-Volume "volume-after-$Name"
    if ($null -eq $level) { Exit-Verdict $me 2 "$Target stopped answering after the case $Name" }
    $want = $script:now + $Moves * $step
    $good = $AnswerGood -and $level -eq $want
    $words = if (@($Sent.answers).Count) { @($Sent.answers | ForEach-Object { Get-Words $_ }) -join ' | ' } else { 'no answer' }
    Write-Host ('  {0}  {1,-10}  {2}; volume {3}, expected {4}' -f $(if ($good) { 'ok ' } else { 'BAD' }), $Name, $words, $level, $want)
    if (-not $good) { $script:bad += $Name }
    $script:now = $level
}
function Test-Refused($Sent, [string]$Reason) {
    $all = @($Sent.answers)
    return $all.Count -ge 1 -and @($all | Where-Object { $_.status -ne 'refused' -or $_.reason -ne $Reason }).Count -eq 0
}

$change = @{ verb = 'device volume-set'; args = @{ delta = $step } }
$kept = Join-Path $run 'sealed-envelope.json'
try {
    $first = Send 'twice' ($change + @{ times = 2; ttlSeconds = 600; save = $kept })
    $pair = @($first.answers)
    $same = { param($a) $a | Select-Object status, exit, reason, data | ConvertTo-Json -Compress -Depth 8 }
    Confirm-Case 'twice' $first ($pair.Count -eq 2 -and $pair[0].status -eq 'done' -and (& $same $pair[0]) -eq (& $same $pair[1])) 1

    if ($Restart) {
        $tells = { param($line) pwsh -NoProfile -File (Join-Path $PSScriptRoot 'Invoke-LabWindowsNode.ps1') -Node $Node -Action Command -Line $line -LabRoot $lab 2>&1 | Out-String }
        $said = & $tells 'quit'
        if ($LASTEXITCODE -ne 0) { Write-Host $said; Exit-Verdict $me 2 "the Share Manager on $Node did not close" }
        # `setup listen on` starts a program that is not running and opens no window.
        $said = & $tells 'setup listen on --yes'
        if ($LASTEXITCODE -ne 0) { Write-Host $said; Exit-Verdict $me 2 "the Share Manager on $Node did not start again" }
        $back = $null
        foreach ($try in 1..12) { $back = Get-Volume "volume-after-start-$try"; if ($null -ne $back) { break } }
        if ($null -eq $back) { Exit-Verdict $me 2 "$Target did not come back after the restart" }
        $script:now = $back
        $again = Send 'restart' @{ replay = $kept }
        Confirm-Case 'restart' $again (@($again.answers).Count -eq 1 -and (& $same $again.answers[0]) -eq (& $same $pair[0])) 0
    }

    $sent = Send 'past' ($change + @{ ttlSeconds = 10; shiftSeconds = -330 })
    Confirm-Case 'past' $sent (Test-Refused $sent 'expired') 0
    $sent = Send 'future' ($change + @{ ttlSeconds = 120; shiftSeconds = 330 })
    Confirm-Case 'future' $sent (Test-Refused $sent 'expired') 0
    foreach ($form in 'moved', 'other-key', 'other-from') {
        $sent = Send $form ($change + @{ form = $form }) 5000
        Confirm-Case $form $sent ($sent.ok -and @($sent.answers).Count -eq 0) 0
    }
    $sent = Send 'fresh' $change
    Confirm-Case 'fresh' $sent (@($sent.answers).Count -eq 1 -and $sent.answers[0].status -eq 'done') 1
} finally {
    [void](Send 'volume-restore' @{ verb = 'device volume-set'; args = @{ level = $before } })
    Write-Host "  volume put back to $(Get-Volume 'volume-at-the-end') (was $before); run folder: $run"
}
if ($script:bad.Count) { Exit-Verdict $me 1 "not as the contract says: $($script:bad -join ', ')" }
Exit-Verdict $me 0 "$Target$(if ($Restart) { ', across a restart' })"
