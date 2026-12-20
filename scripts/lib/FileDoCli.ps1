<#
.SYNOPSIS
    Shared FileDO CLI wrapper with capability probing, friction detection, and native fallbacks.

.DESCRIPTION
    Dot-sourced helper library for repository build, packaging, staging, and automation scripts
    (FMSWIN-0865 / FMSWIN-0891 / FMSWIN-0852 / filedo:FILEDO-0312 / canon:CANONR-0463).
    Compatible with both PowerShell 7 (pwsh) and Windows PowerShell 5.1 (powershell).

    Probes `filedo commands --json` once per process (cached; resettable via Reset-FileDoCliCache),
    appends `nohist` ONLY on operations whose `options` list in `commands --json` advertises `nohist`
    (handling both pre- and post-FILEDO-0338 FileDO builds), appends `--json` on every call, checks
    process-vs-JSON `exitCode` parity, emits warnings/telemetry on CLI/JSON friction, and falls back
    cleanly to native PowerShell/.NET operations when `filedo.exe` is absent (e.g., CI runners),
    disabled (`FILEDO_CLI_DISABLE=1`), or lacks the requested operation/option.

    Environment variables:
      FILEDO_CLI_DISABLE=1       Force native PowerShell/.NET fallbacks.
      FILEDO_CLI_EXE=<path>      Explicit path to filedo.exe (checked before PATH and default path).
      FILEDO_CLI_FRICTION_LOG    Optional JSONL file path to append structured friction records.
#>

if (-not (Get-Variable -Name 'FileDoCliProbed' -Scope Script -ErrorAction SilentlyContinue)) {
    $script:FileDoCliProbed = $false
}
if (-not (Get-Variable -Name 'FileDoCliCache' -Scope Script -ErrorAction SilentlyContinue)) {
    $script:FileDoCliCache = $null
}

function Reset-FileDoCliCache {
    $script:FileDoCliCache = $null
    $script:FileDoCliProbed = $false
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

function Invoke-FileDoExe {
    # FileDO writes UTF-8; PowerShell decodes a native program with the console encoding (cp866 damages non-ASCII).
    param(
        [Parameter(Mandatory)][string]$Exe,
        [Parameter(Mandatory)][string[]]$Arguments
    )
    $saved = $null
    try {
        $saved = [Console]::OutputEncoding
        [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
    } catch {
        $saved = $null
    }
    try {
        & $Exe @Arguments 2>&1
    } finally {
        if ($null -ne $saved) {
            try { [Console]::OutputEncoding = $saved } catch { }
        }
    }
}

function Resolve-FileDoCli {
    if ($env:FILEDO_CLI_DISABLE -eq '1') {
        return $null
    }
    if ($script:FileDoCliProbed) {
        return $script:FileDoCliCache
    }
    $script:FileDoCliProbed = $true

    $candidates = New-Object System.Collections.Generic.List[string]
    if (-not [string]::IsNullOrWhiteSpace($env:FILEDO_CLI_EXE)) {
        [void]$candidates.Add($env:FILEDO_CLI_EXE)
    }
    # An extensionless 'filedo' (Git Bash shim) opens the "Select an app" dialog: keep entries with an extension.
    $cmd = Get-Command filedo -CommandType Application -All -ErrorAction SilentlyContinue |
        Where-Object { $env:OS -ne 'Windows_NT' -or [IO.Path]::GetExtension($_.Source) } |
        Select-Object -First 1
    if ($cmd -and $cmd.Source) {
        [void]$candidates.Add($cmd.Source)
    }
    [void]$candidates.Add('C:\GD\tc\SZA\_APP\filedo.exe')

    $exe = $null
    foreach ($c in $candidates) {
        if ($c -and (Test-Path -LiteralPath $c -PathType Leaf)) {
            $exe = $c
            break
        }
    }
    if (-not $exe) {
        $script:FileDoCliCache = $null
        return $null
    }

    $ops = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    $noHistOps = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    $opOptions = New-Object 'System.Collections.Hashtable' ([System.StringComparer]::OrdinalIgnoreCase)
    $prevEap = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $raw = Invoke-FileDoExe -Exe $exe -Arguments @('commands', '--json')
        $code = $LASTEXITCODE
        $ErrorActionPreference = $prevEap
        $text = ($raw | Out-String).Trim()
        if ($code -ne 0 -or -not $text) {
            $friction = "friction on 'commands --json': exit=$code"
            $hint = "Ensure 'filedo commands --json' returns exit 0 and valid JSON."
            Write-Warning "[filedo-cli] $friction | fix: $hint"
            Write-FileDoFrictionRecord -Operation 'commands' -Arguments @('commands', '--json') -ExitCode $code -Friction $friction -FixHint $hint -RawTail $text
            $script:FileDoCliCache = $null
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
                        if ($optSet.Contains('nohist')) {
                            [void]$noHistOps.Add($opName)
                        }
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
                        if ($optSet.Contains('nohist')) {
                            [void]$noHistOps.Add($cName)
                        }
                    }
                }
            }
        }
        $global:LASTEXITCODE = 0
    } catch {
        $ErrorActionPreference = $prevEap
        $friction = "friction probing '$exe commands --json': $($_.Exception.Message)"
        $hint = "Ensure 'filedo commands --json' outputs valid UTF-8 JSON."
        Write-Warning "[filedo-cli] $friction | fix: $hint"
        Write-FileDoFrictionRecord -Operation 'commands' -Arguments @('commands', '--json') -ExitCode -1 -Friction $friction -FixHint $hint -RawTail $_.Exception.Message
        $script:FileDoCliCache = $null
        return $null
    }

    $script:FileDoCliCache = @{
        Exe       = $exe
        Ops       = $ops
        NoHistOps = $noHistOps
        OpOptions = $opOptions
    }
    return $script:FileDoCliCache
}

