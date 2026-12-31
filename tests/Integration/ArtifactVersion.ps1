<#
.SYNOPSIS
    Fixture self-test of scripts/Test-ArtifactVersion.ps1 (specification 183 section 1): the check passes a
    right version and fails, for the right reason, each way an artifact can carry the wrong one.

.DESCRIPTION
    Builds throw-away executables under %TEMP% with the .NET Framework C# compiler (so each carries a real
    version resource of the stamp it is given), and throw-away MSIX-shaped ZIP files, then runs the check
    against them as a child process and expects an exit code and a message per case. The case this exists
    for is a stamp whose HHmm is below 1000: the resource keeps 26.7.30.0108 as 26.7.30.108, and a textual
    compare of the file-version string is what regressed on 2026-10-03. The -Run cases use throw-away
    programs that print one fixed answer. Nothing in the repository is read or written. About twenty child
    processes; run it after a change to the check, not at every closure.

    Ends in the shared one-line verdict (CHECK-VERDICT).
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $RepoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $RepoRoot 'scripts\lib\FileDoCli.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'ArtifactVersion' 2 'the self-test could not run' }
Write-Subject 'ArtifactVersion' 'scripts/Test-ArtifactVersion.ps1 against throw-away executables and MSIX-shaped archives'

$Check = Join-Path $RepoRoot 'scripts\Test-ArtifactVersion.ps1'
$selfRes = if (Test-FileDoCliOption -Name 'query processes' -Option '--pid') { Invoke-FileDoJson -Operation 'query processes' -Arguments @('query', 'processes', '--pid', [string]$PID) -AllowExitCodes @(0) } else { $null }
$pwsh = if ($selfRes -and $selfRes.Ok -and $selfRes.Json.data -and $selfRes.Json.data.PSObject.Properties['processes'] -and @($selfRes.Json.data.processes).Count -gt 0 -and @($selfRes.Json.data.processes)[0].path) { [string](@($selfRes.Json.data.processes)[0].path) } else { (Get-Process -Id $PID).Path }
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-FileDoPath -Path $csc -PathType Leaf)) { Exit-Verdict 'ArtifactVersion' 2 'the .NET Framework C# compiler (csc.exe) was not found' }
$work = Join-Path ([IO.Path]::GetTempPath()) ("fms-artifact-version-" + [guid]::NewGuid().ToString('N'))
[void](New-FileDoDirectory -Path $work)

