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
#
# -LibraryOnly loads only the pure helper functions into the caller's scope (used by Invoke-LabWindowsNode.ps1 -SelfTest
# on both PowerShell 7 and Windows PowerShell 5.1 without touching the host).
[CmdletBinding(DefaultParameterSetName = 'Run')]
param(
    [Parameter(Mandatory = $true, ParameterSetName = 'Run')][string]$Folder,
    [Parameter(ParameterSetName = 'Run')][string]$Steps = '',
    [Parameter(ParameterSetName = 'Run')][string]$Install = '',
    [Parameter(Mandatory = $true, ParameterSetName = 'Library')][switch]$LibraryOnly
)

$script:LabUserEditionAppId = '{7371E7F1-B8A8-4786-8173-5F5B2B6E6AC9}_is1'
$script:LabServerEditionAppId = '{A9F3C61B-4D2E-4F58-9C7A-1E6B0D3F82A4}_is1'
$script:LabTrackedServices = @('FastMediaSorterExchangeServer', 'FastMediaSorterCompanionSFTP')

function Format-LabTimestamp($Value) {
    if ($null -eq $Value) { return $null }
    if ($Value -is [DateTime]) {
        return $Value.ToString('yyyy-MM-ddTHH:mm:ssK', [Globalization.CultureInfo]::InvariantCulture)
    }
    $text = ([string]$Value).Trim()
    if (-not $text) { return $null }
    return $text
}

function Test-LabServerSetup([string]$SetupFileName, [string]$ProductName = '') {
    $leaf = if ($SetupFileName) { [IO.Path]::GetFileName($SetupFileName.Trim()) } else { '' }
    if ($leaf -match '(?i)-server-setup\.exe$') { return $true }
    if ($ProductName -and $ProductName -like '*Folder Share Server*') { return $true }
    return $false
}

function Format-LabSetupListValue([string]$Value) {
    if ([string]::IsNullOrWhiteSpace($Value)) { return '' }
    return $Value.Replace('"', '').Trim()
}

function Resolve-LabInstallPlan {
    param(
        [Parameter(Mandatory = $true)][string]$SetupFileName,
        [string]$ProductName = '',
        [Parameter(Mandatory = $true)][string]$LogPath,
        $ServerArpEntry = $null,
        $UserArpEntry = $null
    )
    $isServer = Test-LabServerSetup $SetupFileName $ProductName
    $edition = if ($isServer) { 'server' } else { 'user' }

    if ($isServer -and $null -ne $UserArpEntry) {
        $refPath = if ($UserArpEntry.PSObject.Properties['RegistryPath'] -and $UserArpEntry.RegistryPath) {
            [string]$UserArpEntry.RegistryPath
        } else {
            $script:LabUserEditionAppId
        }
        return [PSCustomObject][ordered]@{
            edition       = 'server'
            refused       = $true
            refusalCode   = 'user-edition-present'
            refusalDetail = $refPath
            components    = ''
            tasks         = ''
            hasTasks      = $false
            arguments     = @()
            logPath       = $LogPath
        }
    }

    if ($isServer) {
        $components = ''
        $tasks = ''
        $hasTasks = $false
        if ($null -ne $ServerArpEntry) {
            if ($ServerArpEntry.PSObject.Properties['SelectedComponents'] -and $null -ne $ServerArpEntry.SelectedComponents) {
                $components = Format-LabSetupListValue ([string]$ServerArpEntry.SelectedComponents)
            }
            if ($ServerArpEntry.PSObject.Properties['HasSelectedTasks']) {
                $hasTasks = [bool]$ServerArpEntry.HasSelectedTasks
            } elseif ($ServerArpEntry.PSObject.Properties['SelectedTasks'] -and $null -ne $ServerArpEntry.SelectedTasks) {
                $hasTasks = $true
            }
            if ($ServerArpEntry.PSObject.Properties['SelectedTasks'] -and $null -ne $ServerArpEntry.SelectedTasks) {
                $tasks = Format-LabSetupListValue ([string]$ServerArpEntry.SelectedTasks)
            }
        }
        $argsList = New-Object System.Collections.ArrayList
        [void]$argsList.Add('/VERYSILENT')
        [void]$argsList.Add('/SUPPRESSMSGBOXES')
        [void]$argsList.Add('/NORESTART')
        if ($components) { [void]$argsList.Add(('/COMPONENTS="{0}"' -f $components)) }
        if ($tasks) { [void]$argsList.Add(('/TASKS="{0}"' -f $tasks)) }
        elseif ($hasTasks) { [void]$argsList.Add('/TASKS=""') }
        [void]$argsList.Add(('/LOG="{0}"' -f $LogPath))
        return [PSCustomObject][ordered]@{
            edition       = 'server'
            refused       = $false
            refusalCode   = ''
            refusalDetail = ''
            components    = $components
            tasks         = $tasks
            hasTasks      = $hasTasks
            arguments     = [string[]]$argsList.ToArray([string])
            logPath       = $LogPath
        }
    }

    $userArgs = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/ALLUSERS', ('/LOG="{0}"' -f $LogPath))
    return [PSCustomObject][ordered]@{
        edition       = 'user'
        refused       = $false
        refusalCode   = ''
        refusalDetail = ''
        components    = ''
        tasks         = ''
        hasTasks      = $false
        arguments     = [string[]]$userArgs
        logPath       = $LogPath
    }
}