function Test-FileDoCliOperation {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Name
    )
    $cli = Resolve-FileDoCli
    if ($null -eq $cli) { return $false }
    return $cli.Ops.Contains($Name)
}

function Test-FileDoCliOption {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Name,
        [Parameter(Mandatory)][string]$Option
    )
    $cli = Resolve-FileDoCli
    if ($null -eq $cli -or -not $cli.OpOptions) { return $false }
    if (-not $cli.OpOptions.ContainsKey($Name)) { return $false }
    return $cli.OpOptions[$Name].Contains($Option)
}

function Invoke-FileDoJson {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Operation,
        [Parameter(Mandatory)][string[]]$Arguments,
        [int[]]$AllowExitCodes = @(0)
    )
    $cli = Resolve-FileDoCli
    if ($null -eq $cli -or -not $cli.Ops.Contains($Operation)) {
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

    $argv = New-Object System.Collections.Generic.List[string]
    foreach ($a in $Arguments) {
        if ($null -ne $a -and $a -ne '') { [void]$argv.Add([string]$a) }
    }
    if ($cli.NoHistOps.Contains($Operation) -and ($argv -notcontains 'nohist') -and ($argv -notcontains 'no_history')) {
        [void]$argv.Add('nohist')
    }
    if ($argv -notcontains '--json') {
        [void]$argv.Add('--json')
    }

    $prevEap = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $rawLines = @(Invoke-FileDoExe -Exe $cli.Exe -Arguments @($argv.ToArray()))
        $exitCode = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prevEap
    }

    $rawText = ($rawLines | ForEach-Object { [string]$_ }) -join "`n"
    $lastLine = @($rawLines | ForEach-Object { ([string]$_).Trim() } | Where-Object { $_ }) | Select-Object -Last 1

    $parsed = $null
    $parseErr = $null
    if ($lastLine -and $lastLine.StartsWith('{')) {
        try {
            $parsed = $lastLine | ConvertFrom-Json
        } catch {
            $parseErr = $_.Exception.Message
        }
    } elseif ($lastLine) {
        $parseErr = "non-JSON output: $lastLine"
    } else {
        $parseErr = 'empty output'
    }

    $friction = $null
    if ($parseErr) {
        $friction = "JSON parse friction on '$Operation' (exit $exitCode): $parseErr"
    } elseif ($parsed.PSObject.Properties['exitCode'] -and [int]$parsed.exitCode -ne $exitCode) {
        $friction = "ExitCode mismatch on '$Operation': process=$exitCode json=$($parsed.exitCode)"
    } elseif ($AllowExitCodes -notcontains $exitCode) {
        $msg = if ($parsed.PSObject.Properties['message'] -and $parsed.message) { [string]$parsed.message } else { $lastLine }
        $friction = "Command '$Operation' exited $($exitCode): $msg"
    }

    $fixHint = $null
    if ($friction) {
        $fixHint = Get-FileDoFrictionFixHint -Operation $Operation -ExitCode $exitCode -FrictionText $friction -RawText $rawText
        Write-Warning "[filedo-cli] $friction | fix: $fixHint"
        Write-FileDoFrictionRecord -Operation $Operation -Arguments $argv.ToArray() -ExitCode $exitCode -Friction $friction -FixHint $fixHint -RawTail $rawText
    }

    $ok = ($AllowExitCodes -contains $exitCode) -and ($null -ne $parsed)
    if ($ok) {
        $global:LASTEXITCODE = 0
    }
    return [pscustomobject]@{
        Available = $true
        Ok        = $ok
        ExitCode  = $exitCode
        Json      = $parsed
        Raw       = $rawText
        Friction  = $friction
        FixHint   = $fixHint
    }
}

