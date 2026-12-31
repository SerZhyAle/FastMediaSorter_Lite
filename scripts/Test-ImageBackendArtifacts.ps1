<#
.SYNOPSIS
    Proves on the BUILT artifacts that the image backend is what specification 270 says it is:
    no ImageSharp anywhere, and every native library the replacement needs is present.

.DESCRIPTION
    A clean package list proves nothing about a folder that an earlier build left a DLL in, nor
    about what a single-file bundle or the x86 exe's embedded payload carries. So this reads the
    artifacts themselves, for every folder named in -Path:

      1. No file whose name contains "ImageSharp" or starts with "SixLabors".
      2. No .exe or .dll that carries the string "SixLabors.ImageSharp" - which catches a managed
         reference, a FmsPayloadmanaged/ resource of the x86 exe and an entry of a single-file
         bundle's manifest alike (ASCII and UTF-16 are both searched).
      3. Beside FastMediaSorter_x86.exe: x86\libwebpdecoder.dll, byte-identical to the pinned
         payload\libwebp\x86\libwebpdecoder.dll of this tree (the fallback's only WEBP decoder on
         Windows 7/8.1). The x64 copy is for the net48 test leg and is not required.
      4. Beside FastMediaSorter_LITE.exe: Magick.Native-Q8-x64.dll (the mainline publishes it loose).
      5. Beside FastMediaSorterCompanion.exe: the same Magick.Native-Q8-x64.dll, a separate file the
         user can replace because it has LGPL parts (FMSWIN-1268), and no copy of it inside the
         exe's single-file bundle. The bundle stores its files unchanged, so the first bytes of the
         loose file must not occur in the exe; the file's NAME does occur there (deps.json, imports).
      6. A THIRD-PARTY-NOTICES.txt in the folder names libwebp when the x86 exe is there; when the
         mainline or the Manager is, it names Magick.NET, reproduces the LGPL texts and makes the
         source offer. It never names SixLabors.ImageSharp.

    Runs where the artifacts are produced: build.ps1 on bin\Release before anything is deployed,
    scripts\Release.ps1 on the staged packages, publishing\msix\build-msix.ps1 on its stage - see
    scripts\check-placement.jsonl.

.PARAMETER Path
    The folders to judge. `pwsh -File` binds "a,b" as one string, so commas separate folders too.

.PARAMETER AllowRollbackCopies
    Skip <name>.previous-<stamp>.exe, the copy build.ps1 keeps of the exe it replaced. Only for
    bin\Release, the working folder; a package stage never carries one, so there it is a finding.

.NOTES
    Exit codes (CHECK-VERDICT): 0 PASS, 1 FAIL (a finding), 2 COULD NOT VERIFY (no folder named, a
    named folder missing, or a folder with none of the three programs in it).
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string[]]$Path, [switch]$AllowRollbackCopies)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
$repo = Resolve-FileDoPath -Path (Join-Path $PSScriptRoot '..')
$check = 'Test-ImageBackendArtifacts'

