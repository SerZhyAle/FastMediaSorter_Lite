<#
.SYNOPSIS
    Shared FileDO CLI wrapper with capability probing, friction detection, and native fallbacks.

.DESCRIPTION
    Dot-sourced helper library for repository build, packaging, staging, and automation scripts
    (FMSWIN-0865 / FMSWIN-0891 / FMSWIN-0852 / FMSWIN-1184 / filedo:FILEDO-0312 / canon:CANONR-0463).
    Compatible with both PowerShell 7 (pwsh) and Windows PowerShell 5.1 (powershell).

    Resolves `filedo.exe` through the engine's PATH search (`GetCommands`; never `Get-Command`, slow
    when FileDO is absent in CI) with the plain loop `Find-FileDoOnPath` for quoted folders, shims and a
    miss, takes the names of its operations and options from a small capability cache, or from
    `filedo commands --json` when the cache has no whole file for this exe (once per process;
    resettable via Reset-FileDoCliCache), appends `nohist` ONLY on operations whose `options` list in
    `commands --json` advertises `nohist` (handling both pre- and post-FILEDO-0338 FileDO builds),
    appends `--json` on every call, checks process-vs-JSON `exitCode` parity, emits warnings and
    friction records on CLI/JSON friction, supports opt-in JSONL timing/fallback telemetry via
    `FILEDO_CLI_STATS_LOG`, and falls back cleanly to native PowerShell/.NET operations when
    `filedo.exe` is absent (e.g., CI runners), disabled (`FILEDO_CLI_DISABLE=1`), or lacks the
    requested operation/option.

    Environment variables:
      FILEDO_CLI_DISABLE=1       Force native PowerShell/.NET fallbacks.
      FILEDO_CLI_EXE=<path>      Explicit path to filedo.exe (checked before PATH and default path).
      FILEDO_CLI_FRICTION_LOG    Optional JSONL file path to append structured friction records.
      FILEDO_CLI_STATS_LOG       Optional JSONL file path to append timing/fallback telemetry rows.
      FILEDO_CLI_CACHE_DIR       Folder of the capability cache (default: <TEMP>\filedocli-caps).
#>

if (-not (Get-Variable -Name 'FileDoCliProbed' -Scope Script -ErrorAction SilentlyContinue)) {
    $script:FileDoCliProbed = $false
}
if (-not (Get-Variable -Name 'FileDoCliCache' -Scope Script -ErrorAction SilentlyContinue)) {
    $script:FileDoCliCache = $null
}
if (-not (Get-Variable -Name 'FileDoCliUnavailableReason' -Scope Script -ErrorAction SilentlyContinue)) {
    $script:FileDoCliUnavailableReason = ''
}
# Global, not script: a child script started with & inherits these functions without dot-sourcing this
# file, and a $script: constant would be $null there (FMSWIN-1441).
if (-not (Get-Variable -Name 'FileDoCliUtf8NoBom' -Scope Global -ErrorAction SilentlyContinue)) {
    $global:FileDoCliUtf8NoBom = [System.Text.UTF8Encoding]::new($false)
}

function Reset-FileDoCliCache {
    $script:FileDoCliCache = $null
    $script:FileDoCliProbed = $false
    $script:FileDoCliUnavailableReason = ''
}

function Start-FileDoStatsTimer {
    if ($env:FILEDO_CLI_STATS_LOG) { return [System.Diagnostics.Stopwatch]::StartNew() }
    return $null
}

function Get-FileDoStatsCaller {
    try {
        $stack = Get-PSCallStack
        foreach ($frame in $stack) {
            $sn = [string]$frame.ScriptName
            if ($sn -and ([IO.Path]::GetFileName($sn) -ieq 'FileDoCli.ps1')) {
                continue
            }
            if ($sn) {
                return "$([IO.Path]::GetFileName($sn)):$($frame.ScriptLineNumber)"
            }
            $cmd = [string]$frame.Command
            if ($cmd -and $cmd -ne 'Get-FileDoStatsCaller' -and $cmd -ne 'Write-FileDoStatsRecord') {
                return $cmd
            }
        }
    } catch { }
    return ''
}

function Get-FileDoFallbackReason {
    param(
        [Parameter(Mandatory)][string]$Operation,
        [string]$Option = ''
    )
    if ($env:FILEDO_CLI_DISABLE -eq '1') { return 'disabled' }
    $cli = Get-FileDoCli
    if ($null -eq $cli) {
        if ($script:FileDoCliUnavailableReason) { return $script:FileDoCliUnavailableReason }
        return 'exe-missing'
    }
    if ($cli.Known -notcontains $Operation) { return 'op-missing' }
    if ($Option -and -not (Test-FileDoCliOption -Name $Operation -Option $Option)) { return 'option-missing' }
    return 'unsupported-target'
}

function Write-FileDoStatsRecord {
    param(
        $Timer,
        [Parameter(Mandatory)][string]$Operation,
        [Parameter(Mandatory)][string]$Mode,
        [string]$FallbackReason = '',
        [int]$ExitCode = 0,
        [bool]$Ok = $true,
        [int]$ItemCount = 0,
        [string]$Target = ''
    )
    if ($null -eq $Timer) { return }
    $logPath = $env:FILEDO_CLI_STATS_LOG
    if ([string]::IsNullOrWhiteSpace($logPath)) { return }
    try {
        $Timer.Stop()
        $dir = Split-Path -Parent $logPath
        if ($dir -and -not [IO.Directory]::Exists($dir)) {
            [void][IO.Directory]::CreateDirectory($dir)
        }
        $row = [ordered]@{
            timestampUtc   = [DateTime]::UtcNow.ToString('o')
            operation      = $Operation
            caller         = (Get-FileDoStatsCaller)
            mode           = $Mode
            fallbackReason = $FallbackReason
            elapsedMs      = [Math]::Round($Timer.Elapsed.TotalMilliseconds, 3)
            exitCode       = $ExitCode
            ok             = $Ok
            itemCount      = $ItemCount
            target         = $Target
        }
        $line = ($row | ConvertTo-Json -Compress -Depth 4) + [Environment]::NewLine
        [IO.File]::AppendAllText($logPath, $line, $global:FileDoCliUtf8NoBom)
    } catch {
        # Never turn stats telemetry into a caller failure.
    }
}

function Find-FileDoOnPath {
    param(
        [string]$Name = 'filedo',
        [string]$PathValue = $env:PATH
    )
    if ([string]::IsNullOrWhiteSpace($PathValue)) { return $null }
    $exts = @('')
    if ($env:OS -eq 'Windows_NT') {
        # Never return an extensionless 'filedo' (Git Bash shim) on Windows.
        $exts = @('.EXE')
        $rawExt = $env:PATHEXT
        if ([string]::IsNullOrWhiteSpace($rawExt)) { $rawExt = '.COM;.EXE;.BAT;.CMD' }
        foreach ($part in $rawExt.Split(';')) {
            $e = $part.Trim()
            if ($e.StartsWith('.') -and $e -ine '.EXE') { $exts += $e }
        }
    }
    # String methods, not -split: the regex engine alone costs several ms in a fresh process.
    foreach ($rawDir in $PathValue.Split([IO.Path]::PathSeparator)) {
        $dir = $rawDir.Trim().Trim('"')
        if (-not $dir) { continue }
        foreach ($ext in $exts) {
            try {
                $candidate = [IO.Path]::Combine($dir, "$Name$ext")
                if ([IO.File]::Exists($candidate)) { return $candidate }
            } catch {
                continue
            }
        }
    }
    return $null
}

function Write-FileDoFrictionRecord {
    param(
        [Parameter(Mandatory)][string]$Operation,
        [Parameter(Mandatory)][string[]]$Arguments,
        [Parameter(Mandatory)][int]$ExitCode,
        [Parameter(Mandatory)][string]$Friction,
        [string]$FixHint = '',
        [string]$RawTail = ''
    )

    $logPath = $env:FILEDO_CLI_FRICTION_LOG
    if ([string]::IsNullOrWhiteSpace($logPath)) { return }

    try {
        $dir = Split-Path -Parent $logPath
        if ($dir -and -not [IO.Directory]::Exists($dir)) {
            [void][IO.Directory]::CreateDirectory($dir)
        }
        $tail = if ($RawTail.Length -gt 600) { $RawTail.Substring($RawTail.Length - 600) } else { $RawTail }
        $row = [ordered]@{
            timestampUtc = [DateTime]::UtcNow.ToString('o')
            operation    = $Operation
            arguments    = @($Arguments)
            exitCode     = $ExitCode
            friction     = $Friction
            fixHint      = $FixHint
            outputTail   = $tail
        }
        $line = ($row | ConvertTo-Json -Compress -Depth 4) + [Environment]::NewLine
        [IO.File]::AppendAllText($logPath, $line, (New-Object System.Text.UTF8Encoding($false)))
    } catch {
        # Never turn friction telemetry into a caller failure.
    }
}

function Get-FileDoFrictionFixHint {
    param(
        [string]$Operation,
        [int]$ExitCode,
        [string]$FrictionText,
        [string]$RawText
    )

    $combined = "$FrictionText $RawText"
    if ($combined -match 'nohist|Expected --name with one non-empty value') {
        return "Accept/ignore 'nohist' across all FileDO command families (query/vd) or filter by 'commands --json' options."
    }
    if ($combined -match 'non-JSON|JSON parse|empty output') {
        return "Ensure 'filedo $Operation --json' emits a single valid JSON object on stdout even on errors."
    }
    if ($combined -match 'ExitCode mismatch') {
        return "Align process exitCode with the JSON payload 'exitCode' field for 'filedo $Operation'."
    }
    if ($ExitCode -eq 10) {
        return "Verify CLI argument order/flags for 'filedo $Operation' against 'filedo commands --json' and consider accepting standard option aliases."
    }
    return "Inspect 'filedo $Operation' failure (exit $ExitCode) and log a FileDO fix ticket if unexpected."
}

function ConvertTo-FileDoDurationMs {
    param([string]$Timeout = '10s')
    if ($Timeout -match '^(\d+)ms$') { return [int]$Matches[1] }
    if ($Timeout -match '^(\d+)s$')  { return ([int]$Matches[1] * 1000) }
    if ($Timeout -match '^(\d+)m$')  { return ([int]$Matches[1] * 60000) }
    return 10000
}

function Invoke-FileDoExe($Exe, $Arguments) {
    # A line on standard error is output here, never a caller's 'Stop'.
    $ErrorActionPreference = 'Continue'
    if ([Console]::OutputEncoding -is [Text.UTF8Encoding]) { return & $Exe @Arguments 2>&1 }
    return Invoke-FileDoExeAsUtf8 $Exe $Arguments
}

function Invoke-FileDoExeAsUtf8($Exe, $Arguments) {
    # FileDO writes UTF-8; PowerShell decodes a native program with the console encoding (cp866 damages non-ASCII).
    $saved = [Console]::OutputEncoding
    try {
        try { [Console]::OutputEncoding = $global:FileDoCliUtf8NoBom } catch { }
        & $Exe @Arguments 2>&1
    } finally {
        try { [Console]::OutputEncoding = $saved } catch { }
    }
}

# First-call speed (FMSWIN-1194): a fresh process compiles every function it enters and, for about 0.6 ms each, a rule
# for every new pair of "operator or member name" and "type of the value". So the code of a first call prefers operators
# that need no such rule (-is, -like, -contains, -f, -join) to .NET methods and to bare truth tests (if ($x),
# -not $x), and rare branches (live probe, friction, telemetry, native fallbacks) are functions of their own.

function Find-FileDoExe {
    # The engine's compiled PATH search takes a third of the time of the loop in Find-FileDoOnPath. GetCommands, unlike
    # GetCommand, does not search the modules on a miss (0.7 s in pwsh, also with $PSModuleAutoLoadingPreference 'None').
    # Only a plain filedo.exe hit is taken: then no earlier folder holds another match, so both searches agree; every
    # other case goes through the loop.
    if ($env:PATH -like '?*' -and $env:PATH -notlike '*"*') {
        foreach ($cmd in $ExecutionContext.InvokeCommand.GetCommands('filedo', 'Application', $false)) {
            $exe = $cmd.Path
            if ($exe -like '*\filedo.exe') { return $exe }
            break
        }
    }
    return Find-FileDoOnPath -Name 'filedo'
}

# Capability cache: parsing the ~130 KB manifest costs more than 100 ms in a fresh process, so its names are kept in a
# small text file per exe size and write time: one "<operation>" or "<operation>|<option>" a line, then the key (format,
# exe path, size, time), which being last also proves the file whole. A miss, damage or I/O error falls back to the
# live probe.
function Write-FileDoCapsCache([string]$Path, [string]$Key, [string[]]$Known) {
    if ($Known.Count -eq 0) { return }
    try {
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path))
        $temp = "$Path.$PID.tmp"
        [IO.File]::WriteAllLines($temp, [string[]]($Known + $Key), $global:FileDoCliUtf8NoBom)
        try {
            if ([IO.File]::Exists($Path)) { [IO.File]::Delete($Path) }
            [IO.File]::Move($temp, $Path)
        } finally {
            if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) }
        }
    } catch {
        # A cache that cannot be written only costs the next process a live probe.
    }
}

function Get-FileDoLiveCaps([string]$Exe) {
    # Live probe preferring `filedo commands --json --compact` (~21 KB, includes flat commands[].options)
    # with automatic fallback to `filedo commands --json` on exit 10 for older FileDO builds.
    $ops = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    $opOptions = New-Object 'System.Collections.Hashtable' ([System.StringComparer]::OrdinalIgnoreCase)
    $cmdArgs = @('commands', '--json', '--compact')
    $prevEap = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $raw = Invoke-FileDoExe -Exe $Exe -Arguments $cmdArgs
        $code = $LASTEXITCODE
        if ($code -eq 10) {
            $cmdArgs = @('commands', '--json')
            $raw = Invoke-FileDoExe -Exe $Exe -Arguments $cmdArgs
            $code = $LASTEXITCODE
        }
        $ErrorActionPreference = $prevEap
        $text = ($raw | Out-String).Trim()
        if ($code -ne 0 -or -not $text) {
            $cmdLabel = $cmdArgs -join ' '
            $friction = "friction on '$cmdLabel': exit=$code"
            $hint = "Ensure 'filedo commands --json' returns exit 0 and valid JSON."
            Write-Warning "[filedo-cli] $friction | fix: $hint"
            Write-FileDoFrictionRecord -Operation 'commands' -Arguments $cmdArgs -ExitCode $code -Friction $friction -FixHint $hint -RawTail $text
            return $null
        }
        $manifest = $text | ConvertFrom-Json
        if ($manifest.PSObject.Properties['families']) {
            foreach ($fam in @($manifest.families)) {
                foreach ($op in @($fam.operations)) {
                    if ($op.name) {
                        $opName = [string]$op.name
                        [void]$ops.Add($opName)
                        $optSet = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
                        if ($op.PSObject.Properties['options']) {
                            foreach ($opt in @($op.options)) {
                                if ($opt) { [void]$optSet.Add([string]$opt) }
                            }
                        }
                        $opOptions[$opName] = $optSet
                    }
                }
            }
        }
        if ($manifest.PSObject.Properties['commands']) {
            foreach ($c in @($manifest.commands)) {
                if ($c.name) {
                    $cName = [string]$c.name
                    [void]$ops.Add($cName)
                    if (-not $opOptions.ContainsKey($cName)) {
                        $optSet = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
                        if ($c.PSObject.Properties['options']) {
                            foreach ($opt in @($c.options)) {
                                if ($opt) { [void]$optSet.Add([string]$opt) }
                            }
                        }
                        $opOptions[$cName] = $optSet
                    }
                }
            }
        }
    } catch {
        $ErrorActionPreference = $prevEap
        $cmdLabel = $cmdArgs -join ' '
        $friction = "friction probing '$Exe $cmdLabel': $($_.Exception.Message)"
        $hint = "Ensure 'filedo commands --json' outputs valid UTF-8 JSON."
        Write-Warning "[filedo-cli] $friction | fix: $hint"
        Write-FileDoFrictionRecord -Operation 'commands' -Arguments $cmdArgs -ExitCode -1 -Friction $friction -FixHint $hint -RawTail $_.Exception.Message
        return $null
    }

    # One plain list, searched with -contains (case-insensitive): "<operation>" and "<operation>|<option>".
    return , [string[]]@(
        $ops
        foreach ($name in $opOptions.Keys) { foreach ($opt in $opOptions[$name]) { "$name|$opt" } }
    )
}

function Get-FileDoCli {
    # The program and the names it knows, or $null with the reason in $script:FileDoCliUnavailableReason.
    if ($env:FILEDO_CLI_DISABLE -like '1') {
        $script:FileDoCliUnavailableReason = 'disabled'
        return $null
    }
    if ($script:FileDoCliProbed) { return $script:FileDoCliCache }
    $script:FileDoCliProbed = $true
    $script:FileDoCliCache = $null

    $exe = $env:FILEDO_CLI_EXE
    if ($exe -isnot [string] -or -not [IO.File]::Exists($exe)) { $exe = Find-FileDoExe }
    if ($exe -isnot [string]) {
        $exe = 'C:\GD\tc\SZA\_APP\filedo.exe'
        if (-not [IO.File]::Exists($exe)) {
            $script:FileDoCliUnavailableReason = 'exe-missing'
            return $null
        }
    }

    $known = $null
    $path = $null
    $key = ''   # not $null: with no folder for the cache, $null -contains $null would pass for a hit
    try {
        $dir = $env:FILEDO_CLI_CACHE_DIR
        if ($dir -notlike '?*' -and $env:TEMP -like '?*') { $dir = "$env:TEMP\filedocli-caps" }
        if ($dir -like '?*') {
            $file = [IO.FileInfo]$exe
            $stamp = '{0}-{1:yyyyMMddHHmmssfffffff}' -f $file.Length, $file.LastWriteTimeUtc
            $key = "v4|$exe|$stamp"
            $path = "$dir\v4-$stamp.txt"
            $known = [IO.File]::ReadAllLines($path)
        }
    } catch { }
    if ($known -notcontains $key) {
        $known = Get-FileDoLiveCaps $exe
        if ($known -isnot [array]) {
            $script:FileDoCliUnavailableReason = 'probe-failed'
            return $null
        }
        if ($path -like '?*') { Write-FileDoCapsCache $path $key $known }
    }
    $global:LASTEXITCODE = 0
    $script:FileDoCliUnavailableReason = ''
    $script:FileDoCliCache = @{ Exe = $exe; Known = $known }
    return $script:FileDoCliCache
}

function Resolve-FileDoCli {
    # Get-FileDoCli for scripts: also lists the operations, those with 'nohist', and the "operation|option" pairs.
    $cli = Get-FileDoCli
    if ($cli -is [hashtable] -and -not $cli.ContainsKey('Ops')) {
        $cli['Ops'] = @($cli['Known'] -notlike '*|*')
        $cli['Options'] = @(@($cli['Known'] -like '*|*') -notlike 'v4|*')
        $cli['NoHistOps'] = @(foreach ($name in $cli['Options'] -like '*|nohist') { $name.Substring(0, $name.Length - 7) })
    }
    return $cli
}

# The two capability tests are plain functions: the parameter binding of an advanced one costs about 2 ms each.
function Test-FileDoCliOperation([string]$Name) {
    $cli = Get-FileDoCli
    if ($null -eq $cli) { return $false }
    return $cli.Known -contains $Name
}

function Test-FileDoCliOption([string]$Name, [string]$Option) {
    $cli = Get-FileDoCli
    if ($null -eq $cli) { return $false }
    return $cli.Known -contains "$Name|$Option"
}

function Get-FileDoLastLine($Lines) {
    for ($i = @($Lines).Count - 1; $i -ge 0; $i--) {
        $text = ([string]$Lines[$i]).Trim()
        if ($text) { return $text }
    }
    return ''
}

function Get-FileDoFriction {
    # Reports a finished call that did not go as asked; returns $null when nothing is wrong after all.
    param([string]$Operation, [string[]]$Arguments, [int]$ExitCode, $Parsed, [string]$ParseError, [bool]$CodeAllowed, [string]$LastLine, [string]$RawText)
    $friction = $null
    if ($ParseError) {
        $friction = "JSON parse friction on '$Operation' (exit $ExitCode): $ParseError"
    } elseif ($Parsed.PSObject.Properties['exitCode'] -and [int]$Parsed.exitCode -ne $ExitCode) {
        $friction = "ExitCode mismatch on '$Operation': process=$ExitCode json=$($Parsed.exitCode)"
    } elseif (-not $CodeAllowed) {
        $msg = if ($Parsed.PSObject.Properties['message'] -and $Parsed.message) { [string]$Parsed.message } else { $LastLine }
        $friction = "Command '$Operation' exited $($ExitCode): $msg"
    }
    if (-not $friction) { return $null }
    $fixHint = Get-FileDoFrictionFixHint -Operation $Operation -ExitCode $ExitCode -FrictionText $friction -RawText $RawText
    Write-Warning "[filedo-cli] $friction | fix: $fixHint"
    Write-FileDoFrictionRecord -Operation $Operation -Arguments $Arguments -ExitCode $ExitCode -Friction $friction -FixHint $fixHint -RawTail $RawText
    return @{ Text = $friction; FixHint = $fixHint }
}

function Get-FileDoUnavailableResult([string]$Operation, $Timer) {
    if ($null -ne $Timer) {
        $reason = Get-FileDoFallbackReason -Operation $Operation
        Write-FileDoStatsRecord -Timer $Timer -Operation $Operation -Mode 'fallback' -FallbackReason $reason -ExitCode -1 -Ok $false -ItemCount 0 -Target ''
    }
    return [pscustomobject]@{
        Available = $false
        Ok        = $false
        ExitCode  = -1
        Json      = $null
        Raw       = ''
        Friction  = $null
        FixHint   = $null
    }
}

function Invoke-FileDoRun($Cli, $Operation, $Arguments, $AllowExitCodes) {
    # One FileDO call, for callers with strict mode off. Answers five values: the parsed JSON, whether the call went
    # well, the exit code, the raw text, and the friction record ($null when there is nothing to report).
    $argv = @($Arguments) -like '?*'
    $argv = @(
        $argv
        if ($Cli.Known -contains "$Operation|nohist" -and $argv -notcontains 'nohist' -and $argv -notcontains 'no_history') { 'nohist' }
        if ($argv -notcontains '--json') { '--json' }
    )
    $lines = @(Invoke-FileDoExe $Cli.Exe $argv)
    $code = $LASTEXITCODE
    $json = $null
    if ($lines[-1] -like '{*') { try { $json = ConvertFrom-Json $lines[-1] } catch { } }
    if ($json -is [object] -and $json.exitCode -eq $code -and $AllowExitCodes -contains $code) {
        $global:LASTEXITCODE = 0
        return $json, $true, $code, ($lines -join "`n"), $null
    }
    return Get-FileDoTroubledRun $Operation $argv $lines $code $AllowExitCodes
}

function Get-FileDoTroubledRun($Operation, $Arguments, $Lines, $ExitCode, $AllowExitCodes) {
    # The five values of a call that is not plainly good: a code that is not allowed, no JSON, or JSON with another code.
    $raw = $Lines -join "`n"
    $last = Get-FileDoLastLine $Lines
    $json = $null
    $parseError = $null
    if ($last -like '{*') {
        try { $json = ConvertFrom-Json $last } catch { $parseError = $_.Exception.Message }
    } elseif ($last) {
        $parseError = "non-JSON output: $last"
    } else {
        $parseError = 'empty output'
    }
    $allowed = $AllowExitCodes -contains $ExitCode
    $friction = Get-FileDoFriction -Operation $Operation -Arguments $Arguments -ExitCode $ExitCode -Parsed $json -ParseError $parseError -CodeAllowed $allowed -LastLine $last -RawText $raw
    $ok = $allowed -and $null -ne $json
    if ($ok) { $global:LASTEXITCODE = 0 }
    return $json, $ok, $ExitCode, $raw, $friction
}

function Invoke-FileDoJson {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Operation,
        [Parameter(Mandatory)][string[]]$Arguments,
        [int[]]$AllowExitCodes = @(0),
        [switch]$NoStats
    )
    # A JSON field that is not there reads as $null here, also under a caller's strict mode.
    Set-StrictMode -Off
    $timer = if (-not $NoStats) { Start-FileDoStatsTimer }
    $cli = Get-FileDoCli
    if ($cli.Known -notcontains $Operation) { return Get-FileDoUnavailableResult $Operation $timer }

    $json, $ok, $code, $raw, $friction = Invoke-FileDoRun $cli $Operation $Arguments $AllowExitCodes
    if ($timer) {
        $target = if ($Arguments.Count -ge 2) { $Arguments[1] } else { $Arguments[0] }
        Write-FileDoStatsRecord -Timer $timer -Operation $Operation -Mode 'filedo' -ExitCode $code -Ok $ok -Target $target
    }
    return [pscustomobject]@{
        Available = $true
        Ok        = $ok
        ExitCode  = $code
        Json      = $json
        Raw       = $raw
        Friction  = $friction.Text
        FixHint   = $friction.FixHint
    }
}

function ConvertTo-FileDoFullPath([string]$Path) {
    if ($Path -like '?:\*' -or $Path -like '\\*') { return [IO.Path]::GetFullPath($Path) }
    return Get-FileDoFullPathFromHere $Path
}

function Get-FileDoFullPathFromHere([string]$Path) {
    if ([IO.Path]::IsPathRooted($Path)) { return [IO.Path]::GetFullPath($Path) }
    return [IO.Path]::GetFullPath((Join-Path (Get-Location).Path $Path))
}

function Get-FileDoSha256 {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [switch]$Upper
    )
    # A JSON field that is not there reads as $null here, also under a caller's strict mode.
    Set-StrictMode -Off
    $statsTimer = if ($env:FILEDO_CLI_STATS_LOG -like '?*') { Start-FileDoStatsTimer }
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $full = ConvertTo-FileDoFullPath $Path
    try {
        $cli = Get-FileDoCli
        if ($cli.Known -contains 'hash') {
            $statsMode = 'filedo'
            $json, $ok, $statsExit, $null, $friction = Invoke-FileDoRun $cli 'hash' @('hash', $full) 0
            $hex = [string]$json.data.hash
            if (-not $ok -or $hex -notlike '?*') {
                throw "filedo hash failed for '$Path' (exit $statsExit): $($friction.Text)"
            }
            $statsOk = $true
            if ($Upper) { return $hex.ToUpperInvariant() }
            return $hex.ToLowerInvariant()
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'hash' } else { '' }
        $hex = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash
        $statsOk = $true
        if ($Upper) { return $hex.ToUpperInvariant() }
        return $hex.ToLowerInvariant()
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'hash' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $full }
    }
}

function Get-FileDoDirSha256MapNative([string]$full, [switch]$Upper, [hashtable]$map) {
    $count = 0
    $basePrefix = $full.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    foreach ($f in (Get-ChildItem -LiteralPath $full -Recurse -File -Force)) {
        $rel = if ($f.FullName.StartsWith($basePrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
            $f.FullName.Substring($basePrefix.Length) -replace '\\', '/'
        } else {
            $f.Name
        }
        $hex = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash
        $hex = if ($Upper) { $hex.ToUpperInvariant() } else { $hex.ToLowerInvariant() }
        $map[$rel] = $hex
        $map[$f.FullName] = $hex
        $count++
    }
    return $count
}

function Get-FileDoDirSha256Map {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [switch]$Upper
    )
    # A JSON field that is not there reads as $null here, also under a caller's strict mode.
    Set-StrictMode -Off
    $statsTimer = if ($env:FILEDO_CLI_STATS_LOG -like '?*') { Start-FileDoStatsTimer }
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    $full = ConvertTo-FileDoFullPath $Path
    $map = @{}
    try {
        $cli = Get-FileDoCli
        $hasHash = $cli.Known -contains 'hash'
        if (-not [IO.Directory]::Exists($full)) {
            if ($hasHash) { $statsMode = 'filedo' }
            elseif ($null -ne $statsTimer) { $statsReason = Get-FileDoFallbackReason -Operation 'hash' }
            $statsOk = $true
            return $map
        }

        if ($hasHash) {
            $statsMode = 'filedo'
            $json, $ok, $statsExit, $null, $friction = Invoke-FileDoRun $cli 'hash' @('hash', $full) 0
            $data = $json.data
            if (-not $ok -or -not $data) {
                throw "filedo hash failed for folder '$Path' (exit $statsExit): $($friction.Text)"
            }
            foreach ($entry in $data.files) {
                if (-not $entry -or $entry.path -notlike '?*' -or $entry.hash -notlike '?*') { continue }
                $rel = ([string]$entry.path).Replace('\', '/')
                $hex = [string]$entry.hash
                $hex = if ($Upper) { $hex.ToUpperInvariant() } else { $hex.ToLowerInvariant() }
                $map[$rel] = $hex
                $map[[IO.Path]::GetFullPath("$full\$rel")] = $hex
                $statsCount++
            }
            $statsOk = $true
            return $map
        }

        if ($null -ne $statsTimer) { $statsReason = Get-FileDoFallbackReason -Operation 'hash' }
        $statsCount = Get-FileDoDirSha256MapNative $full -Upper:$Upper $map
        $statsOk = $true
        return $map
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        if ($statsMode -like 'fallback') { $statsCount = [int]($map.Count / 2) }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'hash-dir' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target $full }
    }
}

function Copy-FileDoItemNative([string]$srcFull, [string]$dstFull, [switch]$Replace) {
    # Returns the number of files copied.
    if (Test-Path -LiteralPath $srcFull -PathType Container) {
        if (-not (Test-Path -LiteralPath $dstFull -PathType Container)) {
            [void][IO.Directory]::CreateDirectory($dstFull)
        }
        $count = @(Get-ChildItem -LiteralPath $srcFull -Recurse -File -Force).Count
        foreach ($child in (Get-ChildItem -LiteralPath $srcFull -Force)) {
            Copy-Item -LiteralPath $child.FullName -Destination (Join-Path $dstFull $child.Name) -Recurse -Force:$Replace
        }
        return $count
    }
    $dstParent = if (Test-Path -LiteralPath $dstFull -PathType Container) { $dstFull } else { Split-Path -Parent $dstFull }
    if ($dstParent -and -not (Test-Path -LiteralPath $dstParent -PathType Container)) {
        [void][IO.Directory]::CreateDirectory($dstParent)
    }
    Copy-Item -LiteralPath $srcFull -Destination $dstFull -Force:$Replace
    return 1
}

function Copy-FileDoItem {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Source,
        [Parameter(Mandatory)][string]$Destination,
        [switch]$Replace,
        [switch]$Permanent
    )
    # A JSON field that is not there reads as $null here, also under a caller's strict mode.
    Set-StrictMode -Off
    $statsTimer = if ($env:FILEDO_CLI_STATS_LOG -like '?*') { Start-FileDoStatsTimer }
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 1
    $srcFull = ConvertTo-FileDoFullPath $Source
    $dstFull = ConvertTo-FileDoFullPath $Destination

    try {
        $cli = Get-FileDoCli
        if ($cli.Known -contains 'copy') {
            $statsMode = 'filedo'
            $dstDir = $dstFull
            if (-not [IO.Directory]::Exists($dstFull) -and -not [IO.Directory]::Exists($srcFull)) {
                $dstDir = [IO.Path]::GetDirectoryName($dstFull.TrimEnd('\'))
            }
            if ($dstDir) { [void][IO.Directory]::CreateDirectory($dstDir) }

            $argsList = @('copy', $srcFull, $dstFull)
            if ($Replace) { $argsList += 'replace' }
            if ($Permanent) { $argsList += '--permanent' }
            $allow = if ($Replace) { @(0) } else { @(0, 2) }
            $json, $ok, $statsExit, $null, $friction = Invoke-FileDoRun $cli 'copy' $argsList $allow
            if (-not $ok) {
                throw "filedo copy failed '$Source' -> '$Destination' (exit $statsExit): $($friction.Text)"
            }
            $copied = $json.numbers.copiedFiles
            if ($null -ne $copied) { $statsCount = [int]$copied }
            $statsOk = $true
            return
        }

        if ($null -ne $statsTimer) { $statsReason = Get-FileDoFallbackReason -Operation 'copy' }
        $statsCount = Copy-FileDoItemNative $srcFull $dstFull -Replace:$Replace
        $statsOk = $true
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'copy' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target "$srcFull -> $dstFull" }
    }
}

function Move-FileDoItem {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Source,
        [Parameter(Mandatory)][string]$Destination,
        [switch]$Replace,
        [switch]$Permanent,
        [switch]$NoUndo
    )
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $srcFull = ConvertTo-FileDoFullPath $Source
    $dstFull = ConvertTo-FileDoFullPath $Destination

    try {
        $dstParent = if (Test-Path -LiteralPath $dstFull -PathType Container) { $dstFull } else { Split-Path -Parent $dstFull }
        if ($dstParent -and -not (Test-Path -LiteralPath $dstParent -PathType Container)) {
            [void][IO.Directory]::CreateDirectory($dstParent)
        }

        if (Test-FileDoCliOperation 'move') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('move')
            [void]$argsList.Add($srcFull)
            [void]$argsList.Add($dstFull)
            [void]$argsList.Add('--yes')
            if ($Replace) { [void]$argsList.Add('--replace') }
            if ($Permanent) { [void]$argsList.Add('--permanent') }
            if (($NoUndo -or $Permanent) -and (Test-FileDoCliOption -Name 'move' -Option '--no-undo')) {
                [void]$argsList.Add('--no-undo')
            }
            $res = Invoke-FileDoJson -Operation 'move' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok) {
                throw "filedo move failed '$Source' -> '$Destination' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $statsOk = $true
            return
        }

        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'move' } else { '' }
        Move-Item -LiteralPath $srcFull -Destination $dstFull -Force:$Replace
        $statsOk = $true
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'move' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target "$srcFull -> $dstFull" }
    }
}

function Remove-FileDoItemNative([string]$full, [switch]$IgnoreErrors) {
    if ($IgnoreErrors) {
        Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction SilentlyContinue
    } else {
        Remove-Item -LiteralPath $full -Recurse -Force
    }
}

function Remove-FileDoItem {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [switch]$Permanent,
        [switch]$IgnoreErrors
    )
    # A JSON field that is not there reads as $null here, also under a caller's strict mode.
    Set-StrictMode -Off
    $statsTimer = if ($env:FILEDO_CLI_STATS_LOG -like '?*') { Start-FileDoStatsTimer }
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    $full = ConvertTo-FileDoFullPath $Path
    try {
        $cli = Get-FileDoCli
        $hasDelete = $cli.Known -contains 'delete'
        if (-not [IO.File]::Exists($full) -and -not [IO.Directory]::Exists($full)) {
            if ($hasDelete) { $statsMode = 'filedo' }
            elseif ($null -ne $statsTimer) { $statsReason = Get-FileDoFallbackReason -Operation 'delete' }
            $statsOk = $true
            return
        }
        $statsCount = 1

        if ($hasDelete) {
            $statsMode = 'filedo'
            $argsList = @('delete', $full, '--yes')
            if ($Permanent) { $argsList += '--permanent' }
            $json, $ok, $statsExit, $null, $friction = Invoke-FileDoRun $cli 'delete' $argsList @(0, 11)
            if (($ok -or $statsExit -eq 11) -and -not [IO.File]::Exists($full) -and -not [IO.Directory]::Exists($full)) {
                $statsOk = $true
                return
            }
            if ($IgnoreErrors) {
                Remove-FileDoItemNative $full -IgnoreErrors
                $statsMode = 'fallback'
                $statsReason = 'filedo-error'
                $statsOk = $true
                return
            }
            throw "filedo delete failed for '$Path' (exit $statsExit): $($friction.Text)"
        }

        if ($null -ne $statsTimer) { $statsReason = Get-FileDoFallbackReason -Operation 'delete' }
        Remove-FileDoItemNative $full -IgnoreErrors:$IgnoreErrors
        $statsOk = $true
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'delete' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target $full }
    }
}

function New-FileDoZip {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Source,
        [Parameter(Mandatory)][string]$Destination,
        [switch]$IncludeRoot
    )
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $srcFull = ConvertTo-FileDoFullPath $Source
    $dstFull = ConvertTo-FileDoFullPath $Destination
    try {
        $dstParent = Split-Path -Parent $dstFull
        if ($dstParent -and -not (Test-Path -LiteralPath $dstParent -PathType Container)) {
            [void][IO.Directory]::CreateDirectory($dstParent)
        }
        if (Test-Path -LiteralPath $dstFull) {
            Remove-FileDoItem -Path $dstFull -Permanent
        }

        $canBackupIncludeRoot = (-not $IncludeRoot) -or (Test-FileDoCliOption -Name 'backup' -Option '--include-root')
        if ($canBackupIncludeRoot -and (Test-Path -LiteralPath $srcFull -PathType Container) -and (Test-FileDoCliOperation 'backup')) {
            $statsMode = 'filedo'
            $backupArgs = New-Object System.Collections.Generic.List[string]
            [void]$backupArgs.Add('backup')
            [void]$backupArgs.Add($srcFull)
            [void]$backupArgs.Add('to')
            [void]$backupArgs.Add($dstFull)
            if ($IncludeRoot) { [void]$backupArgs.Add('--include-root') }
            [void]$backupArgs.Add('y')
            $res = Invoke-FileDoJson -Operation 'backup' -Arguments $backupArgs.ToArray() -NoStats
            $statsExit = $res.ExitCode
            if ($res.Ok -and (Test-Path -LiteralPath $dstFull -PathType Leaf)) {
                $statsOk = $true
                return
            }
            throw "filedo backup failed '$Source' -> '$Destination' (exit $($res.ExitCode)): $($res.Friction)"
        }

        if ($null -ne $statsTimer) {
            $statsReason = if (-not $canBackupIncludeRoot) { Get-FileDoFallbackReason -Operation 'backup' -Option '--include-root' } elseif (-not (Test-Path -LiteralPath $srcFull -PathType Container)) { 'unsupported-target' } else { Get-FileDoFallbackReason -Operation 'backup' }
        }
        if (Test-Path -LiteralPath $srcFull -PathType Container) {
            Add-Type -AssemblyName System.IO.Compression.FileSystem
            [System.IO.Compression.ZipFile]::CreateFromDirectory(
                $srcFull,
                $dstFull,
                [System.IO.Compression.CompressionLevel]::Optimal,
                [bool]$IncludeRoot
            )
        } else {
            Compress-Archive -LiteralPath $srcFull -DestinationPath $dstFull -Force
        }
        $statsOk = $true
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'zip' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target "$srcFull -> $dstFull" }
    }
}

