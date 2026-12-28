param(
    # Claude Code names a project folder after the repository path: drive colon, backslashes and underscores become '-'.
    [string]$Transcripts = '',
    [string]$Out = (Join-Path ([IO.Path]::GetTempPath()) 'fms-agent-cost')
)
# Re-runs the whole agent-cost measurement (README.md has the 2026-10-15 baseline to compare against).
# Run no sooner than two weeks after a process change; a one-day delta is the old corpus plus one day.
$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path $PSScriptRoot -Parent) 'lib\FileDoCli.ps1')
if (-not $Transcripts) {
    $Transcripts = Join-Path $HOME ('.claude\projects\' + ((Resolve-FileDoPath -Path (Join-Path $PSScriptRoot '..\..')) -replace '[:\\_]', '-'))
}
New-FileDoDirectory -Path $Out | Out-Null
$plugin = ((Read-FileDoText -Path "$HOME/.claude/plugins/installed_plugins.json" | ConvertFrom-Json).plugins.'sza@sza-unified-rules' |
    Sort-Object lastUpdated -Descending | Select-Object -First 1).installPath
$miner = Join-Path $plugin 'tools\mine-agent-transcripts.py'
if (-not (Test-FileDoPaths -Path @($miner, $Transcripts)).allExist) { Write-Host 'Measure-AgentCost: COULD NOT VERIFY (miner or transcripts missing)'; exit 2 }
python -I $miner --root $Transcripts --out $Out | Out-Null
python -I (Join-Path $PSScriptRoot 'carried.py')  $Transcripts (Join-Path $Out 'carried.json')
python -I (Join-Path $PSScriptRoot 'commands.py') $Transcripts (Join-Path $Out 'commands.json')
$failuresOut = @(python -I (Join-Path $PSScriptRoot 'failures.py') $Transcripts) -join "`r`n"
[void](Write-FileDoText -Path (Join-Path $Out 'failures.json') -Text ($failuresOut + "`r`n") -Replace)
$simulateOut = @(python -I (Join-Path $PSScriptRoot 'simulate.py') $Transcripts) -join "`r`n"
[void](Write-FileDoText -Path (Join-Path $Out 'simulate.txt') -Text ($simulateOut + "`r`n") -Replace)
Read-FileDoLines -Path (Join-Path $Out 'transcript_digest.txt') -Head 12
$c = Read-FileDoText -Path (Join-Path $Out 'carried.json') | ConvertFrom-Json
"first-request context p50: main {0:N0}, subagent {1:N0}  (baseline 113,404 / 98,129)" -f $c.prefix_main.p50, $c.prefix_nested.p50
"redundant re-reads: {0} ({1:N0} chars)  (baseline 805 / 6,717,640)" -f $c.reread_total, $c.reread_chars_total
"Output directory: $Out"
exit 0
