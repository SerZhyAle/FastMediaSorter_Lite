# Adds (or, with -Disable, removes) the one Windows Firewall exception that makes
# the Android Folder Share SFTP worker reachable. Run ELEVATED - an elevated Inno
# install calls netsh directly, while the in-app opt-in and its withdrawal, the
# end of a per-user Setup and a per-user uninstall launch this script via
# ShellExecute "runas" (a single UAC prompt).
#
# Program-scoped inbound allow (not port-scoped) so the rule keeps working when the
# worker's dynamically-assigned SFTP listen port changes. profile=domain,private,public
# so a dedicated server (whose network is usually classified Public) is covered.
#
# Exit 0 on success, non-zero on failure - ServerFeatures.EnableViaElevation reads it.
param(
    [Parameter(Mandatory = $true)][string]$ExePath,
    [switch]$Disable,
    # Prepares the program-scoped Windows Firewall rule without enabling strict-mode
    # server features or opening any listening port (REMOTE-CONTROL 0.29 rule 34, Q3;
    # canon invariant 11). Never writes or removes server-features.enabled.
    [switch]$PrepareOnly
)

$ErrorActionPreference = "Stop"
$rule = "FastMediaSorter Companion SFTP"
$WorkerExeName = 'fms-share-worker.exe'
$PreparedMarkerName = 'firewall-prepared.marker'
$EnabledMarkerName = 'server-features.enabled'

# Rules aimed at a copy of the worker whose file is gone (an uninstalled or moved
# installation). Judged only for an absolute local path on a drive this elevated process
# can see: an elevated process does not see the user's mapped or substituted drives, and a
# rule for a path it cannot see is left alone, never deleted on a guess. A UNC path is never
# probed (an unreachable server would stall the prompt). Best effort: a failed read changes
# nothing. Ticket FMSWIN-0372.
function Remove-StaleWorkerRules {
    try {
        $filters = @(Get-NetFirewallApplicationFilter -ErrorAction Stop | Where-Object {
            $_.Program -and ([System.IO.Path]::GetFileName($_.Program) -ieq $WorkerExeName) })
    } catch { return }
    $seen = @{}
    foreach ($f in $filters) {
        $program = [string]$f.Program
        $key = $program.ToLowerInvariant()
        if ($seen.ContainsKey($key)) { continue }
        $seen[$key] = $true
        if ($program.Contains('%') -or $program.StartsWith('\\')) { continue }
        if (-not [System.IO.Path]::IsPathRooted($program)) { continue }
        $root = [System.IO.Path]::GetPathRoot($program)
        if (-not $root -or -not (Test-Path -LiteralPath $root)) { continue }
        if (Test-Path -LiteralPath $program) { continue }
        netsh advfirewall firewall delete rule name=all program="$program" | Out-Null
    }
}

try {
    if (-not $Disable) {
        # Idempotent, and scoped to THIS program: every rule aimed at this exe goes first,
        # whatever its name (a Windows-prompt rule, possibly a Block one, would otherwise
        # outrank the allow), then the named allow is added. NEVER a delete by name alone:
        # the name is shared with the rule of the Windows service's staged copy (Server
        # hosting), and deleting by name took that one away - the service kept listening
        # behind a closed port while the status said sharing works (ticket FMSWIN-0372).
        # "No rules match" exits non-zero when nothing was there, which is fine.
        netsh advfirewall firewall delete rule name=all program="$ExePath" | Out-Null
        netsh advfirewall firewall add rule name="$rule" dir=in action=allow `
            program="$ExePath" protocol=TCP profile=domain,private,public enable=yes | Out-Null
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        netsh advfirewall firewall add rule name="$rule" dir=in action=allow `
            program="$ExePath" protocol=UDP profile=domain,private,public enable=yes | Out-Null
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        Remove-StaleWorkerRules
        # Record that the program-scoped firewall rule was prepared. In -PrepareOnly mode
        # (and without writing server-features.enabled here) the listening port stays off
        # until linking in personal mode or an explicit strict-mode enable; an existing
        # server-features.enabled marker on an upgraded install is left untouched.
        $preparedMarker = Join-Path (Split-Path -Parent $ExePath) $PreparedMarkerName
        $stamp = "prepared $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')`r`n"
        [System.IO.File]::WriteAllText($preparedMarker, $stamp, (New-Object System.Text.UTF8Encoding($false)))
        if ($PrepareOnly) {
            exit 0
        }
    } else {
        # By PROGRAM only, never by name. By name alone the withdrawal left rules behind:
        # the first time the worker listens, Windows' own firewall prompt can add a rule
        # named after the program, and that inbound allow outlived the consent (ticket 054
        # H-23). And by name it also took rules that were not ours to take: the Server
        # edition and a service role handed over from the Share Manager carry a rule of
        # the SAME name aimed at another copy of the worker, and a per-user uninstall now
        # runs this path too (ticket 037 Ф-3.1). Deleting by PROGRAM catches every rule
        # aimed at this exe whatever its name, and cannot match another installation's,
        # which has another path. Exit code ignored: "No rules match" is fine.
        netsh advfirewall firewall delete rule name=all program="$ExePath" | Out-Null
        # Withdrawing the opt-in from the app (ticket 028 phase 6) also removes the
        # machine marker an elevated install may have written next to the worker -
        # otherwise the consent would stay given no matter what the user chose.
        $workerDir = Split-Path -Parent $ExePath
        $marker = Join-Path $workerDir $EnabledMarkerName
        if (Test-Path -LiteralPath $marker) { Remove-Item -LiteralPath $marker -Force }
        $preparedMarker = Join-Path $workerDir $PreparedMarkerName
        if (Test-Path -LiteralPath $preparedMarker) { Remove-Item -LiteralPath $preparedMarker -Force }
    }
    exit 0
} catch {
    exit 1
}
