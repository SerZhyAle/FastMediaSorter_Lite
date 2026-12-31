<#
.SYNOPSIS
    Release-tier (> 5 s) self-test for scripts/lib/FileDoCli.ps1 (FMSWIN-0865 / FMSWIN-0891 / FMSWIN-1378).

.DESCRIPTION
    Verifies capability and option probing (cache, no cache folder, PATH miss, cp866 console), single-file
    and batch folder SHA-256 hashing,
    file/folder copy (replace + permanent), move (--no-undo), permanent delete, zip creation
    (plain and `-IncludeRoot` via `filedo backup`), archive listing and single-entry extraction,
    directory listing (`Get-FileDoDirectories`), folder comparison, process listing/descendants/
    detection, system info (`processorName`), PID/path wait, text-info, replace-text, friction
    detection, direct PATH resolution (`Find-FileDoOnPath`), FileDO 1.2 helpers (`Get-FileDoFiles`,
    `Get-FileDoSizes`, `Get-FileDoInfo`, `New-FileDoDirectory`, `Expand-FileDoArchive`,
    `Get-FileDoServices`, `Get-FileDoTasks`, `Get-FileDoDrives`, `Get-FileDoCpu`), Wave-2 helpers
    (FMSWIN-1221: `Stop-FileDoProcess`, `Wait-FileDoDuration`, `Test-FileDoPort`, `Wait-FileDoPort`,
    `Get-FileDoPorts`, `Invoke-FileDoFetch`, `Test-FileDoUrl`, `Get-FileDoRegistry`,
    `Get-FileDoRegistryValue`, `Get-FileDoProcessDetails`, `New-FileDoTarGz`,
    `Add-FileDoArchiveEntry`, compact caps fallback, server-side list exclusions, `--allow-missing`,
    `--permanent`/`--no-undo` on archive extract), opt-in JSONL telemetry (`FILEDO_CLI_STATS_LOG`),
    and native PowerShell/.NET fallbacks under `FILEDO_CLI_DISABLE=1`.

    CI-safe: when `filedo.exe` is absent on the host, the live FileDO assertions are skipped and
    reported in the verdict detail while the full native fallback suite still runs and passes.

.NOTES
    Exit codes (CHECK-VERDICT):
      0 - PASS
      1 - FAIL
      2 - COULD NOT VERIFY (missing helper or unexpected script error)
    The last line is the verdict, `Test-FileDoCli: <WORD> (..)`.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$global:LASTEXITCODE = 0

$repoRoot = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'Test-FileDoCli' 2 'the self-test itself failed'
}

Write-Subject 'Test-FileDoCli' "scripts/lib/FileDoCli.ps1 (live FileDO + FILEDO_CLI_DISABLE=1 fallback); $(Get-TreeLabel $repoRoot)"

$helperPath = Join-Path $PSScriptRoot 'lib\FileDoCli.ps1'
if (-not (Test-Path -LiteralPath $helperPath -PathType Leaf)) {
    Exit-Verdict 'Test-FileDoCli' 2 'scripts/lib/FileDoCli.ps1 missing'
}
. $helperPath

$script:pass = 0
$script:fail = 0
# A refused folder throws and leaves one failed telemetry row (FMSWIN-1194: a call with telemetry is a function of its own)
function Test-RefusedFolder([string]$Mode) {
    $refused = $false
    try { [void](New-FileDoDirectory -Path $f1 3>$null) } catch { $refused = $true }
    $row = [IO.File]::ReadAllLines($statsLogPath)[-1] | ConvertFrom-Json
    Check "New-FileDoDirectory over a file throws and logs a failed row ($Mode)" ($refused -and $row.operation -eq 'mkdir' -and $row.mode -eq $Mode -and -not $row.ok -and $row.exitCode -ne 0) "refused=$refused row=$($row | ConvertTo-Json -Compress)"
}

function Check([string]$Name, [bool]$Ok, [string]$Detail = '') {
    if ($Ok) {
        $script:pass++
        Write-Host "  PASS  $Name" -ForegroundColor Green
    } else {
        $script:fail++
        Write-Host "  FAIL  $Name  $Detail" -ForegroundColor Red
    }
}

$scratch = Join-Path $repoRoot ("temp\FMSWIN-0865\cli-selftest-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
$savedDisable = $env:FILEDO_CLI_DISABLE
$savedStatsLog = $env:FILEDO_CLI_STATS_LOG
Remove-Item Env:FILEDO_CLI_DISABLE -ErrorAction SilentlyContinue
Remove-Item Env:FILEDO_CLI_STATS_LOG -ErrorAction SilentlyContinue
Reset-FileDoCliCache
$liveTested = $false
$statsLogPath = Join-Path $scratch 'stats.jsonl'
$unsetStatsPath = Join-Path $scratch 'stats-unset.jsonl'
$liveSnap = @{}
$regTestKey = 'HKCU\Software\SZA\FastMediaSorter\Tests\FMSWIN1221_' + [guid]::NewGuid().ToString('N').Substring(0, 8)
$httpListener = $null
$httpJob = $null
$httpPort = 0
$httpBodyText = "hello-fmswin-1221`n"
$httpBodyBytes = [Text.Encoding]::UTF8.GetBytes($httpBodyText)
$httpSha = ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($httpBodyBytes))).Replace('-', '').ToLowerInvariant()

function Start-TestHttpServer {
    $listener = New-Object System.Net.Sockets.TcpListener ([System.Net.IPAddress]::Loopback, 0)
    $listener.Start()
    $port = ([System.Net.IPEndPoint]$listener.LocalEndpoint).Port
    $job = [powershell]::Create().AddScript({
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
    }).AddArgument($listener).AddArgument($httpBodyBytes)
    $null = $job.BeginInvoke()
    return @{ Listener = $listener; Job = $job; Port = $port }
}