$folders = @($Path | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($folders.Count -eq 0) { Exit-Verdict $check 2 'no folder named' }
foreach ($f in $folders) { if (-not (Test-FileDoPath -Path $f -PathType Container)) { Exit-Verdict $check 2 "folder not found: $f" } }
Write-Subject $check ($folders -join ', ')

$needleAscii = [Text.Encoding]::ASCII.GetBytes('SixLabors.ImageSharp')
$needleUtf16 = [Text.Encoding]::Unicode.GetBytes('SixLabors.ImageSharp')
# Latin-1 maps every byte to one char, so an ordinal string search is a byte search.
$latin1 = [Text.Encoding]::Latin1
function Test-Carries([string]$File, [byte[]]$Needle) {
    # Native binary read: Latin-1 byte scan over PE binaries for embedded markers.
    $haystack = $latin1.GetString([IO.File]::ReadAllBytes($File))
    return $haystack.IndexOf($latin1.GetString($Needle), [StringComparison]::Ordinal) -ge 0
}
$pinnedWebp = Join-Path $repo 'payload\libwebp\x86\libwebpdecoder.dll'
$hasPinnedWebp = Test-FileDoPath -Path $pinnedWebp -PathType Leaf

$findings = [Collections.Generic.List[string]]::new()
$inspected = 0
foreach ($folder in $folders) {
    $root = Resolve-FileDoPath -Path $folder
    # build.ps1 keeps the replaced exe as <name>.previous-<stamp>.exe for a rollback - in bin\Release
    # only. In a stage it is a pre-migration program riding into the package, so it is judged there.
    $files = @(Get-FileDoFiles -Path $root | Where-Object { -not $AllowRollbackCopies -or $_.name -notlike '*.previous-*' })
    $rel = { param($p) $p.Substring($root.Length).TrimStart('\') }

    foreach ($file in $files) {
        if ($file.name -like '*ImageSharp*' -or $file.name -like 'SixLabors*') { $findings.Add("${root}: file $(& $rel $file.fullPath)") }
    }
    foreach ($file in $files | Where-Object { [IO.Path]::GetExtension($_.name) -in '.exe', '.dll' }) {
        if ((Test-Carries $file.fullPath $needleAscii) -or (Test-Carries $file.fullPath $needleUtf16)) {
            $findings.Add("${root}: $(& $rel $file.fullPath) carries SixLabors.ImageSharp")
        }
    }
    $appDir = Join-Path $root 'app'
    if (Test-FileDoPath -Path $appDir -PathType Container) {
        foreach ($depsFile in @(Get-FileDoFiles -Path $appDir -Name '*.deps.json' -Depth 1)) {
            $depsText = Read-FileDoText -Path $depsFile.fullPath -MaxBytes '16MB'
            if ($depsText.IndexOf('SixLabors.ImageSharp', [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                $findings.Add("${root}: $(& $rel $depsFile.fullPath) references SixLabors.ImageSharp")
            }
        }
    }

    $x86 = Join-Path $root 'FastMediaSorter_x86.exe'
    $lite = Join-Path $root 'FastMediaSorter_LITE.exe'
    $manager = Join-Path $root 'FastMediaSorterCompanion.exe'
    $liteAppDll = Join-Path $root 'app\FastMediaSorter_LITE.dll'
    $managerAppDll = Join-Path $root 'app\FastMediaSorterCompanion.dll'
    $appMagickNative = Join-Path $root 'app\Magick.Native-Q8-x64.dll'
    $webp = Join-Path $root 'x86\libwebpdecoder.dll'
    $magickNative = Join-Path $root 'Magick.Native-Q8-x64.dll'
    $notices = Join-Path $root 'THIRD-PARTY-NOTICES.txt'
    $folderCheck = (Test-FileDoPaths -Path @($x86, $lite, $manager, $webp, $magickNative, $notices, $liteAppDll, $managerAppDll, $appMagickNative)).paths
    $hasX86 = $folderCheck[0].exists -and $folderCheck[0].kind -eq 'file'
    $hasLite = $folderCheck[1].exists -and $folderCheck[1].kind -eq 'file'
    $hasManager = $folderCheck[2].exists -and $folderCheck[2].kind -eq 'file'
    $hasWebp = $folderCheck[3].exists -and $folderCheck[3].kind -eq 'file'
    $hasMagickNative = $folderCheck[4].exists -and $folderCheck[4].kind -eq 'file'
    $hasNotices = $folderCheck[5].exists -and $folderCheck[5].kind -eq 'file'
    $hasLiteAppDll = $folderCheck[6].exists -and $folderCheck[6].kind -eq 'file'
    $hasManagerAppDll = $folderCheck[7].exists -and $folderCheck[7].kind -eq 'file'
    $hasAppMagickNative = $folderCheck[8].exists -and $folderCheck[8].kind -eq 'file'
    $programs = @(@($hasX86, $hasLite, $hasManager) | Where-Object { $_ })
    if ($programs.Count -eq 0) { Exit-Verdict $check 2 "none of the three programs is in $root" }
    $inspected += $programs.Count

    if ($hasAppMagickNative) {
        $findings.Add("${root}: app\Magick.Native-Q8-x64.dll must live at the root, not inside app\")
    }
    if ($hasX86) {
        if (-not $hasWebp) { $findings.Add("${root}: x86\libwebpdecoder.dll missing beside FastMediaSorter_x86.exe") }
        elseif ($hasPinnedWebp -and (Get-FileDoSha256 -Path $webp) -ne (Get-FileDoSha256 -Path $pinnedWebp)) {
            $findings.Add("${root}: x86\libwebpdecoder.dll is not the pinned payload\libwebp build")
        }
    }
    if ($hasLite -and -not $hasMagickNative) {
        $findings.Add("${root}: Magick.Native-Q8-x64.dll missing beside FastMediaSorter_LITE.exe")
    }
    if ($hasManager -and -not $hasMagickNative) {
        $findings.Add("${root}: Magick.Native-Q8-x64.dll missing beside FastMediaSorterCompanion.exe")
    }
    if (($hasLite -or $hasManager) -and $hasMagickNative) {
        # Native binary read: the PE header block (time stamp, section table) identifies this very file.
        $head = [byte[]]::new(1024)
        $stream = [IO.File]::OpenRead($magickNative)
        try { $got = $stream.ReadAtLeast($head, $head.Length, $false) } finally { $stream.Dispose() }
        if ($got -lt $head.Length) { $findings.Add("${root}: Magick.Native-Q8-x64.dll is not a library ($got bytes)") }
        else {
            if ($hasLite -and (Test-Carries $lite $head)) {
                $findings.Add("${root}: FastMediaSorter_LITE.exe still bundles Magick.Native-Q8-x64.dll; it must stay a separate, replaceable file")
            }
            if ($hasManager -and (Test-Carries $manager $head)) {
                $findings.Add("${root}: FastMediaSorterCompanion.exe still bundles Magick.Native-Q8-x64.dll; it must stay a separate, replaceable file")
            }
            if ($hasLiteAppDll -and (Test-Carries $liteAppDll $head)) {
                $findings.Add("${root}: app\FastMediaSorter_LITE.dll still bundles Magick.Native-Q8-x64.dll; it must stay a separate, replaceable file")
            }
            if ($hasManagerAppDll -and (Test-Carries $managerAppDll $head)) {
                $findings.Add("${root}: app\FastMediaSorterCompanion.dll still bundles Magick.Native-Q8-x64.dll; it must stay a separate, replaceable file")
            }
        }
    }
    if ($hasLiteAppDll -or $hasManagerAppDll) {
        $parentDir = Split-Path $root -Parent
        $isServerViewerOverlay = (-not $hasManager -and $parentDir -and (Test-FileDoPath -Path (Join-Path $parentDir 'app\FastMediaSorterCompanion.dll') -PathType Leaf))
        foreach ($magickDll in @('Magick.NET-Q8-x64.dll', 'Magick.NET.Core.dll')) {
            $localPath = Join-Path $appDir $magickDll
            $parentPath = if ($isServerViewerOverlay) { Join-Path $parentDir "app\$magickDll" } else { '' }
            $present = (Test-FileDoPath -Path $localPath -PathType Leaf) -or ($parentPath -and (Test-FileDoPath -Path $parentPath -PathType Leaf))
            if (-not $present) {
                $findings.Add("${root}: app\$magickDll missing in shared-runtime layout")
            }
        }
    }

    if ($hasNotices) {
        $text = Read-FileDoText -Path $notices -MaxBytes '4MB'
        if ($text -match 'SixLabors\.ImageSharp') { $findings.Add("${root}: THIRD-PARTY-NOTICES.txt still names SixLabors.ImageSharp") }
        if ($hasX86 -and $text -notmatch 'libwebp') { $findings.Add("${root}: THIRD-PARTY-NOTICES.txt does not name libwebp") }
        if (($hasLite -or $hasManager) -and $text -notmatch 'Magick\.NET') { $findings.Add("${root}: THIRD-PARTY-NOTICES.txt does not name Magick.NET") }
        if ($hasLite -or $hasManager) {
            foreach ($needed in 'GNU LESSER GENERAL PUBLIC LICENSE', 'GNU LIBRARY GENERAL PUBLIC LICENSE', 'Written offer for source code') {
                if (-not $text.Contains($needed)) { $findings.Add("${root}: THIRD-PARTY-NOTICES.txt lacks '$needed' (LGPL parts of Magick.Native)") }
            }
        }
    }
}

if ($findings.Count) {
    foreach ($f in $findings) { Write-Host "  $f" -ForegroundColor Red }
    Exit-Verdict $check 1 "$($findings.Count) finding(s) in $($folders.Count) folder(s)"
}
Exit-Verdict $check 0 "$($folders.Count) folder(s), $inspected program(s): no ImageSharp, natives present"
