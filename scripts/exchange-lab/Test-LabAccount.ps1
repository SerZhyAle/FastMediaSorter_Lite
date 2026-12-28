<#
.SYNOPSIS
    Area F1 (account and devices) with one Windows PC as the invited device, on the lab's disposable server.

.DESCRIPTION
    Walks what a person's PC goes through with an exchange account, every step by a command and none on the live server:

      F1-01  registration by invitation and its refusals (weak password, used invitation, taken login, server off)
      F1-02  registration by the shared invitation word (right word, wrong word, three wrong words rate-limit, turned off)
      F1-03  strings that must not work, an unknown certificate, a certificate other than the one named
      F1-05  the password was changed on the server: sign in again, the same device
      F1-06  the device was removed; leaving with the server on and with the server off; coming back
      F1-08  the account was deleted; the PC leaves it and joins another account of the same server

    The server is <lab>\spare (Invoke-LabSpareServer.ps1), reached by the PC through its tunnel. The accounts made here are
    lab-brother and lab-sister; they are removed at the end. The server side of a step is read from the server program's
    own lists, the PC's side from the exit code, the answer and `exchange status`.

    The PC leaves the account it is in. With -Grant the run puts it back at the end (Invoke-LabWindowsNode.ps1 Prepare,
    then Grant with these rows); without it the command to do so is printed.

.NOTES
    Passwords are made here, travel on standard input and are printed nowhere; an invitation is a file on the PC only
    while the run lasts. The PC must hold no account other than a lab account: Prepare refuses anything else before the
    run begins.

    Exit codes (CHECK-VERDICT): 0 every check holds; 1 a check does not hold; 2 could not verify - no node, no SSH, no
    server.
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(Mandatory)][string]$Node,
    [string[]]$Grant = @(),
    [string]$Server = '',
    [string]$LabRoot = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $repoRoot 'scripts\lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\Lab.ps1')
$me = 'Test-LabAccount'
trap { Write-Host "  $($_.Exception.Message) ($($_.InvocationInfo.ScriptLineNumber))"; Exit-Verdict $me 2 'the run itself failed' }

$lab = Resolve-LabRoot $LabRoot
Write-Subject $me "$Node as the invited device, the disposable server of $lab"
$map = Get-LabNodeMap $lab
$target = @($map.nodes | Where-Object { $_.id -eq $Node })[0]
if (-not $target -or -not $target.PSObject.Properties['ssh']) { Exit-Verdict $me 2 "the node map has no node $Node with SSH" }
$key = if ([IO.Path]::IsPathRooted($target.ssh.keyFile)) { $target.ssh.keyFile } else { Join-Path $lab $target.ssh.keyFile }
$hostName = "$($target.ssh.user)@$($target.address)"
$folder = $target.labFolder
$common = @('-i', $key, '-o', 'BatchMode=yes', '-o', 'ConnectTimeout=10')
$work = Join-Path $lab 'work'
New-FileDoDirectory -Path $work | Out-Null

$exe = Join-Path $lab 'spare\bin\fms-exchange-server.exe'
$config = Join-Path $lab 'spare\exchange.json'
$address = 'lab-spare.localtest.me:24443'
$brother = 'lab-brother'
$sister = 'lab-sister'
$club = 'lab-club'
$clubOff = 'lab-club-off'
$nobody = 'lab-nobody'
$run = New-LabRunFolder $lab "F1-$Node"
$script:results = [Collections.Generic.List[object]]::new()
$script:step = 0