function Compare-FileDoFolders {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Source,
        [Parameter(Mandatory)][string]$Destination,
        [switch]$ByHash
    )
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    $srcFull = ConvertTo-FileDoFullPath $Source
    $dstFull = ConvertTo-FileDoFullPath $Destination

    try {
        if (Test-FileDoCliOperation 'compare') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('compare')
            [void]$argsList.Add($srcFull)
            [void]$argsList.Add($dstFull)
            [void]$argsList.Add('--strict')
            if ($ByHash) { [void]$argsList.Add('--by-hash') }
            $res = Invoke-FileDoJson -Operation 'compare' -Arguments $argsList.ToArray() -AllowExitCodes @(0, 1) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok) {
                throw "filedo compare failed '$Source' vs '$Destination' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $nums = if ($res.Json.PSObject.Properties['numbers']) { $res.Json.numbers } else { $null }
            $items = if ($res.Json.PSObject.Properties['items']) { @($res.Json.items) } else { @() }
            $sameCount = if ($nums -and $nums.PSObject.Properties['sameFiles']) { [int]$nums.sameFiles } else { 0 }
            $diffCount = if ($nums -and $nums.PSObject.Properties['differentFiles']) { [int]$nums.differentFiles } else { 0 }
            $onlySrcCount = if ($nums -and $nums.PSObject.Properties['onlyInSource']) { [int]$nums.onlyInSource } else { 0 }
            $onlyDstCount = if ($nums -and $nums.PSObject.Properties['onlyInTarget']) { [int]$nums.onlyInTarget } else { 0 }
            $statsCount = $sameCount + $diffCount + $onlySrcCount + $onlyDstCount
            $statsOk = $true
            return [pscustomobject]@{
                Equal          = ($res.ExitCode -eq 0)
                ExitCode       = $res.ExitCode
                SameFiles      = $sameCount
                DifferentFiles = $diffCount
                OnlyInSource   = $onlySrcCount
                OnlyInTarget   = $onlyDstCount
                Items          = $items
                Raw            = $res.Json
            }
        }

        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'compare' } else { '' }
        if (-not (Test-Path -LiteralPath $srcFull -PathType Container)) { throw "Compare-FileDoFolders: source folder not found: $Source" }
        if (-not (Test-Path -LiteralPath $dstFull -PathType Container)) { throw "Compare-FileDoFolders: destination folder not found: $Destination" }

        $srcPrefix = $srcFull.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
        $dstPrefix = $dstFull.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
        $srcMap = @{}
        foreach ($f in (Get-ChildItem -LiteralPath $srcFull -Recurse -File -Force)) {
            $rel = $f.FullName.Substring($srcPrefix.Length) -replace '\\', '/'
            $srcMap[$rel] = $f
        }
        $dstMap = @{}
        foreach ($f in (Get-ChildItem -LiteralPath $dstFull -Recurse -File -Force)) {
            $rel = $f.FullName.Substring($dstPrefix.Length) -replace '\\', '/'
            $dstMap[$rel] = $f
        }

        $same = 0; $diff = 0; $onlySrc = 0; $onlyDst = 0
        $items = New-Object System.Collections.Generic.List[object]
        foreach ($rel in $srcMap.Keys) {
            if (-not $dstMap.ContainsKey($rel)) {
                $onlySrc++
                [void]$items.Add([pscustomobject]@{ kind = 'only-in-source'; path = $rel; reason = 'missing in target' })
                continue
            }
            $sf = $srcMap[$rel]; $df = $dstMap[$rel]
            $matches = $false
            if ($ByHash) {
                if ($sf.Length -eq $df.Length) {
                    $sh = (Get-FileHash -LiteralPath $sf.FullName -Algorithm SHA256).Hash
                    $dh = (Get-FileHash -LiteralPath $df.FullName -Algorithm SHA256).Hash
                    $matches = ($sh -eq $dh)
                }
            } else {
                $matches = ($sf.Length -eq $df.Length) -and ([Math]::Abs(($sf.LastWriteTimeUtc - $df.LastWriteTimeUtc).TotalSeconds) -le 2)
            }
            if ($matches) {
                $same++
            } else {
                $diff++
                [void]$items.Add([pscustomobject]@{ kind = 'differ'; path = $rel; reason = 'differs between source and target' })
            }
        }
        foreach ($rel in $dstMap.Keys) {
            if (-not $srcMap.ContainsKey($rel)) {
                $onlyDst++
                [void]$items.Add([pscustomobject]@{ kind = 'only-in-target'; path = $rel; reason = 'missing in source' })
            }
        }

        $equal = ($diff -eq 0 -and $onlySrc -eq 0 -and $onlyDst -eq 0)
        $statsExit = if ($equal) { 0 } else { 1 }
        $statsCount = $same + $diff + $onlySrc + $onlyDst
        $statsOk = $true
        return [pscustomobject]@{
            Equal          = $equal
            ExitCode       = $statsExit
            SameFiles      = $same
            DifferentFiles = $diff
            OnlyInSource   = $onlySrc
            OnlyInTarget   = $onlyDst
            Items          = $items.ToArray()
            Raw            = $null
        }
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'compare' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target "$srcFull vs $dstFull" }
    }
}

function Get-FileDoProcessesNative([string]$Name) {
    try {
        $cimProcs = if (-not [string]::IsNullOrWhiteSpace($Name)) {
            $exeName = if ($Name.EndsWith('.exe', [System.StringComparison]::OrdinalIgnoreCase)) { $Name } else { "$Name.exe" }
            $escaped = $exeName.Replace("'", "''")
            @(Get-CimInstance -ClassName Win32_Process -Filter "Name = '$escaped'" -Property ProcessId, ParentProcessId, Name, ExecutablePath -ErrorAction Stop)
        } else {
            @(Get-CimInstance -ClassName Win32_Process -Property ProcessId, ParentProcessId, Name, ExecutablePath -ErrorAction Stop)
        }
        return @($cimProcs | ForEach-Object {
            [pscustomobject]@{
                pid       = [int]$_.ProcessId
                parentPid = [int]$_.ParentProcessId
                name      = [string]$_.Name
                path      = [string]$_.ExecutablePath
            }
        })
    } catch { }

    $procs = if (-not [string]::IsNullOrWhiteSpace($Name)) {
        $short = [IO.Path]::GetFileNameWithoutExtension($Name)
        @(Get-Process -Name $short -ErrorAction SilentlyContinue)
    } else {
        @(Get-Process -ErrorAction SilentlyContinue)
    }
    return @($procs | ForEach-Object {
        $pPath = $null
        try { $pPath = $_.Path } catch { }
        [pscustomobject]@{
            pid       = $_.Id
            parentPid = 0
            name      = "$($_.ProcessName).exe"
            path      = $pPath
        }
    })
}

function Get-FileDoProcesses {
    [CmdletBinding()]
    param(
        [string]$Name = ''
    )
    # A JSON field that is not there reads as $null here, also under a caller's strict mode.
    Set-StrictMode -Off
    $statsTimer = if ($env:FILEDO_CLI_STATS_LOG -like '?*') { Start-FileDoStatsTimer }
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    try {
        $cli = Get-FileDoCli
        $hasOp = $cli.Known -contains 'query processes'
        if ($hasOp) {
            $argsList = @('query', 'processes')
            if (-not [string]::IsNullOrWhiteSpace($Name)) {
                $exeName = if ($Name -like '*.exe') { $Name } else { "$Name.exe" }
                $argsList += '--name', $exeName
            }
            $json, $ok, $runExit, $null, $null = Invoke-FileDoRun $cli 'query processes' $argsList 0
            if ($ok -and $json.data) {
                $rows = @($json.data.processes)
                $statsMode = 'filedo'
                $statsExit = $runExit
                $statsCount = $rows.Count
                $statsOk = $true
                return $rows
            }
        }

        if ($null -ne $statsTimer) {
            $statsReason = if ($hasOp) { 'filedo-error' } else { Get-FileDoFallbackReason -Operation 'query processes' }
        }
        $rows = @(Get-FileDoProcessesNative $Name)
        $statsCount = $rows.Count
        $statsOk = $true
        return $rows
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'query processes' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target $Name }
    }
}

function Get-FileDoProcessDescendants {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][int]$RootPid,
        [string]$Name = ''
    )
    $all = @(Get-FileDoProcesses)
    $byParent = @{}
    foreach ($p in $all) {
        if (-not $p -or -not $p.PSObject.Properties['parentPid']) { continue }
        $ppid = [int]$p.parentPid
        if (-not $byParent.ContainsKey($ppid)) {
            $byParent[$ppid] = New-Object System.Collections.Generic.List[object]
        }
        [void]$byParent[$ppid].Add($p)
    }

    $seen = New-Object 'System.Collections.Generic.HashSet[int]'
    $queue = New-Object 'System.Collections.Generic.Queue[int]'
    [void]$seen.Add($RootPid)
    $queue.Enqueue($RootPid)

    $desc = New-Object System.Collections.Generic.List[object]
    while ($queue.Count -gt 0) {
        $cur = $queue.Dequeue()
        if (-not $byParent.ContainsKey($cur)) { continue }
        foreach ($child in $byParent[$cur]) {
            $cpid = [int]$child.pid
            if ($seen.Add($cpid)) {
                $queue.Enqueue($cpid)
                [void]$desc.Add($child)
            }
        }
    }

    if ([string]::IsNullOrWhiteSpace($Name)) {
        return @($desc.ToArray())
    }
    $exeName = if ($Name.EndsWith('.exe', [System.StringComparison]::OrdinalIgnoreCase)) { $Name } else { "$Name.exe" }
    return @($desc | Where-Object { $_.name -ieq $exeName })
}

function Test-FileDoProcessRunning {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Name
    )
    if ($null -eq (Get-FileDoCli)) {
        $statsTimer = Start-FileDoStatsTimer
        $short = [IO.Path]::GetFileNameWithoutExtension($Name)
        $running = (@(Get-Process -Name $short -ErrorAction SilentlyContinue).Count -gt 0)
        if ($null -ne $statsTimer) {
            $reason = Get-FileDoFallbackReason -Operation 'query processes'
            Write-FileDoStatsRecord -Timer $statsTimer -Operation 'process-running' -Mode 'fallback' -FallbackReason $reason -ExitCode 0 -Ok $true -ItemCount ([int]$running) -Target $Name
        }
        return $running
    }
    $found = @(Get-FileDoProcesses -Name $Name)
    return ($found.Count -gt 0)
}

function Get-FileDoSystemInfo {
    [CmdletBinding()]
    param()
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    try {
        $res = Invoke-FileDoJson -Operation 'query system' -Arguments @('query', 'system') -NoStats
        if ($res.Available -and $res.Ok -and $res.Json.data) {
            $statsMode = 'filedo'
            $statsExit = $res.ExitCode
            $statsOk = $true
            return $res.Json.data
        }

        if ($null -ne $statsTimer) {
            $statsReason = if ($res.Available) { 'filedo-error' } else { Get-FileDoFallbackReason -Operation 'query system' }
        }
        $arch = if ([Environment]::Is64BitOperatingSystem) { 'x64' } else { 'x86' }
        $osVer = [Environment]::OSVersion.Version.ToString()
        $totalBytes = [int64]0
        $availBytes = [int64]0
        $uptimeSec = [int64]0
        $procName = ''
        try {
            $os = Get-CimInstance -ClassName Win32_OperatingSystem -ErrorAction SilentlyContinue
            if ($os) {
                if ($os.Version) { $osVer = [string]$os.Version }
                if ($os.TotalVisibleMemorySize) { $totalBytes = [int64]$os.TotalVisibleMemorySize * 1024L }
                if ($os.FreePhysicalMemory) { $availBytes = [int64]$os.FreePhysicalMemory * 1024L }
                if ($os.LastBootUpTime) { $uptimeSec = [int64][Math]::Floor(([DateTime]::Now - $os.LastBootUpTime).TotalSeconds) }
            }
            $rawCpu = [Microsoft.Win32.Registry]::GetValue('HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0', 'ProcessorNameString', '')
            if ($rawCpu) { $procName = ([string]$rawCpu).Trim() }
        } catch { }

        $statsOk = $true
        return [pscustomobject]@{
            architecture           = $arch
            osVersion              = $osVer
            logicalProcessors      = [Environment]::ProcessorCount
            processorName          = $procName
            totalPhysicalBytes     = $totalBytes
            availablePhysicalBytes = $availBytes
            uptimeSeconds          = $uptimeSec
        }
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'query system' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target '' }
    }
}

function Wait-FileDoPid {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][int]$ProcessId,
        [string]$Timeout = '10s'
    )
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    try {
        # Prefer --allow-missing when advertised (FILEDO-0350/0390 fixed); keep exit 11 accepted for older builds.
        $waitArgs = New-Object System.Collections.Generic.List[string]
        [void]$waitArgs.Add('wait')
        [void]$waitArgs.Add('--pid')
        [void]$waitArgs.Add([string]$ProcessId)
        if (Test-FileDoCliOption -Name 'wait' -Option '--allow-missing') {
            [void]$waitArgs.Add('--allow-missing')
        }
        [void]$waitArgs.Add('--timeout')
        [void]$waitArgs.Add($Timeout)
        $res = Invoke-FileDoJson -Operation 'wait' -Arguments $waitArgs.ToArray() -AllowExitCodes @(0, 2, 11) -NoStats
        if ($res.Available) {
            $statsMode = 'filedo'
            $statsExit = $res.ExitCode
            $done = ($res.ExitCode -eq 0 -or $res.ExitCode -eq 11)
            $statsOk = $done -or ($res.ExitCode -eq 2)
            return $done
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'wait' } else { '' }
        try {
            $p = Get-Process -Id $ProcessId -ErrorAction SilentlyContinue
            if (-not $p) {
                $statsOk = $true
                return $true
            }
            $ms = ConvertTo-FileDoDurationMs -Timeout $Timeout
            $exited = $p.WaitForExit($ms)
            $statsExit = if ($exited) { 0 } else { 2 }
            $statsOk = $true
            return $exited
        } catch {
            $statsOk = $true
            return $true
        }
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'wait-pid' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target ([string]$ProcessId) }
    }
}

function Wait-FileDoPath {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][ValidateSet('exists', 'absent', 'stable', 'unlocked')][string]$Condition,
        [string]$Timeout = '10s'
    )
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $full = ConvertTo-FileDoFullPath $Path
    try {
        $res = Invoke-FileDoJson -Operation 'wait' -Arguments @('wait', $full, "--$Condition", '--timeout', $Timeout) -AllowExitCodes @(0, 2) -NoStats
        if ($res.Available) {
            $statsMode = 'filedo'
            $statsExit = $res.ExitCode
            $statsOk = ($res.ExitCode -eq 0 -or $res.ExitCode -eq 2)
            return ($res.ExitCode -eq 0)
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'wait' } else { '' }
        $ms = ConvertTo-FileDoDurationMs -Timeout $Timeout
        $deadline = [datetime]::UtcNow.AddMilliseconds($ms)
        $lastLen = -1L
        while ($true) {
            $exists = Test-Path -LiteralPath $full
            if ($Condition -eq 'exists' -and $exists) { $statsOk = $true; return $true }
            if ($Condition -eq 'absent' -and -not $exists) { $statsOk = $true; return $true }
            if ($Condition -eq 'unlocked' -and $exists -and (Test-Path -LiteralPath $full -PathType Leaf)) {
                try {
                    $fs = [IO.File]::Open($full, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
                    $fs.Dispose()
                    $statsOk = $true
                    return $true
                } catch { }
            }
            if ($Condition -eq 'stable' -and $exists -and (Test-Path -LiteralPath $full -PathType Leaf)) {
                $len = (Get-Item -LiteralPath $full).Length
                if ($lastLen -ge 0 -and $len -eq $lastLen) { $statsOk = $true; return $true }
                $lastLen = $len
            }
            if ([datetime]::UtcNow -ge $deadline) { break }
            Start-Sleep -Milliseconds 100
        }
        $statsExit = 2
        $statsOk = $true
        return $false
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'wait-path' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target "$Condition`:$full" }
    }
}

function Get-FileDoTextInfo {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [switch]$OnlyMixed,
        [switch]$OnlyIssues
    )
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    $full = ConvertTo-FileDoFullPath $Path
    try {
        $argsList = New-Object System.Collections.Generic.List[string]
        [void]$argsList.Add('text-info')
        [void]$argsList.Add($full)
        if ($OnlyMixed) { [void]$argsList.Add('--only-mixed') }
        if ($OnlyIssues) { [void]$argsList.Add('--only-issues') }
        $res = Invoke-FileDoJson -Operation 'text-info' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
        if ($res.Available) {
            $statsMode = 'filedo'
            $statsExit = $res.ExitCode
            if (-not $res.Ok) {
                throw "filedo text-info failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $statsCount = if ($res.Json.data -and $res.Json.data.PSObject.Properties['files']) { @($res.Json.data.files).Count } else { 0 }
            $statsOk = $true
            return $res.Json.data
        }

        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'text-info' } else { '' }
        $items = New-Object System.Collections.Generic.List[object]
        $targets = if (Test-Path -LiteralPath $full -PathType Container) {
            @(Get-ChildItem -LiteralPath $full -Recurse -File)
        } elseif (Test-Path -LiteralPath $full -PathType Leaf) {
            @(Get-Item -LiteralPath $full)
        } else {
            @()
        }
        foreach ($f in $targets) {
            $raw = [IO.File]::ReadAllText($f.FullName)
            $hasCrLf = $raw.Contains("`r`n")
            $hasBareLf = ($raw -replace "`r`n", '').Contains("`n")
            $mixed = ($hasCrLf -and $hasBareLf)
            $eol = if ($mixed) { 'mixed' } elseif ($hasCrLf) { 'crlf' } elseif ($hasBareLf) { 'lf' } else { 'none' }
            if ($OnlyMixed -and -not $mixed) { continue }
            [void]$items.Add([pscustomobject]@{
                path     = $f.FullName
                lineEnd  = $eol
                mixedEol = $mixed
            })
        }
        $statsCount = $items.Count
        $statsOk = $true
        return [pscustomobject]@{ files = $items.ToArray() }
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'text-info' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target $full }
    }
}

function Invoke-FileDoReplaceText {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string[]]$Path,
        [Parameter(Mandatory)][string]$OldFile,
        [Parameter(Mandatory)][string]$NewFile,
        [string]$Expect = '',
        [switch]$DryRun
    )
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    $oldFull = ConvertTo-FileDoFullPath $OldFile
    $newFull = ConvertTo-FileDoFullPath $NewFile
    $targetLabel = ($Path -join ',')

    try {
        if (Test-FileDoCliOperation 'replace-text') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('replace-text')
            foreach ($p in $Path) {
                [void]$argsList.Add((ConvertTo-FileDoFullPath $p))
            }
            [void]$argsList.Add('--old-file')
            [void]$argsList.Add($oldFull)
            [void]$argsList.Add('--new-file')
            [void]$argsList.Add($newFull)
            if (-not [string]::IsNullOrWhiteSpace($Expect)) {
                [void]$argsList.Add('--expect')
                [void]$argsList.Add($Expect)
            }
            if ($DryRun) { [void]$argsList.Add('--dry-run') }
            $res = Invoke-FileDoJson -Operation 'replace-text' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok) {
                throw "filedo replace-text failed (exit $($res.ExitCode)): $($res.Friction)"
            }
            $statsCount = if ($res.Json.data -and $res.Json.data.PSObject.Properties['replacements']) { [int]$res.Json.data.replacements } else { $Path.Count }
            $statsOk = $true
            return $res.Json.data
        }

        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'replace-text' } else { '' }
        $oldText = [IO.File]::ReadAllText($oldFull)
        $newText = [IO.File]::ReadAllText($newFull)
        $total = 0
        foreach ($p in $Path) {
            $full = ConvertTo-FileDoFullPath $p
            $raw = [IO.File]::ReadAllText($full)
            $idx = 0
            $count = 0
            while (($idx = $raw.IndexOf($oldText, $idx, [System.StringComparison]::Ordinal)) -ge 0) {
                $count++
                $idx += $oldText.Length
            }
            if ($Expect -and $Expect -ne 'all') {
                $want = [int]$Expect
                if ($count -ne $want) {
                    throw "replace-text expected $want match(es) in '$p', found $count"
                }
            } elseif ($count -eq 0) {
                throw "replace-text found 0 matches in '$p'"
            }
            $total += $count
            if (-not $DryRun) {
                $updated = $raw.Replace($oldText, $newText)
                [IO.File]::WriteAllText($full, $updated, $global:FileDoCliUtf8NoBom)
            }
        }
        $statsCount = $total
        $statsOk = $true
        return [pscustomobject]@{ replacements = $total; dryRun = [bool]$DryRun }
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'replace-text' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target $targetLabel }
    }
}

function Get-FileDoArchiveEntriesNative([string]$full) {
    if ($full.EndsWith('.tar.gz', [System.StringComparison]::OrdinalIgnoreCase) -or $full.EndsWith('.tgz', [System.StringComparison]::OrdinalIgnoreCase)) {
        # System32 bsdtar first: a GNU tar on PATH reads "C:\.." as a remote host.
        $tarExe = if ($env:SystemRoot) { Join-Path $env:SystemRoot 'System32\tar.exe' }
        if (-not $tarExe -or -not [IO.File]::Exists($tarExe)) { $tarExe = Find-FileDoOnPath -Name 'tar' }
        if (-not $tarExe) { throw "tar.exe not found for native listing of '$full'." }
        $names = @(& $tarExe -tzf $full)
        if ($LASTEXITCODE -ne 0) { throw "tar.exe failed listing '$full' (exit $LASTEXITCODE)." }
        # -tzf gives names only, so the sizes stay 0.
        return @(foreach ($n in $names) {
            $ep = ([string]$n) -replace '\\', '/'
            if (-not $ep) { continue }
            $trimmed = $ep.TrimEnd('/')
            [pscustomobject]@{
                path             = $ep
                name             = if ($trimmed) { [IO.Path]::GetFileName($trimmed) } else { '' }
                isDir            = $ep.EndsWith('/')
                uncompressedSize = [int64]0
                compressedSize   = [int64]0
                crc32            = ''
            }
        })
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem -ErrorAction SilentlyContinue
    $zip = [System.IO.Compression.ZipFile]::OpenRead($full)
    try {
        $list = New-Object System.Collections.Generic.List[object]
        foreach ($e in $zip.Entries) {
            $ep = ([string]$e.FullName) -replace '\\', '/'
            $isDir = $ep.EndsWith('/')
            $trimmed = $ep.TrimEnd('/')
            $leaf = if ($trimmed) { [IO.Path]::GetFileName($trimmed) } else { '' }
            [void]$list.Add([pscustomobject]@{
                path             = $ep
                name             = $leaf
                isDir            = $isDir
                uncompressedSize = [int64]$e.Length
                compressedSize   = [int64]$e.CompressedLength
                crc32            = ''
            })
        }
        return @($list.ToArray())
    } finally {
        $zip.Dispose()
    }
}

function Get-FileDoArchiveEntries {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path
    )
    # A JSON field that is not there reads as $null here, also under a caller's strict mode.
    Set-StrictMode -Off
    $statsTimer = if ($env:FILEDO_CLI_STATS_LOG -like '?*') { Start-FileDoStatsTimer }
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    $full = ConvertTo-FileDoFullPath $Path
    try {
        $cli = Get-FileDoCli
        if ($cli.Known -contains 'archive list') {
            $statsMode = 'filedo'
            $json, $ok, $statsExit, $null, $friction = Invoke-FileDoRun $cli 'archive list' @('archive', 'list', $full) 0
            $data = $json.data
            if (-not $ok -or -not $data) {
                throw "filedo archive list failed for '$Path' (exit $statsExit): $($friction.Text)"
            }
            $list = @(foreach ($e in $data.entries) {
                if (-not $e) { continue }
                $ep = ([string]$e.path).Replace('\', '/')
                $trimmed = $ep.TrimEnd('/')
                $leaf = if ($trimmed -like '?*') { [IO.Path]::GetFileName($trimmed) } else { '' }
                [pscustomobject]@{
                    path             = $ep
                    name             = $leaf
                    # zip entries carry dir/uncompressedSize, tar.gz entries type/size.
                    isDir            = [bool]$e.dir -or $e.type -eq 'dir'
                    uncompressedSize = [int64]$(if ($null -ne $e.uncompressedSize) { $e.uncompressedSize } else { $e.size })
                    compressedSize   = [int64]$e.compressedSize
                    crc32            = [string]$e.crc32
                }
            })
            $statsCount = $list.Count
            $statsOk = $true
            return $list
        }

        if ($null -ne $statsTimer) { $statsReason = Get-FileDoFallbackReason -Operation 'archive list' }
        $list = @(Get-FileDoArchiveEntriesNative $full)
        $statsCount = $list.Count
        $statsOk = $true
        return $list
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'archive list' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target $full }
    }
}

function Expand-FileDoArchiveEntry {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ArchivePath,
        [Parameter(Mandatory)][string]$EntryPath,
        [Parameter(Mandatory)][string]$Destination,
        [switch]$Replace
    )
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $arcFull = ConvertTo-FileDoFullPath $ArchivePath
    $dstFull = ConvertTo-FileDoFullPath $Destination
    try {
        $dstParent = Split-Path -Parent $dstFull
        if ($dstParent -and -not (Test-Path -LiteralPath $dstParent -PathType Container)) {
            [void][IO.Directory]::CreateDirectory($dstParent)
        }

        if (Test-FileDoCliOperation 'archive extract') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('archive')
            [void]$argsList.Add('extract')
            [void]$argsList.Add($arcFull)
            [void]$argsList.Add('--entry')
            [void]$argsList.Add($EntryPath)
            [void]$argsList.Add('--out')
            [void]$argsList.Add($dstFull)
            if ($Replace) { [void]$argsList.Add('--replace') }
            if (Test-FileDoCliOption -Name 'archive extract' -Option '--permanent') {
                [void]$argsList.Add('--permanent')
            }
            if (Test-FileDoCliOption -Name 'archive extract' -Option '--no-undo') {
                [void]$argsList.Add('--no-undo')
            }
            $res = Invoke-FileDoJson -Operation 'archive extract' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok) {
                throw "filedo archive extract failed for '$ArchivePath!$EntryPath' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $statsOk = $true
            return
        }

        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'archive extract' } else { '' }
        Add-Type -AssemblyName System.IO.Compression.FileSystem -ErrorAction SilentlyContinue
        $normTarget = ($EntryPath -replace '\\', '/').TrimStart('/')
        $zip = [System.IO.Compression.ZipFile]::OpenRead($arcFull)
        try {
            $match = $null
            foreach ($e in $zip.Entries) {
                $ep = ($e.FullName -replace '\\', '/').TrimStart('/')
                if ($ep -eq $normTarget) {
                    $match = $e
                    break
                }
            }
            if ($null -eq $match) {
                throw "Archive entry '$EntryPath' not found in '$ArchivePath'."
            }
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($match, $dstFull, [bool]$Replace)
            $statsOk = $true
        } finally {
            $zip.Dispose()
        }
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'archive-extract-entry' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target "$arcFull!$EntryPath" }
    }
}

function Get-FileDoDirectoriesNative([string]$full, [int]$Depth, [string]$Name) {
    $basePrefix = $full.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    $dirs = if ($Depth -eq 1) {
        if (-not [string]::IsNullOrWhiteSpace($Name)) {
            @(Get-ChildItem -LiteralPath $full -Directory -Filter $Name -Force -ErrorAction SilentlyContinue)
        } else {
            @(Get-ChildItem -LiteralPath $full -Directory -Force -ErrorAction SilentlyContinue)
        }
    } else {
        $allDirs = New-Object System.Collections.Generic.List[System.IO.DirectoryInfo]
        $queue = New-Object 'System.Collections.Generic.Queue[object]'
        $queue.Enqueue(@{ Dir = $full; Level = 0 })
        while ($queue.Count -gt 0) {
            $item = $queue.Dequeue()
            $lvl = [int]$item.Level
            if ($Depth -gt 0 -and $lvl -ge $Depth) { continue }
            foreach ($d in @(Get-ChildItem -LiteralPath $item.Dir -Directory -Force -ErrorAction SilentlyContinue)) {
                [void]$allDirs.Add($d)
                $queue.Enqueue(@{ Dir = $d.FullName; Level = $lvl + 1 })
            }
        }
        if (-not [string]::IsNullOrWhiteSpace($Name)) {
            @($allDirs | Where-Object { $_.Name -like $Name })
        } else {
            @($allDirs.ToArray())
        }
    }

    $out = New-Object System.Collections.Generic.List[object]
    foreach ($d in $dirs) {
        $rel = if ($d.FullName.StartsWith($basePrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
            $d.FullName.Substring($basePrefix.Length) -replace '\\', '/'
        } else {
            $d.Name
        }
        [void]$out.Add([pscustomobject]@{
            path     = $rel
            name     = $d.Name
            fullPath = $d.FullName
        })
    }
    return $out.ToArray()
}

function Get-FileDoDirectories {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [int]$Depth = 1,
        [string]$Name = ''
    )
    # A JSON field that is not there reads as $null here, also under a caller's strict mode.
    Set-StrictMode -Off
    $statsTimer = if ($env:FILEDO_CLI_STATS_LOG -like '?*') { Start-FileDoStatsTimer }
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    $full = ConvertTo-FileDoFullPath $Path
    try {
        $cli = Get-FileDoCli
        if ($cli.Known -contains 'list|--type') {
            $statsMode = 'filedo'
        } elseif ($null -ne $statsTimer) {
            $statsReason = Get-FileDoFallbackReason -Operation 'list' -Option '--type'
        }
        if (-not [IO.Directory]::Exists($full)) {
            $statsOk = $true
            return @()
        }

        if ($statsMode -like 'filedo') {
            $argsList = @('list', $full, '--type', 'dir')
            if ($Depth -gt 0) { $argsList += '--depth', "$Depth" }
            if ($Name -and $Name.Trim()) { $argsList += '--name', $Name }
            $json, $ok, $statsExit, $null, $friction = Invoke-FileDoRun $cli 'list' $argsList 0
            if (-not $ok) {
                throw "filedo list --type dir failed for '$Path' (exit $statsExit): $($friction.Text)"
            }
            $list = @(foreach ($e in $json.data.entries) {
                if (-not $e -or -not $e.path) { continue }
                $rel = ([string]$e.path).Replace('\', '/')
                [pscustomobject]@{
                    path     = $rel
                    name     = [string]$e.name
                    fullPath = [IO.Path]::GetFullPath("$full\$rel")
                }
            })
            $statsCount = $list.Count
            $statsOk = $true
            return $list
        }

        $list = @(Get-FileDoDirectoriesNative $full $Depth $Name)
        $statsCount = $list.Count
        $statsOk = $true
        return $list
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'list-dirs' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target $full }
    }
}

# --- FileDO 1.2 helpers (FMSWIN-1184 / FMSWIN-1221) --------------------------

