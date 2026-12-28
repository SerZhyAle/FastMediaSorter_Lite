<#
.SYNOPSIS
    Runs the Sza.FileEngineKit previous-release sample consumer binary-swap check (FMSWIN-1389).

.DESCRIPTION
    Implements the sample-consumer binary-swap proof required by rules/SHARED_LIBRARIES.md section 5:
    resolves the previous Sza.FileEngineKit release from dist\nuget\ using scripts/lib/KitLibraryGate.ps1,
    compiles tests/FileEngineKit.SampleHost (a UI-free consumer referencing only the Sza.FileEngineKit
    NuGet package) against that previous release in an isolated package cache, swaps in the newly built
    Sza.FileEngineKit.dll binary (extracted from -NewPackageNupkg / dist\nuget\ or passed via
    -NewBinaryPath / src\FileEngineKit\bin\<Configuration>\<TargetFramework>\), runs the consumer
    offline, checks the loaded assembly version matches when running the current version, and asserts
    exit 0.

.NOTES
    Exit codes:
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
    [string]$TargetFramework = 'net10.0-windows',
    [int]$TimeoutSeconds = 60,
    [switch]$KeepWorkDir
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\KitPackImmutability.ps1')
. (Join-Path $PSScriptRoot 'lib\KitLibraryGate.ps1')
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }

trap {
    Write-Host "  $($_.Exception.Message)"
    Write-Host 'Run-FileEngineKitSample: COULD NOT VERIFY (the runner itself failed)'
    exit 2
}

$Root = [IO.Path]::GetFullPath($Root)
$kitProject = Join-Path $Root 'src\FileEngineKit\Sza.FileEngineKit.vbproj'
$sampleProject = Join-Path $Root 'tests\FileEngineKit.SampleHost\FileEngineKit.SampleHost.vbproj'
$feed = Join-Path $Root 'dist\nuget'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host 'Run-FileEngineKitSample: COULD NOT VERIFY (dotnet is not on PATH)'
    exit 2
}
if (-not (Test-FileDoPath -Path $kitProject -PathType Leaf)) {
    Write-Host 'Run-FileEngineKitSample: COULD NOT VERIFY (src/FileEngineKit/Sza.FileEngineKit.vbproj is missing)'
    exit 2
}
if (-not (Test-FileDoPath -Path $sampleProject -PathType Leaf)) {
    Write-Host 'Run-FileEngineKitSample: COULD NOT VERIFY (tests/FileEngineKit.SampleHost/FileEngineKit.SampleHost.vbproj is missing)'
    exit 2
}

$currentVersion = ([xml](Read-FileDoText -Path $kitProject)).Project.PropertyGroup |
    ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1
if (-not $currentVersion) {
    Write-Host 'Run-FileEngineKitSample: COULD NOT VERIFY (Sza.FileEngineKit.vbproj declares no Version)'
    exit 2
}
$nugetCurrentVersion = Get-NuGetVersion $currentVersion

$baselineRes = Resolve-KitBaselinePackage -FeedDir $feed -PackageId 'Sza.FileEngineKit' `
    -CurrentVersion $currentVersion -PreferredVersion $BaselineVersion `
    -RequireBaseline -ScriptLabel 'Run-FileEngineKitSample'
if (-not $baselineRes.Ok -or -not $baselineRes.Found) {
    Write-Host "Run-FileEngineKitSample: COULD NOT VERIFY ($($baselineRes.Error))"
    exit 2
}

$newBinaryPaths = @()
$selectedNupkg = ''
$expectVersion = $currentVersion
if ($NewBinaryPath) {
    $binFull = [IO.Path]::GetFullPath($NewBinaryPath)
    if (-not (Test-FileDoPath -Path $binFull -PathType Leaf)) {
        Write-Host "Run-FileEngineKitSample: COULD NOT VERIFY (new binary not found: $binFull)"
        exit 2
    }
    $newBinaryPaths = @($binFull)
    $expectVersion = ''
} elseif ($NewPackageNupkg) {
    $pkgFull = [IO.Path]::GetFullPath($NewPackageNupkg)
    if (-not (Test-FileDoPath -Path $pkgFull -PathType Leaf)) {
        Write-Host "Run-FileEngineKitSample: COULD NOT VERIFY (new package not found: $pkgFull)"
        exit 2
    }
    $selectedNupkg = $pkgFull
    $expectVersion = ''
} else {
    $feedCurrentNupkg = Join-Path $feed "Sza.FileEngineKit.$nugetCurrentVersion.nupkg"
    $builtDll = Join-Path $Root "src\FileEngineKit\bin\$Configuration\$TargetFramework\Sza.FileEngineKit.dll"
    if (Test-FileDoPath -Path $feedCurrentNupkg -PathType Leaf) {
        $selectedNupkg = $feedCurrentNupkg
    } elseif (Test-FileDoPath -Path $builtDll -PathType Leaf) {
        $newBinaryPaths = @($builtDll)
    } else {
        Write-Host "Run-FileEngineKitSample: COULD NOT VERIFY (neither $feedCurrentNupkg nor $builtDll exists)"
        exit 2
    }
}

$consumerArgs = @()
if ($expectVersion) {
    $consumerArgs = @('--expect-version', $expectVersion)
}

$swapWork = Join-Path $Root ("temp\fileenginekit-sample-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
$swapRes = Invoke-KitConsumerBinarySwap `
    -ConsumerProject $sampleProject `
    -BaselineNupkg $baselineRes.Path `
    -BaselineVersion $baselineRes.Version `
    -PackageId 'Sza.FileEngineKit' `
    -NewBinaryPaths $newBinaryPaths `
    -NewPackageNupkg $selectedNupkg `
    -TargetFramework $TargetFramework `
    -Configuration $Configuration `
    -ConsumerArgs $consumerArgs `
    -WorkDir $swapWork `
    -TimeoutSeconds $TimeoutSeconds `
    -IsolatedFeedOnly `
    -KeepWorkDir:$KeepWorkDir `
    -ScriptLabel 'Run-FileEngineKitSample'

if (-not $KeepWorkDir -and (Test-FileDoPath -Path $swapWork)) {
    Remove-FileDoItem -Path $swapWork -Permanent -IgnoreErrors
}

if (-not $swapRes.Ok) {
    if ($swapRes.Output) {
        Write-Host $swapRes.Output
    }
    if ($swapRes.ExitCode -eq 2) {
        Write-Host "Run-FileEngineKitSample: COULD NOT VERIFY ($($swapRes.Error))"
        exit 2
    }
    Write-Host "Run-FileEngineKitSample: FAIL ($($swapRes.Error))"
    exit 1
}

if ($swapRes.Output) {
    Write-Host $swapRes.Output
}
$newLabel = if ($selectedNupkg) { [IO.Path]::GetFileName($selectedNupkg) } else { [IO.Path]::GetFileName($newBinaryPaths[0]) }
Write-Host "Run-FileEngineKitSample: PASS (compiled against Sza.FileEngineKit $($baselineRes.Version), swapped $newLabel, exit 0)"
exit 0
