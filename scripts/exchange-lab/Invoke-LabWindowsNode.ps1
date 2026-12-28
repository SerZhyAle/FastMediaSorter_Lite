<#
.SYNOPSIS
    Prepares and drives one Windows PC of the exchange lab over SSH, with no hand on that PC: installs a local build
    (User edition or Server edition), signs the Share Manager (and viewer) in to the lab account, turns on what lets it
    take commands, and grants the lab's devices.

.DESCRIPTION
    The outer control layer of the lab (README.md, "Two control layers"). Address, SSH user and key, the account and its
    secret come from the local node map; nothing of them is printed or enters the repository. Everything on the PC is done
    by the Share Manager's and viewer's own command lines (FMSWIN-0746, FMSWIN-0747, FMSWIN-0876: `setup ..`,
    `exchange sign-in`), run in the signed-in desktop session by lib\LabNodeRemote.ps1. The secret travels on standard
    input and is a file on the PC only while the sign-in runs.

    -Action Status    the installed version, `exchange status` and `setup status`
    -Action Install   copies -SetupFile (with its .sha256) into <lab folder>\setup and installs it silently.
                      For Server edition setups (`*-server-setup.exe`, AppId {A9F3C61B-..}), omits `/ALLUSERS`,
                      preserves installed `Inno Setup: Selected Components` and `Selected Tasks` from ARP via
                      `/COMPONENTS=..` and `/TASKS=..`, and refuses (never `/MIGRATEFROMUSER`) when a User edition
                      key {7371E7F1-..}_is1 exists in HKLM or HKCU. Remembers desktop sessions running the Share
                      Manager and/or viewer before setup and restarts them afterwards via one-shot interactive
                      scheduled tasks (`FastMediaSorterCompanion.exe --tray`, viewer exe), printing before/after
                      versions, service states (`FastMediaSorterExchangeServer`, `FastMediaSorterCompanionSFTP`),
                      and process start times, and fails the verdict if a recorded component or task disappears.
    -Action Prepare   `setup allow-commands on`, `setup listen on`, then `exchange sign-in` with the map's account
    -Action Grant     `setup grant` for every -Grant row, the device found by its name in `setup status`
    -Action Command   one command line as it is given in -Line (Share Manager by default, or -Program Viewer)
    -Program          Auto (default: ShareManager + Viewer when node lists fms-win-viewer for Status/Prepare/Grant;
                      ShareManager alone for Command), Both, ShareManager, or Viewer
    -SelfTest         offline fixture checks for Server/User install planning, ARP component/task forwarding,
                      User-edition refusal, desktop session restore, service binary path parsing, and install
                      summary/verdict classification (no SSH, no network, no private node map)

    -Grant takes rows "device name|class|ask" or "..|always", several in ONE string with commas between them (pwsh -File
    hands a PowerShell list over as separate words; a stray word is an error here, never dropped). No class is granted
    that a row does not name.

.NOTES
    Only accounts whose id begins with lab- are accepted: the owner's own account never enters the lab. Prepare never
    replaces an account that is already there: a PC signed in elsewhere is a failure to look at, not to overwrite.

    Exit codes (CHECK-VERDICT): 0 every step exited 0 (or -SelfTest passed); 1 a step was refused or failed (its exit
    code and reason are printed); 2 could not verify - no node map, no such node, no SSH, the program is not installed.
#>
[CmdletBinding(PositionalBinding = $false, DefaultParameterSetName = 'Node')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Node')][string]$Node,
    [Parameter(ParameterSetName = 'Node')][ValidateSet('Status', 'Install', 'Prepare', 'Grant', 'Command')][string]$Action = 'Status',
    [Parameter(ParameterSetName = 'Node')][string]$SetupFile = '',
    [Parameter(ParameterSetName = 'Node')][string]$Account = 'lab-main',
    [Parameter(ParameterSetName = 'Node')][string[]]$Grant = @(),
    [Parameter(ParameterSetName = 'Node')][string]$Line = '',
    [Parameter(ParameterSetName = 'Node')][ValidateSet('Auto', 'Both', 'ShareManager', 'Viewer')][string]$Program = 'Auto',
    [Parameter(ParameterSetName = 'Node')][string]$LabRoot = '',
    [Parameter(Mandatory, ParameterSetName = 'SelfTest')][switch]$SelfTest
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $repoRoot 'scripts\lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\Lab.ps1')
$me = 'Invoke-LabWindowsNode'
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict $me 2 'the run itself failed' }

function Format-LabValueOrAbsent($Value) {
    if ($null -eq $Value -or [string]::IsNullOrWhiteSpace([string]$Value)) { return 'absent' }
    return ([string]$Value).Trim()
}

function Split-LabSelectionTokens([string]$Value) {
    if ([string]::IsNullOrWhiteSpace($Value)) { return @() }
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $list = [Collections.Generic.List[string]]::new()
    foreach ($part in ($Value -split ',')) {
        $trimmed = $part.Trim()
        if ($trimmed -and $seen.Add($trimmed)) { $list.Add($trimmed) }
    }
    return $list.ToArray()
}

function Find-LabDroppedSelectionTokens([string]$BeforeValue, [string]$AfterValue) {
    $beforeTokens = @(Split-LabSelectionTokens $BeforeValue)
    if ($beforeTokens.Count -eq 0) { return @() }
    $afterSet = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($token in @(Split-LabSelectionTokens $AfterValue)) { [void]$afterSet.Add($token) }
    $dropped = [Collections.Generic.List[string]]::new()
    foreach ($token in $beforeTokens) {
        if (-not $afterSet.Contains($token)) { $dropped.Add($token) }
    }
    return $dropped.ToArray()
}

function Format-LabServiceBrief($Svc) {
    if ($null -eq $Svc -or -not $Svc.PSObject.Properties['state'] -or $Svc.state -eq 'NotInstalled') { return 'NotInstalled' }
    $pidPart = if ($Svc.PSObject.Properties['pid'] -and [int]$Svc.pid -gt 0) { "pid=$($Svc.pid)" } else { 'pid=-' }
    $startPart = if ($Svc.PSObject.Properties['startTime'] -and $Svc.startTime) { "started=$($Svc.startTime)" } else { 'started=-' }
    $exePart = if ($Svc.PSObject.Properties['exeVersion'] -and $Svc.exeVersion) { "exe=$($Svc.exeVersion)" } else { 'exe=-' }
    return "$($Svc.state) ($pidPart, $startPart, $exePart)"
}

