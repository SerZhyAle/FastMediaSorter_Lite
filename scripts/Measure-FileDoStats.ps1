<#
.SYNOPSIS
    Paired live-filedo vs FILEDO_CLI_DISABLE=1 native benchmark and parity verifier (FMSWIN-1184).

.DESCRIPTION
    Exercises scripts/lib/FileDoCli.ps1 helpers in both live FileDO mode and native PowerShell/.NET
    fallback mode (FILEDO_CLI_DISABLE=1), records JSONL telemetry via FILEDO_CLI_STATS_LOG, verifies
    answer and exit-code parity, computes median filedoMs vs nativeMs and slowdown ratios, and flags
    slowdowns and parity defects for FileDO optimization tickets.

    Hand-run check (CHECK-VERDICT):
      0 - PASS (all parity checks matched; slowdowns are reported as telemetry unless -FailOnSlowdown)
      1 - FAIL (parity mismatch, helper error, or slowdown with -FailOnSlowdown)
      2 - COULD NOT VERIFY (filedo.exe unavailable or unexpected harness failure)
#>
[CmdletBinding()]
param(
    [int]$Iterations = 3,
    [double]$SlowdownThreshold = 1.5,
    [string]$OutJson = '',
    [string]$StatsLog = '',
    [switch]$FailOnSlowdown
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$global:LASTEXITCODE = 0

$repoRoot = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'Measure-FileDoStats' 2 'the benchmark itself failed'
}

Write-Subject 'Measure-FileDoStats' "paired live filedo vs FILEDO_CLI_DISABLE=1 on scripts/lib/FileDoCli.ps1; $(Get-TreeLabel $repoRoot)"

$helperPath = Join-Path $PSScriptRoot 'lib\FileDoCli.ps1'
if (-not (Test-Path -LiteralPath $helperPath -PathType Leaf)) { # native: bootstrap guard before loading FileDoCli.ps1
    Exit-Verdict 'Measure-FileDoStats' 2 'scripts/lib/FileDoCli.ps1 missing'
}
. $helperPath

if ($Iterations -lt 1) { $Iterations = 1 }

$savedDisable = $env:FILEDO_CLI_DISABLE
$savedStats = $env:FILEDO_CLI_STATS_LOG
Remove-Item Env:FILEDO_CLI_DISABLE -ErrorAction SilentlyContinue
Reset-FileDoCliCache

$cli = Resolve-FileDoCli
if ($null -eq $cli) {
    if ($null -ne $savedDisable) { $env:FILEDO_CLI_DISABLE = $savedDisable }
    Exit-Verdict 'Measure-FileDoStats' 2 'filedo.exe not available on this host'
}

$scratch = Join-Path $repoRoot ('temp\FMSWIN-1184\bench-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$statsPath = if ($StatsLog) { $StatsLog } else { Join-Path $scratch 'stats.jsonl' }
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

function Get-Median([double[]]$Values) {
    $sorted = @($Values | Sort-Object)
    if ($sorted.Count -eq 0) { return 0.0 }
    $mid = [int][Math]::Floor($sorted.Count / 2)
    if (($sorted.Count % 2) -eq 1) { return [double]$sorted[$mid] }
    return ([double]$sorted[$mid - 1] + [double]$sorted[$mid]) / 2.0
}

function Measure-Call([scriptblock]$Action) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $exitCode = 0
    $err = ''
    $val = $null
    try {
        $val = & $Action
    } catch {
        $exitCode = 1
        $err = $_.Exception.Message
    }
    $sw.Stop()
    return [pscustomobject]@{
        ElapsedMs = [Math]::Round($sw.Elapsed.TotalMilliseconds, 3)
        ExitCode  = $exitCode
        Error     = $err
        Value     = $val
    }
}

function Set-Mode([bool]$Live) {
    if ($Live) {
        Remove-Item Env:FILEDO_CLI_DISABLE -ErrorAction SilentlyContinue
    } else {
        $env:FILEDO_CLI_DISABLE = '1'
    }
    Reset-FileDoCliCache
}

function Compare-StringList([string[]]$A, [string[]]$B) {
    if ($A.Count -ne $B.Count) { return $false }
    for ($i = 0; $i -lt $A.Count; $i++) {
        if ($A[$i] -cne $B[$i]) { return $false }
    }
    return $true
}

$results = New-Object System.Collections.Generic.List[object]
$defects = 0
$slowdowns = 0

