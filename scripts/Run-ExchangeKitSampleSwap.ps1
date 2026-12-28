<#
.SYNOPSIS
    Runs the Sza.ExchangeKit previous-release sample consumer binary-swap check (FMSWIN-1393).

.DESCRIPTION
    Implements the sample-consumer binary-swap proof required by rules/SHARED_LIBRARIES.md section 5:
    resolves the previous Sza.ExchangeKit release from dist\nuget\ using scripts/lib/KitLibraryGate.ps1,
    compiles tests/ExchangeKit.SampleHost (which references only the Sza.ExchangeKit NuGet package and
    SSH.NET) against that previous release in an isolated package cache, swaps in the newly built
    Sza.ExchangeKit.dll binary (extracted from -NewPackageNupkg / dist\nuget\ or passed via
    -NewBinaryPath / src\ExchangeKit\bin\<Configuration>\net10.0-windows\), executes --offline-smoke
    (Drive config checks, FMSEXCH1 parsing, FILES v2 manifest decoding, dormant client check, and
    loaded assembly version check), cleans up its temporary registry key and folder, and asserts exit 0.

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
    Exit-Verdict 'Run-ExchangeKitSampleSwap' 2 'the runner itself failed'
}

$Root = [IO.Path]::GetFullPath($Root)
$kitProject = Join-Path $Root 'src\ExchangeKit\Sza.ExchangeKit.vbproj'
$sampleProject = Join-Path $Root 'tests\ExchangeKit.SampleHost\ExchangeKit.SampleHost.vbproj'
$feed = Join-Path $Root 'dist\nuget'

Write-Subject 'Run-ExchangeKitSampleSwap' "previous-release sample consumer binary-swap check for Sza.ExchangeKit; $(Get-TreeLabel $Root)"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Exit-Verdict 'Run-ExchangeKitSampleSwap' 2 'dotnet is not on PATH'
}
if (-not (Test-FileDoPath -Path $kitProject -PathType Leaf)) {
    Exit-Verdict 'Run-ExchangeKitSampleSwap' 2 'src/ExchangeKit/Sza.ExchangeKit.vbproj is missing'
}
if (-not (Test-FileDoPath -Path $sampleProject -PathType Leaf)) {
    Exit-Verdict 'Run-ExchangeKitSampleSwap' 2 'tests/ExchangeKit.SampleHost/ExchangeKit.SampleHost.vbproj is missing'
}

$currentVersion = ([xml](Read-FileDoText -Path $kitProject)).Project.PropertyGroup |
    ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1
if (-not $currentVersion) {
    Exit-Verdict 'Run-ExchangeKitSampleSwap' 2 'src/ExchangeKit/Sza.ExchangeKit.vbproj declares no Version'
}
$nugetCurrentVersion = Get-NuGetVersion $currentVersion

$baselineRes = Resolve-KitBaselinePackage -FeedDir $feed -PackageId 'Sza.ExchangeKit' `
    -CurrentVersion $currentVersion -PreferredVersion $BaselineVersion `
    -RequireBaseline -ScriptLabel 'Run-ExchangeKitSampleSwap'
if (-not $baselineRes.Ok -or -not $baselineRes.Found) {
    Exit-Verdict 'Run-ExchangeKitSampleSwap' 2 $baselineRes.Error
}

$newBinaryPaths = @()
$selectedNupkg = ''
$expectVersion = $currentVersion
if ($NewBinaryPath) {
    $binFull = [IO.Path]::GetFullPath($NewBinaryPath)
    if (-not (Test-FileDoPath -Path $binFull -PathType Leaf)) {
        Exit-Verdict 'Run-ExchangeKitSampleSwap' 2 "new binary not found: $binFull"
    }
    $newBinaryPaths = @($binFull)
    $expectVersion = ''
} elseif ($NewPackageNupkg) {
    $pkgFull = [IO.Path]::GetFullPath($NewPackageNupkg)
    if (-not (Test-FileDoPath -Path $pkgFull -PathType Leaf)) {
        Exit-Verdict 'Run-ExchangeKitSampleSwap' 2 "new package not found: $pkgFull"
    }
    $selectedNupkg = $pkgFull
    $expectVersion = ''
} else {
    $feedCurrentNupkg = Join-Path $feed "Sza.ExchangeKit.$nugetCurrentVersion.nupkg"
    $builtDll = Join-Path $Root "src\ExchangeKit\bin\$Configuration\net10.0-windows\Sza.ExchangeKit.dll"
    if (Test-FileDoPath -Path $feedCurrentNupkg -PathType Leaf) {
        $selectedNupkg = $feedCurrentNupkg
    } elseif (Test-FileDoPath -Path $builtDll -PathType Leaf) {
        $newBinaryPaths = @($builtDll)
    } else {
        Exit-Verdict 'Run-ExchangeKitSampleSwap' 2 "neither $feedCurrentNupkg nor $builtDll exists"
    }
}