function Test-FileDoExcludedPath([string]$RelPath, [string]$FileName, [string[]]$ExcludeDir, [string[]]$ExcludeFile) {
    if ($ExcludeDir.Count -gt 0) {
        $slash = $RelPath.Replace('\', '/')
        $last = $slash.LastIndexOf('/')
        if ($last -gt 0) {
            foreach ($seg in $slash.Substring(0, $last).Split('/')) {
                foreach ($pat in $ExcludeDir) {
                    if ($seg -like $pat) { return $true }
                }
            }
        }
    }
    if ($ExcludeFile.Count -gt 0) {
        foreach ($pat in $ExcludeFile) {
            if ($FileName -like $pat) { return $true }
        }
    }
    return $false
}

function Format-FileDoIsoTime($Value) {
    if ($Value -is [DateTime] -or $Value -is [DateTimeOffset]) { return '{0:o}' -f $Value }
    if ($Value -is [string] -and $Value -like '????-??-??T??:??:??.???????[Z+-]*' -and ($Value.Length -eq 28 -or $Value.Length -eq 33)) { return $Value }
    $dto = [DateTimeOffset]::MinValue
    if ($Value -is [string] -and $Value -like '?*' -and [DateTimeOffset]::TryParse($Value, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind, [ref]$dto)) {
        return '{0:o}' -f $dto
    }
    return [string]$Value
}

function Get-FileDoFilesNative([string]$full, [string]$Name, [int]$Depth, [string]$Sort, [bool]$Descending, [int]$Limit, [bool]$ExcludeHidden, [string[]]$ExcludeDir = @(), [string[]]$ExcludeFile = @()) {
    $basePrefix = $full.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    $exclDirs = if ($ExcludeDir.Count -gt 0) { @($ExcludeDir -like '?*') } else { @() }
    $exclFiles = if ($ExcludeFile.Count -gt 0) { @($ExcludeFile -like '?*') } else { @() }
    $rawFiles = New-Object System.Collections.Generic.List[System.IO.FileInfo]
    if ($Depth -eq 1) {
        foreach ($f in @(Get-ChildItem -LiteralPath $full -File -Force -ErrorAction SilentlyContinue)) {
            [void]$rawFiles.Add($f)
        }
    } elseif ($Depth -gt 1 -or $exclDirs.Count -gt 0) {
        $queue = New-Object 'System.Collections.Generic.Queue[object]'
        $queue.Enqueue(@{ Dir = $full; Level = 1 })
        while ($queue.Count -gt 0) {
            $item = $queue.Dequeue()
            $lvl = [int]$item.Level
            foreach ($f in @(Get-ChildItem -LiteralPath $item.Dir -File -Force -ErrorAction SilentlyContinue)) {
                [void]$rawFiles.Add($f)
            }
            if ($Depth -le 0 -or $lvl -lt $Depth) {
                foreach ($d in @(Get-ChildItem -LiteralPath $item.Dir -Directory -Force -ErrorAction SilentlyContinue)) {
                    $skipDir = $false
                    foreach ($pat in $exclDirs) {
                        if ($d.Name -like $pat) { $skipDir = $true; break }
                    }
                    if (-not $skipDir) {
                        $queue.Enqueue(@{ Dir = $d.FullName; Level = $lvl + 1 })
                    }
                }
            }
        }
    } else {
        foreach ($f in @(Get-ChildItem -LiteralPath $full -Recurse -File -Force -ErrorAction SilentlyContinue)) {
            [void]$rawFiles.Add($f)
        }
    }

    $items = New-Object System.Collections.Generic.List[object]
    foreach ($f in $rawFiles) {
        if ($ExcludeHidden -and (($f.Attributes -band [IO.FileAttributes]::Hidden) -ne 0)) { continue }
        if (-not [string]::IsNullOrWhiteSpace($Name) -and -not ($f.Name -like $Name)) { continue }
        if ($exclFiles.Count -gt 0) {
            $skipFile = $false
            foreach ($pat in $exclFiles) {
                if ($f.Name -like $pat) { $skipFile = $true; break }
            }
            if ($skipFile) { continue }
        }
        $rel = if ($f.FullName.StartsWith($basePrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
            $f.FullName.Substring($basePrefix.Length) -replace '\\', '/'
        } else {
            $f.Name
        }
        $secUtc = [int64][Math]::Floor(($f.LastWriteTimeUtc - [DateTime]::SpecifyKind([DateTime]'1970-01-01', [DateTimeKind]::Utc)).TotalSeconds)
        [void]$items.Add([pscustomobject]@{
            path      = $rel
            name      = $f.Name
            fullPath  = $f.FullName
            sizeBytes = [int64]$f.Length
            modTime   = $f.LastWriteTime.ToString('o')
            _mtimeSec = $secUtc
        })
    }

    $effectiveSort = if ($Sort) { $Sort } else { 'name' }
    $sorted = switch ($effectiveSort) {
        'size' {
            if ($Descending) {
                @($items | Sort-Object @{ Expression = { $_.sizeBytes }; Descending = $true }, @{ Expression = { $_.path.ToLowerInvariant() }; Descending = $false })
            } else {
                @($items | Sort-Object @{ Expression = { $_.sizeBytes }; Descending = $false }, @{ Expression = { $_.path.ToLowerInvariant() }; Descending = $false })
            }
        }
        'mtime' {
            if ($Descending) {
                @($items | Sort-Object @{ Expression = { $_._mtimeSec }; Descending = $true }, @{ Expression = { $_.path.ToLowerInvariant() }; Descending = $false })
            } else {
                @($items | Sort-Object @{ Expression = { $_._mtimeSec }; Descending = $false }, @{ Expression = { $_.path.ToLowerInvariant() }; Descending = $false })
            }
        }
        default {
            @($items | Sort-Object @{ Expression = { $_.path.ToLowerInvariant() }; Descending = [bool]$Descending })
        }
    }

    if ($Limit -gt 0 -and $sorted.Count -gt $Limit) {
        $sorted = @($sorted | Select-Object -First $Limit)
    }
    $out = New-Object System.Collections.Generic.List[object]
    foreach ($r in $sorted) {
        [void]$out.Add([pscustomobject]@{
            path      = $r.path
            name      = $r.name
            fullPath  = $r.fullPath
            sizeBytes = $r.sizeBytes
            modTime   = $r.modTime
        })
    }
    return $out.ToArray()
}

function Get-FileDoFiles {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [string]$Name = '',
        [int]$Depth = 0,
        [ValidateSet('', 'name', 'size', 'mtime')][string]$Sort = '',
        [switch]$Descending,
        [int]$Limit = 0,
        [switch]$FullWalk,
        [switch]$ExcludeHidden,
        [string[]]$ExcludeDir,
        [string[]]$ExcludeFile
    )
    # A JSON field that is not there reads as $null here, also under a caller's strict mode.
    Set-StrictMode -Off
    $statsTimer = if ($env:FILEDO_CLI_STATS_LOG -like '?*') { Start-FileDoStatsTimer }
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    $full = ConvertTo-FileDoFullPath $Path
    try {
        $cli = Get-FileDoCli
        if ($cli.Known -contains 'list|--type') {
            $statsMode = 'filedo'
        } elseif ($null -ne $statsTimer) {
            $statsReason = Get-FileDoFallbackReason -Operation 'list' -Option '--type'
        }
        if (-not [IO.Directory]::Exists($full)) {
            $statsOk = $true
            return @()
        }

        if ($statsMode -like 'filedo') {
            if ($ExcludeHidden -or $ExcludeDir -is [array] -or $ExcludeFile -is [array]) {
                $list = @(Invoke-FileDoListFilesFiltered $cli $full $Name $Depth $Sort $Descending $Limit $FullWalk $ExcludeHidden $ExcludeDir $ExcludeFile)
                $statsCount = $list.Count
                $statsOk = $true
                return $list
            }
            $argsList = @('list', $full, '--type', 'file')
            if ($Name -and $Name.Trim()) { $argsList += '--name', $Name }
            if ($Depth -gt 0) { $argsList += '--depth', "$Depth" }
            if ($Sort) { $argsList += '--sort', $Sort }
            if ($Descending) { $argsList += '--desc' } elseif ($Sort) { $argsList += '--asc' }
            if ($Limit -gt 0) { $argsList += '--limit', "$Limit" }
            if ($FullWalk -and $cli.Known -contains 'list|--full-walk') { $argsList += '--full-walk' }

            $json, $ok, $statsExit, $null, $friction = Invoke-FileDoRun $cli 'list' $argsList 0
            $data = $json.data
            if (-not $ok -or -not $data) {
                throw "filedo list --type file failed for '$Path' (exit $statsExit): $($friction.Text)"
            }
            $rawItems = if ($null -ne $data.files) { $data.files } else { $data.entries }
            $list = @(foreach ($e in $rawItems) {
                if (-not $e -or -not $e.path) { continue }
                $rel = ([string]$e.path).Replace('\', '/')
                $abs = [IO.Path]::GetFullPath("$full\$rel")
                [pscustomobject]@{
                    path      = $rel
                    name      = [IO.Path]::GetFileName($rel)
                    fullPath  = $abs
                    sizeBytes = [int64]$e.sizeBytes
                    modTime   = Format-FileDoIsoTime $e.modTime
                }
            })
            $statsCount = $list.Count
            $statsOk = $true
            return $list
        }

        $edArr = if ($ExcludeDir -is [array]) { $ExcludeDir } else { @() }
        $efArr = if ($ExcludeFile -is [array]) { $ExcludeFile } else { @() }
        $list = @(Get-FileDoFilesNative $full $Name $Depth $Sort $Descending $Limit $ExcludeHidden $edArr $efArr)
        $statsCount = $list.Count
        $statsOk = $true
        return $list
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'list-files' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target $full }
    }
}

function Invoke-FileDoListFilesFiltered($cli, [string]$full, [string]$Name, [int]$Depth, [string]$Sort, [bool]$Descending, [int]$Limit, [bool]$FullWalk, [bool]$ExcludeHidden, [string[]]$ExcludeDir, [string[]]$ExcludeFile) {
    # Separated from Get-FileDoFiles to preserve the FMSWIN-1194 cold first-call budget on the common fast route.
    $exclDirs = if ($ExcludeDir -is [array] -and $ExcludeDir.Count -gt 0) { @($ExcludeDir -like '?*') } else { @() }
    $exclFiles = if ($ExcludeFile -is [array] -and $ExcludeFile.Count -gt 0) { @($ExcludeFile -like '?*') } else { @() }
    $nativeHid = $ExcludeHidden -and ($cli.Known -contains 'list|--exclude-hidden')
    $needClientHid = $ExcludeHidden -and -not $nativeHid
    $needClientDir = ($exclDirs.Count -gt 0) -and ($cli.Known -notcontains 'list|--exclude-dir')
    $needClientFile = ($exclFiles.Count -gt 0) -and ($cli.Known -notcontains 'list|--exclude-file')
    $needClientFilter = $needClientHid -or $needClientDir -or $needClientFile

    $argsList = @('list', $full, '--type', 'file')
    if ($Name -and $Name.Trim()) { $argsList += '--name', $Name }
    if ($Depth -gt 0) { $argsList += '--depth', "$Depth" }
    if ($Sort) { $argsList += '--sort', $Sort }
    if ($Descending) { $argsList += '--desc' } elseif ($Sort) { $argsList += '--asc' }
    if ($nativeHid) { $argsList += '--exclude-hidden' }
    if ($exclDirs.Count -gt 0 -and -not $needClientDir) {
        foreach ($ed in $exclDirs) { $argsList += '--exclude-dir', $ed }
    }
    if ($exclFiles.Count -gt 0 -and -not $needClientFile) {
        foreach ($ef in $exclFiles) { $argsList += '--exclude-file', $ef }
    }
    if ($Limit -gt 0 -and -not $needClientFilter) { $argsList += '--limit', "$Limit" }
    if ($FullWalk -and $cli.Known -contains 'list|--full-walk') { $argsList += '--full-walk' }

    $json, $ok, $code, $null, $friction = Invoke-FileDoRun $cli 'list' $argsList 0
    $data = $json.data
    if (-not $ok -or -not $data) {
        throw "filedo list --type file failed for '$full' (exit $code): $($friction.Text)"
    }
    $rawItems = if ($null -ne $data.files) { $data.files } else { $data.entries }
    $kept = 0
    $clientDirs = if ($needClientDir) { $exclDirs } else { @() }
    $clientFiles = if ($needClientFile) { $exclFiles } else { @() }
    return @(foreach ($e in $rawItems) {
        if (-not $e -or -not $e.path) { continue }
        $rel = ([string]$e.path).Replace('\', '/')
        $abs = [IO.Path]::GetFullPath("$full\$rel")
        $leaf = [IO.Path]::GetFileName($rel)
        if ($needClientHid) {
            try {
                if (([IO.File]::GetAttributes($abs) -band [IO.FileAttributes]::Hidden) -ne 0) { continue }
            } catch { continue }
        }
        if (($needClientDir -or $needClientFile) -and (Test-FileDoExcludedPath $rel $leaf $clientDirs $clientFiles)) { continue }
        [pscustomobject]@{
            path      = $rel
            name      = $leaf
            fullPath  = $abs
            sizeBytes = [int64]$e.sizeBytes
            modTime   = Format-FileDoIsoTime $e.modTime
        }
        $kept++
        if ($needClientFilter -and $Limit -gt 0 -and $kept -ge $Limit) { break }
    })
}

function Get-FileDoSizes {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [int]$Depth = 0,
        [int]$Limit = 0,
        [switch]$FullWalk
    )
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    $full = ConvertTo-FileDoFullPath $Path
    try {
        if (Test-FileDoCliOperation 'sizes') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('sizes')
            [void]$argsList.Add($full)
            if ($Depth -gt 0) {
                [void]$argsList.Add('--depth')
                [void]$argsList.Add([string]$Depth)
            }
            if ($Limit -gt 0) {
                [void]$argsList.Add('--limit')
                [void]$argsList.Add([string]$Limit)
            }
            if ($FullWalk -and (Test-FileDoCliOption -Name 'sizes' -Option '--full-walk')) {
                [void]$argsList.Add('--full-walk')
            }
            $res = Invoke-FileDoJson -Operation 'sizes' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo sizes failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $d = $res.Json.data
            $n = if ($res.Json.PSObject.Properties['numbers']) { $res.Json.numbers } else { $null }
            $folders = New-Object System.Collections.Generic.List[object]
            foreach ($f in @($d.folders)) {
                if (-not $f) { continue }
                [void]$folders.Add([pscustomobject]@{
                    path        = (([string]$f.path) -replace '\\', '/')
                    depth       = [int]$f.depth
                    sizeBytes   = [int64]$f.sizeBytes
                    fileCount   = [int64]$f.fileCount
                    folderCount = [int64]$f.folderCount
                })
            }
            $statsCount = $folders.Count
            $statsOk = $true
            return [pscustomobject]@{
                root           = if ($d.PSObject.Properties['root'] -and $d.root) { [string]$d.root } else { $full }
                totalBytes     = if ($n -and $n.PSObject.Properties['totalBytes']) { [int64]$n.totalBytes } else { [int64]0 }
                totalFiles     = if ($n -and $n.PSObject.Properties['totalFiles']) { [int64]$n.totalFiles } else { [int64]0 }
                totalFolders   = if ($n -and $n.PSObject.Properties['totalFolders']) { [int64]$n.totalFolders } else { [int64]0 }
                rootFilesBytes = if ($d.PSObject.Properties['rootFiles'] -and $d.rootFiles) { [int64]$d.rootFiles.sizeBytes } else { [int64]0 }
                rootFilesCount = if ($d.PSObject.Properties['rootFiles'] -and $d.rootFiles) { [int64]$d.rootFiles.fileCount } else { [int64]0 }
                folders        = @($folders.ToArray())
                truncated      = if ($d.PSObject.Properties['truncated']) { [bool]$d.truncated } else { $false }
                incomplete     = if ($d.PSObject.Properties['incomplete']) { [bool]$d.incomplete } else { $false }
                answeredBy     = if ($d.PSObject.Properties['answeredBy'] -and $d.answeredBy) { [string]$d.answeredBy } else { 'filedo' }
            }
        }

        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'sizes' } else { '' }
        if (-not (Test-Path -LiteralPath $full -PathType Container)) {
            throw "Directory not found: $Path"
        }
        $effectiveDepth = if ($Depth -gt 0) { $Depth } else { 1 }
        $basePrefix = $full.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
        $rootFilesBytes = [int64]0
        $rootFilesCount = [int64]0
        $totalBytes = [int64]0
        $totalFiles = [int64]0
        $totalFolders = [int64]0
        $agg = @{}

        $stack = New-Object 'System.Collections.Generic.Stack[object]'
        $stack.Push(@{ Dir = $full; Level = 0 })
        while ($stack.Count -gt 0) {
            $cur = $stack.Pop()
            $curDir = [string]$cur.Dir
            $curLvl = [int]$cur.Level
            $files = @(Get-ChildItem -LiteralPath $curDir -File -Force -ErrorAction SilentlyContinue)
            $fileBytes = [int64]0
            foreach ($f in $files) { $fileBytes += [int64]$f.Length }
            $totalBytes += $fileBytes
            $totalFiles += [int64]$files.Count
            if ($curLvl -eq 0) {
                $rootFilesBytes = $fileBytes
                $rootFilesCount = [int64]$files.Count
            } else {
                $relCur = $curDir.Substring($basePrefix.Length) -replace '\\', '/'
                $parts = $relCur -split '/'
                $maxAnc = [Math]::Min($parts.Length, $effectiveDepth)
                for ($i = 1; $i -le $maxAnc; $i++) {
                    $anc = ($parts[0..($i - 1)]) -join '/'
                    if (-not $agg.ContainsKey($anc)) {
                        $agg[$anc] = @{ depth = $i; sizeBytes = [int64]0; fileCount = [int64]0; folderCount = [int64]0 }
                    }
                    $agg[$anc].sizeBytes += $fileBytes
                    $agg[$anc].fileCount += [int64]$files.Count
                    if ($i -lt $parts.Length) {
                        $agg[$anc].folderCount += 1L
                    }
                }
            }
            $subDirs = @(Get-ChildItem -LiteralPath $curDir -Directory -Force -ErrorAction SilentlyContinue)
            $totalFolders += [int64]$subDirs.Count
            foreach ($sd in $subDirs) {
                $sdRel = $sd.FullName.Substring($basePrefix.Length) -replace '\\', '/'
                $sdParts = $sdRel -split '/'
                if ($sdParts.Length -le $effectiveDepth -and -not $agg.ContainsKey($sdRel)) {
                    $agg[$sdRel] = @{ depth = $sdParts.Length; sizeBytes = [int64]0; fileCount = [int64]0; folderCount = [int64]0 }
                }
                $stack.Push(@{ Dir = $sd.FullName; Level = $curLvl + 1 })
            }
        }

        $folderList = New-Object System.Collections.Generic.List[object]
        foreach ($k in $agg.Keys) {
            $v = $agg[$k]
            [void]$folderList.Add([pscustomobject]@{
                path        = $k
                depth       = [int]$v.depth
                sizeBytes   = [int64]$v.sizeBytes
                fileCount   = [int64]$v.fileCount
                folderCount = [int64]$v.folderCount
            })
        }
        $sortedFolders = @($folderList | Sort-Object @{ Expression = { $_.sizeBytes }; Descending = $true }, @{ Expression = { $_.path.ToLowerInvariant() }; Descending = $false })
        $truncated = $false
        if ($Limit -gt 0 -and $sortedFolders.Count -gt $Limit) {
            $sortedFolders = @($sortedFolders | Select-Object -First $Limit)
            $truncated = $true
        }
        $statsCount = $sortedFolders.Count
        $statsOk = $true
        return [pscustomobject]@{
            root           = $full
            totalBytes     = $totalBytes
            totalFiles     = $totalFiles
            totalFolders   = $totalFolders
            rootFilesBytes = $rootFilesBytes
            rootFilesCount = $rootFilesCount
            folders        = @($sortedFolders)
            truncated      = $truncated
            incomplete     = $false
            answeredBy     = 'fallback'
        }
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'sizes' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target $full }
    }
}

function Get-FileDoInfoNative([string]$full, [string]$Hash) {
    # The caller has checked that the path exists and that a hash is asked for a file only.
    if (Test-Path -LiteralPath $full -PathType Leaf) {
        $fi = New-Object System.IO.FileInfo($full)
        $attr = $fi.Attributes
        $checksum = $null
        if (-not [string]::IsNullOrWhiteSpace($Hash)) {
            $algo = $Hash.ToLowerInvariant()
            $hex = (Get-FileHash -LiteralPath $full -Algorithm $algo.ToUpperInvariant()).Hash.ToLowerInvariant()
            $checksum = [pscustomobject]@{
                algorithm = $algo
                value     = $hex
                sizeBytes = [int64]$fi.Length
            }
        }
        return [pscustomobject]@{
            path         = $fi.FullName
            type         = 'file'
            sizeBytes    = [int64]$fi.Length
            extension    = $fi.Extension
            creationTime = $fi.CreationTime.ToString('o')
            modTime      = $fi.LastWriteTime.ToString('o')
            isReadOnly   = (($attr -band [IO.FileAttributes]::ReadOnly) -ne 0)
            isHidden     = (($attr -band [IO.FileAttributes]::Hidden) -ne 0)
            isSystem     = (($attr -band [IO.FileAttributes]::System) -ne 0)
            isArchive    = (($attr -band [IO.FileAttributes]::Archive) -ne 0)
            isCompressed = (($attr -band [IO.FileAttributes]::Compressed) -ne 0)
            isEncrypted  = (($attr -band [IO.FileAttributes]::Encrypted) -ne 0)
            checksum     = $checksum
        }
    }
    if (Test-Path -LiteralPath $full -PathType Container) {
        $di = New-Object System.IO.DirectoryInfo($full)
        $files = @(Get-ChildItem -LiteralPath $full -Recurse -File -Force -ErrorAction SilentlyContinue)
        $dirs = @(Get-ChildItem -LiteralPath $full -Recurse -Directory -Force -ErrorAction SilentlyContinue)
        $totalSize = [int64]0
        foreach ($f in $files) { $totalSize += [int64]$f.Length }
        $rootPath = [IO.Path]::GetPathRoot($full)
        $volName = ''; $fs = ''; $totB = [int64]0; $freeB = [int64]0; $availB = [int64]0; $pct = 0.0
        try {
            if ($rootPath) {
                $drive = New-Object System.IO.DriveInfo($rootPath)
                if ($drive.IsReady) {
                    $volName = $drive.VolumeLabel
                    $fs = $drive.DriveFormat
                    $totB = [int64]$drive.TotalSize
                    $freeB = [int64]$drive.TotalFreeSpace
                    $availB = [int64]$drive.AvailableFreeSpace
                    if ($totB -gt 0) { $pct = (($totB - $freeB) / [double]$totB) * 100.0 }
                }
            }
        } catch { }
        return [pscustomobject]@{
            path           = $di.FullName
            type           = 'folder'
            sizeBytes      = $totalSize
            fileCount      = [int64]$files.Count
            folderCount    = [int64]$dirs.Count
            creationTime   = $di.CreationTime.ToString('o')
            modTime        = $di.LastWriteTime.ToString('o')
            volumeName     = $volName
            fileSystem     = $fs
            totalBytes     = $totB
            freeBytes      = $freeB
            availableBytes = $availB
            usagePercent   = $pct
        }
    }
}

function Get-FileDoInfo {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [string]$Hash = ''
    )
    # A JSON field that is not there reads as $null here, also under a caller's strict mode.
    Set-StrictMode -Off
    $statsTimer = if ($env:FILEDO_CLI_STATS_LOG -like '?*') { Start-FileDoStatsTimer }
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $full = ConvertTo-FileDoFullPath $Path
    try {
        $cli = Get-FileDoCli
        if ($cli.Known -contains 'info') {
            $statsMode = 'filedo'
            $argsList = @($full, 'info')
            if ($Hash -and $Hash.Trim()) { $argsList += "--hash=$($Hash.ToLowerInvariant())" }
            $json, $ok, $statsExit, $null, $friction = Invoke-FileDoRun $cli 'info' $argsList 0
            $d = $json.data
            if (-not $ok -or -not $d) {
                throw "filedo info failed for '$Path' (exit $statsExit): $($friction.Text)"
            }
            $statsOk = $true
            if ($d.type -like 'folder') {
                return [pscustomobject]@{
                    path           = [string]$d.path
                    type           = 'folder'
                    sizeBytes      = [int64]$d.sizeBytes
                    fileCount      = [int64]$d.fileCount
                    folderCount    = [int64]$d.folderCount
                    creationTime   = Format-FileDoIsoTime $d.creationTime
                    modTime        = Format-FileDoIsoTime $d.modTime
                    volumeName     = [string]$d.volumeName
                    fileSystem     = [string]$d.fileSystem
                    totalBytes     = [int64]$d.totalBytes
                    freeBytes      = [int64]$d.freeBytes
                    availableBytes = [int64]$d.availableBytes
                    usagePercent   = [double]$d.usagePercent
                }
            }
            $checksum = $null
            if ($d.checksum) {
                $checksum = [pscustomobject]@{
                    algorithm = ([string]$d.checksum.algorithm).ToLowerInvariant()
                    value     = ([string]$d.checksum.value).ToLowerInvariant()
                    sizeBytes = [int64]$d.checksum.sizeBytes
                }
            }
            return [pscustomobject]@{
                path         = [string]$d.path
                type         = 'file'
                sizeBytes    = [int64]$d.sizeBytes
                extension    = [string]$d.extension
                creationTime = Format-FileDoIsoTime $d.creationTime
                modTime      = Format-FileDoIsoTime $d.modTime
                isReadOnly   = [bool]$d.isReadOnly
                isHidden     = [bool]$d.isHidden
                isSystem     = [bool]$d.isSystem
                isArchive    = [bool]$d.isArchive
                isCompressed = [bool]$d.isCompressed
                isEncrypted  = [bool]$d.isEncrypted
                checksum     = $checksum
            }
        }

        if ($null -ne $statsTimer) { $statsReason = Get-FileDoFallbackReason -Operation 'info' }
        if (-not (Test-Path -LiteralPath $full)) {
            $statsExit = 11
            throw "Path not found: $Path"
        }
        if ($Hash -and $Hash.Trim() -and (Test-Path -LiteralPath $full -PathType Container)) {
            $statsExit = 10
            throw '--hash and --text are only supported for file info'
        }
        $native = Get-FileDoInfoNative $full $Hash
        $statsOk = $true
        return $native
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'info' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $full }
    }
}

function New-FileDoDirectoryNative([string[]]$FullPaths) {
    $createdList = New-Object System.Collections.Generic.List[string]
    $existingList = New-Object System.Collections.Generic.List[string]
    foreach ($fp in $FullPaths) {
        if ([IO.File]::Exists($fp)) {
            throw "Cannot create directory because a file already exists at '$fp'."
        }
        if ([IO.Directory]::Exists($fp)) {
            [void]$existingList.Add($fp)
            continue
        }
        $missing = New-Object System.Collections.Generic.Stack[string]
        $cur = $fp
        while ($cur -and -not [IO.Directory]::Exists($cur)) {
            $missing.Push($cur)
            $parent = [IO.Path]::GetDirectoryName($cur)
            if ($parent -eq $cur) { break }
            $cur = $parent
        }
        [void][IO.Directory]::CreateDirectory($fp)
        while ($missing.Count -gt 0) {
            [void]$createdList.Add($missing.Pop())
        }
    }
    return [pscustomobject]@{
        created         = @($createdList.ToArray())
        existing        = @($existingList.ToArray())
        createdFolders  = $createdList.Count
        existingFolders = $existingList.Count
        targets         = $FullPaths
    }
}

function Invoke-FileDoMkdir($Path) {
    # The work of New-FileDoDirectory, which has strict mode off: a JSON field that is not there reads as $null.
    $full = @(foreach ($p in $Path) { if ($p -like '?:\*') { [IO.Path]::GetFullPath($p) } else { ConvertTo-FileDoFullPath $p } })
    $cli = Get-FileDoCli
    if ($cli.Known -notcontains 'mkdir') { return New-FileDoDirectoryNative $full }

    $argv = @('mkdir'; $full; if ($cli.Known -contains 'mkdir|--no-undo') { '--no-undo' })
    $json, $ok, $code, $null, $friction = Invoke-FileDoRun $cli 'mkdir' $argv 0
    $data = $json.data
    if (-not $ok -or $data -isnot [object]) { throw "filedo mkdir failed for '$($full -join ',')' (exit $code): $($friction.Text)" }
    $created = @(foreach ($x in $data.created) { [string]$x })
    $existing = @(foreach ($x in $data.existing) { [string]$x })
    $numbers = $json.numbers
    $createdCount = $numbers.createdFolders
    $existingCount = $numbers.existingFolders
    if ($createdCount -isnot [object]) { $createdCount = $created.Count }
    if ($existingCount -isnot [object]) { $existingCount = $existing.Count }
    return [pscustomobject]@{
        created         = $created
        existing        = $existing
        createdFolders  = $createdCount -as [int]
        existingFolders = $existingCount -as [int]
        targets         = $full
    }
}

function New-FileDoDirectoryTimed($Path) {
    # New-FileDoDirectory with telemetry on: one row per call, also for a call that throws.
    $timer = Start-FileDoStatsTimer
    $full = @(foreach ($p in $Path) { ConvertTo-FileDoFullPath $p })
    $viaFileDo = Test-FileDoCliOperation 'mkdir'
    $mode = if ($viaFileDo) { 'filedo' } else { 'fallback' }
    $reason = if ($viaFileDo) { '' } else { Get-FileDoFallbackReason -Operation 'mkdir' }
    $made = $null
    try {
        $made = Invoke-FileDoMkdir $full
        return $made
    } finally {
        $exit = if ($made) { 0 } elseif ($viaFileDo -and $LASTEXITCODE) { $LASTEXITCODE } else { 1 }
        Write-FileDoStatsRecord -Timer $timer -Operation 'mkdir' -Mode $mode -FallbackReason $reason -ExitCode $exit -Ok ($null -ne $made) -ItemCount ([int]$made.createdFolders + [int]$made.existingFolders) -Target ($full -join ',')
    }
}

function New-FileDoDirectory {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string[]]$Path
    )
    Set-StrictMode -Off
    if ($env:FILEDO_CLI_STATS_LOG -like '?*') { return New-FileDoDirectoryTimed $Path }
    return Invoke-FileDoMkdir $Path
}

function Expand-FileDoArchive {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ArchivePath,
        [Parameter(Mandatory)][string]$Destination,
        [switch]$Replace
    )
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    $arcFull = ConvertTo-FileDoFullPath $ArchivePath
    $dstFull = ConvertTo-FileDoFullPath $Destination
    try {
        if (-not [IO.File]::Exists($arcFull)) {
            $statsExit = 11
            throw "Archive not found: $ArchivePath"
        }
        if ([IO.File]::Exists($dstFull)) {
            $statsExit = 10
            throw "Destination is an existing file: $Destination"
        }

        if ((Test-FileDoCliOperation 'archive extract') -and (Test-FileDoCliOption -Name 'archive extract' -Option 'to')) {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('archive')
            [void]$argsList.Add('extract')
            [void]$argsList.Add($arcFull)
            [void]$argsList.Add('to')
            [void]$argsList.Add($dstFull)
            if ($Replace) { [void]$argsList.Add('--replace') }
            if (Test-FileDoCliOption -Name 'archive extract' -Option '--permanent') {
                [void]$argsList.Add('--permanent')
            }
            if (Test-FileDoCliOption -Name 'archive extract' -Option '--no-undo') {
                [void]$argsList.Add('--no-undo')
            }
            $res = Invoke-FileDoJson -Operation 'archive extract' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok) {
                throw "filedo archive extract failed '$ArchivePath' -> '$Destination' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $n = if ($res.Json.PSObject.Properties['numbers']) { $res.Json.numbers } else { $null }
            $written = if ($n -and $n.PSObject.Properties['writtenFiles']) { [int]$n.writtenFiles } else { 0 }
            $skipped = if ($n -and $n.PSObject.Properties['skippedFiles']) { [int]$n.skippedFiles } else { 0 }
            $replaced = if ($n -and $n.PSObject.Properties['replacedFiles']) { [int]$n.replacedFiles } else { 0 }
            $entryCount = if ($n -and $n.PSObject.Properties['entryCount']) { [int]$n.entryCount } else { $written + $skipped }
            $statsCount = $entryCount
            $statsOk = $true
            return [pscustomobject]@{
                archive       = $arcFull
                out           = $dstFull
                writtenFiles  = $written
                skippedFiles  = $skipped
                replacedFiles = $replaced
                entryCount    = $entryCount
            }
        }

        if ((-not $Replace) -and (Test-FileDoCliOperation 'restore') -and (Test-FileDoCliOption -Name 'restore' -Option 'into-existing')) {
            $statsMode = 'filedo'
            if (-not [IO.Directory]::Exists($dstFull)) {
                [void][IO.Directory]::CreateDirectory($dstFull)
            }
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('restore')
            [void]$argsList.Add($arcFull)
            [void]$argsList.Add('to')
            [void]$argsList.Add($dstFull)
            [void]$argsList.Add('into-existing')
            [void]$argsList.Add('y')
            $res = Invoke-FileDoJson -Operation 'restore' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok) {
                throw "filedo restore failed '$ArchivePath' -> '$Destination' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $n = if ($res.Json.PSObject.Properties['numbers']) { $res.Json.numbers } else { $null }
            $files = if ($n -and $n.PSObject.Properties['files']) { [int]$n.files } else { 0 }
            $statsCount = $files
            $statsOk = $true
            return [pscustomobject]@{
                archive       = $arcFull
                out           = $dstFull
                writtenFiles  = $files
                skippedFiles  = 0
                replacedFiles = 0
                entryCount    = $files
            }
        }

        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'archive extract' } else { '' }
        if ($arcFull.EndsWith('.tar.gz', [System.StringComparison]::OrdinalIgnoreCase) -or $arcFull.EndsWith('.tgz', [System.StringComparison]::OrdinalIgnoreCase)) {
            throw "Native fallback supports ZIP archives only; cannot extract '$ArchivePath'."
        }
        Add-Type -AssemblyName System.IO.Compression.FileSystem -ErrorAction SilentlyContinue
        if (-not [IO.Directory]::Exists($dstFull)) {
            [void][IO.Directory]::CreateDirectory($dstFull)
        }
        $dstBoundary = $dstFull.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
        $written = 0; $skipped = 0; $replaced = 0; $entries = 0
        $zip = [System.IO.Compression.ZipFile]::OpenRead($arcFull)
        try {
            foreach ($e in $zip.Entries) {
                $rel = ($e.FullName -replace '/', '\').TrimStart('\')
                if (-not $rel) { continue }
                $targetPath = [IO.Path]::GetFullPath((Join-Path $dstFull $rel))
                if (-not $targetPath.StartsWith($dstBoundary, [System.StringComparison]::OrdinalIgnoreCase) -and $targetPath -ine $dstFull.TrimEnd('\', '/')) {
                    throw "Refusing unsafe archive entry path: $($e.FullName)"
                }
                if ($e.FullName.EndsWith('/') -or $e.FullName.EndsWith('\')) {
                    if (-not [IO.Directory]::Exists($targetPath)) {
                        [void][IO.Directory]::CreateDirectory($targetPath)
                    }
                    continue
                }
                $entries++
                $parentDir = [IO.Path]::GetDirectoryName($targetPath)
                if ($parentDir -and -not [IO.Directory]::Exists($parentDir)) {
                    [void][IO.Directory]::CreateDirectory($parentDir)
                }
                $existed = [IO.File]::Exists($targetPath)
                if ($existed -and -not $Replace) {
                    $skipped++
                    continue
                }
                [System.IO.Compression.ZipFileExtensions]::ExtractToFile($e, $targetPath, [bool]$Replace)
                $written++
                if ($existed) { $replaced++ }
            }
        } finally {
            $zip.Dispose()
        }
        $statsCount = $entries
        $statsOk = $true
        return [pscustomobject]@{
            archive       = $arcFull
            out           = $dstFull
            writtenFiles  = $written
            skippedFiles  = $skipped
            replacedFiles = $replaced
            entryCount    = $entries
        }
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'archive-extract' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target "$arcFull -> $dstFull" }
    }
}

function Get-FileDoServicesNative([string]$Match, [string]$State) {
    $cimSvcs = @(Get-CimInstance -ClassName Win32_Service -Property Name, DisplayName, State, StartMode, DelayedAutoStart, ProcessId, PathName, StartName -ErrorAction Stop)
    $rows = New-Object System.Collections.Generic.List[object]
    $matchLow = $Match.ToLowerInvariant()
    $stateLow = $State.ToLowerInvariant()
    foreach ($s in $cimSvcs) {
        $sName = [string]$s.Name
        $sDisp = [string]$s.DisplayName
        $sState = ([string]$s.State).ToLowerInvariant()
        if ($stateLow -and $sState -ne $stateLow) { continue }
        if ($matchLow -and ($sName.ToLowerInvariant().IndexOf($matchLow) -lt 0) -and ($sDisp.ToLowerInvariant().IndexOf($matchLow) -lt 0)) { continue }
        $sm = ([string]$s.StartMode).ToLowerInvariant()
        $startup = switch ($sm) {
            'auto' { if ($s.DelayedAutoStart) { 'automatic-delayed' } else { 'automatic' } }
            'manual' { 'manual' }
            'disabled' { 'disabled' }
            default { $sm }
        }
        $exePath = ''
        $rawPath = [string]$s.PathName
        if ($rawPath) {
            $tp = $rawPath.Trim()
            if ($tp.StartsWith('"')) {
                $endQ = $tp.IndexOf('"', 1)
                $exePath = if ($endQ -gt 1) { $tp.Substring(1, $endQ - 1) } else { $tp.Trim('"') }
            } else {
                $exeIdx = $tp.IndexOf('.exe ', [System.StringComparison]::OrdinalIgnoreCase)
                $exePath = if ($exeIdx -ge 0) { $tp.Substring(0, $exeIdx + 4) } else { ($tp -split '\s+')[0] }
            }
        }
        [void]$rows.Add([pscustomobject]@{
            name        = $sName
            displayName = $sDisp
            state       = $sState
            startup     = $startup
            pid         = [int]$s.ProcessId
            executable  = $exePath
            account     = [string]$s.StartName
        })
    }
    return @($rows.ToArray())
}

function Get-FileDoServices {
    [CmdletBinding()]
    param(
        [string]$Match = '',
        [string]$State = ''
    )
    # A JSON field that is not there reads as $null here, also under a caller's strict mode.
    Set-StrictMode -Off
    $statsTimer = if ($env:FILEDO_CLI_STATS_LOG -like '?*') { Start-FileDoStatsTimer }
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    try {
        $cli = Get-FileDoCli
        if ($cli.Known -contains 'query services') {
            $statsMode = 'filedo'
            $argsList = @('query', 'services')
            if (-not [string]::IsNullOrWhiteSpace($Match)) { $argsList += '--match', $Match }
            if (-not [string]::IsNullOrWhiteSpace($State)) { $argsList += '--state', $State }
            $json, $ok, $statsExit, $null, $friction = Invoke-FileDoRun $cli 'query services' $argsList 0
            $data = $json.data
            if (-not $ok -or -not $data) {
                throw "filedo query services failed (exit $statsExit): $($friction.Text)"
            }
            $rows = @(foreach ($s in $data.services) {
                if (-not $s) { continue }
                [pscustomobject]@{
                    name        = [string]$s.name
                    displayName = [string]$s.displayName
                    state       = ([string]$s.state).ToLowerInvariant()
                    startup     = ([string]$s.startup).ToLowerInvariant()
                    pid         = if ($null -ne $s.pid) { [int]$s.pid } else { 0 }
                    executable  = [string]$s.executable
                    account     = [string]$s.account
                }
            })
            $statsCount = $rows.Count
            $statsOk = $true
            return $rows
        }

        if ($null -ne $statsTimer) { $statsReason = Get-FileDoFallbackReason -Operation 'query services' }
        $rows = @(Get-FileDoServicesNative $Match $State)
        $statsCount = $rows.Count
        $statsOk = $true
        return $rows
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'query services' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target $Match }
    }
}

function Get-FileDoTasks {
    [CmdletBinding()]
    param(
        [string]$Match = '',
        [string]$State = ''
    )
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    try {
        if (Test-FileDoCliOperation 'query tasks') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('query')
            [void]$argsList.Add('tasks')
            if (-not [string]::IsNullOrWhiteSpace($Match)) {
                [void]$argsList.Add('--match')
                [void]$argsList.Add($Match)
            }
            if (-not [string]::IsNullOrWhiteSpace($State)) {
                [void]$argsList.Add('--state')
                [void]$argsList.Add($State)
            }
            $res = Invoke-FileDoJson -Operation 'query tasks' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo query tasks failed (exit $($res.ExitCode)): $($res.Friction)"
            }
            $rows = New-Object System.Collections.Generic.List[object]
            foreach ($t in @($res.Json.data.tasks)) {
                if (-not $t) { continue }
                [void]$rows.Add([pscustomobject]@{
                    name           = [string]$t.name
                    path           = [string]$t.path
                    state          = ([string]$t.state).ToLowerInvariant()
                    enabled        = [bool]$t.enabled
                    lastRunAt      = if ($t.PSObject.Properties['lastRunAt'] -and $t.lastRunAt) { [string]$t.lastRunAt } else { '' }
                    lastResult     = if ($t.PSObject.Properties['lastResult'] -and $null -ne $t.lastResult) { [int64]$t.lastResult } else { [int64]0 }
                    lastResultCode = if ($t.PSObject.Properties['lastResultCode'] -and $t.lastResultCode) { [string]$t.lastResultCode } else { '' }
                    nextRunAt      = if ($t.PSObject.Properties['nextRunAt'] -and $t.nextRunAt) { [string]$t.nextRunAt } else { '' }
                    missedRuns     = if ($t.PSObject.Properties['missedRuns'] -and $null -ne $t.missedRuns) { [int]$t.missedRuns } else { 0 }
                })
            }
            $statsCount = $rows.Count
            $statsOk = $true
            return @($rows.ToArray())
        }

        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'query tasks' } else { '' }
        $rows = New-Object System.Collections.Generic.List[object]
        $matchLow = $Match.ToLowerInvariant()
        $stateLow = $State.ToLowerInvariant()
        $svc = New-Object -ComObject Schedule.Service
        try {
            $svc.Connect()
            $folderQueue = New-Object 'System.Collections.Generic.Queue[object]'
            $folderQueue.Enqueue($svc.GetFolder('\'))
            while ($folderQueue.Count -gt 0) {
                $folder = $folderQueue.Dequeue()
                try {
                    foreach ($t in $folder.GetTasks(1)) {
                        $tState = switch ([int]$t.State) {
                            1 { 'disabled' }
                            2 { 'queued' }
                            3 { 'ready' }
                            4 { 'running' }
                            default { 'unknown' }
                        }
                        $tName = [string]$t.Name
                        $tPath = [string]$t.Path
                        if ($stateLow -and $tState -ne $stateLow) { continue }
                        if ($matchLow -and ($tName.ToLowerInvariant().IndexOf($matchLow) -lt 0) -and ($tPath.ToLowerInvariant().IndexOf($matchLow) -lt 0)) { continue }
                        $lr = $t.LastRunTime
                        $nr = $t.NextRunTime
                        $lastStr = if ($lr -is [DateTime] -and $lr.Year -ge 1990) { $lr.ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ') } else { '' }
                        $nextStr = if ($nr -is [DateTime] -and $nr.Year -ge 1990) { $nr.ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ') } else { '' }
                        $lastRes = [int64]$t.LastTaskResult
                        $hexRes = '0x' + ($lastRes -band 0xFFFFFFFFL).ToString('x8')
                        [void]$rows.Add([pscustomobject]@{
                            name           = $tName
                            path           = $tPath
                            state          = $tState
                            enabled        = [bool]$t.Enabled
                            lastRunAt      = $lastStr
                            lastResult     = $lastRes
                            lastResultCode = $hexRes
                            nextRunAt      = $nextStr
                            missedRuns     = [int]$t.NumberOfMissedRuns
                        })
                    }
                } catch { }
                try {
                    foreach ($sf in $folder.GetFolders(0)) {
                        $folderQueue.Enqueue($sf)
                    }
                } catch { }
            }
        } finally {
            try { [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($svc) } catch { }
        }
        $statsCount = $rows.Count
        $statsOk = $true
        return @($rows.ToArray())
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'query tasks' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target $Match }
    }
}

function Get-FileDoDrives {
    [CmdletBinding()]
    param()
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    try {
        if (Test-FileDoCliOperation 'query drives') {
            $statsMode = 'filedo'
            $res = Invoke-FileDoJson -Operation 'query drives' -Arguments @('query', 'drives') -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo query drives failed (exit $($res.ExitCode)): $($res.Friction)"
            }
            $rows = New-Object System.Collections.Generic.List[object]
            foreach ($d in @($res.Json.data.drives)) {
                if (-not $d) { continue }
                [void]$rows.Add([pscustomobject]@{
                    root           = [string]$d.root
                    type           = ([string]$d.type).ToLowerInvariant()
                    status         = ([string]$d.status).ToLowerInvariant()
                    volumeName     = if ($d.PSObject.Properties['volumeName'] -and $null -ne $d.volumeName) { [string]$d.volumeName } else { '' }
                    fileSystem     = if ($d.PSObject.Properties['fileSystem'] -and $null -ne $d.fileSystem) { [string]$d.fileSystem } else { '' }
                    totalBytes     = if ($d.PSObject.Properties['totalBytes'] -and $null -ne $d.totalBytes) { [int64]$d.totalBytes } else { [int64]0 }
                    freeBytes      = if ($d.PSObject.Properties['freeBytes'] -and $null -ne $d.freeBytes) { [int64]$d.freeBytes } else { [int64]0 }
                    availableBytes = if ($d.PSObject.Properties['availableBytes'] -and $null -ne $d.availableBytes) { [int64]$d.availableBytes } else { [int64]0 }
                    usagePercent   = if ($d.PSObject.Properties['usagePercent'] -and $null -ne $d.usagePercent) { [double]$d.usagePercent } else { 0.0 }
                })
            }
            $statsCount = $rows.Count
            $statsOk = $true
            return @($rows.ToArray())
        }

        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'query drives' } else { '' }
        $rows = New-Object System.Collections.Generic.List[object]
        foreach ($d in [IO.DriveInfo]::GetDrives()) {
            $dType = switch ([string]$d.DriveType) {
                'Fixed' { 'fixed' }
                'Removable' { 'removable' }
                'Network' { 'network' }
                'CDRom' { 'cdrom' }
                'Ram' { 'ram' }
                default { 'unknown' }
            }
            if ($d.IsReady) {
                $tot = [int64]$d.TotalSize
                $free = [int64]$d.TotalFreeSpace
                $avail = [int64]$d.AvailableFreeSpace
                $pct = if ($tot -gt 0) { (($tot - $free) / [double]$tot) * 100.0 } else { 0.0 }
                [void]$rows.Add([pscustomobject]@{
                    root           = $d.Name
                    type           = $dType
                    status         = 'ready'
                    volumeName     = [string]$d.VolumeLabel
                    fileSystem     = [string]$d.DriveFormat
                    totalBytes     = $tot
                    freeBytes      = $free
                    availableBytes = $avail
                    usagePercent   = $pct
                })
            } else {
                [void]$rows.Add([pscustomobject]@{
                    root           = $d.Name
                    type           = $dType
                    status         = 'not-ready'
                    volumeName     = ''
                    fileSystem     = ''
                    totalBytes     = [int64]0
                    freeBytes      = [int64]0
                    availableBytes = [int64]0
                    usagePercent   = 0.0
                })
            }
        }
        $statsCount = $rows.Count
        $statsOk = $true
        return @($rows.ToArray())
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'query drives' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target '' }
    }
}