# ---- the server's side ----
function Invoke-ServerLine([string[]]$Words) { return , @(& $exe @Words --config $config 2>$null | ForEach-Object { "$_" }) }
function Set-Spare([string]$Action) {
    $more = @{}
    if ($Action -eq 'Start') { $more = @{ Tunnel = $Node }; if ($Server) { $more.Server = $Server } }
    $words = @('-Action', $Action) + @($more.GetEnumerator() | ForEach-Object { "-$($_.Key)"; $_.Value })
    $said = pwsh -NoProfile -File (Join-Path $PSScriptRoot 'Invoke-LabSpareServer.ps1') @words 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { throw "the disposable server: $Action failed: $said" }
}
function Test-Account([string]$Login) { return ((Invoke-ServerLine @('account', 'list')) -join "`n").Contains($Login) }
function Get-Devices([string]$Login) {
    $text = (Invoke-ServerLine @('device', 'list', $Login, '--json')) -join ''
    if (-not $text -or $text -eq 'null') { return , @() }
    return , @($text | ConvertFrom-Json)
}
function Reset-Password([string]$Login) { return (Invoke-ServerLine @('account', 'passwd', $Login, '--generate'))[0].Trim() }
function New-Invitation([string]$Login) {
    return ((Invoke-ServerLine @('invitation', 'create', '--kind', 'member', '--expect-login', $Login, '--name', 'LabFamily', '--json')) -join '') | ConvertFrom-Json
}
function Remove-LabAccounts { foreach ($l in $brother, $sister, $club, $clubOff) { if (Test-Account $l) { [void](Invoke-ServerLine @('account', 'remove', $l)) } } }
function Read-ServerLog {
    $all = foreach ($f in (Get-FileDoFiles -Path (Join-Path $lab 'spare') -Name '*.log')) {
        # Native FileStream (FileShare.ReadWrite|Delete): reads actively written server logs without sharing violations.
        $stream = [IO.File]::Open($f.fullPath, 'Open', 'Read', 'ReadWrite,Delete')
        $reader = [IO.StreamReader]::new($stream)
        $reader.ReadToEnd(); $reader.Dispose()
    }
    return ($all -join "`n")
}
function New-Password { return 'Lab' + [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(8)).ToLower() + '7Z' }

# ---- the PC's side ----
$script:files = @()
function Send-Text([string]$Name, [string]$Text) {
    $local = Join-Path $work $Name
    [void](Write-FileDoText -Path $local -Text $Text -Replace -Encoding 'utf-8')
    try { & scp -q @common -P $target.ssh.port $local "${hostName}:$($folder.Replace('\', '/'))/run/$Name" | Out-Null; if ($LASTEXITCODE -ne 0) { throw "could not copy $Name to $Node" } }
    finally { Remove-FileDoItem -Path $local -Permanent }
    $script:files += "$folder\run\$Name"
    return "$folder\run\$Name"
}
function Invoke-Pc([string]$What, [string]$Line, [string]$Secret = '', [int]$WaitS = 60, [string]$Word = '') {
    $steps = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject @(@{ args = $Line; waitS = $WaitS }) -Compress)))
    $remote = "powershell -NoProfile -ExecutionPolicy Bypass -File `"$folder\run\LabNodeRemote.ps1`" -Folder `"$folder`" -Steps $steps"
    $stdin = @()
    if ($Line -like '*{secret}*') { $stdin += $Secret }
    if ($Line -like '*{word}*') { $stdin += $Word }
    $out = if ($stdin.Count) { ($stdin -join "`n") | & ssh @common -p $target.ssh.port $hostName $remote 2>&1 } else { $null | & ssh @common -p $target.ssh.port $hostName $remote 2>&1 }
    $answer = @($out | ForEach-Object { "$_" } | Where-Object { $_.StartsWith('STEP ') })[0]
    if (-not $answer) { throw "no answer of $Node to '$What'" }
    $s = $answer.Substring(5) | ConvertFrom-Json
    $script:step++
    [void](Write-LabRecord $run ('{0:00}-{1}.json' -f $script:step, $What) @{ exit = $s.exit; reason = $s.reason; message = $s.message; data = $s.data; at = (Get-Date).ToString('s') })
    $why = (@($s.reason, $s.message) | Where-Object { $_ }) -join ': '
    Write-Host "     ${What}: exit $($s.exit)  $($s.data | ConvertTo-Json -Compress -Depth 8)$(if ($why) { "  [$why]" })"
    return $s
}
function Confirm-That([string]$What, [bool]$Holds, [string]$Seen = '') {
    $script:results.Add([ordered]@{ what = $What; ok = $Holds; seen = $Seen })
    Write-Host "  $(if ($Holds) { 'PASS' } else { 'FAIL' })  $What$(if ($Seen) { " - $Seen" })"
}
function Get-State { return (Invoke-Pc 'status' 'exchange status' '' 25).data }
$up = 'online', 'connecting', 'reconnecting'