function ConvertTo-FileDoFullPath([string]$Path) {
    if ([IO.Path]::IsPathRooted($Path)) {
        return [IO.Path]::GetFullPath($Path)
    }
    return [IO.Path]::GetFullPath((Join-Path (Get-Location).Path $Path))
}

function Get-FileDoSha256 {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [switch]$Upper
    )
    $full = ConvertTo-FileDoFullPath $Path
    $res = Invoke-FileDoJson -Operation 'hash' -Arguments @('hash', $full)
    if ($res.Available) {
        if (-not $res.Ok -or -not $res.Json.data -or -not $res.Json.data.hash) {
            throw "filedo hash failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
        }
        $hex = [string]$res.Json.data.hash
        if ($Upper) { return $hex.ToUpperInvariant() }
        return $hex.ToLowerInvariant()
    }
    $hex = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash
    if ($Upper) { return $hex.ToUpperInvariant() }
    return $hex.ToLowerInvariant()
}

function Get-FileDoDirSha256Map {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [switch]$Upper
    )
    $full = ConvertTo-FileDoFullPath $Path
    $map = @{}
    if (-not (Test-Path -LiteralPath $full -PathType Container)) {
        return $map
    }

    $res = Invoke-FileDoJson -Operation 'hash' -Arguments @('hash', $full)
    if ($res.Available) {
        if (-not $res.Ok -or -not $res.Json.data) {
            throw "filedo hash failed for folder '$Path' (exit $($res.ExitCode)): $($res.Friction)"
        }
        foreach ($entry in @($res.Json.data.files)) {
            if (-not $entry -or -not $entry.path -or -not $entry.hash) { continue }
            $rel = ([string]$entry.path) -replace '\\', '/'
            $hex = [string]$entry.hash
            $hex = if ($Upper) { $hex.ToUpperInvariant() } else { $hex.ToLowerInvariant() }
            $map[$rel] = $hex
            $abs = [IO.Path]::GetFullPath((Join-Path $full ($rel -replace '/', '\')))
            $map[$abs] = $hex
        }
        return $map
    }

    $basePrefix = $full.TrimEnd('\', '/') + '\'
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
    }
    return $map
}

function Copy-FileDoItem {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Source,
        [Parameter(Mandatory)][string]$Destination,
        [switch]$Replace,
        [switch]$Permanent
    )
    $srcFull = ConvertTo-FileDoFullPath $Source
    $dstFull = ConvertTo-FileDoFullPath $Destination

    if (Test-FileDoCliOperation 'copy') {
        $srcIsDir = Test-Path -LiteralPath $srcFull -PathType Container
        if ($srcIsDir) {
            if (-not (Test-Path -LiteralPath $dstFull -PathType Container)) {
                [void][IO.Directory]::CreateDirectory($dstFull)
            }
        } else {
            $dstParent = if (Test-Path -LiteralPath $dstFull -PathType Container) { $dstFull } else { Split-Path -Parent $dstFull }
            if ($dstParent -and -not (Test-Path -LiteralPath $dstParent -PathType Container)) {
                [void][IO.Directory]::CreateDirectory($dstParent)
            }
        }

        $argsList = New-Object System.Collections.Generic.List[string]
        [void]$argsList.Add('copy')
        [void]$argsList.Add($srcFull)
        [void]$argsList.Add($dstFull)
        if ($Replace) { [void]$argsList.Add('replace') }
        if ($Permanent) { [void]$argsList.Add('--permanent') }
        $allow = if ($Replace) { @(0) } else { @(0, 2) }
        $res = Invoke-FileDoJson -Operation 'copy' -Arguments $argsList.ToArray() -AllowExitCodes $allow
        if (-not $res.Ok) {
            throw "filedo copy failed '$Source' -> '$Destination' (exit $($res.ExitCode)): $($res.Friction)"
        }
        return
    }

    if (Test-Path -LiteralPath $srcFull -PathType Container) {
        if (-not (Test-Path -LiteralPath $dstFull -PathType Container)) {
            [void][IO.Directory]::CreateDirectory($dstFull)
        }
        foreach ($child in (Get-ChildItem -LiteralPath $srcFull -Force)) {
            Copy-Item -LiteralPath $child.FullName -Destination (Join-Path $dstFull $child.Name) -Recurse -Force:$Replace
        }
    } else {
        $dstParent = if (Test-Path -LiteralPath $dstFull -PathType Container) { $dstFull } else { Split-Path -Parent $dstFull }
        if ($dstParent -and -not (Test-Path -LiteralPath $dstParent -PathType Container)) {
            [void][IO.Directory]::CreateDirectory($dstParent)
        }
        Copy-Item -LiteralPath $srcFull -Destination $dstFull -Force:$Replace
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
    $srcFull = ConvertTo-FileDoFullPath $Source
    $dstFull = ConvertTo-FileDoFullPath $Destination

    $dstParent = if (Test-Path -LiteralPath $dstFull -PathType Container) { $dstFull } else { Split-Path -Parent $dstFull }
    if ($dstParent -and -not (Test-Path -LiteralPath $dstParent -PathType Container)) {
        [void][IO.Directory]::CreateDirectory($dstParent)
    }

    if (Test-FileDoCliOperation 'move') {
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
        $res = Invoke-FileDoJson -Operation 'move' -Arguments $argsList.ToArray() -AllowExitCodes @(0)
        if (-not $res.Ok) {
            throw "filedo move failed '$Source' -> '$Destination' (exit $($res.ExitCode)): $($res.Friction)"
        }
        return
    }

    Move-Item -LiteralPath $srcFull -Destination $dstFull -Force:$Replace
}

function Remove-FileDoItem {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [switch]$Permanent,
        [switch]$IgnoreErrors
    )
    $full = ConvertTo-FileDoFullPath $Path
    if (-not (Test-Path -LiteralPath $full)) {
        return
    }

    if (Test-FileDoCliOperation 'delete') {
        $argsList = New-Object System.Collections.Generic.List[string]
        [void]$argsList.Add('delete')
        [void]$argsList.Add($full)
        [void]$argsList.Add('--yes')
        if ($Permanent) { [void]$argsList.Add('--permanent') }
        $res = Invoke-FileDoJson -Operation 'delete' -Arguments $argsList.ToArray() -AllowExitCodes @(0, 11)
        if ($res.Ok -and -not (Test-Path -LiteralPath $full)) {
            return
        }
        if ($res.ExitCode -eq 11 -and -not (Test-Path -LiteralPath $full)) {
            return
        }
        if ($IgnoreErrors) {
            Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction SilentlyContinue
            return
        }
        throw "filedo delete failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
    }

    if ($IgnoreErrors) {
        Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction SilentlyContinue
    } else {
        Remove-Item -LiteralPath $full -Recurse -Force
    }
}

function New-FileDoZip {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Source,
        [Parameter(Mandatory)][string]$Destination,
        [switch]$IncludeRoot
    )
    $srcFull = ConvertTo-FileDoFullPath $Source
    $dstFull = ConvertTo-FileDoFullPath $Destination
    $dstParent = Split-Path -Parent $dstFull
    if ($dstParent -and -not (Test-Path -LiteralPath $dstParent -PathType Container)) {
        [void][IO.Directory]::CreateDirectory($dstParent)
    }
    if (Test-Path -LiteralPath $dstFull) {
        Remove-FileDoItem -Path $dstFull -Permanent
    }

    $canBackupIncludeRoot = (-not $IncludeRoot) -or (Test-FileDoCliOption -Name 'backup' -Option '--include-root')
    if ($canBackupIncludeRoot -and (Test-Path -LiteralPath $srcFull -PathType Container) -and (Test-FileDoCliOperation 'backup')) {
        $backupArgs = New-Object System.Collections.Generic.List[string]
        [void]$backupArgs.Add('backup')
        [void]$backupArgs.Add($srcFull)
        [void]$backupArgs.Add('to')
        [void]$backupArgs.Add($dstFull)
        if ($IncludeRoot) { [void]$backupArgs.Add('--include-root') }
        [void]$backupArgs.Add('y')
        $res = Invoke-FileDoJson -Operation 'backup' -Arguments $backupArgs.ToArray()
        if ($res.Ok -and (Test-Path -LiteralPath $dstFull -PathType Leaf)) {
            return
        }
        throw "filedo backup failed '$Source' -> '$Destination' (exit $($res.ExitCode)): $($res.Friction)"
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
}

function Compare-FileDoFolders {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Source,
        [Parameter(Mandatory)][string]$Destination,
        [switch]$ByHash
    )
    $srcFull = ConvertTo-FileDoFullPath $Source
    $dstFull = ConvertTo-FileDoFullPath $Destination

    if (Test-FileDoCliOperation 'compare') {
        $argsList = New-Object System.Collections.Generic.List[string]
        [void]$argsList.Add('compare')
        [void]$argsList.Add($srcFull)
        [void]$argsList.Add($dstFull)
        [void]$argsList.Add('--strict')
        if ($ByHash) { [void]$argsList.Add('--by-hash') }
        $res = Invoke-FileDoJson -Operation 'compare' -Arguments $argsList.ToArray() -AllowExitCodes @(0, 1)
        if (-not $res.Ok) {
            throw "filedo compare failed '$Source' vs '$Destination' (exit $($res.ExitCode)): $($res.Friction)"
        }
        $nums = if ($res.Json.PSObject.Properties['numbers']) { $res.Json.numbers } else { $null }
        $items = if ($res.Json.PSObject.Properties['items']) { @($res.Json.items) } else { @() }
        return [pscustomobject]@{
            Equal          = ($res.ExitCode -eq 0)
            ExitCode       = $res.ExitCode
            SameFiles      = if ($nums -and $nums.PSObject.Properties['sameFiles']) { [int]$nums.sameFiles } else { 0 }
            DifferentFiles = if ($nums -and $nums.PSObject.Properties['differentFiles']) { [int]$nums.differentFiles } else { 0 }
            OnlyInSource   = if ($nums -and $nums.PSObject.Properties['onlyInSource']) { [int]$nums.onlyInSource } else { 0 }
            OnlyInTarget   = if ($nums -and $nums.PSObject.Properties['onlyInTarget']) { [int]$nums.onlyInTarget } else { 0 }
            Items          = $items
            Raw            = $res.Json
        }
    }

    if (-not (Test-Path -LiteralPath $srcFull -PathType Container)) { throw "Compare-FileDoFolders: source folder not found: $Source" }
    if (-not (Test-Path -LiteralPath $dstFull -PathType Container)) { throw "Compare-FileDoFolders: destination folder not found: $Destination" }

    $srcPrefix = $srcFull.TrimEnd('\', '/') + '\'
    $dstPrefix = $dstFull.TrimEnd('\', '/') + '\'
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
    return [pscustomobject]@{
        Equal          = $equal
        ExitCode       = if ($equal) { 0 } else { 1 }
        SameFiles      = $same
        DifferentFiles = $diff
        OnlyInSource   = $onlySrc
        OnlyInTarget   = $onlyDst
        Items          = $items.ToArray()
        Raw            = $null
    }
}

function Get-FileDoProcesses {
    [CmdletBinding()]
    param(
        [string]$Name = ''
    )
    $argsList = New-Object System.Collections.Generic.List[string]
    [void]$argsList.Add('query')
    [void]$argsList.Add('processes')
    if (-not [string]::IsNullOrWhiteSpace($Name)) {
        $exeName = if ($Name.EndsWith('.exe', [System.StringComparison]::OrdinalIgnoreCase)) { $Name } else { "$Name.exe" }
        [void]$argsList.Add('--name')
        [void]$argsList.Add($exeName)
    }
    $res = Invoke-FileDoJson -Operation 'query processes' -Arguments $argsList.ToArray()
    if ($res.Available -and $res.Ok -and $res.Json.data) {
        return @($res.Json.data.processes)
    }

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
    if ($null -eq (Resolve-FileDoCli)) {
        $short = [IO.Path]::GetFileNameWithoutExtension($Name)
        return (@(Get-Process -Name $short -ErrorAction SilentlyContinue).Count -gt 0)
    }
    $found = @(Get-FileDoProcesses -Name $Name)
    return ($found.Count -gt 0)
}

function Get-FileDoSystemInfo {
    [CmdletBinding()]
    param()
    $res = Invoke-FileDoJson -Operation 'query system' -Arguments @('query', 'system')
    if ($res.Available -and $res.Ok -and $res.Json.data) {
        return $res.Json.data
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

    return [pscustomobject]@{
        architecture           = $arch
        osVersion              = $osVer
        logicalProcessors      = [Environment]::ProcessorCount
        processorName          = $procName
        totalPhysicalBytes     = $totalBytes
        availablePhysicalBytes = $availBytes
        uptimeSeconds          = $uptimeSec
    }
}

function Wait-FileDoPid {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][int]$ProcessId,
        [string]$Timeout = '10s'
    )
    # Accept exit code 11 (process already exited / does not exist) alongside 0 as exited.
    $res = Invoke-FileDoJson -Operation 'wait' -Arguments @('wait', '--pid', [string]$ProcessId, '--timeout', $Timeout) -AllowExitCodes @(0, 2, 11)
    if ($res.Available) {
        return ($res.ExitCode -eq 0 -or $res.ExitCode -eq 11)
    }
    try {
        $p = Get-Process -Id $ProcessId -ErrorAction SilentlyContinue
        if (-not $p) { return $true }
        $ms = ConvertTo-FileDoDurationMs -Timeout $Timeout
        return $p.WaitForExit($ms)
    } catch {
        return $true
    }
}

function Wait-FileDoPath {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][ValidateSet('exists', 'absent', 'stable', 'unlocked')][string]$Condition,
        [string]$Timeout = '10s'
    )
    $full = ConvertTo-FileDoFullPath $Path
    $res = Invoke-FileDoJson -Operation 'wait' -Arguments @('wait', $full, "--$Condition", '--timeout', $Timeout) -AllowExitCodes @(0, 2)
    if ($res.Available) {
        return ($res.ExitCode -eq 0)
    }
    $ms = ConvertTo-FileDoDurationMs -Timeout $Timeout
    $deadline = [datetime]::UtcNow.AddMilliseconds($ms)
    $lastLen = -1L
    while ($true) {
        $exists = Test-Path -LiteralPath $full
        if ($Condition -eq 'exists' -and $exists) { return $true }
        if ($Condition -eq 'absent' -and -not $exists) { return $true }
        if ($Condition -eq 'unlocked' -and $exists -and (Test-Path -LiteralPath $full -PathType Leaf)) {
            try {
                $fs = [IO.File]::Open($full, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
                $fs.Dispose()
                return $true
            } catch { }
        }
        if ($Condition -eq 'stable' -and $exists -and (Test-Path -LiteralPath $full -PathType Leaf)) {
            $len = (Get-Item -LiteralPath $full).Length
            if ($lastLen -ge 0 -and $len -eq $lastLen) { return $true }
            $lastLen = $len
        }
        if ([datetime]::UtcNow -ge $deadline) { break }
        Start-Sleep -Milliseconds 100
    }
    return $false
}

