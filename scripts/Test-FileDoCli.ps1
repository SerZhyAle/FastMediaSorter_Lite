<#
.SYNOPSIS
    Fast (<= 5 s) self-test for scripts/lib/FileDoCli.ps1 (FMSWIN-0865 / FMSWIN-0891).

.DESCRIPTION
    Verifies capability and option probing, single-file and batch folder SHA-256 hashing,
    file/folder copy (replace + permanent), move (--no-undo), permanent delete, zip creation
    (plain and `-IncludeRoot` via `filedo backup`), archive listing and single-entry extraction,
    directory listing (`Get-FileDoDirectories`), folder comparison, process listing/descendants/
    detection, system info (`processorName`), PID/path wait, text-info, replace-text, friction
    detection, and native PowerShell/.NET fallbacks under `FILEDO_CLI_DISABLE=1`.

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
Remove-Item Env:FILEDO_CLI_DISABLE -ErrorAction SilentlyContinue
Reset-FileDoCliCache
$liveTested = $false

try {
    [void][IO.Directory]::CreateDirectory($scratch)
    $srcDir = Join-Path $scratch 'src'
    $subDir = Join-Path $srcDir 'nested'
    [void][IO.Directory]::CreateDirectory($subDir)

    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    $f1 = Join-Path $srcDir 'alpha.txt'
    $f2 = Join-Path $subDir 'beta.txt'
    [IO.File]::WriteAllText($f1, "alpha-content`n", $utf8NoBom)
    [IO.File]::WriteAllText($f2, "beta-content`n", $utf8NoBom)
    $native1 = (Get-FileHash -LiteralPath $f1 -Algorithm SHA256).Hash
    $native2 = (Get-FileHash -LiteralPath $f2 -Algorithm SHA256).Hash.ToLowerInvariant()

    # --- 1. Live FileDO suite (when filedo.exe is installed) --------------------
    $cli = Resolve-FileDoCli
    if ($null -ne $cli) {
        $liveTested = $true
        Check 'Resolve-FileDoCli finds filedo.exe' (Test-Path -LiteralPath $cli.Exe -PathType Leaf) $cli.Exe
        foreach ($op in @('hash', 'copy', 'move', 'delete', 'backup', 'archive list', 'archive extract', 'list', 'compare', 'query processes', 'query system', 'wait', 'text-info', 'replace-text')) {
            Check "Capability '$op' discovered" (Test-FileDoCliOperation $op)
        }
        Check 'Option backup --include-root discovered (FILEDO-0339)' (Test-FileDoCliOption 'backup' '--include-root')
        Check 'Option list --type discovered (FILEDO-0351)' (Test-FileDoCliOption 'list' '--type')
        Check 'Option move --no-undo discovered (FILEDO-0347)' (Test-FileDoCliOption 'move' '--no-undo')
        Check 'Option query processes nohist matches manifest (FILEDO-0338)' ((Test-FileDoCliOption 'query processes' 'nohist') -eq $cli.NoHistOps.Contains('query processes'))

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
        Check 'Compare-FileDoFolders equal trees' ($cmpEq.Equal -and $cmpEq.ExitCode -eq 0 -and $cmpEq.SameFiles -eq 2) "eq=$($cmpEq.Equal) code=$($cmpEq.ExitCode)"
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
    } else {
        Write-Host '  INFO  filedo.exe not found on this host - running native fallback checks only' -ForegroundColor Yellow
        [IO.File]::WriteAllText($f1, "alpha-v2`n", $utf8NoBom)
        $v2Hash = (Get-FileHash -LiteralPath $f1 -Algorithm SHA256).Hash.ToLowerInvariant()
    }

    # --- 2. Native PowerShell/.NET fallback suite (FILEDO_CLI_DISABLE=1) --------
    $env:FILEDO_CLI_DISABLE = '1'
    Reset-FileDoCliCache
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
    Check 'Fallback Compare-FileDoFolders equal' ($fbCmp.Equal -and $fbCmp.SameFiles -eq 2)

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
} finally {
    if ($null -ne $savedDisable) { $env:FILEDO_CLI_DISABLE = $savedDisable } else { Remove-Item Env:FILEDO_CLI_DISABLE -ErrorAction SilentlyContinue }
    Reset-FileDoCliCache
    Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
}

$ran = $script:pass + $script:fail
$modeNote = if ($liveTested) { 'live + fallback' } else { 'fallback only; live skipped: filedo.exe absent' }
if ($script:fail -eq 0) {
    Exit-Verdict 'Test-FileDoCli' 0 "run=$ran failed=0 ($modeNote)"
}
Exit-Verdict 'Test-FileDoCli' 1 "run=$ran failed=$($script:fail) ($modeNote)"
