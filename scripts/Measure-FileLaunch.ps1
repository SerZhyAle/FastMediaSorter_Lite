<#
.SYNOPSIS
    Time from the start of the viewer to the first picture or video on screen, per file (FMSWIN-0782).

.DESCRIPTION
    Starts a built 64-bit viewer with each file -Runs times, the way Explorer does, with FMS_UI_TIMING=1. The viewer
    then writes one line to its own log, "Launch timing: picture | 612 ms" (a video says "video"): a picture counts
    from the start of the process to the end of its first drawing, a video to the first output of the engine. The
    script reads that line back, closes the window and prints the median, the best and every run.

    It prints numbers and never a verdict. To compare two builds on a machine that is doing other work, give both:
    the runs alternate, so a change of the load hits both alike.

        pwsh -NoProfile -File scripts\Measure-FileLaunch.ps1 -Exe bin\Release\FastMediaSorter_LITE.exe -File photo.jpg, clip.mp4
        pwsh -NoProfile -File scripts\Measure-FileLaunch.ps1 -Exe old\FastMediaSorter_LITE.exe, new\FastMediaSorter_LITE.exe -File photo.jpg

    The viewer opens for real, with the settings of the person running the script, and remembers the last file shown
    as it always does. A running viewer would take the file over, so the script stops when there is one.

    Exit codes: 0 measured, 2 could not measure.

.PARAMETER Exe             One or more built viewers.
.PARAMETER File            One or more media files.
.PARAMETER Runs            Runs of every viewer with every file.
.PARAMETER TimeoutSeconds  How long one run may take to show its file.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string[]]$Exe,
    [Parameter(Mandatory)][string[]]$File,
    [ValidateRange(1, 100)][int]$Runs = 7,
    [ValidateRange(1, 300)][int]$TimeoutSeconds = 30
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\ViewerLog.ps1')

$viewerNames = 'FastMediaSorter_LITE', 'FastMediaSorter_x86'
$linePattern = '^Launch timing: (?<what>\w+) \| (?<ms>\d+) ms'

function Stop-Unmeasured([string]$Reason) {
    Write-Host "COULD NOT MEASURE: $Reason"
    exit 2
}

# The two places AppFileLogger writes to: beside the exe, else under the local profile.
function Get-LogDirs([string]$ExePath) {
    @(
        (Split-Path -Parent $ExePath)
        (Join-Path $env:LOCALAPPDATA 'SZA\FastMediaSorter\logs')
    )
}

function Measure-Launch([string]$ExePath, [string]$MediaPath) {
    foreach ($vn in $viewerNames) {
        if (Test-FileDoProcessRunning -Name $vn) {
            Stop-Unmeasured 'a viewer is running and would take the file over. Close it first.'
        }
    }
    $before = @(foreach ($dir in Get-LogDirs $ExePath) { Get-ViewerLogSnapshot -Directory $dir -FastNative })

    # native: sets FMS_UI_TIMING env var and drives graceful CloseMainWindow() loop
    $start = [Diagnostics.ProcessStartInfo]::new($ExePath)
    $start.UseShellExecute = $false
    $start.ArgumentList.Add($MediaPath)
    $start.Environment['FMS_UI_TIMING'] = '1'
    $process = [Diagnostics.Process]::Start($start)
    try {
        $ms = $null
        $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
        while ($null -eq $ms -and -not $process.HasExited -and [DateTime]::UtcNow -lt $deadline) {
            Start-Sleep -Milliseconds 200   # native: inside the timed launch, a subprocess would perturb it
            foreach ($snap in $before) {
                foreach ($line in (Read-ViewerLogNewText -Snapshot $snap -FastNative) -split "`r?`n") {
                    if ($line -match $linePattern) { $ms = [int]$Matches.ms; break }
                }
            }
        }
        # Asked again every second: the window Windows calls the main one can be a system overlay on the process.
        $closeBy = [DateTime]::UtcNow.AddSeconds(15)
        while (-not $process.HasExited -and [DateTime]::UtcNow -lt $closeBy) {
            $process.Refresh()
            [void]$process.CloseMainWindow()
            [void]$process.WaitForExit(1000)
        }
        if (-not $process.HasExited) { Stop-Unmeasured "the viewer did not close (process $($process.Id))." }
        return $ms
    }
    finally { $process.Dispose() }
}

$exes = foreach ($item in $Exe) {
    if (-not (Test-FileDoPath -Path $item -PathType Leaf)) { Stop-Unmeasured "no such viewer: $item" }
    Resolve-FileDoPath -Path $item
}
$files = foreach ($item in $File) {
    if (-not (Test-FileDoPath -Path $item -PathType Leaf)) { Stop-Unmeasured "no such file: $item" }
    Resolve-FileDoPath -Path $item
}

$taken = @{}
foreach ($round in 1..$Runs) {
    foreach ($media in $files) {
        foreach ($viewer in $exes) {
            $ms = Measure-Launch $viewer $media
            if ($null -eq $ms) {
                Stop-Unmeasured "no launch line from $viewer for $(Split-Path -Leaf $media). A build older than FMSWIN-0782 writes none."
            }
            $key = "$viewer|$media"
            if (-not $taken.ContainsKey($key)) { $taken[$key] = [Collections.Generic.List[int]]::new() }
            $taken[$key].Add($ms)
        }
    }
}

$rows = foreach ($media in $files) {
    foreach ($viewer in $exes) {
        $all = $taken["$viewer|$media"]
        $sorted = @($all | Sort-Object)
        [pscustomobject]@{
            File   = Split-Path -Leaf $media
            Viewer = $viewer
            Median = $sorted[[math]::Floor(($sorted.Count - 1) / 2)]
            Best   = $sorted[0]
            Runs   = $all -join ' '
        }
    }
}
$rows | Format-Table -AutoSize | Out-String -Width 240 | Write-Host
exit 0
