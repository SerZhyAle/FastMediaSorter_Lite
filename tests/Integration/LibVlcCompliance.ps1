<#
.SYNOPSIS
    Fast offline fixture self-test for scripts/Remove-ExcludedLibVlcPlugins.ps1 and
    scripts/Test-LibVlcComplianceArtifacts.ps1 (FMSWIN-1266).
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repo 'scripts\lib\Verdict.ps1')
. (Join-Path $repo 'scripts\lib\FileDoCli.ps1')

$check = 'LibVlcCompliance'
trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict $check 2 'the fixture self-test failed to run'
}
Write-Subject $check 'Remove-ExcludedLibVlcPlugins.ps1 and Test-LibVlcComplianceArtifacts.ps1 positive and negative fixtures'

$policy = Read-FileDoText -Path (Join-Path $repo 'scripts\libvlc-plugin-policy.json') -MaxBytes '1MB' | ConvertFrom-Json
$pruneScript = Join-Path $repo 'scripts\Remove-ExcludedLibVlcPlugins.ps1'
$gateScript  = Join-Path $repo 'scripts\Test-LibVlcComplianceArtifacts.ps1'
$noticesSrc  = Join-Path $repo 'THIRD-PARTY-NOTICES.txt'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-FileDoPath -Path $csc -PathType Leaf)) {
    Exit-Verdict $check 2 'csc.exe not found'
}

