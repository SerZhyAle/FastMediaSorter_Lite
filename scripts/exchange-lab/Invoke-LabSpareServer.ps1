<#
.SYNOPSIS
    The disposable exchange server of the lab ("spare"): registrations, deletions and resets run on it and never on the
    live server.

.DESCRIPTION
    Runs this repository's own fms-exchange-server.exe on the orchestrator with its data in <lab>\spare. It listens on the
    loopback address only, so no firewall rule and no port of the house is opened; a lab PC reaches it through an SSH
    tunnel from its own loopback address (the nodes of -Tunnel), an emulator through db reverse.

    -Action Start     copies the server program (-Server, or the newest local build), makes the data folder and the
                      account lab-spare when they are missing, starts the server and the tunnels
    -Action Status    whether it runs, its accounts, the tunnels
    -Action Server    one command of the server program as it is given in -Line, e.g. 'account list'; --config is added
    -Action Stop      closes the tunnels and the server; the data stays
    -Action Erase     Stop, then removes <lab>\spare and the secret of lab-spare

.NOTES
    The password of lab-spare is made by the server and goes into <lab>\secrets; it is never printed. A command of
    -Action Server that prints a secret by design (account add --generate, invitation create) prints it here too: give
    -Out <file> to keep it out of the log.

    Exit codes (CHECK-VERDICT): 0 done; 1 the server refused; 2 could not run - no program, no SSH, the port is taken.
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [ValidateSet('Start', 'Status', 'Server', 'Stop', 'Erase')][string]$Action = 'Status',
    [string]$Server = '',
    [string[]]$Tunnel = @(),
    [string]$Line = '',
    [string]$Out = '',
    [int]$Port = 24443,
    [string]$LabRoot = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $repoRoot 'scripts\lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\Lab.ps1')
$me = 'Invoke-LabSpareServer'
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict $me 2 'the run itself failed' }

$lab = Resolve-LabRoot $LabRoot
Write-Subject $me "$Action ($lab)"
$folder = Join-Path $lab 'spare'
$exe = Join-Path $folder 'bin\fms-exchange-server.exe'
$config = Join-Path $folder 'exchange.json'
$running = Join-Path $folder 'running.json'
$secret = Join-Path $lab 'secrets\lab-spare.txt'
$login = 'lab-spare'
# The server writes no connection string for a loopback address. This public name of every subdomain is 127.0.0.1.
$name = 'lab-spare.localtest.me'

function Get-Server { @(Get-FileDoProcesses -Name 'fms-exchange-server' | Where-Object { $_.path -ieq $exe }) }
function Get-Tunnels {
    if (-not (Test-Path -LiteralPath $running)) { return @() }
    return @((Get-Content -LiteralPath $running -Raw | ConvertFrom-Json).tunnels | Where-Object {
        $p = Get-Process -Id $_.pid -ErrorAction SilentlyContinue
        $p -and $p.ProcessName -eq 'ssh' -and $p.StartTime.Ticks -eq $_.startedTicks
    })
}
function Stop-All {
    foreach ($t in Get-Tunnels) { Stop-Process -Id $t.pid -Force -Confirm:$false }
    if (@(Get-Server).Count) {
        & $exe stop --config $config 2>&1 | Out-Null
        foreach ($i in 1..20) { if (-not @(Get-Server).Count) { break }; Start-Sleep -Milliseconds 250 }
    }
    if (Test-Path -LiteralPath $running) { Remove-FileDoItem -Path $running -Permanent }
}