function Get-FileDoTextInfo {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [switch]$OnlyMixed,
        [switch]$OnlyIssues
    )
    $full = ConvertTo-FileDoFullPath $Path
    $argsList = New-Object System.Collections.Generic.List[string]
    [void]$argsList.Add('text-info')
    [void]$argsList.Add($full)
    if ($OnlyMixed) { [void]$argsList.Add('--only-mixed') }
    if ($OnlyIssues) { [void]$argsList.Add('--only-issues') }
    $res = Invoke-FileDoJson -Operation 'text-info' -Arguments $argsList.ToArray() -AllowExitCodes @(0)
    if ($res.Available) {
        if (-not $res.Ok) {
            throw "filedo text-info failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
        }
        return $res.Json.data
    }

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
    return [pscustomobject]@{ files = $items.ToArray() }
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
    $oldFull = ConvertTo-FileDoFullPath $OldFile
    $newFull = ConvertTo-FileDoFullPath $NewFile

    if (Test-FileDoCliOperation 'replace-text') {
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
        $res = Invoke-FileDoJson -Operation 'replace-text' -Arguments $argsList.ToArray() -AllowExitCodes @(0)
        if (-not $res.Ok) {
            throw "filedo replace-text failed (exit $($res.ExitCode)): $($res.Friction)"
        }
        return $res.Json.data
    }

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
            [IO.File]::WriteAllText($full, $updated, (New-Object System.Text.UTF8Encoding($false)))
        }
    }
    return [pscustomobject]@{ replacements = $total; dryRun = [bool]$DryRun }
}

