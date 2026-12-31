<#
.SYNOPSIS
    Proves that the built modern viewer starts cleanly through load, shown, and empty-state layout (FMSWIN-1484).

.DESCRIPTION
    A startup crash such as the FMSWIN-1460 stack overflow (0xC00000FD) passed every static and
    version-reporting check because `version --json` exits before creating any window. This gate
    launches each built `FastMediaSorter_LITE.exe` in its isolated offscreen start-check mode
    (`FMS_START_CHECK=1`, `FMS_START_CHECK_OUT=<temp json>`), which skips single-instance locks,
    forwarding, sibling registration, association prompts, saved-folder restore, the welcome
    wizard, and registry writes, verifies the empty-state startup path twice, writes a JSON verdict,
    and exits. The viewer writes its session log beside its exe, and the folder under test is what
    gets packed: after a pass the log of this very process is deleted, after a failure it is kept
    and named (FMSWIN-1516).

    Runs where the modern viewer artifact is produced: build.ps1 on bin\Release before deploying,
    scripts\Build-Installer.ps1 on its stage before ISCC, scripts\Release.ps1 on the staged package,
    publishing\msix\build-msix.ps1 on its stage, and .github\workflows\release.yml before publishing.
    See scripts\check-placement.jsonl.

.PARAMETER Path
    Folders containing `FastMediaSorter_LITE.exe` or direct paths to `FastMediaSorter_LITE.exe`.
    `pwsh -File` binds "a,b" as one string, so commas separate entries too.

.PARAMETER TimeoutSeconds
    Maximum time to wait for the viewer start check to exit. Default: 30.

.PARAMETER ResultFile
    Fixture mode (no binary launched): judges a JSON file containing either a wrapper
    `{"exitCode": 0, "result": {"status": "ok", "version": "...", "shown": true, "emptyStateActionCount": 2}}`
    or raw viewer result JSON paired with `-FixtureExitCode`.

.PARAMETER FixtureExitCode
    Exit code to pair with a raw viewer result JSON file in `-ResultFile` mode. Default: 0.

.NOTES
    Exit codes (CHECK-VERDICT):
      0 - every checked viewer started cleanly and reported status ok with shown=true and >=1 action;
      1 - a viewer crashed, timed out, exited non-zero, or wrote missing/invalid/failing start-check JSON;
      2 - could not verify (no path named, missing exe, non-interactive session, or missing fixture file).
    The last line is `Test-ViewerStartGate: <WORD> (..)`.
#>
[CmdletBinding()]
param(
    [string[]]$Path = @(),
    [ValidateRange(1, 300)][int]$TimeoutSeconds = 30,
    [string]$ResultFile = '',
    [int]$FixtureExitCode = 0
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

$check = 'Test-ViewerStartGate'

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict $check 2 'the check itself failed'
}

function Format-ExitCode([int]$Code) {
    if ($Code -lt 0) {
        $unsigned = [BitConverter]::ToUInt32([BitConverter]::GetBytes($Code), 0)
        return ("{0} (0x{1:X8})" -f $Code, $unsigned)
    }
    return [string]$Code
}