try {
    [void](New-FileDoDirectory -Path $scratch)
    $statsDir = Split-Path -Parent $statsPath
    if ($statsDir -and -not (Test-FileDoPath -Path $statsDir -PathType Container)) {
        [void](New-FileDoDirectory -Path $statsDir)
    }
    if (Test-FileDoPath -Path $statsPath -PathType Leaf) {
        Remove-FileDoItem -Path $statsPath -Permanent
    }

    # Build deterministic fixture tree (including hidden file and nested dirs)
    $srcDir = Join-Path $scratch 'src'
    $subA = Join-Path $srcDir 'aaa'
    $subB = Join-Path $srcDir 'bbb'
    $deepB = Join-Path $subB 'deep'
    $tarSrc = Join-Path $scratch 'tar-src'
    [void](New-FileDoDirectory -Path @($subA, $deepB, $tarSrc))

    $fRoot = Join-Path $srcDir 'root.txt'
    $fHid = Join-Path $srcDir '.hidden.txt'
    $fSmall = Join-Path $subA 'small.txt'
    $fMid = Join-Path $subB 'mid.txt'
    $fBig = Join-Path $deepB 'big.txt'
    $fLog = Join-Path $subB 'note.log'
    [void](Write-FileDoText -Path (Join-Path $tarSrc 'run.sh') -Text "#!/bin/sh`n" -Replace)
    [void](Write-FileDoText -Path (Join-Path $tarSrc 'readme.txt') -Text "ok`n" -Replace)

    [void](Write-FileDoText -Path $fRoot -Text "root-1`n" -Replace)
    [void](Write-FileDoText -Path $fHid -Text "hid`n" -Replace)
    [IO.File]::SetAttributes($fHid, [IO.FileAttributes]::Hidden) # native: set Hidden file attribute on fixture (no FileDoCli attrib helper)
    [void](Write-FileDoText -Path $fSmall -Text "small-12`n" -Replace)
    [void](Write-FileDoText -Path $fMid -Text "mid-1234567890`n" -Replace)
    [void](Write-FileDoText -Path $fBig -Text (('B' * 512) + "`n") -Replace)
    [void](Write-FileDoText -Path $fLog -Text "log-entry`n" -Replace)

    # Local loopback HTTP server for Wave-2 fetch/port benchmarks (no external network)
    $httpBodyBytes = [Text.Encoding]::UTF8.GetBytes("bench-fetch-payload`n")
    $httpSha = ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($httpBodyBytes))).Replace('-', '').ToLowerInvariant()
    $httpListener = New-Object System.Net.Sockets.TcpListener ([System.Net.IPAddress]::Loopback, 0)
    $httpListener.Start()
    $httpPort = ([System.Net.IPEndPoint]$httpListener.LocalEndpoint).Port
    $httpJob = [powershell]::Create().AddScript({
        param($l, $body)
        while ($true) {
            $c = $null
            try { $c = $l.AcceptTcpClient() } catch { break }
            try {
                $s = $c.GetStream()
                $s.ReadTimeout = 2000
                $s.WriteTimeout = 2000
                $buf = New-Object byte[] 4096
                $n = $s.Read($buf, 0, $buf.Length)
                if ($n -le 0) { continue }
                $req = [Text.Encoding]::ASCII.GetString($buf, 0, $n)
                $firstLine = ($req -split "`r`n", 2)[0]
                $parts = $firstLine -split ' '
                $method = if ($parts.Length -ge 1) { $parts[0] } else { 'GET' }
                $path = if ($parts.Length -ge 2) { $parts[1] } else { '/' }
                if ($path -eq '/ok.txt') {
                    $hdr = "HTTP/1.1 200 OK`r`nContent-Type: text/plain`r`nContent-Length: $($body.Length)`r`nConnection: close`r`n`r`n"
                    $hb = [Text.Encoding]::ASCII.GetBytes($hdr)
                    $s.Write($hb, 0, $hb.Length)
                    if ($method -ne 'HEAD') { $s.Write($body, 0, $body.Length) }
                } else {
                    $hdr = "HTTP/1.1 404 Not Found`r`nContent-Length: 0`r`nConnection: close`r`n`r`n"
                    $hb = [Text.Encoding]::ASCII.GetBytes($hdr)
                    $s.Write($hb, 0, $hb.Length)
                }
                $s.Flush()
            } catch {
            } finally {
                if ($null -ne $c) { $c.Close() }
            }
        }
    }).AddArgument($httpListener).AddArgument($httpBodyBytes)
    $null = $httpJob.BeginInvoke()
    $okUrl = "http://127.0.0.1:$httpPort/ok.txt"
    $missingUrl = "http://127.0.0.1:$httpPort/missing"

    $sampleZip = Join-Path $scratch 'sample.zip'
    New-FileDoZip -Source $srcDir -Destination $sampleZip

    # Wave-3 fixtures (FMSWIN-1296)
    $w3Text = Join-Path $scratch 'w3-text.txt'
    [void](Write-FileDoText -Path $w3Text -Text "alpha`r`nbeta`r`ngamma`r`n" -Replace)
    $w3Json = Join-Path $scratch 'w3-data.json'
    [void](Write-FileDoText -Path $w3Json -Text ((@{ name = 'fms'; ver = 1; items = @(@{ id = 'a'; n = 10 }, @{ id = 'b'; n = 20 }) } | ConvertTo-Json -Compress -Depth 4) + "`n") -Replace)
    $w3Jsonl = Join-Path $scratch 'w3-data.jsonl'
    $w3r1 = @{ id = 'r1'; v = 1 } | ConvertTo-Json -Compress
    $w3r2 = @{ id = 'r2'; v = 2 } | ConvertTo-Json -Compress
    $w3r3 = @{ id = 'r3'; v = 3 } | ConvertTo-Json -Compress
    [void](Write-FileDoText -Path $w3Jsonl -Text ($w3r1 + "`n" + $w3r2 + "`n" + $w3r3 + "`n") -Replace)
    $w3JuncTarget = Join-Path $scratch 'w3-junc-target'
    [void](New-FileDoDirectory -Path $w3JuncTarget)
    $w3CreatedJunctions = New-Object System.Collections.Generic.List[string]
    $env:FILEDO_CLI_STATS_LOG = $statsPath # native: Env provider; enable telemetry after fixture setup

    $cases = @(
        @{
            Name = 'Get-FileDoFiles (all)'
            Run  = { Get-FileDoFiles -Path $srcDir }
            Norm = { param($v) (@($v | ForEach-Object { "$($_.path)|$($_.sizeBytes)" }) -join ';') }
        },
        @{
            Name = 'Get-FileDoFiles (--name *.txt --sort size --desc --limit 3)'
            Run  = { Get-FileDoFiles -Path $srcDir -Name '*.txt' -Sort size -Descending -Limit 3 }
            Norm = { param($v) (@($v | ForEach-Object { "$($_.path)|$($_.sizeBytes)" }) -join ';') }
        },
        @{
            Name = 'Get-FileDoFiles (--depth 1)'
            Run  = { Get-FileDoFiles -Path $srcDir -Depth 1 }
            Norm = { param($v) (@($v | ForEach-Object { "$($_.path)|$($_.sizeBytes)" }) -join ';') }
        },
        @{
            Name = 'Get-FileDoFiles (-ExcludeHidden)'
            Run  = { Get-FileDoFiles -Path $srcDir -Depth 1 -ExcludeHidden }
            Norm = { param($v) (@($v | ForEach-Object { "$($_.path)|$($_.sizeBytes)" }) -join ';') }
        },
        @{
            Name = 'Get-FileDoFiles (--full-walk)'
            Run  = { Get-FileDoFiles -Path $srcDir -FullWalk }
            Norm = { param($v) (@($v | ForEach-Object { "$($_.path)|$($_.sizeBytes)" }) -join ';') }
        },
        @{
            Name = 'Get-FileDoDirectories (depth 2)'
            Run  = { Get-FileDoDirectories -Path $srcDir -Depth 2 }
            Norm = { param($v) (@($v | ForEach-Object { $_.path } | Sort-Object) -join ';') }
        },
        @{
            Name = 'Get-FileDoSizes (depth 1)'
            Run  = { Get-FileDoSizes -Path $srcDir -Depth 1 }
            Norm = { param($v) "t=$($v.totalBytes)|f=$($v.totalFiles)|d=$($v.totalFolders)|rf=$($v.rootFilesCount):$(@($v.folders | ForEach-Object { "$($_.path):$($_.sizeBytes):$($_.fileCount)" }) -join ',')" }
        },
        @{
            Name = 'Get-FileDoSizes (depth 2)'
            Run  = { Get-FileDoSizes -Path $srcDir -Depth 2 }
            Norm = { param($v) "t=$($v.totalBytes)|f=$($v.totalFiles)|d=$($v.totalFolders)|rf=$($v.rootFilesCount):$(@($v.folders | ForEach-Object { "$($_.path):$($_.sizeBytes):$($_.fileCount)" }) -join ',')" }
        },
        @{
            Name = 'Get-FileDoInfo (file)'
            Run  = { Get-FileDoInfo -Path $fRoot }
            Norm = { param($v) "$($v.type)|$($v.sizeBytes)|$($v.extension)|ro=$($v.isReadOnly)|hid=$($v.isHidden)|sys=$($v.isSystem)" }
        },
        @{
            Name = 'Get-FileDoInfo (file + sha256)'
            Run  = { Get-FileDoInfo -Path $fRoot -Hash sha256 }
            Norm = { param($v) "$($v.type)|$($v.sizeBytes)|$($v.checksum.algorithm):$($v.checksum.value)" }
        },
        @{
            Name = 'Get-FileDoInfo (folder)'
            Run  = { Get-FileDoInfo -Path $srcDir }
            Norm = { param($v) "$($v.type)|$($v.sizeBytes)|f=$($v.fileCount)|d=$($v.folderCount)|fs=$($v.fileSystem)" }
        },
        @{
            Name = 'Get-FileDoSha256'
            Run  = { Get-FileDoSha256 -Path $fBig }
            Norm = { param($v) [string]$v }
        },
        @{
            Name = 'Get-FileDoDirSha256Map'
            Run  = { Get-FileDoDirSha256Map -Path $srcDir }
            Norm = { param($v) (@($v.Keys | Where-Object { $_ -notmatch '^[A-Za-z]:' } | Sort-Object | ForEach-Object { "$_=$($v[$_])" }) -join ';') }
        },
        @{
            Name = 'Get-FileDoArchiveEntries'
            Run  = { Get-FileDoArchiveEntries -Path $sampleZip }
            Norm = { param($v) (@($v | ForEach-Object { "$($_.path)|$($_.uncompressedSize)" } | Sort-Object) -join ';') }
        },
        @{
            Name = 'Get-FileDoServices (Winmgmt)'
            Run  = { Get-FileDoServices -Match 'Winmgmt' -State 'running' }
            Norm = { param($v) (@($v | ForEach-Object { "$($_.name)|$($_.state)|$($_.startup)|$($_.pid)" } | Sort-Object) -join ';') }
        },
        @{
            Name = 'Get-FileDoTasks (BackgroundDownload)'
            Run  = { Get-FileDoTasks -Match 'BackgroundDownload' }
            Norm = { param($v) (@($v | ForEach-Object { "$($_.name)|$($_.path)|$($_.state)|$($_.enabled)" } | Sort-Object) -join ';') }
        },
        @{
            Name = 'Get-FileDoDrives'
            Run  = { Get-FileDoDrives }
            Norm = { param($v) (@($v | ForEach-Object { "$($_.root)|$($_.type)|$($_.status)|$($_.fileSystem)" } | Sort-Object) -join ';') }
        },
        @{
            Name = 'Get-FileDoCpu'
            Run  = { Get-FileDoCpu }
            Norm = { param($v) "$($v.physicalCores)|$($v.processorName)" }
            Once = $true
        },
        @{
            Name = 'Get-FileDoProcesses (self host)'
            Run  = { Get-FileDoProcesses -Name ([IO.Path]::GetFileNameWithoutExtension((Get-Process -Id $PID).ProcessName)) }
            Norm = { param($v) "hasSelf=$(@($v | Where-Object { [int]$_.pid -eq $PID }).Count)" }
        },
        @{
            Name = 'Get-FileDoSystemInfo'
            Run  = { Get-FileDoSystemInfo }
            Norm = { param($v) "$($v.architecture)|$($v.logicalProcessors)|$($v.processorName)" }
        },
        @{
            Name = 'Wait-FileDoPid (absent)'
            Run  = { Wait-FileDoPid -ProcessId 9999999 -Timeout '1s' }
            Norm = { param($v) [string][bool]$v }
        },
        @{
            Name = 'Wait-FileDoPath (exists)'
            Run  = { Wait-FileDoPath -Path $fRoot -Condition exists -Timeout '1s' }
            Norm = { param($v) [string][bool]$v }
        },
        @{
            Name = 'Get-FileDoTextInfo'
            Run  = { Get-FileDoTextInfo -Path $fRoot }
            Norm = { param($v) "files=$(@($v.files).Count)" }
        },
        @{
            Name = 'Get-FileDoFiles (-ExcludeHidden -Limit 1)'
            Run  = { Get-FileDoFiles -Path $srcDir -Depth 1 -ExcludeHidden -Limit 1 }
            Norm = { param($v) (@($v | ForEach-Object { "$($_.path)|$($_.sizeBytes)" }) -join ';') }
        },
        @{
            Name = 'Get-FileDoFiles (-ExcludeDir -ExcludeFile)'
            Run  = { Get-FileDoFiles -Path $srcDir -ExcludeHidden -ExcludeDir @('bbb') -ExcludeFile @('*.log') }
            Norm = { param($v) (@($v | ForEach-Object { "$($_.path)|$($_.sizeBytes)" }) -join ';') }
        },
        @{
            Name = 'Wait-FileDoDuration (10ms)'
            Run  = { Wait-FileDoDuration -Duration '10ms' }
            Norm = { param($v) [string][bool]$v }
        },
        @{
            Name = 'Test-FileDoPort (open)'
            Run  = { Test-FileDoPort -Target "127.0.0.1:$httpPort" -Timeout '500ms' }
            Norm = { param($v) [string][bool]$v }
        },
        @{
            Name = 'Test-FileDoPort (closed)'
            Run  = { Test-FileDoPort -Target '127.0.0.1:1' -Timeout '300ms' }
            Norm = { param($v) [string][bool]$v }
        },
        @{
            Name = 'Wait-FileDoPort (open)'
            Run  = { Wait-FileDoPort -Target "127.0.0.1:$httpPort" -Timeout '1s' }
            Norm = { param($v) [string][bool]$v }
        },
        @{
            Name = 'Wait-FileDoPort (-Closed)'
            Run  = { Wait-FileDoPort -Target '127.0.0.1:1' -Closed -Timeout '1s' }
            Norm = { param($v) [string][bool]$v }
        },
        @{
            Name = 'Get-FileDoPorts (-Listen -Port)'
            Run  = { Get-FileDoPorts -Listen -Protocol tcp -Port $httpPort }
            Norm = { param($v) (@($v | ForEach-Object { "$($_.protocol)|$($_.localPort)|$($_.state)" } | Sort-Object -Unique) -join ';') }
        },
        @{
            Name = 'Test-FileDoUrl (HEAD 200)'
            Run  = { Test-FileDoUrl -Url $okUrl -Method HEAD -Timeout '2s' }
            Norm = { param($v) "$($v.statusCode)|$($v.healthy)|$($v.contentLength)" }
        },
        @{
            Name = 'Test-FileDoUrl (HEAD 404)'
            Run  = { Test-FileDoUrl -Url $missingUrl -Method HEAD -Timeout '2s' }
            Norm = { param($v) "$($v.statusCode)|$($v.healthy)" }
        },
        @{
            Name = 'Get-FileDoRegistry (CPU key)'
            Run  = { Get-FileDoRegistry -Key 'HKLM\HARDWARE\DESCRIPTION\System\CentralProcessor\0' -Value 'ProcessorNameString' }
            Norm = { param($v) "$($v.status)|$($v.values[0].name)=$($v.values[0].value)" }
        },
        @{
            Name = 'Get-FileDoRegistryValue (CPU name)'
            Run  = { Get-FileDoRegistryValue -Key 'HKLM\HARDWARE\DESCRIPTION\System\CentralProcessor\0' -Name 'ProcessorNameString' }
            Norm = { param($v) [string]$v }
        },
        @{
            Name = 'Get-FileDoProcessDetails (self pid)'
            Run  = { Get-FileDoProcessDetails -ProcessId $PID }
            Norm = { param($v) (@($v | ForEach-Object { "$($_.pid)|$($_.parentPid)|$($_.name)" }) -join ';') }
        },
        @{
            Name = 'Stop-FileDoProcess (absent PID)'
            Run  = { Stop-FileDoProcess -ProcessId 9999999 -Name 'definitely-not-running-1221.exe' -Wait '1s' }
            Norm = { param($v) "$($v.alreadyGone)|$($v.stopped)|$($v.exitCode)" }
        },
        @{
            Name = 'Test-FileDoPath (existing file)'
            Run  = { Test-FileDoPath -Path $fRoot -PathType Leaf }
            Norm = { param($v) [string][bool]$v }
        },
        @{
            Name = 'Resolve-FileDoPath (existing file)'
            Run  = { Resolve-FileDoPath -Path $fRoot }
            Norm = { param($v) [string]$v }
        },
        @{
            Name = 'Test-FileDoPaths (3 paths + resolve)'
            Run  = { Test-FileDoPaths -Path @($fRoot, $srcDir, (Join-Path $scratch 'nope.txt')) -Resolve }
            Norm = { param($v) "$($v.allExist)|$($v.existingPaths)|$($v.missingPaths)|$(@($v.paths | ForEach-Object { $_.kind }) -join ',')" }
        },
        @{
            Name = 'Read-FileDoText (CRLF keep-eol)'
            Run  = { Read-FileDoText -Path $w3Text }
            Norm = { param($v) ([string]$v).Replace("`r", '<CR>').Replace("`n", '<LF>') }
        },
        @{
            Name = 'Read-FileDoLines (tail 2)'
            Run  = { Read-FileDoLines -Path $w3Text -Tail 2 }
            Norm = { param($v) (@($v) -join '|') }
        },
        @{
            Name = 'Test-FileDoData (valid JSON)'
            Run  = { Test-FileDoData -Path $w3Json }
            Norm = { param($v) "$($v.valid)|$($v.format)|$($v.exitCode)" }
        },
        @{
            Name = 'Get-FileDoData (get nested)'
            Run  = { Get-FileDoData -Path $w3Json -DataPath 'items[1].n' }
            Norm = { param($v) "$($v.found)|$($v.value)" }
        },
        @{
            Name = 'Get-FileDoData (query jsonl)'
            Run  = { Get-FileDoData -Path $w3Jsonl -Query -Where @('v >= 2') -Sort 'v:asc' -Columns @('id', 'v') }
            Norm = { param($v) "$($v.totalMatched)|$(@($v.rows | ForEach-Object { "$($_.id):$($_.v)" }) -join ',')" }
        },
        @{
            Name = 'Resolve-FileDoDns (localhost a)'
            Run  = { Resolve-FileDoDns -HostName 'localhost' -Type a -Timeout '2s' }
            Norm = { param($v) "$($v.resolved)|$($v.a -join ',')" }
        }
    )

    foreach ($c in $cases) {
        $iters = if ($c.ContainsKey('Once') -and $c.Once) { 1 } else { $Iterations }
        $liveTimes = New-Object System.Collections.Generic.List[double]
        $nativeTimes = New-Object System.Collections.Generic.List[double]
        $liveLast = $null
        $nativeLast = $null

        Set-Mode $true
        for ($i = 0; $i -lt $iters; $i++) {
            $r = Measure-Call $c.Run
            [void]$liveTimes.Add($r.ElapsedMs)
            $liveLast = $r
        }
        Set-Mode $false
        for ($i = 0; $i -lt $iters; $i++) {
            $r = Measure-Call $c.Run
            [void]$nativeTimes.Add($r.ElapsedMs)
            $nativeLast = $r
        }

        $liveNorm = if ($liveLast.ExitCode -eq 0) { & $c.Norm $liveLast.Value } else { "ERROR:$($liveLast.Error)" }
        $nativeNorm = if ($nativeLast.ExitCode -eq 0) { & $c.Norm $nativeLast.Value } else { "ERROR:$($nativeLast.Error)" }
        $exitMatch = ($liveLast.ExitCode -eq $nativeLast.ExitCode)
        $ansMatch = ($liveNorm -ceq $nativeNorm)
        $parityOk = $exitMatch -and $ansMatch

        $fMs = [Math]::Round((Get-Median $liveTimes.ToArray()), 2)
        $nMs = [Math]::Round((Get-Median $nativeTimes.ToArray()), 2)
        $ratio = [Math]::Round(($fMs / [Math]::Max($nMs, 0.01)), 2)
        $isSlow = ($ratio -gt $SlowdownThreshold)
        if (-not $parityOk) { $defects++ }
        if ($isSlow) { $slowdowns++ }

        [void]$results.Add([pscustomobject]@{
            operation  = $c.Name
            filedoMs   = $fMs
            nativeMs   = $nMs
            ratio      = $ratio
            liveExit   = $liveLast.ExitCode
            nativeExit = $nativeLast.ExitCode
            parityOk   = $parityOk
            slowdown   = $isSlow
            detail     = if ($parityOk) { '' } else { "live='$liveNorm' native='$nativeNorm'" }
        })
    }

    # Mutating paired benchmarks (each run gets fresh paths)
    # native: mutating benchmark Setup/Run verification stays native to avoid perturbing timings and telemetry
    $mutCases = @(
        @{
            Name  = 'New-FileDoDirectory (new nested)'
            Setup = {
                param($live, $iter)
                $tag = if ($live) { "l$iter" } else { "n$iter" }
                return (Join-Path $scratch "mkdir-$tag\sub\leaf")
            }
            Run   = { param($ctx) New-FileDoDirectory -Path $ctx }
            Norm  = { param($v) "created=$($v.createdFolders)|existing=$($v.existingFolders)" }
        },
        @{
            Name  = 'Expand-FileDoArchive (new dir)'
            Setup = {
                param($live, $iter)
                $tag = if ($live) { "l$iter" } else { "n$iter" }
                return (Join-Path $scratch "ex-$tag")
            }
            Run   = { param($ctx) Expand-FileDoArchive -ArchivePath $sampleZip -Destination $ctx }
            Norm  = { param($v) "written=$($v.writtenFiles)|skipped=$($v.skippedFiles)|replaced=$($v.replacedFiles)|entries=$($v.entryCount)" }
        },
        @{
            Name  = 'Copy-FileDoItem + Compare + Remove'
            Setup = {
                param($live, $iter)
                $tag = if ($live) { "l$iter" } else { "n$iter" }
                return (Join-Path $scratch "cp-$tag")
            }
            Run   = {
                param($ctx)
                Copy-FileDoItem -Source $srcDir -Destination $ctx -Replace -Permanent
                $cmp = Compare-FileDoFolders -Source $srcDir -Destination $ctx -ByHash
                Remove-FileDoItem -Path $ctx -Permanent
                return $cmp
            }
            Norm  = { param($v) "eq=$($v.Equal)|same=$($v.SameFiles)|diff=$($v.DifferentFiles)" }
        },
        @{
            Name  = 'Move-FileDoItem + ReplaceText + Delete'
            Setup = {
                param($live, $iter)
                $tag = if ($live) { "l$iter" } else { "n$iter" }
                $d = Join-Path $scratch "mv-$tag"
                [void][IO.Directory]::CreateDirectory($d)
                $a = Join-Path $d 'a.txt'
                $b = Join-Path $d 'b.txt'
                $o = Join-Path $d 'old.txt'
                $n = Join-Path $d 'new.txt'
                [IO.File]::WriteAllText($a, "hello-old`n", $utf8NoBom)
                [IO.File]::WriteAllText($o, 'hello-old', $utf8NoBom)
                [IO.File]::WriteAllText($n, 'hello-new', $utf8NoBom)
                return @{ A = $a; B = $b; O = $o; N = $n }
            }
            Run   = {
                param($ctx)
                Move-FileDoItem -Source $ctx.A -Destination $ctx.B -Replace -Permanent -NoUndo
                [void](Invoke-FileDoReplaceText -Path @($ctx.B) -OldFile $ctx.O -NewFile $ctx.N -Expect '1')
                $txt = [IO.File]::ReadAllText($ctx.B)
                Remove-FileDoItem -Path $ctx.B -Permanent
                return $txt
            }
            Norm  = { param($v) [string]$v.Trim() }
        },
        @{
            Name  = 'New-FileDoZip (-IncludeRoot)'
            Setup = {
                param($live, $iter)
                $tag = if ($live) { "l$iter" } else { "n$iter" }
                return (Join-Path $scratch "zip-$tag.zip")
            }
            Run   = {
                param($ctx)
                New-FileDoZip -Source $srcDir -Destination $ctx -IncludeRoot
                return @(Get-FileDoArchiveEntries -Path $ctx | Where-Object { -not $_.isDir } | ForEach-Object { $_.path } | Sort-Object)
            }
            Norm  = { param($v) (@($v) -join ';') }
        },
        @{
            Name  = 'New-FileDoTarGz'
            Setup = {
                param($live, $iter)
                $tag = if ($live) { "l$iter" } else { "n$iter" }
                return (Join-Path $scratch "tgz-$tag.tar.gz")
            }
            Run   = {
                param($ctx)
                $r = New-FileDoTarGz -Source $tarSrc -Destination $ctx -Mode @('*.sh=0755') -Mtime '2026-01-02T03:04:05Z'
                return [bool]([IO.File]::Exists($ctx) -and $r.bytes -gt 0)
            }
            Norm  = { param($v) [string][bool]$v }
        },
        @{
            Name  = 'Add-FileDoArchiveEntry (-Create + -Replace)'
            Setup = {
                param($live, $iter)
                $tag = if ($live) { "l$iter" } else { "n$iter" }
                return (Join-Path $scratch "add-$tag.zip")
            }
            Run   = {
                param($ctx)
                [void](Add-FileDoArchiveEntry -ArchivePath $ctx -FilePath $fRoot -NameInArchive 'dir/a.txt' -Create)
                [void](Add-FileDoArchiveEntry -ArchivePath $ctx -FilePath $fSmall -NameInArchive 'dir/a.txt' -Replace)
                return @(Get-FileDoArchiveEntries -Path $ctx | ForEach-Object { $_.path } | Sort-Object)
            }
            Norm  = { param($v) (@($v) -join ';') }
        },
        @{
            Name  = 'Invoke-FileDoFetch (local 200 + sha256)'
            Setup = {
                param($live, $iter)
                $tag = if ($live) { "l$iter" } else { "n$iter" }
                return (Join-Path $scratch "fetch-$tag.txt")
            }
            Run   = {
                param($ctx)
                $r = Invoke-FileDoFetch -Url $okUrl -Destination $ctx -Sha256 $httpSha -Replace -Timeout '2s'
                return "$($r.verified)|$($r.bytesWritten)|$($r.checksum)"
            }
            Norm  = { param($v) [string]$v }
        },
        @{
            Name  = 'Write-FileDoText + Add-FileDoText'
            Setup = {
                param($live, $iter)
                $tag = if ($live) { "l$iter" } else { "n$iter" }
                return (Join-Path $scratch "wtxt-$tag.txt")
            }
            Run   = {
                param($ctx)
                [void](Write-FileDoText -Path $ctx -Text "line1`n" -Replace)
                [void](Add-FileDoText -Path $ctx -Text "line2`n")
                return ([IO.File]::ReadAllText($ctx, $utf8NoBom)).Replace("`n", '<LF>')
            }
            Norm  = { param($v) [string]$v }
        },
        @{
            Name  = 'Add-FileDoDataRecord'
            Setup = {
                param($live, $iter)
                $tag = if ($live) { "l$iter" } else { "n$iter" }
                $p = Join-Path $scratch "dapp-$tag.jsonl"
                [IO.File]::WriteAllText($p, ($w3r1 + "`n"), $utf8NoBom)
                return $p
            }
            Run   = {
                param($ctx)
                $r = Add-FileDoDataRecord -Path $ctx -Record @{ id = 'r2'; v = 2 }
                return "$($r.appended)|$(@(Get-Content -LiteralPath $ctx).Count)"
            }
            Norm  = { param($v) [string]$v }
        },
        @{
            Name  = 'Set-FileDoDataPatch'
            Setup = {
                param($live, $iter)
                $tag = if ($live) { "l$iter" } else { "n$iter" }
                $p = Join-Path $scratch "dpat-$tag.json"
                [IO.File]::WriteAllText($p, ((@{ a = 1; b = 2 } | ConvertTo-Json -Compress) + "`n"), $utf8NoBom)
                return $p
            }
            Run   = {
                param($ctx)
                $r = Set-FileDoDataPatch -Path $ctx -Set @('a=9') -Delete @('b') -NoUndo
                $j = [IO.File]::ReadAllText($ctx, $utf8NoBom) | ConvertFrom-Json
                return "$($r.changed)|$($j.a)|$($null -ne $j.PSObject.Properties['b'])"
            }
            Norm  = { param($v) [string]$v }
        },
        @{
            Name  = 'New-FileDoLink (-Junction)'
            Setup = {
                param($live, $iter)
                $tag = if ($live) { "l$iter" } else { "n$iter" }
                return (Join-Path $scratch "junc-$tag")
            }
            Run   = {
                param($ctx)
                [void]$w3CreatedJunctions.Add($ctx)
                $r = New-FileDoLink -Path $ctx -Target $w3JuncTarget -Junction -NoUndo
                $ok = [IO.Directory]::Exists($ctx)
                try { [IO.Directory]::Delete($ctx, $false) } catch { }
                return "$($r.kind)|$ok"
            }
            Norm  = { param($v) [string]$v }
        },
        @{
            Name  = 'Enter/Get/Exit-FileDoLock'
            Setup = {
                param($live, $iter)
                $tag = if ($live) { "l$iter" } else { "n$iter" }
                return (Join-Path $scratch "lk-$tag.lock")
            }
            Run   = {
                param($ctx)
                $a = Enter-FileDoLock -Path $ctx -Reason 'bench' -OwnerPid $PID
                $s = Get-FileDoLockStatus -Path $ctx
                $e = Exit-FileDoLock -Path $ctx -Token $a.token
                return "$($a.acquired)|$($s.held)|$($e.released)"
            }
            Norm  = { param($v) [string]$v }
        },
        @{
            Name  = 'Unblock-FileDoItem'
            Setup = {
                param($live, $iter)
                $tag = if ($live) { "l$iter" } else { "n$iter" }
                $p = Join-Path $scratch "ub-$tag.txt"
                [IO.File]::WriteAllText($p, 'dl', $utf8NoBom)
                Set-Content -LiteralPath "$p`:Zone.Identifier" -Value "[ZoneTransfer]`r`nZoneId=3" -Encoding Ascii
                return $p
            }
            Run   = {
                param($ctx)
                $r = Unblock-FileDoItem -Path @($ctx) -NoUndo
                return "$($r.changedItems)|$($r.unchangedItems)"
            }
            Norm  = { param($v) [string]$v }
        },
        @{
            Name  = 'Invoke-FileDoPrune (-Apply)'
            Setup = {
                param($live, $iter)
                $tag = if ($live) { "l$iter" } else { "n$iter" }
                $d = Join-Path $scratch "pr-$tag"
                [void][IO.Directory]::CreateDirectory($d)
                foreach ($k in 1..3) {
                    $pf = Join-Path $d "f$k.txt"
                    [IO.File]::WriteAllText($pf, "x$k", $utf8NoBom)
                    [IO.File]::SetLastWriteTimeUtc($pf, [DateTime]::UtcNow.AddDays(-10 + $k))
                }
                return $d
            }
            Run   = {
                param($ctx)
                $r = Invoke-FileDoPrune -Path $ctx -KeepNewest 1 -Apply -Permanent
                return "$($r.removedCount)|$($r.keptCount)"
            }
            Norm  = { param($v) [string]$v }
        },
        @{
            Name  = 'Invoke-FileDoCommand (cmd echo)'
            Setup = {
                param($live, $iter)
                $tag = if ($live) { "l$iter" } else { "n$iter" }
                return (Join-Path $scratch "run-$tag.log")
            }
            Run   = {
                param($ctx)
                $r = Invoke-FileDoCommand -Program 'cmd.exe' -ArgumentList @('/c', 'echo', 'w3bench') -Timeout '5s' -LogPath $ctx -Tail 2
                return "$($r.ok)|$($r.exitCode)|$($r.status)"
            }
            Norm  = { param($v) [string]$v }
        }
    )

    foreach ($mc in $mutCases) {
        $liveTimes = New-Object System.Collections.Generic.List[double]
        $nativeTimes = New-Object System.Collections.Generic.List[double]
        $liveLast = $null
        $nativeLast = $null

        Set-Mode $true
        for ($i = 0; $i -lt $Iterations; $i++) {
            $ctx = & $mc.Setup $true $i
            $r = Measure-Call { & $mc.Run $ctx }
            [void]$liveTimes.Add($r.ElapsedMs)
            $liveLast = $r
        }
        Set-Mode $false
        for ($i = 0; $i -lt $Iterations; $i++) {
            $ctx = & $mc.Setup $false $i
            $r = Measure-Call { & $mc.Run $ctx }
            [void]$nativeTimes.Add($r.ElapsedMs)
            $nativeLast = $r
        }

        $liveNorm = if ($liveLast.ExitCode -eq 0) { & $mc.Norm $liveLast.Value } else { "ERROR:$($liveLast.Error)" }
        $nativeNorm = if ($nativeLast.ExitCode -eq 0) { & $mc.Norm $nativeLast.Value } else { "ERROR:$($nativeLast.Error)" }
        $exitMatch = ($liveLast.ExitCode -eq $nativeLast.ExitCode)
        $ansMatch = ($liveNorm -ceq $nativeNorm)
        $parityOk = $exitMatch -and $ansMatch

        $fMs = [Math]::Round((Get-Median $liveTimes.ToArray()), 2)
        $nMs = [Math]::Round((Get-Median $nativeTimes.ToArray()), 2)
        $ratio = [Math]::Round(($fMs / [Math]::Max($nMs, 0.01)), 2)
        $isSlow = ($ratio -gt $SlowdownThreshold)
        if (-not $parityOk) { $defects++ }
        if ($isSlow) { $slowdowns++ }

        [void]$results.Add([pscustomobject]@{
            operation  = $mc.Name
            filedoMs   = $fMs
            nativeMs   = $nMs
            ratio      = $ratio
            liveExit   = $liveLast.ExitCode
            nativeExit = $nativeLast.ExitCode
            parityOk   = $parityOk
            slowdown   = $isSlow
            detail     = if ($parityOk) { '' } else { "live='$liveNorm' native='$nativeNorm'" }
        })
    }

    # Check Find-FileDoOnPath miss latency (CI simulation: PATH without filedo)
    $missSw = [System.Diagnostics.Stopwatch]::StartNew()
    $missRes = Find-FileDoOnPath -Name 'filedo' -PathValue "$scratch\empty-path-1;$scratch\empty-path-2"
    $missSw.Stop()
    $missMs = [Math]::Round($missSw.Elapsed.TotalMilliseconds, 2)
    Write-Host ""
    Write-Host ("  Find-FileDoOnPath (absent): {0} ms (result={1})" -f $missMs, $(if ($null -eq $missRes) { 'null' } else { $missRes }))
    Write-Host ""

    $results | Format-Table -Property operation, filedoMs, nativeMs, ratio, parityOk, slowdown -AutoSize | Out-String | Write-Host
    foreach ($d in @($results | Where-Object { -not $_.parityOk })) {
        Write-Host ("  DEFECT    {0}: {1}" -f $d.operation, $d.detail) -ForegroundColor Red
    }
    foreach ($s in @($results | Where-Object { $_.slowdown })) {
        Write-Host ("  SLOWDOWN  {0}: filedo={1} ms vs native={2} ms ({3}x)" -f $s.operation, $s.filedoMs, $s.nativeMs, $s.ratio) -ForegroundColor Yellow
    }

    Remove-Item Env:FILEDO_CLI_STATS_LOG -ErrorAction SilentlyContinue # native: Env provider
    Set-Mode $true
    $statsLines = if (Test-FileDoPath -Path $statsPath -PathType Leaf) { @(Read-FileDoLines -Path $statsPath | Where-Object { $_.Trim() }).Count } else { 0 }
    Write-Host ("  Telemetry rows recorded: {0}" -f $statsLines)

    if ($OutJson) {
        $payload = [ordered]@{
            timestampUtc      = [DateTime]::UtcNow.ToString('o')
            filedoExe         = $cli.Exe
            iterations        = $Iterations
            slowdownThreshold = $SlowdownThreshold
            findMissMs        = $missMs
            telemetryRows     = $statsLines
            defects           = $defects
            slowdowns         = $slowdowns
            results           = @($results.ToArray())
        }
        [void](Write-FileDoText -Path $OutJson -Text ($payload | ConvertTo-Json -Depth 5) -Replace)
    }
} finally {
    Remove-Item Env:FILEDO_CLI_STATS_LOG -ErrorAction SilentlyContinue # native: Env provider
    if ($null -ne (Get-Variable -Name 'httpListener' -ErrorAction SilentlyContinue) -and $null -ne $httpListener) {
        try { $httpListener.Stop() } catch { }
    }
    if ($null -ne (Get-Variable -Name 'httpJob' -ErrorAction SilentlyContinue) -and $null -ne $httpJob) {
        try { $httpJob.Dispose() } catch { }
    }
    if ($null -ne (Get-Variable -Name 'w3CreatedJunctions' -ErrorAction SilentlyContinue) -and $null -ne $w3CreatedJunctions) {
        foreach ($jp in $w3CreatedJunctions) {
            if ([IO.Directory]::Exists($jp)) { try { [IO.Directory]::Delete($jp, $false) } catch { } } # native: unlink junction reparse point directly before recursive scratch cleanup
        }
    }
    Set-Mode $true
    Remove-FileDoItem -Path $scratch -Permanent -IgnoreErrors
    if ($null -ne $savedDisable) { $env:FILEDO_CLI_DISABLE = $savedDisable } else { Remove-Item Env:FILEDO_CLI_DISABLE -ErrorAction SilentlyContinue } # native: Env provider
    if ($null -ne $savedStats) { $env:FILEDO_CLI_STATS_LOG = $savedStats } else { Remove-Item Env:FILEDO_CLI_STATS_LOG -ErrorAction SilentlyContinue } # native: Env provider
    Reset-FileDoCliCache
}

$total = $results.Count
if ($defects -gt 0) {
    Exit-Verdict 'Measure-FileDoStats' 1 "cases=$total defects=$defects slowdowns=$slowdowns"
}
if ($FailOnSlowdown -and $slowdowns -gt 0) {
    Exit-Verdict 'Measure-FileDoStats' 1 "cases=$total defects=0 slowdowns=$slowdowns (FailOnSlowdown)"
}
Exit-Verdict 'Measure-FileDoStats' 0 "cases=$total defects=0 slowdowns=$slowdowns"
