# The part of Invoke-LabWindowsNode.ps1 that runs ON the lab PC (Windows PowerShell 5.1, over SSH). The orchestrator
# copies it into the node's lab folder and starts it; it is never run by hand.
#
# SSH is session 0, while the programs live in the signed-in desktop session. Every command line is therefore started by
# a one-shot scheduled task with an interactive logon, removed in the same call.
#
# -Steps is a base64 UTF-8 JSON array of { "args": "..", "waitS": 75 }. In args, {secret} and {word} are paths of files that
# hold the lines read from standard input (secret first, then word); the files exist only while that step runs. Output: one JSON line per step,
# { "args", "exit", "data", "reason", "message" }, prefixed with "STEP "; the args are printed with {secret} as it was given.
# The reason and the message of a refusal are only in the program's --json line, so a command that has --json is started by
# a hidden PowerShell that keeps that line.
param([Parameter(Mandatory)][string]$Folder, [string]$Steps = '', [string]$Install = '')
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Console]::OutputEncoding = New-Object Text.UTF8Encoding($false)
$utf8 = New-Object Text.UTF8Encoding($false)
$run = Join-Path $Folder 'run'
New-Item -ItemType Directory -Force $run | Out-Null

function Get-InstallFolder {
    $keys = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*',
            'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*'
    foreach ($entry in @(Get-ItemProperty $keys -ErrorAction SilentlyContinue)) {
        if ($entry.PSObject.Properties['InstallLocation'] -and $entry.InstallLocation) {
            $exe = Join-Path $entry.InstallLocation 'FastMediaSorterCompanion.exe'
            if (Test-Path -LiteralPath $exe) { return $entry.InstallLocation.TrimEnd('\') }
        }
    }
    return ''
}

function Invoke-InSession([string]$Exe, [string]$Arguments, [int]$WaitS, [string]$Level = 'Limited') {
    $name = 'FmsLab-' + [guid]::NewGuid().ToString('N').Substring(0, 8)
    $action = if ($Arguments) { New-ScheduledTaskAction -Execute $Exe -Argument $Arguments } else { New-ScheduledTaskAction -Execute $Exe }
    $who = New-ScheduledTaskPrincipal -UserId "$env:COMPUTERNAME\$env:USERNAME" -LogonType Interactive -RunLevel $Level
    $set = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero)
    Register-ScheduledTask -TaskName $name -Action $action -Principal $who -Settings $set -Force | Out-Null
    try {
        Start-ScheduledTask -TaskName $name
        $until = (Get-Date).AddSeconds($WaitS)
        do { Start-Sleep -Milliseconds 300; $state = (Get-ScheduledTask -TaskName $name).State } while ($state -ne 'Ready' -and (Get-Date) -lt $until)
        if ($state -ne 'Ready') { return -1 }
        return [int](Get-ScheduledTaskInfo -TaskName $name).LastTaskResult
    } finally { Unregister-ScheduledTask -TaskName $name -Confirm:$false }
}

# One command line with --json: its exit code and its answer line, or $null when it did not end in time.
function Invoke-Asking([string]$Exe, [string]$Arguments, [int]$WaitS) {
    $kept = Join-Path $run ('a-' + [guid]::NewGuid().ToString('N') + '.json')
    $script = @'
$i = New-Object Diagnostics.ProcessStartInfo('{0}', [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{1}')))
$i.UseShellExecute = $false; $i.RedirectStandardOutput = $true; $i.StandardOutputEncoding = [Text.Encoding]::UTF8
$p = [Diagnostics.Process]::Start($i); $o = $p.StandardOutput.ReadToEnd(); $p.WaitForExit()
[IO.File]::WriteAllText('{2}', (New-Object PSObject -Property @{{ exit = $p.ExitCode; line = $o }} | ConvertTo-Json -Compress), (New-Object Text.UTF8Encoding($false)))
'@ -f $Exe, [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($Arguments)), $kept
    $code = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($script))
    try {
        if ((Invoke-InSession 'conhost.exe' "--headless powershell.exe -NoProfile -EncodedCommand $code" $WaitS) -eq -1) { return $null }
        if (-not (Test-Path -LiteralPath $kept)) { return $null }
        $said = [IO.File]::ReadAllText($kept, [Text.Encoding]::UTF8) | ConvertFrom-Json
        $answer = $null
        $last = @($said.line -split "`n" | Where-Object { $_.Trim().StartsWith('{') })[-1]
        if ($last) { try { $answer = $last | ConvertFrom-Json } catch { } }
        return New-Object PSObject -Property @{ exit = [int]$said.exit; answer = $answer }
    } finally { Remove-Item -LiteralPath $kept -Force -ErrorAction SilentlyContinue }
}

$app = Get-InstallFolder

if ($Install) {
    $setup = Join-Path $Folder "setup\$Install"
    $want = (Get-Content -LiteralPath "$setup.sha256" -Raw).Trim().Split(' ')[0]
    if ($want -ne (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash) { 'INSTALL sha256-differs'; exit 1 }
    # The viewer is closed by its own command; a running copy that stays (an open question) is left alone.
    $viewerRan = $false
    if ($app -and @(Get-Process FastMediaSorter_LITE -ErrorAction SilentlyContinue).Count -gt 0) {
        $viewerRan = $true
        [void](Invoke-InSession "$app\FastMediaSorter_LITE.exe" 'quit' 20 'Highest')
        Start-Sleep -Seconds 2
        if (@(Get-Process FastMediaSorter_LITE -ErrorAction SilentlyContinue).Count -gt 0) { 'INSTALL viewer-busy'; exit 11 }
    }
    $p = Start-Process $setup -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/ALLUSERS', "/LOG=$(Join-Path $Folder 'setup\install.log')" -PassThru -Wait
    "INSTALL exit $($p.ExitCode)"
    if ($p.ExitCode -ne 0) { exit 1 }
    $app = Get-InstallFolder
    if ($viewerRan) { [void](Invoke-InSession "$app\FastMediaSorter_LITE.exe" '' 1) }
}

if (-not $app) { 'NODE not-installed'; exit 11 }
$exe = Join-Path $app 'FastMediaSorterCompanion.exe'
"NODE version $((Get-Item -LiteralPath $exe).VersionInfo.FileVersion)"
if (-not $Steps) { exit 0 }

$list = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($Steps)) | ConvertFrom-Json
$secretText = $null
$wordText = $null
if (@($list | Where-Object { $_.args -like '*{secret}*' }).Count -gt 0) {
    $secretText = [Console]::In.ReadLine()
    if ([string]::IsNullOrEmpty($secretText)) { 'NODE no-secret'; exit 10 }
}
if (@($list | Where-Object { $_.args -like '*{word}*' }).Count -gt 0) {
    $wordText = [Console]::In.ReadLine()
    if ([string]::IsNullOrEmpty($wordText)) { 'NODE no-word'; exit 10 }
}
# The program's own list of commands decides: an older build takes words it does not know for a plain start and opens its
# window, so a command it does not list is not run; --result is added only where the command has it.
$known = Join-Path $run 'commands.json'
Remove-Item -LiteralPath $known -Force -ErrorAction SilentlyContinue
# `commands` answers in its own process and needs no desktop session.
Start-Process $exe -ArgumentList 'commands --json' -RedirectStandardOutput $known -Wait
$commands = @()
try { $commands = @(([IO.File]::ReadAllText($known, [Text.Encoding]::UTF8) | ConvertFrom-Json).commands) } catch { }
if ($commands.Count -eq 0) { 'NODE no-command-list'; exit 11 }
Remove-Item -LiteralPath $known -Force -ErrorAction SilentlyContinue
foreach ($step in $list) {
    $verb = @($commands | Where-Object { ($step.args + ' ').StartsWith($_.name + ' ') } | Sort-Object { $_.name.Length } -Descending)[0]
    if (-not $verb) {
        'STEP ' + (New-Object PSObject -Property @{ args = $step.args; exit = 10; data = 'this build has no such command' } | ConvertTo-Json -Compress)
        continue
    }
    $takesResult = @($verb.args | Where-Object { $_.name -eq 'result' }).Count -gt 0
    $takesJson = @($verb.args | Where-Object { $_.name -eq 'json' }).Count -gt 0
    $result = Join-Path $run ('r-' + [guid]::NewGuid().ToString('N') + '.json')
    $secret = Join-Path $run ('s-' + [guid]::NewGuid().ToString('N') + '.txt')
    $wordFile = Join-Path $run ('w-' + [guid]::NewGuid().ToString('N') + '.txt')
    try {
        $line = $step.args
        if ($line -like '*{secret}*') {
            [IO.File]::WriteAllText($secret, $secretText, $utf8)
            $line = $line.Replace('{secret}', '"' + $secret + '"')
        }
        if ($line -like '*{word}*') {
            [IO.File]::WriteAllText($wordFile, $wordText, $utf8)
            $line = $line.Replace('{word}', '"' + $wordFile + '"')
        }
        if ($takesResult) { $line += ' --result "' + $result + '"' }
        $said = $null
        if ($takesJson) { $said = Invoke-Asking $exe ($line + ' --json') ([int]$step.waitS); $code = if ($said) { $said.exit } else { -1 } }
        else { $code = Invoke-InSession $exe $line ([int]$step.waitS) }
        $data = $null
        if (Test-Path -LiteralPath $result) { $data = [IO.File]::ReadAllText($result, [Text.Encoding]::UTF8) | ConvertFrom-Json }
        'STEP ' + (New-Object PSObject -Property @{ args = $step.args; exit = $code; data = $data; reason = $said.answer.reason; message = $said.answer.message } | ConvertTo-Json -Depth 16 -Compress)
    } finally { Remove-Item -LiteralPath $result, $secret, $wordFile -Force -ErrorAction SilentlyContinue }
}
exit 0