function Get-FileDoArchiveEntries {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path
    )
    $full = ConvertTo-FileDoFullPath $Path
    if (Test-FileDoCliOperation 'archive list') {
        $res = Invoke-FileDoJson -Operation 'archive list' -Arguments @('archive', 'list', $full) -AllowExitCodes @(0)
        if (-not $res.Ok -or -not $res.Json.data) {
            throw "filedo archive list failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
        }
        $list = New-Object System.Collections.Generic.List[object]
        foreach ($e in @($res.Json.data.entries)) {
            if (-not $e) { continue }
            $ep = ([string]$e.path) -replace '\\', '/'
            $trimmed = $ep.TrimEnd('/')
            $leaf = if ($trimmed) { [IO.Path]::GetFileName($trimmed) } else { '' }
            [void]$list.Add([pscustomobject]@{
                path             = $ep
                name             = $leaf
                isDir            = [bool]$e.dir
                uncompressedSize = [int64]$e.uncompressedSize
                compressedSize   = [int64]$e.compressedSize
                crc32            = [string]$e.crc32
            })
        }
        return @($list.ToArray())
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

function Expand-FileDoArchiveEntry {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ArchivePath,
        [Parameter(Mandatory)][string]$EntryPath,
        [Parameter(Mandatory)][string]$Destination,
        [switch]$Replace
    )
    $arcFull = ConvertTo-FileDoFullPath $ArchivePath
    $dstFull = ConvertTo-FileDoFullPath $Destination
    $dstParent = Split-Path -Parent $dstFull
    if ($dstParent -and -not (Test-Path -LiteralPath $dstParent -PathType Container)) {
        [void][IO.Directory]::CreateDirectory($dstParent)
    }

    if (Test-FileDoCliOperation 'archive extract') {
        $argsList = New-Object System.Collections.Generic.List[string]
        [void]$argsList.Add('archive')
        [void]$argsList.Add('extract')
        [void]$argsList.Add($arcFull)
        [void]$argsList.Add('--entry')
        [void]$argsList.Add($EntryPath)
        [void]$argsList.Add('--out')
        [void]$argsList.Add($dstFull)
        if ($Replace) { [void]$argsList.Add('--replace') }
        $res = Invoke-FileDoJson -Operation 'archive extract' -Arguments $argsList.ToArray() -AllowExitCodes @(0)
        if (-not $res.Ok) {
            throw "filedo archive extract failed for '$ArchivePath!$EntryPath' (exit $($res.ExitCode)): $($res.Friction)"
        }
        return
    }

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
    } finally {
        $zip.Dispose()
    }
}

