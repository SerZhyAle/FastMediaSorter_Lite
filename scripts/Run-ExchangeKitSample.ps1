<#
.SYNOPSIS
    Runs the exchange kit sample host against a disposable local test server (FMSWIN-0902).

.DESCRIPTION
    Packs Sza.ExchangeKit into the local feed, builds tests/ExchangeKit.SampleHost (which references only that
    package) and the exchange-server fault fixture, starts the fixture on loopback, signs the sample in and prints
    the account's device list; then checks every sign-in input, the stored entries, a revoked device,
    sign-out and a changed server certificate (FMSWIN-0925), and a file each way with the fixture peer (FMSWIN-0939). It also checks the Drive configuration in three offline sample processes.
    The fixture, its data, the sample's registry key and its secrets folder are removed.

.NOTES
    Exit codes: 0 - the list holds the sample's own device; 1 - a step failed; 2 - could not verify (a tool is missing).
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

function Stop-SampleWorkers([string]$PipeSubstring) {
    # Filtered here, not by -Cmdline: a FileDO build without --cmdline would answer every worker.
    $matchedPids = @(Get-FileDoProcessDetails -Name 'fms-share-worker.exe' |
        Where-Object { ([string]$_.commandLine).Contains($PipeSubstring) } |
        ForEach-Object { [int]$_.pid })
    foreach ($workerPid in $matchedPids) {
        try { [void](Stop-FileDoProcess -ProcessId $workerPid -Name 'fms-share-worker' -Force) } catch { }
        [void](Wait-FileDoPid -ProcessId $workerPid -Timeout '5s')
    }
}

$go = @(@($env:ProgramW6432, $env:ProgramFiles) | Where-Object { $_ } | ForEach-Object { Join-Path $_ 'Go\bin\go.exe' }) +
      @(Get-Command go -All -ErrorAction SilentlyContinue | ForEach-Object Source) |
      Where-Object { (Test-FileDoPath -Path $_ -PathType Leaf) -and ((& $_ env GOHOSTARCH) -eq 'amd64') } | Select-Object -First 1
if (-not $go -or -not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host 'Run-ExchangeKitSample: COULD NOT VERIFY (dotnet or a 64-bit Go toolchain is missing)'
    exit 2
}

& (Join-Path $PSHOME 'pwsh.exe') -NoProfile -File (Join-Path $PSScriptRoot 'Pack-ExchangeKit.ps1')
if ($LASTEXITCODE -ne 0) { Write-Host 'Run-ExchangeKitSample: FAIL (pack)'; exit 1 }