function Format-LabInstallOutput {
    param(
        [string[]]$Lines = @(),
        [string]$NodeName = ''
    )
    $plan = $null
    $before = $null
    $after = $null
    $restored = @()
    $hasRestored = $false
    $installExit = $null
    $elapsedS = $null
    $refusedLine = ''
    $errorLines = [Collections.Generic.List[string]]::new()
    $otherLines = [Collections.Generic.List[string]]::new()
    $nodeVersion = ''
    $sawInstallLine = $false

    foreach ($raw in @($Lines)) {
        if ([string]::IsNullOrWhiteSpace($raw)) { continue }
        $l = $raw.Trim()
        if ($l.StartsWith('INSTALL plan ')) {
            $sawInstallLine = $true
            try { $plan = $l.Substring(13) | ConvertFrom-Json } catch { $otherLines.Add($l) }
        } elseif ($l.StartsWith('INSTALL before ')) {
            $sawInstallLine = $true
            try { $before = $l.Substring(15) | ConvertFrom-Json } catch { $otherLines.Add($l) }
        } elseif ($l.StartsWith('INSTALL after ')) {
            $sawInstallLine = $true
            try { $after = $l.Substring(14) | ConvertFrom-Json } catch { $otherLines.Add($l) }
        } elseif ($l.StartsWith('INSTALL restored ')) {
            $sawInstallLine = $true
            $hasRestored = $true
            try {
                $parsed = $l.Substring(17) | ConvertFrom-Json
                $restored = if ($null -eq $parsed) { @() } else { @($parsed) }
            } catch { $otherLines.Add($l) }
        } elseif ($l -match '^INSTALL exit (-?\d+)$') {
            $sawInstallLine = $true
            $installExit = [int]$Matches[1]
        } elseif ($l -match '^INSTALL elapsedS (\d+)$') {
            $sawInstallLine = $true
            $elapsedS = [int]$Matches[1]
        } elseif ($l.StartsWith('INSTALL refused ')) {
            $sawInstallLine = $true
            $refusedLine = $l.Substring(8)
        } elseif ($l.StartsWith('INSTALL ')) {
            $sawInstallLine = $true
            $errorLines.Add($l.Substring(8))
        } elseif ($l.StartsWith('NODE version ')) {
            $nodeVersion = $l.Substring(13).Trim()
        } else {
            $otherLines.Add($l)
        }
    }

    $out = [Collections.Generic.List[string]]::new()
    $droppedComponents = @()
    $droppedTasks = @()
    $droppedParts = @()
    if ($plan) {
        $dirShown = Format-LabValueOrAbsent $plan.installDir
        $out.Add("install: edition=$($plan.edition) setup=$($plan.setupFile) dir=$dirShown")
        if ($plan.edition -eq 'server') {
            $compShown = if ($plan.components) { $plan.components } else { '<default>' }
            $taskShown = if ($plan.tasks) { $plan.tasks } else { '<default/none>' }
            $out.Add("server arp: components=$compShown tasks=$taskShown")
        }
        if ($plan.logPath) { $out.Add("setup log: $($plan.logPath)") }
    }
    if ($refusedLine) { $out.Add("REFUSED: $refusedLine") }
    foreach ($e in $errorLines) { $out.Add("ERROR: $e") }
    if ($null -ne $installExit) {
        $dur = if ($null -ne $elapsedS) { " (${elapsedS}s)" } else { '' }
        $out.Add("setup exit: $installExit$dur")
    }

    if ($before -or $after) {
        $verPairs = @(
            @{ Label = 'Share Manager'; Prop = 'shareManager' },
            @{ Label = 'Viewer'; Prop = 'viewer' },
            @{ Label = 'fms-exchange-server.exe'; Prop = 'exchangeServer' },
            @{ Label = 'fms-share-worker.exe'; Prop = 'shareWorker' }
        )
        foreach ($vp in $verPairs) {
            $bv = if ($before -and $before.versions) { Format-LabValueOrAbsent $before.versions.($vp.Prop) } else { 'absent' }
            if ($after -and $after.versions) {
                $av = Format-LabValueOrAbsent $after.versions.($vp.Prop)
                $out.Add("version $($vp.Label): $bv -> $av")
            } else {
                $out.Add("version $($vp.Label) (before): $bv")
            }
        }
        foreach ($svcName in @('FastMediaSorterExchangeServer', 'FastMediaSorterCompanionSFTP')) {
            $bs = if ($before -and $before.services) { Format-LabServiceBrief $before.services.$svcName } else { 'NotInstalled' }
            if ($after -and $after.services) {
                $as = Format-LabServiceBrief $after.services.$svcName
                $out.Add("service ${svcName}: $bs -> $as")
            } else {
                $out.Add("service ${svcName} (before): $bs")
            }
        }
        if ($before -and $after) {
            $beforeEdition = if ($before.PSObject.Properties['edition'] -and $before.edition) { [string]$before.edition } else { '' }
            $afterEdition = if ($after.PSObject.Properties['edition'] -and $after.edition) { [string]$after.edition } else { '' }
            $sameEdition = (-not $beforeEdition) -or (-not $afterEdition) -or ($beforeEdition -ieq $afterEdition)
            if ($sameEdition -and $beforeEdition -ine 'none') {
                $beforeComp = if ($before.PSObject.Properties['components']) { [string]$before.components } else { '' }
                $afterComp = if ($after.PSObject.Properties['components']) { [string]$after.components } else { '' }
                $beforeTasks = if ($before.PSObject.Properties['tasks']) { [string]$before.tasks } else { '' }
                $afterTasks = if ($after.PSObject.Properties['tasks']) { [string]$after.tasks } else { '' }
                $droppedComponents = @(Find-LabDroppedSelectionTokens $beforeComp $afterComp)
                $droppedTasks = @(Find-LabDroppedSelectionTokens $beforeTasks $afterTasks)
            }
        }
        if ($droppedComponents.Count -gt 0) { $droppedParts += "components=$($droppedComponents -join ',')" }
        if ($droppedTasks.Count -gt 0) { $droppedParts += "tasks=$($droppedTasks -join ',')" }
        if ($before -and $after -and ($before.edition -eq 'server' -or $after.edition -eq 'server' -or $droppedParts.Count -gt 0)) {
            $out.Add("components: $(Format-LabValueOrAbsent $before.components) -> $(Format-LabValueOrAbsent $after.components)")
            $out.Add("tasks: $(Format-LabValueOrAbsent $before.tasks) -> $(Format-LabValueOrAbsent $after.tasks)")
        }
        if ($droppedParts.Count -gt 0) {
            $out.Add("ERROR: recorded selection dropped: $($droppedParts -join '; ')")
        }
        foreach ($p in @($before.processes | Where-Object { $_ -and ($_.inInstallDir -or $_.sessionId -eq 0) })) {
            $u = if ($p.userId) { " user=$($p.userId)" } else { '' }
            $out.Add("process before: $($p.name) pid=$($p.pid) session=$($p.sessionId)$u started=$(Format-LabValueOrAbsent $p.startTime)")
        }
    }

    $failedRestores = @()
    if ($hasRestored) {
        if ($restored.Count -eq 0) {
            $out.Add('sessions restored: none (no Share Manager or viewer desktop session was running before setup)')
        } else {
            foreach ($r in $restored) {
                $argTag = if ($r.arguments) { " $($r.arguments)" } else { '' }
                if ($r.restarted) {
                    $out.Add("session restored: $($r.program) session $($r.sessionId) ($($r.userId))$argTag -> started (pid=$($r.pid), started=$(Format-LabValueOrAbsent $r.startTime))")
                } else {
                    $failedRestores += "$($r.program) session $($r.sessionId) ($($r.userId)): $($r.note)"
                    $out.Add("session restored: $($r.program) session $($r.sessionId) ($($r.userId))$argTag -> FAILED ($($r.note))")
                }
            }
        }
    }

    if ($after) {
        foreach ($p in @($after.processes | Where-Object { $_ -and ($_.inInstallDir -or $_.sessionId -eq 0) })) {
            $u = if ($p.userId) { " user=$($p.userId)" } else { '' }
            $out.Add("process after: $($p.name) pid=$($p.pid) session=$($p.sessionId)$u started=$(Format-LabValueOrAbsent $p.startTime)")
        }
    }
    if ($nodeVersion) { $out.Add("NODE version $nodeVersion") }
    foreach ($o in $otherLines) { $out.Add($o) }

    $exitCode = 0
    $reason = if ($plan) { "$NodeName, Install ($($plan.edition))" } else { "$NodeName, Install" }
    if (-not $sawInstallLine -and -not $nodeVersion) {
        $exitCode = 2
        $reason = "$NodeName did not answer, or the Share Manager is not installed there"
    } elseif ($refusedLine) {
        $exitCode = 1
        $reason = $refusedLine
    } elseif ($errorLines.Count -gt 0) {
        $exitCode = 1
        $reason = ($errorLines -join '; ')
    } elseif ($null -eq $installExit -or $installExit -ne 0) {
        $exitCode = 1
        $reason = "setup exited $(if ($null -eq $installExit) { 'without status' } else { $installExit })"
    } elseif ($failedRestores.Count -gt 0) {
        $exitCode = 1
        $reason = "desktop session restore failed: $($failedRestores -join '; ')"
    } elseif ($droppedParts.Count -gt 0) {
        $exitCode = 1
        $reason = "recorded selection dropped: $($droppedParts -join '; ')"
    } elseif (-not $nodeVersion) {
        $exitCode = 2
        $reason = "setup finished, but Share Manager was not found on $NodeName"
    }

    return [PSCustomObject][ordered]@{
        exitCode = $exitCode
        reason   = $reason
        lines    = @($out)
    }
}

