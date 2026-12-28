<#
.SYNOPSIS
    Fast local test loop: silently kill every running instance, rebuild EVERYTHING
    (viewer + Share Manager companion + worker payload) via build.ps1, then relaunch
    the fresh exes locally so a change can be eyeballed immediately.

.DESCRIPTION
    "reinstall" here = "replace the local build and restart it" - the quick dev
    cycle, NOT a run of the real Inno setup.exe. It is a thin wrapper around
    build.ps1 (same rebuild + deploy to the work folders) with two extras:
      1. BEFORE building - stop the viewer, the Share Manager and the Go worker (build.ps1
         stops the worker/companion but not the viewer; a viewer still running from a deploy
         target would lock its own exe and fail the copy).
      2. AFTER building - Start-Process both exes from bin\Release so they run at once.

    Everything is silent (no confirmation prompts): a graceful StopServer over the
    worker's control pipe first (releases the SFTP server + UPnP port map cleanly),
    then a force-kill of any survivors.

    This never creates or pushes a v* tag - it is a LOCAL "сборка", not a release.
    For the real offline installer, use scripts\Build-Installer.ps1.

.PARAMETER NoClean
    Passed through to build.ps1 (skip scripts\Clean-Build.ps1 housekeeping).

.PARAMETER SkipCompanion
    Passed through to build.ps1 (build the viewer only; Share Manager is not rebuilt).

.PARAMETER NoLaunch
    Rebuild + redeploy but do not relaunch anything.

.PARAMETER Tray
    Launch the Share Manager the way Windows does at logon (--tray). Without it the
    Share Manager is started plainly, so whether its window opens is decided by its
    own "Open the manager window at startup" option (off by default = tray icon only).
    Use -Show to force the window open regardless of that option.

.PARAMETER Show
    Force the Share Manager window open (--show), ignoring its startup option - the
    same intent as the viewer's "Share Manager.." button.

.EXAMPLE
    .\reinstall.ps1
    .\reinstall.ps1 -NoClean          # faster: skip the stage/bin/temp housekeeping
    .\reinstall.ps1 -SkipCompanion    # viewer only
#>
param(
    [switch]$NoClean,
    [switch]$SkipCompanion,
    [switch]$NoLaunch,
    [switch]$Tray,
    [switch]$Show
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
. (Join-Path $root 'scripts\lib\FileDoCli.ps1')

# --- 1. silently stop any running instances --------------------------------------

# Best-effort graceful worker shutdown over the named-pipe control channel (mirrors
# build.ps1 Stop-ShareWorker): lets it release the SFTP server + UPnP port map before
# we kill it. Ignored if no worker is up or the pipe refuses.
try {
    $workers = @(Get-FileDoProcesses -Name 'fms-share-worker')
    if ($workers.Count -gt 0) {
        Write-Host "Asking the Android-share worker to stop cleanly.." -ForegroundColor DarkCyan
        $pipe = New-Object System.IO.Pipes.NamedPipeClientStream('.', 'fms-companion', [System.IO.Pipes.PipeDirection]::InOut)
        $pipe.Connect(1000)
        $bytes = [System.Text.Encoding]::UTF8.GetBytes('{"schemaVersion":1,"type":"StopServer"}')
        $pipe.Write($bytes, 0, $bytes.Length); $pipe.Flush()
        $pipe.Dispose()
        foreach ($w in $workers) { [void](Wait-FileDoPid -ProcessId ([int]$w.pid) -Timeout '300ms') }
    }
} catch { }

# Force-kill (no prompts). Stop-FileDoProcess avoids the Stop-Process confirmation dialog.
function Stop-Quiet([string]$procName) {
    $procs = @(Get-FileDoProcesses -Name $procName)
    if ($procs.Count -eq 0) { return }
    foreach ($p in $procs) {
        Write-Host "  killing $procName (pid $($p.pid)).." -ForegroundColor DarkGray
        try { [void](Stop-FileDoProcess -ProcessId ([int]$p.pid) -Name "$procName.exe" -Force -Wait '3s') } catch { }
    }
}

Write-Host "Stopping running instances (viewer, Share Manager, worker).." -ForegroundColor Cyan
Stop-Quiet 'FastMediaSorter_LITE'
Stop-Quiet 'FastMediaSorter_x86'
Stop-Quiet 'FastMediaSorterCompanion'
Stop-Quiet 'fms-share-worker'
[void](Wait-FileDoDuration -Duration '300ms')

# --- 2. rebuild + redeploy everything (reuse build.ps1) --------------------------

# HASHTABLE splatting binds by name. An array of '-NoClean' / '-SkipCompanion' strings
# splats as POSITIONAL values: build.ps1 has no positional parameter, so both landed in
# its $args and were silently ignored (the trap build.ps1 documents above $installerArgs).
$buildArgs = @{}
if ($NoClean)       { $buildArgs.NoClean = $true }
if ($SkipCompanion) { $buildArgs.SkipCompanion = $true }

Write-Host "Rebuilding via build.ps1 $(($buildArgs.Keys | ForEach-Object { "-$_" }) -join ' ').." -ForegroundColor Cyan
& (Join-Path $root 'build.ps1') @buildArgs
if ($LASTEXITCODE -ne 0) {
    Write-Error "build.ps1 failed (exit code $LASTEXITCODE) - not launching."
    exit $LASTEXITCODE
}

# --- 3. relaunch locally from bin\Release ----------------------------------------

if ($NoLaunch) {
    Write-Host "Build complete. -NoLaunch set - nothing started." -ForegroundColor Green
    return
}

$runDir       = Join-Path $root 'bin\Release'
$liteExe      = Join-Path $runDir 'FastMediaSorter_LITE.exe'
$companionExe = Join-Path $runDir 'FastMediaSorterCompanion.exe'

if (Test-FileDoPath -Path $liteExe) {
    Write-Host "Launching the viewer: $liteExe" -ForegroundColor Green
    # Interactive GUI window launch (filedo run --detach hides window); keep native.
    Start-Process -FilePath $liteExe -WorkingDirectory $runDir
} else {
    Write-Warning "Viewer exe not found at $liteExe"
}

if (Test-FileDoPath -Path $companionExe) {
    # Plain launch by default: the Share Manager then honours its own startup option,
    # which is exactly what a local test loop should reproduce. -Tray mimics logon,
    # -Show forces the window.
    $mode = if ($Tray) { 'tray' } elseif ($Show) { 'window (forced)' } else { 'plain (its startup option decides)' }
    Write-Host "Launching Share Manager - $mode`: $companionExe" -ForegroundColor Green
    if ($Tray) {
        # Interactive GUI/tray window launch (filedo run --detach hides window); keep native.
        Start-Process -FilePath $companionExe -WorkingDirectory $runDir -ArgumentList '--tray'
    } elseif ($Show) {
        # Interactive GUI/tray window launch (filedo run --detach hides window); keep native.
        Start-Process -FilePath $companionExe -WorkingDirectory $runDir -ArgumentList '--show'
    } else {
        # Interactive GUI/tray window launch (filedo run --detach hides window); keep native.
        Start-Process -FilePath $companionExe -WorkingDirectory $runDir
    }
} else {
    Write-Warning "Share Manager exe not found at $companionExe (built with -SkipCompanion?)"
}

Write-Host "Reinstall + relaunch complete." -ForegroundColor Cyan
