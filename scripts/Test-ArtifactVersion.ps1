<#
.SYNOPSIS
    Proves that built artifacts carry the version they are judged at (contract BUILD-EVIDENCE rule 2).

.DESCRIPTION
    Reads the version resource of every file named in -Path - the viewers, the Share Manager, the exchange
    server, the Inno setup.exe files - and compares its four numeric parts with -Expect. With -Msix it reads
    the Identity Version out of each MSIX package instead and compares it with the Store remap of -Expect
    (WINDOWS-STORE rule 3, PACKAGE-VERSIONING W2).

    Only the artifact can answer this. A stale exe agrees with every check that reads the version out of
    the source, because the source is exactly what it was built from; the failures this exists for are an
    exe left over from an earlier build (the previous stamp) and a publish that was passed no version at
    all (1.0.0.0, the SDK default).

    The comparison is numeric, never textual: the resource keeps the stamp 26.7.30.0108 as the parts
    26.7.30.108, and the string field is whatever the compiler copied. A stamp whose HHmm is below 1000
    is exactly the case a textual compare gets wrong.

    Runs where the artifacts are produced (build.ps1, on the exes it just built) and in the release
    preflight (scripts\Release.ps1, on the staged package and both setup.exe files) - see
    scripts\check-placement.jsonl. publishing\msix\build-msix.ps1 runs the -Msix mode on the package it packed.
    The tag workflow (.github\workflows\release.yml) runs both the resource read-back and -Run on what it
    rebuilt, before it publishes anything (BUILD-EVIDENCE rule 8).

.PARAMETER Expect
    The stamp the build was given, YY.M.D.HHmm (the tag without its "v"). Also in -Msix mode: the remap
    YY.(M*100+D).HHmm.0 is derived here, so the check does not trust the builder's own arithmetic.

.PARAMETER Path
    The files to judge. `pwsh -File` binds "a,b" as one string, so commas separate files here too.

.PARAMETER Msix
    Judge each -Path as an MSIX package: its AppxManifest.xml Identity Version must equal the remap of -Expect.
    Identity, signature, notices and the container declarations are scripts\Test-WindowsStoreConformance.ps1's.

.PARAMETER Run
    The smoke run of a rebuilt artifact: start each -Path as `<exe> version --json` and judge the version the
    program itself reports (data.version) against -Expect. Name only programs that answer `version` without
    opening a window - the .NET 10 viewer and the Share Manager; never the x86 viewer or a setup.exe.

.NOTES
    Exit codes (CHECK-VERDICT):
      0 - every file carries (-Run: reports) -Expect;
      1 - a file carries another version, or no version resource at all (or no readable Identity Version);
          -Run: a program did not start, did not answer within 120 s, exited non-zero or reported another
          version;
      2 - could not verify: -Expect is not a YY.M.D.HHmm stamp, no file was named, a named file does not
          exist, or -Run was combined with -Msix.
    The last line is the verdict, `Test-ArtifactVersion: <WORD> (..)`.

.EXAMPLE
    .\scripts\Test-ArtifactVersion.ps1 -Expect 26.9.25.1700 -Path bin\Release\FastMediaSorter_LITE.exe,bin\Release\FastMediaSorter_x86.exe

.EXAMPLE
    .\scripts\Test-ArtifactVersion.ps1 -Expect 26.9.20.1206 -Msix -Path publishing\msix\dist\FastMediaSorter_LITE-26.920.1206.0-x64.msix

.EXAMPLE
    .\scripts\Test-ArtifactVersion.ps1 -Expect 26.9.25.1700 -Run -Path bin\Release\FastMediaSorter_LITE.exe,bin\Release\FastMediaSorterCompanion.exe
#>
[CmdletBinding()]
param(
    [string]$Expect = '',
    [string[]]$Path = @(),
    [switch]$Msix,
    [switch]$Run
)

$ErrorActionPreference = 'Stop'
$RunTimeoutSeconds = 120
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'Test-ArtifactVersion' 2 'the check itself failed'
}

# The stamp YY.M.D.HHmm as four integers: 0108 -> 108, which is what the version resource keeps.
function ConvertTo-StampParts([string]$Stamp) {
    @($Stamp.Split('.') | ForEach-Object { [int]$_ })
}

