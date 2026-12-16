<#
.SYNOPSIS
    Starts, inspects and controls the disposable exchange fault fixture (exchange-server/cmd/exchange-fault-fixture)
    for exchange lab scenarios such as F2-02 (drop one directory push and report the last revision sent).

.DESCRIPTION
    Runs a built exchange-fault-fixture.exe on the orchestrator (MARK) with its state under <lab>\fault-fixture.
    It listens on loopback only (default 127.0.0.1:24443) with its HTTP JSON control plane on loopback only
    (default 127.0.0.1:24444), so no firewall rule or LAN port is opened. Lab PCs reach it over SSH reverse tunnels
    (-Tunnel SZAMEDIA) and Android devices/emulators over adb reverse (-AdbReverse <serial>).

    -Action Start      copies -Fixture (or exchange-server\exchange-fault-fixture.exe), starts it, opens any tunnels
                       and adb reverse forwards, writes <lab>\fault-fixture\connection-string.fmsexch (no secret)
                       and writes secrets to <lab>\secrets\lab-spare-fixture*.txt (never printed)
    -Action Status     reports whether the fixture runs, its fingerprint, enrolled devices, armed faults and push state
    -Action DropPush   arms directoryPush drop (default one-shot, optional -DeviceId and -Count) and prints push state
    -Action PushState  reads GET /directory/push and recent directory-push events from GET /events
    -Action Reset      calls POST /reset (with optional -RevokeDevices)
    -Action Stop       calls POST /shutdown, closes tracked SSH tunnels and adb reverse forwards

.NOTES
    Passwords stay in <lab>\secrets\ and are never printed to stdout.
    Exit codes (CHECK-VERDICT): 0 done; 1 the fixture refused or failed; 2 could not verify - no binary, not running,
    no SSH, or port taken.
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [ValidateSet('Start', 'Status', 'DropPush', 'PushState', 'Reset', 'Stop')][string]$Action = 'Status',
    [string]$Fixture = '',
    [string[]]$Tunnel = @(),
    [string[]]$AdbReverse = @(),
    [string]$DeviceId = '',
    [int]$Count = 1,
    [switch]$RevokeDevices,
    [int]$Port = 24443,
    [int]$ControlPort = 24444,
    [string]$Login = 'lab-spare',
    [string]$LabRoot = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $repoRoot 'scripts\lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\Lab.ps1')
$me = 'Invoke-LabFaultFixture'
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict $me 2 'the run itself failed' }

$lab = Resolve-LabRoot $LabRoot
Write-Subject $me "$Action ($lab)"
$folder = Join-Path $lab 'fault-fixture'
$exe = Join-Path $folder 'bin\exchange-fault-fixture.exe'
$readyFile = Join-Path $folder 'ready.json'
$runningFile = Join-Path $folder 'running.json'
$connStringFile = Join-Path $folder 'connection-string.fmsexch'
$secretFile = Join-Path $lab 'secrets\lab-spare-fixture.txt'
$adminSecretFile = Join-Path $lab 'secrets\lab-spare-fixture-admin.txt'
$name = 'lab-spare.localtest.me'
$controlBase = "http://127.0.0.1:$ControlPort"

function Get-RunningState {
    if (-not (Test-Path -LiteralPath $runningFile)) { return $null }
    return (Get-Content -LiteralPath $runningFile -Raw | ConvertFrom-Json)
}

function Invoke-Control([string]$Method, [string]$Path, $Body = $null) {
    $uri = "$controlBase$Path"
    if ($null -ne $Body) {
        $json = $Body | ConvertTo-Json -Depth 12 -Compress
        return Invoke-RestMethod -Method $Method -Uri $uri -ContentType 'application/json' -Body $json -TimeoutSec 5
    }
    return Invoke-RestMethod -Method $Method -Uri $uri -TimeoutSec 5
}

function Test-ControlUp {
    try {
        $r = Invoke-Control 'GET' '/health'
        return [bool]$r.ok
    } catch {
        return $false
    }
}

function Stop-All {
    $st = Get-RunningState
    if (Test-ControlUp) {
        try { [void](Invoke-Control 'POST' '/shutdown') } catch { }
        foreach ($i in 1..20) {
            if (-not (Test-ControlUp)) { break }
            Start-Sleep -Milliseconds 150
        }
    }
    if ($st) {
        if ($st.pid) {
            $p = Get-Process -Id $st.pid -ErrorAction SilentlyContinue
            if ($p -and $p.ProcessName -eq 'exchange-fault-fixture' -and $p.StartTime.Ticks -eq $st.startedTicks) {
                Stop-Process -Id $st.pid -Force -Confirm:$false -ErrorAction SilentlyContinue
            }
        }
        foreach ($t in @($st.tunnels)) {
            $p = Get-Process -Id $t.pid -ErrorAction SilentlyContinue
            if ($p -and $p.ProcessName -eq 'ssh' -and $p.StartTime.Ticks -eq $t.startedTicks) {
                Stop-Process -Id $t.pid -Force -Confirm:$false -ErrorAction SilentlyContinue
            }
        }
        foreach ($r in @($st.adbReverses)) {
            if ($r.serial -and $r.port) {
                & adb -s $r.serial reverse --remove "tcp:$($r.port)" 2>&1 | Out-Null
            }
        }
    }
    if (Test-Path -LiteralPath $runningFile) { Remove-FileDoItem -Path $runningFile -Permanent }
    if (Test-Path -LiteralPath $readyFile) { Remove-FileDoItem -Path $readyFile -Permanent }
    if (Test-Path -LiteralPath $connStringFile) { Remove-FileDoItem -Path $connStringFile -Permanent }
}