if ($SelfTest) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    Write-Subject $me 'offline fixture self-test for Server/User install planning, session restore, and before/after reporting'
    . (Join-Path $PSScriptRoot 'lib\LabNodeRemote.ps1') -LibraryOnly
    $fails = [Collections.Generic.List[string]]::new()
    $checks = 0
    function Assert-True([string]$Label, [bool]$Condition, [string]$Detail = '') {
        $script:checks++
        if (-not $Condition) { $fails.Add("${Label}: $Detail") }
    }

    # 1. Server vs User setup detection
    Assert-True 'detect-server-name' (Test-LabServerSetup 'FastMediaSorter-26.12.16.1200-windows-x64-server-setup.exe') 'server filename not detected'
    Assert-True 'detect-server-product' (Test-LabServerSetup 'custom-renamed.exe' 'Fast Media Sorter & Sharing: Folder Share Server') 'server ProductName not detected'
    Assert-True 'detect-user-name' (-not (Test-LabServerSetup 'FastMediaSorter-26.12.16.1200-windows-x64-setup.exe' 'Fast Media Sorter & Sharing for Windows')) 'user setup misclassified as server'

    # 2. Server upgrade preserves ARP components & tasks, omits /ALLUSERS and /MIGRATEFROMUSER
    $srvArp = [PSCustomObject]@{
        RegistryPath       = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{A9F3C61B-4D2E-4F58-9C7A-1E6B0D3F82A4}_is1'
        InstallLocation    = 'C:\Program Files\FastMediaSorter_Server'
        SelectedComponents = 'server,filedo,viewer,viewer\codecs,viewer\pdf,viewer\ocr,exchange'
        SelectedTasks      = 'openmanager,exchangeservice'
        HasSelectedTasks   = $true
    }
    $pSrv = Resolve-LabInstallPlan -SetupFileName 'FastMediaSorter-26.12.16.1200-windows-x64-server-setup.exe' -LogPath 'C:\ExchangeLab\setup\server-install-20261216-120000.log' -ServerArpEntry $srvArp -UserArpEntry $null
    Assert-True 'srv-upgrade-edition' ($pSrv.edition -eq 'server' -and -not $pSrv.refused) "edition=$($pSrv.edition) refused=$($pSrv.refused)"
    Assert-True 'srv-upgrade-no-allusers' ($pSrv.arguments -notcontains '/ALLUSERS') "unexpected /ALLUSERS: $($pSrv.arguments -join ' ')"
    Assert-True 'srv-upgrade-no-migrate' (@($pSrv.arguments | Where-Object { $_ -like '*MIGRATEFROMUSER*' }).Count -eq 0) 'unexpected /MIGRATEFROMUSER'
    Assert-True 'srv-upgrade-components' ($pSrv.arguments -contains '/COMPONENTS="server,filedo,viewer,viewer\codecs,viewer\pdf,viewer\ocr,exchange"') "args=$($pSrv.arguments -join ' ')"
    Assert-True 'srv-upgrade-tasks' ($pSrv.arguments -contains '/TASKS="openmanager,exchangeservice"') "args=$($pSrv.arguments -join ' ')"
    Assert-True 'srv-upgrade-log' ($pSrv.arguments -contains '/LOG="C:\ExchangeLab\setup\server-install-20261216-120000.log"') "args=$($pSrv.arguments -join ' ')"

    # 3. Server upgrade with explicitly empty Selected Tasks passes /TASKS=""; fresh Server omits both
    $srvEmptyTasks = [PSCustomObject]@{ SelectedComponents = 'server,filedo'; SelectedTasks = ''; HasSelectedTasks = $true }
    $pSrvEmpty = Resolve-LabInstallPlan -SetupFileName 'FastMediaSorter-26.12.16.1200-windows-x64-server-setup.exe' -LogPath 'C:\ExchangeLab\setup\s.log' -ServerArpEntry $srvEmptyTasks
    Assert-True 'srv-empty-tasks' ($pSrvEmpty.arguments -contains '/TASKS=""') "args=$($pSrvEmpty.arguments -join ' ')"
    $pSrvFresh = Resolve-LabInstallPlan -SetupFileName 'FastMediaSorter-26.12.16.1200-windows-x64-server-setup.exe' -LogPath 'C:\ExchangeLab\setup\s.log'
    Assert-True 'srv-fresh-no-comp-or-tasks' (@($pSrvFresh.arguments | Where-Object { $_ -like '/COMPONENTS=*' -or $_ -like '/TASKS=*' -or $_ -eq '/ALLUSERS' }).Count -eq 0) "args=$($pSrvFresh.arguments -join ' ')"

    # 4. Server setup refuses when User edition ARP key exists in HKLM or HKCU
    foreach ($hive in @('HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{7371E7F1-B8A8-4786-8173-5F5B2B6E6AC9}_is1', 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{7371E7F1-B8A8-4786-8173-5F5B2B6E6AC9}_is1')) {
        $usrArp = [PSCustomObject]@{ RegistryPath = $hive; InstallLocation = 'C:\Program Files\FastMediaSorter_LITE' }
        $pRef = Resolve-LabInstallPlan -SetupFileName 'FastMediaSorter-26.12.16.1200-windows-x64-server-setup.exe' -LogPath 'C:\ExchangeLab\setup\s.log' -ServerArpEntry $srvArp -UserArpEntry $usrArp
        Assert-True "srv-refuse-$($hive.Substring(0,4))" ($pRef.refused -and $pRef.refusalCode -eq 'user-edition-present' -and $pRef.refusalDetail -eq $hive -and $pRef.arguments.Count -eq 0) "refused=$($pRef.refused) code=$($pRef.refusalCode)"
    }

    # 5. User setup keeps /ALLUSERS and is not refused by User ARP
    $pUsr = Resolve-LabInstallPlan -SetupFileName 'FastMediaSorter-26.12.16.1200-windows-x64-setup.exe' -LogPath 'C:\ExchangeLab\setup\u.log' -UserArpEntry ([PSCustomObject]@{ RegistryPath = 'HKLM:\..\{7371E7F1-B8A8-4786-8173-5F5B2B6E6AC9}_is1' })
    Assert-True 'user-setup-allusers' ($pUsr.edition -eq 'user' -and -not $pUsr.refused -and ($pUsr.arguments -contains '/ALLUSERS')) "args=$($pUsr.arguments -join ' ')"

    # 6. Desktop session selection filters Session 0 and unrelated leftover folder, keeps Share Manager (--tray) and Viewer
    $mockProcs = @(
        [PSCustomObject]@{ name = 'FastMediaSorterCompanion.exe'; pid = 101; sessionId = 2; userId = 'W25\Owner'; startTime = '2026-12-15T10:00:00+02:00'; executablePath = 'C:\Program Files\FastMediaSorter_Server\FastMediaSorterCompanion.exe' },
        [PSCustomObject]@{ name = 'FastMediaSorter_LITE.exe'; pid = 102; sessionId = 2; userId = 'W25\Owner'; startTime = '2026-12-15T10:05:00+02:00'; executablePath = 'C:\Program Files\FastMediaSorter_Server\FastMediaSorter_LITE.exe' },
        [PSCustomObject]@{ name = 'FastMediaSorterCompanion.exe'; pid = 103; sessionId = 0; userId = ''; startTime = '2026-12-15T09:00:00+02:00'; executablePath = 'C:\Program Files\FastMediaSorter_Server\FastMediaSorterCompanion.exe' },
        [PSCustomObject]@{ name = 'FastMediaSorterCompanion.exe'; pid = 104; sessionId = 2; userId = 'W25\Owner'; startTime = '2026-12-15T09:01:00+02:00'; executablePath = 'C:\Program Files\FastMediaSorter_LITE\FastMediaSorterCompanion.exe' },
        [PSCustomObject]@{ name = 'fms-exchange-server.exe'; pid = 105; sessionId = 0; userId = ''; startTime = '2026-12-15T08:00:00+02:00'; executablePath = 'C:\ProgramData\FastMediaSorterExchange\bin\fms-exchange-server.exe' },
        [PSCustomObject]@{ name = 'FastMediaSorterCompanion.exe'; pid = 106; sessionId = 3; userId = ''; startTime = '2026-12-15T10:10:00+02:00'; executablePath = 'C:\Program Files\FastMediaSorter_Server\FastMediaSorterCompanion.exe' }
    )
    $selected = @(Select-LabDesktopSessionsToRestore -Processes $mockProcs -InstallDir 'C:\Program Files\FastMediaSorter_Server' -FallbackUser 'W25\LabAdmin')
    Assert-True 'sessions-count' ($selected.Count -eq 3) "count=$($selected.Count)"
    Assert-True 'sessions-sm-tray' ($selected[0].program -eq 'share-manager' -and $selected[0].sessionId -eq 2 -and $selected[0].userId -eq 'W25\Owner' -and $selected[0].arguments -eq '--tray') "first=$($selected[0] | ConvertTo-Json -Compress)"
    Assert-True 'sessions-fallback-user' ($selected[1].program -eq 'share-manager' -and $selected[1].sessionId -eq 3 -and $selected[1].userId -eq 'W25\LabAdmin') "second=$($selected[1] | ConvertTo-Json -Compress)"
    Assert-True 'sessions-viewer' ($selected[2].program -eq 'viewer' -and $selected[2].sessionId -eq 2 -and $selected[2].arguments -eq '') "third=$($selected[2] | ConvertTo-Json -Compress)"
    $emptyWhenFresh = @(Select-LabDesktopSessionsToRestore -Processes $mockProcs -InstallDir '' -FallbackUser 'W25\LabAdmin')
    Assert-True 'sessions-fresh-empty' ($emptyWhenFresh.Count -eq 0) "freshCount=$($emptyWhenFresh.Count)"

    # 7. Restore launch plan maps executables and flags missing viewer
    $launchPlan = @(Get-LabRestoreLaunchPlan -Sessions $selected -InstallDir 'C:\Program Files\FastMediaSorter_Server' -ViewerExe '')
    Assert-True 'launch-plan-count' ($launchPlan.Count -eq 3) "count=$($launchPlan.Count)"
    Assert-True 'launch-plan-sm-exe' ($launchPlan[0].exe -eq 'C:\Program Files\FastMediaSorter_Server\FastMediaSorterCompanion.exe' -and $launchPlan[0].arguments -eq '--tray' -and -not $launchPlan[0].skipReason) 'sm launch plan mismatch'
    Assert-True 'launch-plan-viewer-missing' ($launchPlan[2].program -eq 'viewer' -and $launchPlan[2].skipReason -eq 'exe-missing') "viewer skipReason=$($launchPlan[2].skipReason)"

    # 8. Service executable path extraction
    Assert-True 'svc-path-quoted' ((Get-LabServiceExePath '"C:\ProgramData\FastMediaSorterExchange\bin\fms-exchange-server.exe" --service --data "C:\ProgramData\FastMediaSorterExchange"') -eq 'C:\ProgramData\FastMediaSorterExchange\bin\fms-exchange-server.exe') 'quoted service path failed'
    Assert-True 'svc-path-unquoted' ((Get-LabServiceExePath 'C:\ProgramData\FastMediaSorterCompanion\bin\fms-share-worker.exe --service') -eq 'C:\ProgramData\FastMediaSorterCompanion\bin\fms-share-worker.exe') 'unquoted service path failed'

    # 9. Orchestrator formatting & verdict classification
    $okLines = @(
        ('INSTALL plan ' + (@{ edition = 'server'; setupFile = 'FastMediaSorter-26.12.14.1429-windows-x64-server-setup.exe'; installDir = 'C:\Program Files\FastMediaSorter_Server'; components = 'server,filedo,viewer,exchange'; tasks = 'openmanager,exchangeservice'; logPath = 'C:\ExchangeLab\setup\server-install-20261216-023238.log' } | ConvertTo-Json -Compress))
        ('INSTALL before ' + (@{ edition = 'server'; components = 'server,filedo,viewer,exchange'; tasks = 'openmanager,exchangeservice'; versions = @{ shareManager = '26.12.14.0955'; viewer = '26.12.14.0955'; exchangeServer = '26.12.14.0955'; shareWorker = '26.12.14.0955' }; services = @{ FastMediaSorterExchangeServer = @{ state = 'Running'; pid = 1001; startTime = '2026-12-14T10:00:00+02:00'; exeVersion = '26.12.14.0955' }; FastMediaSorterCompanionSFTP = @{ state = 'Running'; pid = 1002; startTime = '2026-12-14T10:00:01+02:00'; exeVersion = '26.12.14.0955' } }; processes = @(@{ name = 'FastMediaSorterCompanion.exe'; pid = 2001; sessionId = 2; userId = 'W25\Owner'; startTime = '2026-12-14T10:01:00+02:00'; inInstallDir = $true }) } | ConvertTo-Json -Depth 8 -Compress))
        'INSTALL exit 0'
        'INSTALL elapsedS 60'
        ('INSTALL restored ' + (ConvertTo-Json -InputObject @(@{ program = 'share-manager'; sessionId = 2; userId = 'W25\Owner'; arguments = '--tray'; restarted = $true; pid = 3001; startTime = '2026-12-16T02:33:40+02:00'; note = 'running' }) -Compress))
        ('INSTALL after ' + (@{ edition = 'server'; components = 'server,filedo,viewer,exchange'; tasks = 'openmanager,exchangeservice'; versions = @{ shareManager = '26.12.14.1429'; viewer = '26.12.14.1429'; exchangeServer = '26.12.14.1429'; shareWorker = '26.12.14.1429' }; services = @{ FastMediaSorterExchangeServer = @{ state = 'Running'; pid = 4001; startTime = '2026-12-16T02:33:15+02:00'; exeVersion = '26.12.14.1429' }; FastMediaSorterCompanionSFTP = @{ state = 'Running'; pid = 4002; startTime = '2026-12-16T02:33:20+02:00'; exeVersion = '26.12.14.1429' } }; processes = @(@{ name = 'FastMediaSorterCompanion.exe'; pid = 3001; sessionId = 2; userId = 'W25\Owner'; startTime = '2026-12-16T02:33:40+02:00'; inInstallDir = $true }) } | ConvertTo-Json -Depth 8 -Compress))
        'NODE version 26.12.14.1429'
    )
    $okRes = Format-LabInstallOutput -Lines $okLines -NodeName 'W25'
    $okJoined = $okRes.lines -join "`n"
    Assert-True 'fmt-ok-exit' ($okRes.exitCode -eq 0) "exit=$($okRes.exitCode) reason=$($okRes.reason)"
    Assert-True 'fmt-ok-versions' ($okJoined -match 'Share Manager: 26\.12\.14\.0955 -> 26\.12\.14\.1429' -and $okJoined -match 'Viewer: 26\.12\.14\.0955 -> 26\.12\.14\.1429' -and $okJoined -match 'fms-exchange-server\.exe: 26\.12\.14\.0955 -> 26\.12\.14\.1429') 'missing version transitions'
    Assert-True 'fmt-ok-services' ($okJoined -match 'FastMediaSorterExchangeServer:.*pid=1001.*->.*pid=4001' -and $okJoined -match 'FastMediaSorterCompanionSFTP:.*pid=1002.*->.*pid=4002') 'missing service restart transitions'
    Assert-True 'fmt-ok-restore' ($okJoined -match 'session restored: share-manager session 2 \(W25\\Owner\) --tray -> started \(pid=3001') 'missing session restore line'

    $refRes = Format-LabInstallOutput -Lines @('INSTALL refused user-edition-present HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{7371E7F1-B8A8-4786-8173-5F5B2B6E6AC9}_is1') -NodeName 'W25'
    Assert-True 'fmt-refused-exit1' ($refRes.exitCode -eq 1 -and $refRes.reason -like '*user-edition-present*') "exit=$($refRes.exitCode) reason=$($refRes.reason)"

    $failRestoreLines = @(
        'INSTALL exit 0'
        ('INSTALL restored ' + (ConvertTo-Json -InputObject @(@{ program = 'share-manager'; sessionId = 2; userId = 'W25\Owner'; arguments = '--tray'; restarted = $false; pid = 0; startTime = $null; note = 'process-not-observed' }) -Compress))
        'NODE version 26.12.14.1429'
    )
    $failRestoreRes = Format-LabInstallOutput -Lines $failRestoreLines -NodeName 'W25'
    Assert-True 'fmt-restore-fail-exit1' ($failRestoreRes.exitCode -eq 1 -and $failRestoreRes.reason -like '*restore failed*') "exit=$($failRestoreRes.exitCode)"

    $noAnswerRes = Format-LabInstallOutput -Lines @('ssh: connect to host failed') -NodeName 'W25'
    Assert-True 'fmt-no-answer-exit2' ($noAnswerRes.exitCode -eq 2) "exit=$($noAnswerRes.exitCode)"

    # 10. Dropped recorded components or tasks fail the verdict (FMSWIN-1120)
    $w25DropLines = @(
        ('INSTALL plan ' + (@{ edition = 'server'; setupFile = 'FastMediaSorter-26.12.20.1850-windows-x64-server-setup.exe'; installDir = 'C:\Program Files\FastMediaSorter_Server'; components = 'server,filedo,viewer,viewer\codecs,viewer\pdf,viewer\ocr,exchange'; tasks = 'openmanager,exchangeservice'; logPath = 'C:\ExchangeLab\setup\s.log' } | ConvertTo-Json -Compress))
        ('INSTALL before ' + (@{ edition = 'server'; components = 'server,filedo,viewer,viewer\codecs,viewer\pdf,viewer\ocr,exchange'; tasks = 'openmanager,exchangeservice'; versions = @{ shareManager = '26.12.17.2309'; exchangeServer = '26.12.17.2309' }; services = @{}; processes = @() } | ConvertTo-Json -Depth 8 -Compress))
        'INSTALL exit 0'
        'INSTALL restored []'
        ('INSTALL after ' + (@{ edition = 'server'; components = 'server,filedo,viewer,viewer\codecs,viewer\pdf,viewer\ocr'; tasks = 'openmanager'; versions = @{ shareManager = '26.12.20.1850'; exchangeServer = '26.12.17.2309' }; services = @{}; processes = @() } | ConvertTo-Json -Depth 8 -Compress))
        'NODE version 26.12.20.1850'
    )
    $w25DropRes = Format-LabInstallOutput -Lines $w25DropLines -NodeName 'W25'
    Assert-True 'fmt-drop-both-exit1' ($w25DropRes.exitCode -eq 1 -and $w25DropRes.reason -eq 'recorded selection dropped: components=exchange; tasks=exchangeservice') "exit=$($w25DropRes.exitCode) reason=$($w25DropRes.reason)"
    Assert-True 'fmt-drop-both-line' (($w25DropRes.lines -join "`n") -match 'ERROR: recorded selection dropped: components=exchange; tasks=exchangeservice') 'missing dropped selection error line'

    $compOnlyDropLines = @(
        ('INSTALL before ' + (@{ edition = 'server'; components = 'server,filedo,viewer\ocr'; tasks = 'openmanager'; versions = @{}; services = @{}; processes = @() } | ConvertTo-Json -Depth 8 -Compress))
        'INSTALL exit 0'
        ('INSTALL after ' + (@{ edition = 'server'; components = 'server,filedo'; tasks = 'openmanager'; versions = @{}; services = @{}; processes = @() } | ConvertTo-Json -Depth 8 -Compress))
        'NODE version 26.12.20.1850'
    )
    $compOnlyDropRes = Format-LabInstallOutput -Lines $compOnlyDropLines -NodeName 'W25'
    Assert-True 'fmt-drop-comp-only' ($compOnlyDropRes.exitCode -eq 1 -and $compOnlyDropRes.reason -eq 'recorded selection dropped: components=viewer\ocr') "exit=$($compOnlyDropRes.exitCode) reason=$($compOnlyDropRes.reason)"

    $taskOnlyDropLines = @(
        ('INSTALL before ' + (@{ edition = 'server'; components = 'server,filedo,exchange'; tasks = 'exchangeservice'; versions = @{}; services = @{}; processes = @() } | ConvertTo-Json -Depth 8 -Compress))
        'INSTALL exit 0'
        ('INSTALL after ' + (@{ edition = 'server'; components = 'server,filedo,exchange'; tasks = ''; versions = @{}; services = @{}; processes = @() } | ConvertTo-Json -Depth 8 -Compress))
        'NODE version 26.12.20.1850'
    )
    $taskOnlyDropRes = Format-LabInstallOutput -Lines $taskOnlyDropLines -NodeName 'W25'
    Assert-True 'fmt-drop-task-only' ($taskOnlyDropRes.exitCode -eq 1 -and $taskOnlyDropRes.reason -eq 'recorded selection dropped: tasks=exchangeservice') "exit=$($taskOnlyDropRes.exitCode) reason=$($taskOnlyDropRes.reason)"

    $userDropLines = @(
        ('INSTALL before ' + (@{ edition = 'user'; components = 'core,share,share\exchange'; tasks = ''; versions = @{}; services = @{}; processes = @() } | ConvertTo-Json -Depth 8 -Compress))
        'INSTALL exit 0'
        ('INSTALL after ' + (@{ edition = 'user'; components = 'core,share'; tasks = ''; versions = @{}; services = @{}; processes = @() } | ConvertTo-Json -Depth 8 -Compress))
        'NODE version 26.12.20.1850'
    )
    $userDropRes = Format-LabInstallOutput -Lines $userDropLines -NodeName 'W25'
    Assert-True 'fmt-drop-user-comp' ($userDropRes.exitCode -eq 1 -and $userDropRes.reason -eq 'recorded selection dropped: components=share\exchange') "exit=$($userDropRes.exitCode) reason=$($userDropRes.reason)"

    $freshLines = @(
        ('INSTALL before ' + (@{ edition = 'none'; components = ''; tasks = ''; versions = @{}; services = @{}; processes = @() } | ConvertTo-Json -Depth 8 -Compress))
        'INSTALL exit 0'
        ('INSTALL after ' + (@{ edition = 'server'; components = 'server,filedo'; tasks = 'openmanager'; versions = @{}; services = @{}; processes = @() } | ConvertTo-Json -Depth 8 -Compress))
        'NODE version 26.12.20.1850'
    )
    $freshRes = Format-LabInstallOutput -Lines $freshLines -NodeName 'W25'
    Assert-True 'fmt-fresh-install-ok' ($freshRes.exitCode -eq 0) "exit=$($freshRes.exitCode) reason=$($freshRes.reason)"

    $reorderedLines = @(
        ('INSTALL before ' + (@{ edition = 'server'; components = 'server,filedo,exchange'; tasks = 'openmanager,exchangeservice'; versions = @{}; services = @{}; processes = @() } | ConvertTo-Json -Depth 8 -Compress))
        'INSTALL exit 0'
        ('INSTALL after ' + (@{ edition = 'server'; components = 'EXCHANGE,server,filedo,viewer'; tasks = 'ExchangeService,openmanager'; versions = @{}; services = @{}; processes = @() } | ConvertTo-Json -Depth 8 -Compress))
        'NODE version 26.12.20.1850'
    )
    $reorderedRes = Format-LabInstallOutput -Lines $reorderedLines -NodeName 'W25'
    Assert-True 'fmt-reordered-additive-ok' ($reorderedRes.exitCode -eq 0) "exit=$($reorderedRes.exitCode) reason=$($reorderedRes.reason)"

    $ms = [int]$watch.Elapsed.TotalMilliseconds
    if ($fails.Count -gt 0) {
        foreach ($f in $fails) { Write-Host "  FAIL: $f" }
        Exit-Verdict $me 1 "$($fails.Count) of $checks self-test check(s) failed; $ms ms"
    }
    Exit-Verdict $me 0 "$checks offline fixture checks passed; $ms ms"
}