# An exe whose version resource holds exactly these four numbers ($null = no version attribute at all).
function New-Exe([string]$name, [string]$version) {
    $src = Join-Path $work "$name.cs"
    $attr = if ($version) { "[assembly: System.Reflection.AssemblyFileVersion(`"$version`")]`n[assembly: System.Reflection.AssemblyVersion(`"$version`")]`n" } else { '' }
    [void](Write-FileDoText -Path $src -Text "${attr}class P { static void Main() { } }`n" -Replace)
    $exe = Join-Path $work "$name.exe"
    $out = & $csc /nologo /target:exe "/out:$exe" $src 2>&1
    if ($LASTEXITCODE -ne 0) { throw "csc failed for ${name}: $out" }
    $exe
}

function New-Dll([string]$dir, [string]$fileName, [string]$version) {
    [void](New-FileDoDirectory -Path $dir)
    $src = Join-Path $dir "$fileName.cs"
    $attr = if ($version) { "[assembly: System.Reflection.AssemblyFileVersion(`"$version`")]`n[assembly: System.Reflection.AssemblyVersion(`"$version`")]`n" } else { '' }
    [void](Write-FileDoText -Path $src -Text "${attr}public class P { }`n" -Replace)
    $dll = Join-Path $dir $fileName
    $out = & $csc /nologo /target:library "/out:$dll" $src 2>&1
    if ($LASTEXITCODE -ne 0) { throw "csc failed for ${fileName}: $out" }
    Remove-FileDoItem -Path $src -Permanent
    $dll
}

# An MSIX-shaped archive: AppxManifest.xml with this Identity Version (or none), nothing else.
function New-Msix([string]$name, [string]$identityVersion, [bool]$withManifest = $true) {
    $path = Join-Path $work "$name.msix"
    $entryName = if ($withManifest) { 'AppxManifest.xml' } else { 'readme.txt' }
    $content = if ($withManifest) {
        "<?xml version=`"1.0`" encoding=`"utf-8`"?><Package xmlns=`"http://schemas.microsoft.com/appx/manifest/foundation/windows10`"><Identity Name=`"X.Y`" Publisher=`"CN=Z`" Version=`"$identityVersion`" ProcessorArchitecture=`"x64`" /></Package>"
    } else { 'no manifest' }
    $stage = Join-Path $work "$name-entry"
    New-FileDoDirectory -Path $stage | Out-Null
    [void](Write-FileDoText -Path (Join-Path $stage $entryName) -Text $content -Replace)
    $null = Add-FileDoArchiveEntry -ArchivePath $path -FilePath (Join-Path $stage $entryName) -NameInArchive $entryName -Create
    $path
}

# A program that prints this one line on stdout and exits with this code, whatever it is asked.
function New-Reporter([string]$name, [string]$line, [int]$exitCode = 0) {
    $src = Join-Path $work "$name.cs"
    $literal = $line.Replace('"', '""')
    [void](Write-FileDoText -Path $src -Text "class P { static int Main() { System.Console.WriteLine(@`"$literal`"); return $exitCode; } }`n" -Replace)
    $exe = Join-Path $work "$name.exe"
    $out = & $csc /nologo /target:exe "/out:$exe" $src 2>&1
    if ($LASTEXITCODE -ne 0) { throw "csc failed for ${name}: $out" }
    $exe
}

$failures = [Collections.Generic.List[string]]::new()
$cases = 0
function Expect([string]$name, [int]$code, [string]$message, [string[]]$arguments) {
    $script:cases++
    $out = @(& $pwsh -NoProfile -File $Check @arguments 2>&1 | ForEach-Object { "$_" })
    $got = $LASTEXITCODE
    $text = $out -join "`n"
    $ok = ($got -eq $code) -and (-not $message -or $text.Contains($message))
    if ($ok) { Write-Host "  ok    $name" -ForegroundColor Green }
    else { Write-Host "  WRONG $name (wanted exit $code '$message', got exit $got)" -ForegroundColor Red; $text -split "`n" | ForEach-Object { Write-Host "        $_" }; $failures.Add($name) }
}

try {
    $early  = New-Exe 'early'  '26.7.30.108'       # stamped 26.7.30.0108
    $late   = New-Exe 'late'   '26.7.30.1080'      # stamped 26.7.30.1080
    $stale  = New-Exe 'stale'  '26.7.29.2359'      # the previous build, left behind
    $bare   = New-Exe 'bare'   $null               # a publish that was passed no version
    $nov    = New-Exe 'oct'    '26.10.2.59'        # October: the remap is 26.1002.59.0

    Expect 'a stamp with HHmm below 1000 passes (0108 is 108)' 0 'Test-ArtifactVersion: PASS' @('-Expect', '26.7.30.0108', '-Path', $early)
    Expect 'the same exe fails against the stamp 1080' 1 'carries 26.7.30.108, not 26.7.30.1080' @('-Expect', '26.7.30.1080', '-Path', $early)
    Expect 'a stale exe fails and is named' 1 'stale.exe carries 26.7.29.2359' @('-Expect', '26.7.30.1080', '-Path', $stale)
    Expect 'an exe with no version fails' 1 'carries no version resource' @('-Expect', '26.7.30.0108', '-Path', $bare)
    Expect 'a comma-joined list (as the release preflight passes it) is split' 0 'Test-ArtifactVersion: PASS (2 file(s)' @('-Expect', '26.7.30.0108', '-Path', "$early,$early")
    Expect 'one stale file in a comma-joined list fails the whole' 1 'Test-ArtifactVersion: FAIL (1 of 2' @('-Expect', '26.7.30.1080', '-Path', "$late,$stale")
    # build.ps1 calls the check in-process with an array; `-File` cannot bind one, so this case uses -Command.
    $arrayOut = @(& $pwsh -NoProfile -Command "& '$Check' -Expect 26.7.30.1080 -Path @('$late','$late'); exit `$LASTEXITCODE" 2>&1 | ForEach-Object { "$_" })
    $cases++
    if ($LASTEXITCODE -eq 0 -and ($arrayOut -join "`n").Contains('Test-ArtifactVersion: PASS (2 file(s)')) { Write-Host '  ok    two paths as an array (as build.ps1 passes them) pass' -ForegroundColor Green }
    else { Write-Host "  WRONG two paths as an array (exit $LASTEXITCODE)" -ForegroundColor Red; $arrayOut | ForEach-Object { Write-Host "        $_" }; $failures.Add('an array of paths') }
    Expect 'a missing file is could-not-verify, never a pass' 2 'COULD NOT VERIFY (1 of 1 file(s) not found)' @('-Expect', '26.7.30.0108', '-Path', (Join-Path $work 'nope.exe'))
    Expect 'a stamp that is not YY.M.D.HHmm is could-not-verify' 2 'is not a YY.M.D.HHmm stamp' @('-Expect', '26.7.30.108', '-Path', $early)
    Expect 'no file named is could-not-verify' 2 'no file named in -Path' @('-Expect', '26.7.30.0108')

    $msixOk    = New-Msix 'ok'    '26.730.108.0'
    $msixOct   = New-Msix 'oct'   '26.1002.59.0'
    $msixOld   = New-Msix 'old'   '26.729.2359.0'
    $msixEmpty = New-Msix 'empty' '' $false
    Expect 'an MSIX at the remap of the stamp passes' 0 'carries 26.730.108.0' @('-Expect', '26.7.30.0108', '-Msix', '-Path', $msixOk)
    Expect 'the remap carries M*100+D for a two-digit month' 0 'carries 26.1002.59.0' @('-Expect', '26.10.2.0059', '-Msix', '-Path', $msixOct)
    Expect 'an MSIX of the previous build fails' 1 'carries 26.729.2359.0, not 26.730.108.0' @('-Expect', '26.7.30.0108', '-Msix', '-Path', $msixOld)
    Expect 'an archive with no manifest fails' 1 'no readable AppxManifest.xml' @('-Expect', '26.7.30.0108', '-Msix', '-Path', $msixEmpty)

    # -Run: the smoke run the tag workflow makes on what it rebuilt (BUILD-EVIDENCE rule 8).
    $answersOk    = New-Reporter 'answers'  '{"status":"done","data":{"version":"26.7.30.108"}}'
    $answersOld   = New-Reporter 'answold'  '{"status":"done","data":{"version":"26.7.29.2359"}}'
    $answersFail  = New-Reporter 'answfail' '{"status":"done","data":{"version":"26.7.30.108"}}' 3
    $answersText  = New-Reporter 'answtext' 'hello'
    $answersEmpty = New-Reporter 'answnone' '{"status":"done","data":{}}'
    Expect '-Run passes a program that reports the stamp' 0 'answers.exe reports 26.7.30.108' @('-Expect', '26.7.30.0108', '-Run', '-Path', $answersOk)
    Expect '-Run fails a program that reports another version' 1 'reports 26.7.29.2359, not 26.7.30.108' @('-Expect', '26.7.30.0108', '-Run', '-Path', $answersOld)
    Expect '-Run fails a program that exits non-zero' 1 'answfail.exe exited 3' @('-Expect', '26.7.30.0108', '-Run', '-Path', $answersFail)
    Expect '-Run fails a program that prints no JSON' 1 'printed no JSON answer' @('-Expect', '26.7.30.0108', '-Run', '-Path', $answersText)
    Expect '-Run fails an answer without a version' 1 'without status done and a four-part data.version' @('-Expect', '26.7.30.0108', '-Run', '-Path', $answersEmpty)
    Expect '-Run with -Msix is could-not-verify' 2 'cannot judge an MSIX package' @('-Expect', '26.7.30.0108', '-Run', '-Msix', '-Path', $msixOk)

    # Shared-runtime paired DLL version cross-check
    $pairOkDir = Join-Path $work 'pair-ok'
    [void](New-FileDoDirectory -Path $pairOkDir)
    $pairOkExe = Join-Path $pairOkDir 'FastMediaSorter_LITE.exe'
    Copy-FileDoItem -Source $early -Destination $pairOkExe -Replace -Permanent
    [void](New-Dll (Join-Path $pairOkDir 'app') 'FastMediaSorter_LITE.dll' '26.7.30.108')
    Expect 'shared launcher with matching app DLL passes' 0 'Test-ArtifactVersion: PASS' @('-Expect', '26.7.30.0108', '-Path', $pairOkExe)

    $pairBadDir = Join-Path $work 'pair-bad'
    [void](New-FileDoDirectory -Path $pairBadDir)
    $pairBadExe = Join-Path $pairBadDir 'FastMediaSorter_LITE.exe'
    Copy-FileDoItem -Source $late -Destination $pairBadExe -Replace -Permanent
    [void](New-Dll (Join-Path $pairBadDir 'app') 'FastMediaSorter_LITE.dll' '26.7.29.2359')
    Expect 'shared launcher with stale app DLL fails' 1 'paired app\FastMediaSorter_LITE.dll carries 26.7.29.2359, not 26.7.30.1080' @('-Expect', '26.7.30.1080', '-Path', $pairBadExe)
} finally {
    Remove-FileDoItem -Path $work -Permanent -IgnoreErrors
}

if ($failures.Count -gt 0) {
    Exit-Verdict 'ArtifactVersion' 1 "$($failures.Count) case(s) wrong: $($failures -join '; ')"
}
Exit-Verdict 'ArtifactVersion' 0 "the check passes a right version and fails each wrong one for its own reason; run=$cases skipped=0"