# WINDOWS-STORE rule 3 / PACKAGE-VERSIONING W2: Major = YY, Minor = M*100+D, Build = HHmm, Revision = 0.
function Resolve-ExpectedMsixVersion([string]$Stamp) {
    $p = ConvertTo-StampParts $Stamp
    @($p[0], ($p[1] * 100 + $p[2]), $p[3], 0)
}

# The Identity Version of an MSIX, read out of the packed archive, as four integers - or $null.
function Get-MsixIdentityParts([string]$PackagePath) {
    $resolved = Resolve-FileDoPath -Path $PackagePath
    $entries = @(Get-FileDoArchiveEntries -Path $resolved)
    if (-not (@($entries | Where-Object { -not $_.isDir -and $_.path -eq 'AppxManifest.xml' }))) {
        return $null
    }
    $tmpManifest = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), "fms-msix-ver-$([guid]::NewGuid().ToString('N')).xml")
    try {
        Expand-FileDoArchiveEntry -ArchivePath $resolved -EntryPath 'AppxManifest.xml' -Destination $tmpManifest -Replace
        $text = Read-FileDoText -Path $tmpManifest -MaxBytes '4MB'
    } finally {
        Remove-FileDoItem -Path $tmpManifest -Permanent -IgnoreErrors
    }
    if ($text -notmatch '<Identity\b[^>]*\bVersion="(\d+(?:\.\d+){3})"') { return $null }
    @($Matches[1].Split('.') | ForEach-Object { [int]$_ })
}

# The version a program reports about itself: `<exe> version --json` (APP-COMMANDS). Returns Parts, or a
# Problem saying why there is no answer.
function Get-ReportedVersion([string]$ProgramPath) {
    $out = [System.IO.Path]::GetTempFileName()
    $errOut = [System.IO.Path]::GetTempFileName()
    $priorGuiDisable = $env:DOTNET_DISABLE_GUI_ERRORS
    try {
        $env:DOTNET_DISABLE_GUI_ERRORS = '1'
        try {
            $exePath = Resolve-FileDoPath -Path $ProgramPath
            $run = Invoke-FileDoCommand -Program $exePath -ArgumentList @('version', '--json') -Timeout "${RunTimeoutSeconds}s" -LogPath $out -ErrLogPath $errOut
        } catch {
            return @{ Problem = "did not start: $($_.Exception.Message)" }
        }
        if ($run.status -match 'timeout' -or ($run.filedoExitCode -eq 2 -and $run.status -ne 'failed')) {
            return @{ Problem = "did not answer 'version --json' within $RunTimeoutSeconds s and was stopped" }
        }
        if ($run.exitCode -ne 0) {
            $errHint = ''
            if (Test-FileDoPath -Path $errOut -PathType Leaf) {
                $errLine = (Read-FileDoText -Path $errOut -MaxBytes '64KB') -split '\r?\n' | Where-Object { $_ -and $_.Trim() } | Select-Object -First 1
                if ($errLine) {
                    $errTrim = $errLine.Trim()
                    if ($errTrim.Length -gt 180) { $errTrim = $errTrim.Substring(0, 180) }
                    $errHint = " ($errTrim)"
                }
            }
            return @{ Problem = "exited $($run.exitCode) on 'version --json'$errHint" }
        }
        try { $answer = (Read-FileDoText -Path $out -MaxBytes '4MB') | ConvertFrom-Json }
        catch { return @{ Problem = 'printed no JSON answer' } }
        if ($answer.status -ne 'done' -or "$($answer.data.version)" -notmatch '^\d+(\.\d+){3}$') {
            return @{ Problem = 'answered without status done and a four-part data.version' }
        }
        @{ Parts = ConvertTo-StampParts $answer.data.version }
    } finally {
        $env:DOTNET_DISABLE_GUI_ERRORS = $priorGuiDisable
        Remove-FileDoItem -Path $out -Permanent -IgnoreErrors
        Remove-FileDoItem -Path $errOut -Permanent -IgnoreErrors
    }
}