function Judge-ViewerStartResult([int]$ExitCode, [string]$ResultJsonText) {
    if ($ExitCode -ne 0) {
        $baseDetail = "exited $(Format-ExitCode $ExitCode)"
        if (-not [string]::IsNullOrWhiteSpace($ResultJsonText)) {
            try {
                $errObj = $ResultJsonText | ConvertFrom-Json -ErrorAction Stop
                $errDetailProp = $errObj.PSObject.Properties['detail']
                if ($errDetailProp -and $null -ne $errDetailProp.Value) {
                    $errDetailText = [string]$errDetailProp.Value
                    if (-not [string]::IsNullOrWhiteSpace($errDetailText)) {
                        return @{ Ok = $false; Detail = "$baseDetail ($errDetailText)" }
                    }
                }
            } catch {
                # Keep the raw exit code message when the partial result file is not valid JSON.
            }
        }
        return @{ Ok = $false; Detail = $baseDetail }
    }
    if ([string]::IsNullOrWhiteSpace($ResultJsonText)) {
        return @{ Ok = $false; Detail = 'exited 0 without writing start-check result JSON' }
    }
    try {
        $obj = $ResultJsonText | ConvertFrom-Json -ErrorAction Stop
    } catch {
        return @{ Ok = $false; Detail = "start-check result is not valid JSON: $($_.Exception.Message)" }
    }
    $statusProp = $obj.PSObject.Properties['status']
    $shownProp = $obj.PSObject.Properties['shown']
    $countProp = $obj.PSObject.Properties['emptyStateActionCount']
    $versionProp = $obj.PSObject.Properties['version']
    $detailProp = $obj.PSObject.Properties['detail']

    $statusVal = if ($statusProp -and $null -ne $statusProp.Value) { [string]$statusProp.Value } else { '' }
    $shownVal = if ($shownProp -and $null -ne $shownProp.Value) { [bool]$shownProp.Value } else { $false }
    $countVal = if ($countProp -and $null -ne $countProp.Value) { [int]$countProp.Value } else { 0 }
    $versionVal = if ($versionProp -and $null -ne $versionProp.Value) { [string]$versionProp.Value } else { '' }
    $detailVal = if ($detailProp -and $null -ne $detailProp.Value) { [string]$detailProp.Value } else { '' }

    if ($statusVal -cne 'ok') {
        $extra = if ($detailVal) { " ($detailVal)" } else { '' }
        return @{ Ok = $false; Detail = "status='$statusVal'$extra" }
    }
    if (-not $shownVal) {
        return @{ Ok = $false; Detail = "shown=$shownVal (expected True)" }
    }
    if ($countVal -lt 1) {
        return @{ Ok = $false; Detail = "emptyStateActionCount=$countVal (expected >= 1)" }
    }
    return @{ Ok = $true; Detail = "version=$versionVal shown=$shownVal emptyStateActionCount=$countVal" }
}

if ($ResultFile -ne '') {
    Write-Subject $check "fixture $ResultFile"
    if (-not (Test-FileDoPath -Path $ResultFile -PathType Leaf)) {
        Exit-Verdict $check 2 "missing fixture file: $ResultFile"
    }
    $raw = Read-FileDoText -Path $ResultFile -Encoding 'utf-8' -MaxBytes '1MB'
    $exitToJudge = $FixtureExitCode
    $jsonToJudge = $raw
    try {
        $parsed = $raw | ConvertFrom-Json -ErrorAction Stop
        $hasExit = ($null -ne $parsed.PSObject.Properties['exitCode'])
        $hasResult = ($null -ne $parsed.PSObject.Properties['result'])
        if ($hasExit) {
            $exitToJudge = [int]$parsed.exitCode
            if ($hasResult) {
                $jsonToJudge = if ($null -eq $parsed.result) { '' } else { $parsed.result | ConvertTo-Json -Compress -Depth 4 }
            } else {
                $jsonToJudge = ''
            }
        }
    } catch {
        # Let Judge-ViewerStartResult report invalid JSON as FAIL (exit 1).
        $jsonToJudge = $raw
    }
    $verdict = Judge-ViewerStartResult -ExitCode $exitToJudge -ResultJsonText $jsonToJudge
    if (-not $verdict.Ok) {
        Exit-Verdict $check 1 $verdict.Detail
    }
    Exit-Verdict $check 0 "fixture ok; $($verdict.Detail)"
}