$work = Join-Path ([IO.Path]::GetTempPath()) ('fms-libvlc-compliance-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
[void](New-FileDoDirectory -Path $work)
$failures = [Collections.Generic.List[string]]::new()

function Expect-Exit([string]$Name, [int]$Expected, [scriptblock]$Action) {
    $out = @(& $Action 2>&1 | ForEach-Object { "$_" })
    $code = $LASTEXITCODE
    if ($code -ne $Expected) {
        $failures.Add("${Name}: expected exit $Expected, got $code ($($out | Select-Object -Last 3 | ForEach-Object { $_.Trim() } | Join-String -Separator ' | '))")
    } else {
        Write-Host "  ok    $Name (exit $code)" -ForegroundColor Green
    }
}

# Build a synthetic .NET single-file bundle header with chosen entry paths so Get-SingleFileBundleEntries is proven.
function New-FakeSingleFileExe([string]$DestPath, [string[]]$EntryPaths) {
    $ms = [IO.MemoryStream]::new()
    $bw = [IO.BinaryWriter]::new($ms, [Text.Encoding]::UTF8, $true)
    # Minimal stub prefix before bundle header
    $bw.Write([byte[]](0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00))
    $headerOffset = [int64]$ms.Position
    $bw.Write([uint32]6) # majorVersion
    $bw.Write([uint32]0) # minorVersion
    $bw.Write([int32]$EntryPaths.Count)
    $bw.Write('fixture-bundle-id')
    $bw.Write([int64]0); $bw.Write([int64]0) # depsJson
    $bw.Write([int64]0); $bw.Write([int64]0) # runtimeConfig
    $bw.Write([uint64]0) # flags
    foreach ($ep in $EntryPaths) {
        $bw.Write([int64]0) # offset
        $bw.Write([int64]1) # size
        $bw.Write([int64]0) # compressedSize
        $bw.Write([byte]1)  # type
        $bw.Write($ep)
    }
    $bw.Write([int64]$headerOffset)
    $sig = [byte[]]@(
        0x8b, 0x12, 0x02, 0xb9, 0x6a, 0x61, 0x20, 0x38,
        0x72, 0x7b, 0x93, 0x02, 0x14, 0xd7, 0xa0, 0x32,
        0x13, 0xf5, 0xbb, 0x92, 0x58, 0x25, 0x52, 0x13,
        0x03, 0xf2, 0x73, 0x7c, 0x47, 0x38, 0x02, 0x10
    )
    $bw.Write($sig)
    $bw.Flush()
    [IO.File]::WriteAllBytes($DestPath, $ms.ToArray()) # Synthetic binary fixture.
    $bw.Dispose(); $ms.Dispose()
}

function Copy-PinnedBindings([string]$Root) {
    $cache = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
    $net10Dir = Join-Path $Root 'lib\net10'
    $net48Dir = Join-Path $Root 'lib\net48'
    [void](New-FileDoDirectory -Path @($net10Dir, $net48Dir))
    $sources = @(
        @{ Src = (Join-Path $cache "libvlcsharp\$($policy.libVlcSharpVersion)\lib\net8.0\LibVLCSharp.dll"); Dst = (Join-Path $net10Dir 'LibVLCSharp.dll') }
        @{ Src = (Join-Path $cache "libvlcsharp.winforms\$($policy.libVlcSharpVersion)\lib\net6.0-windows7.0\LibVLCSharp.WinForms.dll"); Dst = (Join-Path $net10Dir 'LibVLCSharp.WinForms.dll') }
        @{ Src = (Join-Path $repo "packages\LibVLCSharp.$($policy.libVlcSharpVersion)\lib\net471\LibVLCSharp.dll"); Dst = (Join-Path $net48Dir 'LibVLCSharp.dll') }
        @{ Src = (Join-Path $repo "packages\LibVLCSharp.WinForms.$($policy.libVlcSharpVersion)\lib\net40\LibVLCSharp.WinForms.dll"); Dst = (Join-Path $net48Dir 'LibVLCSharp.WinForms.dll') }
    )
    foreach ($s in $sources) {
        if (Test-FileDoPath -Path $s.Src -PathType Leaf) {
            Copy-FileDoItem -Source $s.Src -Destination $s.Dst -Replace -Permanent
        } else {
            [void](Write-FileDoText -Path $s.Dst -Text 'fixture' -Replace)
        }
    }
}

try {
    # Compile two real PE .NET Framework executables: one clean, one embedding FmsPayloadmanaged/LibVLCSharp.dll
    $csPath = Join-Path $work 'stub.cs'
    [void](Write-FileDoText -Path $csPath -Text "class P { static void Main() { } }`n" -Replace)
    $dummyRes = Join-Path $work 'dummy.bin'
    [void](Write-FileDoText -Path $dummyRes -Text 'res' -Replace)
    $cleanX86 = Join-Path $work 'clean_x86.exe'
    $badX86   = Join-Path $work 'bad_x86.exe'
    & $csc /nologo /target:exe "/out:$cleanX86" $csPath | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'csc failed for clean_x86.exe' }
    & $csc /nologo /target:exe "/out:$badX86" "/resource:$dummyRes,FmsPayloadmanaged/LibVLCSharp.dll" $csPath | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'csc failed for bad_x86.exe' }

    # 1. Policy check passes on real repo
    Expect-Exit 'policy-check-repo' 0 { pwsh -NoProfile -File $gateScript -CheckPolicyOnly }

    # 2. Build a dirty stage with excluded plugins + lua/, prune it, then verify PASS
    $stage = Join-Path $work 'stage-clean'
    [void](New-FileDoDirectory -Path $stage)
    New-FakeSingleFileExe -DestPath (Join-Path $stage 'FastMediaSorter_LITE.exe') -EntryPaths @('FastMediaSorter_LITE.dll', 'System.Private.CoreLib.dll')
    Copy-FileDoItem -Source $cleanX86 -Destination (Join-Path $stage 'FastMediaSorter_x86.exe') -Replace -Permanent
    Copy-PinnedBindings -Root $stage
    Copy-FileDoItem -Source $noticesSrc -Destination (Join-Path $stage 'THIRD-PARTY-NOTICES.txt') -Replace -Permanent
    foreach ($arch in @('win-x64', 'win-x86')) {
        $kept = Join-Path $stage "libvlc\$arch\plugins\video_filter\libdeinterlace_plugin.dll"
        [void](New-FileDoDirectory -Path (Split-Path $kept -Parent))
        [void](Write-FileDoText -Path $kept -Text 'kept' -Replace)
        foreach ($ex in @($policy.excludedPlugins)) {
            $p = Join-Path $stage ("libvlc\$arch\" + ($ex -replace '/', '\'))
            [void](New-FileDoDirectory -Path (Split-Path $p -Parent))
            [void](Write-FileDoText -Path $p -Text 'gpl' -Replace)
        }
        $luaFile = Join-Path $stage "libvlc\$arch\lua\playlist\youtube.luac"
        [void](New-FileDoDirectory -Path (Split-Path $luaFile -Parent))
        [void](Write-FileDoText -Path $luaFile -Text 'gpl-lua' -Replace)
    }

    # Before prune -> FAIL (exit 1)
    Expect-Exit 'unpruned-stage-fails' 1 { pwsh -NoProfile -File $gateScript -Path $stage }

    # Run prune helper -> PASS (exit 0) and retained plugin survives
    & pwsh -NoProfile -File $pruneScript -RootDir $stage -Quiet
    if ($LASTEXITCODE -ne 0) { $failures.Add("Remove-ExcludedLibVlcPlugins exited $LASTEXITCODE") }
    if (-not (Test-FileDoPath -Path (Join-Path $stage 'libvlc\win-x64\plugins\video_filter\libdeinterlace_plugin.dll') -PathType Leaf)) {
        $failures.Add('Remove-ExcludedLibVlcPlugins deleted retained libdeinterlace_plugin.dll')
    }
    Expect-Exit 'pruned-stage-passes' 0 { pwsh -NoProfile -File $gateScript -Path $stage }

    # 3. Negative: single-file exe bundling LibVLCSharp.dll -> FAIL
    $badBundle = Join-Path $work 'stage-bundled-net10'
    Copy-FileDoItem -Source $stage -Destination $badBundle -Replace -Permanent
    New-FakeSingleFileExe -DestPath (Join-Path $badBundle 'FastMediaSorter_LITE.exe') -EntryPaths @('FastMediaSorter_LITE.dll', 'LibVLCSharp.dll')
    Expect-Exit 'bundled-net10-fails' 1 { pwsh -NoProfile -File $gateScript -Path $badBundle }

    # 4. Negative: net48 exe embedding FmsPayloadmanaged/LibVLCSharp.dll -> FAIL
    $badEmbed = Join-Path $work 'stage-embedded-net48'
    Copy-FileDoItem -Source $stage -Destination $badEmbed -Replace -Permanent
    Copy-FileDoItem -Source $badX86 -Destination (Join-Path $badEmbed 'FastMediaSorter_x86.exe') -Replace -Permanent
    Expect-Exit 'embedded-net48-fails' 1 { pwsh -NoProfile -File $gateScript -Path $badEmbed }

    # 5. Negative: stray root LibVLCSharp.dll -> FAIL
    $badRoot = Join-Path $work 'stage-stray-root'
    Copy-FileDoItem -Source $stage -Destination $badRoot -Replace -Permanent
    [void](Write-FileDoText -Path (Join-Path $badRoot 'LibVLCSharp.dll') -Text 'stray' -Replace)
    Expect-Exit 'stray-root-dll-fails' 1 { pwsh -NoProfile -File $gateScript -Path $badRoot }

    # 6. Positive: Manager-only stage with no libvlc or LibVLCSharp -> PASS
    $mgr = Join-Path $work 'stage-manager'
    [void](New-FileDoDirectory -Path $mgr)
    [void](Write-FileDoText -Path (Join-Path $mgr 'FastMediaSorterCompanion.exe') -Text 'mgr' -Replace)
    Expect-Exit 'manager-only-passes' 0 { pwsh -NoProfile -File $gateScript -Path $mgr }

    # 7. Shared-runtime viewer layout: native launcher + clean app\FastMediaSorter_LITE.dll -> PASS; stray app\LibVLCSharp.dll -> FAIL
    $sharedOk = Join-Path $work 'stage-shared-ok'
    Copy-FileDoItem -Source $stage -Destination $sharedOk -Replace -Permanent
    [void](Write-FileDoText -Path (Join-Path $sharedOk 'FastMediaSorter_LITE.exe') -Text 'native-launcher-stub' -Replace)
    $sharedApp = Join-Path $sharedOk 'app'
    [void](New-FileDoDirectory -Path $sharedApp)
    $sharedDll = Join-Path $sharedApp 'FastMediaSorter_LITE.dll'
    & $csc /nologo /target:library "/out:$sharedDll" $csPath | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'csc failed for shared FastMediaSorter_LITE.dll' }
    Expect-Exit 'shared-runtime-passes' 0 { pwsh -NoProfile -File $gateScript -Path $sharedOk }

    $badAppDll = Join-Path $work 'stage-stray-app-dll'
    Copy-FileDoItem -Source $sharedOk -Destination $badAppDll -Replace -Permanent
    [void](Write-FileDoText -Path (Join-Path $badAppDll 'app\LibVLCSharp.dll') -Text 'stray' -Replace)
    Expect-Exit 'stray-app-dll-fails' 1 { pwsh -NoProfile -File $gateScript -Path $badAppDll }
} finally {
    Remove-FileDoItem -Path $work -Permanent -IgnoreErrors
}

if ($failures.Count) {
    foreach ($f in $failures) { Write-Host "  FAIL  $f" -ForegroundColor Red }
    Exit-Verdict $check 1 "$($failures.Count) fixture failure(s)"
}
Exit-Verdict $check 0 'all 9 positive and negative LibVLC compliance fixtures passed'
