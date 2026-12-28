<#
.SYNOPSIS
    Proves the staged filedo.exe advertises every verb the programs call (FMSWIN-0975).

.DESCRIPTION
    The viewer and the Share Manager route file operations through the carried filedo.exe,
    while the staged tool stays unpinned (owner decision 2026-10-04): every run stages the
    freshest FileDO. This check closes that gap - it runs the staged
    `filedo.exe commands --json`, collects the advertised verb names (the top-level
    commands plus every family's operations) and fails when a verb the programs call is
    missing. The required verbs live in scripts/filedo-required-verbs.json beside it;
    FMSWIN-0976 and FMSWIN-0977 extend that list as they route more operations through
    the tool.

    Runs where the stage is judged (scripts/lib/InstallerPayloadSelection.ps1, so every
    packager runs it) - see scripts/check-placement.jsonl.

.PARAMETER FileDoDir
    The staged FileDO payload folder (filedo.exe beside its checksum record).

.PARAMETER CommandsJsonFile
    A manifest file to judge instead of running the exe. Only for fixtures: proves the
    comparison fails when a required verb is missing.
#>
[CmdletBinding()]
param(
    [string]$FileDoDir = (Join-Path (Split-Path $PSScriptRoot -Parent) 'payload\filedo'),
    [string]$CommandsJsonFile = ''
)

. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

$requiredPath = Join-Path $PSScriptRoot 'filedo-required-verbs.json'
if (-not (Test-FileDoPath -Path $requiredPath -PathType Leaf)) {
    Exit-Verdict 'Test-FileDoPayloadVerbs' 2 "missing input: $requiredPath"
}
$required = @((((Read-FileDoText -Path $requiredPath -MaxBytes '4MB') | ConvertFrom-Json).verbs | ForEach-Object { [string]$_.verb }))

$raw = $null
if ($CommandsJsonFile -ne '') {
    if (-not (Test-FileDoPath -Path $CommandsJsonFile -PathType Leaf)) {
        Exit-Verdict 'Test-FileDoPayloadVerbs' 2 "missing input: $CommandsJsonFile"
    }
    $raw = Read-FileDoText -Path $CommandsJsonFile -MaxBytes '4MB'
} else {
    $exe = Join-Path $FileDoDir 'filedo.exe'
    if (-not (Test-FileDoPath -Path $exe -PathType Leaf)) {
        Exit-Verdict 'Test-FileDoPayloadVerbs' 1 "no staged filedo.exe in '$FileDoDir'"
    }
    try {
        $raw = (& $exe commands --json | Out-String)
    } catch {
        Exit-Verdict 'Test-FileDoPayloadVerbs' 1 "the staged filedo.exe did not answer commands --json: $($_.Exception.Message)"
    }
    if ($LASTEXITCODE -ne 0) {
        Exit-Verdict 'Test-FileDoPayloadVerbs' 1 "the staged filedo.exe answered commands --json with exit $LASTEXITCODE"
    }
}

try {
    $manifest = $raw | ConvertFrom-Json
} catch {
    Exit-Verdict 'Test-FileDoPayloadVerbs' 1 "commands --json is not JSON: $($_.Exception.Message)"
}

$advertised = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($c in @($manifest.commands)) { [void]$advertised.Add([string]$c.name) }
foreach ($f in @($manifest.families)) {
    foreach ($op in @($f.operations)) { [void]$advertised.Add([string]$op.name) }
}

$missing = @($required | Where-Object { -not $advertised.Contains($_) })
if ($missing.Count -gt 0) {
    Exit-Verdict 'Test-FileDoPayloadVerbs' 1 "the staged filedo.exe does not advertise: $($missing -join ', ')"
}
Exit-Verdict 'Test-FileDoPayloadVerbs' 0 "required=$($required.Count) advertised=$($advertised.Count) (cliVersion=$($manifest.cliVersion))"
