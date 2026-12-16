<#
.SYNOPSIS
    The first look at the lab through the exchange server alone (FMSWIN-0724 S8): the agent client asks the
    lab account which devices are there, then asks each one what it can do and how it is (REMOTE-CONTROL
    section 2.10 device status), and names every node of the node map that did not answer.

.DESCRIPTION
    Read-only: it sends only status questions (`status`, `device status`), never an action. It runs the
    FMS_Web agent client (`agent-client/cli.js`) with LOCALAPPDATA pointed at <lab>\<agent.vaultHome>, so the
    lab's agent identity never mixes with any other on this machine. Each answer is written to the run folder
    <lab>\runs\<stamp>-smoke\ the moment it arrives.

    -Enroll joins the agent to the lab account named by agent.account in the node map (login from the map,
    password from its secret file, passed on stdin) when it is not joined yet. Without it a lab that is not
    joined is COULD NOT VERIFY.

    -Nodes limits which nodes of the map must be online, for a lab that is only partly set up (the emulators
    before the real devices). Every device in the account is still asked; the verdict line names the expected
    target nodes that were left out, so a PASS of a part never reads as a PASS of the whole lab.

    Only nodes marked with role `target` that run at least one External control target program in programs.json
    (window.target = true) are expected in the exchange target list. A FastMediaSorter watch has no External
    control, so watch nodes without an active External control target stay out of the expected target list and
    are observed through adb instead (and checked via adb when named in -Nodes).

    -SelfTest runs offline fixture checks of target selection and adb-observation parsing (no network, no
    real devices, no writes to the private lab folder).

.NOTES
    Exit codes (CHECK-VERDICT): 0 every expected target node (or every node named in -Nodes, including
    explicitly requested adb-observed nodes) answered; 1 a device answered with a failure or refused a status
    question (or a -SelfTest assertion failed); 2 could not verify - no node map, no agent client or Node.js,
    not joined, the server did not answer, a node of -Nodes is not in the map, an expected target node was
    not online in the target list, or an explicitly requested adb-observed node was not reachable via adb.
#>
[CmdletBinding()]
param(
    [string]$LabRoot = '',
    [string]$AgentClient = '',
    [switch]$Enroll,
    [string[]]$Nodes = @(),
    [int]$TimeoutMs = 20000,
    [switch]$SelfTest
)

$ErrorActionPreference = 'Stop'
$watch = [Diagnostics.Stopwatch]::StartNew()
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\Lab.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'Invoke-LabSmoke' 2 'the smoke run itself failed' }