$runId = [guid]::NewGuid().ToString('N').Substring(0, 8)
$swapWork = Join-Path $Root "temp\exchangekit-sample-swap-$runId"
$extractScratch = Join-Path $swapWork 'extract-deps'
$registryKey = "Software\SZA\ExchangeKitSampleSwap-$runId"
$secretsDir = Join-Path $swapWork 'secrets'
$consumerArgs = @('--offline-smoke', $registryKey, $secretsDir)
if ($expectVersion) {
    $consumerArgs += @('--expect-version', $expectVersion)
}

try {
    [void](New-FileDoDirectory -Path @($swapWork, $extractScratch))
    $newBinaryList = [Collections.Generic.List[string]]::new()
    if ($selectedNupkg) {
        $mainBins = Resolve-KitNewBinaries -NewPackageNupkg $selectedNupkg -TargetFramework 'net10.0-windows' `
            -ScratchDir (Join-Path $extractScratch 'main')
        if (-not $mainBins.Ok) {
            Exit-Verdict 'Run-ExchangeKitSampleSwap' 2 $mainBins.Error
        }
        foreach ($b in $mainBins.Binaries) { $newBinaryList.Add($b) }
    } else {
        foreach ($b in $newBinaryPaths) { $newBinaryList.Add($b) }
    }

    # FMSWIN-1357: layered Sza.ExchangeKit forwards moved public types to Sza.ExchangeKit.Core,
    # which in turn depends on Sza.AtomicFile. When compiled against a pre-split baseline, swap/add
    # those dependency DLLs and register them in ExchangeKit.SampleHost.deps.json.
    $depSpecs = @(
        @{ Id = 'Sza.ExchangeKit.Core'; Proj = 'src\ExchangeKitCore\Sza.ExchangeKit.Core.vbproj'; FeedDir = $feed; Tfm = 'net10.0-windows' }
        @{ Id = 'Sza.AtomicFile'; Proj = ''; FeedDir = (Join-Path $Root 'packages\atomicfile'); Tfm = 'net10.0-windows' }
    )
    $depMeta = [Collections.Generic.List[object]]::new()
    $addedDeps = [Collections.Generic.List[string]]::new()
    $coreProjPath = Join-Path $Root 'src\ExchangeKitCore\Sza.ExchangeKit.Core.vbproj'
    $atomicVer = ''
    if (Test-FileDoPath -Path $coreProjPath -PathType Leaf) {
        $coreXml = [xml](Read-FileDoText -Path $coreProjPath)
        $atomicRef = @($coreXml.GetElementsByTagName('PackageReference') | Where-Object { $_.GetAttribute('Include') -ceq 'Sza.AtomicFile' } | Select-Object -First 1)
        if ($atomicRef.Count -gt 0) { $atomicVer = $atomicRef[0].GetAttribute('Version') }
    }
    foreach ($dep in $depSpecs) {
        $depVer = ''
        if ($dep.Proj) {
            $depProjPath = Join-Path $Root $dep.Proj
            if (Test-FileDoPath -Path $depProjPath -PathType Leaf) {
                $depVer = ([xml](Read-FileDoText -Path $depProjPath)).Project.PropertyGroup |
                    ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1
            }
        } elseif ($dep.Id -ceq 'Sza.AtomicFile') {
            $depVer = $atomicVer
        }
        if (-not $depVer) { continue }
        $depNuGetVer = Get-NuGetVersion $depVer
        $depNupkg = Join-Path $dep.FeedDir "$($dep.Id).$depNuGetVer.nupkg"
        $depBuiltDll = if ($dep.Proj) { Join-Path (Split-Path (Join-Path $Root $dep.Proj) -Parent) "bin\$Configuration\$($dep.Tfm)\$($dep.Id).dll" } else { '' }
        if (Test-FileDoPath -Path $depNupkg -PathType Leaf) {
            $depBins = Resolve-KitNewBinaries -NewPackageNupkg $depNupkg -TargetFramework $dep.Tfm `
                -ScratchDir (Join-Path $extractScratch $dep.Id)
            if (-not $depBins.Ok) {
                Exit-Verdict 'Run-ExchangeKitSampleSwap' 2 $depBins.Error
            }
            foreach ($b in $depBins.Binaries) {
                $newBinaryList.Add($b)
                $depMeta.Add([pscustomobject]@{ Id = $dep.Id; Version = $depNuGetVer; FileName = [IO.Path]::GetFileName($b) })
            }
            $addedDeps.Add("$($dep.Id) $depNuGetVer")
        } elseif ($depBuiltDll -and (Test-FileDoPath -Path $depBuiltDll -PathType Leaf)) {
            $newBinaryList.Add($depBuiltDll)
            $depMeta.Add([pscustomobject]@{ Id = $dep.Id; Version = $depNuGetVer; FileName = [IO.Path]::GetFileName($depBuiltDll) })
            $addedDeps.Add("$($dep.Id) (bin)")
        }
    }

    $workFull = Join-Path $swapWork 'swap'
    $baselineFeed = Join-Path $workFull 'baseline-feed'
    $packagesDir = Join-Path $workFull 'packages'
    $outDir = Join-Path $workFull 'out'
    [void](New-FileDoDirectory -Path @($workFull, $baselineFeed, $packagesDir, $outDir))

    Copy-FileDoItem -Source $baselineRes.Path -Destination (Join-Path $baselineFeed ([IO.Path]::GetFileName($baselineRes.Path))) -Replace -Permanent
    # FMSWIN-1437: layered baselines (26.1228.1112+) depend on Sza.ExchangeKit.Core and transitively Sza.AtomicFile from local feeds.
    foreach ($depFeedDir in @($feed, (Join-Path $Root 'packages\atomicfile'))) {
        if (-not (Test-FileDoPath -Path $depFeedDir -PathType Container)) { continue }
        foreach ($depPkg in @(Get-ChildItem -LiteralPath $depFeedDir -Filter 'Sza.*.nupkg' -File -ErrorAction SilentlyContinue)) {
            if ($depPkg.Name -like 'Sza.ExchangeKit.Core.*.nupkg' -or $depPkg.Name -like 'Sza.AtomicFile.*.nupkg') {
                Copy-FileDoItem -Source $depPkg.FullName -Destination (Join-Path $baselineFeed $depPkg.Name) -Replace -Permanent
            }
        }
    }
    $overrideTargets = New-KitBaselineOverrideTargets -OutputPath (Join-Path $workFull 'baseline-override.targets') `
        -PackageId 'Sza.ExchangeKit' -BaselineVersion $baselineRes.Version
    # Omit -RepoNuGetConfigPath so SSH.NET and ZXing.Net resolve from nuget.org while Sza.ExchangeKit
    # resolves strictly from kit-baseline.
    $nugetCfg = New-KitBaselineNuGetConfig -OutputPath (Join-Path $workFull 'nuget.config') `
        -BaselineFeedDir $baselineFeed -PackageId 'Sza.ExchangeKit'

    $prevEap = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $buildOut = & dotnet build $sampleProject -c $Configuration -o $outDir --configfile $nugetCfg `
            "-p:RestorePackagesPath=$packagesDir" "-p:CustomBeforeMicrosoftCommonTargets=$overrideTargets" `
            --nologo -v q 2>&1
        $buildExit = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prevEap
    }
    if ($buildExit -ne 0) {
        $swapRes = [pscustomobject]@{
            Ok       = $false
            ExitCode = 1
            Output   = (@($buildOut | ForEach-Object { "$_" }) -join "`n")
            Error    = "consumer build against baseline Sza.ExchangeKit $($baselineRes.Version) failed (exit $buildExit)"
        }
    } else {
        $binSwap = Swap-KitConsumerBinaries -OutputDir $outDir -NewBinaryPaths $newBinaryList.ToArray() -AllowAddMissing
        if (-not $binSwap.Ok) {
            $swapRes = [pscustomobject]@{
                Ok       = $false
                ExitCode = 1
                Output   = ''
                Error    = ($binSwap.Errors -join '; ')
            }
        } else {
            $depsPath = Join-Path $outDir 'ExchangeKit.SampleHost.deps.json'
            if (Test-FileDoPath -Path $depsPath -PathType Leaf) {
                $depsObj = (Read-FileDoText -Path $depsPath) | ConvertFrom-Json
                $targetProp = $depsObj.targets.PSObject.Properties | Select-Object -First 1
                if ($targetProp) {
                    $targetMap = $targetProp.Value
                    $changedDeps = $false
                    foreach ($dm in $depMeta) {
                        $existing = @($targetMap.PSObject.Properties | Where-Object { $_.Name -like "$($dm.Id)/*" })
                        if ($existing.Count -gt 0) { continue }
                        $key = "$($dm.Id)/$($dm.Version)"
                        $rtEntry = [pscustomobject]@{ ($dm.FileName) = [pscustomobject]@{} }
                        $targetEntry = [pscustomobject]@{ runtime = $rtEntry }
                        $targetMap | Add-Member -MemberType NoteProperty -Name $key -Value $targetEntry -Force
                        if (-not ($depsObj.libraries.PSObject.Properties.Name -contains $key)) {
                            $libEntry = [pscustomobject]@{ type = 'package'; serviceable = $false; sha512 = '' }
                            $depsObj.libraries | Add-Member -MemberType NoteProperty -Name $key -Value $libEntry -Force
                        }
                        $changedDeps = $true
                    }
                    if ($changedDeps) {
                        $depsJson = ($depsObj | ConvertTo-Json -Depth 20)
                        [void](Write-FileDoText -Path $depsPath -Text ($depsJson + "`n") -Encoding 'utf-8' -Replace)
                    }
                }
            }

            $exePath = Join-Path $outDir 'ExchangeKit.SampleHost.exe'
            if (-not (Test-FileDoPath -Path $exePath -PathType Leaf)) {
                $swapRes = [pscustomobject]@{
                    Ok       = $false
                    ExitCode = 1
                    Output   = ''
                    Error    = "consumer executable not found in '$outDir'"
                }
            } else {
                $argLine = ($consumerArgs | ForEach-Object {
                    if ($_ -match '[\s"]') { '"' + ($_.Replace('"', '\"')) + '"' } else { $_ }
                }) -join ' '
                $psi = New-Object Diagnostics.ProcessStartInfo
                $psi.FileName = $exePath
                $psi.Arguments = $argLine
                $psi.WorkingDirectory = $outDir
                $psi.UseShellExecute = $false
                $psi.RedirectStandardOutput = $true
                $psi.RedirectStandardError = $true

                $proc = [Diagnostics.Process]::Start($psi)
                $stdoutTask = $proc.StandardOutput.ReadToEndAsync()
                $stderrTask = $proc.StandardError.ReadToEndAsync()
                if (-not $proc.WaitForExit($TimeoutSeconds * 1000)) {
                    try { $proc.Kill() } catch { }
                    $swapRes = [pscustomobject]@{
                        Ok       = $false
                        ExitCode = 1
                        Output   = ''
                        Error    = "consumer timed out after ${TimeoutSeconds}s"
                    }
                } else {
                    $proc.WaitForExit()
                    $combined = ($stdoutTask.Result + "`n" + $stderrTask.Result).Trim()
                    $swapRes = [pscustomobject]@{
                        Ok       = ($proc.ExitCode -eq 0)
                        ExitCode = $proc.ExitCode
                        Output   = $combined
                        Error    = if ($proc.ExitCode -eq 0) { '' } else { "consumer exited with $($proc.ExitCode) after binary swap" }
                    }
                }
            }
        }
    }
} finally {
    # native: delete test HKCU subkey tree (registry provider)
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($registryKey, $false)
    if (-not $KeepWorkDir -and (Test-FileDoPath -Path $swapWork)) {
        Remove-FileDoItem -Path $swapWork -Permanent -IgnoreErrors
    }
}

if (-not $swapRes.Ok) {
    if ($swapRes.Output) {
        Write-Host $swapRes.Output
    }
    if ($swapRes.ExitCode -eq 2) {
        Exit-Verdict 'Run-ExchangeKitSampleSwap' 2 $swapRes.Error
    }
    Exit-Verdict 'Run-ExchangeKitSampleSwap' 1 $swapRes.Error
}

if ($swapRes.Output) {
    Write-Host $swapRes.Output
}
$newLabel = if ($selectedNupkg) { [IO.Path]::GetFileName($selectedNupkg) } else { [IO.Path]::GetFileName($newBinaryPaths[0]) }
$depNote = if ($addedDeps.Count -gt 0) { " + " + ($addedDeps -join ', ') } else { '' }
Exit-Verdict 'Run-ExchangeKitSampleSwap' 0 "compiled against Sza.ExchangeKit $($baselineRes.Version), swapped $newLabel$depNote, offline smoke exit 0"