switch ($Action) {
    'Start' {
        if (-not $Fixture) {
            $candidates = @(
                (Join-Path $repoRoot 'exchange-server\exchange-fault-fixture.exe'),
                (Join-Path $repoRoot 'bin\Release\exchange\exchange-fault-fixture.exe'),
                $exe
            )
            $Fixture = @(Get-ChildItem -Path $candidates -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending)[0].FullName
        }
        if (-not $Fixture -or -not (Test-Path -LiteralPath $Fixture)) {
            Exit-Verdict $me 2 'no local build of exchange-fault-fixture.exe (build inside standing lab run: go build -o exchange-server\exchange-fault-fixture.exe ./cmd/exchange-fault-fixture)'
        }
        Stop-All
        foreach ($checkPort in $Port, $ControlPort) {
            if (Get-NetTCPConnection -State Listen -LocalPort $checkPort -ErrorAction SilentlyContinue) {
                Exit-Verdict $me 2 "port $checkPort is taken by another program"
            }
        }
        New-Item -ItemType Directory -Force (Split-Path $exe), (Split-Path $secretFile), (Join-Path $folder 'data') | Out-Null
        if ([IO.Path]::GetFullPath($Fixture) -ne [IO.Path]::GetFullPath($exe)) {
            Copy-FileDoItem -Source $Fixture -Destination $exe -Replace -Permanent
        }
        $errFile = Join-Path $folder 'fixture.err.txt'
        $outFile = Join-Path $folder 'fixture.out.txt'
        $argLine = ('/d /c ""{0}" --listen 127.0.0.1:{1} --control 127.0.0.1:{2} --public-endpoint {3}:{1} --login {4} --data-dir "{5}" --ready-file "{6}" > "{7}" 2> "{8}""' -f `
            $exe, $Port, $ControlPort, $name, $Login, (Join-Path $folder 'data'), $readyFile, $outFile, $errFile)
        Start-Process cmd.exe -WindowStyle Hidden -ArgumentList $argLine | Out-Null

        $up = $false
        foreach ($i in 1..40) {
            Start-Sleep -Milliseconds 250
            if ((Test-Path -LiteralPath $readyFile) -and (Test-ControlUp)) { $up = $true; break }
        }
        if (-not $up) {
            if (Test-Path -LiteralPath $errFile) { Get-Content -LiteralPath $errFile | Select-Object -First 8 | ForEach-Object { Write-Host "  $_" } }
            Stop-All
            Exit-Verdict $me 1 'the fault fixture did not start'
        }

        $info = Invoke-Control 'GET' '/info'
        if ($info.PSObject.Properties['connectionString'] -and $info.connectionString) {
            [IO.File]::WriteAllText($connStringFile, "$($info.connectionString)`n", [Text.UTF8Encoding]::new($false))
        }
        [IO.File]::WriteAllText($secretFile, "$($info.password)", [Text.UTF8Encoding]::new($false))
        [IO.File]::WriteAllText($adminSecretFile, "$($info.adminPassword)", [Text.UTF8Encoding]::new($false))

        $match = @(Get-FileDoProcesses -Name 'exchange-fault-fixture' | Where-Object { $_.path -ieq $exe })[0]
        $proc = if ($match) { Get-Process -Id ([int]$match.pid) -ErrorAction SilentlyContinue } else { $null }
        $tunnels = @()
        if ($Tunnel.Count) {
            $map = Get-LabNodeMap $lab
            if (-not $map) { Stop-All; Exit-Verdict $me 2 "no node map in $lab" }
            foreach ($id in @($Tunnel | ForEach-Object { $_ -split ',' } | Where-Object { $_ })) {
                $node = @($map.nodes | Where-Object { $_.id -eq $id })[0]
                if (-not $node -or -not $node.PSObject.Properties['ssh']) { Stop-All; Exit-Verdict $me 2 "the node map has no node $id with SSH" }
                $key = if ([IO.Path]::IsPathRooted($node.ssh.keyFile)) { $node.ssh.keyFile } else { Join-Path $lab $node.ssh.keyFile }
                $p = $null
                foreach ($try in 1..6) {
                    $p = Start-Process ssh -PassThru -WindowStyle Hidden -ArgumentList @(
                        '-N', '-E', "`"$(Join-Path $folder "tunnel-$id.err.txt")`"", '-i', "`"$key`"", '-o', 'BatchMode=yes',
                        '-o', 'ExitOnForwardFailure=yes', '-o', 'ServerAliveInterval=30', '-p', $node.ssh.port,
                        '-R', "127.0.0.1:${Port}:127.0.0.1:$Port", "$($node.ssh.user)@$($node.address)")
                    Start-Sleep -Seconds 3
                    if (-not $p.HasExited) { break }
                    Start-Sleep -Seconds 5
                }
                if (-not $p -or $p.HasExited) { Stop-All; Exit-Verdict $me 2 "no tunnel to $id (see fault-fixture\tunnel-$id.err.txt)" }
                $tunnels += @{ node = $id; pid = $p.Id; startedTicks = $p.StartTime.Ticks }
            }
        }
        $adbReverses = @()
        foreach ($serial in @($AdbReverse | ForEach-Object { $_ -split ',' } | Where-Object { $_ })) {
            & adb -s $serial reverse "tcp:$Port" "tcp:$Port" 2>&1 | Out-Null
            if ($LASTEXITCODE -ne 0) { Stop-All; Exit-Verdict $me 2 "adb reverse failed for $serial on port $Port" }
            $adbReverses += @{ serial = $serial; port = $Port }
        }
        $runningObj = @{
            pid          = if ($proc) { $proc.Id } else { 0 }
            startedTicks = if ($proc) { $proc.StartTime.Ticks } else { 0 }
            port         = $Port
            controlPort  = $ControlPort
            tunnels      = @($tunnels)
            adbReverses  = @($adbReverses)
        }
        [IO.File]::WriteAllText($runningFile, (ConvertTo-Json -InputObject $runningObj -Depth 5) + "`n", [Text.UTF8Encoding]::new($false))
        Write-Host "  host ${name}:$Port, control $controlBase, fingerprint $($info.fingerprint), peer $($info.peerDeviceId)"
        if ($info.PSObject.Properties['connectionString'] -and $info.connectionString) {
            Write-Host "  connection string ($connStringFile): $($info.connectionString)"
        }
        Write-Host "  secrets written to secrets\lab-spare-fixture.txt and secrets\lab-spare-fixture-admin.txt"
    }
    'Status' {
        if (-not (Test-ControlUp)) {
            Write-Host "  fixture is not running at $controlBase"
            Exit-Verdict $me 2 'fixture is not running: -Action Start'
        }
        $info = Invoke-Control 'GET' '/info'
        $devs = Invoke-Control 'GET' '/devices'
        $faults = Invoke-Control 'GET' '/faults'
        $push = Invoke-Control 'GET' '/directory/push'
        Write-Host "  host $($info.publicEndpoint), fingerprint $($info.fingerprint), devices $(@($devs.devices).Count)"
        if ($info.PSObject.Properties['connectionString'] -and $info.connectionString) {
            Write-Host "  string: $($info.connectionString)"
        }
        Write-Host ("  faults: " + ($faults | ConvertTo-Json -Compress -Depth 6))
        Write-Host ("  push:   " + ($push | ConvertTo-Json -Compress -Depth 6))
    }
    'DropPush' {
        if (-not (Test-ControlUp)) { Exit-Verdict $me 2 'fixture is not running: -Action Start' }
        $before = Invoke-Control 'GET' '/directory/push'
        $current = Invoke-Control 'GET' '/faults'
        $payload = @{
            notesList     = $current.notesList
            notesPut      = $current.notesPut
            directoryPush = @{
                mode      = 'drop'
                deviceId  = $DeviceId
                remaining = $Count
            }
        }
        $armed = Invoke-Control 'POST' '/faults' $payload
        Write-Host ("  before: " + ($before | ConvertTo-Json -Compress -Depth 6))
        Write-Host ("  armed:  " + ($armed.directoryPush | ConvertTo-Json -Compress -Depth 6))
    }
    'PushState' {
        if (-not (Test-ControlUp)) { Exit-Verdict $me 2 'fixture is not running: -Action Start' }
        $push = Invoke-Control 'GET' '/directory/push'
        $evs = @((Invoke-Control 'GET' '/events').events | Where-Object { $_.kind -eq 'directory-push' } | Select-Object -Last 10)
        Write-Host ("  push:   " + ($push | ConvertTo-Json -Compress -Depth 6))
        Write-Host ("  events: " + (ConvertTo-Json -InputObject @($evs) -Compress -Depth 6))
    }
    'Reset' {
        if (-not (Test-ControlUp)) { Exit-Verdict $me 2 'fixture is not running: -Action Start' }
        $res = Invoke-Control 'POST' '/reset' @{ revokeDevices = [bool]$RevokeDevices }
        if (-not $res.ok) { Exit-Verdict $me 1 'reset refused' }
        Write-Host "  reset ok (revokeDevices=$([bool]$RevokeDevices))"
    }
    'Stop' {
        Stop-All
        Write-Host '  stopped'
    }
}

Exit-Verdict $me 0 $Action
