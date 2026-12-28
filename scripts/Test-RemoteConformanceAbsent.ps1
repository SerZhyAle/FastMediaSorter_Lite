<#
.SYNOPSIS
    Proves on a stage or a package that neither test verb of the conformance build is in it
    (REMOTE-CONTROL 0.6 rule 17, case R13; ticket FMSWIN-0373 P7).

.DESCRIPTION
    The two verbs "conformance read" and "conformance confirm" exist only in a build compiled with the
    conformance constant, which no shipping project, script or workflow defines. The shipping command set
    must therefore hold neither: `commands --json`, the remote `commands` answer and the release package.
    The first two are held by Lite.Tests (AppCommandsRemoteManifestTests, RemoteVerbCatalogueTests); this
    reads the PACKAGE itself, byte for byte, because a clean source proves nothing about a folder an earlier
    build left a conformance exe in, nor about what a single-file bundle or an embedded payload carries.

    For every folder named in -Path it searches every file - binaries and text alike - for each verb name as
    ASCII and as UTF-16 (a .NET string literal is UTF-16 in the exe's #US heap, a JSON or Markdown document is
    ASCII or UTF-8). A named .zip, .msix or .appx file is opened and every entry is searched. The search runs
    on streams in 4 MB chunks with an overlap, so a large payload is read once and never held whole.

    A positive control runs first: the scanner must find both names, in both encodings, in four files it
    writes itself, across a chunk boundary in a fifth, and must find nothing in a sixth. A scanner that cannot prove it sees what it looks for is
    COULD NOT VERIFY, never a pass.

    Runs where the packages are produced - see scripts\check-placement.jsonl: scripts\Release.ps1 on the
    portable, Server and Server-viewer stages.

.PARAMETER Path
    The folders (or .zip / .msix / .appx files) to judge. `pwsh -File` binds "a,b" as one string, so commas
    separate them too. Default: bin\Release of this tree, the working distribution folder (the same folder
    build.ps1 hands the other artifact gates).

.NOTES
    Exit codes (CHECK-VERDICT): 0 PASS, 1 FAIL (a verb name is in a file), 2 COULD NOT VERIFY (a path is
    missing, a folder holds no file, a file could not be read, or the scanner failed its own control).
#>
[CmdletBinding()]
param([string[]]$Path)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
$repo = Resolve-FileDoPath -Path (Join-Path $PSScriptRoot '..')
$check = 'Test-RemoteConformanceAbsent'