function Get-FileDoCpu {
    [CmdletBinding()]
    param()
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    try {
        if (Test-FileDoCliOperation 'query cpu') {
            $statsMode = 'filedo'
            $res = Invoke-FileDoJson -Operation 'query cpu' -Arguments @('query', 'cpu') -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo query cpu failed (exit $($res.ExitCode)): $($res.Friction)"
            }
            $d = $res.Json.data
            $statsOk = $true
            return [pscustomobject]@{
                baseClockMHz  = if ($d.PSObject.Properties['baseClockMHz'] -and $null -ne $d.baseClockMHz) { [int]$d.baseClockMHz } else { 0 }
                percent       = if ($d.PSObject.Properties['percent'] -and $null -ne $d.percent) { [double]$d.percent } else { 0.0 }
                physicalCores = if ($d.PSObject.Properties['physicalCores'] -and $null -ne $d.physicalCores) { [int]$d.physicalCores } else { 0 }
                processorName = if ($d.PSObject.Properties['processorName'] -and $d.processorName) { ([string]$d.processorName).Trim() } else { '' }
                sampleMs      = if ($d.PSObject.Properties['sampleMs'] -and $null -ne $d.sampleMs) { [int]$d.sampleMs } else { 0 }
            }
        }

        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'query cpu' } else { '' }
        $cpus = @(Get-CimInstance -ClassName Win32_Processor -Property Name, MaxClockSpeed, CurrentClockSpeed, NumberOfCores, LoadPercentage -ErrorAction Stop)
        $cores = 0
        $loadSum = 0.0
        $loadCount = 0
        $clock = 0
        $name = ''
        foreach ($c in $cpus) {
            if (-not $name -and $c.Name) { $name = ([string]$c.Name).Trim() }
            if ($clock -eq 0) {
                if ($c.MaxClockSpeed) { $clock = [int]$c.MaxClockSpeed }
                elseif ($c.CurrentClockSpeed) { $clock = [int]$c.CurrentClockSpeed }
            }
            if ($c.NumberOfCores) { $cores += [int]$c.NumberOfCores }
            if ($null -ne $c.LoadPercentage) {
                $loadSum += [double]$c.LoadPercentage
                $loadCount++
            }
        }
        $statsOk = $true
        return [pscustomobject]@{
            baseClockMHz  = $clock
            percent       = if ($loadCount -gt 0) { $loadSum / $loadCount } else { 0.0 }
            physicalCores = $cores
            processorName = $name
            sampleMs      = 0
        }
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'query cpu' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target '' }
    }
}

# --- FileDO 1.2 wave 2 helpers (FMSWIN-1221) ---------------------------------

function Split-FileDoHostPort([string]$Target) {
    $t = $Target.Trim()
    if ($t.StartsWith('[')) {
        $endBracket = $t.IndexOf(']')
        if ($endBracket -lt 2 -or $endBracket + 2 -gt $t.Length -or $t[$endBracket + 1] -ne ':') {
            throw "Invalid host:port target '$Target'."
        }
        $hostPart = $t.Substring(1, $endBracket - 1)
        $portStr = $t.Substring($endBracket + 2)
    } else {
        $colon = $t.LastIndexOf(':')
        if ($colon -lt 1 -or $colon + 1 -ge $t.Length) {
            throw "Invalid host:port target '$Target'."
        }
        $hostPart = $t.Substring(0, $colon)
        $portStr = $t.Substring($colon + 1)
    }
    $portNum = 0
    if (-not [int]::TryParse($portStr, [ref]$portNum) -or $portNum -lt 1 -or $portNum -gt 65535) {
        throw "Invalid port '$portStr' in target '$Target'."
    }
    return @{ Host = $hostPart; Port = $portNum }
}

function Stop-FileDoProcessNative([int]$ProcessId, [string]$Name, [bool]$Tree, [bool]$Force, [string]$Wait, [bool]$DryRun) {
    $proc = Get-Process -Id $ProcessId -ErrorAction SilentlyContinue
    if ($null -eq $proc) {
        return [pscustomobject]@{
            pid               = $ProcessId
            stopped           = $false
            alreadyGone       = $true
            dryRun            = $DryRun
            exitCode          = 11
            stoppedCount      = 0
            alreadyGoneCount  = 1
            stillRunningCount = 0
            refusedCount      = 0
            plannedCount      = 0
            raw               = $null
        }
    }
    if (-not [string]::IsNullOrWhiteSpace($Name)) {
        $want = [IO.Path]::GetFileNameWithoutExtension($Name)
        if ($proc.ProcessName -ine $want) {
            throw "Process PID $ProcessId is '$($proc.ProcessName).exe', expected '$Name'."
        }
    }
    if ($DryRun) {
        return [pscustomobject]@{
            pid               = $ProcessId
            stopped           = $false
            alreadyGone       = $false
            dryRun            = $true
            exitCode          = 0
            stoppedCount      = 0
            alreadyGoneCount  = 0
            stillRunningCount = 0
            refusedCount      = 0
            plannedCount      = 1
            raw               = $null
        }
    }

    $targets = New-Object System.Collections.Generic.List[int]
    if ($Tree) {
        $all = @(Get-FileDoProcessesNative '')
        $byParent = @{}
        foreach ($row in $all) {
            $ppid = [int]$row.parentPid
            if (-not $byParent.ContainsKey($ppid)) {
                $byParent[$ppid] = New-Object System.Collections.Generic.List[int]
            }
            [void]$byParent[$ppid].Add([int]$row.pid)
        }
        $seen = New-Object 'System.Collections.Generic.HashSet[int]'
        $stack = New-Object 'System.Collections.Generic.Stack[int]'
        $order = New-Object System.Collections.Generic.List[int]
        [void]$seen.Add($ProcessId)
        $stack.Push($ProcessId)
        while ($stack.Count -gt 0) {
            $cur = $stack.Pop()
            [void]$order.Add($cur)
            if ($byParent.ContainsKey($cur)) {
                foreach ($cpid in $byParent[$cur]) {
                    if ($seen.Add($cpid)) { $stack.Push($cpid) }
                }
            }
        }
        for ($i = $order.Count - 1; $i -ge 0; $i--) {
            [void]$targets.Add($order[$i])
        }
    } else {
        [void]$targets.Add($ProcessId)
    }

    $waitMs = if (-not [string]::IsNullOrWhiteSpace($Wait)) { ConvertTo-FileDoDurationMs -Timeout $Wait } else { 0 }
    $stoppedCount = 0
    $alreadyGoneCount = 0
    $stillRunningCount = 0
    foreach ($tid in $targets) {
        $tp = Get-Process -Id $tid -ErrorAction SilentlyContinue
        if ($null -eq $tp) {
            $alreadyGoneCount++
            continue
        }
        try {
            if ($Force) {
                try { $tp.Kill() } catch { Stop-Process -Id $tid -Force -ErrorAction Stop }
            } else {
                $closed = $false
                try { $closed = $tp.CloseMainWindow() } catch { }
                if (-not $closed -and $waitMs -le 0) {
                    try { $tp.Kill() } catch { Stop-Process -Id $tid -Force -ErrorAction Stop }
                }
            }
            if ($waitMs -gt 0) {
                [void]$tp.WaitForExit($waitMs)
            }
        } catch {
            if ($null -eq (Get-Process -Id $tid -ErrorAction SilentlyContinue)) {
                $alreadyGoneCount++
                continue
            }
            $stillRunningCount++
            continue
        }
        $after = Get-Process -Id $tid -ErrorAction SilentlyContinue
        if ($null -eq $after) { $stoppedCount++ } else { $stillRunningCount++ }
    }

    $exit = if ($stillRunningCount -gt 0) { 1 } elseif ($stoppedCount -gt 0) { 0 } else { 11 }
    return [pscustomobject]@{
        pid               = $ProcessId
        stopped           = ($stoppedCount -gt 0)
        alreadyGone       = ($stoppedCount -eq 0 -and $stillRunningCount -eq 0)
        dryRun            = $false
        exitCode          = $exit
        stoppedCount      = $stoppedCount
        alreadyGoneCount  = $alreadyGoneCount
        stillRunningCount = $stillRunningCount
        refusedCount      = 0
        plannedCount      = 0
        raw               = $null
    }
}

function Stop-FileDoProcess {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][int]$ProcessId,
        [string]$Name = '',
        [string]$Started = '',
        [switch]$Tree,
        [switch]$Force,
        [string]$Wait = '',
        [switch]$DryRun
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    $targetLabel = if ($Name) { "$ProcessId`:$Name" } else { [string]$ProcessId }
    try {
        if (Test-FileDoCliOperation 'process stop') {
            $effName = $Name
            if ([string]::IsNullOrWhiteSpace($effName) -and [string]::IsNullOrWhiteSpace($Started)) {
                $live = Get-Process -Id $ProcessId -ErrorAction SilentlyContinue
                if ($null -eq $live) {
                    $statsMode = 'filedo'
                    $statsExit = 11
                    $statsOk = $true
                    return [pscustomobject]@{
                        pid               = $ProcessId
                        stopped           = $false
                        alreadyGone       = $true
                        dryRun            = [bool]$DryRun
                        exitCode          = 11
                        stoppedCount      = 0
                        alreadyGoneCount  = 1
                        stillRunningCount = 0
                        refusedCount      = 0
                        plannedCount      = 0
                        raw               = $null
                    }
                }
                $effName = "$($live.ProcessName).exe"
            } elseif (-not [string]::IsNullOrWhiteSpace($effName) -and -not $effName.EndsWith('.exe', [System.StringComparison]::OrdinalIgnoreCase)) {
                $effName = "$effName.exe"
            }

            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('process')
            [void]$argsList.Add('stop')
            [void]$argsList.Add('--pid')
            [void]$argsList.Add([string]$ProcessId)
            if (-not [string]::IsNullOrWhiteSpace($effName)) {
                [void]$argsList.Add('--name')
                [void]$argsList.Add($effName)
            }
            if (-not [string]::IsNullOrWhiteSpace($Started) -and (Test-FileDoCliOption -Name 'process stop' -Option '--started')) {
                [void]$argsList.Add('--started')
                [void]$argsList.Add($Started)
            }
            if ($Tree -and (Test-FileDoCliOption -Name 'process stop' -Option '--tree')) {
                [void]$argsList.Add('--tree')
            }
            if ($Force -and (Test-FileDoCliOption -Name 'process stop' -Option '--force')) {
                [void]$argsList.Add('--force')
            }
            if (-not [string]::IsNullOrWhiteSpace($Wait) -and (Test-FileDoCliOption -Name 'process stop' -Option '--wait')) {
                [void]$argsList.Add('--wait')
                [void]$argsList.Add($Wait)
            }
            if ($DryRun -and (Test-FileDoCliOption -Name 'process stop' -Option '--dry-run')) {
                [void]$argsList.Add('--dry-run')
            }

            $res = Invoke-FileDoJson -Operation 'process stop' -Arguments $argsList.ToArray() -AllowExitCodes @(0, 11) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok) {
                throw "filedo process stop failed for PID $ProcessId (exit $($res.ExitCode)): $($res.Friction)"
            }
            $nums = $res.Json.numbers
            $stoppedCount = if ($nums -and $null -ne $nums.stopped) { [int]$nums.stopped } else { 0 }
            $goneCount = if ($nums -and $null -ne $nums.alreadyGone) { [int]$nums.alreadyGone } else { 0 }
            $stillCount = if ($nums -and $null -ne $nums.stillRunning) { [int]$nums.stillRunning } else { 0 }
            $refusedCount = if ($nums -and $null -ne $nums.refused) { [int]$nums.refused } else { 0 }
            $plannedCount = if ($nums -and $null -ne $nums.planned) { [int]$nums.planned } else { 0 }
            $statsCount = $stoppedCount + $goneCount + $plannedCount
            $statsOk = $true
            return [pscustomobject]@{
                pid               = $ProcessId
                stopped           = ($stoppedCount -gt 0)
                alreadyGone       = ($res.ExitCode -eq 11 -or ($goneCount -gt 0 -and $stoppedCount -eq 0 -and $plannedCount -eq 0))
                dryRun            = [bool]$DryRun
                exitCode          = $res.ExitCode
                stoppedCount      = $stoppedCount
                alreadyGoneCount  = $goneCount
                stillRunningCount = $stillCount
                refusedCount      = $refusedCount
                plannedCount      = $plannedCount
                raw               = $res.Json
            }
        }

        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'process stop' } else { '' }
        $out = Stop-FileDoProcessNative $ProcessId $Name ([bool]$Tree) ([bool]$Force) $Wait ([bool]$DryRun)
        $statsExit = $out.exitCode
        $statsCount = $out.stoppedCount + $out.alreadyGoneCount + $out.plannedCount
        $statsOk = ($out.exitCode -eq 0 -or $out.exitCode -eq 11)
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'process stop' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target $targetLabel }
    }
}

function Wait-FileDoDurationNative([string]$Duration) {
    $ms = ConvertTo-FileDoDurationMs -Timeout $Duration
    if ($ms -gt 0) { Start-Sleep -Milliseconds $ms }
    return $true
}

function Wait-FileDoDuration {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Duration
    )
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    try {
        if (Test-FileDoCliOption -Name 'wait' -Option '--for') {
            $statsMode = 'filedo'
            $res = Invoke-FileDoJson -Operation 'wait' -Arguments @('wait', '--for', $Duration) -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok) {
                throw "filedo wait --for '$Duration' failed (exit $($res.ExitCode)): $($res.Friction)"
            }
            $statsOk = $true
            return $true
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'wait' -Option '--for' } else { '' }
        $ok = Wait-FileDoDurationNative $Duration
        $statsOk = $ok
        return $ok
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'wait-for' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $Duration }
    }
}

function Test-FileDoPortNative([string]$Target, [string]$Timeout) {
    $hp = Split-FileDoHostPort $Target
    $ms = ConvertTo-FileDoDurationMs -Timeout $Timeout
    if ($ms -lt 1) { $ms = 1 }
    $client = New-Object System.Net.Sockets.TcpClient
    try {
        $ar = $client.BeginConnect($hp.Host, $hp.Port, $null, $null)
        if (-not $ar.AsyncWaitHandle.WaitOne($ms, $false)) {
            return $false
        }
        $client.EndConnect($ar)
        return $true
    } catch {
        return $false
    } finally {
        $client.Close()
    }
}

function Test-FileDoPort {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Target,
        [string]$Timeout = '2s'
    )
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    try {
        if (Test-FileDoCliOperation 'probe-port') {
            $statsMode = 'filedo'
            $res = Invoke-FileDoJson -Operation 'probe-port' -Arguments @('probe-port', $Target, '--timeout', $Timeout) -AllowExitCodes @(0, 1) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok) {
                throw "filedo probe-port '$Target' failed (exit $($res.ExitCode)): $($res.Friction)"
            }
            $statsOk = $true
            return ($res.ExitCode -eq 0)
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'probe-port' } else { '' }
        $open = Test-FileDoPortNative $Target $Timeout
        $statsExit = if ($open) { 0 } else { 1 }
        $statsOk = $true
        return $open
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'probe-port' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $Target }
    }
}

function Wait-FileDoPortNative([string]$Target, [bool]$Closed, [string]$Timeout, [string]$ProbeTimeout) {
    $null = Split-FileDoHostPort $Target
    $ms = ConvertTo-FileDoDurationMs -Timeout $Timeout
    $probeDur = if (-not [string]::IsNullOrWhiteSpace($ProbeTimeout)) { $ProbeTimeout } else { '500ms' }
    $deadline = [DateTime]::UtcNow.AddMilliseconds($ms)
    while ($true) {
        $isOpen = Test-FileDoPortNative $Target $probeDur
        if (($Closed -and -not $isOpen) -or (-not $Closed -and $isOpen)) {
            return $true
        }
        if ([DateTime]::UtcNow -ge $deadline) { break }
        Start-Sleep -Milliseconds 100
    }
    return $false
}

function Wait-FileDoPort {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Target,
        [switch]$Closed,
        [string]$Timeout = '10s',
        [string]$ProbeTimeout = ''
    )
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    try {
        $canClosed = (-not $Closed) -or (Test-FileDoCliOption -Name 'wait' -Option '--closed')
        if ($canClosed -and (Test-FileDoCliOption -Name 'wait' -Option '--port')) {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('wait')
            [void]$argsList.Add('--port')
            [void]$argsList.Add($Target)
            if ($Closed) { [void]$argsList.Add('--closed') }
            if (-not [string]::IsNullOrWhiteSpace($ProbeTimeout) -and (Test-FileDoCliOption -Name 'wait' -Option '--probe-timeout')) {
                [void]$argsList.Add('--probe-timeout')
                [void]$argsList.Add($ProbeTimeout)
            }
            [void]$argsList.Add('--timeout')
            [void]$argsList.Add($Timeout)
            $res = Invoke-FileDoJson -Operation 'wait' -Arguments $argsList.ToArray() -AllowExitCodes @(0, 2) -NoStats
            $statsExit = $res.ExitCode
            $statsOk = ($res.ExitCode -eq 0 -or $res.ExitCode -eq 2)
            return ($res.ExitCode -eq 0)
        }
        $statsReason = if (-not $canClosed) { Get-FileDoFallbackReason -Operation 'wait' -Option '--closed' } else { Get-FileDoFallbackReason -Operation 'wait' -Option '--port' }
        $met = Wait-FileDoPortNative $Target ([bool]$Closed) $Timeout $ProbeTimeout
        $statsExit = if ($met) { 0 } else { 2 }
        $statsOk = $true
        return $met
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'wait-port' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $Target }
    }
}

function Get-FileDoPortsNative([bool]$Listen, [string]$Protocol, [int]$Port, [int]$ProcessId, [string]$Name) {
    $procMap = @{}
    foreach ($p in @(Get-Process -ErrorAction SilentlyContinue)) {
        $pPath = ''
        try { $pPath = [string]$p.Path } catch { }
        $procMap[[int]$p.Id] = @{ name = "$($p.ProcessName).exe"; path = $pPath }
    }
    $wantExe = if (-not [string]::IsNullOrWhiteSpace($Name)) {
        if ($Name.EndsWith('.exe', [System.StringComparison]::OrdinalIgnoreCase)) { $Name } else { "$Name.exe" }
    } else { '' }

    $rows = New-Object System.Collections.Generic.List[object]
    if ($Protocol -ne 'udp') {
        $tcp = @(Get-NetTCPConnection -ErrorAction SilentlyContinue)
        foreach ($c in $tcp) {
            $stateStr = ([string]$c.State).ToUpperInvariant()
            if ($Listen -and $stateStr -ne 'LISTEN') { continue }
            $lp = [int]$c.LocalPort
            if ($Port -gt 0 -and $lp -ne $Port) { continue }
            $cpid = [int]$c.OwningProcess
            if ($ProcessId -gt 0 -and $cpid -ne $ProcessId) { continue }
            $meta = $procMap[$cpid]
            $pName = if ($meta) { [string]$meta.name } else { '' }
            if ($wantExe -and $pName -ine $wantExe) { continue }
            [void]$rows.Add([pscustomobject]@{
                protocol      = 'tcp'
                localAddress  = [string]$c.LocalAddress
                localPort     = $lp
                remoteAddress = [string]$c.RemoteAddress
                remotePort    = [int]$c.RemotePort
                state         = $stateStr
                pid           = $cpid
                name          = $pName
                path          = if ($meta) { [string]$meta.path } else { '' }
                commandLine   = ''
            })
        }
    }
    if (-not $Listen -and $Protocol -ne 'tcp') {
        $udp = @(Get-NetUDPEndpoint -ErrorAction SilentlyContinue)
        foreach ($u in $udp) {
            $lp = [int]$u.LocalPort
            if ($Port -gt 0 -and $lp -ne $Port) { continue }
            $cpid = [int]$u.OwningProcess
            if ($ProcessId -gt 0 -and $cpid -ne $ProcessId) { continue }
            $meta = $procMap[$cpid]
            $pName = if ($meta) { [string]$meta.name } else { '' }
            if ($wantExe -and $pName -ine $wantExe) { continue }
            [void]$rows.Add([pscustomobject]@{
                protocol      = 'udp'
                localAddress  = [string]$u.LocalAddress
                localPort     = $lp
                remoteAddress = ''
                remotePort    = 0
                state         = ''
                pid           = $cpid
                name          = $pName
                path          = if ($meta) { [string]$meta.path } else { '' }
                commandLine   = ''
            })
        }
    }
    return @($rows.ToArray())
}

function Get-FileDoPorts {
    [CmdletBinding()]
    param(
        [switch]$Listen,
        [ValidateSet('', 'tcp', 'udp')][string]$Protocol = '',
        [int]$Port = 0,
        [int]$ProcessId = 0,
        [string]$Name = ''
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    $targetLabel = if ($Port -gt 0) { "port:$Port" } elseif ($Name) { $Name } elseif ($ProcessId -gt 0) { "pid:$ProcessId" } else { '' }
    try {
        if (Test-FileDoCliOperation 'query ports') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('query')
            [void]$argsList.Add('ports')
            if ($Listen) { [void]$argsList.Add('--listen') }
            if (-not [string]::IsNullOrWhiteSpace($Protocol) -and (Test-FileDoCliOption -Name 'query ports' -Option '--protocol')) {
                [void]$argsList.Add('--protocol')
                [void]$argsList.Add($Protocol)
            }
            if ($Port -gt 0) {
                [void]$argsList.Add('--port')
                [void]$argsList.Add([string]$Port)
            }
            if ($ProcessId -gt 0) {
                [void]$argsList.Add('--pid')
                [void]$argsList.Add([string]$ProcessId)
            }
            if (-not [string]::IsNullOrWhiteSpace($Name)) {
                $exeName = if ($Name.EndsWith('.exe', [System.StringComparison]::OrdinalIgnoreCase)) { $Name } else { "$Name.exe" }
                [void]$argsList.Add('--name')
                [void]$argsList.Add($exeName)
            }
            $res = Invoke-FileDoJson -Operation 'query ports' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo query ports failed (exit $($res.ExitCode)): $($res.Friction)"
            }
            $rows = @(foreach ($p in $res.Json.data.ports) {
                if (-not $p) { continue }
                [pscustomobject]@{
                    protocol      = ([string]$p.protocol).ToLowerInvariant()
                    localAddress  = [string]$p.localAddress
                    localPort     = [int]$p.localPort
                    remoteAddress = [string]$p.remoteAddress
                    remotePort    = if ($null -ne $p.remotePort) { [int]$p.remotePort } else { 0 }
                    state         = ([string]$p.state).ToUpperInvariant()
                    pid           = if ($null -ne $p.pid) { [int]$p.pid } else { 0 }
                    name          = [string]$p.name
                    path          = [string]$p.path
                    commandLine   = [string]$p.commandLine
                }
            })
            $statsCount = $rows.Count
            $statsOk = $true
            return $rows
        }

        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'query ports' } else { '' }
        $rows = @(Get-FileDoPortsNative ([bool]$Listen) $Protocol $Port $ProcessId $Name)
        $statsCount = $rows.Count
        $statsOk = $true
        return $rows
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'query ports' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target $targetLabel }
    }
}

function Invoke-FileDoFetchNative([string]$Url, [string]$DstFull, [string]$Sha256, [bool]$Replace, [string]$Timeout, [int]$MaxRedirects) {
    if (-not $Replace -and [IO.File]::Exists($DstFull)) {
        throw "Destination already exists: '$DstFull'. Pass -Replace to overwrite."
    }
    $sec = [Math]::Max(1, [int][Math]::Ceiling((ConvertTo-FileDoDurationMs -Timeout $Timeout) / 1000.0))
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $params = @{
        Uri        = $Url
        OutFile    = $DstFull
        TimeoutSec = $sec
    }
    if ($PSVersionTable.PSVersion.Major -lt 6) {
        $params['UseBasicParsing'] = $true
    }
    if ($MaxRedirects -ge 0) {
        $params['MaximumRedirection'] = $MaxRedirects
    }
    $resp = Invoke-WebRequest @params
    $sw.Stop()
    $bytes = [int64]([IO.FileInfo]$DstFull).Length
    $actualSha = ''
    $verified = $false
    if (-not [string]::IsNullOrWhiteSpace($Sha256)) {
        $expected = $Sha256.Trim().ToLowerInvariant()
        $actualSha = (Get-FileHash -LiteralPath $DstFull -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actualSha -cne $expected) {
            Remove-Item -LiteralPath $DstFull -Force -ErrorAction SilentlyContinue
            throw "SHA-256 mismatch for '$Url': expected $expected, got $actualSha."
        }
        $verified = $true
    }
    $finalUrl = $Url
    try {
        if ($resp -and $resp.BaseResponse -and $resp.BaseResponse.ResponseUri) {
            $finalUrl = [string]$resp.BaseResponse.ResponseUri
        }
    } catch { }
    return [pscustomobject]@{
        url          = $Url
        finalUrl     = $finalUrl
        destination  = $DstFull
        bytesWritten = $bytes
        algo         = if ($verified) { 'sha256' } else { '' }
        checksum     = $actualSha
        verified     = $verified
        resumed      = $false
        elapsedMs    = [int64][Math]::Round($sw.Elapsed.TotalMilliseconds)
    }
}

function Invoke-FileDoFetch {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Url,
        [Parameter(Mandatory)][string]$Destination,
        [string]$Sha256 = '',
        [switch]$Replace,
        [string]$Timeout = '30s',
        [int]$MaxRedirects = -1
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $dstFull = ConvertTo-FileDoFullPath $Destination
    try {
        $dstParent = Split-Path -Parent $dstFull
        if ($dstParent -and -not [IO.Directory]::Exists($dstParent)) {
            [void][IO.Directory]::CreateDirectory($dstParent)
        }
        if (Test-FileDoCliOperation 'fetch get') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('fetch')
            [void]$argsList.Add('get')
            [void]$argsList.Add($Url)
            [void]$argsList.Add($dstFull)
            if (-not [string]::IsNullOrWhiteSpace($Sha256) -and (Test-FileDoCliOption -Name 'fetch get' -Option '--sha256')) {
                [void]$argsList.Add('--sha256')
                [void]$argsList.Add($Sha256.Trim().ToLowerInvariant())
            }
            if ($Replace -and (Test-FileDoCliOption -Name 'fetch get' -Option '--replace')) {
                [void]$argsList.Add('--replace')
            }
            if (-not [string]::IsNullOrWhiteSpace($Timeout) -and (Test-FileDoCliOption -Name 'fetch get' -Option '--timeout')) {
                [void]$argsList.Add('--timeout')
                [void]$argsList.Add($Timeout)
            }
            if ($MaxRedirects -ge 0 -and (Test-FileDoCliOption -Name 'fetch get' -Option '--max-redirects')) {
                [void]$argsList.Add('--max-redirects')
                [void]$argsList.Add([string]$MaxRedirects)
            }
            $res = Invoke-FileDoJson -Operation 'fetch get' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo fetch get failed for '$Url' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $d = $res.Json.data
            $statsOk = $true
            return [pscustomobject]@{
                url          = [string]$d.url
                finalUrl     = [string]$d.finalUrl
                destination  = [string]$d.destination
                bytesWritten = [int64]$d.bytesWritten
                algo         = [string]$d.algo
                checksum     = [string]$d.checksum
                verified     = [bool]$d.verified
                resumed      = [bool]$d.resumed
                elapsedMs    = [int64]$d.elapsedMs
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'fetch get' } else { '' }
        $out = Invoke-FileDoFetchNative $Url $dstFull $Sha256 ([bool]$Replace) $Timeout $MaxRedirects
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'fetch get' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $Url }
    }
}

function Test-FileDoUrlNative([string]$Url, [string]$Method, [string]$Timeout, [int]$MaxRedirects) {
    $sec = [Math]::Max(1, [int][Math]::Ceiling((ConvertTo-FileDoDurationMs -Timeout $Timeout) / 1000.0))
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $params = @{
        Uri        = $Url
        Method     = $Method
        TimeoutSec = $sec
    }
    if ($PSVersionTable.PSVersion.Major -lt 6) {
        $params['UseBasicParsing'] = $true
    }
    if ($MaxRedirects -ge 0) {
        $params['MaximumRedirection'] = $MaxRedirects
    }
    try {
        $resp = Invoke-WebRequest @params
        $sw.Stop()
        $code = [int]$resp.StatusCode
        $ct = ''
        $cl = [int64]0
        $finalUrl = $Url
        if ($resp.Headers) {
            if ($resp.Headers['Content-Type']) { $ct = [string]$resp.Headers['Content-Type'] }
            $rawCl = $resp.Headers['Content-Length']
            if ($rawCl) { [void][int64]::TryParse([string]$rawCl, [ref]$cl) }
        }
        try {
            if ($resp.BaseResponse -and $resp.BaseResponse.ResponseUri) {
                $finalUrl = [string]$resp.BaseResponse.ResponseUri
            }
        } catch { }
        return [pscustomobject]@{
            url           = $Url
            finalUrl      = $finalUrl
            method        = $Method
            statusCode    = $code
            status        = "$code $([string]$resp.StatusDescription)"
            healthy       = ($code -ge 200 -and $code -lt 400)
            contentLength = $cl
            contentType   = $ct
            elapsedMs     = [int64][Math]::Round($sw.Elapsed.TotalMilliseconds)
            exitCode      = 0
        }
    } catch {
        $sw.Stop()
        $httpResp = $null
        try { $httpResp = $_.Exception.Response } catch { }
        if ($null -ne $httpResp) {
            $code = 0
            $desc = ''
            try { $code = [int]$httpResp.StatusCode } catch { }
            try {
                if ($httpResp.PSObject.Properties['StatusDescription'] -and $httpResp.StatusDescription) {
                    $desc = [string]$httpResp.StatusDescription
                } elseif ($httpResp.PSObject.Properties['ReasonPhrase'] -and $httpResp.ReasonPhrase) {
                    $desc = [string]$httpResp.ReasonPhrase
                }
            } catch { }
            return [pscustomobject]@{
                url           = $Url
                finalUrl      = $Url
                method        = $Method
                statusCode    = $code
                status        = "$code $desc".Trim()
                healthy       = $false
                contentLength = [int64]0
                contentType   = ''
                elapsedMs     = [int64][Math]::Round($sw.Elapsed.TotalMilliseconds)
                exitCode      = 0
            }
        }
        return [pscustomobject]@{
            url           = $Url
            finalUrl      = ''
            method        = $Method
            statusCode    = 0
            status        = [string]$_.Exception.Message
            healthy       = $false
            contentLength = [int64]0
            contentType   = ''
            elapsedMs     = [int64][Math]::Round($sw.Elapsed.TotalMilliseconds)
            exitCode      = 15
        }
    }
}

function Test-FileDoUrl {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Url,
        [ValidateSet('HEAD', 'GET')][string]$Method = 'HEAD',
        [string]$Timeout = '10s',
        [int]$MaxRedirects = -1
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    try {
        if (Test-FileDoCliOperation 'fetch check') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('fetch')
            [void]$argsList.Add('check')
            [void]$argsList.Add($Url)
            [void]$argsList.Add('--method')
            [void]$argsList.Add($Method)
            if (-not [string]::IsNullOrWhiteSpace($Timeout) -and (Test-FileDoCliOption -Name 'fetch check' -Option '--timeout')) {
                [void]$argsList.Add('--timeout')
                [void]$argsList.Add($Timeout)
            }
            if ($MaxRedirects -ge 0 -and (Test-FileDoCliOption -Name 'fetch check' -Option '--max-redirects')) {
                [void]$argsList.Add('--max-redirects')
                [void]$argsList.Add([string]$MaxRedirects)
            }
            $res = Invoke-FileDoJson -Operation 'fetch check' -Arguments $argsList.ToArray() -AllowExitCodes @(0, 15) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok) {
                throw "filedo fetch check failed for '$Url' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $d = $res.Json.data
            $statsOk = $true
            if ($res.ExitCode -eq 15 -or -not $d) {
                return [pscustomobject]@{
                    url           = $Url
                    finalUrl      = ''
                    method        = $Method
                    statusCode    = 0
                    status        = [string]$res.Json.message
                    healthy       = $false
                    contentLength = [int64]0
                    contentType   = ''
                    elapsedMs     = [int64]$res.Json.elapsedMs
                    exitCode      = $res.ExitCode
                }
            }
            return [pscustomobject]@{
                url           = [string]$d.url
                finalUrl      = [string]$d.finalUrl
                method        = [string]$d.method
                statusCode    = [int]$d.statusCode
                status        = [string]$d.status
                healthy       = [bool]$d.healthy
                contentLength = [int64]$d.contentLength
                contentType   = [string]$d.contentType
                elapsedMs     = [int64]$d.elapsedMs
                exitCode      = 0
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'fetch check' } else { '' }
        $out = Test-FileDoUrlNative $Url $Method $Timeout $MaxRedirects
        $statsExit = $out.exitCode
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'fetch check' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $Url }
    }
}

function Test-FileDoRawRegistryPath([string]$Key) {
    if ($Key -match '^Registry::') { return $true }
    if ($Key -match '(?i)(?:^|[\\/])(NTUSER\.DAT|UsrClass\.dat)$') { return $true }
    if ($Key -match '(?i)\.hiv$') { return $true }
    if ($Key -match '(?i)\\System32\\config\\(SAM|SYSTEM|SOFTWARE|SECURITY|DEFAULT)(\\|$)') { return $true }
    return $false
}

function ConvertTo-FileDoPsRegistryPath([string]$Key) {
    $k = $Key.Trim()
    if ($k -match '^Registry::' -or $k -match '^HK[A-Z]+:\\') { return $k }
    if ($k -match '^HKLM\\(.*)$') { return "Registry::HKEY_LOCAL_MACHINE\$($Matches[1])" }
    if ($k -match '^HKCU\\(.*)$') { return "Registry::HKEY_CURRENT_USER\$($Matches[1])" }
    if ($k -match '^HKCR\\(.*)$') { return "Registry::HKEY_CLASSES_ROOT\$($Matches[1])" }
    if ($k -match '^HKU\\(.*)$')  { return "Registry::HKEY_USERS\$($Matches[1])" }
    if ($k -match '^HKCC\\(.*)$') { return "Registry::HKEY_CURRENT_CONFIG\$($Matches[1])" }
    if ($k -match '^HKEY_')       { return "Registry::$k" }
    return $k
}

function ConvertTo-FileDoRegistryValueEntry([string]$Name, $RawValue, [Microsoft.Win32.RegistryValueKind]$Kind) {
    $typeName = switch ($Kind) {
        ([Microsoft.Win32.RegistryValueKind]::String)       { 'REG_SZ' }
        ([Microsoft.Win32.RegistryValueKind]::ExpandString) { 'REG_EXPAND_SZ' }
        ([Microsoft.Win32.RegistryValueKind]::Binary)       { 'REG_BINARY' }
        ([Microsoft.Win32.RegistryValueKind]::DWord)        { 'REG_DWORD' }
        ([Microsoft.Win32.RegistryValueKind]::MultiString)  { 'REG_MULTI_SZ' }
        ([Microsoft.Win32.RegistryValueKind]::QWord)        { 'REG_QWORD' }
        default                                             { [string]$Kind }
    }
    $val = $RawValue
    $size = 0
    switch ($typeName) {
        'REG_SZ' {
            $s = [string]$RawValue
            $val = $s
            $size = ($s.Length + 1) * 2
        }
        'REG_EXPAND_SZ' {
            $s = [string]$RawValue
            $val = $s
            $size = ($s.Length + 1) * 2
        }
        'REG_DWORD' {
            $val = [int64]([uint32]$RawValue)
            $size = 4
        }
        'REG_QWORD' {
            $val = [uint64]$RawValue
            $size = 8
        }
        'REG_BINARY' {
            $bytes = [byte[]]$RawValue
            $val = ([BitConverter]::ToString($bytes)).Replace('-', '').ToLowerInvariant()
            $size = $bytes.Length
        }
        'REG_MULTI_SZ' {
            $arr = @($RawValue | ForEach-Object { [string]$_ })
            $val = $arr
            $chars = 1
            foreach ($s in $arr) { $chars += $s.Length + 1 }
            $size = $chars * 2
        }
    }
    return [pscustomobject]@{
        name      = $Name
        type      = $typeName
        value     = $val
        sizeBytes = $size
    }
}

function Get-FileDoRegistryNative([string]$Key, [string]$Value, [int]$Limit) {
    $psPath = ConvertTo-FileDoPsRegistryPath $Key
    $rk = Get-Item -LiteralPath $psPath -ErrorAction SilentlyContinue
    if ($null -eq $rk) { return $null }
    if (-not [string]::IsNullOrEmpty($Value)) {
        $names = @($rk.GetValueNames())
        $matchedName = $null
        foreach ($n in $names) {
            if ($n -ieq $Value) { $matchedName = $n; break }
        }
        if ($null -eq $matchedName) { return $null }
        $kind = $rk.GetValueKind($matchedName)
        $rawVal = $rk.GetValue($matchedName, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
        $entry = ConvertTo-FileDoRegistryValueEntry $matchedName $rawVal $kind
        return [pscustomobject]@{
            key        = $Key
            status     = 'found'
            subkeys    = @()
            values     = @($entry)
            truncated  = $false
            incomplete = $false
        }
    }
    $subkeys = @($rk.GetSubKeyNames() | Sort-Object)
    $valNames = @($rk.GetValueNames() | Sort-Object)
    $truncated = $false
    if ($Limit -gt 0 -and $valNames.Count -gt $Limit) {
        $valNames = @($valNames | Select-Object -First $Limit)
        $truncated = $true
    }
    $vals = New-Object System.Collections.Generic.List[object]
    foreach ($vn in $valNames) {
        $kind = $rk.GetValueKind($vn)
        $rawVal = $rk.GetValue($vn, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
        [void]$vals.Add((ConvertTo-FileDoRegistryValueEntry $vn $rawVal $kind))
    }
    return [pscustomobject]@{
        key        = $Key
        status     = 'found'
        subkeys    = $subkeys
        values     = @($vals.ToArray())
        truncated  = $truncated
        incomplete = $false
    }
}

function Get-FileDoRegistry {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Key,
        [string]$Value = '',
        [int]$Limit = 0,
        [switch]$Reveal
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    try {
        $isRaw = Test-FileDoRawRegistryPath $Key
        if (-not $isRaw -and (Test-FileDoCliOperation 'query registry')) {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('query')
            [void]$argsList.Add('registry')
            [void]$argsList.Add($Key)
            if (-not [string]::IsNullOrEmpty($Value)) {
                [void]$argsList.Add('--value')
                [void]$argsList.Add($Value)
            }
            if ($Limit -gt 0 -and (Test-FileDoCliOption -Name 'query registry' -Option '--limit')) {
                [void]$argsList.Add('--limit')
                [void]$argsList.Add([string]$Limit)
            }
            if ($Reveal -and (Test-FileDoCliOption -Name 'query registry' -Option '--reveal')) {
                [void]$argsList.Add('--reveal')
            }
            $res = Invoke-FileDoJson -Operation 'query registry' -Arguments $argsList.ToArray() -AllowExitCodes @(0, 11) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok) {
                throw "filedo query registry failed for '$Key' (exit $($res.ExitCode)): $($res.Friction)"
            }
            if ($res.ExitCode -eq 11 -or -not $res.Json.data) {
                $statsOk = $true
                return $null
            }
            $d = $res.Json.data
            $vals = @(foreach ($v in $d.values) {
                if (-not $v) { continue }
                [pscustomobject]@{
                    name      = [string]$v.name
                    type      = [string]$v.type
                    value     = $v.value
                    sizeBytes = if ($null -ne $v.sizeBytes) { [int64]$v.sizeBytes } else { 0L }
                }
            })
            $statsCount = $vals.Count
            $statsOk = $true
            return [pscustomobject]@{
                key        = [string]$d.key
                status     = [string]$d.status
                subkeys    = if ($d.subkeys) { @($d.subkeys) } else { @() }
                values     = $vals
                truncated  = [bool]$d.truncated
                incomplete = [bool]$d.incomplete
            }
        }
        $statsReason = if ($isRaw) { 'unsupported-target' } elseif ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'query registry' } else { '' }
        $out = Get-FileDoRegistryNative $Key $Value $Limit
        if ($null -eq $out) {
            $statsExit = 11
            $statsOk = $true
            return $null
        }
        $statsCount = @($out.values).Count
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'query registry' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target $Key }
    }
}