$id = [guid]::NewGuid().ToString('N').Substring(0, 8)
$work = Join-Path $root "temp\exchange-kit-sample-$id"
$registryKey = "Software\SZA\ExchangeKitSample-$id"
[void](New-FileDoDirectory -Path $work)
$fixtureExe = Join-Path $work 'fixture.exe'
$fixturePid = 0
$code = 1
try {
    $saved = @{ GOARCH = $env:GOARCH; CGO_ENABLED = $env:CGO_ENABLED }
    Push-Location (Join-Path $root 'exchange-server')
    try {
        $env:GOARCH = 'amd64'
        $env:CGO_ENABLED = '0'
        & $go build -buildvcs=false -o $fixtureExe ./cmd/exchange-fault-fixture
        if ($LASTEXITCODE -ne 0) { throw 'go build of the fixture failed' }
    } finally {
        Pop-Location
        $env:GOARCH = $saved.GOARCH
        $env:CGO_ENABLED = $saved.CGO_ENABLED
    }

    $out = Join-Path $work 'sample'
    & dotnet build (Join-Path $root 'tests\ExchangeKit.SampleHost\ExchangeKit.SampleHost.vbproj') -c Release -o $out --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'dotnet build of the sample failed' }

    $sampleExe = Join-Path $out 'ExchangeKit.SampleHost.exe'
    foreach ($driveMode in @('default', 'partial', 'complete')) {
        & $sampleExe --drive-config $driveMode $registryKey (Join-Path $work "drive-$driveMode")
        if ($LASTEXITCODE -ne 0) { throw "Drive configuration check failed ($driveMode, exit $LASTEXITCODE)" }
    }

    # FMSWIN-0921: a disposable worker on its own pipe and data folder, beside whatever the Share Manager runs.
    # lanOnly is seeded so the worker never asks the router for a port mapping.
    $workerData = Join-Path $work 'worker-data'
    $sharedFolder = Join-Path $work 'shared'
    [void](New-FileDoDirectory -Path @($workerData, $sharedFolder))
    [void](Write-FileDoText -Path (Join-Path $workerData 'settings.json') -Text '{"lanOnly":true}' -Replace)
    $pipeName = "fms-kit-sample-$id"
    $defaultShares = @($env:ProgramData, $env:LOCALAPPDATA) |
        ForEach-Object { Join-Path $_ 'FastMediaSorterCompanion\shares.json' }
    $snapshot = {
        $pipe = [bool](@([IO.Directory]::GetFiles('\\.\pipe\')) -match '\\fms-companion$') # native: Windows named-pipe namespace \\.\pipe\ is not a regular filesystem directory
        $hashes = $defaultShares | Where-Object { Test-FileDoPath -Path $_ -PathType Leaf } | ForEach-Object { Get-FileDoSha256 -Path $_ -Upper }
        "pipe=$pipe shares=$($hashes -join ',')"
    }
    $before = & $snapshot
    try {
        & $sampleExe --share-worker (Join-Path $root 'payload\companion\fms-share-worker.exe') $workerData $pipeName $sharedFolder
        if ($LASTEXITCODE -ne 0) { throw "share worker check failed (exit $LASTEXITCODE)" }
        if (-not (Test-FileDoPath -Path (Join-Path $workerData 'shares.json') -PathType Leaf)) { throw 'the sample worker kept no state in its own data folder' }
        $after = & $snapshot
        if ($after -ne $before) { throw "the Share Manager's worker changed: before [$before] after [$after]" }
    } finally {
        Stop-SampleWorkers $pipeName
    }

    $probe = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $probe.Start()
    $port = $probe.LocalEndpoint.Port
    $probe.Stop()
    $startFixture = {
        param([string]$Name)
        $readyFile = Join-Path $work "$Name-ready.json"
        $runRes = Invoke-FileDoCommand -Program $fixtureExe -Detach -ArgumentList @(
            '--listen', "127.0.0.1:$port", '--public-endpoint', "127.0.0.1:$port", '--emulator-host', '127.0.0.1',
            '--control', '127.0.0.1:0', '--data-dir', (Join-Path $work $Name), '--ready-file', $readyFile)
        $procId = [int]$runRes.id
        if ($procId -le 0) { throw 'the fixture did not report a process id' }
        for ($i = 0; $i -lt 100 -and -not (Test-FileDoPath -Path $readyFile -PathType Leaf); $i++) {
            if (@(Get-FileDoProcessDetails -ProcessId $procId).Count -eq 0) {
                throw "the fixture (pid $procId) exited before writing ready file"
            }
            [void](Wait-FileDoDuration -Duration '100ms')
        }
        if (-not (Test-FileDoPath -Path $readyFile -PathType Leaf)) {
            throw "the fixture did not write $readyFile in time"
        }
        $procId
        Read-FileDoText -Path $readyFile | ConvertFrom-Json
    }
    $fixturePid, $info = & $startFixture 'server'

    $info.password | & $sampleExe $info.connectionString $info.login $registryKey (Join-Path $work 'secrets')
    if ($LASTEXITCODE -ne 0) { throw "the sample run failed (exit $LASTEXITCODE)" }

    # FMSWIN-0939: a file received through ReceiveFilesAsync, and one sent to the fixture peer
    $info.password | & $sampleExe --files $info.controlAddr $info.connectionString $info.login "$registryKey\files" (Join-Path $work 'files-secrets')
    if ($LASTEXITCODE -ne 0) { throw "the file delivery check failed (exit $LASTEXITCODE)" }

    # FMSWIN-0957: publish a folder via the packaged worker, browse and list files from a second device over the tunnel, then unpublish
    $packagedWorker = Join-Path $out 'fms-share-worker\fms-share-worker.exe'
    if (-not (Test-FileDoPath -Path $packagedWorker -PathType Leaf)) {
        throw "packaged worker missing beside sample host output: $packagedWorker"
    }
    $pubData = Join-Path $work 'pub-worker-data'
    $pubFolder = Join-Path $work 'pub-shared'
    [void](New-FileDoDirectory -Path @($pubData, $pubFolder))
    [void](Write-FileDoText -Path (Join-Path $pubData 'settings.json') -Text '{"lanOnly":true}' -Replace)
    [void](Write-FileDoText -Path (Join-Path $pubFolder 'hello.txt') -Text 'published through Sza.ExchangeKit' -Replace)
    $pubPipe = "fms-kit-pub-$id"
    $pubReady = Join-Path $work 'pub-ready.txt'
    $pubStop = Join-Path $work 'pub-stop.txt'
    $pubGone = Join-Path $work 'pub-gone.txt'
    $pubProc = $null
    try {
        # native: requires redirected StandardInput password pipe and StandardError capture
        $psi = [System.Diagnostics.ProcessStartInfo]::new($sampleExe)
        $psi.UseShellExecute = $false
        $psi.RedirectStandardInput = $true
        $psi.RedirectStandardOutput = $true
        $psi.RedirectStandardError = $true
        foreach ($arg in @('--publish', '-', $pubData, $pubPipe, $pubFolder, $info.connectionString, $info.login,
                           "$registryKey\pub-host", (Join-Path $work 'pub-host-secrets'), $pubReady, $pubStop, $pubGone)) {
            $psi.ArgumentList.Add($arg)
        }
        $pubProc = [System.Diagnostics.Process]::Start($psi)
        $pubProc.StandardInput.WriteLine($info.password)
        $pubProc.StandardInput.Close()
        for ($i = 0; $i -lt 200 -and -not (Test-FileDoPath -Path $pubReady -PathType Leaf); $i++) {
            if ($pubProc.HasExited) {
                $errOut = $pubProc.StandardError.ReadToEnd()
                throw "publish host exited early ($($pubProc.ExitCode)): $errOut"
            }
            [void](Wait-FileDoDuration -Duration '100ms')
        }
        if (-not (Test-FileDoPath -Path $pubReady -PathType Leaf)) { throw 'publish host did not publish in time' }
        $publishedId = (Read-FileDoText -Path $pubReady).Trim()
        $info.password | & $sampleExe --browse-published $publishedId 'hello.txt' $info.connectionString $info.login "$registryKey\pub-peer" (Join-Path $work 'pub-peer-secrets') $pubStop $pubGone
        if ($LASTEXITCODE -ne 0) { throw "second-device browse/unpublish check failed (exit $LASTEXITCODE)" }
        if (-not $pubProc.WaitForExit(15000)) { throw 'publish host did not exit after unpublish' } # native: in-memory Process handle wait needed for ExitCode and StandardError
        if ($pubProc.ExitCode -ne 0) {
            $errOut = $pubProc.StandardError.ReadToEnd()
            throw "publish host failed (exit $($pubProc.ExitCode)): $errOut"
        }
    } finally {
        if ($pubProc -and -not $pubProc.HasExited) { try { [void](Stop-FileDoProcess -ProcessId $pubProc.Id -Force) } catch { $pubProc.Kill() }; [void](Wait-FileDoPid -ProcessId $pubProc.Id -Timeout '5s') }
        Stop-SampleWorkers $pubPipe
    }

    # FMSWIN-0925: sign-in inputs, entries, revocation and sign-out; then the same address with a new certificate
    $account = @($info.connectionString, $info.login, "$registryKey\account", (Join-Path $work 'account-secrets'))
    $info.password | & $sampleExe --account $info.controlAddr @account
    if ($LASTEXITCODE -ne 0) { throw "the account check failed (exit $LASTEXITCODE)" }
    if ($fixturePid -gt 0) {
        try { [void](Stop-FileDoProcess -ProcessId $fixturePid -Force) } catch { }
        [void](Wait-FileDoPid -ProcessId $fixturePid -Timeout '5s')
        $fixturePid = 0
    }
    $password = $info.password
    $fixturePid, $null = & $startFixture 'server-new-key'
    $password | & $sampleExe --changed-key - @account
    $code = $LASTEXITCODE
} catch {
    Write-Host "  $($_.Exception.Message)"
} finally {
    if ($fixturePid -gt 0) {
        try { [void](Stop-FileDoProcess -ProcessId $fixturePid -Force) } catch { }
        [void](Wait-FileDoPid -ProcessId $fixturePid -Timeout '5s')
    }
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($registryKey, $false) # native: delete test HKCU subkey tree (registry provider)
    Remove-FileDoItem -Path $work -Permanent -IgnoreErrors
}

if ($code -ne 0) { Write-Host "Run-ExchangeKitSample: FAIL (exit $code)"; exit 1 }
Write-Host 'Run-ExchangeKitSample: PASS'
exit 0