$lab = Resolve-LabRoot $LabRoot
Write-Subject $me "$Node, action $Action ($lab)"
$map = Get-LabNodeMap $lab
if (-not $map) { Exit-Verdict $me 2 "no node map in $lab" }
$target = @($map.nodes | Where-Object { $_.id -eq $Node })[0]
if (-not $target -or -not $target.PSObject.Properties['ssh']) { Exit-Verdict $me 2 "the node map has no node $Node with SSH" }
$ssh = $target.ssh
$key = if ([IO.Path]::IsPathRooted($ssh.keyFile)) { $ssh.keyFile } else { Join-Path $lab $ssh.keyFile }
$hostName = "$($ssh.user)@$($target.address)"
$folder = $target.labFolder
$common = @('-i', $key, '-o', 'BatchMode=yes', '-o', 'ConnectTimeout=10')

function Copy-ToNode([string]$Path, [string]$RemoteFolder) {
    # Remote SSH command string: kept native.
    $mkdirCmd = "powershell -NoProfile -Command `"New-Item -ItemType Directory -Force '$($RemoteFolder.Replace("'", "''"))' | Out-Null`""
    $mkdirSaid = & ssh @common -p $ssh.port $hostName $mkdirCmd 2>&1
    if ($LASTEXITCODE -ne 0) { throw "could not create remote folder $RemoteFolder on ${Node}: $mkdirSaid" }
    $remote = $RemoteFolder.Replace('\', '/')
    $said = & scp -q @common -P $ssh.port $Path "${hostName}:$remote/" 2>&1
    if ($LASTEXITCODE -ne 0) { throw "could not copy $([IO.Path]::GetFileName($Path)) to ${Node}: $said" }
}

# Runs the remote half; returns its lines. The secret goes on standard input and nowhere else.
function Invoke-Node([object[]]$Steps = @(), [string]$Install = '', [string]$Secret = '') {
    $line = "powershell -NoProfile -ExecutionPolicy Bypass -File `"$folder\run\LabNodeRemote.ps1`" -Folder `"$folder`""
    if ($Steps.Count) { $line += ' -Steps ' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject @($Steps) -Compress))) }
    if ($Install) { $line += " -Install `"$Install`"" }
    $lines = if ($Secret) { $Secret | & ssh @common -p $ssh.port $hostName $line 2>&1 } else { $null | & ssh @common -p $ssh.port $hostName $line 2>&1 }
    return , @($lines | ForEach-Object { "$_" })
}

$script:failed = @()
function Show-Steps([string[]]$Lines, [int]$Expected = 1) {
    $answers = @()
    foreach ($l in $Lines) {
        if ($l.StartsWith('STEP ')) {
            $s = $l.Substring(5) | ConvertFrom-Json
            $answers += $s
            $said = if ($null -ne $s.data) { ' ' + ($s.data | ConvertTo-Json -Depth 16 -Compress) } else { '' }
            $shown = $s.args -replace '(--server|--login|--fingerprint) \S+', '$1 ..'   # the node map's own values stay there
            $progTag = if ($s.PSObject.Properties['program'] -and $s.program -eq 'viewer') { '[viewer] ' } else { '' }
            $why = (@($s.reason, $s.message) | Where-Object { $_ }) -join ': '
            Write-Host "  exit $($s.exit)  $progTag$shown$said$(if ($why) { "  [$why]" })"
            if ($s.exit -ne 0) { $script:failed += "$progTag$shown" }
        } elseif ($l.Trim()) { Write-Host "  $l" }
    }
    if (-not ($Lines | Where-Object { $_ -like 'NODE version*' })) { Exit-Verdict $me 2 "$Node did not answer, or the Share Manager is not installed there" }
    # A step that left no answer was not run: never a pass.
    if ($answers.Count -lt $Expected) { Exit-Verdict $me 2 "$($answers.Count) of $Expected step(s) ran on $Node" }
    return , $answers
}

function Resolve-TargetPrograms([string]$ActionName, [string]$ProgramChoice, $NodeObj) {
    if ($ProgramChoice -eq 'ShareManager') { return , @('ShareManager') }
    if ($ProgramChoice -eq 'Viewer') { return , @('Viewer') }
    if ($ProgramChoice -eq 'Both') { return , @('ShareManager', 'Viewer') }
    if ($ActionName -eq 'Command') { return , @('ShareManager') }
    $list = @('ShareManager')
    $hasViewer = (-not $NodeObj.PSObject.Properties['programs']) -or (@($NodeObj.programs) -contains 'fms-win-viewer')
    if ($hasViewer) { $list += 'Viewer' }
    return , $list
}

Copy-ToNode (Join-Path $PSScriptRoot 'lib\LabNodeRemote.ps1') "$folder\run"
$programs = Resolve-TargetPrograms $Action $Program $target

switch ($Action) {
    'Status' {
        $steps = @()
        if ($programs -contains 'ShareManager') {
            $steps += @{ args = 'exchange status'; waitS = 25 }
            $steps += @{ args = 'setup status'; waitS = 15 }
        }
        if ($programs -contains 'Viewer') {
            $steps += @{ args = 'exchange status'; program = 'viewer'; waitS = 25 }
            $steps += @{ args = 'setup status'; program = 'viewer'; waitS = 15 }
        }
        [void](Show-Steps (Invoke-Node $steps) $steps.Count)
    }
    'Install' {
        if (-not (Test-FileDoPath -Path $SetupFile -PathType Leaf)) { Exit-Verdict $me 2 '-SetupFile names no file' }
        $sum = "$SetupFile.sha256"
        if (-not (Test-FileDoPath -Path $sum -PathType Leaf)) {
            $sum = Join-Path $lab ("work\$([IO.Path]::GetFileName($SetupFile)).sha256")
            New-FileDoDirectory -Path (Split-Path $sum) | Out-Null
            [void](Write-FileDoText -Path $sum -Text (Get-FileDoSha256 -Path $SetupFile -Upper) -Replace -Encoding 'utf-8')
        }
        Copy-ToNode $SetupFile "$folder\setup"
        Copy-ToNode $sum "$folder\setup"
        $said = Invoke-Node -Install ([IO.Path]::GetFileName($SetupFile))
        $res = Format-LabInstallOutput -Lines $said -NodeName $Node
        foreach ($lineOut in $res.lines) { Write-Host "  $lineOut" }
        Exit-Verdict $me $res.exitCode $res.reason
    }
    'Prepare' {
        $who = @($map.accounts | Where-Object { $_.id -eq $Account })[0]
        if (-not $who -or $who.id -notlike 'lab-*') { Exit-Verdict $me 2 "the node map has no lab account $Account" }
        $server = @($map.servers | Where-Object { $_.id -eq $who.server })[0]
        $steps = @()
        if ($programs -contains 'ShareManager') {
            $steps += @(
                @{ args = 'setup allow-commands on --yes'; waitS = 75 },
                @{ args = 'setup listen on --yes'; waitS = 25 },
                @{ args = "exchange sign-in --server $($server.host) --login $($who.login) --secret-file {secret} --fingerprint $($server.fp) --device-name $Node --autostart"; waitS = 90 },
                @{ args = 'exchange status'; waitS = 25 },
                @{ args = 'setup status'; waitS = 15 })
        }
        if ($programs -contains 'Viewer') {
            $steps += @(
                @{ args = 'setup allow-commands on --yes'; program = 'viewer'; waitS = 75 },
                @{ args = 'setup listen on --yes'; program = 'viewer'; waitS = 25 },
                @{ args = "exchange sign-in --server $($server.host) --login $($who.login) --secret-file {secret} --fingerprint $($server.fp) --device-name `"$Node (viewer)`""; program = 'viewer'; waitS = 90 },
                @{ args = 'exchange status'; program = 'viewer'; waitS = 25 },
                @{ args = 'setup status'; program = 'viewer'; waitS = 15 })
        }
        [void](Show-Steps (Invoke-Node $steps -Secret (Read-LabSecret $lab $who.secretFile)) $steps.Count)
    }
    'Grant' {
        $statusSteps = @()
        foreach ($prog in $programs) {
            if ($prog -eq 'Viewer') { $statusSteps += @{ args = 'setup status'; program = 'viewer'; waitS = 15 } }
            else { $statusSteps += @{ args = 'setup status'; waitS = 15 } }
        }
        $seen = @(Show-Steps (Invoke-Node $statusSteps) $statusSteps.Count)
        $grantRows = @($Grant | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
        if (-not $grantRows) { Exit-Verdict $me 2 '-Grant names nothing' }
        $steps = @()
        for ($i = 0; $i -lt $programs.Count; $i++) {
            $prog = $programs[$i]
            $devices = @($seen[$i].data.devices)
            foreach ($row in $grantRows) {
                $name, $class, $consent = $row -split '\|'
                $match = @($devices | Where-Object { $_.name -eq $name })
                if ($match.Count -ne 1) { Exit-Verdict $me 1 "$($match.Count) devices named '$name' in the account ($prog)" }
                $step = @{ args = "setup grant $($match[0].deviceId) --class $class --consent $consent --yes"; waitS = 25 }
                if ($prog -eq 'Viewer') { $step['program'] = 'viewer' }
                $steps += $step
            }
        }
        foreach ($prog in $programs) {
            if ($prog -eq 'Viewer') { $steps += @{ args = 'setup status'; program = 'viewer'; waitS = 15 } }
            else { $steps += @{ args = 'setup status'; waitS = 15 } }
        }
        [void](Show-Steps (Invoke-Node $steps) $steps.Count)
    }
    'Command' {
        if (-not $Line) { Exit-Verdict $me 2 '-Line is empty' }
        $steps = @()
        foreach ($prog in $programs) {
            if ($prog -eq 'Viewer') { $steps += @{ args = $Line; program = 'viewer'; waitS = 90 } }
            else { $steps += @{ args = $Line; waitS = 90 } }
        }
        [void](Show-Steps (Invoke-Node $steps) $steps.Count)
    }
}
if ($script:failed.Count) { Exit-Verdict $me 1 "$($script:failed.Count) step(s) failed on $Node" }
Exit-Verdict $me 0 "$Node, $Action"