$subjects = @($Path | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($subjects.Count -eq 0) { $subjects = @(Join-Path $repo 'bin\Release') }
$subjectCheck = (Test-FileDoPaths -Path $subjects -Resolve).paths
$subjectInfo = @()
for ($i = 0; $i -lt $subjects.Count; $i++) {
    $row = $subjectCheck[$i]
    if (-not $row.exists) { Exit-Verdict $check 2 "not found: $($subjects[$i])" }
    $subjectInfo += $row
}
Write-Subject $check ($subjects -join ', ')

$verbs = @('conformance read', 'conformance confirm')
$needles = New-Object 'System.Collections.Generic.List[byte[]]'
$labels = New-Object 'System.Collections.Generic.List[string]'
foreach ($v in $verbs) {
    $needles.Add([Text.Encoding]::ASCII.GetBytes($v)); $labels.Add("$v (ASCII)")
    $needles.Add([Text.Encoding]::Unicode.GetBytes($v)); $labels.Add("$v (UTF-16)")
}

if (-not ('FmsConformanceScan' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.IO;
public static class FmsConformanceScan
{
    // The index of the first needle found anywhere in the stream, or -1. Chunked, with an overlap of
    // (longest needle - 1) bytes, so a needle that straddles two chunks is still found.
    public static int Find(Stream stream, byte[][] needles)
    {
        int max = 0;
        foreach (byte[] n in needles) { if (n.Length > max) max = n.Length; }
        byte[] buffer = new byte[4 * 1024 * 1024 + max];
        int carry = 0;
        while (true)
        {
            int read = stream.Read(buffer, carry, buffer.Length - carry);
            if (read <= 0) break;
            int length = carry + read;
            for (int k = 0; k < needles.Length; k++)
            {
                byte[] needle = needles[k];
                int from = 0;
                while (from <= length - needle.Length)
                {
                    int i = Array.IndexOf(buffer, needle[0], from, length - needle.Length - from + 1);
                    if (i < 0) break;
                    int j = 1;
                    while (j < needle.Length && buffer[i + j] == needle[j]) j++;
                    if (j == needle.Length) return k;
                    from = i + 1;
                }
            }
            carry = Math.Min(max - 1, length);
            Buffer.BlockCopy(buffer, length - carry, buffer, 0, carry);
        }
        return -1;
    }
}
'@
}

$needleArray = $needles.ToArray()
function Find-InFile([string]$File) {
    # Native streaming binary scan: reads 4 MB overlapping chunks for raw ASCII/UTF-16 byte needles.
    $stream = [IO.File]::Open($File, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
    try { return [FmsConformanceScan]::Find($stream, $needleArray) } finally { $stream.Dispose() }
}

# --- The positive control: the scanner sees what it looks for, and nothing else -------------------
$scratch = Join-Path ([IO.Path]::GetTempPath()) ("fms-conformance-control-" + [Guid]::NewGuid().ToString('N'))
[void](New-FileDoDirectory -Path $scratch)
try {
    $controls = @(
        @{ Name = 'read-ascii.bin';    Bytes = [Text.Encoding]::ASCII.GetBytes('xx conformance read yy');      Expect = 0 },
        @{ Name = 'read-utf16.bin';    Bytes = [Text.Encoding]::Unicode.GetBytes('xx conformance read yy');    Expect = 1 },
        @{ Name = 'confirm-ascii.bin'; Bytes = [Text.Encoding]::ASCII.GetBytes('xx conformance confirm yy');   Expect = 2 },
        @{ Name = 'confirm-utf16.bin'; Bytes = [Text.Encoding]::Unicode.GetBytes('xx conformance confirm yy'); Expect = 3 }
    )
    foreach ($c in $controls) {
        $file = Join-Path $scratch $c.Name
        # Native binary write: creates synthetic binary positive-control payloads.
        [IO.File]::WriteAllBytes($file, $c.Bytes)
        $found = Find-InFile $file
        if ($found -ne $c.Expect) { Exit-Verdict $check 2 "the scanner failed its own control $($c.Name): found $found, expected $($c.Expect)" }
    }
    # A needle that straddles two 4 MB chunks.
    $straddle = Join-Path $scratch 'straddle.bin'
    $padding = New-Object byte[] (4 * 1024 * 1024 - 7)
    # Native binary write: creates synthetic 4 MB straddling positive-control payload.
    $stream = [IO.File]::Create($straddle)
    try { $stream.Write($padding, 0, $padding.Length); $b = [Text.Encoding]::ASCII.GetBytes('conformance confirm'); $stream.Write($b, 0, $b.Length); $stream.Write($padding, 0, 16) } finally { $stream.Dispose() }
    if ((Find-InFile $straddle) -ne 2) { Exit-Verdict $check 2 'the scanner failed its own control straddle.bin (a needle across two chunks)' }
    $empty = Join-Path $scratch 'nothing.bin'
    # Native binary write: creates synthetic negative-control payload.
    [IO.File]::WriteAllBytes($empty, [Text.Encoding]::ASCII.GetBytes('a build with no test verb: status, version, show, quit'))
    if ((Find-InFile $empty) -ne -1) { Exit-Verdict $check 2 'the scanner reported a verb in a file that has none' }
} finally {
    Remove-FileDoItem -Path $scratch -Permanent -IgnoreErrors
}

# --- The search --------------------------------------------------------------------------------
$findings = New-Object 'System.Collections.Generic.List[string]'
$unreadable = New-Object 'System.Collections.Generic.List[string]'
$inspectedFiles = 0
$inspectedBytes = [long]0

foreach ($entryRow in $subjectInfo) {
    $subjectPath = if ($entryRow.finalPath) { [string]$entryRow.finalPath } else { [string]$entryRow.path }
    if ($entryRow.kind -eq 'folder') {
        $root = $subjectPath
        $files = @(Get-FileDoFiles -Path $root)
        if ($files.Count -eq 0) { Exit-Verdict $check 2 "no file in $root" }
        foreach ($file in $files) {
            $rel = $file.fullPath.Substring($root.Length).TrimStart('\')
            try {
                $hit = Find-InFile $file.fullPath
                $inspectedFiles++; $inspectedBytes += $file.sizeBytes
                if ($hit -ge 0) { $findings.Add("${root}: $rel carries $($labels[$hit])") }
            } catch {
                $unreadable.Add("${root}: $rel ($($_.Exception.Message))")
            }
        }
    } elseif ([IO.Path]::GetExtension($subjectPath) -in '.zip', '.msix', '.appx') {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        # Native zip on purpose: every entry is scanned as a stream; FileDO would extract each one to disk first.
        $zip = [IO.Compression.ZipFile]::OpenRead($subjectPath)
        try {
            if ($zip.Entries.Count -eq 0) { Exit-Verdict $check 2 "no entry in $subjectPath" }
            foreach ($entry in $zip.Entries) {
                if ($entry.Length -eq 0) { continue }
                try {
                    $entryStream = $entry.Open()
                    try { $hit = [FmsConformanceScan]::Find($entryStream, $needleArray) } finally { $entryStream.Dispose() }
                    $inspectedFiles++; $inspectedBytes += $entry.Length
                    if ($hit -ge 0) { $findings.Add("${subjectPath}: $($entry.FullName) carries $($labels[$hit])") }
                } catch {
                    $unreadable.Add("${subjectPath}: $($entry.FullName) ($($_.Exception.Message))")
                }
            }
        } finally { $zip.Dispose() }
    } else {
        try {
            $hit = Find-InFile $subjectPath
            $inspectedFiles++; $inspectedBytes += [long]$entryRow.sizeBytes
            if ($hit -ge 0) { $findings.Add("$subjectPath carries $($labels[$hit])") }
        } catch {
            $unreadable.Add("$subjectPath ($($_.Exception.Message))")
        }
    }
}

$megabytes = [math]::Round($inspectedBytes / 1MB, 1)
if ($findings.Count) {
    foreach ($f in $findings) { Write-Host "  $f" -ForegroundColor Red }
    Exit-Verdict $check 1 "$($findings.Count) finding(s) in $inspectedFiles file(s), $megabytes MB: a shipping package holds a conformance verb"
}
if ($unreadable.Count) {
    foreach ($u in $unreadable) { Write-Host "  unreadable: $u" -ForegroundColor Magenta }
    Exit-Verdict $check 2 "$($unreadable.Count) file(s) could not be read, $inspectedFiles searched"
}
if ($inspectedFiles -eq 0) { Exit-Verdict $check 2 'no file was searched' }
Exit-Verdict $check 0 "$inspectedFiles file(s), $megabytes MB in $($subjects.Count) subject(s): neither conformance verb, as ASCII or UTF-16"