if ($SelfTest) {
    Write-Subject 'Invoke-LabSmoke' 'offline fixture self-test for expected target selection and adb observation'
    $fails = [Collections.Generic.List[string]]::new()
    function Assert-Set([string]$Label, [string[]]$Actual, [string[]]$Expected) {
        $a = (@($Actual | Where-Object { $_ } | Sort-Object) -join ',')
        $e = (@($Expected | Where-Object { $_ } | Sort-Object) -join ',')
        if ($a -ne $e) { $fails.Add("${Label}: expected=[$e] actual=[$a]") }
    }

    $progIndex = Get-LabProgramsIndex
    $examplePath = Join-Path $PSScriptRoot 'nodes.example.json'
    $exampleProblems = Test-LabJsonSchema $examplePath 'nodes.schema.json'
    if ($exampleProblems.Count) { $fails.Add("fixture1-schema: $($exampleProblems -join '; ')") }
    $exampleMap = (Read-LabJson $examplePath).Data

    # Fixture 1: nodes.example.json default selection keeps watch and avd-watch out of expected targets.
    $sel1 = Resolve-LabSmokeSelection -Map $exampleMap -ProgramById $progIndex
    Assert-Set 'fixture1-expectedTargets' @($sel1.expectedTargets | ForEach-Object id) @('W25', 'SZAMEDIA', 'phone', 'avd-phone')
    Assert-Set 'fixture1-adbObserved' @($sel1.adbObserved | ForEach-Object id) @('watch', 'avd-watch')
    Assert-Set 'fixture1-leftOut' @($sel1.leftOutTargets) @()

    # Fixture 2: a node still carrying role target with only fms-a-watch (no External control) stays out of expectedTargets.
    $fix2 = [pscustomobject]@{
        nodes = @(
            [pscustomobject]@{ id = 'SZAMEDIA'; kind = 'windows-pc'; roles = @('client', 'target'); outer = @('ssh'); programs = @('fms-win-share-manager') },
            [pscustomobject]@{ id = 'phone'; kind = 'android-phone'; roles = @('novice-device', 'target'); outer = @('adb'); programs = @('fms-a-phone') },
            [pscustomobject]@{ id = 'watch'; kind = 'wear-os'; roles = @('novice-device', 'consumer', 'target'); outer = @('adb'); adbSerial = '127.0.0.1:5555'; programs = @('fms-a-watch') },
            [pscustomobject]@{ id = 'avd-watch'; kind = 'wear-emulator'; roles = @('consumer', 'target'); outer = @('adb'); avd = 'Wear_API_35'; programs = @('fms-a-watch') }
        )
    }
    $sel2 = Resolve-LabSmokeSelection -Map $fix2 -ProgramById $progIndex
    Assert-Set 'fixture2-expectedTargets' @($sel2.expectedTargets | ForEach-Object id) @('SZAMEDIA', 'phone')
    Assert-Set 'fixture2-adbObserved' @($sel2.adbObserved | ForEach-Object id) @('watch', 'avd-watch')

    # Fixture 3: -Nodes SZAMEDIA,phone,watch keeps watch in adbObserved and out of expectedTargets and leftOutTargets.
    $sel3 = Resolve-LabSmokeSelection -Map $exampleMap -ProgramById $progIndex -Nodes @('SZAMEDIA,phone,watch')
    Assert-Set 'fixture3-expectedTargets' @($sel3.expectedTargets | ForEach-Object id) @('SZAMEDIA', 'phone')
    Assert-Set 'fixture3-adbObserved' @($sel3.adbObserved | ForEach-Object id) @('watch')
    Assert-Set 'fixture3-leftOut' @($sel3.leftOutTargets) @('W25', 'avd-phone')
    Assert-Set 'fixture3-unknown' @($sel3.unknownNodes) @()

    # Fixture 4: a watch node explicitly marked target with streams-mob-watch (window.target = true) is included in expectedTargets.
    $fix4 = [pscustomobject]@{
        nodes = @(
            [pscustomobject]@{ id = 'phone'; kind = 'android-phone'; roles = @('target'); outer = @('adb'); programs = @('fms-a-phone') },
            [pscustomobject]@{ id = 'watch-streams'; kind = 'wear-os'; roles = @('consumer', 'target'); outer = @('adb'); programs = @('fms-a-watch', 'streams-mob-watch') }
        )
    }
    $sel4 = Resolve-LabSmokeSelection -Map $fix4 -ProgramById $progIndex
    Assert-Set 'fixture4-expectedTargets' @($sel4.expectedTargets | ForEach-Object id) @('phone', 'watch-streams')
    Assert-Set 'fixture4-adbObserved' @($sel4.adbObserved | ForEach-Object id) @()

    # Fixture 5: adb devices parsing and sanitized status mapping for adb-observed nodes.
    $adbLines = @(
        'List of devices attached',
        'R5CY9070WNB	device',
        '192.0.2.10:37001	device',
        '192.0.2.11:37002	offline',
        ''
    )
    $adbMap = ConvertFrom-LabAdbDevices $adbLines
    $adbNodes = @(
        [pscustomobject]@{ id = 'w-on'; kind = 'wear-os'; adbSerial = '192.0.2.10:37001' },
        [pscustomobject]@{ id = 'w-off'; kind = 'wear-os'; adbSerial = '192.0.2.11:37002' },
        [pscustomobject]@{ id = 'w-miss'; kind = 'wear-os'; adbSerial = '192.0.2.12:37003' },
        [pscustomobject]@{ id = 'w-ph'; kind = 'wear-os'; adbSerial = '<adb serial or address:port>' }
    )
    $adbStatuses = Get-LabAdbObservedStatus -Nodes $adbNodes -AdbMap $adbMap
    $byId = @{}
    foreach ($s in $adbStatuses) { $byId[$s.id] = $s.state }
    if ($byId['w-on'] -ne 'online') { $fails.Add("fixture5-on: expected=online actual=$($byId['w-on'])") }
    if ($byId['w-off'] -ne 'adb-offline') { $fails.Add("fixture5-off: expected=adb-offline actual=$($byId['w-off'])") }
    if ($byId['w-miss'] -ne 'not-attached') { $fails.Add("fixture5-miss: expected=not-attached actual=$($byId['w-miss'])") }
    if ($byId['w-ph'] -ne 'unconfigured') { $fails.Add("fixture5-ph: expected=unconfigured actual=$($byId['w-ph'])") }
    $adbMissing = Get-LabAdbObservedStatus -Nodes @($adbNodes[0]) -AdbMap $null
    if ($adbMissing[0].state -ne 'adb-missing') { $fails.Add("fixture5-missing-adb: expected=adb-missing actual=$($adbMissing[0].state)") }

    # Fixture 6: -Nodes watch alone (zero expected exchange targets, watch observed via adb) and -Nodes MARK (nonTargetRequested).
    $sel6a = Resolve-LabSmokeSelection -Map $exampleMap -ProgramById $progIndex -Nodes @('watch')
    Assert-Set 'fixture6a-expectedTargets' @($sel6a.expectedTargets | ForEach-Object id) @()
    Assert-Set 'fixture6a-adbObserved' @($sel6a.adbObserved | ForEach-Object id) @('watch')
    Assert-Set 'fixture6a-nonTargetRequested' @($sel6a.nonTargetRequested) @()
    $sel6b = Resolve-LabSmokeSelection -Map $exampleMap -ProgramById $progIndex -Nodes @('MARK')
    Assert-Set 'fixture6b-expectedTargets' @($sel6b.expectedTargets | ForEach-Object id) @()
    Assert-Set 'fixture6b-adbObserved' @($sel6b.adbObserved | ForEach-Object id) @()
    Assert-Set 'fixture6b-nonTargetRequested' @($sel6b.nonTargetRequested) @('MARK')

    $ms = [int]$watch.Elapsed.TotalMilliseconds
    if ($fails.Count) {
        $fails | ForEach-Object { Write-Host "  FAIL  $_" }
        Exit-Verdict 'Invoke-LabSmoke' 1 "self-test: $($fails.Count) assertion(s) failed; $ms ms"
    }
    Exit-Verdict 'Invoke-LabSmoke' 0 "self-test: 6/6 fixtures passed (watch excluded from expected targets, observed via adb); $ms ms"
}