function Get-LabServiceExePath([string]$PathName) {
    if ([string]::IsNullOrWhiteSpace($PathName)) { return '' }
    $trimmed = $PathName.Trim()
    if ($trimmed.StartsWith('"')) {
        $endIdx = $trimmed.IndexOf('"', 1)
        if ($endIdx -gt 1) { return $trimmed.Substring(1, $endIdx - 1) }
    }
    if ($trimmed -match '^(?i)(.+?\.exe)(?:\s|$)') { return $Matches[1].Trim() }
    $parts = $trimmed -split '\s+'
    if ($parts.Count -gt 0) { return $parts[0] }
    return ''
}

function Select-LabDesktopSessionsToRestore {
    param(
        [object[]]$Processes = @(),
        [string]$InstallDir = '',
        [string]$FallbackUser = ''
    )
    if ([string]::IsNullOrWhiteSpace($InstallDir)) { return @() }
    $prefix = $InstallDir.TrimEnd('\') + '\'
    $seen = @{}
    $items = New-Object System.Collections.ArrayList
    foreach ($p in @($Processes)) {
        if ($null -eq $p) { continue }
        $sid = if ($p.PSObject.Properties['sessionId'] -and $null -ne $p.sessionId) { [int]$p.sessionId } else { 0 }
        if ($sid -le 0) { continue }
        $name = if ($p.PSObject.Properties['name'] -and $p.name) { [string]$p.name } else { '' }
        $prog = ''
        $launchArgs = ''
        $order = 0
        if ($name -ieq 'FastMediaSorterCompanion.exe') {
            $prog = 'share-manager'; $launchArgs = '--tray'; $order = 1
        } elseif ($name -ieq 'FastMediaSorter_LITE.exe') {
            $prog = 'viewer'; $launchArgs = ''; $order = 2
        } else {
            continue
        }
        if ($prefix) {
            $exePath = if ($p.PSObject.Properties['executablePath'] -and $p.executablePath) { [string]$p.executablePath } else { '' }
            if (-not $exePath -or -not $exePath.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { continue }
        }
        $uid = if ($p.PSObject.Properties['userId'] -and -not [string]::IsNullOrWhiteSpace([string]$p.userId)) {
            [string]$p.userId
        } else {
            $FallbackUser
        }
        $key = '{0}|{1}|{2}' -f $prog, $sid, $uid.ToLowerInvariant()
        if ($seen.ContainsKey($key)) { continue }
        $seen[$key] = $true
        $procPid = if ($p.PSObject.Properties['pid'] -and $null -ne $p.pid) { [int]$p.pid } else { 0 }
        $st = if ($p.PSObject.Properties['startTime']) { $p.startTime } else { $null }
        [void]$items.Add([PSCustomObject][ordered]@{
            program   = $prog
            name      = $name
            sessionId = $sid
            userId    = $uid
            arguments = $launchArgs
            pid       = $procPid
            startTime = $st
            _order    = $order
        })
    }
    $sorted = @($items | Sort-Object -Property _order, sessionId, userId | ForEach-Object {
        [PSCustomObject][ordered]@{
            program   = $_.program
            name      = $_.name
            sessionId = $_.sessionId
            userId    = $_.userId
            arguments = $_.arguments
            pid       = $_.pid
            startTime = $_.startTime
        }
    })
    return $sorted
}

function Get-LabRestoreLaunchPlan {
    param(
        [object[]]$Sessions = @(),
        [string]$InstallDir = '',
        [string]$ViewerExe = ''
    )
    $byKey = @{}
    $order = New-Object System.Collections.ArrayList
    foreach ($s in @($Sessions)) {
        if ($null -eq $s) { continue }
        $prog = [string]$s.program
        $uid = [string]$s.userId
        $sid = [int]$s.sessionId
        $key = '{0}|{1}' -f $prog, $uid.ToLowerInvariant()
        if ($byKey.ContainsKey($key)) {
            $existing = $byKey[$key]
            if ($existing.sessionIds -notcontains $sid) { $existing.sessionIds += $sid }
            continue
        }
        $exe = ''
        $launchArgs = ''
        $procName = ''
        if ($prog -eq 'share-manager') {
            $exe = if ($InstallDir) { Join-Path $InstallDir 'FastMediaSorterCompanion.exe' } else { '' }
            $launchArgs = '--tray'
            $procName = 'FastMediaSorterCompanion.exe'
        } elseif ($prog -eq 'viewer') {
            $exe = $ViewerExe
            $launchArgs = ''
            $procName = 'FastMediaSorter_LITE.exe'
        } else {
            continue
        }
        $skipReason = if (-not $exe) { 'exe-missing' } else { '' }
        $entry = [PSCustomObject][ordered]@{
            program     = $prog
            processName = $procName
            sessionId   = $sid
            sessionIds  = @($sid)
            userId      = $uid
            exe         = $exe
            arguments   = $launchArgs
            skipReason  = $skipReason
        }
        $byKey[$key] = $entry
        [void]$order.Add($entry)
    }
    return @($order)
}

if ($LibraryOnly) { return }

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Console]::OutputEncoding = New-Object Text.UTF8Encoding($false)
$utf8 = New-Object Text.UTF8Encoding($false)
$run = Join-Path $Folder 'run'
New-Item -ItemType Directory -Force $run | Out-Null

function Get-ArpEntry([string]$AppIdKey) {
    $paths = @(
        "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$AppIdKey",
        "HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\$AppIdKey",
        "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$AppIdKey"
    )
    foreach ($path in $paths) {
        if (-not (Test-Path -LiteralPath $path)) { continue }
        $props = Get-ItemProperty -LiteralPath $path -ErrorAction SilentlyContinue
        if (-not $props) { continue }
        $loc = if ($props.PSObject.Properties['InstallLocation'] -and $props.InstallLocation) { ([string]$props.InstallLocation).TrimEnd('\') } else { '' }
        $selComp = if ($props.PSObject.Properties['Inno Setup: Selected Components'] -and $null -ne $props.'Inno Setup: Selected Components') { [string]$props.'Inno Setup: Selected Components' } else { '' }
        $hasTasks = $null -ne $props.PSObject.Properties['Inno Setup: Selected Tasks']
        $selTasks = if ($hasTasks -and $null -ne $props.'Inno Setup: Selected Tasks') { [string]$props.'Inno Setup: Selected Tasks' } else { '' }
        $dispVer = if ($props.PSObject.Properties['DisplayVersion'] -and $props.DisplayVersion) { [string]$props.DisplayVersion } else { '' }
        return [PSCustomObject][ordered]@{
            RegistryPath       = $path
            InstallLocation    = $loc
            SelectedComponents = $selComp
            SelectedTasks      = $selTasks
            HasSelectedTasks   = $hasTasks
            DisplayVersion     = $dispVer
        }
    }
    return $null
}

function Get-InstallFolder {
    foreach ($appId in @($script:LabServerEditionAppId, $script:LabUserEditionAppId)) {
        $entry = Get-ArpEntry $appId
        if ($entry -and $entry.InstallLocation) {
            $exe = Join-Path $entry.InstallLocation 'FastMediaSorterCompanion.exe'
            if (Test-Path -LiteralPath $exe) { return $entry.InstallLocation }
        }
    }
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

function Get-ViewerExe([string]$InstallFolder) {
    if (-not $InstallFolder) { return '' }
    foreach ($rel in @('FastMediaSorter_LITE.exe', 'viewer\FastMediaSorter_LITE.exe')) {
        $candidate = Join-Path $InstallFolder $rel
        if (Test-Path -LiteralPath $candidate) { return $candidate }
    }
    return ''
}

function Get-FileVersionSafe([string]$Path) {
    if (-not $Path -or -not (Test-Path -LiteralPath $Path)) { return $null }
    try {
        $ver = (Get-Item -LiteralPath $Path -ErrorAction Stop).VersionInfo.FileVersion
        if ([string]::IsNullOrWhiteSpace($ver)) { return '' }
        return $ver.Trim()
    } catch { return $null }
}

function Get-LabProcessRecords([string]$InstallDir = '') {
    $prefix = if ($InstallDir) { $InstallDir.TrimEnd('\') + '\' } else { '' }
    $filter = "Name='FastMediaSorterCompanion.exe' OR Name='FastMediaSorter_LITE.exe' OR Name='fms-exchange-server.exe' OR Name='fms-share-worker.exe'"
    $raw = @()
    try { $raw = @(Get-CimInstance -ClassName Win32_Process -Filter $filter -ErrorAction SilentlyContinue) } catch { $raw = @() }
    $list = New-Object System.Collections.ArrayList
    foreach ($proc in $raw) {
        if (-not $proc) { continue }
        $sid = [int]$proc.SessionId
        $uid = ''
        if ($sid -gt 0) {
            try {
                $owner = Invoke-CimMethod -InputObject $proc -MethodName GetOwner -ErrorAction SilentlyContinue
                if ($owner -and $owner.ReturnValue -eq 0 -and $owner.User) {
                    $uid = if ($owner.Domain) { "$($owner.Domain)\$($owner.User)" } else { [string]$owner.User }
                }
            } catch { }
        }
        $exePath = if ($proc.ExecutablePath) { [string]$proc.ExecutablePath } else { '' }
        $inDir = if ($prefix -and $exePath) { $exePath.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) } else { $false }
        [void]$list.Add([PSCustomObject][ordered]@{
            name           = [string]$proc.Name
            pid            = [int]$proc.ProcessId
            sessionId      = $sid
            userId         = $uid
            startTime      = Format-LabTimestamp $proc.CreationDate
            executablePath = $exePath
            inInstallDir   = $inDir
        })
    }
    return @($list)
}

function Get-LabNodeSnapshot([string]$InstallDir = '', [string]$EditionHint = '') {
    $serverArp = Get-ArpEntry $script:LabServerEditionAppId
    $userArp = Get-ArpEntry $script:LabUserEditionAppId
    $edition = 'none'
    $arp = $null
    if ($EditionHint -eq 'server' -and $serverArp) { $edition = 'server'; $arp = $serverArp }
    elseif ($EditionHint -eq 'user' -and $userArp) { $edition = 'user'; $arp = $userArp }
    elseif ($serverArp) { $edition = 'server'; $arp = $serverArp }
    elseif ($userArp) { $edition = 'user'; $arp = $userArp }
    elseif ($EditionHint) { $edition = $EditionHint }

    $resolvedDir = if ($InstallDir) { $InstallDir.TrimEnd('\') } elseif ($arp -and $arp.InstallLocation) { $arp.InstallLocation } else { '' }
    $procs = @(Get-LabProcessRecords $resolvedDir)
    $procByPid = @{}
    foreach ($pr in $procs) { $procByPid[[int]$pr.pid] = $pr }

    $services = [ordered]@{}
    foreach ($svcName in $script:LabTrackedServices) {
        $svc = $null
        try { $svc = Get-CimInstance -ClassName Win32_Service -Filter "Name='$svcName'" -ErrorAction SilentlyContinue } catch { $svc = $null }
        if (-not $svc) {
            $services[$svcName] = [PSCustomObject][ordered]@{
                state      = 'NotInstalled'
                startMode  = $null
                pid        = 0
                startTime  = $null
                exeVersion = $null
            }
            continue
        }
        $svcPid = [int]$svc.ProcessId
        $svcStart = $null
        if ($svcPid -gt 0) {
            if ($procByPid.ContainsKey($svcPid)) {
                $svcStart = $procByPid[$svcPid].startTime
            } else {
                try {
                    $sp = Get-CimInstance -ClassName Win32_Process -Filter "ProcessId=$svcPid" -ErrorAction SilentlyContinue
                    if ($sp) { $svcStart = Format-LabTimestamp $sp.CreationDate }
                } catch { }
            }
        }
        $svcExe = Get-LabServiceExePath ([string]$svc.PathName)
        $services[$svcName] = [PSCustomObject][ordered]@{
            state      = [string]$svc.State
            startMode  = [string]$svc.StartMode
            pid        = $svcPid
            startTime  = $svcStart
            exeVersion = Get-FileVersionSafe $svcExe
        }
    }

    $viewerExe = Get-ViewerExe $resolvedDir
    $versions = [ordered]@{
        shareManager   = if ($resolvedDir) { Get-FileVersionSafe (Join-Path $resolvedDir 'FastMediaSorterCompanion.exe') } else { $null }
        viewer         = if ($viewerExe) { Get-FileVersionSafe $viewerExe } else { $null }
        exchangeServer = if ($resolvedDir) { Get-FileVersionSafe (Join-Path $resolvedDir 'exchange\fms-exchange-server.exe') } else { $null }
        shareWorker    = if ($resolvedDir) { Get-FileVersionSafe (Join-Path $resolvedDir 'companion\fms-share-worker.exe') } else { $null }
    }

    return [PSCustomObject][ordered]@{
        capturedAt = Format-LabTimestamp (Get-Date)
        installDir = $resolvedDir
        edition    = $edition
        components = if ($arp) { Format-LabSetupListValue $arp.SelectedComponents } else { '' }
        tasks      = if ($arp) { Format-LabSetupListValue $arp.SelectedTasks } else { '' }
        versions   = [PSCustomObject]$versions
        services   = [PSCustomObject]$services
        processes  = @($procs)
    }
}

function Wait-ServicesSettled([int]$WaitS = 10) {
    $until = (Get-Date).AddSeconds($WaitS)
    while ((Get-Date) -lt $until) {
        $pending = $false
        foreach ($svcName in $script:LabTrackedServices) {
            $svc = $null
            try { $svc = Get-CimInstance -ClassName Win32_Service -Filter "Name='$svcName'" -ErrorAction SilentlyContinue } catch { }
            if ($svc -and ($svc.State -eq 'Start Pending' -or $svc.State -eq 'Stop Pending')) { $pending = $true }
        }
        if (-not $pending) { return }
        Start-Sleep -Milliseconds 500
    }
}

function Invoke-InSession([string]$Exe, [string]$Arguments, [int]$WaitS, [string]$Level = 'Limited', [string]$UserId = '') {
    $targetUser = if ($UserId) { $UserId } else { "$env:COMPUTERNAME\$env:USERNAME" }
    $name = 'FmsLab-' + [guid]::NewGuid().ToString('N').Substring(0, 8)
    $action = if ($Arguments) { New-ScheduledTaskAction -Execute $Exe -Argument $Arguments } else { New-ScheduledTaskAction -Execute $Exe }
    $who = New-ScheduledTaskPrincipal -UserId $targetUser -LogonType Interactive -RunLevel $Level
    $set = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero)
    Register-ScheduledTask -TaskName $name -Action $action -Principal $who -Settings $set -Force | Out-Null
    try {
        Start-ScheduledTask -TaskName $name
        $until = (Get-Date).AddSeconds($WaitS)
        do { Start-Sleep -Milliseconds 300; $state = (Get-ScheduledTask -TaskName $name).State } while ($state -ne 'Ready' -and (Get-Date) -lt $until)
        if ($state -ne 'Ready') { return -1 }
        return [int](Get-ScheduledTaskInfo -TaskName $name).LastTaskResult
    } finally { Unregister-ScheduledTask -TaskName $name -Confirm:$false -ErrorAction SilentlyContinue }
}

function Start-InSessionDetached {
    param(
        [Parameter(Mandatory = $true)][string]$Exe,
        [string]$Arguments = '',
        [string]$WorkingDir = '',
        [string]$UserId = '',
        [Parameter(Mandatory = $true)][string]$ProcessName,
        [string]$InstallDir = '',
        [int]$WaitS = 12
    )
    $targetUser = if ($UserId) { $UserId } else { "$env:COMPUTERNAME\$env:USERNAME" }
    $name = 'FmsLab-Start-' + [guid]::NewGuid().ToString('N').Substring(0, 8)
    $actionParams = @{ Execute = $Exe }
    if (-not [string]::IsNullOrEmpty($Arguments)) { $actionParams['Argument'] = $Arguments }
    if (-not [string]::IsNullOrEmpty($WorkingDir)) { $actionParams['WorkingDirectory'] = $WorkingDir }
    $action = New-ScheduledTaskAction @actionParams
    $who = New-ScheduledTaskPrincipal -UserId $targetUser -LogonType Interactive -RunLevel 'Limited'
    $set = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero)
    Register-ScheduledTask -TaskName $name -Action $action -Principal $who -Settings $set -Force | Out-Null
    $found = $null
    $taskResult = $null
    $note = ''
    try {
        Start-ScheduledTask -TaskName $name
        $until = (Get-Date).AddSeconds($WaitS)
        while ((Get-Date) -lt $until) {
            Start-Sleep -Milliseconds 300
            $matches = @(Get-LabProcessRecords $InstallDir | Where-Object {
                $_.name -ieq $ProcessName -and $_.sessionId -gt 0 -and ((-not $InstallDir) -or $_.inInstallDir)
            })
            if ($matches.Count -gt 0) {
                $userMatch = @($matches | Where-Object { $_.userId -and $_.userId -ieq $targetUser })
                $found = if ($userMatch.Count -gt 0) { $userMatch[0] } else { $matches[0] }
                $note = 'running'
                break
            }
            $task = Get-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue
            if ($task -and $task.State -eq 'Ready') {
                $info = Get-ScheduledTaskInfo -TaskName $name -ErrorAction SilentlyContinue
                if ($info) {
                    $taskResult = [int]$info.LastTaskResult
                    if ($taskResult -ne 0) {
                        $note = "task-exit-$taskResult"
                        break
                    }
                }
            }
        }
        if (-not $found -and -not $note) { $note = 'process-not-observed' }
    } catch {
        $note = "start-error: $($_.Exception.Message)"
    } finally {
        Unregister-ScheduledTask -TaskName $name -Confirm:$false -ErrorAction SilentlyContinue
    }
    return [PSCustomObject][ordered]@{
        restarted  = ($null -ne $found)
        pid        = if ($found) { [int]$found.pid } else { 0 }
        sessionId  = if ($found) { [int]$found.sessionId } else { 0 }
        userId     = if ($found -and $found.userId) { [string]$found.userId } else { $targetUser }
        startTime  = if ($found) { $found.startTime } else { $null }
        taskResult = $taskResult
        note       = $note
    }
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
    if (-not (Test-Path -LiteralPath $setup) -or -not (Test-Path -LiteralPath "$setup.sha256")) {
        'INSTALL missing-setup-or-sha256'
        exit 1
    }
    $want = (Get-Content -LiteralPath "$setup.sha256" -Raw).Trim().Split(' ')[0]
    if ($want -ne (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash) { 'INSTALL sha256-differs'; exit 1 }

    $productName = ''
    try { $productName = [string](Get-Item -LiteralPath $setup).VersionInfo.ProductName } catch { $productName = '' }
    $serverArp = Get-ArpEntry $script:LabServerEditionAppId
    $userArp = Get-ArpEntry $script:LabUserEditionAppId
    $stamp = (Get-Date).ToString('yyyyMMdd-HHmmss')
    $logPrefix = if (Test-LabServerSetup $Install $productName) { 'server-install' } else { 'install' }
    $logPath = Join-Path $Folder "setup\$logPrefix-$stamp.log"

    $plan = Resolve-LabInstallPlan -SetupFileName $Install -ProductName $productName -LogPath $logPath -ServerArpEntry $serverArp -UserArpEntry $userArp
    $targetApp = if ($plan.edition -eq 'server' -and $serverArp -and $serverArp.InstallLocation) {
        $serverArp.InstallLocation
    } elseif ($plan.edition -eq 'user' -and $userArp -and $userArp.InstallLocation) {
        $userArp.InstallLocation
    } else {
        $app
    }

    $beforeSnap = Get-LabNodeSnapshot $targetApp $plan.edition
    $fallbackUser = "$env:COMPUTERNAME\$env:USERNAME"
    $sessionsToRestore = @(Select-LabDesktopSessionsToRestore -Processes $beforeSnap.processes -InstallDir $targetApp -FallbackUser $fallbackUser)

    $planOut = [PSCustomObject][ordered]@{
        edition           = $plan.edition
        setupFile         = $Install
        installDir        = $targetApp
        serverArpPresent  = ($null -ne $serverArp)
        userArpPresent    = ($null -ne $userArp)
        components        = $plan.components
        tasks             = $plan.tasks
        arguments         = @($plan.arguments)
        logPath           = $plan.logPath
        refused           = $plan.refused
        refusalCode       = $plan.refusalCode
        refusalDetail     = $plan.refusalDetail
        sessionsToRestore = @($sessionsToRestore)
    }
    'INSTALL plan ' + ($planOut | ConvertTo-Json -Depth 10 -Compress)
    'INSTALL before ' + ($beforeSnap | ConvertTo-Json -Depth 10 -Compress)

    if ($plan.refused) {
        "INSTALL refused $($plan.refusalCode) $($plan.refusalDetail)"
        exit 12
    }

    # The viewer is closed by its own command in each desktop session; a running copy that stays (an open question) is left alone.
    $viewerSessions = @($sessionsToRestore | Where-Object { $_.program -eq 'viewer' })
    if ($viewerSessions.Count -gt 0) {
        $viewerBefore = Get-ViewerExe $targetApp
        if ($viewerBefore) {
            $quitUsers = @($viewerSessions | ForEach-Object { $_.userId } | Select-Object -Unique)
            foreach ($qu in $quitUsers) {
                [void](Invoke-InSession $viewerBefore 'quit' 20 'Highest' $qu)
            }
        }
        $waitUntil = (Get-Date).AddSeconds(5)
        while ((Get-Date) -lt $waitUntil) {
            $stillViewer = @(Get-LabProcessRecords $targetApp | Where-Object { $_.name -ieq 'FastMediaSorter_LITE.exe' -and $_.sessionId -gt 0 -and ((-not $targetApp) -or $_.inInstallDir) })
            if ($stillViewer.Count -eq 0) { break }
            Start-Sleep -Milliseconds 500
        }
        $remainingViewer = @(Get-LabProcessRecords $targetApp | Where-Object { $_.name -ieq 'FastMediaSorter_LITE.exe' -and $_.sessionId -gt 0 -and ((-not $targetApp) -or $_.inInstallDir) })
        if ($remainingViewer.Count -gt 0) { 'INSTALL viewer-busy'; exit 11 }
    }

    $sw = [Diagnostics.Stopwatch]::StartNew()
    $p = Start-Process -FilePath $setup -ArgumentList $plan.arguments -PassThru -Wait
    $sw.Stop()
    "INSTALL exit $($p.ExitCode)"
    "INSTALL elapsedS $([int][Math]::Round($sw.Elapsed.TotalSeconds))"
    if ($p.ExitCode -ne 0) { exit 1 }

    $afterArp = if ($plan.edition -eq 'server') { Get-ArpEntry $script:LabServerEditionAppId } else { Get-ArpEntry $script:LabUserEditionAppId }
    $app = if ($afterArp -and $afterArp.InstallLocation) { $afterArp.InstallLocation } else { Get-InstallFolder }

    $viewerAfter = Get-ViewerExe $app
    $launchPlan = @(Get-LabRestoreLaunchPlan -Sessions $sessionsToRestore -InstallDir $app -ViewerExe $viewerAfter)
    $restored = New-Object System.Collections.ArrayList
    foreach ($item in $launchPlan) {
        if ($item.skipReason -or (-not (Test-Path -LiteralPath $item.exe))) {
            $why = if ($item.skipReason) { $item.skipReason } else { 'exe-missing' }
            [void]$restored.Add([PSCustomObject][ordered]@{
                program   = $item.program
                sessionId = $item.sessionId
                userId    = $item.userId
                exe       = $item.exe
                arguments = $item.arguments
                restarted = $false
                pid       = 0
                startTime = $null
                note      = $why
            })
            continue
        }
        $r = Start-InSessionDetached -Exe $item.exe -Arguments $item.arguments -WorkingDir $app -UserId $item.userId -ProcessName $item.processName -InstallDir $app -WaitS 12
        [void]$restored.Add([PSCustomObject][ordered]@{
            program   = $item.program
            sessionId = if ($r.sessionId -gt 0) { $r.sessionId } else { $item.sessionId }
            userId    = $r.userId
            exe       = $item.exe
            arguments = $item.arguments
            restarted = [bool]$r.restarted
            pid       = [int]$r.pid
            startTime = $r.startTime
            note      = $r.note
        })
    }
    'INSTALL restored ' + (ConvertTo-Json -InputObject @($restored) -Depth 8 -Compress)

    Wait-ServicesSettled 10
    $afterSnap = Get-LabNodeSnapshot $app $plan.edition
    'INSTALL after ' + ($afterSnap | ConvertTo-Json -Depth 10 -Compress)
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

$commandsByExe = @{}
function Get-CommandsFor([string]$TargetExe) {
    if ($commandsByExe.ContainsKey($TargetExe)) { return , $commandsByExe[$TargetExe] }
    $known = Join-Path $run 'commands.json'
    Remove-Item -LiteralPath $known -Force -ErrorAction SilentlyContinue
    # `commands` answers in its own process and needs no desktop session.
    Start-Process $TargetExe -ArgumentList 'commands --json' -RedirectStandardOutput $known -Wait
    $loaded = @()
    try { $loaded = @(([IO.File]::ReadAllText($known, [Text.Encoding]::UTF8) | ConvertFrom-Json).commands) } catch { }
    Remove-Item -LiteralPath $known -Force -ErrorAction SilentlyContinue
    $commandsByExe[$TargetExe] = $loaded
    return , $loaded
}

foreach ($step in $list) {
    $prog = if ($step.PSObject.Properties['program'] -and $step.program) { [string]$step.program } else { 'share-manager' }
    $targetExe = if ($prog -eq 'viewer') { Get-ViewerExe $app } else { $exe }
    if (-not $targetExe) {
        'STEP ' + (New-Object PSObject -Property @{ program = $prog; args = $step.args; exit = 11; reason = 'not-installed'; message = 'viewer executable not found' } | ConvertTo-Json -Compress)
        continue
    }
    $commands = Get-CommandsFor $targetExe
    if ($commands.Count -eq 0) {
        if ($prog -eq 'share-manager') { 'NODE no-command-list'; exit 11 }
        'STEP ' + (New-Object PSObject -Property @{ program = $prog; args = $step.args; exit = 11; reason = 'not-installed'; message = 'no command list' } | ConvertTo-Json -Compress)
        continue
    }
    $verb = @($commands | Where-Object { ($step.args + ' ').StartsWith($_.name + ' ') } | Sort-Object { $_.name.Length } -Descending)[0]
    if (-not $verb) {
        $miss = @{ args = $step.args; exit = 10; data = 'this build has no such command' }
        if ($prog -eq 'viewer') { $miss['program'] = $prog }
        'STEP ' + (New-Object PSObject -Property $miss | ConvertTo-Json -Compress)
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
        if ($takesJson) { $said = Invoke-Asking $targetExe ($line + ' --json') ([int]$step.waitS); $code = if ($said) { $said.exit } else { -1 } }
        else { $code = Invoke-InSession $targetExe $line ([int]$step.waitS) }
        $data = $null
        if (Test-Path -LiteralPath $result) { $data = [IO.File]::ReadAllText($result, [Text.Encoding]::UTF8) | ConvertFrom-Json }
        $out = @{ args = $step.args; exit = $code; data = $data; reason = $said.answer.reason; message = $said.answer.message }
        if ($prog -eq 'viewer') { $out['program'] = $prog }
        'STEP ' + (New-Object PSObject -Property $out | ConvertTo-Json -Depth 16 -Compress)
    } finally { Remove-Item -LiteralPath $result, $secret, $wordFile -Force -ErrorAction SilentlyContinue }
}
exit 0