$entries = @($Path | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($entries.Count -eq 0) {
    Exit-Verdict $check 2 'no path named in -Path'
}
Write-Subject $check "$($entries.Count) viewer artifact(s), timeout ${TimeoutSeconds}s"

if (-not [Environment]::UserInteractive) {
    Exit-Verdict $check 2 'no interactive desktop (a service session)'
}

$exes = [Collections.Generic.List[string]]::new()
foreach ($entry in $entries) {
    if (Test-FileDoPath -Path $entry -PathType Container) {
        $candidate = Join-Path $entry 'FastMediaSorter_LITE.exe'
        if (-not (Test-FileDoPath -Path $candidate -PathType Leaf)) {
            Exit-Verdict $check 2 "no FastMediaSorter_LITE.exe in $entry"
        }
        $exes.Add((Resolve-FileDoPath -Path $candidate))
    } elseif (Test-FileDoPath -Path $entry -PathType Leaf) {
        $exes.Add((Resolve-FileDoPath -Path $entry))
    } else {
        Exit-Verdict $check 2 "path not found: $entry"
    }
}

$failures = [Collections.Generic.List[string]]::new()
$details = [Collections.Generic.List[string]]::new()

foreach ($exe in $exes) {
    $outFile = Join-Path ([IO.Path]::GetTempPath()) ("fms-start-check-" + [guid]::NewGuid().ToString('N') + '.json')
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $proc = $null
    $stderrTask = $null
    try {
        # Native ProcessStartInfo: passes isolated FMS_START_CHECK env vars with bounded wait.
        $psi = [Diagnostics.ProcessStartInfo]::new($exe)
        $psi.UseShellExecute = $false
        $psi.WorkingDirectory = [IO.Path]::GetDirectoryName($exe)
        $psi.RedirectStandardError = $true
        $psi.StandardErrorEncoding = [Text.Encoding]::UTF8
        $psi.Environment['FMS_START_CHECK'] = '1'
        $psi.Environment['FMS_START_CHECK_OUT'] = $outFile
        $psi.Environment['DOTNET_DISABLE_GUI_ERRORS'] = '1'

        $proc = [Diagnostics.Process]::Start($psi)
        if ($null -eq $proc) {
            $failures.Add("$(Split-Path $exe -Leaf): failed to start process")
            continue
        }
        $stderrTask = $proc.StandardError.ReadToEndAsync()
        $finished = $proc.WaitForExit($TimeoutSeconds * 1000)
        $sw.Stop()
        if (-not $finished) {
            try { $proc.Kill($true) } catch { }
            $stderrSnippet = ''
            if ($null -ne $stderrTask) {
                try {
                    if ($stderrTask.Wait(1000)) {
                        $stderrSnippet = (($stderrTask.Result -split '\r?\n' | Where-Object { $_ -and $_.Trim() } | Select-Object -First 3) -join ' | ').Trim()
                    }
                } catch { }
            }
            $timeoutMsg = "$(Split-Path $exe -Leaf): did not finish start check within $TimeoutSeconds s"
            if ($stderrSnippet) { $timeoutMsg += " (stderr: $stderrSnippet)" }
            $failures.Add($timeoutMsg)
            continue
        }
        $exitCode = $proc.ExitCode
        # Named by process id, so a log that was there before stays.
        $ownLogs = @(Get-FileDoFiles -Path ([IO.Path]::GetDirectoryName($exe)) -Name "viewer-*-$($proc.Id)-*.log" -Depth 1)
        $stderrText = ''
        if ($null -ne $stderrTask) {
            try {
                if ($stderrTask.Wait(2000)) { $stderrText = $stderrTask.Result }
            } catch { }
        }
        $jsonText = ''
        if (Test-FileDoPath -Path $outFile -PathType Leaf) {
            $jsonText = Read-FileDoText -Path $outFile -Encoding 'utf-8' -MaxBytes '1MB'
        }
        $verdict = Judge-ViewerStartResult -ExitCode $exitCode -ResultJsonText $jsonText
        if (-not $verdict.Ok) {
            $detail = $verdict.Detail
            if ($exitCode -ne 0 -and $detail -notmatch '\(' -and -not [string]::IsNullOrWhiteSpace($stderrText)) {
                $snippet = (($stderrText -split '\r?\n' | Where-Object { $_ -and $_.Trim() } | Select-Object -First 3) -join ' | ').Trim()
                if ($snippet.Length -gt 240) { $snippet = $snippet.Substring(0, 240) }
                if ($snippet) { $detail += " (stderr: $snippet)" }
            }
            foreach ($log in $ownLogs) { Write-Host "  log kept: $($log.fullPath)" }
            Write-Host "  FAIL $(Split-Path $exe -Leaf): $detail"
            $failures.Add("$(Split-Path $exe -Leaf): $detail")
        } else {
            foreach ($log in $ownLogs) { Remove-FileDoItem -Path $log.fullPath -Permanent }
            Write-Host "  PASS $(Split-Path $exe -Leaf): $($verdict.Detail) elapsedMs=$($sw.ElapsedMilliseconds)"
            $details.Add("$(Split-Path $exe -Leaf): $($verdict.Detail) elapsedMs=$($sw.ElapsedMilliseconds)")
        }
    } finally {
        if ($null -ne $proc) { $proc.Dispose() }
        Remove-FileDoItem -Path $outFile -Permanent -IgnoreErrors
    }
}

if ($failures.Count -gt 0) {
    Exit-Verdict $check 1 ($failures -join '; ')
}
Exit-Verdict $check 0 ($details -join '; ')
