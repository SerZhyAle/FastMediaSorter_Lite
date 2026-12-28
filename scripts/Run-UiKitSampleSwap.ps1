<#
.SYNOPSIS
    Runs the Sza.UiKit previous-release sample consumer binary-swap check (FMSWIN-1392).

.DESCRIPTION
    Implements the sample-consumer binary-swap proof required by rules/SHARED_LIBRARIES.md section 5:
    resolves the previous Sza.UiKit release from dist\nuget\ using scripts/lib/KitLibraryGate.ps1,
    compiles tests/UiKit.SampleHost (a headless WPF consumer referencing only the Sza.UiKit NuGet
    package and tests/UiKit.NativeConsumer, with zero source reference to src/UiKit) against that
    previous release in an isolated package cache, swaps in the newly built Sza.UiKit.dll binary
    (extracted from -NewPackageNupkg / dist\nuget\ or passed via -NewBinaryPath /
    src\UiKit\bin\<Configuration>\net10.0-windows\), runs headless offscreen instantiation without
    showing any window, verifies the loaded assembly version matches when running the current
    version, and asserts exit 0.

.NOTES
    Exit codes (CHECK-VERDICT):
      0 - sample compiled against previous release, swapped in new binary, and exited 0;
      1 - baseline resolution, build, binary swap, or consumer execution failed;
      2 - could not verify (missing project, dotnet, feed package, or built DLL).
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$Configuration = 'Release',
    [string]$BaselineVersion = '',
    [string]$NewPackageNupkg = '',
    [string]$NewBinaryPath = '',
    [int]$TimeoutSeconds = 60,
    [switch]$KeepWorkDir
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\KitPackImmutability.ps1')
. (Join-Path $PSScriptRoot 'lib\KitLibraryGate.ps1')
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'Run-UiKitSampleSwap' 2 'the runner itself failed'
}

$Root = [IO.Path]::GetFullPath($Root)
$kitProject = Join-Path $Root 'src\UiKit\Sza.UiKit.vbproj'
$sampleProject = Join-Path $Root 'tests\UiKit.SampleHost\UiKit.SampleHost.vbproj'
$feed = Join-Path $Root 'dist\nuget'

Write-Subject 'Run-UiKitSampleSwap' "previous-release sample consumer binary-swap check for Sza.UiKit; $(Get-TreeLabel $Root)"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Exit-Verdict 'Run-UiKitSampleSwap' 2 'dotnet is not on PATH'
}
if (-not (Test-FileDoPath -Path $kitProject -PathType Leaf)) {
    Exit-Verdict 'Run-UiKitSampleSwap' 2 'src/UiKit/Sza.UiKit.vbproj is missing'
}
if (-not (Test-FileDoPath -Path $sampleProject -PathType Leaf)) {
    Exit-Verdict 'Run-UiKitSampleSwap' 2 'tests/UiKit.SampleHost/UiKit.SampleHost.vbproj is missing'
}

$currentVersion = ([xml](Read-FileDoText -Path $kitProject)).Project.PropertyGroup |
    ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1
if (-not $currentVersion) {
    Exit-Verdict 'Run-UiKitSampleSwap' 2 'src/UiKit/Sza.UiKit.vbproj declares no Version'
}
$nugetCurrentVersion = Get-NuGetVersion $currentVersion

$baselineRes = Resolve-KitBaselinePackage -FeedDir $feed -PackageId 'Sza.UiKit' `
    -CurrentVersion $currentVersion -PreferredVersion $BaselineVersion `
    -RequireBaseline -ScriptLabel 'Run-UiKitSampleSwap'
if (-not $baselineRes.Ok -or -not $baselineRes.Found) {
    Exit-Verdict 'Run-UiKitSampleSwap' 2 $baselineRes.Error
}

$newBinaryPaths = @()
$selectedNupkg = ''
$expectVersion = $currentVersion
if ($NewBinaryPath) {
    $binFull = [IO.Path]::GetFullPath($NewBinaryPath)
    if (-not (Test-FileDoPath -Path $binFull -PathType Leaf)) {
        Exit-Verdict 'Run-UiKitSampleSwap' 2 "new binary not found: $binFull"
    }
    $newBinaryPaths = @($binFull)
    $expectVersion = ''
} elseif ($NewPackageNupkg) {
    $pkgFull = [IO.Path]::GetFullPath($NewPackageNupkg)
    if (-not (Test-FileDoPath -Path $pkgFull -PathType Leaf)) {
        Exit-Verdict 'Run-UiKitSampleSwap' 2 "new package not found: $pkgFull"
    }
    $selectedNupkg = $pkgFull
    $expectVersion = ''
} else {
    $feedCurrentNupkg = Join-Path $feed "Sza.UiKit.$nugetCurrentVersion.nupkg"
    $builtDll = Join-Path $Root "src\UiKit\bin\$Configuration\net10.0-windows\Sza.UiKit.dll"
    if (Test-FileDoPath -Path $feedCurrentNupkg -PathType Leaf) {
        $selectedNupkg = $feedCurrentNupkg
    } elseif (Test-FileDoPath -Path $builtDll -PathType Leaf) {
        $newBinaryPaths = @($builtDll)
    } else {
        Exit-Verdict 'Run-UiKitSampleSwap' 2 "neither $feedCurrentNupkg nor $builtDll exists"
    }
}

$consumerArgs = @()
if ($expectVersion) {
    $consumerArgs = @('--expect-version', $expectVersion)
}

$swapWork = Join-Path $Root ("temp\uikit-sample-swap-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
# Omit -TargetFramework: UiKit.SampleHost builds net10.0-windows10.0.19041 while Sza.UiKit ships a single lib/net10.0-windows7.0 DLL.
$swapRes = Invoke-KitConsumerBinarySwap `
    -ConsumerProject $sampleProject `
    -BaselineNupkg $baselineRes.Path `
    -BaselineVersion $baselineRes.Version `
    -PackageId 'Sza.UiKit' `
    -NewBinaryPaths $newBinaryPaths `
    -NewPackageNupkg $selectedNupkg `
    -Configuration $Configuration `
    -ConsumerArgs $consumerArgs `
    -WorkDir $swapWork `
    -TimeoutSeconds $TimeoutSeconds `
    -KeepWorkDir:$KeepWorkDir `
    -ScriptLabel 'Run-UiKitSampleSwap'

if (-not $KeepWorkDir -and (Test-FileDoPath -Path $swapWork)) {
    Remove-FileDoItem -Path $swapWork -Permanent -IgnoreErrors
}

if (-not $swapRes.Ok) {
    if ($swapRes.Output) {
        Write-Host $swapRes.Output
    }
    if ($swapRes.ExitCode -eq 2) {
        Exit-Verdict 'Run-UiKitSampleSwap' 2 $swapRes.Error
    }
    Exit-Verdict 'Run-UiKitSampleSwap' 1 $swapRes.Error
}

if ($swapRes.Output) {
    Write-Host $swapRes.Output
}
$newLabel = if ($selectedNupkg) { [IO.Path]::GetFileName($selectedNupkg) } else { [IO.Path]::GetFileName($newBinaryPaths[0]) }
Exit-Verdict 'Run-UiKitSampleSwap' 0 "compiled against Sza.UiKit $($baselineRes.Version), swapped $newLabel, offscreen exit 0"