function Get-FileDoRegistryValue {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Key,
        [Parameter(Mandatory)][string]$Name,
        [switch]$Reveal
    )
    $res = Get-FileDoRegistry -Key $Key -Value $Name -Reveal:$Reveal
    if ($null -eq $res -or @($res.values).Count -eq 0) { return $null }
    return $res.values[0].value
}

function Get-FileDoProcessDetailsNative([int]$ProcessId, [string]$Name, [string]$Cmdline) {
    $filters = New-Object System.Collections.Generic.List[string]
    if ($ProcessId -gt 0) {
        [void]$filters.Add("ProcessId = $ProcessId")
    }
    if (-not [string]::IsNullOrWhiteSpace($Name)) {
        $exeName = if ($Name.EndsWith('.exe', [System.StringComparison]::OrdinalIgnoreCase)) { $Name } else { "$Name.exe" }
        $escaped = $exeName.Replace("'", "''")
        [void]$filters.Add("Name = '$escaped'")
    }
    $cimArgs = @{
        ClassName   = 'Win32_Process'
        Property    = 'ProcessId', 'ParentProcessId', 'Name', 'ExecutablePath', 'CommandLine', 'SessionId', 'WorkingSetSize', 'HandleCount', 'KernelModeTime', 'UserModeTime'
        ErrorAction = 'Stop'
    }
    if ($filters.Count -gt 0) {
        $cimArgs['Filter'] = ($filters -join ' AND ')
    }
    $cimProcs = @(Get-CimInstance @cimArgs)
    $out = New-Object System.Collections.Generic.List[object]
    foreach ($p in $cimProcs) {
        $cmd = [string]$p.CommandLine
        if (-not [string]::IsNullOrWhiteSpace($Cmdline) -and ($cmd.IndexOf($Cmdline, [System.StringComparison]::OrdinalIgnoreCase) -lt 0)) {
            continue
        }
        $cpuTicks = ([uint64]$p.KernelModeTime) + ([uint64]$p.UserModeTime)
        [void]$out.Add([pscustomobject]@{
            pid             = [int]$p.ProcessId
            parentPid       = [int]$p.ParentProcessId
            name            = [string]$p.Name
            path            = [string]$p.ExecutablePath
            commandLine     = $cmd
            sessionId       = [int]$p.SessionId
            cpuSeconds      = [double]($cpuTicks / 10000000.0)
            workingSetBytes = [int64]$p.WorkingSetSize
            handleCount     = [int]$p.HandleCount
        })
    }
    return @($out.ToArray())
}

function Get-FileDoProcessDetails {
    [CmdletBinding()]
    param(
        [int]$ProcessId = 0,
        [string]$Name = '',
        [string]$Cmdline = ''
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    $targetLabel = if ($ProcessId -gt 0) { "pid:$ProcessId" } elseif ($Name) { $Name } else { $Cmdline }
    try {
        if ((Test-FileDoCliOperation 'query processes') -and (Test-FileDoCliOption -Name 'query processes' -Option '--details')) {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('query')
            [void]$argsList.Add('processes')
            if ($ProcessId -gt 0) {
                [void]$argsList.Add('--pid')
                [void]$argsList.Add([string]$ProcessId)
            }
            if (-not [string]::IsNullOrWhiteSpace($Name)) {
                $exeName = if ($Name.EndsWith('.exe', [System.StringComparison]::OrdinalIgnoreCase)) { $Name } else { "$Name.exe" }
                [void]$argsList.Add('--name')
                [void]$argsList.Add($exeName)
            }
            [void]$argsList.Add('--details')
            if (-not [string]::IsNullOrWhiteSpace($Cmdline) -and (Test-FileDoCliOption -Name 'query processes' -Option '--cmdline')) {
                [void]$argsList.Add('--cmdline')
                [void]$argsList.Add($Cmdline)
            }
            $res = Invoke-FileDoJson -Operation 'query processes' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo query processes --details failed (exit $($res.ExitCode)): $($res.Friction)"
            }
            $rows = @(foreach ($p in $res.Json.data.processes) {
                if (-not $p) { continue }
                [pscustomobject]@{
                    pid             = [int]$p.pid
                    parentPid       = [int]$p.parentPid
                    name            = [string]$p.name
                    path            = [string]$p.path
                    commandLine     = [string]$p.commandLine
                    sessionId       = if ($null -ne $p.sessionId) { [int]$p.sessionId } else { 0 }
                    cpuSeconds      = if ($null -ne $p.cpuSeconds) { [double]$p.cpuSeconds } else { 0.0 }
                    workingSetBytes = if ($null -ne $p.workingSetBytes) { [int64]$p.workingSetBytes } else { 0L }
                    handleCount     = if ($null -ne $p.handleCount) { [int]$p.handleCount } else { 0 }
                }
            })
            $statsCount = $rows.Count
            $statsOk = $true
            return $rows
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'query processes' -Option '--details' } else { '' }
        $rows = @(Get-FileDoProcessDetailsNative $ProcessId $Name $Cmdline)
        $statsCount = $rows.Count
        $statsOk = $true
        return $rows
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'query processes-details' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target $targetLabel }
    }
}

function New-FileDoTarGzNative([string]$SrcFull, [string]$DstFull, [string[]]$Mode, [string]$Mtime) {
    $tarExe = Find-FileDoOnPath -Name 'tar'
    if (-not $tarExe) {
        $sysTar = Join-Path $env:SystemRoot 'System32\tar.exe'
        if ([IO.File]::Exists($sysTar)) { $tarExe = $sysTar }
    }
    if (-not $tarExe) {
        throw "tar.exe not found for native New-FileDoTarGz fallback."
    }
    if ($Mode.Count -gt 0 -or -not [string]::IsNullOrWhiteSpace($Mtime)) {
        Write-Verbose '[filedo-cli] Native tar.exe fallback does not apply per-glob mode or mtime overrides.'
    }
    $trimmed = $SrcFull.TrimEnd('\', '/')
    $parent = [IO.Path]::GetDirectoryName($trimmed)
    $leaf = [IO.Path]::GetFileName($trimmed)
    $out = & $tarExe -czf $DstFull -C $parent $leaf 2>&1
    $code = $LASTEXITCODE
    if ($code -ne 0 -or -not [IO.File]::Exists($DstFull)) {
        throw "tar.exe failed creating '$DstFull' (exit $code): $($out -join ' ')"
    }
    return [pscustomobject]@{
        archive    = $DstFull
        entryCount = 0
        fileCount  = 0
        bytes      = [int64]([IO.FileInfo]$DstFull).Length
    }
}

function New-FileDoTarGz {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Source,
        [Parameter(Mandatory)][string]$Destination,
        [string[]]$Mode = @(),
        [string]$Mtime = ''
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $srcFull = ConvertTo-FileDoFullPath $Source
    $dstFull = ConvertTo-FileDoFullPath $Destination
    try {
        $dstParent = Split-Path -Parent $dstFull
        if ($dstParent -and -not [IO.Directory]::Exists($dstParent)) {
            [void][IO.Directory]::CreateDirectory($dstParent)
        }
        if ([IO.File]::Exists($dstFull)) {
            Remove-FileDoItem -Path $dstFull -Permanent
        }
        if ((Test-FileDoCliOperation 'archive') -and (Test-FileDoCliOption -Name 'archive' -Option 'to')) {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('archive')
            [void]$argsList.Add($srcFull)
            [void]$argsList.Add('to')
            [void]$argsList.Add($dstFull)
            foreach ($m in @($Mode -like '?*')) {
                [void]$argsList.Add('mode')
                [void]$argsList.Add($m)
            }
            if (-not [string]::IsNullOrWhiteSpace($Mtime)) {
                [void]$argsList.Add('mtime')
                [void]$argsList.Add($Mtime)
            }
            $res = Invoke-FileDoJson -Operation 'archive' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not [IO.File]::Exists($dstFull)) {
                throw "filedo archive tar.gz failed '$Source' -> '$Destination' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $nums = $res.Json.numbers
            $statsOk = $true
            return [pscustomobject]@{
                archive    = $dstFull
                entryCount = if ($nums -and $null -ne $nums.entryCount) { [int]$nums.entryCount } else { 0 }
                fileCount  = if ($nums -and $null -ne $nums.fileCount) { [int]$nums.fileCount } else { 0 }
                bytes      = if ($nums -and $null -ne $nums.bytes) { [int64]$nums.bytes } else { [int64]([IO.FileInfo]$dstFull).Length }
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'archive' -Option 'to' } else { '' }
        $out = New-FileDoTarGzNative $srcFull $dstFull $Mode $Mtime
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'archive-targz' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target "$srcFull -> $dstFull" }
    }
}

function Add-FileDoArchiveEntryNative([string]$ArcFull, [string]$FileFull, [string]$NameInArchive, [bool]$Create, [bool]$Replace) {
    if (-not [IO.File]::Exists($FileFull)) {
        throw "Input file not found: '$FileFull'."
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem -ErrorAction SilentlyContinue
    $existed = [IO.File]::Exists($ArcFull)
    if (-not $existed -and -not $Create) {
        throw "Archive not found: '$ArcFull'. Pass -Create to create it."
    }
    $openMode = if ($existed) { [System.IO.Compression.ZipArchiveMode]::Update } else { [System.IO.Compression.ZipArchiveMode]::Create }
    $entryName = if (-not [string]::IsNullOrWhiteSpace($NameInArchive)) {
        ($NameInArchive -replace '\\', '/').TrimStart('/')
    } else {
        [IO.Path]::GetFileName($FileFull)
    }
    $replacedList = New-Object System.Collections.Generic.List[string]
    $addedList = New-Object System.Collections.Generic.List[string]
    $zip = [System.IO.Compression.ZipFile]::Open($ArcFull, $openMode)
    try {
        $match = $null
        if ($existed) {
            foreach ($e in $zip.Entries) {
                $ep = ($e.FullName -replace '\\', '/')
                if ($ep -ceq $entryName) {
                    $match = $e
                    break
                }
            }
        }
        if ($null -ne $match) {
            if (-not $Replace) {
                throw "Archive entry '$entryName' already exists in '$ArcFull'. Pass -Replace to overwrite."
            }
            $match.Delete()
            [void]$replacedList.Add($entryName)
        } else {
            [void]$addedList.Add($entryName)
        }
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $FileFull, $entryName)
        $entryCount = $zip.Entries.Count
    } finally {
        $zip.Dispose()
    }
    return [pscustomobject]@{
        archive       = $ArcFull
        created       = (-not $existed)
        added         = @($addedList.ToArray())
        replaced      = @($replacedList.ToArray())
        addedFiles    = $addedList.Count
        replacedFiles = $replacedList.Count
        entryCount    = $entryCount
    }
}

function Add-FileDoArchiveEntry {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ArchivePath,
        [Parameter(Mandatory)][string]$FilePath,
        [string]$NameInArchive = '',
        [switch]$Create,
        [switch]$Replace
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $arcFull = ConvertTo-FileDoFullPath $ArchivePath
    $fileFull = ConvertTo-FileDoFullPath $FilePath
    try {
        $arcParent = Split-Path -Parent $arcFull
        if ($Create -and $arcParent -and -not [IO.Directory]::Exists($arcParent)) {
            [void][IO.Directory]::CreateDirectory($arcParent)
        }
        if (Test-FileDoCliOperation 'archive add') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('archive')
            [void]$argsList.Add('add')
            [void]$argsList.Add($arcFull)
            [void]$argsList.Add($fileFull)
            if ($Create -and (Test-FileDoCliOption -Name 'archive add' -Option '--create')) {
                [void]$argsList.Add('--create')
            }
            if (-not [string]::IsNullOrWhiteSpace($NameInArchive) -and (Test-FileDoCliOption -Name 'archive add' -Option '--name-in-archive')) {
                [void]$argsList.Add('--name-in-archive')
                [void]$argsList.Add($NameInArchive)
            }
            if ($Replace -and (Test-FileDoCliOption -Name 'archive add' -Option '--replace')) {
                [void]$argsList.Add('--replace')
            }
            $res = Invoke-FileDoJson -Operation 'archive add' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo archive add failed '$FilePath' -> '$ArchivePath' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $d = $res.Json.data
            $n = $res.Json.numbers
            $statsOk = $true
            return [pscustomobject]@{
                archive       = [string]$d.archive
                created       = [bool]$d.created
                added         = if ($d.added) { @($d.added) } else { @() }
                replaced      = if ($d.replaced) { @($d.replaced) } else { @() }
                addedFiles    = if ($n -and $null -ne $n.addedFiles) { [int]$n.addedFiles } else { 0 }
                replacedFiles = if ($n -and $null -ne $n.replacedFiles) { [int]$n.replacedFiles } else { 0 }
                entryCount    = if ($n -and $null -ne $n.entryCount) { [int]$n.entryCount } else { 0 }
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'archive add' } else { '' }
        $out = Add-FileDoArchiveEntryNative $arcFull $fileFull $NameInArchive ([bool]$Create) ([bool]$Replace)
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'archive-add' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target "$arcFull+$fileFull" }
    }
}

# --- Wave-3 FileDO 1.2 helpers (FMSWIN-1296) ---------------------------------

function Format-FileDoWinArg([string]$Arg) {
    if ($null -eq $Arg -or $Arg.Length -eq 0) { return '""' }
    if ($Arg -notmatch '[\s"]') { return $Arg }
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append('"')
    $bs = 0
    for ($i = 0; $i -lt $Arg.Length; $i++) {
        $ch = $Arg[$i]
        if ($ch -eq '\') {
            $bs++
        } elseif ($ch -eq '"') {
            for ($j = 0; $j -lt ($bs * 2 + 1); $j++) { [void]$sb.Append('\') }
            [void]$sb.Append('"')
            $bs = 0
        } else {
            for ($j = 0; $j -lt $bs; $j++) { [void]$sb.Append('\') }
            [void]$sb.Append($ch)
            $bs = 0
        }
    }
    for ($j = 0; $j -lt ($bs * 2); $j++) { [void]$sb.Append('\') }
    [void]$sb.Append('"')
    return $sb.ToString()
}

function Invoke-FileDoJsonWithStdin {
    param(
        [Parameter(Mandatory)][string]$Operation,
        [Parameter(Mandatory)][string[]]$Arguments,
        [byte[]]$StdinBytes = @(),
        [int[]]$AllowExitCodes = @(0),
        [switch]$NoTrailingFlags
    )
    Set-StrictMode -Off
    $cli = Get-FileDoCli
    if ($null -eq $cli -or $cli.Known -notcontains $Operation) {
        return Get-FileDoUnavailableResult $Operation $null
    }
    $argv = New-Object System.Collections.Generic.List[string]
    foreach ($a in $Arguments) {
        [void]$argv.Add([string]$a)
    }
    if (-not $NoTrailingFlags) {
        if ($cli.Known -contains "$Operation|nohist" -and -not $argv.Contains('nohist') -and -not $argv.Contains('no_history')) {
            [void]$argv.Add('nohist')
        }
        if (-not $argv.Contains('--json')) {
            [void]$argv.Add('--json')
        }
    }
    $argArray = $argv.ToArray()
    $escaped = foreach ($a in $argArray) { Format-FileDoWinArg $a }
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $cli.Exe
    $psi.Arguments = ($escaped -join ' ')
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardInput = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.StandardOutputEncoding = $global:FileDoCliUtf8NoBom
    $psi.StandardErrorEncoding = $global:FileDoCliUtf8NoBom

    $proc = [System.Diagnostics.Process]::Start($psi)
    try {
        if ($null -ne $StdinBytes -and $StdinBytes.Length -gt 0) {
            $proc.StandardInput.BaseStream.Write($StdinBytes, 0, $StdinBytes.Length)
            $proc.StandardInput.BaseStream.Flush()
        }
        $proc.StandardInput.Close()
        $errTask = $proc.StandardError.ReadToEndAsync()
        $stdout = $proc.StandardOutput.ReadToEnd()
        $proc.WaitForExit()
        $stderr = $errTask.GetAwaiter().GetResult()
        $code = [int]$proc.ExitCode
    } finally {
        $proc.Dispose()
    }

    $combined = New-Object System.Collections.Generic.List[string]
    if ($stdout) {
        foreach ($line in ($stdout -split "`r?`n")) { [void]$combined.Add($line) }
    }
    if ($stderr) {
        foreach ($line in ($stderr -split "`r?`n")) {
            if ($line.Length -gt 0) { [void]$combined.Add($line) }
        }
    }
    $lines = $combined.ToArray()
    $json, $ok, $code, $raw, $friction = Get-FileDoTroubledRun $Operation $argArray $lines $code $AllowExitCodes
    return [pscustomobject]@{
        Available = $true
        Ok        = $ok
        ExitCode  = $code
        Json      = $json
        Raw       = $raw
        Friction  = if ($friction) { $friction.Text } else { $null }
        FixHint   = if ($friction) { $friction.FixHint } else { $null }
    }
}

function Test-FileDoNonFsProviderPath([string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path)) { return $false }
    return ($Path -match '^(?i)(Registry::|HK[A-Z]+:|Env:|Cert:|Alias:|Function:|Variable:|WSMan:)')
}

function Get-FileDoEncodingObject([string]$Encoding, [bool]$Bom) {
    $enc = if ([string]::IsNullOrWhiteSpace($Encoding)) { 'utf-8' } else { $Encoding.Trim().ToLowerInvariant() }
    switch ($enc) {
        'utf-8'        { return (New-Object System.Text.UTF8Encoding($Bom)) }
        'utf8'         { return (New-Object System.Text.UTF8Encoding($Bom)) }
        'utf-16'       { return (New-Object System.Text.UnicodeEncoding($false, $Bom)) }
        'utf-16le'     { return (New-Object System.Text.UnicodeEncoding($false, $Bom)) }
        'utf16'        { return (New-Object System.Text.UnicodeEncoding($false, $Bom)) }
        'utf16le'      { return (New-Object System.Text.UnicodeEncoding($false, $Bom)) }
        'unicode'      { return (New-Object System.Text.UnicodeEncoding($false, $Bom)) }
        'utf-16be'     { return (New-Object System.Text.UnicodeEncoding($true, $Bom)) }
        'utf16be'      { return (New-Object System.Text.UnicodeEncoding($true, $Bom)) }
        'ascii'        { return [System.Text.Encoding]::ASCII }
        'latin1'       { return [System.Text.Encoding]::GetEncoding(28591) }
        'iso-8859-1'   { return [System.Text.Encoding]::GetEncoding(28591) }
        'windows-1251' { return [System.Text.Encoding]::GetEncoding(1251) }
        'cp1251'       { return [System.Text.Encoding]::GetEncoding(1251) }
        'windows-1252' { return [System.Text.Encoding]::GetEncoding(1252) }
        'cp1252'       { return [System.Text.Encoding]::GetEncoding(1252) }
        default        { return [System.Text.Encoding]::GetEncoding($enc) }
    }
}

function ConvertTo-FileDoSizeBytes([string]$SizeText) {
    if ([string]::IsNullOrWhiteSpace($SizeText)) { return [int64]-1 }
    $t = $SizeText.Trim()
    if ($t -match '^(\d+(?:\.\d+)?)\s*(B|KB|MB|GB|TB|KiB|MiB|GiB|TiB)?$') {
        $n = [double]$Matches[1]
        $u = if ($Matches[2]) { $Matches[2].ToUpperInvariant() } else { 'B' }
        $mult = switch ($u) {
            'B'   { 1.0 }
            'KB'  { 1000.0 }
            'KIB' { 1024.0 }
            'MB'  { 1000000.0 }
            'MIB' { 1048576.0 }
            'GB'  { 1000000000.0 }
            'GIB' { 1073741824.0 }
            'TB'  { 1000000000000.0 }
            'TIB' { 1099511627776.0 }
            default { 1.0 }
        }
        return [int64][Math]::Floor($n * $mult)
    }
    return [int64]-1
}

function ConvertTo-FileDoDurationSeconds([string]$Duration) {
    if ([string]::IsNullOrWhiteSpace($Duration)) { return [double]-1 }
    $t = $Duration.Trim()
    if ($t -match '^(\d+(?:\.\d+)?)(ms|s|m|h|d|w)$') {
        $n = [double]$Matches[1]
        $u = $Matches[2].ToLowerInvariant()
        switch ($u) {
            'ms' { return $n / 1000.0 }
            's'  { return $n }
            'm'  { return $n * 60.0 }
            'h'  { return $n * 3600.0 }
            'd'  { return $n * 86400.0 }
            'w'  { return $n * 604800.0 }
        }
    }
    return [double]-1
}

function Get-FileDoSha256OfFileNative([string]$FullPath) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $fs = [IO.File]::OpenRead($FullPath)
        try {
            $hash = $sha.ComputeHash($fs)
        } finally {
            $fs.Dispose()
        }
        return ([BitConverter]::ToString($hash)).Replace('-', '').ToLowerInvariant()
    } finally {
        $sha.Dispose()
    }
}

# --- 1. Test-FileDoPath ------------------------------------------------------

function Test-FileDoPathNative([string]$FullPath, [string]$PathType) {
    switch ($PathType) {
        'Leaf'      { return [IO.File]::Exists($FullPath) }
        'Container' { return [IO.Directory]::Exists($FullPath) }
        default     { return ([IO.File]::Exists($FullPath) -or [IO.Directory]::Exists($FullPath)) }
    }
}

function Test-FileDoPath {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [ValidateSet('Any', 'Leaf', 'Container')][string]$PathType = 'Any'
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    try {
        if (Test-FileDoNonFsProviderPath $Path) {
            $statsReason = 'unsupported-target'
            $resNative = [bool](Test-Path -LiteralPath $Path -PathType $PathType)
            $statsOk = $true
            return $resNative
        }
        $full = ConvertTo-FileDoFullPath $Path
        if (Test-FileDoCliOperation 'exists') {
            $statsMode = 'filedo'
            $res = Invoke-FileDoJson -Operation 'exists' -Arguments @('exists', $full) -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data -or @($res.Json.data.paths).Count -eq 0) {
                throw "filedo exists failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $entry = $res.Json.data.paths[0]
            $statsOk = $true
            if (-not $entry.exists) { return $false }
            switch ($PathType) {
                'Leaf'      { return ([string]$entry.kind -eq 'file') }
                'Container' { return ([string]$entry.kind -eq 'folder') }
                default     { return [bool]$entry.exists }
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'exists' } else { '' }
        $out = Test-FileDoPathNative $full $PathType
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'exists' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $Path }
    }
}

# --- 2. Resolve-FileDoPath ---------------------------------------------------

function Resolve-FileDoPathNative([string]$FullPath, [bool]$AllowMissing) {
    $isFile = [IO.File]::Exists($FullPath)
    $isDir = [IO.Directory]::Exists($FullPath)
    if (-not $isFile -and -not $isDir) {
        if ($AllowMissing) { return $null }
        throw "Path not found: '$FullPath'."
    }
    try {
        $item = Get-Item -LiteralPath $FullPath -Force -ErrorAction Stop
        if ($item.PSObject.Properties['LinkTarget'] -and $item.LinkTarget) {
            $t = [string]@($item.LinkTarget)[0]
            if ([IO.Path]::IsPathRooted($t)) { return [IO.Path]::GetFullPath($t) }
            $parent = [IO.Path]::GetDirectoryName($FullPath.TrimEnd('\', '/'))
            return [IO.Path]::GetFullPath((Join-Path $parent $t))
        }
        if ($item.PSObject.Properties['Target'] -and $item.Target) {
            $t = [string]@($item.Target)[0]
            if ($t) {
                if ([IO.Path]::IsPathRooted($t)) { return [IO.Path]::GetFullPath($t) }
                $parent = [IO.Path]::GetDirectoryName($FullPath.TrimEnd('\', '/'))
                return [IO.Path]::GetFullPath((Join-Path $parent $t))
            }
        }
    } catch { }
    return [IO.Path]::GetFullPath($FullPath)
}

function Resolve-FileDoPath {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [switch]$AllowMissing
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    try {
        if (Test-FileDoNonFsProviderPath $Path) {
            $statsReason = 'unsupported-target'
            $rp = Resolve-Path -LiteralPath $Path -ErrorAction SilentlyContinue
            if ($null -eq $rp) {
                if ($AllowMissing) { $statsOk = $true; return $null }
                throw "Path not found: '$Path'."
            }
            $statsOk = $true
            return [string]@($rp)[0].Path
        }
        $full = ConvertTo-FileDoFullPath $Path
        if ((Test-FileDoCliOperation 'exists') -and (Test-FileDoCliOption -Name 'exists' -Option '--resolve')) {
            $statsMode = 'filedo'
            $res = Invoke-FileDoJson -Operation 'exists' -Arguments @('exists', $full, '--resolve') -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data -or @($res.Json.data.paths).Count -eq 0) {
                throw "filedo exists --resolve failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $entry = $res.Json.data.paths[0]
            if (-not $entry.exists) {
                if ($AllowMissing) {
                    $statsOk = $true
                    return $null
                }
                $statsExit = 11
                throw "Path not found: '$Path'."
            }
            $statsOk = $true
            if ($entry.finalPath) { return [string]$entry.finalPath }
            return [string]$entry.path
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'exists' -Option '--resolve' } else { '' }
        $out = Resolve-FileDoPathNative $full ([bool]$AllowMissing)
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'exists-resolve' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $Path }
    }
}

# --- 3. Test-FileDoPaths -----------------------------------------------------

function Test-FileDoPathsNative([string[]]$FullPaths, [bool]$Resolve) {
    $rows = New-Object System.Collections.Generic.List[object]
    $existing = 0
    $missing = 0
    foreach ($fp in $FullPaths) {
        if ([IO.File]::Exists($fp)) {
            $fi = New-Object IO.FileInfo $fp
            $final = if ($Resolve) { Resolve-FileDoPathNative $fp $true } else { '' }
            [void]$rows.Add([pscustomobject]@{
                path      = $fp
                exists    = $true
                kind      = 'file'
                sizeBytes = [int64]$fi.Length
                modTime   = $fi.LastWriteTime.ToString('o')
                finalPath = [string]$final
            })
            $existing++
        } elseif ([IO.Directory]::Exists($fp)) {
            $di = New-Object IO.DirectoryInfo $fp
            $final = if ($Resolve) { Resolve-FileDoPathNative $fp $true } else { '' }
            [void]$rows.Add([pscustomobject]@{
                path      = $fp
                exists    = $true
                kind      = 'folder'
                sizeBytes = [int64]0
                modTime   = $di.LastWriteTime.ToString('o')
                finalPath = [string]$final
            })
            $existing++
        } else {
            [void]$rows.Add([pscustomobject]@{
                path      = $fp
                exists    = $false
                kind      = 'none'
                sizeBytes = [int64]0
                modTime   = ''
                finalPath = ''
            })
            $missing++
        }
    }
    return [pscustomobject]@{
        allExist      = ($missing -eq 0)
        existingPaths = $existing
        missingPaths  = $missing
        paths         = @($rows.ToArray())
    }
}

function Test-FileDoPaths {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string[]]$Path,
        [switch]$Resolve,
        [switch]$UseItemsFrom
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $itemsFile = $null
    $fulls = @(foreach ($p in $Path) { ConvertTo-FileDoFullPath $p })
    try {
        if ($fulls.Count -eq 0) {
            $statsOk = $true
            return [pscustomobject]@{ allExist = $true; existingPaths = 0; missingPaths = 0; paths = @() }
        }
        if (Test-FileDoCliOperation 'exists') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('exists')
            $canItems = Test-FileDoCliOption -Name 'exists' -Option '--items-from'
            if (($UseItemsFrom -or $fulls.Count -gt 16) -and $canItems) {
                $itemsFile = [IO.Path]::Combine([IO.Path]::GetTempPath(), ('filedo-exists-' + [guid]::NewGuid().ToString('N') + '.txt'))
                [IO.File]::WriteAllLines($itemsFile, [string[]]$fulls, $global:FileDoCliUtf8NoBom)
                [void]$argsList.Add('--items-from')
                [void]$argsList.Add($itemsFile)
            } else {
                foreach ($fp in $fulls) { [void]$argsList.Add($fp) }
            }
            if ($Resolve -and (Test-FileDoCliOption -Name 'exists' -Option '--resolve')) {
                [void]$argsList.Add('--resolve')
            }
            $res = Invoke-FileDoJson -Operation 'exists' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo exists failed for batch of $($fulls.Count) path(s) (exit $($res.ExitCode)): $($res.Friction)"
            }
            $d = $res.Json.data
            $n = $res.Json.numbers
            $rows = @(foreach ($entry in $d.paths) {
                if (-not $entry) { continue }
                [pscustomobject]@{
                    path      = [string]$entry.path
                    exists    = [bool]$entry.exists
                    kind      = [string]$entry.kind
                    sizeBytes = if ($null -ne $entry.sizeBytes) { [int64]$entry.sizeBytes } else { [int64]0 }
                    modTime   = if ($entry.modTime) { Format-FileDoIsoTime $entry.modTime } else { '' }
                    finalPath = if ($entry.finalPath) { [string]$entry.finalPath } else { '' }
                }
            })
            $statsOk = $true
            return [pscustomobject]@{
                allExist      = [bool]$d.allExist
                existingPaths = if ($n -and $null -ne $n.existingPaths) { [int]$n.existingPaths } else { @($rows | Where-Object { $_.exists }).Count }
                missingPaths  = if ($n -and $null -ne $n.missingPaths) { [int]$n.missingPaths } else { @($rows | Where-Object { -not $_.exists }).Count }
                paths         = $rows
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'exists' } else { '' }
        $out = Test-FileDoPathsNative $fulls ([bool]$Resolve)
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($itemsFile -and [IO.File]::Exists($itemsFile)) {
            try { [IO.File]::Delete($itemsFile) } catch { }
        }
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'exists-batch' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $fulls.Count -Target ("count:" + $fulls.Count) }
    }
}

# --- 4. Read-FileDoText & 5. Read-FileDoLines --------------------------------

function Select-FileDoLineIndices([int]$Total, [string]$LinesSpec, [int]$Head, [int]$Tail) {
    if ($Total -le 0) { return [int[]]@() }
    if (-not [string]::IsNullOrWhiteSpace($LinesSpec)) {
        $indices = New-Object System.Collections.Generic.List[int]
        foreach ($part in $LinesSpec.Split(',')) {
            $tok = $part.Trim()
            if (-not $tok) { continue }
            if ($tok -match '^(\d+)-(\d+)$') {
                $from = [Math]::Max(1, [int]$Matches[1])
                $to = [Math]::Min($Total, [int]$Matches[2])
                for ($i = $from; $i -le $to; $i++) { [void]$indices.Add($i - 1) }
            } elseif ($tok -match '^(\d+)$') {
                $idx = [int]$Matches[1]
                if ($idx -ge 1 -and $idx -le $Total) { [void]$indices.Add($idx - 1) }
            }
        }
        return $indices.ToArray()
    }
    if ($Head -gt 0) {
        $count = [Math]::Min($Total, $Head)
        $out = New-Object int[] $count
        for ($i = 0; $i -lt $count; $i++) { $out[$i] = $i }
        return $out
    }
    if ($Tail -gt 0) {
        $start = [Math]::Max(0, $Total - $Tail)
        $count = $Total - $start
        $out = New-Object int[] $count
        for ($i = 0; $i -lt $count; $i++) { $out[$i] = $start + $i }
        return $out
    }
    $all = New-Object int[] $Total
    for ($i = 0; $i -lt $Total; $i++) { $all[$i] = $i }
    return $all
}

function Split-FileDoLinesWithEol([string]$RawText) {
    $lines = New-Object System.Collections.Generic.List[string]
    $eols = New-Object System.Collections.Generic.List[string]
    $pos = 0
    $len = $RawText.Length
    # One ordinal search per line: IndexOf with a string argument compares by culture and made this loop quadratic.
    $breaks = [char[]]@([char]13, [char]10)
    while ($pos -lt $len) {
        $at = $RawText.IndexOfAny($breaks, $pos)
        if ($at -lt 0) {
            [void]$lines.Add($RawText.Substring($pos))
            [void]$eols.Add('')
            break
        }
        [void]$lines.Add($RawText.Substring($pos, $at - $pos))
        if ($RawText[$at] -eq "`n") {
            [void]$eols.Add("`n")
            $pos = $at + 1
        } elseif (($at + 1) -lt $len -and $RawText[$at + 1] -eq "`n") {
            [void]$eols.Add("`r`n")
            $pos = $at + 2
        } else {
            [void]$eols.Add("`r")
            $pos = $at + 1
        }
    }
    return @{ Lines = $lines.ToArray(); Eols = $eols.ToArray() }
}

function Read-FileDoTextNative([string]$FullPath, [string]$LinesSpec, [int]$Head, [int]$Tail, [int64]$Offset, [string]$LengthSpec, [string]$Encoding, [string]$MaxBytes, [bool]$NormalizeEol, [bool]$AsObject) {
    if (-not [IO.File]::Exists($FullPath)) {
        throw "File not found: '$FullPath'."
    }
    $bytes = [IO.File]::ReadAllBytes($FullPath)
    $fileSize = [int64]$bytes.Length
    $maxLim = ConvertTo-FileDoSizeBytes $MaxBytes
    $hasRange = ($Offset -ge 0) -or (-not [string]::IsNullOrWhiteSpace($LengthSpec))
    if ($hasRange) {
        $start = if ($Offset -ge 0) { [int64]$Offset } else { [int64]0 }
        if ($start -gt $fileSize) { $start = $fileSize }
        $take = if (-not [string]::IsNullOrWhiteSpace($LengthSpec)) {
            $parsedLen = ConvertTo-FileDoSizeBytes $LengthSpec
            if ($parsedLen -lt 0) { $fileSize - $start } else { [Math]::Min($parsedLen, $fileSize - $start) }
        } else {
            $fileSize - $start
        }
        $slice = New-Object byte[] $take
        if ($take -gt 0) { [Array]::Copy($bytes, $start, $slice, 0, $take) }
        $bytes = $slice
    } elseif ($maxLim -ge 0 -and $bytes.Length -gt $maxLim) {
        throw "File '$FullPath' exceeds MaxBytes ($($bytes.Length) > $maxLim)."
    }

    $bom = $false
    $encName = 'utf-8'
    $bomLen = 0
    if (-not [string]::IsNullOrWhiteSpace($Encoding)) {
        $encObj = Get-FileDoEncodingObject $Encoding $false
        $encName = $Encoding.Trim().ToLowerInvariant()
        if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) { $bom = $true; $bomLen = 3 }
        elseif ($bytes.Length -ge 2 -and $bytes[0] -eq 0xFF -and $bytes[1] -eq 0xFE) { $bom = $true; $bomLen = 2 }
        elseif ($bytes.Length -ge 2 -and $bytes[0] -eq 0xFE -and $bytes[1] -eq 0xFF) { $bom = $true; $bomLen = 2 }
    } elseif ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
        $bom = $true; $bomLen = 3; $encName = 'utf-8'; $encObj = $global:FileDoCliUtf8NoBom
    } elseif ($bytes.Length -ge 2 -and $bytes[0] -eq 0xFF -and $bytes[1] -eq 0xFE) {
        $bom = $true; $bomLen = 2; $encName = 'utf-16le'; $encObj = New-Object System.Text.UnicodeEncoding($false, $false)
    } elseif ($bytes.Length -ge 2 -and $bytes[0] -eq 0xFE -and $bytes[1] -eq 0xFF) {
        $bom = $true; $bomLen = 2; $encName = 'utf-16be'; $encObj = New-Object System.Text.UnicodeEncoding($true, $false)
    } else {
        $encObj = $global:FileDoCliUtf8NoBom
    }
    $raw = if ($bytes.Length -gt $bomLen) { $encObj.GetString($bytes, $bomLen, $bytes.Length - $bomLen) } else { '' }
    if (-not $AsObject -and [string]::IsNullOrWhiteSpace($LinesSpec) -and $Head -le 0 -and $Tail -le 0) {
        if (-not $NormalizeEol) { return $raw }
        # Same text as joining the split lines: LF only, and no line break after the last line.
        $text = $raw.Replace("`r`n", "`n").Replace("`r", "`n")
        if ($text.Length -gt 0 -and $text[$text.Length - 1] -eq "`n") { return $text.Substring(0, $text.Length - 1) }
        return $text
    }
    $split = Split-FileDoLinesWithEol $raw
    $allLines = [string[]]$split.Lines
    $allEols = [string[]]$split.Eols
    $totalLines = $allLines.Count
    $crlfCount = @($allEols | Where-Object { $_ -eq "`r`n" }).Count
    $lfCount = @($allEols | Where-Object { $_ -eq "`n" }).Count
    $crCount = @($allEols | Where-Object { $_ -eq "`r" }).Count
    $lineEndings = if (($crlfCount -gt 0 -and $lfCount -gt 0) -or ($crlfCount -gt 0 -and $crCount -gt 0) -or ($lfCount -gt 0 -and $crCount -gt 0)) {
        'mixed'
    } elseif ($crlfCount -gt 0) {
        'crlf'
    } elseif ($lfCount -gt 0) {
        'lf'
    } elseif ($crCount -gt 0) {
        'cr'
    } else {
        'none'
    }

    $selIdx = Select-FileDoLineIndices $totalLines $LinesSpec $Head $Tail
    $selLines = New-Object System.Collections.Generic.List[string]
    $sb = New-Object System.Text.StringBuilder
    for ($k = 0; $k -lt $selIdx.Length; $k++) {
        $i = $selIdx[$k]
        [void]$selLines.Add($allLines[$i])
        [void]$sb.Append($allLines[$i])
        if ($NormalizeEol) {
            if ($k -lt ($selIdx.Length - 1)) { [void]$sb.Append("`n") }
        } else {
            [void]$sb.Append($allEols[$i])
        }
    }
    $outText = $sb.ToString()
    $truncated = ($selIdx.Length -lt $totalLines)
    $startLine = if ($selIdx.Length -gt 0) { $selIdx[0] + 1 } else { 0 }
    $endLine = if ($selIdx.Length -gt 0) { $selIdx[$selIdx.Length - 1] + 1 } else { 0 }
    if (-not $AsObject) { return $outText }
    return [pscustomobject]@{
        path          = $FullPath
        text          = $outText
        lines         = @($selLines.ToArray())
        encoding      = $encName
        bom           = $bom
        lineEndings   = $lineEndings
        totalLines    = $totalLines
        selectedLines = $selIdx.Length
        startLine     = $startLine
        endLine       = $endLine
        sizeBytes     = $fileSize
        truncated     = $truncated
    }
}

function Read-FileDoText {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [string]$Lines = '',
        [int]$Head = 0,
        [int]$Tail = 0,
        [int64]$Offset = -1,
        [string]$Length = '',
        [string]$Encoding = '',
        [string]$MaxBytes = '',
        [switch]$NormalizeEol,
        [switch]$AsObject
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $full = ConvertTo-FileDoFullPath $Path
    try {
        if (Test-FileDoCliOperation 'read-text') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('read-text')
            [void]$argsList.Add($full)
            if (-not [string]::IsNullOrWhiteSpace($Lines) -and (Test-FileDoCliOption -Name 'read-text' -Option '--lines')) {
                [void]$argsList.Add('--lines'); [void]$argsList.Add($Lines)
            }
            if ($Head -gt 0 -and (Test-FileDoCliOption -Name 'read-text' -Option '--head')) {
                [void]$argsList.Add('--head'); [void]$argsList.Add([string]$Head)
            }
            if ($Tail -gt 0 -and (Test-FileDoCliOption -Name 'read-text' -Option '--tail')) {
                [void]$argsList.Add('--tail'); [void]$argsList.Add([string]$Tail)
            }
            if ($Offset -ge 0 -and (Test-FileDoCliOption -Name 'read-text' -Option '--offset')) {
                [void]$argsList.Add('--offset'); [void]$argsList.Add([string]$Offset)
            }
            if (-not [string]::IsNullOrWhiteSpace($Length) -and (Test-FileDoCliOption -Name 'read-text' -Option '--length')) {
                [void]$argsList.Add('--length'); [void]$argsList.Add($Length)
            }
            if (-not [string]::IsNullOrWhiteSpace($Encoding) -and (Test-FileDoCliOption -Name 'read-text' -Option '--encoding')) {
                [void]$argsList.Add('--encoding'); [void]$argsList.Add($Encoding)
            }
            if (-not [string]::IsNullOrWhiteSpace($MaxBytes) -and (Test-FileDoCliOption -Name 'read-text' -Option '--max-bytes')) {
                [void]$argsList.Add('--max-bytes'); [void]$argsList.Add($MaxBytes)
            }
            if (-not $NormalizeEol -and (Test-FileDoCliOption -Name 'read-text' -Option '--keep-eol')) {
                [void]$argsList.Add('--keep-eol')
            }
            $res = Invoke-FileDoJson -Operation 'read-text' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo read-text failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $d = $res.Json.data
            $statsOk = $true
            if (-not $AsObject) { return [string]$d.text }
            $encName = if ($d.encoding -and $d.encoding.name) { [string]$d.encoding.name } elseif ($d.outputEncoding) { [string]$d.outputEncoding } else { '' }
            $encBom = if ($d.encoding -and $null -ne $d.encoding.bom) { [bool]$d.encoding.bom } else { $false }
            return [pscustomobject]@{
                path          = [string]$d.path
                text          = [string]$d.text
                lines         = if ($d.lines) { @($d.lines | ForEach-Object { [string]$_ }) } else { @() }
                encoding      = $encName
                bom           = $encBom
                lineEndings   = [string]$d.lineEndings
                totalLines    = if ($null -ne $d.totalLines) { [int]$d.totalLines } else { 0 }
                selectedLines = if ($null -ne $d.selectedLines) { [int]$d.selectedLines } else { 0 }
                startLine     = if ($null -ne $d.startLine) { [int]$d.startLine } else { 0 }
                endLine       = if ($null -ne $d.endLine) { [int]$d.endLine } else { 0 }
                sizeBytes     = if ($null -ne $d.sizeBytes) { [int64]$d.sizeBytes } else { [int64]0 }
                truncated     = [bool]$d.truncated
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'read-text' } else { '' }
        $out = Read-FileDoTextNative $full $Lines $Head $Tail $Offset $Length $Encoding $MaxBytes ([bool]$NormalizeEol) ([bool]$AsObject)
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'read-text' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $full }
    }
}

