<#
.SYNOPSIS
    Prepares and drives one Windows PC of the exchange lab over SSH, with no hand on that PC: installs a local build,
    signs the Share Manager in to the lab account, turns on what lets it take commands, and grants the lab's devices.

.DESCRIPTION
    The outer control layer of the lab (README.md, "Two control layers"). Address, SSH user and key, the account and its
    secret come from the local node map; nothing of them is printed or enters the repository. Everything on the PC is done
    by the Share Manager's own command line (FMSWIN-0746, FMSWIN-0747: `setup ..`, `exchange sign-in`), run in the
    signed-in desktop session by lib\LabNodeRemote.ps1. The secret travels on standard input and is a file on the PC only
    while the sign-in runs.

    -Action Status    the installed version, `exchange status` and `setup status`
    -Action Install   copies -SetupFile (with its .sha256) into <lab folder>\setup and installs it silently
    -Action Prepare   `setup allow-commands on`, `setup listen on`, then `exchange sign-in` with the map's account
    -Action Grant     `setup grant` for every -Grant row, the device found by its name in `setup status`
    -Action Command   one command line of the Share Manager as it is given in -Line

    -Grant takes rows "device name|class|ask" or "..|always", several in ONE string with commas between them (pwsh -File
    hands a PowerShell list over as separate words; a stray word is an error here, never dropped). No class is granted
    that a row does not name.

.NOTES
    Only accounts whose id begins with lab- are accepted: the owner's own account never enters the lab. Prepare never
    replaces an account that is already there: a PC signed in elsewhere is a failure to look at, not to overwrite.

    Exit codes (CHECK-VERDICT): 0 every step exited 0; 1 a step was refused or failed (its exit code and reason are
    printed); 2 could not verify - no node map, no such node, no SSH, the program is not installed.
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(Mandatory)][string]$Node,
    [ValidateSet('Status', 'Install', 'Prepare', 'Grant', 'Command')][string]$Action = 'Status',
    [string]$SetupFile = '',
    [string]$Account = 'lab-main',
    [string[]]$Grant = @(),
    [string]$Line = '',
    [string]$LabRoot = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repoRoot 'tools\lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\Lab.ps1')
$me = 'Invoke-LabWindowsNode'
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict $me 2 'the run itself failed' }

$lab = Resolve-LabRoot $LabRoot
Write-Subject $me "$Node, action $Action ($lab)"
$map = Get-LabNodeMap $lab
if (-not $map) { Exit-Verdict $me 2 "no node map in $lab" }
$target = @($map.nodes | Where-Object { $_.id -eq $Node })[0]
if (-not $target -or -not $target.PSObject.Properties['ssh']) { Exit-Verdict $me 2 "the node map has no node $Node with SSH" }
$ssh = $target.ssh
$key = if ([IO.Path]::IsPathRooted($ssh.keyFile)) { $ssh.keyFile } else { Join-Path $lab $ssh.keyFile }
$hostName = "$($ssh.user)@$($target.address)"
$folder = $target.labFolder
$common = @('-i', $key, '-o', 'BatchMode=yes', '-o', 'ConnectTimeout=10')

