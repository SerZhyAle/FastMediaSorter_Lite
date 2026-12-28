<#
.SYNOPSIS
    Proves the staged filedo.exe answers the disk-sharing capability probe (FMSWIN-1157).

.DESCRIPTION
    The Share Manager worker (payload\companion\fms-share-worker.exe) enables .fdd disk
    sharing only after running `filedo.exe vd mount <missing> noletter worker stdin
    --events <file> --no-history` and reading:
      - exit code 11 (FDD-BEHAVIOUR 2.0 target-missing) or 5 (pre-2.0 legacy I/O),
      - a valid schemaVersion 1 JSONL event stream,
      - exactly one `result` event whose verdict (lowercased) is `not proven` or `failed`.

    Because Stage-FileDoPayload.ps1 always takes the freshest FileDO while the worker is
    vendored, this check runs the exact probe contract against the staged filedo.exe at
    packaging time (scripts/lib/InstallerPayloadSelection.ps1) and also verifies the
    staged checksum sidecars (filedo.sha256, and fms-share-worker.exe.sha256 when
    present).

    Note: until fms-share-worker.exe offers a headless --probe-filedo CLI flag, this
    script replays the worker's bundle.Supports() check directly against filedo.exe so
    it never collides with a live worker on \\.\pipe\fms-companion. It catches FileDO
    exit-code or event-stream drift, not a stale vendored worker binary.

.PARAMETER FileDoDir
    The staged FileDO payload folder (filedo.exe beside filedo.sha256).

.PARAMETER WorkerDir
    The staged companion folder (fms-share-worker.exe beside its optional .sha256).

.PARAMETER ProbeResultFile
    A JSON fixture (`{"exitCode": 11, "events": ["..."]}`) to judge instead of running
    filedo.exe. Used only for negative-case tests.
#>
[CmdletBinding()]
param(
    [string]$FileDoDir = (Join-Path (Split-Path $PSScriptRoot -Parent) 'payload\filedo'),
    [string]$WorkerDir = (Join-Path (Split-Path $PSScriptRoot -Parent) 'payload\companion'),
    [string]$ProbeResultFile = ''
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'Test-FileDoDiskProbe' 2 'the probe check itself failed'
}

function Test-SidecarSha256([string]$Dir, [string]$BinaryName) {
    $binPath = Join-Path $Dir $BinaryName
    $sidecar = Join-Path $Dir ($BinaryName + '.sha256')
    if (-not (Test-FileDoPath -Path $sidecar -PathType Leaf)) { return $null }
    $raw = (Read-FileDoText -Path $sidecar -MaxBytes '1MB').Trim()
    $pattern = '^([a-fA-F0-9]{64})\s+\*?' + [regex]::Escape($BinaryName) + '$'
    if ($raw -notmatch $pattern) {
        return "invalid checksum sidecar '$sidecar'"
    }
    $expected = $Matches[1].ToLowerInvariant()
    $actual = Get-FileDoSha256 -Path $binPath
    if ($actual -ne $expected) {
        return "SHA-256 mismatch for '$binPath' (expected $expected, actual $actual)"
    }
    return $null
}

function Judge-ProbeOutput([int]$ExitCode, [string[]]$EventLines) {
    $acceptedCodes = @(11, 5)
    $acceptedVerdicts = @('not proven', 'failed')
    $resultCount = 0
    $verdict = ''
    $lineIndex = 0
    foreach ($line in @($EventLines)) {
        $lineIndex++
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        try {
            $ev = $line | ConvertFrom-Json -ErrorAction Stop
        } catch {
            return @{ Ok = $false; Detail = "invalid JSON on event line $lineIndex" }
        }
        $schemaProp = $ev.PSObject.Properties['schemaVersion']
        if (-not $schemaProp -or $null -eq $schemaProp.Value -or "$($schemaProp.Value)" -cne '1') {
            return @{ Ok = $false; Detail = "unsupported FileDO event schemaVersion on line $lineIndex" }
        }
        $kindProp = $ev.PSObject.Properties['kind']
        if ($kindProp -and "$($kindProp.Value)" -ceq 'result') {
            $resultCount++
            if ($resultCount -gt 1) {
                return @{ Ok = $false; Detail = 'multiple FileDO result events' }
            }
            $dataProp = $ev.PSObject.Properties['data']
            if ($dataProp -and $null -ne $dataProp.Value) {
                $verdictProp = $dataProp.Value.PSObject.Properties['verdict']
                if ($verdictProp -and $null -ne $verdictProp.Value) {
                    $verdict = [string]$verdictProp.Value
                }
            }
        }
    }
    if ($acceptedCodes -notcontains $ExitCode) {
        return @{ Ok = $false; Detail = "exit=$ExitCode is not an accepted target-missing code (expected 11 or 5; results=$resultCount verdict='$verdict')" }
    }
    if ($resultCount -ne 1) {
        return @{ Ok = $false; Detail = "expected exactly 1 result event, got $resultCount (exit=$ExitCode)" }
    }
    if ($acceptedVerdicts -notcontains $verdict.ToLowerInvariant()) {
        return @{ Ok = $false; Detail = "unexpected probe verdict '$verdict' (expected 'not proven' or 'failed'; exit=$ExitCode)" }
    }
    return @{ Ok = $true; Detail = "exit=$ExitCode verdict='$verdict' results=$resultCount" }
}