function Read-FileDoLinesNative([string]$FullPath, [string]$LinesSpec, [int]$Head, [int]$Tail, [string]$Encoding, [string]$MaxBytes) {
    if ([string]::IsNullOrWhiteSpace($LinesSpec) -and $Head -le 0 -and $Tail -le 0) {
        $raw = Read-FileDoTextNative $FullPath '' 0 0 -1 '' $Encoding $MaxBytes $false $false
        $list = New-Object System.Collections.Generic.List[string]
        $sr = New-Object System.IO.StringReader($raw)
        try {
            while ($null -ne ($ln = $sr.ReadLine())) { [void]$list.Add($ln) }
        } finally {
            $sr.Dispose()
        }
        return [string[]]$list.ToArray()
    }
    $obj = Read-FileDoTextNative $FullPath $LinesSpec $Head $Tail -1 '' $Encoding $MaxBytes $true $true
    return [string[]]@($obj.lines)
}

function Read-FileDoLines {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [string]$Lines = '',
        [int]$Head = 0,
        [int]$Tail = 0,
        [string]$Encoding = '',
        [string]$MaxBytes = ''
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 0
    $full = ConvertTo-FileDoFullPath $Path
    try {
        if (Test-FileDoCliOperation 'read-text') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('read-text')
            [void]$argsList.Add($full)
            if (Test-FileDoCliOption -Name 'read-text' -Option '--only') {
                [void]$argsList.Add('--only'); [void]$argsList.Add('lines')
            }
            if (-not [string]::IsNullOrWhiteSpace($Lines) -and (Test-FileDoCliOption -Name 'read-text' -Option '--lines')) {
                [void]$argsList.Add('--lines'); [void]$argsList.Add($Lines)
            }
            if ($Head -gt 0 -and (Test-FileDoCliOption -Name 'read-text' -Option '--head')) {
                [void]$argsList.Add('--head'); [void]$argsList.Add([string]$Head)
            }
            if ($Tail -gt 0 -and (Test-FileDoCliOption -Name 'read-text' -Option '--tail')) {
                [void]$argsList.Add('--tail'); [void]$argsList.Add([string]$Tail)
            }
            if (-not [string]::IsNullOrWhiteSpace($Encoding) -and (Test-FileDoCliOption -Name 'read-text' -Option '--encoding')) {
                [void]$argsList.Add('--encoding'); [void]$argsList.Add($Encoding)
            }
            if (-not [string]::IsNullOrWhiteSpace($MaxBytes) -and (Test-FileDoCliOption -Name 'read-text' -Option '--max-bytes')) {
                [void]$argsList.Add('--max-bytes'); [void]$argsList.Add($MaxBytes)
            }
            $res = Invoke-FileDoJson -Operation 'read-text' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo read-text --only lines failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $outLines = if ($res.Json.data.lines) { [string[]]@($res.Json.data.lines | ForEach-Object { [string]$_ }) } else { [string[]]@() }
            $statsCount = $outLines.Count
            $statsOk = $true
            return $outLines
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'read-text' } else { '' }
        $outLines = Read-FileDoLinesNative $full $Lines $Head $Tail $Encoding $MaxBytes
        $statsCount = $outLines.Count
        $statsOk = $true
        return $outLines
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'read-text-lines' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target $full }
    }
}

# --- 5b. Read-FileDoTexts ----------------------------------------------------

function Read-FileDoTextsNative([string[]]$FullPaths, [string]$Encoding, [string]$MaxBytes, [bool]$NormalizeEol, [bool]$AllowMissing) {
    $result = New-Object 'System.Collections.Generic.Dictionary[string, string]' ([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($fp in $FullPaths) {
        if ($AllowMissing -and -not [IO.File]::Exists($fp)) { continue }
        $result[$fp] = Read-FileDoTextNative $fp '' 0 0 -1 '' $Encoding $MaxBytes $NormalizeEol $false
    }
    return $result
}

function Invoke-FileDoReadTextChunk([string[]]$ChunkPaths, [int64]$ChunkBytes, [string]$Encoding, [bool]$NormalizeEol, [bool]$AllowMissing) {
    $itemsFile = [IO.Path]::Combine([IO.Path]::GetTempPath(), ('filedo-readtexts-' + [guid]::NewGuid().ToString('N') + '.txt'))
    try {
        [IO.File]::WriteAllLines($itemsFile, $ChunkPaths, $global:FileDoCliUtf8NoBom)
        $argsList = New-Object System.Collections.Generic.List[string]
        [void]$argsList.Add('read-text')
        [void]$argsList.Add('--items-from')
        [void]$argsList.Add($itemsFile)
        if (Test-FileDoCliOption -Name 'read-text' -Option '--only') {
            [void]$argsList.Add('--only'); [void]$argsList.Add('text')
        }
        if (-not $NormalizeEol -and (Test-FileDoCliOption -Name 'read-text' -Option '--keep-eol')) {
            [void]$argsList.Add('--keep-eol')
        }
        if ($AllowMissing -and (Test-FileDoCliOption -Name 'read-text' -Option '--if-exists')) {
            [void]$argsList.Add('--if-exists')
        }
        if (-not [string]::IsNullOrWhiteSpace($Encoding) -and (Test-FileDoCliOption -Name 'read-text' -Option '--encoding')) {
            [void]$argsList.Add('--encoding'); [void]$argsList.Add($Encoding)
        }
        if (Test-FileDoCliOption -Name 'read-text' -Option '--max-bytes') {
            # --max-bytes applies to total UTF-8 output across the chunk; allow 3x raw bytes + 1 MiB headroom (min 2 MiB).
            $chunkLimitBytes = [Math]::Max([int64]($ChunkBytes * 3 + 1048576), [int64]2097152)
            [void]$argsList.Add('--max-bytes'); [void]$argsList.Add([string]$chunkLimitBytes)
        }
        return Invoke-FileDoJson -Operation 'read-text' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
    } finally {
        if ($itemsFile -and [IO.File]::Exists($itemsFile)) {
            try { [IO.File]::Delete($itemsFile) } catch { }
        }
    }
}

function Read-FileDoTexts {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][AllowEmptyCollection()][string[]]$Path,
        [string]$MaxBytes = '',
        [string]$Encoding = '',
        [switch]$NormalizeEol,
        [switch]$AllowMissing
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $result = New-Object 'System.Collections.Generic.Dictionary[string, string]' ([System.StringComparer]::OrdinalIgnoreCase)
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    $uniqueFulls = New-Object System.Collections.Generic.List[string]
    foreach ($p in $Path) {
        if ([string]::IsNullOrWhiteSpace($p)) { continue }
        $fp = ConvertTo-FileDoFullPath $p
        if ($seen.Add($fp)) { [void]$uniqueFulls.Add($fp) }
    }
    try {
        if ($uniqueFulls.Count -eq 0) {
            $statsOk = $true
            return $result
        }
        $canBatch = (Test-FileDoCliOperation 'read-text') -and
            (Test-FileDoCliOption -Name 'read-text' -Option '--items-from') -and
            ((-not $AllowMissing) -or (Test-FileDoCliOption -Name 'read-text' -Option '--if-exists'))
        if ($canBatch) {
            $statsMode = 'filedo'
            $perFileMaxLim = ConvertTo-FileDoSizeBytes $MaxBytes
            $isPs51 = ($PSVersionTable.PSVersion.Major -lt 6)
            $chunkMaxFiles = 250
            # Keep Windows PowerShell 5.1 JSON responses well below JavaScriptSerializer.MaxJsonLength (2 MiB).
            $chunkMaxRawBytes = if ($isPs51) { [int64]524288 } else { [int64]8388608 }
            $chunk = New-Object System.Collections.Generic.List[string]
            $chunkBytes = [int64]0
            $nativeOversize = New-Object System.Collections.Generic.List[string]

            $chunks = New-Object System.Collections.Generic.List[object]
            foreach ($fp in $uniqueFulls) {
                $exists = $false
                $len = [int64]0
                try {
                    $fi = New-Object IO.FileInfo $fp
                    if ($fi.Exists) {
                        $exists = $true
                        $len = [int64]$fi.Length
                    }
                } catch [IO.FileNotFoundException] {
                    $exists = $false
                }
                if (-not $exists) {
                    if ($AllowMissing) { continue }
                    throw "File not found: '$fp'."
                }
                if ($perFileMaxLim -ge 0 -and $len -gt $perFileMaxLim) {
                    throw "File '$fp' exceeds MaxBytes ($len > $perFileMaxLim)."
                }
                if ($isPs51 -and $len -gt $chunkMaxRawBytes) {
                    [void]$nativeOversize.Add($fp)
                    continue
                }
                if ($chunk.Count -ge $chunkMaxFiles -or ($chunk.Count -gt 0 -and ($chunkBytes + $len) -gt $chunkMaxRawBytes)) {
                    [void]$chunks.Add([pscustomobject]@{ Paths = $chunk.ToArray(); Bytes = $chunkBytes })
                    $chunk.Clear()
                    $chunkBytes = [int64]0
                }
                [void]$chunk.Add($fp)
                $chunkBytes += $len
            }
            if ($chunk.Count -gt 0) {
                [void]$chunks.Add([pscustomobject]@{ Paths = $chunk.ToArray(); Bytes = $chunkBytes })
            }

            foreach ($c in $chunks) {
                $res = Invoke-FileDoReadTextChunk -ChunkPaths $c.Paths -ChunkBytes $c.Bytes -Encoding $Encoding -NormalizeEol ([bool]$NormalizeEol) -AllowMissing ([bool]$AllowMissing)
                $statsExit = $res.ExitCode
                if (-not $res.Ok -or -not $res.Json.data) {
                    throw "filedo read-text --items-from failed for batch of $($c.Paths.Count) file(s) (exit $($res.ExitCode)): $($res.Friction)"
                }
                $d = $res.Json.data
                $parts = if ($null -ne $d.PSObject.Properties['parts'] -and $null -ne $d.parts) {
                    @($d.parts)
                } else {
                    @($d)
                }
                foreach ($part in $parts) {
                    if ($null -eq $part) { continue }
                    if ($AllowMissing -and ($part.status -eq 'missing' -or ($null -ne $part.PSObject.Properties['exists'] -and -not [bool]$part.exists))) {
                        continue
                    }
                    if ($part.path) {
                        $result[[IO.Path]::GetFullPath([string]$part.path)] = [string]$part.text
                    }
                }
            }
            foreach ($fp in $nativeOversize) {
                if ($AllowMissing -and -not [IO.File]::Exists($fp)) { continue }
                $result[$fp] = Read-FileDoTextNative $fp '' 0 0 -1 '' $Encoding $MaxBytes ([bool]$NormalizeEol) $false
            }
            $statsOk = $true
            return $result
        }
        $statsReason = if ($null -ne $statsTimer) {
            if (Test-FileDoCliOperation 'read-text') {
                Get-FileDoFallbackReason -Operation 'read-text' -Option '--items-from'
            } else {
                Get-FileDoFallbackReason -Operation 'read-text'
            }
        } else { '' }
        $out = Read-FileDoTextsNative $uniqueFulls.ToArray() $Encoding $MaxBytes ([bool]$NormalizeEol) ([bool]$AllowMissing)
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'read-text-batch' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $uniqueFulls.Count -Target ("count:" + $uniqueFulls.Count) }
    }
}

# --- 6. Write-FileDoText & 7. Add-FileDoText ---------------------------------

# Many whole UTF-8 files in one `write-text --writes-from` run (FMSWIN-1621): $Items maps path -> text. Existing files are
# replaced, the parent folders must exist. Chunked to stay under the manifest limit of 64 MiB.
function Write-FileDoTexts {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][System.Collections.IDictionary]$Items,
        [switch]$Bom
    )
    Set-StrictMode -Off
    if ($Items.Count -eq 0) { return }
    $paths = @($Items.Keys)
    if (-not ((Test-FileDoCliOperation 'write-text') -and (Test-FileDoCliOption -Name 'write-text' -Option '--writes-from'))) {
        foreach ($p in $paths) { [void](Write-FileDoTextNative (ConvertTo-FileDoFullPath $p) ([string]$Items[$p]) $true 'utf-8' ([bool]$Bom)) }
        return
    }
    $manifest = [IO.Path]::Combine([IO.Path]::GetTempPath(), ('filedo-writetexts-' + [guid]::NewGuid().ToString('N') + '.jsonl'))
    try {
        $lines = New-Object System.Collections.Generic.List[string]
        $chars = 0
        for ($i = 0; $i -lt $paths.Count; $i++) {
            $text = [string]$Items[$paths[$i]]
            [void]$lines.Add((ConvertTo-Json -Compress -InputObject @{ path = (ConvertTo-FileDoFullPath $paths[$i]); text = $text }))
            $chars += $text.Length
            if ($chars -lt 8388608 -and $i -lt ($paths.Count - 1)) { continue }
            [IO.File]::WriteAllLines($manifest, $lines, $global:FileDoCliUtf8NoBom)
            $argsList = @('write-text', '--writes-from', $manifest, '--replace', '--encoding', 'utf-8', '--no-flush')
            if ($Bom) { $argsList += '--bom' }
            $res = Invoke-FileDoJson -Operation 'write-text' -Arguments $argsList -AllowExitCodes @(0) -NoStats
            if (-not $res.Ok) { throw "filedo write-text --writes-from failed for $($lines.Count) file(s) (exit $($res.ExitCode)): $($res.Friction)" }
            $lines.Clear()
            $chars = 0
        }
    } finally {
        if ([IO.File]::Exists($manifest)) { [IO.File]::Delete($manifest) }
    }
}

function Write-FileDoTextNative([string]$FullPath, [string]$Text, [bool]$Replace, [string]$Encoding, [bool]$Bom) {
    $existed = [IO.File]::Exists($FullPath)
    if ($existed -and -not $Replace) {
        throw "File already exists: '$FullPath' (pass -Replace to overwrite)."
    }
    $encObj = Get-FileDoEncodingObject $Encoding $Bom
    $preamble = $encObj.GetPreamble()
    $bodyBytes = $encObj.GetBytes($Text)
    $allBytes = New-Object byte[] ($preamble.Length + $bodyBytes.Length)
    if ($preamble.Length -gt 0) { [Array]::Copy($preamble, 0, $allBytes, 0, $preamble.Length) }
    if ($bodyBytes.Length -gt 0) { [Array]::Copy($bodyBytes, 0, $allBytes, $preamble.Length, $bodyBytes.Length) }
    $tmp = "$FullPath.$PID.$([guid]::NewGuid().ToString('N').Substring(0, 8)).tmp"
    [IO.File]::WriteAllBytes($tmp, $allBytes)
    try {
        if ($existed) {
            [IO.File]::Replace($tmp, $FullPath, [NullString]::Value)
        } else {
            [IO.File]::Move($tmp, $FullPath)
        }
    } finally {
        if ([IO.File]::Exists($tmp)) { try { [IO.File]::Delete($tmp) } catch { } }
    }
    $sha = Get-FileDoSha256OfFileNative $FullPath
    return [pscustomobject]@{
        path         = $FullPath
        bytesWritten = [int64]$allBytes.Length
        sizeBytes    = [int64]$allBytes.Length
        created      = (-not $existed)
        replaced     = $existed
        appended     = $false
        encoding     = if ([string]::IsNullOrWhiteSpace($Encoding)) { 'utf-8' } else { $Encoding.Trim().ToLowerInvariant() }
        bom          = $Bom
        sha256       = $sha
    }
}

function Write-FileDoText {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][AllowEmptyString()][string]$Text,
        [switch]$Replace,
        [string]$Encoding = 'utf-8',
        [switch]$Bom,
        [string]$RetryLocked = ''
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $full = ConvertTo-FileDoFullPath $Path
    try {
        $parent = [IO.Path]::GetDirectoryName($full.TrimEnd('\', '/'))
        if ($parent -and -not [IO.Directory]::Exists($parent)) {
            [void][IO.Directory]::CreateDirectory($parent)
        }
        if ((Test-FileDoCliOperation 'write-text') -and (Test-FileDoCliOption -Name 'write-text' -Option '--stdin')) {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('write-text')
            [void]$argsList.Add($full)
            [void]$argsList.Add('--stdin')
            if ($Replace -and (Test-FileDoCliOption -Name 'write-text' -Option '--replace')) {
                [void]$argsList.Add('--replace')
            }
            if (-not [string]::IsNullOrWhiteSpace($Encoding) -and (Test-FileDoCliOption -Name 'write-text' -Option '--encoding')) {
                [void]$argsList.Add('--encoding'); [void]$argsList.Add($Encoding)
            }
            if ($Bom -and (Test-FileDoCliOption -Name 'write-text' -Option '--bom')) {
                [void]$argsList.Add('--bom')
            }
            if (-not [string]::IsNullOrWhiteSpace($RetryLocked) -and (Test-FileDoCliOption -Name 'write-text' -Option '--retry-locked')) {
                [void]$argsList.Add('--retry-locked'); [void]$argsList.Add($RetryLocked)
            }
            $stdinBytes = $global:FileDoCliUtf8NoBom.GetBytes($Text)
            $res = Invoke-FileDoJsonWithStdin -Operation 'write-text' -Arguments $argsList.ToArray() -StdinBytes $stdinBytes -AllowExitCodes @(0)
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo write-text failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $d = $res.Json.data
            $statsOk = $true
            return [pscustomobject]@{
                path         = [string]$d.path
                bytesWritten = [int64]$d.bytesWritten
                sizeBytes    = [int64]$d.sizeBytes
                created      = [bool]$d.created
                replaced     = [bool]$d.replaced
                appended     = [bool]$d.appended
                encoding     = [string]$d.encoding
                bom          = [bool]$d.bom
                sha256       = [string]$d.sha256
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'write-text' -Option '--stdin' } else { '' }
        $out = Write-FileDoTextNative $full $Text ([bool]$Replace) $Encoding ([bool]$Bom)
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'write-text' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $full }
    }
}

function Add-FileDoTextNative([string]$FullPath, [string]$Text, [string]$Encoding) {
    $existed = [IO.File]::Exists($FullPath)
    $encObj = Get-FileDoEncodingObject $Encoding $false
    $bodyBytes = $encObj.GetBytes($Text)
    $fs = New-Object IO.FileStream($FullPath, [IO.FileMode]::Append, [IO.FileAccess]::Write, [IO.FileShare]::Read)
    try {
        if ($bodyBytes.Length -gt 0) { $fs.Write($bodyBytes, 0, $bodyBytes.Length) }
        $fs.Flush()
    } finally {
        $fs.Dispose()
    }
    $fi = New-Object IO.FileInfo $FullPath
    $sha = Get-FileDoSha256OfFileNative $FullPath
    return [pscustomobject]@{
        path         = $FullPath
        bytesWritten = [int64]$bodyBytes.Length
        sizeBytes    = [int64]$fi.Length
        created      = (-not $existed)
        replaced     = $false
        appended     = $true
        encoding     = if ([string]::IsNullOrWhiteSpace($Encoding)) { 'utf-8' } else { $Encoding.Trim().ToLowerInvariant() }
        bom          = $false
        sha256       = $sha
    }
}

function Add-FileDoText {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][AllowEmptyString()][string]$Text,
        [string]$Encoding = 'utf-8',
        [string]$RetryLocked = ''
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $full = ConvertTo-FileDoFullPath $Path
    try {
        $parent = [IO.Path]::GetDirectoryName($full.TrimEnd('\', '/'))
        if ($parent -and -not [IO.Directory]::Exists($parent)) {
            [void][IO.Directory]::CreateDirectory($parent)
        }
        if ((Test-FileDoCliOperation 'write-text') -and (Test-FileDoCliOption -Name 'write-text' -Option '--append') -and (Test-FileDoCliOption -Name 'write-text' -Option '--stdin')) {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('write-text')
            [void]$argsList.Add($full)
            [void]$argsList.Add('--stdin')
            [void]$argsList.Add('--append')
            if (-not [string]::IsNullOrWhiteSpace($Encoding) -and (Test-FileDoCliOption -Name 'write-text' -Option '--encoding')) {
                [void]$argsList.Add('--encoding'); [void]$argsList.Add($Encoding)
            }
            if (-not [string]::IsNullOrWhiteSpace($RetryLocked) -and (Test-FileDoCliOption -Name 'write-text' -Option '--retry-locked')) {
                [void]$argsList.Add('--retry-locked'); [void]$argsList.Add($RetryLocked)
            }
            $stdinBytes = $global:FileDoCliUtf8NoBom.GetBytes($Text)
            $res = Invoke-FileDoJsonWithStdin -Operation 'write-text' -Arguments $argsList.ToArray() -StdinBytes $stdinBytes -AllowExitCodes @(0)
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo write-text --append failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $d = $res.Json.data
            $statsOk = $true
            return [pscustomobject]@{
                path         = [string]$d.path
                bytesWritten = [int64]$d.bytesWritten
                sizeBytes    = [int64]$d.sizeBytes
                created      = [bool]$d.created
                replaced     = [bool]$d.replaced
                appended     = [bool]$d.appended
                encoding     = [string]$d.encoding
                bom          = [bool]$d.bom
                sha256       = [string]$d.sha256
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'write-text' -Option '--append' } else { '' }
        $out = Add-FileDoTextNative $full $Text $Encoding
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'write-text-append' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $full }
    }
}

# --- 8. Test-FileDoData, 9. Get-FileDoData, 10. Add-FileDoDataRecord, 11. Set-FileDoDataPatch

function Resolve-FileDoDataFormat([string]$FullPath, [string]$Format) {
    if (-not [string]::IsNullOrWhiteSpace($Format)) { return $Format.Trim().ToLowerInvariant() }
    $ext = [IO.Path]::GetExtension($FullPath).ToLowerInvariant()
    switch ($ext) {
        '.json'  { return 'json' }
        '.jsonl' { return 'jsonl' }
        '.ndjson'{ return 'jsonl' }
        '.xml'   { return 'xml' }
        '.ini'   { return 'ini' }
        '.csv'   { return 'csv' }
        default  { return 'json' }
    }
}

function Parse-FileDoDataSegments([string]$PathExpr) {
    $segs = New-Object System.Collections.Generic.List[object]
    if ([string]::IsNullOrWhiteSpace($PathExpr)) { return @() }
    $matches = [regex]::Matches($PathExpr, '([^\.\[\]]+)|\[(\d+)\]')
    foreach ($m in $matches) {
        if ($m.Groups[2].Success) {
            [void]$segs.Add(@{ Kind = 'index'; Value = [int]$m.Groups[2].Value })
        } else {
            [void]$segs.Add(@{ Kind = 'key'; Value = $m.Groups[1].Value })
        }
    }
    return $segs.ToArray()
}

function Get-FileDoObjectMemberValue($Obj, [string]$Key, [ref]$Found, [ref]$Available) {
    $Found.Value = $false
    $Available.Value = @()
    if ($null -eq $Obj) { return $null }
    if ($Obj -is [System.Collections.IDictionary]) {
        $Available.Value = @($Obj.Keys | ForEach-Object { [string]$_ })
        if ($Obj.Contains($Key)) {
            $Found.Value = $true
            return $Obj[$Key]
        }
        return $null
    }
    if ($Obj -is [System.Xml.XmlNode]) {
        $kids = New-Object System.Collections.Generic.List[string]
        if ($Obj.Attributes) {
            foreach ($a in $Obj.Attributes) {
                [void]$kids.Add("@$($a.Name)")
                if ($Key -eq "@$($a.Name)") {
                    $Found.Value = $true
                    return $a.Value
                }
            }
        }
        $childMatches = New-Object System.Collections.Generic.List[object]
        foreach ($c in $Obj.ChildNodes) {
            if ($c.NodeType -eq [System.Xml.XmlNodeType]::Element) {
                if (-not $kids.Contains($c.Name)) { [void]$kids.Add($c.Name) }
                if ($c.Name -eq $Key) { [void]$childMatches.Add($c) }
            }
        }
        $Available.Value = $kids.ToArray()
        if ($childMatches.Count -eq 1) { $Found.Value = $true; return $childMatches[0] }
        if ($childMatches.Count -gt 1) { $Found.Value = $true; return $childMatches.ToArray() }
        return $null
    }
    if ($Obj.PSObject -and $Obj.PSObject.Properties) {
        $Available.Value = @($Obj.PSObject.Properties | ForEach-Object { $_.Name })
        $prop = $Obj.PSObject.Properties[$Key]
        if ($null -ne $prop) {
            $Found.Value = $true
            return $prop.Value
        }
    }
    return $null
}

function ConvertTo-FileDoXmlValue($Node) {
    if ($Node -isnot [System.Xml.XmlNode]) { return $Node }
    if ($Node.NodeType -eq [System.Xml.XmlNodeType]::Document) {
        $ht = [ordered]@{}
        if ($Node.DocumentElement) { $ht[$Node.DocumentElement.Name] = ConvertTo-FileDoXmlValue $Node.DocumentElement }
        return [pscustomobject]$ht
    }
    $ht = [ordered]@{}
    $hasAttr = ($Node.Attributes -and $Node.Attributes.Count -gt 0)
    $hasElem = $false
    foreach ($c in $Node.ChildNodes) {
        if ($c.NodeType -eq [System.Xml.XmlNodeType]::Element) { $hasElem = $true; break }
    }
    if (-not $hasAttr -and -not $hasElem) { return $Node.InnerText }
    if ($hasAttr) {
        foreach ($a in $Node.Attributes) { $ht["@$($a.Name)"] = $a.Value }
    }
    if ($hasElem) {
        foreach ($c in $Node.ChildNodes) {
            if ($c.NodeType -eq [System.Xml.XmlNodeType]::Element) {
                $val = ConvertTo-FileDoXmlValue $c
                if ($ht.Contains($c.Name)) {
                    if ($ht[$c.Name] -is [System.Collections.IList]) {
                        [void]$ht[$c.Name].Add($val)
                    } else {
                        $list = New-Object System.Collections.Generic.List[object]
                        [void]$list.Add($ht[$c.Name])
                        [void]$list.Add($val)
                        $ht[$c.Name] = $list
                    }
                } else {
                    $ht[$c.Name] = $val
                }
            }
        }
    } elseif ($Node.InnerText) {
        $ht['#text'] = $Node.InnerText
    }
    return [pscustomobject]$ht
}

function Read-FileDoIniNative([string]$Text) {
    $root = [ordered]@{}
    $section = ''
    foreach ($rawLine in ($Text -split "`r?`n")) {
        $line = $rawLine.Trim()
        if (-not $line -or $line.StartsWith(';') -or $line.StartsWith('#')) { continue }
        if ($line -match '^\[(.+)\]$') {
            $section = $Matches[1].Trim()
            if (-not $root.Contains($section)) { $root[$section] = [ordered]@{} }
            continue
        }
        $eq = $line.IndexOf('=')
        if ($eq -gt 0) {
            $k = $line.Substring(0, $eq).Trim()
            $v = $line.Substring($eq + 1).Trim()
            if ($section) {
                $root[$section][$k] = $v
            } else {
                $root[$k] = $v
            }
        }
    }
    return $root
}

function Read-FileDoDataRawNative([string]$FullPath, [string]$Format, [string]$Encoding, [string]$Delimiter, [bool]$NoHeader) {
    $encObj = Get-FileDoEncodingObject $Encoding $false
    $bytes = [IO.File]::ReadAllBytes($FullPath)
    $bom = $false
    $bomLen = 0
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) { $bom = $true; $bomLen = 3 }
    elseif ($bytes.Length -ge 2 -and $bytes[0] -eq 0xFF -and $bytes[1] -eq 0xFE) { $bom = $true; $bomLen = 2 }
    elseif ($bytes.Length -ge 2 -and $bytes[0] -eq 0xFE -and $bytes[1] -eq 0xFF) { $bom = $true; $bomLen = 2 }
    $text = if ($bytes.Length -gt $bomLen) { $encObj.GetString($bytes, $bomLen, $bytes.Length - $bomLen) } else { '' }
    $fmt = Resolve-FileDoDataFormat $FullPath $Format
    return @{ Format = $fmt; Text = $text; Bom = $bom; Encoding = if ($Encoding) { $Encoding.Trim().ToLowerInvariant() } else { 'utf-8' } }
}

function Test-FileDoDataNative([string]$FullPath, [string]$Format, [string]$Encoding, [string]$Delimiter, [bool]$NoHeader) {
    if (-not [IO.File]::Exists($FullPath)) {
        throw "File not found: '$FullPath'."
    }
    $raw = Read-FileDoDataRawNative $FullPath $Format $Encoding $Delimiter $NoHeader
    $fmt = $raw.Format
    try {
        switch ($fmt) {
            'json' {
                $null = $raw.Text | ConvertFrom-Json
            }
            'jsonl' {
                $lineNo = 0
                foreach ($line in ($raw.Text -split "`r?`n")) {
                    $lineNo++
                    if (-not $line.Trim()) { continue }
                    try {
                        $null = $line | ConvertFrom-Json
                    } catch {
                        return [pscustomobject]@{
                            valid = $false; format = $fmt; path = $FullPath; encoding = $raw.Encoding; bom = $raw.Bom
                            line = $lineNo; column = 0; error = $_.Exception.Message; exitCode = 1
                        }
                    }
                }
            }
            'xml' {
                $xd = New-Object System.Xml.XmlDocument
                $xd.LoadXml($raw.Text)
            }
            'ini' {
                $null = Read-FileDoIniNative $raw.Text
            }
            'csv' {
                $delim = if ($Delimiter -eq 'tab') { "`t" } elseif ($Delimiter) { $Delimiter[0] } else { ',' }
                $null = ConvertFrom-Csv -InputObject $raw.Text -Delimiter $delim
            }
        }
        return [pscustomobject]@{
            valid = $true; format = $fmt; path = $FullPath; encoding = $raw.Encoding; bom = $raw.Bom
            line = 0; column = 0; error = ''; exitCode = 0
        }
    } catch {
        return [pscustomobject]@{
            valid = $false; format = $fmt; path = $FullPath; encoding = $raw.Encoding; bom = $raw.Bom
            line = 0; column = 0; error = $_.Exception.Message; exitCode = 1
        }
    }
}

function Test-FileDoData {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [ValidateSet('', 'json', 'jsonl', 'xml', 'ini', 'csv')][string]$Format = '',
        [string]$Encoding = '',
        [string]$Delimiter = '',
        [switch]$NoHeader
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $full = ConvertTo-FileDoFullPath $Path
    try {
        if (Test-FileDoCliOperation 'data validate') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('data'); [void]$argsList.Add('validate'); [void]$argsList.Add($full)
            if ($Format -and (Test-FileDoCliOption -Name 'data validate' -Option '--format')) {
                [void]$argsList.Add('--format'); [void]$argsList.Add($Format)
            }
            if (-not [string]::IsNullOrWhiteSpace($Encoding) -and (Test-FileDoCliOption -Name 'data validate' -Option '--encoding')) {
                [void]$argsList.Add('--encoding'); [void]$argsList.Add($Encoding)
            }
            if (-not [string]::IsNullOrWhiteSpace($Delimiter) -and (Test-FileDoCliOption -Name 'data validate' -Option '--delimiter')) {
                [void]$argsList.Add('--delimiter'); [void]$argsList.Add($Delimiter)
            }
            if ($NoHeader -and (Test-FileDoCliOption -Name 'data validate' -Option '--no-header')) {
                [void]$argsList.Add('--no-header')
            }
            $res = Invoke-FileDoJson -Operation 'data validate' -Arguments $argsList.ToArray() -AllowExitCodes @(0, 1) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo data validate failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $d = $res.Json.data
            $statsOk = $true
            return [pscustomobject]@{
                valid    = [bool]$d.valid
                format   = [string]$d.format
                path     = [string]$d.path
                encoding = [string]$d.encoding
                bom      = [bool]$d.bom
                line     = if ($null -ne $d.line) { [int]$d.line } else { 0 }
                column   = if ($null -ne $d.column) { [int]$d.column } else { 0 }
                error    = if ($d.error) { [string]$d.error } else { '' }
                exitCode = [int]$res.ExitCode
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'data validate' } else { '' }
        $out = Test-FileDoDataNative $full $Format $Encoding $Delimiter ([bool]$NoHeader)
        $statsExit = $out.exitCode
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'data validate' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $full }
    }
}

function Get-FileDoDataValueByPath($Root, [string]$PathExpr, [ref]$Found, [ref]$Available) {
    $cur = $Root
    $Found.Value = $true
    $Available.Value = @()
    foreach ($seg in (Parse-FileDoDataSegments $PathExpr)) {
        if ($seg.Kind -eq 'index') {
            $arr = @($cur)
            if ($null -eq $cur -or $seg.Value -lt 0 -or $seg.Value -ge $arr.Count) {
                $Found.Value = $false
                return $null
            }
            $cur = $arr[$seg.Value]
        } else {
            $ok = $false
            $avail = @()
            $cur = Get-FileDoObjectMemberValue $cur $seg.Value ([ref]$ok) ([ref]$avail)
            $Available.Value = $avail
            if (-not $ok) {
                $Found.Value = $false
                return $null
            }
        }
    }
    return $cur
}

function Get-FileDoDataGetNative([string]$FullPath, [string]$DataPath, [string]$Format, [string]$Encoding, [string]$Delimiter, [bool]$NoHeader, [bool]$AllowMissing) {
    $raw = Read-FileDoDataRawNative $FullPath $Format $Encoding $Delimiter $NoHeader
    $fmt = $raw.Format
    $doc = switch ($fmt) {
        'json'  { $raw.Text | ConvertFrom-Json }
        'jsonl' { @(($raw.Text -split "`r?`n") | Where-Object { $_.Trim() } | ForEach-Object { $_ | ConvertFrom-Json }) }
        'xml'   { $xd = New-Object System.Xml.XmlDocument; $xd.LoadXml($raw.Text); $xd }
        'ini'   { Read-FileDoIniNative $raw.Text }
        'csv'   { $d = if ($Delimiter -eq 'tab') { "`t" } elseif ($Delimiter) { $Delimiter[0] } else { ',' }; @(ConvertFrom-Csv -InputObject $raw.Text -Delimiter $d) }
    }
    $found = $false
    $avail = @()
    $val = Get-FileDoDataValueByPath $doc $DataPath ([ref]$found) ([ref]$avail)
    if (-not $found) {
        if ($AllowMissing) {
            return [pscustomobject]@{
                found = $false; path = $FullPath; queryPath = $DataPath; format = $fmt
                kind = ''; value = $null; raw = ''; available = $avail
            }
        }
        throw "data get path '$DataPath' not found in '$FullPath'."
    }
    $rawOut = ''
    $kind = 'value'
    if ($val -is [System.Xml.XmlNode]) {
        $rawOut = $val.OuterXml
        $kind = 'element'
        $val = ConvertTo-FileDoXmlValue $val
    } elseif ($null -eq $val) {
        $kind = 'null'; $rawOut = 'null'
    } elseif ($val -is [bool]) {
        $kind = 'bool'; $rawOut = $val.ToString().ToLowerInvariant()
    } elseif ($val -is [int] -or $val -is [long] -or $val -is [double] -or $val -is [decimal]) {
        $kind = 'number'; $rawOut = [string]$val
    } elseif ($val -is [string]) {
        $kind = 'string'; $rawOut = $val
    } else {
        $kind = 'object'; $rawOut = ($val | ConvertTo-Json -Compress -Depth 10)
    }
    return [pscustomobject]@{
        found = $true; path = $FullPath; queryPath = $DataPath; format = $fmt
        kind = $kind; value = $val; raw = $rawOut; available = @()
    }
}