function Copy-ToNode([string]$Path, [string]$RemoteFolder) {
    & ssh @common -p $ssh.port $hostName "if not exist `"$RemoteFolder`" mkdir `"$RemoteFolder`"" 2>&1 | Out-Null
    $remote = $RemoteFolder.Replace('\', '/')
    $said = & scp -q @common -P $ssh.port $Path "${hostName}:$remote/" 2>&1
    if ($LASTEXITCODE -ne 0) { throw "could not copy $([IO.Path]::GetFileName($Path)) to ${Node}: $said" }
}

# Runs the remote half; returns its lines. The secret goes on standard input and nowhere else.
function Invoke-Node([object[]]$Steps = @(), [string]$Install = '', [string]$Secret = '') {
    $line = "powershell -NoProfile -ExecutionPolicy Bypass -File `"$folder\run\LabNodeRemote.ps1`" -Folder `"$folder`""
    if ($Steps.Count) { $line += ' -Steps ' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject @($Steps) -Compress))) }
    if ($Install) { $line += " -Install `"$Install`"" }
    $lines = if ($Secret) { $Secret | & ssh @common -p $ssh.port $hostName $line 2>&1 } else { $null | & ssh @common -p $ssh.port $hostName $line 2>&1 }
    return , @($lines | ForEach-Object { "$_" })
}

$script:failed = @()
function Show-Steps([string[]]$Lines, [int]$Expected = 1) {
    $answers = @()
    foreach ($l in $Lines) {
        if ($l.StartsWith('STEP ')) {
            $s = $l.Substring(5) | ConvertFrom-Json
            $answers += $s
            $said = if ($null -ne $s.data) { ' ' + ($s.data | ConvertTo-Json -Depth 16 -Compress) } else { '' }
            $shown = $s.args -replace '(--server|--login|--fingerprint) \S+', '$1 ..'   # the node map's own values stay there
            $why = (@($s.reason, $s.message) | Where-Object { $_ }) -join ': '
            Write-Host "  exit $($s.exit)  $shown$said$(if ($why) { "  [$why]" })"
            if ($s.exit -ne 0) { $script:failed += $shown }
        } elseif ($l.Trim()) { Write-Host "  $l" }
    }
    if (-not ($Lines | Where-Object { $_ -like 'NODE version*' })) { Exit-Verdict $me 2 "$Node did not answer, or the Share Manager is not installed there" }
    # A step that left no answer was not run: never a pass.
    if ($answers.Count -lt $Expected) { Exit-Verdict $me 2 "$($answers.Count) of $Expected step(s) ran on $Node" }
    return , $answers
}

Copy-ToNode (Join-Path $PSScriptRoot 'lib\LabNodeRemote.ps1') "$folder\run"

switch ($Action) {
    'Status' {
        [void](Show-Steps (Invoke-Node @(@{ args = 'exchange status'; waitS = 25 }, @{ args = 'setup status'; waitS = 15 })) 2)
    }
    'Install' {
        if (-not (Test-Path -LiteralPath $SetupFile)) { Exit-Verdict $me 2 '-SetupFile names no file' }
        $sum = "$SetupFile.sha256"
        if (-not (Test-Path -LiteralPath $sum)) {
            $sum = Join-Path $lab ("work\$([IO.Path]::GetFileName($SetupFile)).sha256")
            New-Item -ItemType Directory -Force (Split-Path $sum) | Out-Null
            [IO.File]::WriteAllText($sum, (Get-FileHash -LiteralPath $SetupFile -Algorithm SHA256).Hash)
        }
        Copy-ToNode $SetupFile "$folder\setup"
        Copy-ToNode $sum "$folder\setup"
        $said = Invoke-Node -Install ([IO.Path]::GetFileName($SetupFile))
        [void](Show-Steps $said 0)
        if (-not ($said -contains 'INSTALL exit 0')) { $script:failed += 'install' }
    }
    'Prepare' {
        $who = @($map.accounts | Where-Object { $_.id -eq $Account })[0]
        if (-not $who -or $who.id -notlike 'lab-*') { Exit-Verdict $me 2 "the node map has no lab account $Account" }
        $server = @($map.servers | Where-Object { $_.id -eq $who.server })[0]
        $steps = @(
            @{ args = 'setup allow-commands on --yes'; waitS = 75 },
            @{ args = 'setup listen on --yes'; waitS = 25 },
            @{ args = "exchange sign-in --server $($server.host) --login $($who.login) --secret-file {secret} --fingerprint $($server.fp) --device-name $Node --autostart"; waitS = 90 },
            @{ args = 'exchange status'; waitS = 25 },
            @{ args = 'setup status'; waitS = 15 })
        [void](Show-Steps (Invoke-Node $steps -Secret (Read-LabSecret $lab $who.secretFile)) $steps.Count)
    }
    'Grant' {
        $seen = @(Show-Steps (Invoke-Node @(@{ args = 'setup status'; waitS = 15 })))
        $devices = @($seen[0].data.devices)
        $steps = foreach ($row in @($Grant | ForEach-Object { $_ -split ',' })) {
            $name, $class, $consent = $row -split '\|'
            $match = @($devices | Where-Object { $_.name -eq $name })
            if ($match.Count -ne 1) { Exit-Verdict $me 1 "$($match.Count) devices named '$name' in the account" }
            @{ args = "setup grant $($match[0].deviceId) --class $class --consent $consent --yes"; waitS = 25 }
        }
        if (-not $steps) { Exit-Verdict $me 2 '-Grant names nothing' }
        [void](Show-Steps (Invoke-Node (@($steps) + @{ args = 'setup status'; waitS = 15 })) (@($steps).Count + 1))
    }
    'Command' {
        if (-not $Line) { Exit-Verdict $me 2 '-Line is empty' }
        [void](Show-Steps (Invoke-Node @(@{ args = $Line; waitS = 90 })))
    }
}
if ($script:failed.Count) { Exit-Verdict $me 1 "$($script:failed.Count) step(s) failed on $Node" }
Exit-Verdict $me 0 "$Node, $Action"