$runFolder = "$folder\run"
# Remote SSH command string: kept native.
$mkdirCmd = "powershell -NoProfile -Command `"New-Item -ItemType Directory -Force '$($runFolder.Replace("'", "''"))' | Out-Null`""
$mkdirSaid = & ssh @common -p $target.ssh.port $hostName $mkdirCmd 2>&1
if ($LASTEXITCODE -ne 0) { Exit-Verdict $me 2 "could not create remote folder $runFolder on ${Node}: $mkdirSaid" }
& scp -q @common -P $target.ssh.port (Join-Path $PSScriptRoot 'lib\LabNodeRemote.ps1') "${hostName}:$($folder.Replace('\', '/'))/run/" 2>&1 | Out-Null
if ($LASTEXITCODE -ne 0) { Exit-Verdict $me 2 "$Node does not answer over SSH" }

Set-Spare 'Start'
$print = (((Invoke-ServerLine @('inspect')) -join '') | ConvertFrom-Json).fingerprint
$named = "exchange sign-in --server $address --secret-file {secret} --fingerprint $print --device-name $Node --autostart"

try {
    Write-Host '  -- F1-01 join from an invitation'
    $password = New-Password
    if ((Get-State).accountConfigured) {
        # Before the accounts of an earlier run are removed: the PC may still be in one of them.
        $spareOne = New-Invitation $nobody
        $file = Send-Text 'inv0.fmsexch' $spareOne.invitationString
        $o = Invoke-Pc 'elsewhere' "exchange sign-in --connection-file `"$file`" --secret-file {secret} --device-name $Node" $password
        Confirm-That 'F1-01 a PC that is in another account is not moved without a word' ($o.exit -eq 10 -and -not (Test-Account $nobody)) "exit $($o.exit)"
        [void](Invoke-ServerLine @('invitation', 'withdraw', $spareOne.invitation.codeHash))
        $o = Invoke-Pc 'leave' 'exchange sign-out --yes' '' 40
        Confirm-That 'F1-06 leaving while the server answers' ($o.exit -eq 0 -and $o.data.serverTold) "serverTold $($o.data.serverTold)"
    }
    Remove-LabAccounts
    $first = New-Invitation $brother
    $file = Send-Text 'inv1.fmsexch' $first.invitationString
    $byInvitation = "exchange sign-in --connection-file `"$file`" --secret-file {secret} --device-name $Node --autostart"
    $o = Invoke-Pc 'weak-password' $byInvitation 'short'
    Confirm-That 'F1-01 a password that is too simple makes nothing' ($o.exit -eq 10 -and -not (Test-Account $brother)) "exit $($o.exit)"
    $o = Invoke-Pc 'register' $byInvitation $password
    $devices = Get-Devices $brother
    Confirm-That 'F1-01 the invitation made the account and its first device' ($o.exit -eq 0 -and $o.data.outcome -eq 'registered' -and $devices.Count -eq 1) "exit $($o.exit), $($o.data.outcome), devices $($devices.Count)"
    $log = Read-ServerLog
    $secrets = @($password, $first.invitationString) + @($first.PSObject.Properties | Where-Object { $_.Value -is [string] -and $_.Name -eq 'code' } | ForEach-Object Value)
    Confirm-That 'F1-01 the server log holds no password and no invitation' ($log.Length -gt 0 -and @($secrets | Where-Object { $log.Contains($_) }).Count -eq 0) "$($log.Length) characters read"

    [void](Invoke-Pc 'leave-brother' 'exchange sign-out --yes' '' 40)
    [void](Wait-FileDoDuration -Duration '2s')
    $o = Invoke-Pc 'used-invitation' ($byInvitation + " --login $sister") $password
    Confirm-That 'F1-01 a used invitation makes nothing' ($o.exit -eq 1 -and -not (Test-Account $sister)) "exit $($o.exit)"
    [void](Wait-FileDoDuration -Duration '2s')
    $second = New-Invitation $sister
    $file2 = Send-Text 'inv2.fmsexch' $second.invitationString
    $bySecond = "exchange sign-in --connection-file `"$file2`" --secret-file {secret} --device-name $Node --autostart"
    $o = Invoke-Pc 'taken-login' ($bySecond + " --login $brother") (New-Password)
    Confirm-That 'F1-01 a login that is taken is refused' ($o.exit -eq 1) "exit $($o.exit)"
    Set-Spare 'Stop'
    $o = Invoke-Pc 'server-off' $bySecond $password
    Confirm-That 'F1-01 the server is off: the PC says it was not reached' ($o.exit -eq 15) "exit $($o.exit)"
    Set-Spare 'Start'
    $o = Invoke-Pc 'second-account' $bySecond (New-Password)
    Confirm-That 'F1-01 the invitation survived both refusals, and the PC enters a second account of the same server' ($o.exit -eq 0 -and $o.data.outcome -eq 'registered' -and (Get-Devices $sister).Count -eq 1) "exit $($o.exit)"
    [void](Invoke-Pc 'leave-sister' 'exchange sign-out --yes' '' 40)

    Write-Host '  -- F1-02 join with the shared invitation word'
    $sharedWord = (Invoke-ServerLine @('shared-invitation', 'set', '--generate', '--kind', 'member'))[0].Trim()
    if (-not $sharedWord) { throw 'the server wrote no shared invitation word' }
    $plainForClub = @(Invoke-ServerLine @('connection-string') | Where-Object { $_ -like 'FMSEXCH1:*' })[0]
    if (-not $plainForClub) { throw 'the server wrote no connection string for F1-02' }
    $plainFile = Send-Text 'plain.fmsexch' $plainForClub
    $clubPassword = New-Password
    $byWord = "exchange sign-in --connection-file `"$plainFile`" --login $club --secret-file {secret} --invitation-word-file {word} --device-name $Node"
    $o = Invoke-Pc 'shared-word-wrong' $byWord $clubPassword 60 'Not-The-Club-Word-1'
    Confirm-That 'F1-02 a wrong shared word makes no account' ($o.exit -eq 1 -and -not (Test-Account $club)) "exit $($o.exit)"
    for ($try = 1; $try -le 3; $try++) {
        $o = Invoke-Pc "shared-word-pace-$try" $byWord $clubPassword 60 'Not-The-Club-Word-2'
    }
    Confirm-That 'F1-02 repeated wrong shared words are refused and make no account' ($o.exit -eq 1 -and -not (Test-Account $club)) "exit $($o.exit), $($o.message)"
    [void](Wait-FileDoDuration -Duration '3s')
    $o = Invoke-Pc 'shared-word-register' $byWord $clubPassword 60 $sharedWord
    Confirm-That 'F1-02 the right shared word registers after the wait' ($o.exit -eq 0 -and $o.data.outcome -eq 'registered' -and (Get-Devices $club).Count -eq 1) "exit $($o.exit), $($o.data.outcome)"
    $log = Read-ServerLog
    Confirm-That 'F1-02 the server log holds neither the shared word nor the password' ($log.Length -gt 0 -and -not $log.Contains($sharedWord) -and -not $log.Contains($clubPassword)) "$($log.Length) characters read"
    [void](Invoke-Pc 'leave-club' 'exchange sign-out --yes' '' 40)
    [void](Invoke-ServerLine @('shared-invitation', 'off'))
    [void](Wait-FileDoDuration -Duration '2s')
    $o = Invoke-Pc 'shared-word-off' ("exchange sign-in --connection-file `"$plainFile`" --login $clubOff --secret-file {secret} --invitation-word-file {word} --device-name $Node") (New-Password) 60 $sharedWord
    Confirm-That 'F1-02 a shared word turned off makes no account' ($o.exit -eq 1 -and -not (Test-Account $clubOff)) "exit $($o.exit)"

    Write-Host '  -- F1-03 strings that must not work'
    $password = Reset-Password $brother
    $plain = @(Invoke-ServerLine @('connection-string') | Where-Object { $_ -like 'FMSEXCH1:*' })[0]
    if (-not $plain) { throw 'the server wrote no connection string' }
    $bad = [ordered]@{
        'later-format' = ($plain -replace '^FMSEXCH1:', 'FMSEXCH9:')
        'share-code'   = 'fms1:eyJoIjoiMTkyLjAuMi4xIiwicCI6MjIyMn0'
        'cut-in-half'  = $plain.Substring(0, [int]($plain.Length / 2))
        'empty'        = ' '
    }
    foreach ($k in $bad.Keys) {
        $path = Send-Text "$k.fmsexch" $bad[$k]
        $o = Invoke-Pc "string-$k" "exchange sign-in --connection-file `"$path`" --login $brother --secret-file {secret}" $password
        Confirm-That "F1-03 the string '$k' is refused before any sign-in" ($o.exit -eq 10) "exit $($o.exit)"
    }
    $o = Invoke-Pc 'other-certificate' (($named -replace [regex]::Escape($print), ($print -replace '(?<=^SHA256:).{4}', '0000')) + " --login $brother") $password
    Confirm-That 'F1-03 another certificate than the one named is not signed in to' ($o.exit -ne 0 -and -not (Get-State).accountConfigured) "exit $($o.exit)"
    $o = Invoke-Pc 'unknown-certificate' "exchange sign-in --server $address --login $brother --secret-file {secret}" $password
    Confirm-That 'F1-03 an unknown certificate is shown and not accepted by itself' ($o.exit -ne 0 -and "$($o.data.fingerprint)" -eq $print) "exit $($o.exit), $($o.data.outcome)"
    [void](Wait-FileDoDuration -Duration '2s')

    Write-Host '  -- F1-05 the password was changed on the server'
    $signIn = "$named --login $brother"
    $o = Invoke-Pc 'sign-in' $signIn $password
    $devices = Get-Devices $brother
    Confirm-That 'F1-03 the PC is in with the address, the login and the password' ($o.exit -eq 0 -and $devices.Count -eq 1) "exit $($o.exit), devices $($devices.Count)"
    $id = $devices[0].deviceId
    $old = $password
    $password = Reset-Password $brother
    [void](Wait-FileDoDuration -Duration '6s')
    $s = Get-State
    Confirm-That 'F1-05 the PC keeps the account and asks to sign in again' ($s.accountConfigured -and $s.state -notin $up) $s.state
    $o = Invoke-Pc 'old-password' $signIn $old
    Confirm-That 'F1-05 the old password is refused' ($o.exit -eq 1) "exit $($o.exit)"
    [void](Wait-FileDoDuration -Duration '2s')
    $o = Invoke-Pc 'new-password' $signIn $password
    $devices = Get-Devices $brother
    Confirm-That 'F1-05 the new password signs the same device in again' ($o.exit -eq 0 -and $devices.Count -eq 1 -and $devices[0].deviceId -eq $id) "exit $($o.exit), devices $($devices.Count)"

    Write-Host '  -- F1-06 the device was removed; leaving a server that is off'
    [void](Invoke-ServerLine @('device', 'revoke', $brother, $id))
    [void](Wait-FileDoDuration -Duration '6s')
    $s = Get-State
    Confirm-That 'F1-06 the removed PC stops and asks to sign in again' ($s.state -notin $up) $s.state
    $o = Invoke-Pc 'come-back' $signIn $password
    [void](Wait-FileDoDuration -Duration '3s')
    $s = Get-State
    Confirm-That 'F1-06 the removed PC is added back with the password' ($o.exit -eq 0 -and (Get-Devices $brother).Count -eq 1 -and $s.state -eq 'online') "exit $($o.exit), $($s.state)"
    Set-Spare 'Stop'
    [void](Wait-FileDoDuration -Duration '2s')
    $o = Invoke-Pc 'leave-server-off' 'exchange sign-out --yes' '' 90
    Confirm-That 'F1-06 the PC leaves a server that is off and says the server was not told' ($o.exit -eq 0 -and $o.data.serverTold -eq $false) "exit $($o.exit), serverTold $($o.data.serverTold)"
    Set-Spare 'Start'
    Confirm-That 'F1-06 the old device stays in the list until somebody removes it' ((Get-Devices $brother).Count -eq 1)
    $sisterPassword = Reset-Password $sister
    $o = Invoke-Pc 'other-account-after-server-off' "$named --login $sister" $sisterPassword
    Confirm-That 'F1-06 a PC whose old device is still listed enters another account of the same server' ($o.exit -eq 0 -and (Get-Devices $sister).Count -eq 1) "exit $($o.exit)"

    Write-Host '  -- F1-08 the account was deleted'
    [void](Invoke-ServerLine @('account', 'remove', $sister))
    [void](Wait-FileDoDuration -Duration '8s')
    $s = Get-State
    Confirm-That 'F1-08 the PC is no longer online after the account is gone' ($s.state -notin $up) $s.state
    $o = Invoke-Pc 'deleted-account' "$named --login $sister" $sisterPassword
    Confirm-That 'F1-08 a deleted account does not sign in' ($o.exit -eq 1) "exit $($o.exit)"
    $o = Invoke-Pc 'leave-deleted' 'exchange sign-out --yes'
    Confirm-That 'F1-08 the PC can leave a deleted account' ($o.exit -eq 0) "exit $($o.exit)"
} finally {
    if ($script:files) {
        $list = ($script:files | ForEach-Object { "'$_'" }) -join ','
        # Remote SSH command string: kept native.
        $clean = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes("Remove-Item -LiteralPath $list -Force -ErrorAction SilentlyContinue"))
        & ssh @common -p $target.ssh.port $hostName "powershell -NoProfile -EncodedCommand $clean" 2>&1 | Out-Null
    }
    [void](Write-LabRecord $run 'verdict.json' $script:results)
    Write-Host "  records: $run"
    try { [void](Invoke-ServerLine @('shared-invitation', 'off')); Remove-LabAccounts; Set-Spare 'Stop' } catch { Write-Host "  the disposable server was not put away: $($_.Exception.Message)" }
}

$back = $true
$nodeTool = Join-Path $PSScriptRoot 'Invoke-LabWindowsNode.ps1'
if ($Grant.Count) {
    pwsh -NoProfile -File $nodeTool -Node $Node -Action Prepare; $back = $LASTEXITCODE -eq 0
    if ($back) { pwsh -NoProfile -File $nodeTool -Node $Node -Action Grant -Grant ($Grant -join ','); $back = $LASTEXITCODE -eq 0 }
} else {
    Write-Host "  $Node is in no account now: Invoke-LabWindowsNode.ps1 -Node $Node -Action Prepare, then -Action Grant"
}
$wrong = @($script:results | Where-Object { -not $_.ok })
if ($wrong.Count) { Exit-Verdict $me 1 "$($wrong.Count) of $($script:results.Count) checks do not hold" }
if (-not $back) { Exit-Verdict $me 1 "$Node was not put back into the lab account" }
Exit-Verdict $me 0 "$($script:results.Count) checks"