function Test-FileDoWhereClause($Row, [string]$Clause) {
    if ($Clause -notmatch '^\s*([^\s]+)\s*(==|!=|>=|<=|=|>|<|contains|~)\s*(.*?)\s*$') {
        return $true
    }
    $field = $Matches[1]
    $op = $Matches[2].ToLowerInvariant()
    $rhsRaw = $Matches[3].Trim()
    if (($rhsRaw.StartsWith('"') -and $rhsRaw.EndsWith('"')) -or ($rhsRaw.StartsWith("'") -and $rhsRaw.EndsWith("'"))) {
        $rhsRaw = $rhsRaw.Substring(1, $rhsRaw.Length - 2)
    }
    $found = $false
    $avail = @()
    $lhs = Get-FileDoDataValueByPath $Row $field ([ref]$found) ([ref]$avail)
    if (-not $found) { return $false }
    $lhsNum = 0.0; $rhsNum = 0.0
    $bothNum = [double]::TryParse([string]$lhs, [Globalization.NumberStyles]::Any, [Globalization.CultureInfo]::InvariantCulture, [ref]$lhsNum) -and
               [double]::TryParse($rhsRaw, [Globalization.NumberStyles]::Any, [Globalization.CultureInfo]::InvariantCulture, [ref]$rhsNum)
    switch ($op) {
        '='        { if ($bothNum) { return $lhsNum -eq $rhsNum } return ([string]$lhs -ieq $rhsRaw) }
        '=='       { if ($bothNum) { return $lhsNum -eq $rhsNum } return ([string]$lhs -ieq $rhsRaw) }
        '!='       { if ($bothNum) { return $lhsNum -ne $rhsNum } return ([string]$lhs -ine $rhsRaw) }
        '>'        { if ($bothNum) { return $lhsNum -gt $rhsNum } return ([string]$lhs -gt $rhsRaw) }
        '>='       { if ($bothNum) { return $lhsNum -ge $rhsNum } return ([string]$lhs -ge $rhsRaw) }
        '<'        { if ($bothNum) { return $lhsNum -lt $rhsNum } return ([string]$lhs -lt $rhsRaw) }
        '<='       { if ($bothNum) { return $lhsNum -le $rhsNum } return ([string]$lhs -le $rhsRaw) }
        'contains' { return (([string]$lhs).IndexOf($rhsRaw, [StringComparison]::OrdinalIgnoreCase) -ge 0) }
        '~'        { return ([string]$lhs -match $rhsRaw) }
    }
    return $false
}

function Get-FileDoDataQueryNative([string]$FullPath, [string]$DataPath, [string[]]$Where, [string[]]$Columns, [string]$Sort, [int]$Limit, [bool]$All, [int]$Tail, [bool]$Count, [string]$Format, [string]$Encoding, [string]$Delimiter, [bool]$NoHeader) {
    $raw = Read-FileDoDataRawNative $FullPath $Format $Encoding $Delimiter $NoHeader
    $fmt = $raw.Format
    $damaged = 0
    $rows = @()
    switch ($fmt) {
        'jsonl' {
            $list = New-Object System.Collections.Generic.List[object]
            foreach ($line in ($raw.Text -split "`r?`n")) {
                if (-not $line.Trim()) { continue }
                try { [void]$list.Add(($line | ConvertFrom-Json)) } catch { $damaged++ }
            }
            $rows = $list.ToArray()
        }
        'json' {
            $doc = $raw.Text | ConvertFrom-Json
            if ($DataPath) {
                $f = $false; $a = @()
                $doc = Get-FileDoDataValueByPath $doc $DataPath ([ref]$f) ([ref]$a)
            }
            $rows = if ($null -eq $doc) { @() } else { @($doc) }
        }
        'csv' {
            $d = if ($Delimiter -eq 'tab') { "`t" } elseif ($Delimiter) { $Delimiter[0] } else { ',' }
            $rows = @(ConvertFrom-Csv -InputObject $raw.Text -Delimiter $d)
        }
        default {
            $doc = if ($fmt -eq 'xml') { $xd = New-Object System.Xml.XmlDocument; $xd.LoadXml($raw.Text); ConvertTo-FileDoXmlValue $xd } else { Read-FileDoIniNative $raw.Text }
            if ($DataPath) {
                $f = $false; $a = @()
                $doc = Get-FileDoDataValueByPath $doc $DataPath ([ref]$f) ([ref]$a)
            }
            $rows = if ($null -eq $doc) { @() } else { @($doc) }
        }
    }
    $keys = New-Object System.Collections.Generic.HashSet[string] ([StringComparer]::Ordinal)
    foreach ($r in $rows) {
        if ($r -is [System.Collections.IDictionary]) { foreach ($k in $r.Keys) { [void]$keys.Add([string]$k) } }
        elseif ($r -and $r.PSObject -and $r.PSObject.Properties) { foreach ($p in $r.PSObject.Properties) { [void]$keys.Add($p.Name) } }
    }
    $filtered = @(foreach ($r in $rows) {
        $ok = $true
        foreach ($w in @($Where -like '?*')) {
            if (-not (Test-FileDoWhereClause $r $w)) { $ok = $false; break }
        }
        if ($ok) { $r }
    })
    $totalMatched = $filtered.Count
    if (-not [string]::IsNullOrWhiteSpace($Sort)) {
        $parts = $Sort.Split(':', 2)
        $sf = $parts[0].Trim()
        $desc = ($parts.Length -ge 2 -and $parts[1].Trim() -ieq 'desc')
        $filtered = @($filtered | Sort-Object -Property $sf -Descending:$desc)
    }
    $truncated = $false
    if ($Count) {
        return [pscustomobject]@{
            path = $FullPath; format = $fmt; rows = @(); totalMatched = $totalMatched; returned = 0
            count = $totalMatched; damagedCount = $damaged; truncated = $false; availableKeys = @($keys | Sort-Object)
        }
    }
    if ($Tail -gt 0 -and $filtered.Count -gt $Tail) {
        $filtered = @($filtered | Select-Object -Last $Tail)
        $truncated = $true
    } elseif (-not $All -and $Limit -gt 0 -and $filtered.Count -gt $Limit) {
        $filtered = @($filtered | Select-Object -First $Limit)
        $truncated = $true
    }
    $colList = @($Columns -like '?*')
    if ($colList.Count -gt 0) {
        $filtered = @(foreach ($r in $filtered) {
            $ht = [ordered]@{}
            foreach ($c in $colList) {
                $f = $false; $a = @()
                $val = Get-FileDoDataValueByPath $r $c ([ref]$f) ([ref]$a)
                if ($f) { $ht[$c] = $val }
            }
            [pscustomobject]$ht
        })
    }
    return [pscustomobject]@{
        path = $FullPath; format = $fmt; rows = $filtered; totalMatched = $totalMatched; returned = $filtered.Count
        count = $totalMatched; damagedCount = $damaged; truncated = $truncated; availableKeys = @($keys | Sort-Object)
    }
}

function Get-FileDoData {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [string]$DataPath = '',
        [switch]$Query,
        [string[]]$Where = @(),
        [string[]]$Columns = @(),
        [string]$Sort = '',
        [int]$Limit = 0,
        [switch]$All,
        [int]$Tail = 0,
        [switch]$Count,
        [ValidateSet('', 'json', 'jsonl', 'xml', 'ini', 'csv')][string]$Format = '',
        [string]$Encoding = '',
        [string]$Delimiter = '',
        [switch]$NoHeader,
        [switch]$AllowMissing
    )
    Set-StrictMode -Off
    $isQuery = [bool]($Query -or $Where.Count -gt 0 -or $Columns.Count -gt 0 -or [bool]$Sort -or $Limit -gt 0 -or $All -or $Tail -gt 0 -or $Count -or [string]::IsNullOrWhiteSpace($DataPath))
    $opName = if ($isQuery) { 'data query' } else { 'data get' }
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 1
    $full = ConvertTo-FileDoFullPath $Path
    try {
        if (Test-FileDoCliOperation $opName) {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            if ($isQuery) {
                [void]$argsList.Add('data'); [void]$argsList.Add('query'); [void]$argsList.Add($full)
                if (-not [string]::IsNullOrWhiteSpace($DataPath)) { [void]$argsList.Add('--path'); [void]$argsList.Add($DataPath) }
                foreach ($w in @($Where -like '?*')) { [void]$argsList.Add('--where'); [void]$argsList.Add($w) }
                $cols = @($Columns -like '?*')
                if ($cols.Count -gt 0) { [void]$argsList.Add('--columns'); [void]$argsList.Add(($cols -join ',')) }
                if (-not [string]::IsNullOrWhiteSpace($Sort)) { [void]$argsList.Add('--sort'); [void]$argsList.Add($Sort) }
                if ($Limit -gt 0) { [void]$argsList.Add('--limit'); [void]$argsList.Add([string]$Limit) }
                if ($All) { [void]$argsList.Add('--all') }
                if ($Tail -gt 0) { [void]$argsList.Add('--tail'); [void]$argsList.Add([string]$Tail) }
                if ($Count) { [void]$argsList.Add('--count') }
                if ($Format) { [void]$argsList.Add('--format'); [void]$argsList.Add($Format) }
                if (-not [string]::IsNullOrWhiteSpace($Encoding)) { [void]$argsList.Add('--encoding'); [void]$argsList.Add($Encoding) }
                if (-not [string]::IsNullOrWhiteSpace($Delimiter)) { [void]$argsList.Add('--delimiter'); [void]$argsList.Add($Delimiter) }
                if ($NoHeader) { [void]$argsList.Add('--no-header') }
                $res = Invoke-FileDoJson -Operation 'data query' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
                $statsExit = $res.ExitCode
                if (-not $res.Ok -or -not $res.Json.data) {
                    throw "filedo data query failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
                }
                $d = $res.Json.data
                $rows = if ($d.rows) { @($d.rows) } else { @() }
                $statsCount = $rows.Count
                $statsOk = $true
                return [pscustomobject]@{
                    path          = [string]$d.path
                    format        = [string]$d.format
                    rows          = $rows
                    totalMatched  = if ($null -ne $d.totalMatched) { [int]$d.totalMatched } else { 0 }
                    returned      = if ($null -ne $d.returned) { [int]$d.returned } else { $rows.Count }
                    count         = if ($null -ne $d.count) { [int]$d.count } elseif ($null -ne $d.totalMatched) { [int]$d.totalMatched } else { 0 }
                    damagedCount  = if ($null -ne $d.damagedCount) { [int]$d.damagedCount } else { 0 }
                    truncated     = [bool]$d.truncated
                    availableKeys = if ($d.availableKeys) { @($d.availableKeys | ForEach-Object { [string]$_ }) } else { @() }
                }
            } else {
                [void]$argsList.Add('data'); [void]$argsList.Add('get'); [void]$argsList.Add($full); [void]$argsList.Add($DataPath)
                if ($Format) { [void]$argsList.Add('--format'); [void]$argsList.Add($Format) }
                if (-not [string]::IsNullOrWhiteSpace($Encoding)) { [void]$argsList.Add('--encoding'); [void]$argsList.Add($Encoding) }
                if (-not [string]::IsNullOrWhiteSpace($Delimiter)) { [void]$argsList.Add('--delimiter'); [void]$argsList.Add($Delimiter) }
                if ($NoHeader) { [void]$argsList.Add('--no-header') }
                $allow = if ($AllowMissing) { @(0, 10) } else { @(0) }
                $res = Invoke-FileDoJson -Operation 'data get' -Arguments $argsList.ToArray() -AllowExitCodes $allow -NoStats
                $statsExit = $res.ExitCode
                if (-not $res.Ok) {
                    throw "filedo data get failed for '$Path' path '$DataPath' (exit $($res.ExitCode)): $($res.Friction)"
                }
                $d = $res.Json.data
                $statsOk = $true
                if ($res.ExitCode -eq 10) {
                    return [pscustomobject]@{
                        found     = $false
                        path      = $full
                        queryPath = $DataPath
                        format    = if ($d -and $d.format) { [string]$d.format } else { '' }
                        kind      = ''
                        value     = $null
                        raw       = ''
                        available = if ($d -and $d.available) { @($d.available | ForEach-Object { [string]$_ }) } else { @() }
                    }
                }
                return [pscustomobject]@{
                    found     = $true
                    path      = [string]$d.path
                    queryPath = [string]$d.queryPath
                    format    = [string]$d.format
                    kind      = [string]$d.kind
                    value     = $d.value
                    raw       = [string]$d.raw
                    available = @()
                }
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation $opName } else { '' }
        if ($isQuery) {
            $out = Get-FileDoDataQueryNative $full $DataPath $Where $Columns $Sort $Limit ([bool]$All) $Tail ([bool]$Count) $Format $Encoding $Delimiter ([bool]$NoHeader)
            $statsCount = @($out.rows).Count
        } else {
            $out = Get-FileDoDataGetNative $full $DataPath $Format $Encoding $Delimiter ([bool]$NoHeader) ([bool]$AllowMissing)
            if (-not $out.found) { $statsExit = 10 }
        }
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation $opName -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target $full }
    }
}

function Add-FileDoDataRecordNative([string]$FullPath, [string]$RecordText, [bool]$MultiLine, [string]$Encoding) {
    $encObj = Get-FileDoEncodingObject $Encoding $false
    $eol = "`n"
    $existingBytes = [byte[]]@()
    if ([IO.File]::Exists($FullPath)) {
        $existingBytes = [IO.File]::ReadAllBytes($FullPath)
        $existingText = $encObj.GetString($existingBytes)
        if ($existingText.Contains("`r`n")) { $eol = "`r`n" }
    }
    $linesToAdd = if ($MultiLine) {
        @($RecordText -split "`r?`n" | Where-Object { $_.Trim() })
    } else {
        @($RecordText)
    }
    $compact = New-Object System.Collections.Generic.List[string]
    foreach ($ln in $linesToAdd) {
        $parsed = $ln | ConvertFrom-Json
        [void]$compact.Add(($parsed | ConvertTo-Json -Compress -Depth 20))
    }
    $prefix = ''
    if ($existingBytes.Length -gt 0) {
        $lastByte = $existingBytes[$existingBytes.Length - 1]
        if ($lastByte -ne 10 -and $lastByte -ne 13) { $prefix = $eol }
    }
    $payload = $prefix + ($compact.ToArray() -join $eol) + $eol
    $payloadBytes = $encObj.GetBytes($payload)
    $fs = New-Object IO.FileStream($FullPath, [IO.FileMode]::Append, [IO.FileAccess]::Write, [IO.FileShare]::Read)
    try {
        $fs.Write($payloadBytes, 0, $payloadBytes.Length)
        $fs.Flush()
    } finally {
        $fs.Dispose()
    }
    return [pscustomobject]@{
        path         = $FullPath
        format       = 'jsonl'
        appended     = $compact.Count
        bytesWritten = [int64]$payloadBytes.Length
    }
}

function Add-FileDoDataRecord {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)]$Record,
        [switch]$Lines,
        [string]$Encoding = '',
        [string]$RetryLocked = ''
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $statsCount = 1
    $full = ConvertTo-FileDoFullPath $Path
    $recText = if ($Record -is [string]) { $Record } else { $Record | ConvertTo-Json -Compress -Depth 20 }
    try {
        $parent = [IO.Path]::GetDirectoryName($full.TrimEnd('\', '/'))
        if ($parent -and -not [IO.Directory]::Exists($parent)) {
            [void][IO.Directory]::CreateDirectory($parent)
        }
        if ((Test-FileDoCliOperation 'data append') -and (Test-FileDoCliOption -Name 'data append' -Option '--stdin')) {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('data'); [void]$argsList.Add('append'); [void]$argsList.Add($full); [void]$argsList.Add('--stdin')
            if ($Lines -and (Test-FileDoCliOption -Name 'data append' -Option '--lines')) { [void]$argsList.Add('--lines') }
            if (-not [string]::IsNullOrWhiteSpace($Encoding) -and (Test-FileDoCliOption -Name 'data append' -Option '--encoding')) {
                [void]$argsList.Add('--encoding'); [void]$argsList.Add($Encoding)
            }
            if (-not [string]::IsNullOrWhiteSpace($RetryLocked) -and (Test-FileDoCliOption -Name 'data append' -Option '--retry-locked')) {
                [void]$argsList.Add('--retry-locked'); [void]$argsList.Add($RetryLocked)
            }
            $stdinBytes = $global:FileDoCliUtf8NoBom.GetBytes($recText)
            $res = Invoke-FileDoJsonWithStdin -Operation 'data append' -Arguments $argsList.ToArray() -StdinBytes $stdinBytes -AllowExitCodes @(0)
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo data append failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $d = $res.Json.data
            $statsCount = if ($null -ne $d.appended) { [int]$d.appended } else { 1 }
            $statsOk = $true
            return [pscustomobject]@{
                path         = [string]$d.path
                format       = [string]$d.format
                appended     = $statsCount
                bytesWritten = if ($null -ne $d.bytesWritten) { [int64]$d.bytesWritten } else { [int64]0 }
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'data append' -Option '--stdin' } else { '' }
        $out = Add-FileDoDataRecordNative $full $recText ([bool]$Lines) $Encoding
        $statsCount = $out.appended
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'data append' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $statsCount -Target $full }
    }
}

function ConvertTo-FileDoPatchValue([string]$Raw, [bool]$AsString) {
    if ($AsString) { return $Raw }
    $t = $Raw.Trim()
    if ($t -eq 'null') { return $null }
    if ($t -eq 'true') { return $true }
    if ($t -eq 'false') { return $false }
    $i = [int64]0
    if ([int64]::TryParse($t, [Globalization.NumberStyles]::Integer, [Globalization.CultureInfo]::InvariantCulture, [ref]$i)) { return $i }
    $d = [double]0
    if ([double]::TryParse($t, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$d)) { return $d }
    if (($t.StartsWith('{') -and $t.EndsWith('}')) -or ($t.StartsWith('[') -and $t.EndsWith(']'))) {
        try { return ($t | ConvertFrom-Json) } catch { }
    }
    return $Raw
}

function Set-FileDoObjectPathNative($Obj, [string]$PathExpr, $Value, [bool]$Create) {
    $segs = @(Parse-FileDoDataSegments $PathExpr)
    if ($segs.Count -eq 0) { return }
    $cur = $Obj
    for ($i = 0; $i -lt ($segs.Count - 1); $i++) {
        $seg = $segs[$i]
        if ($seg.Kind -eq 'index') {
            $cur = $cur[$seg.Value]
        } else {
            $found = $false; $avail = @()
            $next = Get-FileDoObjectMemberValue $cur $seg.Value ([ref]$found) ([ref]$avail)
            if (-not $found) {
                if (-not $Create) { throw "Patch path segment '$($seg.Value)' not found." }
                $next = [pscustomobject]@{}
                if ($cur -is [System.Collections.IDictionary]) { $cur[$seg.Value] = $next }
                else { $cur | Add-Member -MemberType NoteProperty -Name $seg.Value -Value $next -Force }
            }
            $cur = $next
        }
    }
    $last = $segs[$segs.Count - 1]
    if ($last.Kind -eq 'index') {
        $cur[$last.Value] = $Value
    } else {
        if ($cur -is [System.Collections.IDictionary]) {
            $cur[$last.Value] = $Value
        } elseif ($cur.PSObject.Properties[$last.Value]) {
            $cur.PSObject.Properties[$last.Value].Value = $Value
        } elseif ($Create) {
            $cur | Add-Member -MemberType NoteProperty -Name $last.Value -Value $Value -Force
        } else {
            $cur | Add-Member -MemberType NoteProperty -Name $last.Value -Value $Value -Force
        }
    }
}

function Remove-FileDoObjectPathNative($Obj, [string]$PathExpr) {
    $segs = @(Parse-FileDoDataSegments $PathExpr)
    if ($segs.Count -eq 0) { return $false }
    $cur = $Obj
    for ($i = 0; $i -lt ($segs.Count - 1); $i++) {
        $seg = $segs[$i]
        if ($seg.Kind -eq 'index') {
            $cur = $cur[$seg.Value]
        } else {
            $found = $false; $avail = @()
            $cur = Get-FileDoObjectMemberValue $cur $seg.Value ([ref]$found) ([ref]$avail)
            if (-not $found) { return $false }
        }
    }
    $last = $segs[$segs.Count - 1]
    if ($cur -is [System.Collections.IDictionary]) {
        if ($cur.Contains($last.Value)) { $cur.Remove($last.Value); return $true }
        return $false
    }
    if ($cur.PSObject.Properties[$last.Value]) {
        $cur.PSObject.Properties.Remove($last.Value)
        return $true
    }
    return $false
}

function Set-FileDoDataPatchNative([string]$FullPath, [string[]]$SetOps, [string[]]$DeleteOps, [string]$OpsJson, [bool]$AsString, [bool]$Create, [bool]$DryRun, [string]$Format, [string]$Encoding) {
    $raw = Read-FileDoDataRawNative $FullPath $Format $Encoding '' $false
    $fmt = $raw.Format
    if ($fmt -ne 'json') {
        throw "Native Set-FileDoDataPatch fallback currently supports JSON only (got '$fmt')."
    }
    $origBytes = [IO.File]::ReadAllBytes($FullPath).Length
    $doc = $raw.Text | ConvertFrom-Json
    $opsApplied = 0
    foreach ($s in @($SetOps -like '?*')) {
        $eq = $s.IndexOf('=')
        if ($eq -le 0) { throw "Invalid -Set entry '$s' (expected path=value)." }
        $p = $s.Substring(0, $eq)
        $v = ConvertTo-FileDoPatchValue $s.Substring($eq + 1) $AsString
        Set-FileDoObjectPathNative $doc $p $v $Create
        $opsApplied++
    }
    foreach ($d in @($DeleteOps -like '?*')) {
        if (Remove-FileDoObjectPathNative $doc $d) { $opsApplied++ }
    }
    if (-not [string]::IsNullOrWhiteSpace($OpsJson)) {
        $opsText = if ($OpsJson.StartsWith('@')) { [IO.File]::ReadAllText($OpsJson.Substring(1), $global:FileDoCliUtf8NoBom) } else { $OpsJson }
        foreach ($op in @($opsText | ConvertFrom-Json)) {
            if ($op.op -eq 'set' -or $op.op -eq 'replace' -or $op.op -eq 'add') {
                Set-FileDoObjectPathNative $doc ([string]$op.path) $op.value $Create
                $opsApplied++
            } elseif ($op.op -eq 'delete' -or $op.op -eq 'remove') {
                if (Remove-FileDoObjectPathNative $doc ([string]$op.path)) { $opsApplied++ }
            }
        }
    }
    $newText = ($doc | ConvertTo-Json -Compress -Depth 20) + "`n"
    $encObj = Get-FileDoEncodingObject $Encoding $raw.Bom
    $newBytesArr = $encObj.GetBytes($newText)
    $changed = ($opsApplied -gt 0) -and ($newText -cne $raw.Text)
    if (-not $DryRun -and $changed) {
        $tmp = "$FullPath.$PID.patch.tmp"
        [IO.File]::WriteAllBytes($tmp, $newBytesArr)
        try { [IO.File]::Replace($tmp, $FullPath, [NullString]::Value) } finally { if ([IO.File]::Exists($tmp)) { try { [IO.File]::Delete($tmp) } catch { } } }
    }
    return [pscustomobject]@{
        path       = $FullPath
        format     = $fmt
        changed    = $changed
        dryRun     = $DryRun
        opsApplied = $opsApplied
        origBytes  = [int64]$origBytes
        newBytes   = [int64]$newBytesArr.Length
        diff       = ''
    }
}

function Set-FileDoDataPatch {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [string[]]$Set = @(),
        [string[]]$Delete = @(),
        [string]$OpsJson = '',
        [switch]$AsString,
        [switch]$Create,
        [switch]$DryRun,
        [switch]$NoUndo,
        [ValidateSet('', 'json', 'xml', 'ini', 'csv')][string]$Format = '',
        [string]$Encoding = '',
        [string]$Delimiter = '',
        [switch]$NoHeader,
        [string]$RetryLocked = ''
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $full = ConvertTo-FileDoFullPath $Path
    try {
        if (Test-FileDoCliOperation 'data patch') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('data'); [void]$argsList.Add('patch'); [void]$argsList.Add($full)
            foreach ($s in @($Set -like '?*')) { [void]$argsList.Add('--set'); [void]$argsList.Add($s) }
            foreach ($d in @($Delete -like '?*')) { [void]$argsList.Add('--delete'); [void]$argsList.Add($d) }
            if (-not [string]::IsNullOrWhiteSpace($OpsJson)) { [void]$argsList.Add('--ops'); [void]$argsList.Add($OpsJson) }
            if ($AsString -and (Test-FileDoCliOption -Name 'data patch' -Option '--string')) { [void]$argsList.Add('--string') }
            if ($Create -and (Test-FileDoCliOption -Name 'data patch' -Option '--create')) { [void]$argsList.Add('--create') }
            if ($DryRun -and (Test-FileDoCliOption -Name 'data patch' -Option '--dry-run')) { [void]$argsList.Add('--dry-run') }
            if ($NoUndo -and (Test-FileDoCliOption -Name 'data patch' -Option '--no-undo')) { [void]$argsList.Add('--no-undo') }
            if ($Format) { [void]$argsList.Add('--format'); [void]$argsList.Add($Format) }
            if (-not [string]::IsNullOrWhiteSpace($Encoding)) { [void]$argsList.Add('--encoding'); [void]$argsList.Add($Encoding) }
            if (-not [string]::IsNullOrWhiteSpace($Delimiter)) { [void]$argsList.Add('--delimiter'); [void]$argsList.Add($Delimiter) }
            if ($NoHeader) { [void]$argsList.Add('--no-header') }
            if (-not [string]::IsNullOrWhiteSpace($RetryLocked) -and (Test-FileDoCliOption -Name 'data patch' -Option '--retry-locked')) {
                [void]$argsList.Add('--retry-locked'); [void]$argsList.Add($RetryLocked)
            }
            $res = Invoke-FileDoJson -Operation 'data patch' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo data patch failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $d = $res.Json.data
            $statsOk = $true
            return [pscustomobject]@{
                path       = [string]$d.path
                format     = [string]$d.format
                changed    = [bool]$d.changed
                dryRun     = [bool]$d.dryRun
                opsApplied = if ($null -ne $d.opsApplied) { [int]$d.opsApplied } else { 0 }
                origBytes  = if ($null -ne $d.origBytes) { [int64]$d.origBytes } else { [int64]0 }
                newBytes   = if ($null -ne $d.newBytes) { [int64]$d.newBytes } else { [int64]0 }
                diff       = if ($d.diff) { [string]$d.diff } else { '' }
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'data patch' } else { '' }
        $out = Set-FileDoDataPatchNative $full $Set $Delete $OpsJson ([bool]$AsString) ([bool]$Create) ([bool]$DryRun) $Format $Encoding
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'data patch' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $full }
    }
}

# --- 12. New-FileDoLink ------------------------------------------------------

function New-FileDoLinkNative([string]$LinkFull, [string]$TargetFull, [string]$Kind, [bool]$DryRun) {
    if (-not [IO.File]::Exists($TargetFull) -and -not [IO.Directory]::Exists($TargetFull)) {
        throw "Link target not found: '$TargetFull'."
    }
    if ([IO.File]::Exists($LinkFull) -or [IO.Directory]::Exists($LinkFull)) {
        throw "Link destination already exists: '$LinkFull'."
    }
    if ($DryRun) {
        return [pscustomobject]@{
            link     = $LinkFull
            target   = $TargetFull
            kind     = $Kind
            dryRun   = $true
            undoable = $false
            summary  = "Dry run (link): would create a $Kind $LinkFull -> $TargetFull."
        }
    }
    $itemType = if ($Kind -eq 'junction') { 'Junction' } else { 'SymbolicLink' }
    [void](New-Item -ItemType $itemType -Path $LinkFull -Target $TargetFull -ErrorAction Stop)
    return [pscustomobject]@{
        link     = $LinkFull
        target   = $TargetFull
        kind     = $Kind
        dryRun   = $false
        undoable = $false
        summary  = "Created $Kind $LinkFull -> $TargetFull"
    }
}

function New-FileDoLink {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][string]$Target,
        [switch]$Junction,
        [switch]$SymbolicLink,
        [switch]$DryRun,
        [switch]$Permanent,
        [switch]$NoUndo
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $linkFull = ConvertTo-FileDoFullPath $Path
    $targetFull = ConvertTo-FileDoFullPath $Target
    $kind = if ($Junction) { 'junction' } elseif ($SymbolicLink) { 'symlink' } elseif ([IO.Directory]::Exists($targetFull)) { 'junction' } else { 'symlink' }
    try {
        if (-not $DryRun) {
            $parent = [IO.Path]::GetDirectoryName($linkFull.TrimEnd('\', '/'))
            if ($parent -and -not [IO.Directory]::Exists($parent)) {
                [void][IO.Directory]::CreateDirectory($parent)
            }
        }
        if (Test-FileDoCliOperation 'link') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('link'); [void]$argsList.Add($linkFull); [void]$argsList.Add($targetFull)
            if ($kind -eq 'junction') { [void]$argsList.Add('--junction') } else { [void]$argsList.Add('--symlink') }
            if ($DryRun -and (Test-FileDoCliOption -Name 'link' -Option '--dry-run')) { [void]$argsList.Add('--dry-run') }
            if ($Permanent -and (Test-FileDoCliOption -Name 'link' -Option '--permanent')) { [void]$argsList.Add('--permanent') }
            if ($NoUndo -and (Test-FileDoCliOption -Name 'link' -Option '--no-undo')) { [void]$argsList.Add('--no-undo') }
            $res = Invoke-FileDoJson -Operation 'link' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo link failed '$Path' -> '$Target' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $d = $res.Json.data
            $statsOk = $true
            return [pscustomobject]@{
                link     = [string]$d.link
                target   = [string]$d.target
                kind     = [string]$d.kind
                dryRun   = [bool]$d.dryRun
                undoable = [bool]$d.undoable
                summary  = [string]$d.summary
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'link' } else { '' }
        $out = New-FileDoLinkNative $linkFull $targetFull $kind ([bool]$DryRun)
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'link' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target "$linkFull -> $targetFull" }
    }
}

# --- 13. Enter-FileDoLock, 14. Get-FileDoLockStatus, 15. Exit-FileDoLock -----

function Get-FileDoLockPidAlive([int]$OwnerPid) {
    if ($OwnerPid -le 0) { return $false }
    return ($null -ne (Get-Process -Id $OwnerPid -ErrorAction SilentlyContinue))
}

function Read-FileDoLockRecordNative([string]$FullPath) {
    if (-not [IO.File]::Exists($FullPath)) { return $null }
    try {
        $text = [IO.File]::ReadAllText($FullPath, $global:FileDoCliUtf8NoBom)
        if (-not $text.Trim()) { return $null }
        return ($text | ConvertFrom-Json)
    } catch {
        return $null
    }
}

function Enter-FileDoLockNative([string]$FullPath, [string]$Reason, [string]$Wait, [int]$OwnerPid) {
    $waitMs = if (-not [string]::IsNullOrWhiteSpace($Wait)) { ConvertTo-FileDoDurationMs -Timeout $Wait } else { 0 }
    $deadline = [DateTime]::UtcNow.AddMilliseconds($waitMs)
    $token = [guid]::NewGuid().ToString('N')
    $nowIso = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
    $progName = ''
    try { $progName = [IO.Path]::GetFileName((Get-Process -Id $OwnerPid -ErrorAction SilentlyContinue).Path) } catch { }
    $holderObj = [ordered]@{
        acquiredAt = $nowIso
        ageSeconds = 0
        computer   = $env:COMPUTERNAME
        pid        = $OwnerPid
        program    = $progName
        reason     = $Reason
        startedAt  = $nowIso
    }
    $record = [ordered]@{ token = $token; holder = $holderObj }
    $bytes = $global:FileDoCliUtf8NoBom.GetBytes(($record | ConvertTo-Json -Compress -Depth 4))

    while ($true) {
        try {
            $fs = New-Object IO.FileStream($FullPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
            try { $fs.Write($bytes, 0, $bytes.Length); $fs.Flush() } finally { $fs.Dispose() }
            return [pscustomobject]@{
                acquired   = $true
                path       = $FullPath
                state      = 'held'
                token      = $token
                holder     = [pscustomobject]$holderObj
                ownerState = 'alive'
                exitCode   = 0
            }
        } catch [IO.IOException] {
            $existing = Read-FileDoLockRecordNative $FullPath
            $ownerState = 'unknown'
            $existingHolder = $null
            if ($existing -and $existing.holder) {
                $existingHolder = $existing.holder
                if ([string]$existingHolder.computer -ieq $env:COMPUTERNAME -and [int]$existingHolder.pid -gt 0) {
                    if (Get-FileDoLockPidAlive ([int]$existingHolder.pid)) {
                        $ownerState = 'alive'
                    } else {
                        $ownerState = 'dead'
                        try { [IO.File]::Delete($FullPath); continue } catch { }
                    }
                }
            }
            if ([DateTime]::UtcNow -ge $deadline) {
                return [pscustomobject]@{
                    acquired   = $false
                    path       = $FullPath
                    state      = 'held'
                    token      = ''
                    holder     = $existingHolder
                    ownerState = $ownerState
                    exitCode   = 2
                }
            }
            Start-Sleep -Milliseconds 25
        }
    }
}

function Enter-FileDoLock {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [string]$Reason = '',
        [string]$Wait = '',
        [int]$OwnerPid = $PID
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $full = ConvertTo-FileDoFullPath $Path
    try {
        $parent = [IO.Path]::GetDirectoryName($full.TrimEnd('\', '/'))
        if ($parent -and -not [IO.Directory]::Exists($parent)) {
            [void][IO.Directory]::CreateDirectory($parent)
        }
        if (Test-FileDoCliOperation 'lock acquire') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('lock'); [void]$argsList.Add('acquire'); [void]$argsList.Add($full)
            if (-not [string]::IsNullOrWhiteSpace($Reason) -and (Test-FileDoCliOption -Name 'lock acquire' -Option '--reason')) {
                [void]$argsList.Add('--reason'); [void]$argsList.Add($Reason)
            }
            if (-not [string]::IsNullOrWhiteSpace($Wait) -and (Test-FileDoCliOption -Name 'lock acquire' -Option '--wait')) {
                [void]$argsList.Add('--wait'); [void]$argsList.Add($Wait)
            }
            if ($OwnerPid -gt 0 -and (Test-FileDoCliOption -Name 'lock acquire' -Option '--owner-pid')) {
                [void]$argsList.Add('--owner-pid'); [void]$argsList.Add([string]$OwnerPid)
            }
            $res = Invoke-FileDoJson -Operation 'lock acquire' -Arguments $argsList.ToArray() -AllowExitCodes @(0, 2) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo lock acquire failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $d = $res.Json.data
            $statsOk = $true
            return [pscustomobject]@{
                acquired   = ($res.ExitCode -eq 0)
                path       = [string]$d.path
                state      = [string]$d.state
                token      = if ($d.token) { [string]$d.token } else { '' }
                holder     = $d.holder
                ownerState = if ($d.ownerState) { [string]$d.ownerState } else { 'alive' }
                exitCode   = [int]$res.ExitCode
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'lock acquire' } else { '' }
        $out = Enter-FileDoLockNative $full $Reason $Wait $OwnerPid
        $statsExit = $out.exitCode
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'lock acquire' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $full }
    }
}

function Get-FileDoLockStatusNative([string]$FullPath) {
    if (-not [IO.File]::Exists($FullPath)) {
        return [pscustomobject]@{
            path = $FullPath; state = 'free'; held = $false; holder = $null; ownerState = ''
        }
    }
    $rec = Read-FileDoLockRecordNative $FullPath
    $holder = if ($rec) { $rec.holder } else { $null }
    $ownerState = 'unknown'
    if ($holder -and [string]$holder.computer -ieq $env:COMPUTERNAME -and [int]$holder.pid -gt 0) {
        $ownerState = if (Get-FileDoLockPidAlive ([int]$holder.pid)) { 'alive' } else { 'dead' }
    }
    return [pscustomobject]@{
        path = $FullPath; state = 'held'; held = $true; holder = $holder; ownerState = $ownerState
    }
}

function Get-FileDoLockStatus {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path)
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $full = ConvertTo-FileDoFullPath $Path
    try {
        if (Test-FileDoCliOperation 'lock status') {
            $statsMode = 'filedo'
            $res = Invoke-FileDoJson -Operation 'lock status' -Arguments @('lock', 'status', $full) -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo lock status failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $d = $res.Json.data
            $statsOk = $true
            return [pscustomobject]@{
                path       = [string]$d.path
                state      = [string]$d.state
                held       = ([string]$d.state -eq 'held')
                holder     = $d.holder
                ownerState = if ($d.ownerState) { [string]$d.ownerState } else { '' }
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'lock status' } else { '' }
        $out = Get-FileDoLockStatusNative $full
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'lock status' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $full }
    }
}

function Exit-FileDoLockNative([string]$FullPath, [string]$Token) {
    if (-not [IO.File]::Exists($FullPath)) {
        return [pscustomobject]@{ released = $true; path = $FullPath; state = 'free'; exitCode = 0 }
    }
    $rec = Read-FileDoLockRecordNative $FullPath
    if ($rec -and $rec.token) {
        if (-not $Token -or $Token -cne [string]$rec.token) {
            return [pscustomobject]@{ released = $false; path = $FullPath; state = 'held'; exitCode = 2 }
        }
    }
    [IO.File]::Delete($FullPath)
    return [pscustomobject]@{ released = $true; path = $FullPath; state = 'free'; exitCode = 0 }
}

function Exit-FileDoLock {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [string]$Token = ''
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $full = ConvertTo-FileDoFullPath $Path
    try {
        if (Test-FileDoCliOperation 'lock release') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('lock'); [void]$argsList.Add('release'); [void]$argsList.Add($full)
            if (-not [string]::IsNullOrWhiteSpace($Token) -and (Test-FileDoCliOption -Name 'lock release' -Option '--token')) {
                [void]$argsList.Add('--token'); [void]$argsList.Add($Token)
            }
            $res = Invoke-FileDoJson -Operation 'lock release' -Arguments $argsList.ToArray() -AllowExitCodes @(0, 2) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo lock release failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $d = $res.Json.data
            $statsOk = $true
            return [pscustomobject]@{
                released = ($res.ExitCode -eq 0)
                path     = [string]$d.path
                state    = [string]$d.state
                exitCode = [int]$res.ExitCode
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'lock release' } else { '' }
        $out = Exit-FileDoLockNative $full $Token
        $statsExit = $out.exitCode
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'lock release' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $full }
    }
}

