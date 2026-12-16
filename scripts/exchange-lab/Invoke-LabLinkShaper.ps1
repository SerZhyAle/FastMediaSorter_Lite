<#
.SYNOPSIS
    Starts, inspects, arms and stops the loopback HTTP/CONNECT link shaper (scripts\exchange-lab\lib\link-shaper.mjs)
    for exchange lab Drive scenarios (F13-04, F13-08).

.DESCRIPTION
    Runs link-shaper.mjs on the orchestrator (MARK) with its state under <lab>\link-shaper.
    Listens on loopback only (default proxy 127.0.0.1:24480, control 127.0.0.1:24481). Lab PCs reach it over
    SSH reverse tunnels (-Tunnel SZAMEDIA) and Android devices/emulators over adb reverse (-AdbReverse <serial>).

    -Action SelfTest  runs an offline self-test against an in-process upstream server (no node or network touched)
    -Action Start     starts the link shaper, opens any SSH tunnels and adb reverse forwards
    -Action Status    reports whether the shaper runs, its ports, armed faults and byte/request totals
    -Action Arm       arms a fault mode (pass, daily-limit, rate-limit, server-error, corrupt-byte, blackhole)
    -Action Stats     reads GET /stats
    -Action Events    reads GET /events
    -Action Reset     calls POST /reset (restores pass mode and zeroes counters/events)
    -Action Stop      calls POST /shutdown, closes tracked SSH tunnels and adb reverse forwards

.NOTES
    Exit codes (CHECK-VERDICT): 0 passed/done; 1 refused/failed; 2 could not verify (not running, missing node.exe,
    no SSH/adb, or port taken). Last line: `Invoke-LabLinkShaper: <WORD> (..)`.
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [ValidateSet('SelfTest', 'Start', 'Status', 'Arm', 'Stats', 'Events', 'Reset', 'Stop')][string]$Action = 'Status',
    [int]$ProxyPort = 24480,
    [int]$ControlPort = 24481,
    [string[]]$Tunnel = @(),
    [string[]]$AdbReverse = @(),
    [ValidateSet('pass', 'daily-limit', 'rate-limit', 'server-error', 'corrupt-byte', 'blackhole')][string]$Mode = 'pass',
    [string]$HostFilter = '',
    [string]$PathPrefix = '',
    [int]$DurationSec = 0,
    [int]$EveryN = 0,
    [int]$DelayMs = 0,
    [long]$BandwidthBytesPerSec = 0,
    [long]$DropAfterBytes = 0,
    [string]$MitmHost = '',
    [string]$CaCert = '',
    [string]$CaKey = '',
    [string]$LabRoot = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $repoRoot 'scripts\lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\Lab.ps1')
$me = 'Invoke-LabLinkShaper'
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict $me 2 'the shaper check itself failed' }

$lab = Resolve-LabRoot $LabRoot
Write-Subject $me "$Action ($lab)"

$shaperJs = Join-Path $PSScriptRoot 'lib\link-shaper.mjs'
if (-not (Test-Path -LiteralPath $shaperJs)) {
    Exit-Verdict $me 2 "link-shaper.mjs missing: $shaperJs"
}

$map = Get-LabNodeMap $lab
$nodeExe = ''
if ($map -and $map.agent -and $map.agent.node -and (Test-Path -LiteralPath $map.agent.node)) {
    $nodeExe = $map.agent.node
} else {
    $cmd = Get-Command node -ErrorAction SilentlyContinue
    if ($cmd) { $nodeExe = $cmd.Source }
}
if (-not $nodeExe) {
    Exit-Verdict $me 2 'node.exe not found'
}

if ($Action -eq 'SelfTest') {
    $psi = [Diagnostics.ProcessStartInfo]::new($nodeExe)
    $psi.ArgumentList.Add($shaperJs)
    $psi.ArgumentList.Add('self-test')
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $p = [Diagnostics.Process]::Start($psi)
    $out = $p.StandardOutput.ReadToEnd().Trim()
    $err = $p.StandardError.ReadToEnd().Trim()
    $p.WaitForExit()
    if ($p.ExitCode -ne 0) {
        if ($err) { Write-Host "  $err" }
        Exit-Verdict $me 1 'self-test failed'
    }
    $data = $out | ConvertFrom-Json
    Write-Host "  checks=$($data.checks), requests=$($data.requestsVerified), tunnels=$($data.tunnelsVerified)"
    Exit-Verdict $me 0 "offline self-test passed ($($data.checks) checks)"
}

$folder = Join-Path $lab 'link-shaper'
$readyFile = Join-Path $folder 'ready.json'
$runningFile = Join-Path $folder 'running.json'
$controlBase = "http://127.0.0.1:$ControlPort"

function Get-RunningState {
    if (-not (Test-Path -LiteralPath $runningFile)) { return $null }
    return (Get-Content -LiteralPath $runningFile -Raw | ConvertFrom-Json)
}