$lab = Resolve-LabRoot $LabRoot
Write-Subject 'Invoke-LabSmoke' "the lab account seen through the exchange server ($lab)"
$map = Get-LabNodeMap $lab
if (-not $map) { Exit-Verdict 'Invoke-LabSmoke' 2 "no node map: copy scripts/exchange-lab/nodes.example.json to $lab\nodes.json and fill it (BOOTSTRAP.md)" }
$schemaProblems = Test-LabJsonSchema $map._path 'nodes.schema.json'
if ($schemaProblems.Count) { $schemaProblems | ForEach-Object { Write-Host "  node map: $_" }; Exit-Verdict 'Invoke-LabSmoke' 2 'the node map does not match nodes.schema.json' }

# Which nodes must be online in the exchange target list vs observed through adb.
$selection = Resolve-LabSmokeSelection -Map $map -Nodes $Nodes
if ($selection.unknownNodes.Count) { Exit-Verdict 'Invoke-LabSmoke' 2 "not in the node map: $($selection.unknownNodes -join ', ')" }
$expected = @($selection.expectedTargets)
$leftOut = @($selection.leftOutTargets)
$adbObservedNodes = @($selection.adbObserved)
$nonTargetRequested = @($selection.nonTargetRequested)
if ($nonTargetRequested.Count) {
    Write-Host "  note: requested non-target node(s) without adb observation skipped from target check: $($nonTargetRequested -join ', ')"
}