# --- 16. Unblock-FileDoItem --------------------------------------------------

function Unblock-FileDoItemNative([string[]]$FullPaths, [bool]$Recurse, [bool]$DryRun, [int]$MaxFiles) {
    $files = New-Object System.Collections.Generic.List[string]
    foreach ($fp in $FullPaths) {
        if ([IO.File]::Exists($fp)) {
            [void]$files.Add($fp)
        } elseif ([IO.Directory]::Exists($fp)) {
            $items = if ($Recurse) { @(Get-ChildItem -LiteralPath $fp -Recurse -File -Force -ErrorAction SilentlyContinue) } else { @(Get-ChildItem -LiteralPath $fp -File -Force -ErrorAction SilentlyContinue) }
            foreach ($it in $items) {
                [void]$files.Add($it.FullName)
                if ($MaxFiles -gt 0 -and $files.Count -ge $MaxFiles) { break }
            }
        }
        if ($MaxFiles -gt 0 -and $files.Count -ge $MaxFiles) { break }
    }
    $changed = 0; $unchanged = 0; $failed = 0
    foreach ($f in $files) {
        $hasZone = $false
        try {
            $hasZone = Test-Path -LiteralPath ($f + ':Zone.Identifier') -ErrorAction SilentlyContinue
        } catch { }
        if (-not $hasZone) { $unchanged++; continue }
        if ($DryRun) { $changed++; continue }
        try {
            Unblock-File -LiteralPath $f -ErrorAction Stop
            $changed++
        } catch {
            $failed++
        }
    }
    return [pscustomobject]@{
        changedItems   = $changed
        unchangedItems = $unchanged
        failedItems    = $failed
        plannedItems   = $changed
        summary        = "unblock: $changed changed, $unchanged unchanged, $failed failed"
    }
}

function Unblock-FileDoItem {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string[]]$Path,
        [switch]$Recurse,
        [switch]$DryRun,
        [int]$MaxFiles = 0,
        [switch]$Permanent,
        [switch]$NoUndo
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $fulls = @(foreach ($p in $Path) { ConvertTo-FileDoFullPath $p })
    try {
        if (Test-FileDoCliOperation 'unblock') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('unblock')
            foreach ($fp in $fulls) { [void]$argsList.Add($fp) }
            if ($Recurse -and (Test-FileDoCliOption -Name 'unblock' -Option '--recurse')) { [void]$argsList.Add('--recurse') }
            if ($DryRun -and (Test-FileDoCliOption -Name 'unblock' -Option '--dry-run')) { [void]$argsList.Add('--dry-run') }
            if ($MaxFiles -gt 0 -and (Test-FileDoCliOption -Name 'unblock' -Option '--max-files')) {
                [void]$argsList.Add('--max-files'); [void]$argsList.Add([string]$MaxFiles)
            }
            if ($Permanent -and (Test-FileDoCliOption -Name 'unblock' -Option '--permanent')) { [void]$argsList.Add('--permanent') }
            if ($NoUndo -and (Test-FileDoCliOption -Name 'unblock' -Option '--no-undo')) { [void]$argsList.Add('--no-undo') }
            if (Test-FileDoCliOption -Name 'unblock' -Option '--yes') { [void]$argsList.Add('--yes') }
            $res = Invoke-FileDoJson -Operation 'unblock' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo unblock failed (exit $($res.ExitCode)): $($res.Friction)"
            }
            $n = $res.Json.numbers
            $d = $res.Json.data
            $statsOk = $true
            return [pscustomobject]@{
                changedItems   = if ($n -and $null -ne $n.changedItems) { [int]$n.changedItems } else { 0 }
                unchangedItems = if ($n -and $null -ne $n.unchangedItems) { [int]$n.unchangedItems } else { 0 }
                failedItems    = if ($n -and $null -ne $n.failedItems) { [int]$n.failedItems } else { 0 }
                plannedItems   = if ($n -and $null -ne $n.plannedItems) { [int]$n.plannedItems } else { 0 }
                summary        = [string]$d.summary
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'unblock' } else { '' }
        $out = Unblock-FileDoItemNative $fulls ([bool]$Recurse) ([bool]$DryRun) $MaxFiles
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'unblock' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount $fulls.Count -Target ($fulls[0]) }
    }
}

# --- 17. Invoke-FileDoPrune --------------------------------------------------

function Invoke-FileDoPruneNative([string]$FullPath, [string]$Older, [int]$KeepNewest, [string]$MaxSize, [string[]]$Exclude, [string[]]$Pin, [int]$Depth, [bool]$Apply) {
    if (-not [IO.Directory]::Exists($FullPath)) {
        throw "Folder not found: '$FullPath'."
    }
    $items = if ($Depth -eq 1) {
        @(Get-ChildItem -LiteralPath $FullPath -Force -ErrorAction SilentlyContinue)
    } else {
        @(Get-ChildItem -LiteralPath $FullPath -File -Recurse -Force -ErrorAction SilentlyContinue)
    }
    $exclList = @($Exclude -like '?*')
    $pinList = @($Pin -like '?*')
    $eligible = New-Object System.Collections.Generic.List[object]
    $kept = New-Object System.Collections.Generic.List[object]
    $now = [DateTime]::UtcNow
    $olderSec = ConvertTo-FileDoDurationSeconds $Older
    $maxBytes = ConvertTo-FileDoSizeBytes $MaxSize
    foreach ($it in $items) {
        $isPinned = $false
        foreach ($p in $pinList) { if ($it.Name -ieq $p) { $isPinned = $true; break } }
        if ($isPinned) { [void]$kept.Add($it); continue }
        $isExcl = $false
        foreach ($e in $exclList) { if ($it.Name -like $e) { $isExcl = $true; break } }
        if ($isExcl) { [void]$kept.Add($it); continue }
        [void]$eligible.Add($it)
    }
    $sorted = @($eligible | Sort-Object -Property LastWriteTimeUtc -Descending)
    $candidates = New-Object System.Collections.Generic.List[object]
    $keptBytes = [int64]0
    $reclaimBytes = [int64]0
    $runningBytes = [int64]0
    for ($i = 0; $i -lt $sorted.Count; $i++) {
        $it = $sorted[$i]
        $sz = if ($it.PSIsContainer) { [int64]0 } else { [int64]$it.Length }
        $remove = $false
        if ($KeepNewest -ge 0 -and $i -ge $KeepNewest) { $remove = $true }
        if (-not $remove -and $olderSec -ge 0 -and ($now - $it.LastWriteTimeUtc).TotalSeconds -ge $olderSec) { $remove = $true }
        if (-not $remove -and $maxBytes -ge 0 -and ($runningBytes + $sz) -gt $maxBytes) { $remove = $true }
        if ($remove) {
            [void]$candidates.Add($it)
            $reclaimBytes += $sz
        } else {
            [void]$kept.Add($it)
            $keptBytes += $sz
            $runningBytes += $sz
        }
    }
    $removedCount = 0
    $removedBytes = [int64]0
    if ($Apply) {
        foreach ($c in $candidates) {
            $sz = if ($c.PSIsContainer) { [int64]0 } else { [int64]$c.Length }
            Remove-Item -LiteralPath $c.FullName -Recurse:$c.PSIsContainer -Force -ErrorAction Stop
            $removedCount++
            $removedBytes += $sz
        }
    }
    return [pscustomobject]@{
        root           = $FullPath
        dryRun         = (-not $Apply)
        candidateCount = $candidates.Count
        keptCount      = $kept.Count
        removedCount   = $removedCount
        reclaimBytes   = $reclaimBytes
        removedBytes   = $removedBytes
        keptBytes      = $keptBytes
        candidates     = @(foreach ($c in $candidates) { [pscustomobject]@{ path = $c.FullName; isDir = [bool]$c.PSIsContainer; sizeBytes = if ($c.PSIsContainer) { [int64]0 } else { [int64]$c.Length } } })
        kept           = @(foreach ($k in $kept) { [pscustomobject]@{ path = $k.FullName; isDir = [bool]$k.PSIsContainer; sizeBytes = if ($k.PSIsContainer) { [int64]0 } else { [int64]$k.Length } } })
        summary        = "prune: $($candidates.Count) candidate(s), $($kept.Count) kept, $removedCount removed"
    }
}

function Invoke-FileDoPrune {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [string]$Older = '',
        [int]$KeepNewest = -1,
        [string]$MaxSize = '',
        [switch]$Units,
        [switch]$DatedOnly,
        [string[]]$Exclude = @(),
        [string[]]$Pin = @(),
        [int]$Depth = 0,
        [switch]$Apply,
        [switch]$Permanent
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $full = ConvertTo-FileDoFullPath $Path
    try {
        if (Test-FileDoCliOperation 'prune') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('prune'); [void]$argsList.Add($full)
            if (-not [string]::IsNullOrWhiteSpace($Older)) { [void]$argsList.Add('--older'); [void]$argsList.Add($Older) }
            if ($KeepNewest -ge 0) { [void]$argsList.Add('--keep-newest'); [void]$argsList.Add([string]$KeepNewest) }
            if (-not [string]::IsNullOrWhiteSpace($MaxSize)) { [void]$argsList.Add('--max-size'); [void]$argsList.Add($MaxSize) }
            if ($Units -and (Test-FileDoCliOption -Name 'prune' -Option '--units')) { [void]$argsList.Add('--units') }
            if ($DatedOnly -and (Test-FileDoCliOption -Name 'prune' -Option '--dated-only')) { [void]$argsList.Add('--dated-only') }
            foreach ($e in @($Exclude -like '?*')) { [void]$argsList.Add('--exclude'); [void]$argsList.Add($e) }
            foreach ($p in @($Pin -like '?*')) { [void]$argsList.Add('--pin'); [void]$argsList.Add($p) }
            if ($Depth -gt 0) { [void]$argsList.Add('--depth'); [void]$argsList.Add([string]$Depth) }
            if ($Apply) {
                [void]$argsList.Add('--apply')
                if ($Permanent -and (Test-FileDoCliOption -Name 'prune' -Option '--permanent')) { [void]$argsList.Add('--permanent') }
                if (Test-FileDoCliOption -Name 'prune' -Option '--yes') { [void]$argsList.Add('--yes') }
            }
            $res = Invoke-FileDoJson -Operation 'prune' -Arguments $argsList.ToArray() -AllowExitCodes @(0) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo prune failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $n = $res.Json.numbers
            $d = $res.Json.data
            $statsOk = $true
            return [pscustomobject]@{
                root           = [string]$d.root
                dryRun         = [bool]$d.dryRun
                candidateCount = if ($n -and $null -ne $n.candidateCount) { [int]$n.candidateCount } else { 0 }
                keptCount      = if ($n -and $null -ne $n.keptCount) { [int]$n.keptCount } else { 0 }
                removedCount   = if ($n -and $null -ne $n.removedCount) { [int]$n.removedCount } else { 0 }
                reclaimBytes   = if ($n -and $null -ne $n.reclaimBytes) { [int64]$n.reclaimBytes } else { [int64]0 }
                removedBytes   = if ($n -and $null -ne $n.removedBytes) { [int64]$n.removedBytes } else { [int64]0 }
                keptBytes      = if ($n -and $null -ne $n.keptBytes) { [int64]$n.keptBytes } else { [int64]0 }
                candidates     = if ($d.candidates) { @($d.candidates) } else { @() }
                kept           = if ($d.kept) { @($d.kept) } else { @() }
                summary        = [string]$d.summary
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'prune' } else { '' }
        $out = Invoke-FileDoPruneNative $full $Older $KeepNewest $MaxSize $Exclude $Pin $Depth ([bool]$Apply)
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'prune' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $full }
    }
}

# --- 18. Resolve-FileDoDns ---------------------------------------------------

function Resolve-FileDoDnsNative([string]$HostName, [string]$Type) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $a = New-Object System.Collections.Generic.List[string]
    $aaaa = New-Object System.Collections.Generic.List[string]
    $cname = New-Object System.Collections.Generic.List[string]
    $mx = New-Object System.Collections.Generic.List[string]
    $ns = New-Object System.Collections.Generic.List[string]
    $txt = New-Object System.Collections.Generic.List[string]
    $ptr = New-Object System.Collections.Generic.List[string]
    try {
        if ($Type -eq 'a' -or $Type -eq 'aaaa') {
            $addrs = [System.Net.Dns]::GetHostAddresses($HostName)
            foreach ($ip in $addrs) {
                if ($ip.AddressFamily -eq [System.Net.Sockets.AddressFamily]::InterNetwork -and $Type -eq 'a') {
                    [void]$a.Add($ip.IPAddressToString)
                } elseif ($ip.AddressFamily -eq [System.Net.Sockets.AddressFamily]::InterNetworkV6 -and $Type -eq 'aaaa') {
                    [void]$aaaa.Add($ip.IPAddressToString)
                }
            }
        } else {
            $recs = @(Resolve-DnsName -Name $HostName -Type $Type.ToUpperInvariant() -ErrorAction Stop)
            foreach ($r in $recs) {
                if ($r.IP4Address) { [void]$a.Add([string]$r.IP4Address) }
                if ($r.IP6Address) { [void]$aaaa.Add([string]$r.IP6Address) }
                if ($r.NameHost -and $r.Type -eq 'CNAME') { [void]$cname.Add([string]$r.NameHost) }
                if ($r.NameHost -and $r.Type -eq 'NS') { [void]$ns.Add([string]$r.NameHost) }
                if ($r.NameHost -and $r.Type -eq 'PTR') { [void]$ptr.Add([string]$r.NameHost) }
                if ($r.NameExchange) { [void]$mx.Add([string]$r.NameExchange) }
                if ($r.Strings) { foreach ($s in @($r.Strings)) { [void]$txt.Add([string]$s) } }
            }
        }
        $sw.Stop()
        $hasAny = ($a.Count + $aaaa.Count + $cname.Count + $mx.Count + $ns.Count + $txt.Count + $ptr.Count) -gt 0
        return [pscustomobject]@{
            host       = $HostName
            recordType = $Type
            resolved   = $hasAny
            a          = @($a.ToArray())
            aaaa       = @($aaaa.ToArray())
            cname      = @($cname.ToArray())
            mx         = @($mx.ToArray())
            ns         = @($ns.ToArray())
            txt        = @($txt.ToArray())
            ptr        = @($ptr.ToArray())
            error      = if ($hasAny) { '' } else { "no $Type records found for $HostName" }
            elapsedMs  = [int64][Math]::Round($sw.Elapsed.TotalMilliseconds)
            exitCode   = if ($hasAny) { 0 } else { 15 }
        }
    } catch {
        $sw.Stop()
        return [pscustomobject]@{
            host       = $HostName
            recordType = $Type
            resolved   = $false
            a          = @()
            aaaa       = @()
            cname      = @()
            mx         = @()
            ns         = @()
            txt        = @()
            ptr        = @()
            error      = [string]$_.Exception.Message
            elapsedMs  = [int64][Math]::Round($sw.Elapsed.TotalMilliseconds)
            exitCode   = 15
        }
    }
}

function Resolve-FileDoDns {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][Alias('Name')][string]$HostName,
        [ValidateSet('a', 'aaaa', 'cname', 'mx', 'ns', 'txt', 'ptr', 'all')][string]$Type = 'a',
        [string]$Timeout = '5s'
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    $recType = $Type.ToLowerInvariant()
    try {
        if (Test-FileDoCliOperation 'query dns') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('query'); [void]$argsList.Add('dns'); [void]$argsList.Add($HostName)
            [void]$argsList.Add('--type'); [void]$argsList.Add($recType)
            if (-not [string]::IsNullOrWhiteSpace($Timeout) -and (Test-FileDoCliOption -Name 'query dns' -Option '--timeout')) {
                [void]$argsList.Add('--timeout'); [void]$argsList.Add($Timeout)
            }
            $res = Invoke-FileDoJson -Operation 'query dns' -Arguments $argsList.ToArray() -AllowExitCodes @(0, 15) -NoStats
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data -or -not $res.Json.data.dns) {
                throw "filedo query dns failed for '$HostName' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $dns = $res.Json.data.dns
            $statsOk = $true
            return [pscustomobject]@{
                host       = [string]$dns.host
                recordType = [string]$dns.recordType
                resolved   = ($res.ExitCode -eq 0)
                a          = if ($dns.a) { @($dns.a | ForEach-Object { [string]$_ }) } else { @() }
                aaaa       = if ($dns.aaaa) { @($dns.aaaa | ForEach-Object { [string]$_ }) } else { @() }
                cname      = if ($dns.cname) { @($dns.cname | ForEach-Object { [string]$_ }) } else { @() }
                mx         = if ($dns.mx) { @($dns.mx | ForEach-Object { [string]$_ }) } else { @() }
                ns         = if ($dns.ns) { @($dns.ns | ForEach-Object { [string]$_ }) } else { @() }
                txt        = if ($dns.txt) { @($dns.txt | ForEach-Object { [string]$_ }) } else { @() }
                ptr        = if ($dns.ptr) { @($dns.ptr | ForEach-Object { [string]$_ }) } else { @() }
                error      = if ($dns.error) { [string]$dns.error } else { '' }
                elapsedMs  = if ($null -ne $dns.elapsedMs) { [int64]$dns.elapsedMs } else { [int64]0 }
                exitCode   = [int]$res.ExitCode
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'query dns' } else { '' }
        $out = Resolve-FileDoDnsNative $HostName $recType
        $statsExit = $out.exitCode
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'query dns' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $HostName }
    }
}

# --- 19. Invoke-FileDoCommand ------------------------------------------------

function Invoke-FileDoCommandNative([string]$Program, [string[]]$ArgumentList, [string]$Timeout, [string]$WorkingDirectory, [string]$LogPath, [string]$ErrLogPath, [int]$Tail, [string]$LockPath, [string]$LockWait, [string]$LockReason, [bool]$Detach) {
    $lockToken = ''
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    if (-not [string]::IsNullOrWhiteSpace($LockPath)) {
        $lFull = ConvertTo-FileDoFullPath $LockPath
        $lParent = [IO.Path]::GetDirectoryName($lFull.TrimEnd('\', '/'))
        if ($lParent -and -not [IO.Directory]::Exists($lParent)) { [void][IO.Directory]::CreateDirectory($lParent) }
        $lk = Enter-FileDoLockNative $lFull $LockReason $LockWait $PID
        if (-not $lk.acquired) {
            return [pscustomobject]@{
                ok = $false; status = 'lock-timeout'; exitCode = -1; filedoExitCode = 2; id = 0; mode = 'fallback'
                durationMs = [int64][Math]::Round($sw.Elapsed.TotalMilliseconds)
                logPath = $LogPath; errLogPath = $ErrLogPath; tail = @(); errorCount = 0; killedCount = 0
            }
        }
        $lockToken = $lk.token
    }
    try {
        if ($Detach) {
            $spArgs = @{ FilePath = $Program; PassThru = $true; WindowStyle = 'Hidden' }
            if ($ArgumentList -and $ArgumentList.Count -gt 0) { $spArgs['ArgumentList'] = $ArgumentList }
            if (-not [string]::IsNullOrWhiteSpace($WorkingDirectory)) { $spArgs['WorkingDirectory'] = $WorkingDirectory }
            if (-not [string]::IsNullOrWhiteSpace($LogPath)) { $spArgs['RedirectStandardOutput'] = $LogPath }
            if (-not [string]::IsNullOrWhiteSpace($ErrLogPath)) { $spArgs['RedirectStandardError'] = $ErrLogPath }
            $p = Start-Process @spArgs
            $sw.Stop()
            return [pscustomobject]@{
                ok = $true; status = 'running'; exitCode = 0; filedoExitCode = 0; id = [int]$p.Id; mode = 'fallback'
                durationMs = [int64][Math]::Round($sw.Elapsed.TotalMilliseconds)
                logPath = $LogPath; errLogPath = $ErrLogPath; tail = @(); errorCount = 0; killedCount = 0
            }
        }
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = $Program
        $escaped = foreach ($a in @($ArgumentList)) { Format-FileDoWinArg ([string]$a) }
        $psi.Arguments = ($escaped -join ' ')
        $psi.UseShellExecute = $false
        $psi.CreateNoWindow = $true
        $psi.RedirectStandardOutput = $true
        $psi.RedirectStandardError = $true
        $psi.StandardOutputEncoding = $global:FileDoCliUtf8NoBom
        $psi.StandardErrorEncoding = $global:FileDoCliUtf8NoBom
        if (-not [string]::IsNullOrWhiteSpace($WorkingDirectory)) { $psi.WorkingDirectory = $WorkingDirectory }
        $proc = [System.Diagnostics.Process]::Start($psi)
        $killed = 0
        try {
            $outTask = $proc.StandardOutput.ReadToEndAsync()
            $errTask = $proc.StandardError.ReadToEndAsync()
            $timeoutMs = if (-not [string]::IsNullOrWhiteSpace($Timeout)) { ConvertTo-FileDoDurationMs -Timeout $Timeout } else { -1 }
            if ($timeoutMs -gt 0) {
                if (-not $proc.WaitForExit($timeoutMs)) {
                    try { $proc.Kill(); $killed = 1 } catch { }
                    $proc.WaitForExit()
                }
            } else {
                $proc.WaitForExit()
            }
            $stdout = $outTask.GetAwaiter().GetResult()
            $stderr = $errTask.GetAwaiter().GetResult()
            $exitCode = [int]$proc.ExitCode
        } finally {
            $proc.Dispose()
        }
        $sw.Stop()
        if (-not [string]::IsNullOrWhiteSpace($LogPath)) {
            $lp = ConvertTo-FileDoFullPath $LogPath
            $ld = [IO.Path]::GetDirectoryName($lp.TrimEnd('\', '/'))
            if ($ld -and -not [IO.Directory]::Exists($ld)) { [void][IO.Directory]::CreateDirectory($ld) }
            [IO.File]::WriteAllText($lp, ($stdout + $stderr), $global:FileDoCliUtf8NoBom)
        }
        if (-not [string]::IsNullOrWhiteSpace($ErrLogPath)) {
            $ep = ConvertTo-FileDoFullPath $ErrLogPath
            $ed = [IO.Path]::GetDirectoryName($ep.TrimEnd('\', '/'))
            if ($ed -and -not [IO.Directory]::Exists($ed)) { [void][IO.Directory]::CreateDirectory($ed) }
            [IO.File]::WriteAllText($ep, $stderr, $global:FileDoCliUtf8NoBom)
        }
        $tailArr = @()
        if ($Tail -gt 0) {
            $allLines = @(($stdout + $stderr) -split "`r?`n" | Where-Object { $_.Length -gt 0 })
            if ($allLines.Count -gt $Tail) { $tailArr = @($allLines | Select-Object -Last $Tail) } else { $tailArr = $allLines }
        }
        $status = if ($killed -gt 0) { 'timeout' } elseif ($exitCode -eq 0) { 'passed' } else { 'failed' }
        $fdCode = if ($killed -gt 0) { 2 } elseif ($exitCode -eq 0) { 0 } else { 1 }
        return [pscustomobject]@{
            ok = ($fdCode -eq 0); status = $status; exitCode = $exitCode; filedoExitCode = $fdCode; id = 0; mode = 'fallback'
            durationMs = [int64][Math]::Round($sw.Elapsed.TotalMilliseconds)
            logPath = $LogPath; errLogPath = $ErrLogPath; tail = $tailArr; errorCount = 0; killedCount = $killed
        }
    } finally {
        if ($lockToken) { [void](Exit-FileDoLockNative (ConvertTo-FileDoFullPath $LockPath) $lockToken) }
    }
}

function Invoke-FileDoCommand {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][Alias('FilePath')][string]$Program,
        [string[]]$ArgumentList = @(),
        [string]$Timeout = '',
        [string]$SilenceTimeout = '',
        [string]$WorkingDirectory = '',
        [string]$LogPath = '',
        [string]$ErrLogPath = '',
        [string]$MaxLogBytes = '',
        [int]$Tail = 0,
        [int]$MaxErrors = 0,
        [string[]]$ErrorPattern = @(),
        [string]$LockPath = '',
        [string]$LockWait = '',
        [string]$LockReason = '',
        [switch]$KeepDescendants,
        [switch]$Detach
    )
    Set-StrictMode -Off
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    try {
        if (Test-FileDoCliOperation 'run') {
            $statsMode = 'filedo'
            $argsList = New-Object System.Collections.Generic.List[string]
            [void]$argsList.Add('run')
            if (-not [string]::IsNullOrWhiteSpace($Timeout) -and (Test-FileDoCliOption -Name 'run' -Option '--timeout')) {
                [void]$argsList.Add('--timeout'); [void]$argsList.Add($Timeout)
            }
            if (-not [string]::IsNullOrWhiteSpace($SilenceTimeout) -and (Test-FileDoCliOption -Name 'run' -Option '--silence-timeout')) {
                [void]$argsList.Add('--silence-timeout'); [void]$argsList.Add($SilenceTimeout)
            }
            if (-not [string]::IsNullOrWhiteSpace($WorkingDirectory) -and (Test-FileDoCliOption -Name 'run' -Option '--cwd')) {
                [void]$argsList.Add('--cwd'); [void]$argsList.Add((ConvertTo-FileDoFullPath $WorkingDirectory))
            }
            if (-not [string]::IsNullOrWhiteSpace($LogPath) -and (Test-FileDoCliOption -Name 'run' -Option '--log')) {
                [void]$argsList.Add('--log'); [void]$argsList.Add((ConvertTo-FileDoFullPath $LogPath))
            }
            if (-not [string]::IsNullOrWhiteSpace($ErrLogPath) -and (Test-FileDoCliOption -Name 'run' -Option '--err-log')) {
                [void]$argsList.Add('--err-log'); [void]$argsList.Add((ConvertTo-FileDoFullPath $ErrLogPath))
            }
            if (-not [string]::IsNullOrWhiteSpace($MaxLogBytes) -and (Test-FileDoCliOption -Name 'run' -Option '--max-log-bytes')) {
                [void]$argsList.Add('--max-log-bytes'); [void]$argsList.Add($MaxLogBytes)
            }
            if ($Tail -gt 0 -and (Test-FileDoCliOption -Name 'run' -Option '--tail')) {
                [void]$argsList.Add('--tail'); [void]$argsList.Add([string]$Tail)
            }
            if ($MaxErrors -gt 0 -and (Test-FileDoCliOption -Name 'run' -Option '--max-errors')) {
                [void]$argsList.Add('--max-errors'); [void]$argsList.Add([string]$MaxErrors)
            }
            if (Test-FileDoCliOption -Name 'run' -Option '--error-pattern') {
                foreach ($ep in @($ErrorPattern -like '?*')) { [void]$argsList.Add('--error-pattern'); [void]$argsList.Add($ep) }
            }
            if (-not [string]::IsNullOrWhiteSpace($LockPath) -and (Test-FileDoCliOption -Name 'run' -Option '--lock')) {
                [void]$argsList.Add('--lock'); [void]$argsList.Add((ConvertTo-FileDoFullPath $LockPath))
                if (-not [string]::IsNullOrWhiteSpace($LockWait) -and (Test-FileDoCliOption -Name 'run' -Option '--lock-wait')) {
                    [void]$argsList.Add('--lock-wait'); [void]$argsList.Add($LockWait)
                }
                if (-not [string]::IsNullOrWhiteSpace($LockReason) -and (Test-FileDoCliOption -Name 'run' -Option '--lock-reason')) {
                    [void]$argsList.Add('--lock-reason'); [void]$argsList.Add($LockReason)
                }
            }
            if ($KeepDescendants -and (Test-FileDoCliOption -Name 'run' -Option '--keep-descendants')) { [void]$argsList.Add('--keep-descendants') }
            if ($Detach -and (Test-FileDoCliOption -Name 'run' -Option '--detach')) { [void]$argsList.Add('--detach') }
            # For `filedo run`, `nohist` and `--json` MUST appear before `--`.
            if (Test-FileDoCliOption -Name 'run' -Option 'nohist') { [void]$argsList.Add('nohist') }
            [void]$argsList.Add('--json')
            [void]$argsList.Add('--')
            [void]$argsList.Add($Program)
            foreach ($a in @($ArgumentList)) { [void]$argsList.Add([string]$a) }
            $res = Invoke-FileDoJsonWithStdin -Operation 'run' -Arguments $argsList.ToArray() -StdinBytes ([byte[]]@()) -AllowExitCodes @(0, 1, 2) -NoTrailingFlags
            $statsExit = $res.ExitCode
            if (-not $res.Ok -or -not $res.Json.data) {
                throw "filedo run failed for '$Program' (exit $($res.ExitCode)): $($res.Friction)"
            }
            $d = $res.Json.data
            $statsOk = $true
            return [pscustomobject]@{
                ok             = ($res.ExitCode -eq 0)
                status         = [string]$d.status
                exitCode       = if ($null -ne $d.exitCode) { [int]$d.exitCode } else { [int]$res.ExitCode }
                filedoExitCode = [int]$res.ExitCode
                id             = if ($null -ne $d.id) { [int]$d.id } else { 0 }
                mode           = 'filedo'
                durationMs     = if ($null -ne $d.durationMs) { [int64]$d.durationMs } else { [int64]0 }
                logPath        = if ($d.logPath) { [string]$d.logPath } else { '' }
                errLogPath     = if ($d.errLogPath) { [string]$d.errLogPath } else { '' }
                tail           = if ($d.tail) { @($d.tail | ForEach-Object { [string]$_ }) } else { @() }
                errorCount     = if ($null -ne $d.errorCount) { [int]$d.errorCount } else { 0 }
                killedCount    = if ($null -ne $d.killedCount) { [int]$d.killedCount } else { 0 }
            }
        }
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'run' } else { '' }
        $out = Invoke-FileDoCommandNative $Program $ArgumentList $Timeout $WorkingDirectory $LogPath $ErrLogPath $Tail $LockPath $LockWait $LockReason ([bool]$Detach)
        $statsExit = $out.filedoExitCode
        $statsOk = $true
        return $out
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'run' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target $Program }
    }
}

function Get-FileDoRunStatus {
    [CmdletBinding()]
    param(
        [psobject]$Run = $null,
        [int]$Id = 0,
        [ValidateSet('auto', 'filedo', 'fallback')][string]$Mode = 'auto'
    )
    Set-StrictMode -Off
    $effectiveId = if ($null -ne $Run -and $null -ne $Run.PSObject.Properties['id'] -and $null -ne $Run.id) { [int]$Run.id } else { $Id }
    $effectiveMode = $Mode
    if ($Mode -eq 'auto' -and $null -ne $Run -and $null -ne $Run.PSObject.Properties['mode'] -and -not [string]::IsNullOrWhiteSpace([string]$Run.mode)) {
        $effectiveMode = [string]$Run.mode
    }
    if ($effectiveId -le 0) {
        return [pscustomobject]@{
            ok = $false; found = $false; running = $false; status = 'missing'; exitCode = -1; filedoExitCode = 11
            id = $effectiveId; mode = $effectiveMode; durationMs = [int64]0; logPath = ''; errLogPath = ''; killedCount = 0
        }
    }
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    try {
        $useFileDo = ($effectiveMode -eq 'filedo') -or ($effectiveMode -eq 'auto' -and (Test-FileDoCliOperation 'run'))
        if ($useFileDo) {
            $statsMode = 'filedo'
            if (-not (Test-FileDoCliOperation 'run')) {
                $statsExit = 2
                $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'run' } else { '' }
                return [pscustomobject]@{
                    ok = $false; found = $false; running = $false; status = 'unavailable'; exitCode = -1; filedoExitCode = 2
                    id = $effectiveId; mode = 'filedo'; durationMs = [int64]0; logPath = ''; errLogPath = ''; killedCount = 0
                }
            }
            $res = Invoke-FileDoJsonWithStdin -Operation 'run' -Arguments @('run', 'status', [string]$effectiveId) -StdinBytes ([byte[]]@()) -AllowExitCodes @(0, 11)
            $statsExit = [int]$res.ExitCode
            $d = if ($res.Json -and $res.Json.data) { $res.Json.data } else { $null }
            $statsOk = ($res.ExitCode -eq 0 -or $res.ExitCode -eq 11)
            $statusText = if ($null -ne $d -and $d.status) { [string]$d.status } elseif ($res.ExitCode -eq 11) { 'missing' } else { 'unknown' }
            return [pscustomobject]@{
                ok             = ($res.ExitCode -eq 0)
                found          = ($res.ExitCode -eq 0 -and $null -ne $d)
                running        = ($res.ExitCode -eq 0 -and $null -ne $d -and $statusText -eq 'running')
                status         = $statusText
                exitCode       = if ($null -ne $d -and $null -ne $d.exitCode) { [int]$d.exitCode } else { -1 }
                filedoExitCode = [int]$res.ExitCode
                id             = $effectiveId
                mode           = 'filedo'
                durationMs     = if ($null -ne $d -and $null -ne $d.durationMs) { [int64]$d.durationMs } else { [int64]0 }
                logPath        = if ($null -ne $d -and $d.logPath) { [string]$d.logPath } else { '' }
                errLogPath     = if ($null -ne $d -and $d.errLogPath) { [string]$d.errLogPath } else { '' }
                killedCount    = if ($null -ne $d -and $null -ne $d.killedCount) { [int]$d.killedCount } else { 0 }
            }
        }
        $statsMode = 'fallback'
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'run' } else { '' }
        $proc = Get-Process -Id $effectiveId -ErrorAction SilentlyContinue
        $isRunning = $false
        if ($null -ne $proc) {
            try { $isRunning = -not $proc.HasExited } catch { $isRunning = $true }
        }
        $statsExit = if ($isRunning) { 0 } else { 11 }
        $statsOk = $true
        return [pscustomobject]@{
            ok             = $true
            found          = $isRunning
            running        = $isRunning
            status         = $(if ($isRunning) { 'running' } else { 'exited' })
            exitCode       = -1
            filedoExitCode = $statsExit
            id             = $effectiveId
            mode           = 'fallback'
            durationMs     = [int64]0
            logPath        = ''
            errLogPath     = ''
            killedCount    = 0
        }
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'run status' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target ([string]$effectiveId) }
    }
}

function Stop-FileDoRun {
    [CmdletBinding()]
    param(
        [psobject]$Run = $null,
        [int]$Id = 0,
        [ValidateSet('auto', 'filedo', 'fallback')][string]$Mode = 'auto',
        [string]$Name = '',
        [string]$Wait = '5s'
    )
    Set-StrictMode -Off
    $effectiveId = if ($null -ne $Run -and $null -ne $Run.PSObject.Properties['id'] -and $null -ne $Run.id) { [int]$Run.id } else { $Id }
    $effectiveMode = $Mode
    if ($Mode -eq 'auto' -and $null -ne $Run -and $null -ne $Run.PSObject.Properties['mode'] -and -not [string]::IsNullOrWhiteSpace([string]$Run.mode)) {
        $effectiveMode = [string]$Run.mode
    }
    if ($effectiveId -le 0) {
        return [pscustomobject]@{
            ok = $true; stopped = $false; alreadyGone = $true; status = 'missing'; exitCode = -1; filedoExitCode = 11
            id = $effectiveId; mode = $effectiveMode; killedCount = 0
        }
    }
    $statsTimer = Start-FileDoStatsTimer
    $statsMode = 'fallback'
    $statsReason = ''
    $statsExit = 0
    $statsOk = $false
    try {
        $useFileDo = ($effectiveMode -eq 'filedo') -or ($effectiveMode -eq 'auto' -and (Test-FileDoCliOperation 'run'))
        if ($useFileDo) {
            $statsMode = 'filedo'
            if (-not (Test-FileDoCliOperation 'run')) {
                $statsExit = 2
                $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'run' } else { '' }
                return [pscustomobject]@{
                    ok = $false; stopped = $false; alreadyGone = $false; status = 'unavailable'; exitCode = -1; filedoExitCode = 2
                    id = $effectiveId; mode = 'filedo'; killedCount = 0
                }
            }
            $res = Invoke-FileDoJsonWithStdin -Operation 'run' -Arguments @('run', 'cancel', [string]$effectiveId) -StdinBytes ([byte[]]@()) -AllowExitCodes @(0, 11)
            $statsExit = [int]$res.ExitCode
            $d = if ($res.Json -and $res.Json.data) { $res.Json.data } else { $null }
            $statsOk = ($res.ExitCode -eq 0 -or $res.ExitCode -eq 11)
            $statusText = if ($null -ne $d -and $d.status) { [string]$d.status } elseif ($res.ExitCode -eq 11) { 'missing' } else { 'unknown' }
            return [pscustomobject]@{
                ok             = $statsOk
                stopped        = ($statusText -eq 'cancelled')
                alreadyGone    = ($res.ExitCode -eq 11 -or ($statusText -ne 'cancelled' -and $statusText -ne 'running'))
                status         = $statusText
                exitCode       = if ($null -ne $d -and $null -ne $d.exitCode) { [int]$d.exitCode } else { -1 }
                filedoExitCode = [int]$res.ExitCode
                id             = $effectiveId
                mode           = 'filedo'
                killedCount    = if ($null -ne $d -and $null -ne $d.killedCount) { [int]$d.killedCount } else { 0 }
            }
        }
        $statsMode = 'fallback'
        $statsReason = if ($null -ne $statsTimer) { Get-FileDoFallbackReason -Operation 'run' } else { '' }
        $st = Stop-FileDoProcessNative $effectiveId $Name $true $true $Wait $false
        $statsExit = [int]$st.exitCode
        $statsOk = ($st.stillRunningCount -eq 0)
        return [pscustomobject]@{
            ok             = $statsOk
            stopped        = [bool]$st.stopped
            alreadyGone    = [bool]$st.alreadyGone
            status         = $(if ($st.stopped) { 'cancelled' } elseif ($st.alreadyGone) { 'exited' } else { 'running' })
            exitCode       = -1
            filedoExitCode = [int]$st.exitCode
            id             = $effectiveId
            mode           = 'fallback'
            killedCount    = [int]$st.stoppedCount
        }
    } catch {
        if ($statsExit -eq 0) { $statsExit = 1 }
        throw
    } finally {
        if ($null -ne $statsTimer) { Write-FileDoStatsRecord -Timer $statsTimer -Operation 'run cancel' -Mode $statsMode -FallbackReason $statsReason -ExitCode $statsExit -Ok $statsOk -ItemCount 1 -Target ([string]$effectiveId) }
    }
}