function Invoke-Control([string]$Method, [string]$Path, $Body = $null) {
    $uri = "$controlBase$Path"
    if ($null -ne $Body) {
        $json = $Body | ConvertTo-Json -Depth 8 -Compress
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
            if ($p -and $p.ProcessName -eq 'node' -and $p.StartTime.Ticks -eq $st.startedTicks) {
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
}

switch ($Action) {
    'Start' {
        Stop-All
        foreach ($checkPort in $ProxyPort, $ControlPort) {
            if (Get-NetTCPConnection -State Listen -LocalPort $checkPort -ErrorAction SilentlyContinue) {
                Exit-Verdict $me 2 "port $checkPort is taken by another program"
            }
        }
        $dataDir = Join-Path $folder 'data'
        New-Item -ItemType Directory -Path $folder, $dataDir -Force | Out-Null
        $argList = @(
            "`"$shaperJs`"", 'serve',
            '--proxy-port', [string]$ProxyPort,
            '--control-port', [string]$ControlPort,
            '--data-dir', "`"$dataDir`"",
            '--ready-file', "`"$readyFile`""
        )
        if ($MitmHost -and $CaCert -and $CaKey) {
            $argList += @('--mitm-host', "`"$MitmHost`"", '--ca-cert', "`"$CaCert`"", '--ca-key', "`"$CaKey`"")
        }
        $proc = Start-Process -FilePath $nodeExe -WindowStyle Hidden -PassThru -ArgumentList $argList `
            -RedirectStandardOutput (Join-Path $folder 'shaper.out.txt') `
            -RedirectStandardError (Join-Path $folder 'shaper.err.txt')

        $up = $false
        foreach ($i in 1..40) {
            Start-Sleep -Milliseconds 150
            if ((Test-Path -LiteralPath $readyFile) -and (Test-ControlUp)) { $up = $true; break }
        }
        if (-not $up) {
            $errFile = Join-Path $folder 'shaper.err.txt'
            if (Test-Path -LiteralPath $errFile) { Get-Content -LiteralPath $errFile | Select-Object -First 8 | ForEach-Object { Write-Host "  $_" } }
            Stop-All
            Exit-Verdict $me 1 'the link shaper did not start'
        }

        $tunnels = @()
        if ($Tunnel.Count) {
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
                        '-R', "127.0.0.1:${ProxyPort}:127.0.0.1:$ProxyPort", "$($node.ssh.user)@$($node.address)")
                    Start-Sleep -Seconds 3
                    if (-not $p.HasExited) { break }
                    Start-Sleep -Seconds 5
                }
                if (-not $p -or $p.HasExited) { Stop-All; Exit-Verdict $me 2 "no tunnel to $id (see link-shaper\tunnel-$id.err.txt)" }
                $tunnels += @{ node = $id; pid = $p.Id; startedTicks = $p.StartTime.Ticks }
            }
        }
        $adbReverses = @()
        foreach ($serial in @($AdbReverse | ForEach-Object { $_ -split ',' } | Where-Object { $_ })) {
            & adb -s $serial reverse "tcp:$ProxyPort" "tcp:$ProxyPort" 2>&1 | Out-Null
            if ($LASTEXITCODE -ne 0) { Stop-All; Exit-Verdict $me 2 "adb reverse failed for $serial on port $ProxyPort" }
            $adbReverses += @{ serial = $serial; port = $ProxyPort }
        }
        $runningObj = @{
            pid          = $proc.Id
            startedTicks = $proc.StartTime.Ticks
            proxyPort    = $ProxyPort
            controlPort  = $ControlPort
            tunnels      = @($tunnels)
            adbReverses  = @($adbReverses)
        }
        [IO.File]::WriteAllText($runningFile, (ConvertTo-Json -InputObject $runningObj -Depth 5) + "`n", [Text.UTF8Encoding]::new($false))
        Write-Host "  proxy http://127.0.0.1:$ProxyPort, control $controlBase"
    }
    'Status' {
        if (-not (Test-ControlUp)) {
            Write-Host "  shaper is not running at $controlBase"
            Exit-Verdict $me 2 'shaper is not running: -Action Start'
        }
        $info = Invoke-Control 'GET' '/info'
        $stats = Invoke-Control 'GET' '/stats'
        Write-Host "  proxy $($info.proxyUrl), requests=$($stats.totalRequests), tunnels=$($stats.totalTunnels), mode=$($stats.faults.mode)"
    }
    'Arm' {
        if (-not (Test-ControlUp)) { Exit-Verdict $me 2 'shaper is not running: -Action Start' }
        $payload = @{
            mode                 = $Mode
            hostFilter           = $HostFilter
            pathPrefix           = $PathPrefix
            durationSec          = $DurationSec
            everyN               = $EveryN
            delayMs              = $DelayMs
            bandwidthBytesPerSec = $BandwidthBytesPerSec
            dropAfterBytes       = $DropAfterBytes
        }
        $res = Invoke-Control 'POST' '/faults' $payload
        Write-Host ("  armed: " + ($res.faults | ConvertTo-Json -Compress -Depth 6))
    }
    'Stats' {
        if (-not (Test-ControlUp)) { Exit-Verdict $me 2 'shaper is not running: -Action Start' }
        $stats = Invoke-Control 'GET' '/stats'
        Write-Host ("  " + ($stats | ConvertTo-Json -Compress -Depth 8))
    }
    'Events' {
        if (-not (Test-ControlUp)) { Exit-Verdict $me 2 'shaper is not running: -Action Start' }
        $evs = Invoke-Control 'GET' '/events'
        Write-Host ("  events: " + ($evs.events.Count) + " total")
        $evs.events | Select-Object -Last 20 | ForEach-Object { Write-Host ("  " + ($_ | ConvertTo-Json -Compress -Depth 6)) }
    }
    'Reset' {
        if (-not (Test-ControlUp)) { Exit-Verdict $me 2 'shaper is not running: -Action Start' }
        [void](Invoke-Control 'POST' '/reset')
        Write-Host '  reset ok'
    }
    'Stop' {
        Stop-All
        Write-Host '  stopped'
    }
}

Exit-Verdict $me 0 $Action