if ($ProbeResultFile -ne '') {
    if (-not (Test-FileDoPath -Path $ProbeResultFile -PathType Leaf)) {
        Exit-Verdict 'Test-FileDoDiskProbe' 2 "missing input: $ProbeResultFile"
    }
    try {
        $fixture = (Read-FileDoText -Path $ProbeResultFile -Encoding 'utf-8' -MaxBytes '4MB') | ConvertFrom-Json -ErrorAction Stop
    } catch {
        Exit-Verdict 'Test-FileDoDiskProbe' 1 "fixture is not JSON: $($_.Exception.Message)"
    }
    $exitProp = $fixture.PSObject.Properties['exitCode']
    $eventsProp = $fixture.PSObject.Properties['events']
    if (-not $exitProp -or -not $eventsProp) {
        Exit-Verdict 'Test-FileDoDiskProbe' 2 'fixture requires exitCode and events'
    }
    $res = Judge-ProbeOutput -ExitCode ([int]$exitProp.Value) -EventLines @($eventsProp.Value | ForEach-Object { [string]$_ })
    if (-not $res.Ok) { Exit-Verdict 'Test-FileDoDiskProbe' 1 "fixture: $($res.Detail)" }
    Exit-Verdict 'Test-FileDoDiskProbe' 0 "fixture: $($res.Detail)"
}

$filedoExe = Join-Path $FileDoDir 'filedo.exe'
if (-not (Test-FileDoPath -Path $filedoExe -PathType Leaf)) {
    Exit-Verdict 'Test-FileDoDiskProbe' 1 "no staged filedo.exe in '$FileDoDir'"
}
$filedoErr = Test-SidecarSha256 -Dir $FileDoDir -BinaryName 'filedo.exe'
if ($filedoErr) {
    Exit-Verdict 'Test-FileDoDiskProbe' 1 $filedoErr
}

$workerNote = ''
if ($WorkerDir -ne '') {
    $workerExe = Join-Path $WorkerDir 'fms-share-worker.exe'
    if (-not (Test-FileDoPath -Path $workerExe -PathType Leaf)) {
        Exit-Verdict 'Test-FileDoDiskProbe' 1 "no staged fms-share-worker.exe in '$WorkerDir'"
    }
    $workerErr = Test-SidecarSha256 -Dir $WorkerDir -BinaryName 'fms-share-worker.exe'
    if ($workerErr) {
        Exit-Verdict 'Test-FileDoDiskProbe' 1 $workerErr
    }
    $workerNote = ' worker=verified'
}

$id = [Guid]::NewGuid().ToString('N')
$stateDir = Join-Path $env:TEMP ('fms-filedo-disk-probe-' + $id)
$eventsFile = Join-Path $stateDir 'probe-events.jsonl'
$stdinFile = Join-Path $stateDir 'probe-stdin.bin'
$stdoutFile = Join-Path $stateDir 'probe-stdout.txt'
$stderrFile = Join-Path $stateDir 'probe-stderr.txt'
$missingFdd = Join-Path $stateDir 'capability-probe-missing.fdd'
$prevStateEnv = [Environment]::GetEnvironmentVariable('FILEDO_STATE_DIR', 'Process')

[void](New-FileDoDirectory -Path $stateDir)
try {
    [void](Write-FileDoText -Path $stdinFile -Text '' -Replace -Encoding 'utf-8')
    [Environment]::SetEnvironmentVariable('FILEDO_STATE_DIR', $stateDir, 'Process')
    $quotedMissing = '"' + $missingFdd.Replace('"', '\"') + '"'
    $quotedEvents = '"' + $eventsFile.Replace('"', '\"') + '"'
    $argLine = "vd mount $quotedMissing noletter worker stdin --events $quotedEvents --no-history"

    # Native Start-Process: directly probes the staged filedo.exe binary with redirected empty stdin and isolated FILEDO_STATE_DIR, replicating bundle.Supports().
    $proc = Start-Process -FilePath $filedoExe -ArgumentList $argLine `
        -RedirectStandardInput $stdinFile -RedirectStandardOutput $stdoutFile -RedirectStandardError $stderrFile `
        -NoNewWindow -PassThru
    $null = $proc.Handle
    if (-not $proc.WaitForExit(15000)) {
        try { [void](Stop-FileDoProcess -ProcessId $proc.Id -Name ([IO.Path]::GetFileName($filedoExe)) -Force -Wait '3s') } catch { }
        Exit-Verdict 'Test-FileDoDiskProbe' 1 "staged filedo.exe timed out after 15 s on vd mount capability probe"
    }
    $proc.WaitForExit()
    $exitCode = [int]$proc.ExitCode

    if (-not (Test-FileDoPath -Path $eventsFile -PathType Leaf)) {
        Exit-Verdict 'Test-FileDoDiskProbe' 1 "staged filedo.exe produced no event stream (exit=$exitCode)"
    }
    $size = (Get-FileDoInfo -Path $eventsFile).sizeBytes
    if ($size -gt (4 * 1024 * 1024)) {
        Exit-Verdict 'Test-FileDoDiskProbe' 1 "event stream exceeds 4 MiB ($size bytes)"
    }
    $eventLines = @(Read-FileDoLines -Path $eventsFile -Encoding 'utf-8' -MaxBytes '4MB')
    $res = Judge-ProbeOutput -ExitCode $exitCode -EventLines $eventLines
    if (-not $res.Ok) {
        Exit-Verdict 'Test-FileDoDiskProbe' 1 $res.Detail
    }
    Exit-Verdict 'Test-FileDoDiskProbe' 0 "$($res.Detail)$workerNote"
} finally {
    [Environment]::SetEnvironmentVariable('FILEDO_STATE_DIR', $prevStateEnv, 'Process')
    Remove-FileDoItem -Path $stateDir -Permanent -IgnoreErrors
}
