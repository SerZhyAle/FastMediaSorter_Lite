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

$go = @(@($env:ProgramW6432, $env:ProgramFiles) | Where-Object { $_ } | ForEach-Object { Join-Path $_ 'Go\bin\go.exe' }) +
      @(Get-Command go -All -ErrorAction SilentlyContinue | ForEach-Object Source) |
      Where-Object { (Test-Path -LiteralPath $_) -and ((& $_ env GOHOSTARCH) -eq 'amd64') } | Select-Object -First 1
if (-not $go -or -not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host 'Run-ExchangeKitSample: COULD NOT VERIFY (dotnet or a 64-bit Go toolchain is missing)'
    exit 2
}

& (Join-Path $PSHOME 'pwsh.exe') -NoProfile -File (Join-Path $PSScriptRoot 'Pack-ExchangeKit.ps1')
if ($LASTEXITCODE -ne 0) { Write-Host 'Run-ExchangeKitSample: FAIL (pack)'; exit 1 }

$id = [guid]::NewGuid().ToString('N').Substring(0, 8)
$work = Join-Path $root "temp\exchange-kit-sample-$id"
$registryKey = "Software\SZA\ExchangeKitSample-$id"
New-Item -ItemType Directory -Force $work | Out-Null
$fixtureExe = Join-Path $work 'fixture.exe'
$fixture = $null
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
    New-Item -ItemType Directory -Force $workerData, $sharedFolder | Out-Null
    Set-Content -LiteralPath (Join-Path $workerData 'settings.json') -Value '{"lanOnly":true}' -Encoding utf8NoBOM
    $pipeName = "fms-kit-sample-$id"
    $defaultShares = @($env:ProgramData, $env:LOCALAPPDATA) |
        ForEach-Object { Join-Path $_ 'FastMediaSorterCompanion\shares.json' }
    $snapshot = {
        $pipe = [bool](@([IO.Directory]::GetFiles('\\.\pipe\')) -match '\\fms-companion$')
        $hashes = $defaultShares | Where-Object { Test-Path -LiteralPath $_ } | ForEach-Object { (Get-FileHash -LiteralPath $_).Hash }
        "pipe=$pipe shares=$($hashes -join ',')"
    }
    $before = & $snapshot
    try {
        & $sampleExe --share-worker (Join-Path $root 'payload\companion\fms-share-worker.exe') $workerData $pipeName $sharedFolder
        if ($LASTEXITCODE -ne 0) { throw "share worker check failed (exit $LASTEXITCODE)" }
        if (-not (Test-Path -LiteralPath (Join-Path $workerData 'shares.json'))) { throw 'the sample worker kept no state in its own data folder' }
        $after = & $snapshot
        if ($after -ne $before) { throw "the Share Manager's worker changed: before [$before] after [$after]" }
    } finally {
        Get-CimInstance Win32_Process -Filter "Name='fms-share-worker.exe'" |
            Where-Object { $_.CommandLine -and $_.CommandLine.Contains($pipeName) } |
            ForEach-Object { Stop-Process -Id $_.ProcessId -Force -Confirm:$false; Wait-Process -Id $_.ProcessId -Timeout 5 -ErrorAction SilentlyContinue }
    }

    $probe = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $probe.Start()
    $port = $probe.LocalEndpoint.Port
    $probe.Stop()
    $startFixture = {
        param([string]$Name)
        $readyFile = Join-Path $work "$Name-ready.json"
        $process = Start-Process -FilePath $fixtureExe -PassThru -WindowStyle Hidden -ArgumentList @(
            '--listen', "127.0.0.1:$port", '--public-endpoint', "127.0.0.1:$port", '--emulator-host', '127.0.0.1',
            '--control', '127.0.0.1:0', '--data-dir', "`"$(Join-Path $work $Name)`"", '--ready-file', "`"$readyFile`"")
        for ($i = 0; $i -lt 100 -and -not (Test-Path -LiteralPath $readyFile); $i++) {
            if ($process.HasExited) { throw "the fixture exited with $($process.ExitCode)" }
            Start-Sleep -Milliseconds 100
        }
        $process
        Get-Content -LiteralPath $readyFile -Raw | ConvertFrom-Json
    }
    $fixture, $info = & $startFixture 'server'

    $info.password | & $sampleExe $info.connectionString $info.login $registryKey (Join-Path $work 'secrets')
    if ($LASTEXITCODE -ne 0) { throw "the sample run failed (exit $LASTEXITCODE)" }

    # FMSWIN-0939: a file received through ReceiveFilesAsync, and one sent to the fixture peer
    $info.password | & $sampleExe --files $info.controlAddr $info.connectionString $info.login "$registryKey\files" (Join-Path $work 'files-secrets')
    if ($LASTEXITCODE -ne 0) { throw "the file delivery check failed (exit $LASTEXITCODE)" }

    # FMSWIN-0957: publish a folder via the packaged worker, browse and list files from a second device over the tunnel, then unpublish
    $packagedWorker = Join-Path $out 'fms-share-worker\fms-share-worker.exe'
    if (-not (Test-Path -LiteralPath $packagedWorker -PathType Leaf)) {
        throw "packaged worker missing beside sample host output: $packagedWorker"
    }
    $pubData = Join-Path $work 'pub-worker-data'
    $pubFolder = Join-Path $work 'pub-shared'
    New-Item -ItemType Directory -Force $pubData, $pubFolder | Out-Null
    Set-Content -LiteralPath (Join-Path $pubData 'settings.json') -Value '{"lanOnly":true}' -Encoding utf8NoBOM
    Set-Content -LiteralPath (Join-Path $pubFolder 'hello.txt') -Value 'published through Sza.ExchangeKit' -Encoding utf8NoBOM
    $pubPipe = "fms-kit-pub-$id"
    $pubReady = Join-Path $work 'pub-ready.txt'
    $pubStop = Join-Path $work 'pub-stop.txt'
    $pubGone = Join-Path $work 'pub-gone.txt'
    $pubProc = $null
    try {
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
        for ($i = 0; $i -lt 200 -and -not (Test-Path -LiteralPath $pubReady); $i++) {
            if ($pubProc.HasExited) {
                $errOut = $pubProc.StandardError.ReadToEnd()
                throw "publish host exited early ($($pubProc.ExitCode)): $errOut"
            }
            Start-Sleep -Milliseconds 100
        }
        if (-not (Test-Path -LiteralPath $pubReady)) { throw 'publish host did not publish in time' }
        $publishedId = (Get-Content -LiteralPath $pubReady -Raw).Trim()
        $info.password | & $sampleExe --browse-published $publishedId 'hello.txt' $info.connectionString $info.login "$registryKey\pub-peer" (Join-Path $work 'pub-peer-secrets') $pubStop $pubGone
        if ($LASTEXITCODE -ne 0) { throw "second-device browse/unpublish check failed (exit $LASTEXITCODE)" }
        if (-not $pubProc.WaitForExit(15000)) { throw 'publish host did not exit after unpublish' }
        if ($pubProc.ExitCode -ne 0) {
            $errOut = $pubProc.StandardError.ReadToEnd()
            throw "publish host failed (exit $($pubProc.ExitCode)): $errOut"
        }
    } finally {
        if ($pubProc -and -not $pubProc.HasExited) { $pubProc.Kill(); $pubProc.WaitForExit(5000) | Out-Null }
        Get-CimInstance Win32_Process -Filter "Name='fms-share-worker.exe'" |
            Where-Object { $_.CommandLine -and $_.CommandLine.Contains($pubPipe) } |
            ForEach-Object { Stop-Process -Id $_.ProcessId -Force -Confirm:$false; Wait-Process -Id $_.ProcessId -Timeout 5 -ErrorAction SilentlyContinue }
    }

    # FMSWIN-0925: sign-in inputs, entries, revocation and sign-out; then the same address with a new certificate
    $account = @($info.connectionString, $info.login, "$registryKey\account", (Join-Path $work 'account-secrets'))
    $info.password | & $sampleExe --account $info.controlAddr @account
    if ($LASTEXITCODE -ne 0) { throw "the account check failed (exit $LASTEXITCODE)" }
    $fixture.Kill(); $fixture.WaitForExit(5000) | Out-Null
    $password = $info.password
    $fixture, $null = & $startFixture 'server-new-key'
    $password | & $sampleExe --changed-key - @account
    $code = $LASTEXITCODE
} catch {
    Write-Host "  $($_.Exception.Message)"
} finally {
    if ($fixture -and -not $fixture.HasExited) { $fixture.Kill(); $fixture.WaitForExit(5000) | Out-Null }
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($registryKey, $false)
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}

if ($code -ne 0) { Write-Host "Run-ExchangeKitSample: FAIL (exit $code)"; exit 1 }
Write-Host 'Run-ExchangeKitSample: PASS'
exit 0
