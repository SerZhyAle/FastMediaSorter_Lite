<#
.SYNOPSIS
    Proves that LibVLC plugin exclusions, separate loose LibVLCSharp binding assemblies, and
    THIRD-PARTY-NOTICES.txt hold across source policy and built/staged artifacts (FMSWIN-1266).

.DESCRIPTION
    Two modes, both reporting under CHECK-VERDICT:

      -CheckPolicyOnly   Fast (<1 s) source-level consistency check: verifies that
                         scripts/libvlc-plugin-policy.json, both viewer .vbproj files,
                         src/App.config, src/RuntimeBootstrap.vb, src/RuntimeInstallPlan.vb,
                         and THIRD-PARTY-NOTICES.txt all agree on the 8 excluded GPL plugins,
                         the excluded lua/ tree, the retained libdeinterlace_plugin.dll
                         disclosure, and the per-runtime loose binding paths (lib\net10\ and
                         lib\net48\).

      -Path <dir,...>    Judges built/staged folders (bin\Release, installer stages, MSIX
                         stage, Server viewer stage):
                           1. Zero excluded copyleft plugins and zero lua\ folder under
                              libvlc\win-x64\ or libvlc\win-x86\.
                           2. Zero LibVLCSharp.dll or LibVLCSharp.WinForms.dll in the root
                              folder beside the viewer executables (no net10/net48 collision).
                           3. Beside FastMediaSorter_LITE.exe: lib\net10\LibVLCSharp.dll and
                              lib\net10\LibVLCSharp.WinForms.dll exist (and match NuGet cache
                              hashes when cached), and neither DLL appears in the single-file
                              bundle manifest of FastMediaSorter_LITE.exe.
                           4. Beside FastMediaSorter_x86.exe: lib\net48\LibVLCSharp.dll and
                              lib\net48\LibVLCSharp.WinForms.dll exist (and match packages\
                              hashes when present), and neither appears as a
                              FmsPayloadmanaged/* embedded resource in FastMediaSorter_x86.exe.
                           5. A Manager-only stage (FastMediaSorterCompanion.exe without either
                              viewer exe) carries no libvlc\, lib\net10\LibVLCSharp*, or
                              lib\net48\LibVLCSharp*.
                           6. THIRD-PARTY-NOTICES.txt (when present) matches the shipped set:
                              LibVLC 3.0.21, LibVLCSharp 3.9.3, LGPL-2.1/LGPL-3.0, loose
                              lib\net10\ and lib\net48\ locations, FreeType credit, and
                              explicit disclosure of retained libdeinterlace_plugin.dll.

.NOTES
    Exit codes (CHECK-VERDICT): 0 PASS, 1 FAIL, 2 COULD NOT VERIFY.
#>
[CmdletBinding()]
param(
    [string[]]$Path = @(),
    [switch]$CheckPolicyOnly,
    [switch]$AllowRollbackCopies
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

$check = 'Test-LibVlcComplianceArtifacts'
trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict $check 2 'the check itself failed'
}

$repo = Resolve-FileDoPath -Path (Join-Path $PSScriptRoot '..')
$policyPath = Join-Path $PSScriptRoot 'libvlc-plugin-policy.json'
if (-not (Test-FileDoPath -Path $policyPath -PathType Leaf)) {
    Exit-Verdict $check 2 "policy file missing: $policyPath"
}
$policy = Read-FileDoText -Path $policyPath -MaxBytes '1MB' | ConvertFrom-Json

$excludedPlugins = @($policy.excludedPlugins | ForEach-Object { [string]$_ })
$excludedDirs = @($policy.excludedDirectories | ForEach-Object { [string]$_ })
$retainedCopyleft = @($policy.retainedCopyleftPlugins)
$bindingFiles = @($policy.looseBindingAssemblies.files | ForEach-Object { [string]$_ })
$net10RelDir = ([string]$policy.looseBindingAssemblies.net10Dir) -replace '/', '\'
$net48RelDir = ([string]$policy.looseBindingAssemblies.net48Dir) -replace '/', '\'
$forbiddenResources = @($policy.looseBindingAssemblies.forbiddenNet48Resources | ForEach-Object { [string]$_ })

function Test-NoticesText([string]$Text, [string]$Label, [Collections.Generic.List[string]]$Findings) {
    if ($Text -notmatch ('Version\s+' + [regex]::Escape([string]$policy.vlcVersion))) {
        $Findings.Add("${Label}: THIRD-PARTY-NOTICES.txt does not name LibVLC $($policy.vlcVersion)")
    }
    if ($Text -notmatch ('Version\s+' + [regex]::Escape([string]$policy.libVlcSharpVersion))) {
        $Findings.Add("${Label}: THIRD-PARTY-NOTICES.txt does not name LibVLCSharp $($policy.libVlcSharpVersion)")
    }
    foreach ($token in @('lib\net10', 'lib\net48', 'LGPL-3.0', 'FreeType', 'GNU General Public License, version 2')) {
        if ($Text.IndexOf($token, [StringComparison]::OrdinalIgnoreCase) -lt 0) {
            $Findings.Add("${Label}: THIRD-PARTY-NOTICES.txt is missing required notice text '$token'")
        }
    }
    foreach ($ret in $retainedCopyleft) {
        $leaf = [IO.Path]::GetFileName([string]$ret.path)
        if ($Text.IndexOf($leaf, [StringComparison]::OrdinalIgnoreCase) -lt 0) {
            $Findings.Add("${Label}: THIRD-PARTY-NOTICES.txt does not disclose retained copyleft plugin '$leaf'")
        }
    }
    foreach ($ex in $excludedPlugins) {
        $leaf = [IO.Path]::GetFileName($ex)
        if ($Text.IndexOf($leaf, [StringComparison]::OrdinalIgnoreCase) -lt 0) {
            $Findings.Add("${Label}: THIRD-PARTY-NOTICES.txt does not list excluded plugin '$leaf'")
        }
    }
}

# Reads exact relative paths stored in a .NET single-file bundle header (returns @() if not a single-file bundle).
function Get-SingleFileBundleEntries([string]$ExePath) {
    $bytes = [IO.File]::ReadAllBytes($ExePath) # Native binary read: .NET single-file bundle header inspection.
    $sig = [byte[]]@(
        0x8b, 0x12, 0x02, 0xb9, 0x6a, 0x61, 0x20, 0x38,
        0x72, 0x7b, 0x93, 0x02, 0x14, 0xd7, 0xa0, 0x32,
        0x13, 0xf5, 0xbb, 0x92, 0x58, 0x25, 0x52, 0x13,
        0x03, 0xf2, 0x73, 0x7c, 0x47, 0x38, 0x02, 0x10
    )
    $sigPos = -1
    for ($i = $bytes.Length - $sig.Length; $i -ge 8; $i--) {
        if ($bytes[$i] -ne $sig[0] -or $bytes[$i + 1] -ne $sig[1]) { continue }
        $match = $true
        for ($j = 2; $j -lt $sig.Length; $j++) {
            if ($bytes[$i + $j] -ne $sig[$j]) { $match = $false; break }
        }
        if ($match) { $sigPos = $i; break }
    }
    if ($sigPos -lt 8) { return @() }
    $headerOffset = [BitConverter]::ToInt64($bytes, $sigPos - 8)
    if ($headerOffset -le 0 -or $headerOffset -ge $bytes.Length) { return @() }

    $ms = [IO.MemoryStream]::new($bytes, [int]$headerOffset, $bytes.Length - [int]$headerOffset, $false)
    try {
        $br = [IO.BinaryReader]::new($ms, [Text.Encoding]::UTF8, $true)
        try {
            $major = $br.ReadUInt32()
            [void]$br.ReadUInt32() # minor
            $count = $br.ReadInt32()
            [void]$br.ReadString() # bundleId
            if ($major -ge 2) {
                [void]$br.ReadInt64(); [void]$br.ReadInt64() # depsJson
                [void]$br.ReadInt64(); [void]$br.ReadInt64() # runtimeConfig
                [void]$br.ReadUInt64() # flags
            }
            $entries = [Collections.Generic.List[string]]::new()
            for ($k = 0; $k -lt $count; $k++) {
                [void]$br.ReadInt64() # offset
                [void]$br.ReadInt64() # size
                if ($major -ge 6) { [void]$br.ReadInt64() } # compressedSize
                [void]$br.ReadByte()  # type
                $entries.Add($br.ReadString())
            }
            return @($entries)
        } finally { $br.Dispose() }
    } finally { $ms.Dispose() }
}

# Reads exact .NET ManifestResource names from a PE assembly.
function Get-PeManifestResourceNames([string]$PePath) {
    $names = [Collections.Generic.List[string]]::new()
    $fs = [IO.File]::OpenRead($PePath) # Native binary read: PE metadata manifest resource inspection.
    try {
        $pe = [System.Reflection.PortableExecutable.PEReader]::new($fs)
        try {
            if (-not $pe.HasMetadata) { return @() }
            $mr = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
            foreach ($h in $mr.ManifestResources) {
                $r = $mr.GetManifestResource($h)
                $names.Add($mr.GetString($r.Name))
            }
        } finally { $pe.Dispose() }
    } finally { $fs.Dispose() }
    return @($names)
}

$findings = [Collections.Generic.List[string]]::new()

if ($CheckPolicyOnly) {
    Write-Subject $check 'source policy, project exclusions, runtime bootstrap/extractor, and THIRD-PARTY-NOTICES.txt'

    $modernProj = Read-FileDoText -Path (Join-Path $repo 'src\Modern\FastMediaSorter.Modern.vbproj') -MaxBytes '4MB'
    $net48Proj  = Read-FileDoText -Path (Join-Path $repo 'src\FastMediaSorter.vbproj') -MaxBytes '4MB'
    $appConfig  = Read-FileDoText -Path (Join-Path $repo 'src\App.config') -MaxBytes '1MB'
    $bootstrap  = Read-FileDoText -Path (Join-Path $repo 'src\RuntimeBootstrap.vb') -MaxBytes '1MB'
    $planVb     = Read-FileDoText -Path (Join-Path $repo 'src\RuntimeInstallPlan.vb') -MaxBytes '1MB'
    $stagingPs1 = Read-FileDoText -Path (Join-Path $repo 'scripts\lib\SharedRuntimeStaging.ps1') -MaxBytes '1MB'
    $notices    = Read-FileDoText -Path (Join-Path $repo 'THIRD-PARTY-NOTICES.txt') -MaxBytes '4MB'

    foreach ($rel in $excludedPlugins) {
        $winRel = $rel -replace '/', '\'
        if ($modernProj.IndexOf($winRel, [StringComparison]::OrdinalIgnoreCase) -lt 0) {
            $findings.Add("src\Modern\FastMediaSorter.Modern.vbproj does not exclude '$winRel'")
        }
        if ($net48Proj.IndexOf($winRel, [StringComparison]::OrdinalIgnoreCase) -lt 0) {
            $findings.Add("src\FastMediaSorter.vbproj does not exclude '$winRel'")
        }
        if ($planVb.IndexOf($rel, [StringComparison]::OrdinalIgnoreCase) -lt 0) {
            $findings.Add("src\RuntimeInstallPlan.vb does not exclude '$rel'")
        }
    }
    foreach ($dir in $excludedDirs) {
        $msbuildDir = "$dir\%2A%2A"
        if ($modernProj.IndexOf($msbuildDir, [StringComparison]::OrdinalIgnoreCase) -lt 0) {
            $findings.Add("src\Modern\FastMediaSorter.Modern.vbproj does not exclude '$msbuildDir'")
        }
        if ($net48Proj.IndexOf($msbuildDir, [StringComparison]::OrdinalIgnoreCase) -lt 0) {
            $findings.Add("src\FastMediaSorter.vbproj does not exclude '$msbuildDir'")
        }
        if ($planVb.IndexOf("$dir/", [StringComparison]::OrdinalIgnoreCase) -lt 0) {
            $findings.Add("src\RuntimeInstallPlan.vb does not exclude '$dir/'")
        }
    }

    if ($modernProj -notmatch 'KeepLibVlcBindingsLooseInSingleFile' -or $modernProj -notmatch 'lib\\net10\\') {
        $findings.Add('src\Modern\FastMediaSorter.Modern.vbproj does not keep LibVLCSharp bindings loose under lib\net10\')
    }
    foreach ($res in $forbiddenResources) {
        if ($net48Proj.IndexOf($res, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            $findings.Add("src\FastMediaSorter.vbproj still embeds '$res'")
        }
    }
    foreach ($dll in $bindingFiles) {
        if ($net48Proj.IndexOf("lib\net48\$dll", [StringComparison]::OrdinalIgnoreCase) -lt 0) {
            $findings.Add("src\FastMediaSorter.vbproj does not ship loose Content 'lib\net48\$dll'")
        }
    }
    if ($appConfig -notmatch 'privatePath="lib\\net48"') {
        $findings.Add('src\App.config does not declare probing privatePath="lib\net48"')
    }
    if ($bootstrap -notmatch 'AssemblyLoadContext' -or $bootstrap -notmatch '"net10"' -or $bootstrap -notmatch '"net48"') {
        $findings.Add('src\RuntimeBootstrap.vb does not resolve loose LibVLCSharp assemblies from lib\net10 and lib\net48')
    }
    if ($stagingPs1 -notmatch 'forbiddenRootManaged' -or $stagingPs1 -notmatch 'lib\\net10' -or
        $stagingPs1.IndexOf('LibVLCSharp.dll', [StringComparison]::OrdinalIgnoreCase) -lt 0 -or
        $stagingPs1.IndexOf('LibVLCSharp.WinForms.dll', [StringComparison]::OrdinalIgnoreCase) -lt 0) {
        $findings.Add('scripts\lib\SharedRuntimeStaging.ps1 does not forbid root/app LibVLCSharp bindings and stage them under lib\net10\')
    }

    Test-NoticesText -Text $notices -Label 'repo' -Findings $findings

    if ($findings.Count) {
        foreach ($f in $findings) { Write-Host "  $f" -ForegroundColor Red }
        Exit-Verdict $check 1 "$($findings.Count) policy finding(s)"
    }
    Exit-Verdict $check 0 "source policy, both viewer projects, runtime bootstrap/extractor, and notices agree ($($excludedPlugins.Count) excluded plugins + $($excludedDirs.Count) dir, $($retainedCopyleft.Count) disclosed)"
}

$folders = @($Path | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($folders.Count -eq 0) { Exit-Verdict $check 2 'no folder named (pass -Path <dir,...> or -CheckPolicyOnly)' }
foreach ($f in $folders) {
    if (-not (Test-FileDoPath -Path $f -PathType Container)) { Exit-Verdict $check 2 "folder not found: $f" }
}
Write-Subject $check ($folders -join ', ')

# Optional provenance hashes from NuGet cache / packages/
$cache = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
$expectedNet10Hashes = @{}
$net10Sources = @{
    'LibVLCSharp.dll'          = Join-Path $cache "libvlcsharp\$($policy.libVlcSharpVersion)\lib\net8.0\LibVLCSharp.dll"
    'LibVLCSharp.WinForms.dll' = Join-Path $cache "libvlcsharp.winforms\$($policy.libVlcSharpVersion)\lib\net6.0-windows7.0\LibVLCSharp.WinForms.dll"
}
foreach ($kv in $net10Sources.GetEnumerator()) {
    if (Test-FileDoPath -Path $kv.Value -PathType Leaf) { $expectedNet10Hashes[$kv.Key] = Get-FileDoSha256 -Path $kv.Value -Upper }
}
$expectedNet48Hashes = @{}
$net48Sources = @{
    'LibVLCSharp.dll'          = Join-Path $repo "packages\LibVLCSharp.$($policy.libVlcSharpVersion)\lib\net471\LibVLCSharp.dll"
    'LibVLCSharp.WinForms.dll' = Join-Path $repo "packages\LibVLCSharp.WinForms.$($policy.libVlcSharpVersion)\lib\net40\LibVLCSharp.WinForms.dll"
}
foreach ($kv in $net48Sources.GetEnumerator()) {
    if (Test-FileDoPath -Path $kv.Value -PathType Leaf) { $expectedNet48Hashes[$kv.Key] = Get-FileDoSha256 -Path $kv.Value -Upper }
}

$inspected = 0
foreach ($folder in $folders) {
    $root = Resolve-FileDoPath -Path $folder
    $lite = Join-Path $root 'FastMediaSorter_LITE.exe'
    $x86 = Join-Path $root 'FastMediaSorter_x86.exe'
    $manager = Join-Path $root 'FastMediaSorterCompanion.exe'
    $hasLite = Test-FileDoPath -Path $lite -PathType Leaf
    $hasX86 = Test-FileDoPath -Path $x86 -PathType Leaf
    $hasManager = Test-FileDoPath -Path $manager -PathType Leaf
    if (-not $hasLite -and -not $hasX86 -and -not $hasManager) {
        Exit-Verdict $check 2 "none of the three programs is in $root"
    }
    $inspected++

    # Nested viewer folders (e.g. Server stage viewer\ or viewer-support\) are checked on their own or via libvlc below.
    foreach ($dll in $bindingFiles) {
        if (Test-FileDoPath -Path (Join-Path $root $dll) -PathType Leaf) {
            $findings.Add("${root}: stray root $dll (must live only in $net10RelDir\ or $net48RelDir\ to avoid net10/net48 collision)")
        }
        if (Test-FileDoPath -Path (Join-Path $root "app\$dll") -PathType Leaf) {
            $findings.Add("${root}: stray app\$dll (must live only in $net10RelDir\ to stay replaceable)")
        }
    }

    # Check every libvlc\ tree present directly in this folder (never enter a nested viewer\ sibling root).
    $libvlcDirsToCheck = [Collections.Generic.List[string]]::new()
    $libvlcRoot = Join-Path $root 'libvlc'
    if (Test-FileDoPath -Path $libvlcRoot -PathType Container) {
        if (-not $hasLite -and -not $hasX86) {
            $findings.Add("${root}: unexpected libvlc\ folder in a Manager-only stage")
        }
        $libvlcDirsToCheck.Add($libvlcRoot)
    }
    if (-not $hasLite -and -not $hasX86 -and $hasManager) {
        $serverSupportLibvlc = Join-Path $root 'viewer-support\libvlc'
        if (Test-FileDoPath -Path $serverSupportLibvlc -PathType Container) {
            $libvlcDirsToCheck.Add($serverSupportLibvlc)
        }
    }
    foreach ($vlcTree in $libvlcDirsToCheck) {
        $vlcLabel = $vlcTree.Substring($root.Length).TrimStart('\')
        foreach ($arch in @('win-x64', 'win-x86')) {
            $archDir = Join-Path $vlcTree $arch
            if (-not (Test-FileDoPath -Path $archDir -PathType Container)) { continue }
            foreach ($rel in $excludedPlugins) {
                $p = Join-Path $archDir ($rel -replace '/', '\')
                if (Test-FileDoPath -Path $p -PathType Leaf) {
                    $findings.Add("${root}: excluded copyleft plugin still present: $vlcLabel\$arch\$($rel -replace '/', '\')")
                }
            }
            foreach ($dir in $excludedDirs) {
                $d = Join-Path $archDir ($dir -replace '/', '\')
                if (Test-FileDoPath -Path $d -PathType Container) {
                    $findings.Add("${root}: excluded copyleft folder still present: $vlcLabel\$arch\$dir")
                }
            }
        }
    }

    if ($hasLite) {
        $bundleEntries = @(Get-SingleFileBundleEntries -ExePath $lite)
        $liteAppDll = Join-Path $root 'app\FastMediaSorter_LITE.dll'
        $liteAppRes = if (Test-FileDoPath -Path $liteAppDll -PathType Leaf) { @(Get-PeManifestResourceNames -PePath $liteAppDll) } else { @() }
        foreach ($dll in $bindingFiles) {
            if ($bundleEntries -contains $dll) {
                $findings.Add("${root}: FastMediaSorter_LITE.exe bundles $dll inside its single-file exe (must stay loose in $net10RelDir\)")
            }
            foreach ($res in $liteAppRes) {
                if ($res.IndexOf($dll, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                    $findings.Add("${root}: app\FastMediaSorter_LITE.dll embeds '$res' (must stay loose in $net10RelDir\)")
                }
            }
            $loose = Join-Path $root (Join-Path $net10RelDir $dll)
            if (-not (Test-FileDoPath -Path $loose -PathType Leaf)) {
                $findings.Add("${root}: missing loose $net10RelDir\$dll beside FastMediaSorter_LITE.exe")
            } elseif ($expectedNet10Hashes.ContainsKey($dll)) {
                $actual = Get-FileDoSha256 -Path $loose -Upper
                if ($actual -ne $expectedNet10Hashes[$dll]) {
                    $findings.Add("${root}: $net10RelDir\$dll hash does not match pinned net10 LibVLCSharp $($policy.libVlcSharpVersion)")
                }
            }
        }
    } elseif ($hasManager) {
        foreach ($dll in $bindingFiles) {
            if (Test-FileDoPath -Path (Join-Path $root (Join-Path $net10RelDir $dll)) -PathType Leaf) {
                $findings.Add("${root}: unexpected $net10RelDir\$dll in a Manager-only stage")
            }
        }
    }

    if ($hasX86) {
        $resNames = @(Get-PeManifestResourceNames -PePath $x86)
        foreach ($res in $forbiddenResources) {
            if ($resNames -contains $res) {
                $findings.Add("${root}: FastMediaSorter_x86.exe still embeds resource '$res' (must stay loose in $net48RelDir\)")
            }
        }
        foreach ($dll in $bindingFiles) {
            $loose = Join-Path $root (Join-Path $net48RelDir $dll)
            if (-not (Test-FileDoPath -Path $loose -PathType Leaf)) {
                $findings.Add("${root}: missing loose $net48RelDir\$dll beside FastMediaSorter_x86.exe")
            } elseif ($expectedNet48Hashes.ContainsKey($dll)) {
                $actual = Get-FileDoSha256 -Path $loose -Upper
                if ($actual -ne $expectedNet48Hashes[$dll]) {
                    $findings.Add("${root}: $net48RelDir\$dll hash does not match pinned net48 LibVLCSharp $($policy.libVlcSharpVersion)")
                }
            }
        }
    } elseif ($hasManager) {
        foreach ($dll in $bindingFiles) {
            if (Test-FileDoPath -Path (Join-Path $root (Join-Path $net48RelDir $dll)) -PathType Leaf) {
                $findings.Add("${root}: unexpected $net48RelDir\$dll in a Manager-only stage")
            }
        }
    }

    $noticesPath = Join-Path $root 'THIRD-PARTY-NOTICES.txt'
    if (($hasLite -or $hasX86) -and (Test-FileDoPath -Path $noticesPath -PathType Leaf)) {
        $text = Read-FileDoText -Path $noticesPath -MaxBytes '4MB'
        Test-NoticesText -Text $text -Label $root -Findings $findings
    }
}

if ($findings.Count) {
    foreach ($f in $findings) { Write-Host "  $f" -ForegroundColor Red }
    Exit-Verdict $check 1 "$($findings.Count) finding(s) in $($folders.Count) folder(s)"
}
Exit-Verdict $check 0 "$($folders.Count) folder(s), $inspected judged: excluded GPL plugins absent, LibVLCSharp bindings loose per runtime, notices match"