$tool = Get-LabAgentTool $map $AgentClient
if (-not $tool.Client) { Exit-Verdict 'Invoke-LabSmoke' 2 "no agent client: set agent.client in the node map to the FMS_Web agent-client/cli.js" }
if (-not $tool.Node) { Exit-Verdict 'Invoke-LabSmoke' 2 'no Node.js: install it or set agent.node in the node map' }
$vaultHome = Get-LabAgentHome $lab $map

$run = New-LabRunFolder $lab 'smoke'
Write-Host "  run folder: $run"

function Invoke-Agent([string[]]$CliArgs, [string]$StdIn = $null, [string]$Record = '') {
    Invoke-LabAgentCall -Tool $tool -VaultHome $vaultHome -CliArgs $CliArgs -StdIn $StdIn -Run $run -Record $Record -TimeoutMs $TimeoutMs
}

# 1. joined?
$st = Invoke-Agent @('status') -Record '01-status.json'
if ($st.exit -ne 0 -or -not $st.data -or -not $st.data.enrolled) {
    if (-not $Enroll) { Exit-Verdict 'Invoke-LabSmoke' 2 'the lab agent is not joined to the lab account: run again with -Enroll once the lab account exists (BOOTSTRAP.md)' }
    $acc = $map.accounts | Where-Object id -eq $map.agent.account | Select-Object -First 1
    if (-not $acc) { Exit-Verdict 'Invoke-LabSmoke' 2 "agent.account '$($map.agent.account)' is not in the node map's accounts" }
    $srv = $map.servers | Where-Object id -eq $acc.server | Select-Object -First 1
    if (-not $srv -or $srv.host -match '<' -or $acc.login -match '<') { Exit-Verdict 'Invoke-LabSmoke' 2 "the server or login of account $($acc.id) is still a placeholder in the node map" }
    $secret = Read-LabSecret $lab $acc.secretFile
    $name = if ($map.agent.deviceName) { $map.agent.deviceName } else { 'lab agent' }
    $en = Invoke-Agent @('enroll', '--host', $srv.host, '--fp', $srv.fp, '--login', $acc.login, '--stdin-secret', '--name', $name) -StdIn $secret -Record '01-enroll.json'
    $secret = $null
    if ($en.exit -ne 0) { Exit-Verdict 'Invoke-LabSmoke' 2 "joining the lab account failed (exit $($en.exit)): $(if ($en.data) { $en.data.reason } else { $en.stderr })" }
    $st = Invoke-Agent @('status') -Record '01-status-after-enroll.json'
}
Write-Host "  joined as '$($st.data.deviceName)' ($($st.data.accountKind))"

# 2. targets
$tg = Invoke-Agent @('targets') -Record '02-targets.json'
if ($tg.exit -ne 0 -or -not $tg.data -or -not $tg.data.ok) { Exit-Verdict 'Invoke-LabSmoke' 2 "the server did not give the target list (exit $($tg.exit)): $(if ($tg.data) { $tg.data.reason } else { $tg.stderr })" }
$targets = @($tg.data.targets)
Write-Host "  $($targets.Count) devices in the lab account"

# 3. each target: what it can do, how it is
$failures = [Collections.Generic.List[string]]::new()
$answered = [Collections.Generic.List[object]]::new()
$i = 0
foreach ($t in $targets) {
    $i++
    $tag = '{0:D2}' -f $i
    $line = "  {0,-28} {1,-14} {2,-8}" -f $t.deviceName, $t.program, $t.presence
    $cm = Invoke-Agent @('commands', $t.deviceId) -Record "03-$tag-commands.json"
    $verbs = @()
    if ($cm.data -and $cm.data.commands) { $verbs = @($cm.data.commands | ForEach-Object { if ($_ -is [string]) { $_ } elseif ($_.verb) { $_.verb } else { $_.name } }) }
    $results = @()
    foreach ($v in @('status', 'device status')) {
        if ($verbs.Count -and $v -notin $verbs) { $results += "$v -"; continue }
        $r = Invoke-Agent @('run', $t.deviceId, $v, '--timeout', "$TimeoutMs") -Record ("03-$tag-" + ($v -replace ' ', '-') + '.json')
        $word = if ($r.data -and $r.data.status) { $r.data.status } else { "exit $($r.exit)" }
        $results += "$v $word"
        if ($r.exit -ne 0 -and $t.presence -eq 'online') { $failures.Add("$($t.deviceName): $v -> $word$(if ($r.data.reason) { " ($($r.data.reason))" })") }
    }
    if (-not ($results -match ' (ok|done|answered)$') -and $cm.exit -ne 0 -and $t.presence -eq 'online') { $failures.Add("$($t.deviceName): commands -> exit $($cm.exit)") }
    $answered.Add([pscustomobject]@{ name = $t.deviceName; program = $t.program; presence = $t.presence; verbs = $verbs.Count; results = $results })
    Write-Host ($line + '  ' + ($results -join ', '))
}