switch ($Action) {
    'Start' {
        if (-not $Server) {
            $Server = @(Get-ChildItem (Join-Path $repoRoot 'bin\Release\exchange\fms-exchange-server.exe'), (Join-Path $repoRoot 'bin\ExchangePublish\fms-exchange-server.exe') -ErrorAction SilentlyContinue |
                Sort-Object LastWriteTime -Descending)[0].FullName
        }
        if (-not $Server -or -not (Test-Path -LiteralPath $Server)) { Exit-Verdict $me 2 'no local build of fms-exchange-server.exe' }
        Stop-All
        if (Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue) { Exit-Verdict $me 2 "port $Port is taken by another program" }
        New-Item -ItemType Directory -Force (Split-Path $exe), (Split-Path $secret) | Out-Null
        Copy-FileDoItem -Source $Server -Destination $exe -Replace -Permanent
        $state = & $exe inspect --init --config $config | Out-String | ConvertFrom-Json
        foreach ($set in @('set-listen', "127.0.0.1:$Port"), @('set-endpoint', "${name}:$Port"), @('set-port-range', '24500-24509')) {
            $said = & $exe @set --config $config 2>&1 | Out-String
            if ($LASTEXITCODE -ne 0) { Exit-Verdict $me 1 "$($set[0]): $($said.Trim())" }
        }
        if ($state.accounts -eq 0) {
            $made = @(& $exe account add $login --generate --config $config 2>$null)
            if ($LASTEXITCODE -ne 0 -or -not $made) { Exit-Verdict $me 1 "the account $login was not made" }
            [IO.File]::WriteAllText($secret, $made[0].Trim())
        }
        # No redirection by Start-Process here and below: it hands this script's own output pipe to the child, and the caller
        # would then wait for the server to end.
        $errFile = Join-Path $folder 'serve.err.txt'
        Start-Process cmd.exe -WindowStyle Hidden -ArgumentList ('/d /c ""{0}" serve --config "{1}" 2> "{2}""' -f $exe, $config, $errFile)
        $up = $false
        foreach ($i in 1..40) { Start-Sleep -Milliseconds 250; if (Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue) { $up = $true; break } }
        if (-not $up) { Get-Content (Join-Path $folder 'serve.err.txt') | Select-Object -First 5 | ForEach-Object { Write-Host "  $_" }; Exit-Verdict $me 1 'the server did not start' }
        $tunnels = @()
        if ($Tunnel.Count) {
            $map = Get-LabNodeMap $lab
            foreach ($id in @($Tunnel | ForEach-Object { $_ -split ',' })) {
                $node = @($map.nodes | Where-Object { $_.id -eq $id })[0]
                if (-not $node -or -not $node.PSObject.Properties['ssh']) { Stop-All; Exit-Verdict $me 2 "the node map has no node $id with SSH" }
                $key = if ([IO.Path]::IsPathRooted($node.ssh.keyFile)) { $node.ssh.keyFile } else { Join-Path $lab $node.ssh.keyFile }
                # The far side frees the port of a tunnel that was just closed only after a while, so it is tried again.
                foreach ($try in 1..6) {
                    $p = Start-Process ssh -PassThru -WindowStyle Hidden -ArgumentList @(
                        '-N', '-E', "`"$(Join-Path $folder "tunnel-$id.err.txt")`"", '-i', "`"$key`"", '-o', 'BatchMode=yes', '-o', 'ExitOnForwardFailure=yes', '-o', 'ServerAliveInterval=30', '-p', $node.ssh.port,
                        '-R', "127.0.0.1:${Port}:127.0.0.1:$Port", "$($node.ssh.user)@$($node.address)")
                    Start-Sleep -Seconds 3
                    if (-not $p.HasExited) { break }
                    Start-Sleep -Seconds 5
                }
                if ($p.HasExited) { Stop-All; Exit-Verdict $me 2 "no tunnel to $id (see spare\tunnel-$id.err.txt)" }
                $tunnels += @{ node = $id; pid = $p.Id; startedTicks = $p.StartTime.Ticks }
            }
        }
        [IO.File]::WriteAllText($running, (ConvertTo-Json -InputObject @{ tunnels = @($tunnels) } -Depth 4))
        Write-Host "  host ${name}:$Port, fingerprint $($state.fingerprint) - the node map's server 'spare' carries both"
    }
    'Server' {
        if (-not @(Get-Server).Count) { Exit-Verdict $me 2 'the server does not run: -Action Start' }
        $words = @($Line -split ' ' | Where-Object { $_ })
        $said = @(& $exe @words --config $config 2>&1 | ForEach-Object { "$_" })
        $code = $LASTEXITCODE
        if ($Out) { [IO.File]::WriteAllText($Out, ($said -join "`n")) } else { $said | ForEach-Object { Write-Host "  $_" } }
        if ($code -ne 0) { Exit-Verdict $me 1 "exit $code" }
    }
    'Status' {
        $on = @(Get-Server).Count -gt 0
        Write-Host "  server $(if ($on) { 'runs' } else { 'does not run' }); tunnels: $((Get-Tunnels | ForEach-Object { $_.node }) -join ', ')"
        if ($on) { & $exe account list --config $config 2>&1 | ForEach-Object { Write-Host "  $_" } }
    }
    'Stop' { Stop-All }
    'Erase' {
        Stop-All
        if (Test-Path -LiteralPath $folder) { Remove-FileDoItem -Path $folder -Permanent }
        if (Test-Path -LiteralPath $secret) { Remove-FileDoItem -Path $secret -Permanent }
    }
}
Exit-Verdict $me 0 $Action