try {
    [void][IO.Directory]::CreateDirectory($scratch)
    $srcDir = Join-Path $scratch 'src'
    $subDir = Join-Path $srcDir 'nested'
    [void][IO.Directory]::CreateDirectory($subDir)

    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    $f1 = Join-Path $srcDir 'alpha.txt'
    $f2 = Join-Path $subDir 'beta.txt'
    $fHid = Join-Path $srcDir '.hidden.txt'
    [IO.File]::WriteAllText($f1, "alpha-content`n", $utf8NoBom)
    [IO.File]::WriteAllText($f2, "beta-content`n", $utf8NoBom)
    [IO.File]::WriteAllText($fHid, "hid`n", $utf8NoBom)
    [IO.File]::SetAttributes($fHid, [IO.FileAttributes]::Hidden)
    # Keep Wave-1 fixture tree strictly to the original 3 files in 'src/' so existing assertions match unchanged.
    $exclDir = Join-Path $scratch 'excl'
    $exclSub = Join-Path $exclDir 'nested'
    $skipDir = Join-Path $exclDir 'skipdir'
    [void][IO.Directory]::CreateDirectory($exclSub)
    [void][IO.Directory]::CreateDirectory($skipDir)
    [IO.File]::WriteAllText((Join-Path $exclDir 'alpha.txt'), "alpha-content`n", $utf8NoBom)
    [IO.File]::WriteAllText((Join-Path $exclSub 'beta.txt'), "beta-content`n", $utf8NoBom)
    $exclHid = Join-Path $exclDir '.hidden.txt'
    [IO.File]::WriteAllText($exclHid, "hid`n", $utf8NoBom)
    [IO.File]::SetAttributes($exclHid, [IO.FileAttributes]::Hidden)
    [IO.File]::WriteAllText((Join-Path $exclDir 'skip.log'), "log`n", $utf8NoBom)
    [IO.File]::WriteAllText((Join-Path $skipDir 'ignored.txt'), "ignored`n", $utf8NoBom)
    [IO.File]::WriteAllText((Join-Path $exclDir 'run.sh'), "#!/bin/sh`n", $utf8NoBom)
    $tarFixture = Join-Path $scratch 'tar-src'
    [void][IO.Directory]::CreateDirectory($tarFixture)
    [IO.File]::WriteAllText((Join-Path $tarFixture 'run.sh'), "#!/bin/sh`n", $utf8NoBom)
    [IO.File]::WriteAllText((Join-Path $tarFixture 'note.txt'), "note`n", $utf8NoBom)
    $srv = Start-TestHttpServer
    $httpListener = $srv.Listener
    $httpJob = $srv.Job
    $httpPort = $srv.Port
    $okUrl = "http://127.0.0.1:$httpPort/ok.txt"
    $missingUrl = "http://127.0.0.1:$httpPort/missing"
    $deadUrl = 'http://127.0.0.1:1/unreachable'
    $native1 = (Get-FileHash -LiteralPath $f1 -Algorithm SHA256).Hash
    $native2 = (Get-FileHash -LiteralPath $f2 -Algorithm SHA256).Hash.ToLowerInvariant()
    $regPsPath = "Registry::$regTestKey"
    [void](New-Item -Path $regPsPath -Force)
    [void](New-ItemProperty -Path $regPsPath -Name 'StrVal' -Value 'hello' -PropertyType String -Force)
    [void](New-ItemProperty -Path $regPsPath -Name 'DwordVal' -Value 42 -PropertyType DWord -Force)
    [void](New-ItemProperty -Path $regPsPath -Name 'MultiVal' -Value @('a', 'b') -PropertyType MultiString -Force)
    [void](New-ItemProperty -Path $regPsPath -Name 'BinVal' -Value ([byte[]](1, 2, 3)) -PropertyType Binary -Force)

    # Wave-3 fixtures (FMSWIN-1296)
    $w3CreatedJunctions = New-Object System.Collections.Generic.List[string]
    $w3CrlfFile = Join-Path $scratch 'w3-crlf.txt'
    [IO.File]::WriteAllText($w3CrlfFile, "line1`r`nline2`r`nline3`r`n", $utf8NoBom)
    $w3JsonGood = Join-Path $scratch 'w3-good.json'
    [IO.File]::WriteAllText($w3JsonGood, ((@{ name = 'app'; ver = 1; items = @(@{ id = 'a'; n = 10 }, @{ id = 'b'; n = 20 }) } | ConvertTo-Json -Compress -Depth 4) + "`n"), $utf8NoBom)
    $w3JsonBad = Join-Path $scratch 'w3-bad.json'
    [IO.File]::WriteAllText($w3JsonBad, '{bad', $utf8NoBom)
    $w3XmlFile = Join-Path $scratch 'w3-good.xml'
    [IO.File]::WriteAllText($w3XmlFile, '<root><item id="1">val</item></root>', $utf8NoBom)
    $w3JsonlSeed = (@{ id = 'r1'; v = 1 } | ConvertTo-Json -Compress) + "`n" + (@{ id = 'r2'; v = 2 } | ConvertTo-Json -Compress) + "`n"
    $w3JuncTarget = Join-Path $scratch 'w3-junc-target'
    [void][IO.Directory]::CreateDirectory($w3JuncTarget)

    # Fast direct PATH lookup check (CI miss path + zero telemetry when FILEDO_CLI_STATS_LOG is unset)
    $missSw = [Diagnostics.Stopwatch]::StartNew()
    $missExe = Find-FileDoOnPath -Name 'filedo' -PathValue "$scratch\missing-a;$scratch\missing-b"
    $missSw.Stop()
    Check 'Find-FileDoOnPath returns null fast when absent' (($null -eq $missExe) -and ($missSw.Elapsed.TotalMilliseconds -lt 500)) "ms=$($missSw.Elapsed.TotalMilliseconds)"
    [void](Get-FileDoDrives)
    Check 'Unset FILEDO_CLI_STATS_LOG creates no file' (-not [IO.File]::Exists($unsetStatsPath))

    # The engine search and the plain loop name the same program, whatever stands earlier on PATH (FMSWIN-1194)
    $savedPath = $env:PATH
    try {
        $pathDirs = @{}
        foreach ($k in 'shim', 'bare', 'exe') { $pathDirs[$k] = Join-Path $scratch "path-$k"; [void][IO.Directory]::CreateDirectory($pathDirs[$k]) }
        [IO.File]::WriteAllText((Join-Path $pathDirs.shim 'filedo.cmd'), '@exit /b 0')
        [IO.File]::WriteAllText((Join-Path $pathDirs.bare 'filedo'), '#!/bin/sh')
        [IO.File]::WriteAllText((Join-Path $pathDirs.exe 'filedo.exe'), '')
        foreach ($case in @(
                @('exe only', $pathDirs.exe, 'exe'), @('shim before exe', "$($pathDirs.shim);$($pathDirs.exe)", 'shim'),
                @('extensionless before exe', "$($pathDirs.bare);$($pathDirs.exe)", 'exe'), @('quoted folder', "`"$($pathDirs.exe)`";$($pathDirs.shim)", 'exe'),
                @('absent', "$scratch\missing-a;$($pathDirs.bare)", ''))) {
            $env:PATH = $case[1]
            $viaEngine = [string](Find-FileDoExe)
            $viaLoop = [string](Find-FileDoOnPath)
            $folder = if ($viaEngine) { Split-Path -Parent $viaEngine } else { '' }
            $expected = if ($case[2]) { $pathDirs[$case[2]] } else { '' }
            Check "Find-FileDoExe agrees with the PATH loop: $($case[0])" (($viaEngine -ieq $viaLoop) -and ($folder -ieq $expected)) "engine=$viaEngine loop=$viaLoop"
        }
        # CI has no FileDO: a miss must not search the modules (Get-Command takes 0.7 s for that in a fresh pwsh)
        $env:PATH = "$scratch\missing-a;$scratch\missing-b"
        $missSw = [Diagnostics.Stopwatch]::StartNew()
        $missExe = Find-FileDoExe
        $missSw.Stop()
        Check 'Find-FileDoExe returns null fast when absent' (($null -eq $missExe) -and ($missSw.Elapsed.TotalMilliseconds -lt 300)) "ms=$($missSw.Elapsed.TotalMilliseconds)"
    } finally {
        $env:PATH = $savedPath
    }

    $env:FILEDO_CLI_STATS_LOG = $statsLogPath

    # --- 1. Live FileDO suite (when filedo.exe is installed) --------------------
    $cli = Resolve-FileDoCli
    if ($null -ne $cli) {
        $liveTested = $true
        Check 'Resolve-FileDoCli finds filedo.exe' (Test-Path -LiteralPath $cli.Exe -PathType Leaf) $cli.Exe
        Check 'Find-FileDoOnPath locates filedo on PATH or env' ($null -ne (Find-FileDoOnPath -Name 'filedo') -or -not [string]::IsNullOrWhiteSpace($env:FILEDO_CLI_EXE))
        foreach ($op in @('hash', 'copy', 'move', 'delete', 'backup', 'archive', 'archive list', 'archive extract', 'archive add', 'list', 'sizes', 'info', 'mkdir', 'compare', 'process stop', 'probe-port', 'fetch get', 'fetch check', 'query processes', 'query ports', 'query registry', 'query system', 'query services', 'query tasks', 'query drives', 'query cpu', 'wait', 'text-info', 'replace-text', 'exists', 'read-text', 'write-text', 'data validate', 'data get', 'data query', 'data append', 'data patch', 'link', 'lock acquire', 'lock status', 'lock release', 'unblock', 'prune', 'query dns', 'run')) {
            Check "Capability '$op' discovered" (Test-FileDoCliOperation $op)
        }
        Check 'Option backup --include-root discovered (FILEDO-0339)' (Test-FileDoCliOption 'backup' '--include-root')
        Check 'Option list --type discovered (FILEDO-0351)' (Test-FileDoCliOption 'list' '--type')
        Check 'Option list --exclude-hidden discovered (FILEDO-1132)' (Test-FileDoCliOption 'list' '--exclude-hidden')
        Check 'Option list --exclude-dir/--exclude-file discovered (FILEDO-1174)' ((Test-FileDoCliOption 'list' '--exclude-dir') -and (Test-FileDoCliOption 'list' '--exclude-file'))
        Check 'Option archive extract --permanent/--no-undo discovered (FILEDO-1130)' ((Test-FileDoCliOption 'archive extract' '--permanent') -and (Test-FileDoCliOption 'archive extract' '--no-undo'))
        Check 'Option wait --allow-missing/--for/--port/--closed discovered' ((Test-FileDoCliOption 'wait' '--allow-missing') -and (Test-FileDoCliOption 'wait' '--for') -and (Test-FileDoCliOption 'wait' '--port') -and (Test-FileDoCliOption 'wait' '--closed'))
        Check 'Option commands --compact discovered' (Test-FileDoCliOption 'commands' '--compact')
        Check 'Option move --no-undo discovered (FILEDO-0347)' (Test-FileDoCliOption 'move' '--no-undo')
        Check 'Option query processes nohist matches manifest (FILEDO-0338)' ((Test-FileDoCliOption 'query processes' 'nohist') -eq ($cli.NoHistOps -contains 'query processes'))
        Check 'Wave-3 options discovered (exists/read-text/write-text/link/prune/run)' (
            (Test-FileDoCliOption 'exists' '--resolve') -and
            (Test-FileDoCliOption 'exists' '--items-from') -and
            (Test-FileDoCliOption 'read-text' '--keep-eol') -and
            (Test-FileDoCliOption 'write-text' '--stdin') -and
            (Test-FileDoCliOption 'write-text' '--append') -and
            (Test-FileDoCliOption 'write-text' '--replace') -and
            (Test-FileDoCliOption 'link' '--junction') -and
            (Test-FileDoCliOption 'link' '--symlink') -and
            (Test-FileDoCliOption 'prune' '--apply') -and
            (Test-FileDoCliOption 'run' '--detach')
        )

        # Verify Get-FileDoLiveCaps falls back to `commands --json` when `--compact` exits 10 (older FileDO builds)
        $shimCmd = Join-Path $scratch 'old-filedo-shim.cmd'
        $shimBody = "@echo off`r`necho %* | findstr /C:`"--compact`" >nul`r`nif %errorlevel%==0 exit /b 10`r`n`"$($cli.Exe)`" %*`r`n"
        [IO.File]::WriteAllText($shimCmd, $shimBody, [Text.Encoding]::ASCII)
        $shimCaps = Get-FileDoLiveCaps $shimCmd
        Check 'Get-FileDoLiveCaps falls back on exit 10 from --compact' (($shimCaps -is [array]) -and ($shimCaps -contains 'hash') -and ($shimCaps -contains 'list|--type'))

        # Capability cache (FMSWIN-1194): a cached answer equals the live probe, a damaged file is ignored
        $savedCacheDir = $env:FILEDO_CLI_CACHE_DIR
        try {
            $env:FILEDO_CLI_CACHE_DIR = Join-Path $scratch 'caps'
            $snap = { param($c) (@($c.Ops | Sort-Object) -join ',') + ';' + (@($c.NoHistOps | Sort-Object) -join ',') + ';' + (@($c.Options | Sort-Object) -join ',') }
            Reset-FileDoCliCache
            $probed = & $snap (Resolve-FileDoCli)
            $cacheFile = @(Get-ChildItem -LiteralPath $env:FILEDO_CLI_CACHE_DIR -Filter '*.txt')
            Check 'Live probe writes one capability cache file' ($cacheFile.Count -eq 1)
            $stamp = [IO.File]::GetLastWriteTimeUtc($cacheFile[0].FullName)
            Reset-FileDoCliCache
            Check 'Cached capabilities equal the live probe' ((& $snap (Resolve-FileDoCli)) -ceq $probed)
            Check 'Cache hit does not rewrite the file' ([IO.File]::GetLastWriteTimeUtc($cacheFile[0].FullName) -eq $stamp)
            $lines = [IO.File]::ReadAllLines($cacheFile[0].FullName)
            [IO.File]::WriteAllLines($cacheFile[0].FullName, [string[]]$lines[0..1])
            Reset-FileDoCliCache
            Check 'Truncated cache is ignored and rewritten' (((& $snap (Resolve-FileDoCli)) -ceq $probed) -and ([IO.File]::ReadAllLines($cacheFile[0].FullName).Length -eq $lines.Length))
            $savedTemp = $env:TEMP
            try {
                $env:FILEDO_CLI_CACHE_DIR = ''
                $env:TEMP = ''
                Reset-FileDoCliCache
                Check 'With no folder for the cache the live probe answers' ((& $snap (Resolve-FileDoCli)) -ceq $probed)
            } finally {
                $env:TEMP = $savedTemp
            }
        } finally {
            if ($null -ne $savedCacheDir) { $env:FILEDO_CLI_CACHE_DIR = $savedCacheDir } else { Remove-Item Env:FILEDO_CLI_CACHE_DIR -ErrorAction SilentlyContinue }
            Reset-FileDoCliCache
            $cli = Resolve-FileDoCli
        }

        # A console that is not UTF-8 neither damages a Cyrillic name nor stays changed (FMSWIN-1194)
        $savedEncoding = [Console]::OutputEncoding
        try {
            try { [Console]::OutputEncoding = [Text.Encoding]::GetEncoding(866) } catch { }
            if ([Console]::OutputEncoding.CodePage -eq 866) {
                $cyrDir = Join-Path $scratch (-join [char[]](0x43F, 0x430, 0x43F, 0x43A, 0x430))
                $made = New-FileDoDirectory -Path $cyrDir
                Check 'cp866 console: a Cyrillic folder name comes back whole' (@($made.created)[0] -ceq $cyrDir) "created=$(@($made.created) -join ',')"
                Check 'cp866 console: the encoding is put back' ([Console]::OutputEncoding.CodePage -eq 866) "codePage=$([Console]::OutputEncoding.CodePage)"
            }
        } finally {
            try { [Console]::OutputEncoding = $savedEncoding } catch { }
        }
        Test-RefusedFolder 'filedo'

        # Single-file & batch directory hash
        $gotLower = Get-FileDoSha256 -Path $f1
        $gotUpper = Get-FileDoSha256 -Path $f1 -Upper
        Check 'Get-FileDoSha256 lowercase matches native' ($gotLower -ceq $native1.ToLowerInvariant()) "got=$gotLower"
        Check 'Get-FileDoSha256 -Upper matches native' ($gotUpper -ceq $native1.ToUpperInvariant()) "got=$gotUpper"
        $map = Get-FileDoDirSha256Map -Path $srcDir
        Check 'Get-FileDoDirSha256Map maps top-level file' ($map['alpha.txt'] -ceq $gotLower) "got=$($map['alpha.txt'])"
        Check 'Get-FileDoDirSha256Map maps nested file (slash)' ($map['nested/beta.txt'] -ceq $native2) "got=$($map['nested/beta.txt'])"
        Check 'Get-FileDoDirSha256Map maps full path' ($map[$f2] -ceq $native2)

        # Copy (file -> dir, file -> renamed, overwrite, dir -> dir)
        $dstDir = Join-Path $scratch 'dst'
        [void][IO.Directory]::CreateDirectory($dstDir)
        $renamed = Join-Path $dstDir 'alpha-renamed.txt'
        Copy-FileDoItem -Source $f1 -Destination $renamed -Replace -Permanent
        Check 'Copy-FileDoItem file -> renamed file' ((Test-Path -LiteralPath $renamed -PathType Leaf) -and ((Get-FileHash -LiteralPath $renamed -Algorithm SHA256).Hash.ToLowerInvariant() -ceq $gotLower))
        [IO.File]::WriteAllText($f1, "alpha-v2`n", $utf8NoBom)
        $v2Hash = (Get-FileHash -LiteralPath $f1 -Algorithm SHA256).Hash.ToLowerInvariant()
        Copy-FileDoItem -Source $f1 -Destination $renamed -Replace -Permanent
        Check 'Copy-FileDoItem overwrite -Replace -Permanent' (((Get-FileHash -LiteralPath $renamed -Algorithm SHA256).Hash.ToLowerInvariant()) -ceq $v2Hash)
        $treeDst = Join-Path $scratch 'tree-copy'
        Copy-FileDoItem -Source $srcDir -Destination $treeDst -Replace -Permanent
        Check 'Copy-FileDoItem dir -> new dir' (Test-Path -LiteralPath (Join-Path $treeDst 'nested\beta.txt') -PathType Leaf)

        # Compare folders (equal and differing)
        $cmpEq = Compare-FileDoFolders -Source $srcDir -Destination $treeDst -ByHash
        Check 'Compare-FileDoFolders equal trees' ($cmpEq.Equal -and $cmpEq.ExitCode -eq 0 -and $cmpEq.SameFiles -eq 3) "eq=$($cmpEq.Equal) code=$($cmpEq.ExitCode) same=$($cmpEq.SameFiles)"
        [IO.File]::WriteAllText((Join-Path $treeDst 'alpha.txt'), "mutated`n", $utf8NoBom)
        $cmpDiff = Compare-FileDoFolders -Source $srcDir -Destination $treeDst -ByHash
        Check 'Compare-FileDoFolders differing trees' ((-not $cmpDiff.Equal) -and $cmpDiff.ExitCode -eq 1 -and $cmpDiff.DifferentFiles -eq 1) "eq=$($cmpDiff.Equal) code=$($cmpDiff.ExitCode)"

        # Move
        $moved = Join-Path $dstDir 'alpha-moved.txt'
        Move-FileDoItem -Source $renamed -Destination $moved -Replace -Permanent
        Check 'Move-FileDoItem moves file' ((-not (Test-Path -LiteralPath $renamed)) -and (Test-Path -LiteralPath $moved -PathType Leaf))

        # Zip (plain & -IncludeRoot via filedo backup) + archive list/extract + directory list
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $plainZip = Join-Path $scratch 'plain.zip'
        New-FileDoZip -Source $srcDir -Destination $plainZip
        $zp = [IO.Compression.ZipFile]::OpenRead($plainZip)
        $plainEntries = @($zp.Entries | ForEach-Object { $_.FullName })
        $zp.Dispose()
        Check 'New-FileDoZip plain contains alpha.txt' ($plainEntries -contains 'alpha.txt') ($plainEntries -join ', ')

        $rootZip = Join-Path $scratch 'with-root.zip'
        New-FileDoZip -Source $srcDir -Destination $rootZip -IncludeRoot
        $rootEntries = @(Get-FileDoArchiveEntries -Path $rootZip | ForEach-Object { $_.path })
        Check 'New-FileDoZip -IncludeRoot + Get-FileDoArchiveEntries prefixes src/' (@($rootEntries | Where-Object { $_ -like 'src/*' }).Count -ge 2) ($rootEntries -join ', ')

        $extractedFile = Join-Path $scratch 'extracted-beta.txt'
        Expand-FileDoArchiveEntry -ArchivePath $rootZip -EntryPath 'src/nested/beta.txt' -Destination $extractedFile -Replace
        Check 'Expand-FileDoArchiveEntry extracts matching entry' ((Test-Path -LiteralPath $extractedFile -PathType Leaf) -and ((Get-FileHash -LiteralPath $extractedFile -Algorithm SHA256).Hash.ToLowerInvariant() -ceq $native2))

        $dirs = @(Get-FileDoDirectories -Path $srcDir -Depth 1)
        Check 'Get-FileDoDirectories lists nested folder' ($dirs.Count -eq 1 -and $dirs[0].name -eq 'nested') ($dirs | ConvertTo-Json -Compress)

        # FileDO 1.2 helpers: files, sizes, info, mkdir, archive extract, services, tasks, drives, cpu
        $filesAll = @(Get-FileDoFiles -Path $srcDir)
        $liveSnap['filesAll'] = (@($filesAll | ForEach-Object { "$($_.path)|$($_.sizeBytes)" }) -join ';')
        Check 'Get-FileDoFiles includes hidden and nested' ($filesAll.Count -eq 3 -and (@($filesAll | Where-Object { $_.name -eq '.hidden.txt' }).Count -eq 1)) $liveSnap['filesAll']
        $filesFiltered = @(Get-FileDoFiles -Path $srcDir -Name '*.txt' -Depth 1 -Sort size -Descending -Limit 2)
        $liveSnap['filesFiltered'] = (@($filesFiltered | ForEach-Object { "$($_.path)|$($_.sizeBytes)" }) -join ';')
        Check 'Get-FileDoFiles filters/sorts/limits' ($filesFiltered.Count -eq 2 -and $filesFiltered[0].name -eq 'alpha.txt') $liveSnap['filesFiltered']
        $filesNoHid = @(Get-FileDoFiles -Path $srcDir -Depth 1 -ExcludeHidden)
        $liveSnap['filesNoHid'] = (@($filesNoHid | ForEach-Object { "$($_.path)|$($_.sizeBytes)" }) -join ';')
        Check 'Get-FileDoFiles -ExcludeHidden omits hidden' ($filesNoHid.Count -eq 1 -and $filesNoHid[0].name -eq 'alpha.txt') $liveSnap['filesNoHid']
        $filesNoHidLim = @(Get-FileDoFiles -Path $srcDir -Depth 1 -ExcludeHidden -Limit 1)
        Check 'Get-FileDoFiles -ExcludeHidden -Limit 1 returns visible file' ($filesNoHidLim.Count -eq 1 -and $filesNoHidLim[0].name -eq 'alpha.txt') (@($filesNoHidLim | ForEach-Object { $_.path }) -join ',')
        $filesExcl = @(Get-FileDoFiles -Path $exclDir -ExcludeHidden -ExcludeDir @('nested', 'skipdir') -ExcludeFile @('*.log', '*.sh'))
        $liveSnap['filesExcl'] = (@($filesExcl | ForEach-Object { "$($_.path)|$($_.sizeBytes)" }) -join ';')
        Check 'Get-FileDoFiles -ExcludeDir/-ExcludeFile filters server-side' ($filesExcl.Count -eq 1 -and $filesExcl[0].name -eq 'alpha.txt') $liveSnap['filesExcl']
        $filesWalk = @(Get-FileDoFiles -Path $srcDir -FullWalk)
        Check 'Get-FileDoFiles -FullWalk matches index' ((@($filesWalk | ForEach-Object { "$($_.path)|$($_.sizeBytes)" }) -join ';') -ceq $liveSnap['filesAll'])

        $sizes = Get-FileDoSizes -Path $srcDir -Depth 1
        $liveSnap['sizes'] = "t=$($sizes.totalBytes)|f=$($sizes.totalFiles)|d=$($sizes.totalFolders)|rf=$($sizes.rootFilesCount)|$(@($sizes.folders | ForEach-Object { "$($_.path):$($_.sizeBytes):$($_.fileCount)" }) -join ',')"
        Check 'Get-FileDoSizes matches fixture totals' ($sizes.totalFiles -eq 3 -and $sizes.totalFolders -eq 1 -and $sizes.folders.Count -eq 1) $liveSnap['sizes']

        $fInfo = Get-FileDoInfo -Path $f1 -Hash sha256
        $liveSnap['fileInfo'] = "$($fInfo.type)|$($fInfo.sizeBytes)|$($fInfo.extension)|$($fInfo.checksum.algorithm):$($fInfo.checksum.value)"
        Check 'Get-FileDoInfo file + sha256' ($fInfo.type -eq 'file' -and $fInfo.checksum.value -ceq $v2Hash) $liveSnap['fileInfo']
        $isoRe = '^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{7}(Z|[+-]\d{2}:\d{2})$'
        $f1ModIso = [IO.File]::GetLastWriteTime($f1).ToString('o')
        $f1CrtIso = [IO.File]::GetCreationTime($f1).ToString('o')
        $liveF1Item = $filesAll | Where-Object { $_.name -eq 'alpha.txt' } | Select-Object -First 1
        $liveNoHidItem = $filesNoHid | Where-Object { $_.name -eq 'alpha.txt' } | Select-Object -First 1
        $liveSnap['fileModTime'] = $fInfo.modTime
        $liveSnap['fileCrtTime'] = $fInfo.creationTime
        Check 'Get-FileDoFiles modTime ISO-8601 (7 digits + offset)' ($liveF1Item -and $liveF1Item.modTime -match $isoRe -and $liveF1Item.modTime -ceq $f1ModIso) "got=$($liveF1Item.modTime) exp=$f1ModIso"
        Check 'Get-FileDoFiles filtered modTime ISO-8601' ($liveNoHidItem -and $liveNoHidItem.modTime -match $isoRe -and $liveNoHidItem.modTime -ceq $f1ModIso) "got=$($liveNoHidItem.modTime) exp=$f1ModIso"
        Check 'Get-FileDoInfo file modTime/creationTime ISO-8601' ($fInfo.modTime -match $isoRe -and $fInfo.modTime -ceq $f1ModIso -and $fInfo.creationTime -match $isoRe -and $fInfo.creationTime -ceq $f1CrtIso) "mod=$($fInfo.modTime) crt=$($fInfo.creationTime)"
        $dInfo = Get-FileDoInfo -Path $srcDir
        $liveSnap['dirInfo'] = "$($dInfo.type)|$($dInfo.sizeBytes)|$($dInfo.fileCount)|$($dInfo.folderCount)|$($dInfo.fileSystem)"
        Check 'Get-FileDoInfo folder' ($dInfo.type -eq 'folder' -and $dInfo.fileCount -eq 3 -and $dInfo.folderCount -eq 1) $liveSnap['dirInfo']
        Check 'Get-FileDoInfo folder modTime/creationTime ISO-8601' ($dInfo.modTime -match $isoRe -and $dInfo.creationTime -match $isoRe) "mod=$($dInfo.modTime) crt=$($dInfo.creationTime)"
        $dirHashThrew = $false
        try { [void](Get-FileDoInfo -Path $srcDir -Hash sha256) } catch { $dirHashThrew = $true }
        Check 'Get-FileDoInfo refuses -Hash on folder' $dirHashThrew

        $mkTarget = Join-Path $scratch 'mkdir-live\child'
        $mkNew = New-FileDoDirectory -Path $mkTarget
        Check 'New-FileDoDirectory creates nested dirs' ($mkNew.createdFolders -eq 2 -and (Test-Path -LiteralPath $mkTarget -PathType Container))
        $mkEx = New-FileDoDirectory -Path $mkTarget
        Check 'New-FileDoDirectory existing is idempotent' ($mkEx.createdFolders -eq 0 -and $mkEx.existingFolders -eq 1)

        $exDir = Join-Path $scratch 'archive-live'
        $ex1 = Expand-FileDoArchive -ArchivePath $rootZip -Destination $exDir
        Check 'Expand-FileDoArchive extracts full zip' ($ex1.writtenFiles -eq 3 -and (Test-Path -LiteralPath (Join-Path $exDir 'src\nested\beta.txt') -PathType Leaf)) "written=$($ex1.writtenFiles)"
        $exSkip = Expand-FileDoArchive -ArchivePath $rootZip -Destination $exDir
        Check 'Expand-FileDoArchive skips existing without -Replace' ($exSkip.writtenFiles -eq 0 -and $exSkip.skippedFiles -eq 3) "written=$($exSkip.writtenFiles) skipped=$($exSkip.skippedFiles)"
        $exRep = Expand-FileDoArchive -ArchivePath $rootZip -Destination $exDir -Replace
        Check 'Expand-FileDoArchive overwrites with -Replace' ($exRep.replacedFiles -eq 3 -and $exRep.writtenFiles -eq 3) "replaced=$($exRep.replacedFiles) written=$($exRep.writtenFiles)"

        $svcs = @(Get-FileDoServices -Match 'Winmgmt' -State 'running')
        Check 'Get-FileDoServices returns Winmgmt' ($svcs.Count -ge 1 -and $svcs[0].name -eq 'Winmgmt' -and $svcs[0].state -eq 'running')
        $allSvcs = @(Get-FileDoServices)
        Check 'Get-FileDoServices without -Match works under strict mode' ($allSvcs.Count -gt 1 -and (@($allSvcs | Where-Object { $_.name -eq 'Winmgmt' }).Count -eq 1)) "count=$($allSvcs.Count)"
        $tasks = @(Get-FileDoTasks -Match 'Microsoft')
        Check 'Get-FileDoTasks returns tasks' ($tasks.Count -ge 1 -and -not [string]::IsNullOrWhiteSpace($tasks[0].path))
        $drives = @(Get-FileDoDrives)
        $driveRoot = [IO.Path]::GetPathRoot($scratch)
        Check 'Get-FileDoDrives includes scratch drive' (@($drives | Where-Object { $_.root -ieq $driveRoot }).Count -eq 1)
        $cpu = Get-FileDoCpu
        Check 'Get-FileDoCpu returns cores and name' ($cpu.physicalCores -gt 0 -and -not [string]::IsNullOrWhiteSpace($cpu.processorName))

        # Process & system queries (must not emit friction)
        $hostProcName = [IO.Path]::GetFileNameWithoutExtension((Get-Process -Id $PID).ProcessName)
        $procProbe = Invoke-FileDoJson -Operation 'query processes' -Arguments @('query', 'processes', '--name', "$hostProcName.exe")
        Check 'Invoke-FileDoJson query processes clean' ($procProbe.Ok -and -not $procProbe.Friction -and @($procProbe.Json.data.processes).Count -gt 0) ([string]$procProbe.Friction)
        Check 'Test-FileDoProcessRunning false for absent exe' (-not (Test-FileDoProcessRunning -Name 'definitely-not-running-0865.exe'))
        $procs = @(Get-FileDoProcesses -Name $hostProcName)
        $selfProc = @($procs | Where-Object { [int]$_.pid -eq $PID }) | Select-Object -First 1
        Check 'Get-FileDoProcesses returns pid/parentPid/path' ($null -ne $selfProc -and [int]$selfProc.parentPid -gt 0 -and -not [string]::IsNullOrWhiteSpace([string]$selfProc.path))
        $desc = @(Get-FileDoProcessDescendants -RootPid ([int]$selfProc.parentPid))
        Check 'Get-FileDoProcessDescendants includes current pid' (@($desc | Where-Object { [int]$_.pid -eq $PID }).Count -eq 1)
        $sysInfo = Get-FileDoSystemInfo
        Check 'Get-FileDoSystemInfo returns architecture/osVersion/processorName' ([bool]$sysInfo -and [bool]$sysInfo.architecture -and [bool]$sysInfo.osVersion -and [bool]$sysInfo.processorName)

        # Wait (dead PID exit 11 accepted, existing path)
        Check 'Wait-FileDoPid accepts exited PID (exit 11)' (Wait-FileDoPid -ProcessId 9999999 -Timeout '1s')
        Check 'Wait-FileDoPath exists returns true' (Wait-FileDoPath -Path $f1 -Condition exists -Timeout '1s')

        # Text-info & replace-text
        $tinfo = Get-FileDoTextInfo -Path $f1
        Check 'Get-FileDoTextInfo inspects file' ($null -ne $tinfo)
        $oldFile = Join-Path $scratch 'old.txt'
        $newFile = Join-Path $scratch 'new.txt'
        [IO.File]::WriteAllText($oldFile, 'alpha-v2', $utf8NoBom)
        [IO.File]::WriteAllText($newFile, 'alpha-v3', $utf8NoBom)
        [void](Invoke-FileDoReplaceText -Path @($moved) -OldFile $oldFile -NewFile $newFile -Expect '1')
        Check 'Invoke-FileDoReplaceText updates text' (([IO.File]::ReadAllText($moved)) -eq "alpha-v3`n")

        # Permanent delete (file, folder, missing no-op)
        Remove-FileDoItem -Path $moved -Permanent
        Check 'Remove-FileDoItem deletes single file' (-not (Test-Path -LiteralPath $moved))
        Remove-FileDoItem -Path $treeDst -Permanent
        Check 'Remove-FileDoItem deletes folder tree' (-not (Test-Path -LiteralPath $treeDst))
        Remove-FileDoItem -Path (Join-Path $scratch 'does-not-exist.txt') -Permanent
        Check 'Remove-FileDoItem missing path is no-op' $true

        # Friction detection
        $badRes = Invoke-FileDoJson -Operation 'hash' -Arguments @('hash', '--definitely-invalid-flag-0865') 3>$null
        Check 'Invoke-FileDoJson flags friction on bad option' (-not $badRes.Ok -and [bool]$badRes.Friction) ([string]$badRes.Friction)

        # --- Wave-2 live FileDO 1.2 helpers (FMSWIN-1221) -----------------------
        $stopMiss = Stop-FileDoProcess -ProcessId 9999999 -Name 'definitely-not-running-1221.exe' -Wait '1s'
        Check 'Stop-FileDoProcess missing PID returns alreadyGone (exit 11)' ($stopMiss.alreadyGone -and -not $stopMiss.stopped -and $stopMiss.exitCode -eq 11) "alreadyGone=$($stopMiss.alreadyGone) exit=$($stopMiss.exitCode)"
        $stopDry = Stop-FileDoProcess -ProcessId $PID -DryRun
        Check 'Stop-FileDoProcess -DryRun does not kill self' ($stopDry.dryRun -and $stopDry.exitCode -eq 0 -and $stopDry.plannedCount -ge 1) "dryRun=$($stopDry.dryRun) planned=$($stopDry.plannedCount) exit=$($stopDry.exitCode)"
        $childPath = (Get-Process -Id $PID).Path
        $childProc = Start-Process -FilePath $childPath -ArgumentList @('-NoProfile', '-Command', 'Start-Sleep -Seconds 30') -PassThru -WindowStyle Hidden
        try {
            $stopReal = Stop-FileDoProcess -ProcessId $childProc.Id -Name ([IO.Path]::GetFileName($childPath)) -Force -Wait '3s'
            Check 'Stop-FileDoProcess stops child process' ($stopReal.stopped -and $stopReal.exitCode -eq 0 -and $null -eq (Get-Process -Id $childProc.Id -ErrorAction SilentlyContinue)) "stopped=$($stopReal.stopped) exit=$($stopReal.exitCode)"
        } finally {
            if ($null -ne (Get-Process -Id $childProc.Id -ErrorAction SilentlyContinue)) { Stop-Process -Id $childProc.Id -Force -ErrorAction SilentlyContinue }
        }

        Check 'Wait-FileDoDuration 25ms returns true' (Wait-FileDoDuration -Duration '25ms')
        Check 'Test-FileDoPort open loopback returns true' (Test-FileDoPort -Target "127.0.0.1:$httpPort" -Timeout '500ms')
        Check 'Test-FileDoPort closed port returns false' (-not (Test-FileDoPort -Target '127.0.0.1:1' -Timeout '300ms'))
        Check 'Wait-FileDoPort open loopback returns true' (Wait-FileDoPort -Target "127.0.0.1:$httpPort" -Timeout '1s')
        Check 'Wait-FileDoPort -Closed on closed port returns true' (Wait-FileDoPort -Target '127.0.0.1:1' -Closed -Timeout '1s')

        $ports = @(Get-FileDoPorts -Listen -Protocol tcp -Port $httpPort)
        $liveSnap['ports'] = (@($ports | ForEach-Object { "$($_.protocol)|$($_.localPort)|$($_.state)" } | Sort-Object -Unique) -join ';')
        Check 'Get-FileDoPorts finds loopback listener' ($ports.Count -ge 1 -and $ports[0].state -eq 'LISTEN' -and $ports[0].localPort -eq $httpPort) $liveSnap['ports']

        $urlOkHead = Test-FileDoUrl -Url $okUrl -Method HEAD -Timeout '2s'
        $liveSnap['urlHead'] = "$($urlOkHead.statusCode)|$($urlOkHead.healthy)|$($urlOkHead.contentLength)"
        Check 'Test-FileDoUrl HEAD 200 healthy' ($urlOkHead.healthy -and $urlOkHead.statusCode -eq 200 -and $urlOkHead.contentLength -eq $httpBodyBytes.Length) $liveSnap['urlHead']
        $urlOkGet = Test-FileDoUrl -Url $okUrl -Method GET -Timeout '2s'
        Check 'Test-FileDoUrl GET 200 healthy' ($urlOkGet.healthy -and $urlOkGet.statusCode -eq 200)
        $url404 = Test-FileDoUrl -Url $missingUrl -Method HEAD -Timeout '2s'
        $liveSnap['url404'] = "$($url404.statusCode)|$($url404.healthy)"
        Check 'Test-FileDoUrl HEAD 404 unhealthy' ((-not $url404.healthy) -and $url404.statusCode -eq 404) $liveSnap['url404']
        $urlDead = Test-FileDoUrl -Url $deadUrl -Method HEAD -Timeout '1s'
        Check 'Test-FileDoUrl unreachable returns unhealthy exit 15' ((-not $urlDead.healthy) -and $urlDead.exitCode -eq 15) ($urlDead | ConvertTo-Json -Compress)

        $fetchDst = Join-Path $scratch 'fetched-live.txt'
        $fetched = Invoke-FileDoFetch -Url $okUrl -Destination $fetchDst -Sha256 $httpSha -Replace -Timeout '2s'
        Check 'Invoke-FileDoFetch downloads and verifies sha256' ($fetched.verified -and $fetched.checksum -ceq $httpSha -and ([IO.File]::ReadAllText($fetchDst) -ceq $httpBodyText)) ($fetched | ConvertTo-Json -Compress)
        $badShaThrew = $false
        try { [void](Invoke-FileDoFetch -Url $okUrl -Destination (Join-Path $scratch 'fetched-bad.txt') -Sha256 ('0' * 64) -Replace -Timeout '2s' 3>$null) } catch { $badShaThrew = $true }
        Check 'Invoke-FileDoFetch throws on bad sha256' $badShaThrew

        $regFull = Get-FileDoRegistry -Key $regTestKey
        $liveSnap['reg'] = (@($regFull.values | Sort-Object name | ForEach-Object { "$($_.name)|$($_.type)|$($_.value -join ',')" }) -join ';')
        Check 'Get-FileDoRegistry reads all test values' (@($regFull.values).Count -eq 4 -and $regFull.status -eq 'found') $liveSnap['reg']
        $regLim = Get-FileDoRegistry -Key $regTestKey -Limit 2
        Check 'Get-FileDoRegistry -Limit truncates' (@($regLim.values).Count -eq 2 -and $regLim.truncated)
        $regStr = Get-FileDoRegistryValue -Key $regTestKey -Name 'StrVal'
        $liveSnap['regVal'] = [string]$regStr
        Check 'Get-FileDoRegistryValue returns string value' ($regStr -ceq 'hello') "got=$regStr"
        Check 'Get-FileDoRegistry missing key returns null' ($null -eq (Get-FileDoRegistry -Key "$regTestKey\MissingSub"))
        Check 'Get-FileDoRegistryValue missing value returns null' ($null -eq (Get-FileDoRegistryValue -Key $regTestKey -Name 'NoSuchValue'))
        $regRaw = Get-FileDoRegistryValue -Key $regPsPath -Name 'StrVal'
        Check 'Get-FileDoRegistryValue routes Registry:: native' ($regRaw -ceq 'hello') "got=$regRaw"

        $pdet = @(Get-FileDoProcessDetails -ProcessId $PID)
        $liveSnap['pdet'] = if ($pdet.Count -eq 1) { "$($pdet[0].pid)|$($pdet[0].parentPid)|$($pdet[0].name)" } else { '' }
        Check 'Get-FileDoProcessDetails returns full fields' ($pdet.Count -eq 1 -and $pdet[0].pid -eq $PID -and $pdet[0].parentPid -gt 0 -and $pdet[0].commandLine -and $pdet[0].workingSetBytes -gt 0 -and $pdet[0].handleCount -gt 0) ($pdet | ConvertTo-Json -Compress)
        $pdetCmd = @(Get-FileDoProcessDetails -ProcessId $PID -Cmdline $hostProcName)
        Check 'Get-FileDoProcessDetails -Cmdline filters' ($pdetCmd.Count -eq 1 -and $pdetCmd[0].pid -eq $PID)

        $liveTgz = Join-Path $scratch 'live.tar.gz'
        $tgzRes = New-FileDoTarGz -Source $tarFixture -Destination $liveTgz -Mode @('*.sh=0755') -Mtime '2026-01-02T03:04:05Z'
        $tgzList = Invoke-FileDoJson -Operation 'archive list' -Arguments @('archive', 'list', $liveTgz) -NoStats
        $shEntry = @($tgzList.Json.data.entries | Where-Object { $_.path -like '*run.sh' }) | Select-Object -First 1
        $shMod = if ($null -ne $shEntry -and $shEntry.modified -is [DateTime]) { $shEntry.modified.ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ') } elseif ($null -ne $shEntry) { [string]$shEntry.modified } else { '' }
        Check 'New-FileDoTarGz applies mode and mtime' ($tgzRes.fileCount -eq 2 -and $null -ne $shEntry -and $shEntry.mode -eq '0755' -and $shMod -ceq '2026-01-02T03:04:05Z') ($tgzList.Raw)
        $tgzEntries = @(Get-FileDoArchiveEntries -Path $liveTgz)
        $tgzSh = @($tgzEntries | Where-Object { $_.name -eq 'run.sh' })
        $tgzDirs = @($tgzEntries | Where-Object { $_.isDir })
        Check 'Get-FileDoArchiveEntries maps tar.gz type and size' ($tgzSh.Count -eq 1 -and -not $tgzSh[0].isDir -and $tgzSh[0].uncompressedSize -gt 0 -and $tgzDirs.Count -ge 1) ($tgzEntries | ConvertTo-Json -Compress)

        $addZip = Join-Path $scratch 'add-live.zip'
        $add1 = Add-FileDoArchiveEntry -ArchivePath $addZip -FilePath $f1 -NameInArchive 'custom/one.txt' -Create
        $add2 = Add-FileDoArchiveEntry -ArchivePath $addZip -FilePath $f2 -NameInArchive 'custom/two.txt'
        $addRep = Add-FileDoArchiveEntry -ArchivePath $addZip -FilePath $f2 -NameInArchive 'custom/one.txt' -Replace
        $addEntries = @(Get-FileDoArchiveEntries -Path $addZip | ForEach-Object { $_.path } | Sort-Object)
        $liveSnap['addZip'] = $addEntries -join ';'
        Check 'Add-FileDoArchiveEntry create/add/replace' ($add1.created -and $add2.addedFiles -eq 1 -and $addRep.replacedFiles -eq 1 -and $liveSnap['addZip'] -ceq 'custom/one.txt;custom/two.txt') $liveSnap['addZip']

        # --- Wave-3 live FileDO 1.2 helpers (FMSWIN-1296) -----------------------
        $w3MissPath = Join-Path $scratch 'w3-missing.txt'
        Check 'Test-FileDoPath file Leaf true' (Test-FileDoPath -Path $f1 -PathType Leaf)
        Check 'Test-FileDoPath file Container false' (-not (Test-FileDoPath -Path $f1 -PathType Container))
        Check 'Test-FileDoPath dir Container true' (Test-FileDoPath -Path $srcDir -PathType Container)
        Check 'Test-FileDoPath missing false' (-not (Test-FileDoPath -Path $w3MissPath))
        Check 'Test-FileDoPath Env: routes native true' (Test-FileDoPath -Path 'Env:\PATH')
        Check 'Test-FileDoPath HKCU: routes native true' (Test-FileDoPath -Path 'HKCU:\Software')

        $w3ResF1 = Resolve-FileDoPath -Path $f1
        Check 'Resolve-FileDoPath returns existing path' ($w3ResF1 -ieq [IO.Path]::GetFullPath($f1)) "got=$w3ResF1"
        Check 'Resolve-FileDoPath -AllowMissing returns null' ($null -eq (Resolve-FileDoPath -Path $w3MissPath -AllowMissing))
        $w3ResThrew = $false
        try { [void](Resolve-FileDoPath -Path $w3MissPath) } catch { $w3ResThrew = $true }
        Check 'Resolve-FileDoPath missing throws' $w3ResThrew

        $w3Batch = Test-FileDoPaths -Path @($f1, $srcDir, $w3MissPath) -Resolve -UseItemsFrom
        $liveSnap['w3Batch'] = "$($w3Batch.allExist)|$($w3Batch.existingPaths)|$($w3Batch.missingPaths)|$(@($w3Batch.paths | ForEach-Object { $_.kind }) -join ',')"
        Check 'Test-FileDoPaths --items-from --resolve' ((-not $w3Batch.allExist) -and $w3Batch.existingPaths -eq 2 -and $w3Batch.missingPaths -eq 1 -and $w3Batch.paths[0].kind -eq 'file' -and $w3Batch.paths[1].kind -eq 'folder' -and $w3Batch.paths[2].kind -eq 'none') $liveSnap['w3Batch']

        $w3ReadExact = Read-FileDoText -Path $w3CrlfFile
        $liveSnap['w3ReadExact'] = $w3ReadExact.Replace("`r", '<CR>').Replace("`n", '<LF>')
        Check 'Read-FileDoText preserves CRLF and trailing EOL' ($w3ReadExact -ceq "line1`r`nline2`r`nline3`r`n") $liveSnap['w3ReadExact']
        $w3ReadHead = Read-FileDoText -Path $w3CrlfFile -Head 2 -AsObject
        Check 'Read-FileDoText -Head 2 -AsObject' ($w3ReadHead.selectedLines -eq 2 -and $w3ReadHead.totalLines -eq 3 -and $w3ReadHead.truncated -and $w3ReadHead.lineEndings -eq 'crlf' -and ($w3ReadHead.lines -join ',') -ceq 'line1,line2') ($w3ReadHead | ConvertTo-Json -Compress)
        $w3ReadRange = Read-FileDoText -Path $w3CrlfFile -Lines '2-3' -NormalizeEol
        Check 'Read-FileDoText -Lines 2-3 -NormalizeEol' ($w3ReadRange -ceq "line2`nline3") $w3ReadRange.Replace("`n", '<LF>')
        $w3LinesAll = @(Read-FileDoLines -Path $w3CrlfFile)
        $w3LinesTail = @(Read-FileDoLines -Path $w3CrlfFile -Tail 2)
        $liveSnap['w3LinesTail'] = $w3LinesTail -join '|'
        Check 'Read-FileDoLines full and -Tail 2' (($w3LinesAll -join '|') -ceq 'line1|line2|line3' -and $liveSnap['w3LinesTail'] -ceq 'line2|line3')

        $w3BigFile = Join-Path $scratch 'w3-big-over1m.txt'
        $w3BigText = ('a' * 1100000) + "`r`nend"
        [IO.File]::WriteAllText($w3BigFile, $w3BigText, $utf8NoBom)
        $w3EmptyRead = Join-Path $scratch 'w3-empty-read.txt'
        [IO.File]::WriteAllBytes($w3EmptyRead, [byte[]]@())
        $w3BomRead = Join-Path $scratch 'w3-bom-read.txt'
        [IO.File]::WriteAllText($w3BomRead, "bom`r`nline2", [System.Text.UTF8Encoding]::new($true))
        $w3BatchEmpty = Read-FileDoTexts -Path @()
        $w3BatchOne = Read-FileDoTexts -Path @($w3CrlfFile)
        $w3BatchMulti = Read-FileDoTexts -Path @($w3CrlfFile, $w3EmptyRead, $w3BomRead, $w3BigFile, $w3MissPath) -MaxBytes '2MB' -AllowMissing
        $w3BatchNorm = Read-FileDoTexts -Path @($w3CrlfFile, $w3BomRead) -Encoding 'utf-8' -NormalizeEol
        $w3BatchMissThrew = $false
        try { [void](Read-FileDoTexts -Path @($w3CrlfFile, $w3MissPath) 3>$null) } catch { $w3BatchMissThrew = $true }
        $w3BatchMaxThrew = $false
        try { [void](Read-FileDoTexts -Path @($w3BigFile) -MaxBytes '1MB' 3>$null) } catch { $w3BatchMaxThrew = $true }
        $liveSnap['w3ReadBatch'] = "$($w3BatchMulti.Count)|$($w3BatchMulti[$w3CrlfFile].Length)|$($w3BatchMulti[$w3EmptyRead].Length)|$($w3BatchMulti[$w3BomRead].Length)|$($w3BatchMulti[$w3BigFile].Length)|$($w3BatchNorm[$w3CrlfFile].Replace("`n", '<LF>'))|$($w3BatchNorm[$w3BomRead].Replace("`r", '<CR>').Replace("`n", '<LF>'))"
        Check 'Read-FileDoTexts empty/single/multi/>1MiB/BOM/AllowMissing' (
            $w3BatchEmpty.Count -eq 0 -and
            $w3BatchOne.Count -eq 1 -and $w3BatchOne[$w3CrlfFile] -ceq "line1`r`nline2`r`nline3`r`n" -and
            $w3BatchMulti.Count -eq 4 -and (-not $w3BatchMulti.ContainsKey($w3MissPath)) -and
            $w3BatchMulti[$w3EmptyRead] -ceq '' -and
            $w3BatchMulti[$w3BomRead] -ceq "bom`r`nline2" -and
            $w3BatchMulti[$w3BigFile] -ceq $w3BigText -and
            $w3BatchNorm[$w3CrlfFile] -ceq "line1`nline2`nline3" -and
            $w3BatchMissThrew -and $w3BatchMaxThrew
        ) $liveSnap['w3ReadBatch']

        $w3OutFile = Join-Path $scratch 'w3-write-live.txt'
        $w3W1 = Write-FileDoText -Path $w3OutFile -Text 'first'
        Check 'Write-FileDoText creates file' ($w3W1.created -and -not $w3W1.replaced -and ([IO.File]::ReadAllText($w3OutFile, $utf8NoBom) -ceq 'first'))
        $w3Conflict = $false
        try { [void](Write-FileDoText -Path $w3OutFile -Text 'second' 3>$null) } catch { $w3Conflict = $true }
        Check 'Write-FileDoText refuses overwrite without -Replace' $w3Conflict
        $w3Special = "quote `"here`"`n" + (-join [char[]](0x041F, 0x0440, 0x0438, 0x0432, 0x0435, 0x0442)) + "`n"
        $w3W2 = Write-FileDoText -Path $w3OutFile -Text $w3Special -Replace
        Check 'Write-FileDoText -Replace preserves quotes and Cyrillic' ($w3W2.replaced -and ([IO.File]::ReadAllText($w3OutFile, $utf8NoBom) -ceq $w3Special))
        $w3Add = Add-FileDoText -Path $w3OutFile -Text 'tail'
        Check 'Add-FileDoText appends exact bytes' ($w3Add.appended -and ([IO.File]::ReadAllText($w3OutFile, $utf8NoBom) -ceq ($w3Special + 'tail')))
        $w3EmptyFile = Join-Path $scratch 'w3-empty-live.txt'
        $w3WEmpty = Write-FileDoText -Path $w3EmptyFile -Text ''
        Check 'Write-FileDoText empty string writes 0 bytes' ($w3WEmpty.bytesWritten -eq 0 -and ([IO.File]::ReadAllBytes($w3EmptyFile).Length -eq 0))
        $w3BomFile = Join-Path $scratch 'w3-bom-live.txt'
        $w3WBom = Write-FileDoText -Path $w3BomFile -Text 'bom' -Bom
        $w3BomBytes = [IO.File]::ReadAllBytes($w3BomFile)
        Check 'Write-FileDoText -Bom writes UTF-8 BOM' ($w3WBom.bom -and $w3BomBytes.Length -eq 6 -and $w3BomBytes[0] -eq 0xEF -and $w3BomBytes[1] -eq 0xBB -and $w3BomBytes[2] -eq 0xBF)

        $w3DvOk = Test-FileDoData -Path $w3JsonGood
        $w3DvBad = Test-FileDoData -Path $w3JsonBad
        $w3DvXml = Test-FileDoData -Path $w3XmlFile
        $liveSnap['w3DataVal'] = "$($w3DvOk.valid)|$($w3DvOk.exitCode)|$($w3DvBad.valid)|$($w3DvBad.exitCode)|$($w3DvXml.valid)"
        Check 'Test-FileDoData valid/invalid JSON and XML' ($w3DvOk.valid -and $w3DvOk.exitCode -eq 0 -and (-not $w3DvBad.valid) -and $w3DvBad.exitCode -eq 1 -and $w3DvXml.valid) $liveSnap['w3DataVal']

        $w3Get = Get-FileDoData -Path $w3JsonGood -DataPath 'items[1].n'
        $w3GetMiss = Get-FileDoData -Path $w3JsonGood -DataPath 'no.such' -AllowMissing
        $liveSnap['w3DataGet'] = "$($w3Get.found)|$($w3Get.value)|$($w3GetMiss.found)"
        Check 'Get-FileDoData get nested and -AllowMissing' ($w3Get.found -and [int]$w3Get.value -eq 20 -and (-not $w3GetMiss.found) -and $w3GetMiss.available.Count -ge 1) $liveSnap['w3DataGet']

        $w3JsonlLive = Join-Path $scratch 'w3-live.jsonl'
        [IO.File]::WriteAllText($w3JsonlLive, $w3JsonlSeed, $utf8NoBom)
        $w3App1 = Add-FileDoDataRecord -Path $w3JsonlLive -Record (@{ id = 'r3'; v = 3 } | ConvertTo-Json -Compress)
        $w3App2 = Add-FileDoDataRecord -Path $w3JsonlLive -Record @{ id = 'r4'; v = 4 }
        Check 'Add-FileDoDataRecord appends string and hashtable' ($w3App1.appended -eq 1 -and $w3App2.appended -eq 1)
        $w3Qry = Get-FileDoData -Path $w3JsonlLive -Query -Where @('v >= 2') -Columns @('id', 'v') -Sort 'v:desc' -Limit 2
        $w3QryCnt = Get-FileDoData -Path $w3JsonlLive -Query -Where @('v >= 2') -Count
        $liveSnap['w3DataQry'] = "$($w3Qry.totalMatched)|$($w3Qry.returned)|$($w3QryCnt.count)|$(@($w3Qry.rows | ForEach-Object { "$($_.id):$($_.v)" }) -join ',')"
        Check 'Get-FileDoData query where/columns/sort/limit/count' ($w3Qry.totalMatched -eq 3 -and $w3Qry.returned -eq 2 -and $w3QryCnt.count -eq 3 -and $w3Qry.rows[0].id -eq 'r4') $liveSnap['w3DataQry']

        $w3PatchLive = Join-Path $scratch 'w3-patch-live.json'
        [IO.File]::WriteAllText($w3PatchLive, ((@{ a = 1; b = 2 } | ConvertTo-Json -Compress) + "`n"), $utf8NoBom)
        $w3Dry = Set-FileDoDataPatch -Path $w3PatchLive -Set @('a=99') -DryRun
        $w3AfterDry = [IO.File]::ReadAllText($w3PatchLive, $utf8NoBom) | ConvertFrom-Json
        Check 'Set-FileDoDataPatch -DryRun does not mutate' ($w3Dry.dryRun -and $w3Dry.changed -and [int]$w3AfterDry.a -eq 1)
        $w3Pat = Set-FileDoDataPatch -Path $w3PatchLive -Set @('a=9') -Delete @('b') -NoUndo
        $w3AfterPat = [IO.File]::ReadAllText($w3PatchLive, $utf8NoBom) | ConvertFrom-Json
        $liveSnap['w3Patch'] = "$($w3Pat.changed)|$([int]$w3AfterPat.a)|$($null -ne $w3AfterPat.PSObject.Properties['b'])"
        Check 'Set-FileDoDataPatch -Set and -Delete' ($w3Pat.changed -and [int]$w3AfterPat.a -eq 9 -and $null -eq $w3AfterPat.PSObject.Properties['b']) $liveSnap['w3Patch']

        $w3JuncLive = Join-Path $scratch 'w3-junc-live'
        [void]$w3CreatedJunctions.Add($w3JuncLive)
        $w3LkDry = New-FileDoLink -Path $w3JuncLive -Target $w3JuncTarget -Junction -DryRun
        Check 'New-FileDoLink -DryRun creates nothing' ($w3LkDry.dryRun -and -not [IO.Directory]::Exists($w3JuncLive))
        $w3Lk = New-FileDoLink -Path $w3JuncLive -Target $w3JuncTarget -Junction -NoUndo
        Check 'New-FileDoLink -Junction creates junction' ($w3Lk.kind -eq 'junction' -and [IO.Directory]::Exists($w3JuncLive))
        try { [IO.Directory]::Delete($w3JuncLive, $false) } catch { }

        $w3LockLive = Join-Path $scratch 'w3-live.lock'
        $w3St0 = Get-FileDoLockStatus -Path $w3LockLive
        $w3Acq = Enter-FileDoLock -Path $w3LockLive -Reason 'selftest' -OwnerPid $PID
        $w3St1 = Get-FileDoLockStatus -Path $w3LockLive
        $w3Acq2 = Enter-FileDoLock -Path $w3LockLive -Reason 'contend' -Wait '50ms' -OwnerPid $PID
        $w3RelBad = Exit-FileDoLock -Path $w3LockLive -Token 'wrong-token'
        $w3RelOk = Exit-FileDoLock -Path $w3LockLive -Token $w3Acq.token
        $w3St2 = Get-FileDoLockStatus -Path $w3LockLive
        Check 'FileDoLock free->acquire->held->contention->wrongToken->release->free' (
            (-not $w3St0.held) -and $w3Acq.acquired -and $w3St1.held -and
            (-not $w3Acq2.acquired) -and $w3Acq2.exitCode -eq 2 -and
            (-not $w3RelBad.released) -and $w3RelBad.exitCode -eq 2 -and
            $w3RelOk.released -and (-not $w3St2.held)
        )

        $w3UbLive = Join-Path $scratch 'w3-ub-live.txt'
        [IO.File]::WriteAllText($w3UbLive, 'downloaded', $utf8NoBom)
        Set-Content -LiteralPath "$w3UbLive`:Zone.Identifier" -Value "[ZoneTransfer]`r`nZoneId=3" -Encoding Ascii
        $w3Ub1 = Unblock-FileDoItem -Path @($w3UbLive) -NoUndo
        $w3Ub2 = Unblock-FileDoItem -Path @($w3UbLive) -NoUndo
        Check 'Unblock-FileDoItem removes ADS then no-ops' ($w3Ub1.changedItems -eq 1 -and $w3Ub2.changedItems -eq 0 -and $w3Ub2.unchangedItems -eq 1)

        $w3PruneLive = Join-Path $scratch 'w3-prune-live'
        [void][IO.Directory]::CreateDirectory($w3PruneLive)
        foreach ($k in 1..3) {
            $pf = Join-Path $w3PruneLive "p$k.txt"
            [IO.File]::WriteAllText($pf, "x$k", $utf8NoBom)
            [IO.File]::SetLastWriteTimeUtc($pf, [DateTime]::UtcNow.AddDays(-10 + $k))
        }
        $w3PrPrev = Invoke-FileDoPrune -Path $w3PruneLive -KeepNewest 1
        $w3PrApp = Invoke-FileDoPrune -Path $w3PruneLive -KeepNewest 1 -Apply -Permanent
        $liveSnap['w3Prune'] = "$($w3PrPrev.candidateCount)|$($w3PrApp.removedCount)|$($w3PrApp.keptCount)"
        Check 'Invoke-FileDoPrune preview then -Apply' ($w3PrPrev.dryRun -and $w3PrPrev.candidateCount -eq 2 -and @(Get-ChildItem -LiteralPath $w3PruneLive).Count -eq 1 -and $w3PrApp.removedCount -eq 2 -and $w3PrApp.keptCount -eq 1) $liveSnap['w3Prune']

        $w3DnsOk = Resolve-FileDoDns -HostName 'localhost' -Type a -Timeout '2s'
        $w3DnsBad = Resolve-FileDoDns -HostName 'nonexistent.invalid' -Type a -Timeout '2s'
        $liveSnap['w3Dns'] = "$($w3DnsOk.resolved)|$($w3DnsOk.a -join ',')|$($w3DnsBad.resolved)|$($w3DnsBad.exitCode)"
        Check 'Resolve-FileDoDns localhost and invalid' ($w3DnsOk.resolved -and ($w3DnsOk.a -contains '127.0.0.1') -and (-not $w3DnsBad.resolved) -and $w3DnsBad.exitCode -eq 15) $liveSnap['w3Dns']

        $w3RunLog = Join-Path $scratch 'w3-run-live.log'
        $w3RunOk = Invoke-FileDoCommand -Program 'cmd.exe' -ArgumentList @('/c', 'echo', 'w3-run-ok') -Timeout '5s' -LogPath $w3RunLog -Tail 5
        $w3RunFail = Invoke-FileDoCommand -Program 'cmd.exe' -ArgumentList @('/c', 'exit', '/b', '3') -Timeout '5s'
        $w3RunDet = Invoke-FileDoCommand -Program 'cmd.exe' -ArgumentList @('/c', 'echo', 'w3-det') -Detach -LogPath (Join-Path $scratch 'w3-run-det.log')
        Check 'Invoke-FileDoCommand ok/fail/detach' ($w3RunOk.ok -and $w3RunOk.exitCode -eq 0 -and ($w3RunOk.tail -join '') -like '*w3-run-ok*' -and (-not $w3RunFail.ok) -and $w3RunFail.exitCode -eq 3 -and $w3RunDet.ok -and $w3RunDet.status -eq 'running' -and $w3RunDet.id -gt 0 -and $w3RunDet.mode -eq 'filedo') ($w3RunDet | ConvertTo-Json -Compress)
        $w3RunLong = Invoke-FileDoCommand -Program 'cmd.exe' -ArgumentList @('/c', 'ping -n 10 127.0.0.1 >nul') -Detach
        $w3RunSt1 = Get-FileDoRunStatus -Run $w3RunLong
        $w3RunStop = Stop-FileDoRun -Run $w3RunLong -Wait '5s'
        $w3RunSt2 = Get-FileDoRunStatus -Run $w3RunLong
        Check 'Get-FileDoRunStatus and Stop-FileDoRun (live)' ($w3RunLong.mode -eq 'filedo' -and $w3RunSt1.running -and $w3RunStop.ok -and (-not $w3RunSt2.running)) ("st1=$($w3RunSt1.status) stop=$($w3RunStop.status) st2=$($w3RunSt2.status)")
    } else {
        Write-Host '  INFO  filedo.exe not found on this host - running native fallback checks only' -ForegroundColor Yellow
        [IO.File]::WriteAllText($f1, "alpha-v2`n", $utf8NoBom)
        $v2Hash = (Get-FileHash -LiteralPath $f1 -Algorithm SHA256).Hash.ToLowerInvariant()
    }

    # --- 2. Native PowerShell/.NET fallback suite (FILEDO_CLI_DISABLE=1) --------
    $env:FILEDO_CLI_DISABLE = '1'
    Reset-FileDoCliCache
    Test-RefusedFolder 'fallback'
    Check 'Fallback mode disables Resolve-FileDoCli' ($null -eq (Resolve-FileDoCli))

    $fbHash = Get-FileDoSha256 -Path $f1
    Check 'Fallback Get-FileDoSha256 matches' ($fbHash -ceq $v2Hash)
    $fbMap = Get-FileDoDirSha256Map -Path $srcDir
    Check 'Fallback Get-FileDoDirSha256Map maps nested file' ($fbMap['nested/beta.txt'] -ceq $native2)

    $fbCopy = Join-Path $scratch 'fb-copy.txt'
    Copy-FileDoItem -Source $f1 -Destination $fbCopy -Replace -Permanent
    Check 'Fallback Copy-FileDoItem copies file' (Test-Path -LiteralPath $fbCopy -PathType Leaf)
    $fbTree = Join-Path $scratch 'fb-tree'
    Copy-FileDoItem -Source $srcDir -Destination $fbTree -Replace -Permanent
    Check 'Fallback Copy-FileDoItem copies directory' (Test-Path -LiteralPath (Join-Path $fbTree 'nested\beta.txt') -PathType Leaf)

    $fbCmp = Compare-FileDoFolders -Source $srcDir -Destination $fbTree -ByHash
    Check 'Fallback Compare-FileDoFolders equal' ($fbCmp.Equal -and $fbCmp.SameFiles -eq 3) "same=$($fbCmp.SameFiles)"

    $fbMoved = Join-Path $scratch 'fb-moved.txt'
    Move-FileDoItem -Source $fbCopy -Destination $fbMoved -Replace -Permanent
    Check 'Fallback Move-FileDoItem moves file' ((-not (Test-Path -LiteralPath $fbCopy)) -and (Test-Path -LiteralPath $fbMoved -PathType Leaf))

    $fbZip = Join-Path $scratch 'fb.zip'
    New-FileDoZip -Source $srcDir -Destination $fbZip -IncludeRoot
    Check 'Fallback New-FileDoZip writes zip' (Test-Path -LiteralPath $fbZip -PathType Leaf)
    $fbEntries = @(Get-FileDoArchiveEntries -Path $fbZip | ForEach-Object { $_.path })
    Check 'Fallback Get-FileDoArchiveEntries lists nested entry' ($fbEntries -contains 'src/nested/beta.txt') ($fbEntries -join ', ')
    $fbExtract = Join-Path $scratch 'fb-beta.txt'
    Expand-FileDoArchiveEntry -ArchivePath $fbZip -EntryPath 'src/nested/beta.txt' -Destination $fbExtract -Replace
    Check 'Fallback Expand-FileDoArchiveEntry extracts entry' ((Test-Path -LiteralPath $fbExtract -PathType Leaf) -and ((Get-FileDoSha256 $fbExtract) -ceq $native2))
    $fbDirs = @(Get-FileDoDirectories -Path $srcDir -Depth 1)
    Check 'Fallback Get-FileDoDirectories lists nested folder' ($fbDirs.Count -eq 1 -and $fbDirs[0].name -eq 'nested')

    # Fallback FileDO 1.2 helpers + parity checks against live snapshots
    $fbFilesAll = @(Get-FileDoFiles -Path $srcDir)
    $fbFilesAllNorm = (@($fbFilesAll | ForEach-Object { "$($_.path)|$($_.sizeBytes)" }) -join ';')
    Check 'Fallback Get-FileDoFiles includes hidden and nested' ($fbFilesAll.Count -eq 3 -and (@($fbFilesAll | Where-Object { $_.name -eq '.hidden.txt' }).Count -eq 1)) $fbFilesAllNorm
    if ($liveSnap.ContainsKey('filesAll')) {
        Check 'Parity Get-FileDoFiles (all)' ($fbFilesAllNorm -ceq $liveSnap['filesAll']) "live=$($liveSnap['filesAll']) fb=$fbFilesAllNorm"
    }
    $fbFilesFiltered = @(Get-FileDoFiles -Path $srcDir -Name '*.txt' -Depth 1 -Sort size -Descending -Limit 2)
    $fbFilesFilteredNorm = (@($fbFilesFiltered | ForEach-Object { "$($_.path)|$($_.sizeBytes)" }) -join ';')
    Check 'Fallback Get-FileDoFiles filters/sorts/limits' ($fbFilesFiltered.Count -eq 2 -and $fbFilesFiltered[0].name -eq 'alpha.txt') $fbFilesFilteredNorm
    if ($liveSnap.ContainsKey('filesFiltered')) {
        Check 'Parity Get-FileDoFiles (filtered)' ($fbFilesFilteredNorm -ceq $liveSnap['filesFiltered']) "live=$($liveSnap['filesFiltered']) fb=$fbFilesFilteredNorm"
    }
    $fbFilesNoHid = @(Get-FileDoFiles -Path $srcDir -Depth 1 -ExcludeHidden)
    $fbFilesNoHidNorm = (@($fbFilesNoHid | ForEach-Object { "$($_.path)|$($_.sizeBytes)" }) -join ';')
    Check 'Fallback Get-FileDoFiles -ExcludeHidden omits hidden' ($fbFilesNoHid.Count -eq 1 -and $fbFilesNoHid[0].name -eq 'alpha.txt')
    if ($liveSnap.ContainsKey('filesNoHid')) {
        Check 'Parity Get-FileDoFiles (-ExcludeHidden)' ($fbFilesNoHidNorm -ceq $liveSnap['filesNoHid']) "live=$($liveSnap['filesNoHid']) fb=$fbFilesNoHidNorm"
    }
    $fbFilesNoHidLim = @(Get-FileDoFiles -Path $srcDir -Depth 1 -ExcludeHidden -Limit 1)
    Check 'Fallback Get-FileDoFiles -ExcludeHidden -Limit 1' ($fbFilesNoHidLim.Count -eq 1 -and $fbFilesNoHidLim[0].name -eq 'alpha.txt')
    $fbFilesExcl = @(Get-FileDoFiles -Path $exclDir -ExcludeHidden -ExcludeDir @('nested', 'skipdir') -ExcludeFile @('*.log', '*.sh'))
    $fbFilesExclNorm = (@($fbFilesExcl | ForEach-Object { "$($_.path)|$($_.sizeBytes)" }) -join ';')
    Check 'Fallback Get-FileDoFiles -ExcludeDir/-ExcludeFile' ($fbFilesExcl.Count -eq 1 -and $fbFilesExcl[0].name -eq 'alpha.txt') $fbFilesExclNorm
    if ($liveSnap.ContainsKey('filesExcl')) {
        Check 'Parity Get-FileDoFiles (-ExcludeDir/-ExcludeFile)' ($fbFilesExclNorm -ceq $liveSnap['filesExcl']) "live=$($liveSnap['filesExcl']) fb=$fbFilesExclNorm"
    }

    $fbSizes = Get-FileDoSizes -Path $srcDir -Depth 1
    $fbSizesNorm = "t=$($fbSizes.totalBytes)|f=$($fbSizes.totalFiles)|d=$($fbSizes.totalFolders)|rf=$($fbSizes.rootFilesCount)|$(@($fbSizes.folders | ForEach-Object { "$($_.path):$($_.sizeBytes):$($_.fileCount)" }) -join ',')"
    Check 'Fallback Get-FileDoSizes matches fixture totals' ($fbSizes.totalFiles -eq 3 -and $fbSizes.totalFolders -eq 1 -and $fbSizes.folders.Count -eq 1) $fbSizesNorm
    if ($liveSnap.ContainsKey('sizes')) {
        Check 'Parity Get-FileDoSizes' ($fbSizesNorm -ceq $liveSnap['sizes']) "live=$($liveSnap['sizes']) fb=$fbSizesNorm"
    }

    $fbFileInfo = Get-FileDoInfo -Path $f1 -Hash sha256
    $fbFileInfoNorm = "$($fbFileInfo.type)|$($fbFileInfo.sizeBytes)|$($fbFileInfo.extension)|$($fbFileInfo.checksum.algorithm):$($fbFileInfo.checksum.value)"
    Check 'Fallback Get-FileDoInfo file + sha256' ($fbFileInfo.type -eq 'file' -and $fbFileInfo.checksum.value -ceq $v2Hash)
    if ($liveSnap.ContainsKey('fileInfo')) {
        Check 'Parity Get-FileDoInfo (file + sha256)' ($fbFileInfoNorm -ceq $liveSnap['fileInfo']) "live=$($liveSnap['fileInfo']) fb=$fbFileInfoNorm"
    }
    $isoRe = '^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{7}(Z|[+-]\d{2}:\d{2})$'
    $f1ModIsoFb = [IO.File]::GetLastWriteTime($f1).ToString('o')
    $f1CrtIsoFb = [IO.File]::GetCreationTime($f1).ToString('o')
    $fbF1Item = $fbFilesAll | Where-Object { $_.name -eq 'alpha.txt' } | Select-Object -First 1
    Check 'Fallback Get-FileDoFiles modTime ISO-8601 (7 digits + offset)' ($fbF1Item -and $fbF1Item.modTime -match $isoRe -and $fbF1Item.modTime -ceq $f1ModIsoFb) "got=$($fbF1Item.modTime) exp=$f1ModIsoFb"
    Check 'Fallback Get-FileDoInfo file modTime/creationTime ISO-8601' ($fbFileInfo.modTime -match $isoRe -and $fbFileInfo.modTime -ceq $f1ModIsoFb -and $fbFileInfo.creationTime -match $isoRe -and $fbFileInfo.creationTime -ceq $f1CrtIsoFb) "mod=$($fbFileInfo.modTime) crt=$($fbFileInfo.creationTime)"
    if ($liveSnap.ContainsKey('fileModTime')) {
        Check 'Parity Get-FileDoInfo file modTime/creationTime' ($fbFileInfo.modTime -ceq $liveSnap['fileModTime'] -and $fbFileInfo.creationTime -ceq $liveSnap['fileCrtTime']) "live=$($liveSnap['fileModTime']) fb=$($fbFileInfo.modTime)"
    }
    $fbDirInfo = Get-FileDoInfo -Path $srcDir
    $fbDirInfoNorm = "$($fbDirInfo.type)|$($fbDirInfo.sizeBytes)|$($fbDirInfo.fileCount)|$($fbDirInfo.folderCount)|$($fbDirInfo.fileSystem)"
    Check 'Fallback Get-FileDoInfo folder' ($fbDirInfo.type -eq 'folder' -and $fbDirInfo.fileCount -eq 3 -and $fbDirInfo.folderCount -eq 1)
    Check 'Fallback Get-FileDoInfo folder modTime/creationTime ISO-8601' ($fbDirInfo.modTime -match $isoRe -and $fbDirInfo.creationTime -match $isoRe) "mod=$($fbDirInfo.modTime) crt=$($fbDirInfo.creationTime)"
    if ($liveSnap.ContainsKey('dirInfo')) {
        Check 'Parity Get-FileDoInfo (folder)' ($fbDirInfoNorm -ceq $liveSnap['dirInfo']) "live=$($liveSnap['dirInfo']) fb=$fbDirInfoNorm"
    }
    $fbDirHashThrew = $false
    try { [void](Get-FileDoInfo -Path $srcDir -Hash sha256) } catch { $fbDirHashThrew = $true }
    Check 'Fallback Get-FileDoInfo refuses -Hash on folder' $fbDirHashThrew

    $fbMkTarget = Join-Path $scratch 'mkdir-fb\child'
    $fbMkNew = New-FileDoDirectory -Path $fbMkTarget
    Check 'Fallback New-FileDoDirectory creates nested dirs' ($fbMkNew.createdFolders -eq 2 -and (Test-Path -LiteralPath $fbMkTarget -PathType Container))
    $fbMkEx = New-FileDoDirectory -Path $fbMkTarget
    Check 'Fallback New-FileDoDirectory existing is idempotent' ($fbMkEx.createdFolders -eq 0 -and $fbMkEx.existingFolders -eq 1)

    $fbExDir = Join-Path $scratch 'archive-fb'
    $fbEx1 = Expand-FileDoArchive -ArchivePath $fbZip -Destination $fbExDir
    Check 'Fallback Expand-FileDoArchive extracts full zip' ($fbEx1.writtenFiles -eq 3 -and (Test-Path -LiteralPath (Join-Path $fbExDir 'src\nested\beta.txt') -PathType Leaf)) "written=$($fbEx1.writtenFiles)"
    $fbExSkip = Expand-FileDoArchive -ArchivePath $fbZip -Destination $fbExDir
    Check 'Fallback Expand-FileDoArchive skips existing without -Replace' ($fbExSkip.writtenFiles -eq 0 -and $fbExSkip.skippedFiles -eq 3)
    $fbExRep = Expand-FileDoArchive -ArchivePath $fbZip -Destination $fbExDir -Replace
    Check 'Fallback Expand-FileDoArchive overwrites with -Replace' ($fbExRep.replacedFiles -eq 3 -and $fbExRep.writtenFiles -eq 3)

    $fbSvcs = @(Get-FileDoServices -Match 'Winmgmt' -State 'running')
    Check 'Fallback Get-FileDoServices returns Winmgmt' ($fbSvcs.Count -ge 1 -and $fbSvcs[0].name -eq 'Winmgmt' -and $fbSvcs[0].state -eq 'running')
    $fbTasks = @(Get-FileDoTasks -Match 'Microsoft')
    Check 'Fallback Get-FileDoTasks returns tasks' ($fbTasks.Count -ge 1 -and -not [string]::IsNullOrWhiteSpace($fbTasks[0].path))
    $fbDrives = @(Get-FileDoDrives)
    $driveRoot = [IO.Path]::GetPathRoot($scratch)
    Check 'Fallback Get-FileDoDrives includes scratch drive' (@($fbDrives | Where-Object { $_.root -ieq $driveRoot }).Count -eq 1)
    $fbCpu = Get-FileDoCpu
    Check 'Fallback Get-FileDoCpu returns cores and name' ($fbCpu.physicalCores -gt 0 -and -not [string]::IsNullOrWhiteSpace($fbCpu.processorName))

    $hostProcName = [IO.Path]::GetFileNameWithoutExtension((Get-Process -Id $PID).ProcessName)
    Check 'Fallback Test-FileDoProcessRunning detects host shell' (Test-FileDoProcessRunning -Name $hostProcName)
    $fbProcs = @(Get-FileDoProcesses -Name $hostProcName)
    $fbSelf = @($fbProcs | Where-Object { [int]$_.pid -eq $PID }) | Select-Object -First 1
    Check 'Fallback Get-FileDoProcesses returns parentPid/path' ($null -ne $fbSelf -and [int]$fbSelf.parentPid -gt 0 -and -not [string]::IsNullOrWhiteSpace([string]$fbSelf.path))
    $fbDesc = @(Get-FileDoProcessDescendants -RootPid ([int]$fbSelf.parentPid))
    Check 'Fallback Get-FileDoProcessDescendants includes current pid' (@($fbDesc | Where-Object { [int]$_.pid -eq $PID }).Count -eq 1)
    $fbSys = Get-FileDoSystemInfo
    Check 'Fallback Get-FileDoSystemInfo returns osVersion/processorName' ([bool]$fbSys -and [bool]$fbSys.osVersion -and [bool]$fbSys.processorName)

    Check 'Fallback Wait-FileDoPid exited PID' (Wait-FileDoPid -ProcessId 9999999 -Timeout '1s')
    Check 'Fallback Wait-FileDoPath exists' (Wait-FileDoPath -Path $f1 -Condition exists -Timeout '1s')

    $fbTinfo = Get-FileDoTextInfo -Path $f1
    Check 'Fallback Get-FileDoTextInfo returns files' (@($fbTinfo.files).Count -eq 1)
    $fbOld = Join-Path $scratch 'fb-old.txt'
    $fbNew = Join-Path $scratch 'fb-new.txt'
    [IO.File]::WriteAllText($fbOld, 'alpha-v2', $utf8NoBom)
    [IO.File]::WriteAllText($fbNew, 'alpha-fb', $utf8NoBom)
    [void](Invoke-FileDoReplaceText -Path @($fbMoved) -OldFile $fbOld -NewFile $fbNew -Expect '1')
    Check 'Fallback Invoke-FileDoReplaceText updates text' (([IO.File]::ReadAllText($fbMoved)) -eq "alpha-fb`n")

    Remove-FileDoItem -Path $fbMoved -Permanent
    Check 'Fallback Remove-FileDoItem deletes file' (-not (Test-Path -LiteralPath $fbMoved))
    Remove-FileDoItem -Path $fbTree -Permanent
    Check 'Fallback Remove-FileDoItem deletes folder' (-not (Test-Path -LiteralPath $fbTree))

    # --- Wave-2 fallback + parity checks (FMSWIN-1221) ------------------------
    $fbStopMiss = Stop-FileDoProcess -ProcessId 9999999 -Name 'definitely-not-running-1221.exe' -Wait '1s'
    Check 'Fallback Stop-FileDoProcess missing PID returns alreadyGone' ($fbStopMiss.alreadyGone -and -not $fbStopMiss.stopped -and $fbStopMiss.exitCode -eq 11)
    $fbStopDry = Stop-FileDoProcess -ProcessId $PID -DryRun
    Check 'Fallback Stop-FileDoProcess -DryRun does not kill self' ($fbStopDry.dryRun -and $fbStopDry.exitCode -eq 0 -and $fbStopDry.plannedCount -eq 1)
    $fbChildPath = (Get-Process -Id $PID).Path
    $fbChildProc = Start-Process -FilePath $fbChildPath -ArgumentList @('-NoProfile', '-Command', 'Start-Sleep -Seconds 30') -PassThru -WindowStyle Hidden
    try {
        $fbStopReal = Stop-FileDoProcess -ProcessId $fbChildProc.Id -Name ([IO.Path]::GetFileName($fbChildPath)) -Force -Wait '3s'
        Check 'Fallback Stop-FileDoProcess stops child process' ($fbStopReal.stopped -and $fbStopReal.exitCode -eq 0 -and $null -eq (Get-Process -Id $fbChildProc.Id -ErrorAction SilentlyContinue))
    } finally {
        if ($null -ne (Get-Process -Id $fbChildProc.Id -ErrorAction SilentlyContinue)) { Stop-Process -Id $fbChildProc.Id -Force -ErrorAction SilentlyContinue }
    }

    Check 'Fallback Wait-FileDoDuration 25ms returns true' (Wait-FileDoDuration -Duration '25ms')
    Check 'Fallback Test-FileDoPort open loopback returns true' (Test-FileDoPort -Target "127.0.0.1:$httpPort" -Timeout '500ms')
    Check 'Fallback Test-FileDoPort closed port returns false' (-not (Test-FileDoPort -Target '127.0.0.1:1' -Timeout '300ms'))
    Check 'Fallback Wait-FileDoPort open loopback returns true' (Wait-FileDoPort -Target "127.0.0.1:$httpPort" -Timeout '1s')
    Check 'Fallback Wait-FileDoPort -Closed on closed port returns true' (Wait-FileDoPort -Target '127.0.0.1:1' -Closed -Timeout '1s')

    $fbPorts = @(Get-FileDoPorts -Listen -Protocol tcp -Port $httpPort)
    $fbPortsNorm = (@($fbPorts | ForEach-Object { "$($_.protocol)|$($_.localPort)|$($_.state)" } | Sort-Object -Unique) -join ';')
    Check 'Fallback Get-FileDoPorts finds loopback listener' ($fbPorts.Count -ge 1 -and $fbPorts[0].state -eq 'LISTEN' -and $fbPorts[0].localPort -eq $httpPort) $fbPortsNorm
    if ($liveSnap.ContainsKey('ports')) {
        Check 'Parity Get-FileDoPorts' ($fbPortsNorm -ceq $liveSnap['ports']) "live=$($liveSnap['ports']) fb=$fbPortsNorm"
    }

    $fbUrlHead = Test-FileDoUrl -Url $okUrl -Method HEAD -Timeout '2s'
    $fbUrlHeadNorm = "$($fbUrlHead.statusCode)|$($fbUrlHead.healthy)|$($fbUrlHead.contentLength)"
    Check 'Fallback Test-FileDoUrl HEAD 200 healthy' ($fbUrlHead.healthy -and $fbUrlHead.statusCode -eq 200 -and $fbUrlHead.contentLength -eq $httpBodyBytes.Length) $fbUrlHeadNorm
    if ($liveSnap.ContainsKey('urlHead')) {
        Check 'Parity Test-FileDoUrl HEAD 200' ($fbUrlHeadNorm -ceq $liveSnap['urlHead']) "live=$($liveSnap['urlHead']) fb=$fbUrlHeadNorm"
    }
    $fbUrl404 = Test-FileDoUrl -Url $missingUrl -Method HEAD -Timeout '2s'
    $fbUrl404Norm = "$($fbUrl404.statusCode)|$($fbUrl404.healthy)"
    Check 'Fallback Test-FileDoUrl HEAD 404 unhealthy' ((-not $fbUrl404.healthy) -and $fbUrl404.statusCode -eq 404) $fbUrl404Norm
    if ($liveSnap.ContainsKey('url404')) {
        Check 'Parity Test-FileDoUrl HEAD 404' ($fbUrl404Norm -ceq $liveSnap['url404']) "live=$($liveSnap['url404']) fb=$fbUrl404Norm"
    }
    $fbUrlDead = Test-FileDoUrl -Url $deadUrl -Method HEAD -Timeout '1s'
    Check 'Fallback Test-FileDoUrl unreachable exit 15' ((-not $fbUrlDead.healthy) -and $fbUrlDead.exitCode -eq 15)

    $fbFetchDst = Join-Path $scratch 'fetched-fb.txt'
    $fbFetched = Invoke-FileDoFetch -Url $okUrl -Destination $fbFetchDst -Sha256 $httpSha -Replace -Timeout '2s'
    Check 'Fallback Invoke-FileDoFetch downloads and verifies sha256' ($fbFetched.verified -and $fbFetched.checksum -ceq $httpSha -and ([IO.File]::ReadAllText($fbFetchDst) -ceq $httpBodyText))
    $fbBadShaThrew = $false
    try { [void](Invoke-FileDoFetch -Url $okUrl -Destination (Join-Path $scratch 'fetched-fb-bad.txt') -Sha256 ('0' * 64) -Replace -Timeout '2s') } catch { $fbBadShaThrew = $true }
    Check 'Fallback Invoke-FileDoFetch throws on bad sha256' $fbBadShaThrew

    $fbRegFull = Get-FileDoRegistry -Key $regTestKey
    $fbRegNorm = (@($fbRegFull.values | Sort-Object name | ForEach-Object { "$($_.name)|$($_.type)|$($_.value -join ',')" }) -join ';')
    Check 'Fallback Get-FileDoRegistry reads all test values' (@($fbRegFull.values).Count -eq 4 -and $fbRegFull.status -eq 'found') $fbRegNorm
    if ($liveSnap.ContainsKey('reg')) {
        Check 'Parity Get-FileDoRegistry' ($fbRegNorm -ceq $liveSnap['reg']) "live=$($liveSnap['reg']) fb=$fbRegNorm"
    }
    $fbRegLim = Get-FileDoRegistry -Key $regTestKey -Limit 2
    Check 'Fallback Get-FileDoRegistry -Limit truncates' (@($fbRegLim.values).Count -eq 2 -and $fbRegLim.truncated)
    $fbRegVal = Get-FileDoRegistryValue -Key $regTestKey -Name 'StrVal'
    Check 'Fallback Get-FileDoRegistryValue returns string value' ($fbRegVal -ceq 'hello')
    if ($liveSnap.ContainsKey('regVal')) {
        Check 'Parity Get-FileDoRegistryValue' ([string]$fbRegVal -ceq $liveSnap['regVal'])
    }
    Check 'Fallback Get-FileDoRegistry missing key returns null' ($null -eq (Get-FileDoRegistry -Key "$regTestKey\MissingSub"))

    $fbPdet = @(Get-FileDoProcessDetails -ProcessId $PID)
    $fbPdetNorm = if ($fbPdet.Count -eq 1) { "$($fbPdet[0].pid)|$($fbPdet[0].parentPid)|$($fbPdet[0].name)" } else { '' }
    Check 'Fallback Get-FileDoProcessDetails returns full fields' ($fbPdet.Count -eq 1 -and $fbPdet[0].pid -eq $PID -and $fbPdet[0].parentPid -gt 0 -and $fbPdet[0].commandLine -and $fbPdet[0].workingSetBytes -gt 0 -and $fbPdet[0].handleCount -gt 0)
    if ($liveSnap.ContainsKey('pdet')) {
        Check 'Parity Get-FileDoProcessDetails' ($fbPdetNorm -ceq $liveSnap['pdet']) "live=$($liveSnap['pdet']) fb=$fbPdetNorm"
    }

    $fbTgz = Join-Path $scratch 'fb.tar.gz'
    $fbTgzRes = New-FileDoTarGz -Source $tarFixture -Destination $fbTgz
    $fbTarExe = Join-Path $env:SystemRoot 'System32\tar.exe'
    $fbTgzEntries = if ([IO.File]::Exists($fbTarExe)) { @(& $fbTarExe -tzf $fbTgz) } else { @() }
    Check 'Fallback New-FileDoTarGz writes valid tar.gz' ($fbTgzRes.bytes -gt 0 -and (@($fbTgzEntries | Where-Object { $_ -like '*run.sh*' }).Count -ge 1)) ($fbTgzEntries -join ',')
    if ([IO.File]::Exists($fbTarExe)) {
        $fbListed = @(Get-FileDoArchiveEntries -Path $fbTgz)
        $fbSh = @($fbListed | Where-Object { $_.name -eq 'run.sh' -and -not $_.isDir })
        Check 'Fallback Get-FileDoArchiveEntries lists tar.gz' ($fbSh.Count -eq 1 -and @($fbListed | Where-Object { $_.isDir }).Count -ge 1) (($fbListed | ForEach-Object { $_.path }) -join ',')
    }

    $fbAddZip = Join-Path $scratch 'add-fb.zip'
    $fbAdd1 = Add-FileDoArchiveEntry -ArchivePath $fbAddZip -FilePath $f1 -NameInArchive 'custom/one.txt' -Create
    $fbAdd2 = Add-FileDoArchiveEntry -ArchivePath $fbAddZip -FilePath $f2 -NameInArchive 'custom/two.txt'
    $fbAddRep = Add-FileDoArchiveEntry -ArchivePath $fbAddZip -FilePath $f2 -NameInArchive 'custom/one.txt' -Replace
    $fbAddEntries = (@(Get-FileDoArchiveEntries -Path $fbAddZip | ForEach-Object { $_.path } | Sort-Object) -join ';')
    Check 'Fallback Add-FileDoArchiveEntry create/add/replace' ($fbAdd1.created -and $fbAdd2.addedFiles -eq 1 -and $fbAddRep.replacedFiles -eq 1 -and $fbAddEntries -ceq 'custom/one.txt;custom/two.txt') $fbAddEntries
    if ($liveSnap.ContainsKey('addZip')) {
        Check 'Parity Add-FileDoArchiveEntry' ($fbAddEntries -ceq $liveSnap['addZip']) "live=$($liveSnap['addZip']) fb=$fbAddEntries"
    }

    # --- Wave-3 fallback + parity checks (FMSWIN-1296) ------------------------
    $fbW3Miss = Join-Path $scratch 'w3-fb-missing.txt'
    Check 'Fallback Test-FileDoPath file Leaf true' (Test-FileDoPath -Path $f1 -PathType Leaf)
    Check 'Fallback Test-FileDoPath file Container false' (-not (Test-FileDoPath -Path $f1 -PathType Container))
    Check 'Fallback Test-FileDoPath dir Container true' (Test-FileDoPath -Path $srcDir -PathType Container)
    Check 'Fallback Test-FileDoPath missing false' (-not (Test-FileDoPath -Path $fbW3Miss))
    Check 'Fallback Test-FileDoPath Env: true' (Test-FileDoPath -Path 'Env:\PATH')

    Check 'Fallback Resolve-FileDoPath existing' ((Resolve-FileDoPath -Path $f1) -ieq [IO.Path]::GetFullPath($f1))
    Check 'Fallback Resolve-FileDoPath -AllowMissing null' ($null -eq (Resolve-FileDoPath -Path $fbW3Miss -AllowMissing))

    $fbW3Batch = Test-FileDoPaths -Path @($f1, $srcDir, $fbW3Miss) -Resolve -UseItemsFrom
    $fbW3BatchNorm = "$($fbW3Batch.allExist)|$($fbW3Batch.existingPaths)|$($fbW3Batch.missingPaths)|$(@($fbW3Batch.paths | ForEach-Object { $_.kind }) -join ',')"
    Check 'Fallback Test-FileDoPaths' ((-not $fbW3Batch.allExist) -and $fbW3Batch.existingPaths -eq 2 -and $fbW3Batch.missingPaths -eq 1) $fbW3BatchNorm
    if ($liveSnap.ContainsKey('w3Batch')) { Check 'Parity Test-FileDoPaths' ($fbW3BatchNorm -ceq $liveSnap['w3Batch']) "live=$($liveSnap['w3Batch']) fb=$fbW3BatchNorm" }

    $fbW3ReadExact = Read-FileDoText -Path $w3CrlfFile
    $fbW3ReadExactNorm = $fbW3ReadExact.Replace("`r", '<CR>').Replace("`n", '<LF>')
    Check 'Fallback Read-FileDoText preserves CRLF' ($fbW3ReadExact -ceq "line1`r`nline2`r`nline3`r`n") $fbW3ReadExactNorm
    if ($liveSnap.ContainsKey('w3ReadExact')) { Check 'Parity Read-FileDoText' ($fbW3ReadExactNorm -ceq $liveSnap['w3ReadExact']) "live=$($liveSnap['w3ReadExact']) fb=$fbW3ReadExactNorm" }
    $fbW3ReadHead = Read-FileDoText -Path $w3CrlfFile -Head 2 -AsObject
    Check 'Fallback Read-FileDoText -Head 2 -AsObject' ($fbW3ReadHead.selectedLines -eq 2 -and $fbW3ReadHead.totalLines -eq 3 -and $fbW3ReadHead.truncated -and $fbW3ReadHead.lineEndings -eq 'crlf')
    $fbW3ReadRange = Read-FileDoText -Path $w3CrlfFile -Lines '2-3' -NormalizeEol
    Check 'Fallback Read-FileDoText -Lines 2-3 -NormalizeEol' ($fbW3ReadRange -ceq "line2`nline3")
    # Whole-file -NormalizeEol skips the line split (FMSWIN-1308): mixed breaks, one blank line kept, the last break dropped
    $w3MixedFile = Join-Path $scratch 'w3-mixed.txt'
    [IO.File]::WriteAllText($w3MixedFile, "a`r`nb`rc`n`r`n", $utf8NoBom)
    Check 'Fallback Read-FileDoText -NormalizeEol whole file' ((Read-FileDoText -Path $w3MixedFile -NormalizeEol) -ceq "a`nb`nc`n")
    $fbW3Mixed = Read-FileDoText -Path $w3MixedFile -AsObject
    Check 'Fallback Read-FileDoText splits mixed line breaks' ($fbW3Mixed.totalLines -eq 4 -and $fbW3Mixed.lineEndings -eq 'mixed' -and ($fbW3Mixed.lines -join '|') -ceq 'a|b|c|') ($fbW3Mixed.lines -join '|')
    $fbW3LinesTail = (@(Read-FileDoLines -Path $w3CrlfFile -Tail 2) -join '|')
    Check 'Fallback Read-FileDoLines -Tail 2' ($fbW3LinesTail -ceq 'line2|line3')
    if ($liveSnap.ContainsKey('w3LinesTail')) { Check 'Parity Read-FileDoLines' ($fbW3LinesTail -ceq $liveSnap['w3LinesTail']) }

    $fbW3BigFile = Join-Path $scratch 'w3-big-over1m.txt'
    if (-not [IO.File]::Exists($fbW3BigFile)) { [IO.File]::WriteAllText($fbW3BigFile, ('a' * 1100000) + "`r`nend", $utf8NoBom) }
    $fbW3EmptyRead = Join-Path $scratch 'w3-empty-read.txt'
    if (-not [IO.File]::Exists($fbW3EmptyRead)) { [IO.File]::WriteAllBytes($fbW3EmptyRead, [byte[]]@()) }
    $fbW3BomRead = Join-Path $scratch 'w3-bom-read.txt'
    if (-not [IO.File]::Exists($fbW3BomRead)) { [IO.File]::WriteAllText($fbW3BomRead, "bom`r`nline2", [System.Text.UTF8Encoding]::new($true)) }
    $fbBatchEmpty = Read-FileDoTexts -Path @()
    $fbBatchOne = Read-FileDoTexts -Path @($w3CrlfFile)
    $fbBatchMulti = Read-FileDoTexts -Path @($w3CrlfFile, $fbW3EmptyRead, $fbW3BomRead, $fbW3BigFile, $fbW3Miss) -MaxBytes '2MB' -AllowMissing
    $fbBatchNorm = Read-FileDoTexts -Path @($w3CrlfFile, $fbW3BomRead) -Encoding 'utf-8' -NormalizeEol
    $fbBatchMissThrew = $false
    try { [void](Read-FileDoTexts -Path @($w3CrlfFile, $fbW3Miss)) } catch { $fbBatchMissThrew = $true }
    $fbBatchMaxThrew = $false
    try { [void](Read-FileDoTexts -Path @($fbW3BigFile) -MaxBytes '1MB') } catch { $fbBatchMaxThrew = $true }
    $fbBatchSnap = "$($fbBatchMulti.Count)|$($fbBatchMulti[$w3CrlfFile].Length)|$($fbBatchMulti[$fbW3EmptyRead].Length)|$($fbBatchMulti[$fbW3BomRead].Length)|$($fbBatchMulti[$fbW3BigFile].Length)|$($fbBatchNorm[$w3CrlfFile].Replace("`n", '<LF>'))|$($fbBatchNorm[$fbW3BomRead].Replace("`r", '<CR>').Replace("`n", '<LF>'))"
    Check 'Fallback Read-FileDoTexts empty/single/multi/>1MiB/BOM/AllowMissing' (
        $fbBatchEmpty.Count -eq 0 -and
        $fbBatchOne.Count -eq 1 -and $fbBatchOne[$w3CrlfFile] -ceq "line1`r`nline2`r`nline3`r`n" -and
        $fbBatchMulti.Count -eq 4 -and (-not $fbBatchMulti.ContainsKey($fbW3Miss)) -and
        $fbBatchMulti[$fbW3EmptyRead] -ceq '' -and
        $fbBatchMulti[$fbW3BomRead] -ceq "bom`r`nline2" -and
        $fbBatchNorm[$w3CrlfFile] -ceq "line1`nline2`nline3" -and
        $fbBatchMissThrew -and $fbBatchMaxThrew
    ) $fbBatchSnap
    if ($liveSnap.ContainsKey('w3ReadBatch')) { Check 'Parity Read-FileDoTexts' ($fbBatchSnap -ceq $liveSnap['w3ReadBatch']) "live=$($liveSnap['w3ReadBatch']) fb=$fbBatchSnap" }

    $fbW3Out = Join-Path $scratch 'w3-write-fb.txt'
    $fbW3W1 = Write-FileDoText -Path $fbW3Out -Text 'first'
    $fbW3Conflict = $false
    try { [void](Write-FileDoText -Path $fbW3Out -Text 'second') } catch { $fbW3Conflict = $true }
    $fbW3Special = "quote `"here`"`n" + (-join [char[]](0x041F, 0x0440, 0x0438, 0x0432, 0x0435, 0x0442)) + "`n"
    $fbW3W2 = Write-FileDoText -Path $fbW3Out -Text $fbW3Special -Replace
    $fbW3Add = Add-FileDoText -Path $fbW3Out -Text 'tail'
    $fbW3Empty = Join-Path $scratch 'w3-empty-fb.txt'
    $fbW3WE = Write-FileDoText -Path $fbW3Empty -Text ''
    $fbW3Bom = Join-Path $scratch 'w3-bom-fb.txt'
    $fbW3WB = Write-FileDoText -Path $fbW3Bom -Text 'bom' -Bom
    $fbW3BomB = [IO.File]::ReadAllBytes($fbW3Bom)
    Check 'Fallback Write-FileDoText/Add-FileDoText/empty/BOM' ($fbW3W1.created -and $fbW3Conflict -and $fbW3W2.replaced -and $fbW3Add.appended -and ([IO.File]::ReadAllText($fbW3Out, $utf8NoBom) -ceq ($fbW3Special + 'tail')) -and $fbW3WE.bytesWritten -eq 0 -and $fbW3WB.bom -and $fbW3BomB[0] -eq 0xEF)

    $fbW3DvOk = Test-FileDoData -Path $w3JsonGood
    $fbW3DvBad = Test-FileDoData -Path $w3JsonBad
    $fbW3DvXml = Test-FileDoData -Path $w3XmlFile
    $fbW3DvNorm = "$($fbW3DvOk.valid)|$($fbW3DvOk.exitCode)|$($fbW3DvBad.valid)|$($fbW3DvBad.exitCode)|$($fbW3DvXml.valid)"
    Check 'Fallback Test-FileDoData' ($fbW3DvOk.valid -and (-not $fbW3DvBad.valid) -and $fbW3DvXml.valid) $fbW3DvNorm
    if ($liveSnap.ContainsKey('w3DataVal')) { Check 'Parity Test-FileDoData' ($fbW3DvNorm -ceq $liveSnap['w3DataVal']) "live=$($liveSnap['w3DataVal']) fb=$fbW3DvNorm" }

    $fbW3Get = Get-FileDoData -Path $w3JsonGood -DataPath 'items[1].n'
    $fbW3GetMiss = Get-FileDoData -Path $w3JsonGood -DataPath 'no.such' -AllowMissing
    $fbW3GetNorm = "$($fbW3Get.found)|$($fbW3Get.value)|$($fbW3GetMiss.found)"
    Check 'Fallback Get-FileDoData get nested and -AllowMissing' ($fbW3Get.found -and [int]$fbW3Get.value -eq 20 -and (-not $fbW3GetMiss.found)) $fbW3GetNorm
    if ($liveSnap.ContainsKey('w3DataGet')) { Check 'Parity Get-FileDoData get' ($fbW3GetNorm -ceq $liveSnap['w3DataGet']) }

    $fbW3Jsonl = Join-Path $scratch 'w3-fb.jsonl'
    [IO.File]::WriteAllText($fbW3Jsonl, $w3JsonlSeed, $utf8NoBom)
    $fbW3A1 = Add-FileDoDataRecord -Path $fbW3Jsonl -Record (@{ id = 'r3'; v = 3 } | ConvertTo-Json -Compress)
    $fbW3A2 = Add-FileDoDataRecord -Path $fbW3Jsonl -Record @{ id = 'r4'; v = 4 }
    $fbW3Qry = Get-FileDoData -Path $fbW3Jsonl -Query -Where @('v >= 2') -Columns @('id', 'v') -Sort 'v:desc' -Limit 2
    $fbW3QryCnt = Get-FileDoData -Path $fbW3Jsonl -Query -Where @('v >= 2') -Count
    $fbW3QryNorm = "$($fbW3Qry.totalMatched)|$($fbW3Qry.returned)|$($fbW3QryCnt.count)|$(@($fbW3Qry.rows | ForEach-Object { "$($_.id):$($_.v)" }) -join ',')"
    Check 'Fallback Add-FileDoDataRecord + Get-FileDoData query' ($fbW3A1.appended -eq 1 -and $fbW3A2.appended -eq 1 -and $fbW3Qry.totalMatched -eq 3 -and $fbW3Qry.returned -eq 2 -and $fbW3QryCnt.count -eq 3) $fbW3QryNorm
    if ($liveSnap.ContainsKey('w3DataQry')) { Check 'Parity Get-FileDoData query' ($fbW3QryNorm -ceq $liveSnap['w3DataQry']) "live=$($liveSnap['w3DataQry']) fb=$fbW3QryNorm" }

    $fbW3Patch = Join-Path $scratch 'w3-patch-fb.json'
    [IO.File]::WriteAllText($fbW3Patch, ((@{ a = 1; b = 2 } | ConvertTo-Json -Compress) + "`n"), $utf8NoBom)
    $fbW3Dry = Set-FileDoDataPatch -Path $fbW3Patch -Set @('a=99') -DryRun
    $fbW3Pat = Set-FileDoDataPatch -Path $fbW3Patch -Set @('a=9') -Delete @('b') -NoUndo
    $fbW3After = [IO.File]::ReadAllText($fbW3Patch, $utf8NoBom) | ConvertFrom-Json
    $fbW3PatchNorm = "$($fbW3Pat.changed)|$([int]$fbW3After.a)|$($null -ne $fbW3After.PSObject.Properties['b'])"
    Check 'Fallback Set-FileDoDataPatch dry-run/set/delete' ($fbW3Dry.dryRun -and $fbW3Pat.changed -and [int]$fbW3After.a -eq 9 -and $null -eq $fbW3After.PSObject.Properties['b']) $fbW3PatchNorm
    if ($liveSnap.ContainsKey('w3Patch')) { Check 'Parity Set-FileDoDataPatch' ($fbW3PatchNorm -ceq $liveSnap['w3Patch']) }

    $fbW3Junc = Join-Path $scratch 'w3-junc-fb'
    [void]$w3CreatedJunctions.Add($fbW3Junc)
    $fbW3LkDry = New-FileDoLink -Path $fbW3Junc -Target $w3JuncTarget -Junction -DryRun
    $fbW3Lk = New-FileDoLink -Path $fbW3Junc -Target $w3JuncTarget -Junction -NoUndo
    Check 'Fallback New-FileDoLink dry-run and junction' ($fbW3LkDry.dryRun -and $fbW3Lk.kind -eq 'junction' -and [IO.Directory]::Exists($fbW3Junc))
    try { [IO.Directory]::Delete($fbW3Junc, $false) } catch { }

    $fbW3Lock = Join-Path $scratch 'w3-fb.lock'
    $fbSt0 = Get-FileDoLockStatus -Path $fbW3Lock
    $fbAcq = Enter-FileDoLock -Path $fbW3Lock -Reason 'fb' -OwnerPid $PID
    $fbSt1 = Get-FileDoLockStatus -Path $fbW3Lock
    $fbAcq2 = Enter-FileDoLock -Path $fbW3Lock -Reason 'contend' -Wait '50ms' -OwnerPid $PID
    $fbRelBad = Exit-FileDoLock -Path $fbW3Lock -Token 'wrong-token'
    $fbRelOk = Exit-FileDoLock -Path $fbW3Lock -Token $fbAcq.token
    $fbSt2 = Get-FileDoLockStatus -Path $fbW3Lock
    Check 'Fallback FileDoLock lifecycle' ((-not $fbSt0.held) -and $fbAcq.acquired -and $fbSt1.held -and (-not $fbAcq2.acquired) -and $fbAcq2.exitCode -eq 2 -and (-not $fbRelBad.released) -and $fbRelBad.exitCode -eq 2 -and $fbRelOk.released -and (-not $fbSt2.held))

    $fbW3Ub = Join-Path $scratch 'w3-ub-fb.txt'
    [IO.File]::WriteAllText($fbW3Ub, 'downloaded', $utf8NoBom)
    Set-Content -LiteralPath "$fbW3Ub`:Zone.Identifier" -Value "[ZoneTransfer]`r`nZoneId=3" -Encoding Ascii
    $fbW3Ub1 = Unblock-FileDoItem -Path @($fbW3Ub) -NoUndo
    $fbW3Ub2 = Unblock-FileDoItem -Path @($fbW3Ub) -NoUndo
    Check 'Fallback Unblock-FileDoItem' ($fbW3Ub1.changedItems -eq 1 -and $fbW3Ub2.changedItems -eq 0 -and $fbW3Ub2.unchangedItems -eq 1)

    $fbW3Prune = Join-Path $scratch 'w3-prune-fb'
    [void][IO.Directory]::CreateDirectory($fbW3Prune)
    foreach ($k in 1..3) {
        $pf = Join-Path $fbW3Prune "p$k.txt"
        [IO.File]::WriteAllText($pf, "x$k", $utf8NoBom)
        [IO.File]::SetLastWriteTimeUtc($pf, [DateTime]::UtcNow.AddDays(-10 + $k))
    }
    $fbW3PrPrev = Invoke-FileDoPrune -Path $fbW3Prune -KeepNewest 1
    $fbW3PrApp = Invoke-FileDoPrune -Path $fbW3Prune -KeepNewest 1 -Apply -Permanent
    $fbW3PrNorm = "$($fbW3PrPrev.candidateCount)|$($fbW3PrApp.removedCount)|$($fbW3PrApp.keptCount)"
    Check 'Fallback Invoke-FileDoPrune preview and apply' ($fbW3PrPrev.dryRun -and $fbW3PrPrev.candidateCount -eq 2 -and $fbW3PrApp.removedCount -eq 2 -and @(Get-ChildItem -LiteralPath $fbW3Prune).Count -eq 1) $fbW3PrNorm
    if ($liveSnap.ContainsKey('w3Prune')) { Check 'Parity Invoke-FileDoPrune' ($fbW3PrNorm -ceq $liveSnap['w3Prune']) }

    $fbW3DnsOk = Resolve-FileDoDns -HostName 'localhost' -Type a -Timeout '2s'
    $fbW3DnsBad = Resolve-FileDoDns -HostName 'nonexistent.invalid' -Type a -Timeout '2s'
    $fbW3DnsNorm = "$($fbW3DnsOk.resolved)|$($fbW3DnsOk.a -join ',')|$($fbW3DnsBad.resolved)|$($fbW3DnsBad.exitCode)"
    Check 'Fallback Resolve-FileDoDns' ($fbW3DnsOk.resolved -and ($fbW3DnsOk.a -contains '127.0.0.1') -and (-not $fbW3DnsBad.resolved) -and $fbW3DnsBad.exitCode -eq 15) $fbW3DnsNorm
    if ($liveSnap.ContainsKey('w3Dns')) { Check 'Parity Resolve-FileDoDns' ($fbW3DnsNorm -ceq $liveSnap['w3Dns']) "live=$($liveSnap['w3Dns']) fb=$fbW3DnsNorm" }

    $fbW3RunLog = Join-Path $scratch 'w3-run-fb.log'
    $fbW3RunOk = Invoke-FileDoCommand -Program 'cmd.exe' -ArgumentList @('/c', 'echo', 'w3-fb-ok') -Timeout '5s' -LogPath $fbW3RunLog -Tail 5
    $fbW3RunFail = Invoke-FileDoCommand -Program 'cmd.exe' -ArgumentList @('/c', 'exit', '/b', '3') -Timeout '5s'
    $fbW3RunDet = Invoke-FileDoCommand -Program 'cmd.exe' -ArgumentList @('/c', 'echo', 'w3-fb-det') -Detach -LogPath (Join-Path $scratch 'w3-run-fb-det.log')
    Check 'Fallback Invoke-FileDoCommand ok/fail/detach' ($fbW3RunOk.ok -and $fbW3RunOk.exitCode -eq 0 -and ($fbW3RunOk.tail -join '') -like '*w3-fb-ok*' -and (-not $fbW3RunFail.ok) -and $fbW3RunFail.exitCode -eq 3 -and $fbW3RunDet.ok -and $fbW3RunDet.status -eq 'running' -and $fbW3RunDet.id -gt 0 -and $fbW3RunDet.mode -eq 'fallback')
    $fbW3RunLong = Invoke-FileDoCommand -Program 'cmd.exe' -ArgumentList @('/c', 'ping -n 10 127.0.0.1 >nul') -Detach
    $fbW3RunSt1 = Get-FileDoRunStatus -Run $fbW3RunLong
    $fbW3RunStop = Stop-FileDoRun -Run $fbW3RunLong -Wait '5s'
    $fbW3RunSt2 = Get-FileDoRunStatus -Run $fbW3RunLong
    Check 'Fallback Get-FileDoRunStatus and Stop-FileDoRun' ($fbW3RunLong.mode -eq 'fallback' -and $fbW3RunSt1.running -and $fbW3RunStop.ok -and (-not $fbW3RunSt2.running)) ("st1=$($fbW3RunSt1.status) stop=$($fbW3RunStop.status) st2=$($fbW3RunSt2.status)")

    # --- 3. Telemetry validation (FILEDO_CLI_STATS_LOG) -----------------------
    Check 'FILEDO_CLI_STATS_LOG file written' ([IO.File]::Exists($statsLogPath))
    $statsRows = @(Get-Content -LiteralPath $statsLogPath -Encoding UTF8 | Where-Object { $_.Trim() } | ForEach-Object { $_ | ConvertFrom-Json })
    $requiredCols = @('timestampUtc', 'operation', 'caller', 'mode', 'fallbackReason', 'elapsedMs', 'exitCode', 'ok', 'itemCount', 'target')
    $schemaOk = ($statsRows.Count -gt 0)
    foreach ($row in $statsRows) {
        foreach ($col in $requiredCols) {
            if (-not $row.PSObject.Properties[$col]) { $schemaOk = $false; break }
        }
        if (-not $schemaOk) { break }
    }
    Check 'FILEDO_CLI_STATS_LOG rows contain all required schema fields' $schemaOk "rows=$($statsRows.Count)"
    $fbStatRows = @($statsRows | Where-Object { $_.mode -eq 'fallback' -and $_.fallbackReason -eq 'disabled' })
    Check 'FILEDO_CLI_STATS_LOG records fallback disabled rows' ($fbStatRows.Count -gt 0) "fallback=$($fbStatRows.Count)"
    if ($liveTested) {
        $liveStatRows = @($statsRows | Where-Object { $_.mode -eq 'filedo' })
        Check 'FILEDO_CLI_STATS_LOG records live filedo rows' ($liveStatRows.Count -gt 0) "filedo=$($liveStatRows.Count)"
    }
    $callerRows = @($statsRows | Where-Object { [string]$_.caller -match 'Test-FileDoCli\.ps1' })
    Check 'FILEDO_CLI_STATS_LOG records caller outside FileDoCli.ps1' ($callerRows.Count -gt 0) "callers=$($callerRows.Count)"
    $wave2Ops = @('process stop', 'wait-for', 'wait-port', 'probe-port', 'query ports', 'fetch get', 'fetch check', 'query registry', 'query processes-details', 'archive-targz', 'archive-add')
    $seenOps = @($statsRows | ForEach-Object { [string]$_.operation } | Sort-Object -Unique)
    $missingOps = @($wave2Ops | Where-Object { $seenOps -notcontains $_ })
    Check 'FILEDO_CLI_STATS_LOG records all Wave-2 operations' ($missingOps.Count -eq 0) "missing=$($missingOps -join ',')"
    $wave3Ops = @('exists', 'exists-resolve', 'exists-batch', 'read-text', 'read-text-lines', 'read-text-batch', 'write-text', 'write-text-append', 'data validate', 'data get', 'data query', 'data append', 'data patch', 'link', 'lock acquire', 'lock status', 'lock release', 'unblock', 'prune', 'query dns', 'run', 'run status', 'run cancel')
    $missingW3Ops = @($wave3Ops | Where-Object { $seenOps -notcontains $_ })
    Check 'FILEDO_CLI_STATS_LOG records all Wave-3 operations' ($missingW3Ops.Count -eq 0) "missing=$($missingW3Ops -join ',')"
} finally {
    if ($null -ne $httpListener) { try { $httpListener.Stop() } catch { } }
    if ($null -ne $httpJob) { try { $httpJob.Dispose() } catch { } }
    Remove-Item -Path "Registry::$regTestKey" -Recurse -Force -ErrorAction SilentlyContinue
    if ($null -ne $savedDisable) { $env:FILEDO_CLI_DISABLE = $savedDisable } else { Remove-Item Env:FILEDO_CLI_DISABLE -ErrorAction SilentlyContinue }
    if ($null -ne $savedStatsLog) { $env:FILEDO_CLI_STATS_LOG = $savedStatsLog } else { Remove-Item Env:FILEDO_CLI_STATS_LOG -ErrorAction SilentlyContinue }
    Reset-FileDoCliCache
    if ($null -ne (Get-Variable -Name 'w3CreatedJunctions' -ErrorAction SilentlyContinue) -and $null -ne $w3CreatedJunctions) {
        foreach ($jp in $w3CreatedJunctions) {
            if ([IO.Directory]::Exists($jp)) { try { [IO.Directory]::Delete($jp, $false) } catch { } }
        }
    }
    Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
}

$ran = $script:pass + $script:fail
$modeNote = if ($liveTested) { 'live + fallback' } else { 'fallback only; live skipped: filedo.exe absent' }
if ($script:fail -eq 0) {
    Exit-Verdict 'Test-FileDoCli' 0 "run=$ran failed=0 ($modeNote)"
}
Exit-Verdict 'Test-FileDoCli' 1 "run=$ran failed=$($script:fail) ($modeNote)"