# 4. which expected target nodes of the map were not seen
function Test-NameMatch([string]$Name, [string[]]$Patterns) {
    foreach ($p in $Patterns) { if ($p -and $Name -like $p) { return $true } }
    return $false
}
$unseen = [Collections.Generic.List[string]]::new()
foreach ($n in $expected) {
    $patterns = if ($n.deviceNames) { @($n.deviceNames) } else { @($n.id, "$($n.id)*") }
    $hit = @($targets | Where-Object { (Test-NameMatch $_.deviceName $patterns) -and $_.presence -eq 'online' })
    if (-not $hit.Count) { $unseen.Add($n.id) }
}

# 5. observe non-target adb nodes (e.g., FastMediaSorter watch without External control) through adb
$adbStatuses = @()
$unseenAdb = [Collections.Generic.List[string]]::new()
if ($adbObservedNodes.Count) {
    $adbExe = (Get-Command adb -ErrorAction SilentlyContinue).Source
    $adbMap = $null
    if ($adbExe) {
        $adbOut = @(& $adbExe devices 2>$null)
        $adbMap = ConvertFrom-LabAdbDevices $adbOut
    }
    $adbStatuses = Get-LabAdbObservedStatus -Nodes $adbObservedNodes -AdbMap $adbMap -AdbNotes $selection.adbNotes
    [void](Write-LabRecord $run '04-adb-observed.json' ([ordered]@{ adbFound = [bool]$adbExe; nodes = $adbStatuses; at = (Get-Date).ToString('s') }))
    foreach ($a in $adbStatuses) {
        Write-Host ("  {0,-28} {1,-14} {2,-12} {3}" -f $a.id, 'adb-observed', $a.state, $a.reason)
        if ($selection.filteredByNodes -and $a.state -ne 'online') {
            $unseenAdb.Add("$($a.id) ($($a.state))")
        }
    }
}

[void](Write-LabRecord $run 'summary.json' ([ordered]@{
    targets            = $answered
    failures           = $failures
    unseenNodes        = $unseen
    leftOutNodes       = $leftOut
    adbObserved        = $adbStatuses
    unseenAdbNodes     = $unseenAdb
    nonTargetRequested = $nonTargetRequested
    seconds            = [Math]::Round($watch.Elapsed.TotalSeconds, 1)
}))

$detail = "$($targets.Count) devices, $($answered.Count) asked; $([Math]::Round($watch.Elapsed.TotalSeconds, 1)) s; run $run"
if ($adbStatuses.Count) {
    $adbSummary = ($adbStatuses | ForEach-Object { "$($_.id):$($_.state)" }) -join ', '
    $detail = "adb-observed: $adbSummary; $detail"
}
if ($leftOut.Count) {
    $expectedNames = (@($expected | ForEach-Object id) + @($adbObservedNodes | ForEach-Object id)) -join ', '
    $detail = "only $expectedNames expected, not checked: $($leftOut -join ', '); $detail"
}
if ($failures.Count) { $failures | ForEach-Object { Write-Host "  FAILED  $_" }; Exit-Verdict 'Invoke-LabSmoke' 1 "$($failures.Count) status questions failed; $detail" }
if ($unseen.Count) { Exit-Verdict 'Invoke-LabSmoke' 2 "not online in the lab account: $($unseen -join ', '); $detail" }
if ($unseenAdb.Count) { Exit-Verdict 'Invoke-LabSmoke' 2 "not reachable via adb: $($unseenAdb -join ', '); $detail" }
Exit-Verdict 'Invoke-LabSmoke' 0 $detail