function Get-FileDoDirectories {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [int]$Depth = 1,
        [string]$Name = ''
    )
    $full = ConvertTo-FileDoFullPath $Path
    if (-not (Test-Path -LiteralPath $full -PathType Container)) {
        return @()
    }

    if ((Test-FileDoCliOperation 'list') -and (Test-FileDoCliOption -Name 'list' -Option '--type')) {
        $argsList = New-Object System.Collections.Generic.List[string]
        [void]$argsList.Add('list')
        [void]$argsList.Add($full)
        [void]$argsList.Add('--type')
        [void]$argsList.Add('dir')
        if ($Depth -gt 0) {
            [void]$argsList.Add('--depth')
            [void]$argsList.Add([string]$Depth)
        }
        if (-not [string]::IsNullOrWhiteSpace($Name)) {
            [void]$argsList.Add('--name')
            [void]$argsList.Add($Name)
        }
        $res = Invoke-FileDoJson -Operation 'list' -Arguments $argsList.ToArray() -AllowExitCodes @(0)
        if (-not $res.Ok) {
            throw "filedo list --type dir failed for '$Path' (exit $($res.ExitCode)): $($res.Friction)"
        }
        $list = New-Object System.Collections.Generic.List[object]
        foreach ($e in @($res.Json.data.entries)) {
            if (-not $e -or -not $e.path) { continue }
            $rel = ([string]$e.path) -replace '\\', '/'
            $abs = [IO.Path]::GetFullPath((Join-Path $full ($rel -replace '/', '\')))
            [void]$list.Add([pscustomobject]@{
                path     = $rel
                name     = [string]$e.name
                fullPath = $abs
            })
        }
        return @($list.ToArray())
    }

    $basePrefix = $full.TrimEnd('\', '/') + '\'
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
    return @($out.ToArray())
}