$files = @($Path | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$kind = if ($Msix) { 'MSIX package(s), Identity Version' }
        elseif ($Run) { "program(s), 'version --json' answer" }
        else { 'file(s), version resource' }
Write-Subject 'Test-ArtifactVersion' "$($files.Count) $kind, expected stamp '$Expect'"

if ($Run -and $Msix) {
    Exit-Verdict 'Test-ArtifactVersion' 2 '-Run starts programs and cannot judge an MSIX package'
}
if ($Expect -notmatch '^\d{2}\.\d{1,2}\.\d{1,2}\.\d{4}$') {
    Exit-Verdict 'Test-ArtifactVersion' 2 "-Expect '$Expect' is not a YY.M.D.HHmm stamp"
}
if ($files.Count -eq 0) {
    Exit-Verdict 'Test-ArtifactVersion' 2 'no file named in -Path'
}
$fileCheck = (Test-FileDoPaths -Path $files).paths
$missing = @(for ($i = 0; $i -lt $files.Count; $i++) { if (-not $fileCheck[$i].exists -or $fileCheck[$i].kind -ne 'file') { $files[$i] } })
if ($missing.Count -gt 0) {
    $missing | ForEach-Object { Write-Host "  missing: $_" }
    Exit-Verdict 'Test-ArtifactVersion' 2 "$($missing.Count) of $($files.Count) file(s) not found"
}

$want = if ($Msix) { Resolve-ExpectedMsixVersion $Expect } else { ConvertTo-StampParts $Expect }
$wantText = $want -join '.'
$wrong = @()
foreach ($file in $files) {
    $leaf = Split-Path $file -Leaf
    if ($Msix) {
        $got = Get-MsixIdentityParts $file
        if ($null -eq $got) {
            Write-Host "  $leaf has no readable AppxManifest.xml Identity Version"
            $wrong += $leaf
            continue
        }
    } elseif ($Run) {
        $answer = Get-ReportedVersion $file
        if ($answer.Problem) {
            Write-Host "  $leaf $($answer.Problem)"
            $wrong += $leaf
            continue
        }
        $got = $answer.Parts
    } else {
        # Native .NET FileVersionInfo: FileDO info does not expose PE numeric version parts.
        $info = (Get-Item -LiteralPath $file).VersionInfo
        $got = @($info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart, $info.FilePrivatePart)
        if (($got | Measure-Object -Sum).Sum -eq 0) {
            Write-Host "  $leaf carries no version resource"
            $wrong += $leaf
            continue
        }
    }
    $gotText = $got -join '.'
    $verb = if ($Run) { 'reports' } else { 'carries' }
    if ($gotText -ne $wantText) {
        $hint = if ($gotText -eq '1.0.0.0') { ' - the SDK default: the build passed it no version' } else { '' }
        Write-Host "  $leaf $verb $gotText, not $wantText$hint"
        $wrong += $leaf
    } else {
        $pairedWrong = $false
        if (-not $Msix -and -not $Run -and $leaf -in 'FastMediaSorter_LITE.exe', 'FastMediaSorterCompanion.exe') {
            $exeDir = [IO.Path]::GetDirectoryName((Resolve-FileDoPath -Path $file))
            $stem = [IO.Path]::GetFileNameWithoutExtension($leaf)
            foreach ($dllRel in @("app\$stem.dll", "$stem.dll")) {
                $dllPath = Join-Path $exeDir $dllRel
                if (-not (Test-FileDoPath -Path $dllPath -PathType Leaf)) { continue }
                $dllInfo = (Get-Item -LiteralPath $dllPath).VersionInfo
                $dllParts = @($dllInfo.FileMajorPart, $dllInfo.FileMinorPart, $dllInfo.FileBuildPart, $dllInfo.FilePrivatePart)
                if (($dllParts | Measure-Object -Sum).Sum -eq 0) {
                    Write-Host "  $leaf paired $dllRel carries no version resource"
                    $pairedWrong = $true
                } else {
                    $dllText = $dllParts -join '.'
                    if ($dllText -ne $wantText) {
                        Write-Host "  $leaf paired $dllRel carries $dllText, not $wantText"
                        $pairedWrong = $true
                    }
                }
            }
        }
        if ($pairedWrong) {
            $wrong += $leaf
        } else {
            Write-Host "  $leaf $verb $wantText"
        }
    }
}

if ($wrong.Count -gt 0) {
    Exit-Verdict 'Test-ArtifactVersion' 1 "$($wrong.Count) of $($files.Count) file(s) not at $Expect`: $($wrong -join ', ')"
}
Exit-Verdict 'Test-ArtifactVersion' 0 "$($files.Count) file(s) at $Expect"
