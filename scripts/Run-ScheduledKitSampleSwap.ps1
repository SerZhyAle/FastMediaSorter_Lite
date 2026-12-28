<#
.SYNOPSIS
    Runs the Sza.ScheduledKit previous-release sample consumer binary-swap check (FMSWIN-1395).

.DESCRIPTION
    Implements the sample-consumer binary-swap proof required by rules/SHARED_LIBRARIES.md section 5:
    resolves the previous Sza.ScheduledKit release from dist\nuget\ using scripts/lib/KitLibraryGate.ps1,
    compiles tests/ScheduledKit.SampleHost (which references only the Sza.ScheduledKit NuGet package)
    against that previous release in an isolated package cache (using the repo nuget.config so
    0.8.3's transitive Sza.ExchangeKit 0.8.0 and Sza.UiKit 0.19.0 restore from dist\nuget\ while
    baseline-override.targets pins Sza.ScheduledKit to the previous release), swaps in the newly
    built Sza.ScheduledKit.dll (plus any newly required transitive kit DLLs added since the baseline,
    such as Sza.FileEngineKit.dll, when running against the current version), runs the sample host
    in --quick mode against a disposable temp store, removes the temp work directory, and asserts
    exit 0.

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
    Exit-Verdict 'Run-ScheduledKitSampleSwap' 2 'the runner itself failed'
}

$Root = [IO.Path]::GetFullPath($Root)
$kitProject = Join-Path $Root 'src\ScheduledKit\Sza.ScheduledKit.vbproj'
$sampleProject = Join-Path $Root 'tests\ScheduledKit.SampleHost\ScheduledKit.SampleHost.vbproj'
$repoNuGetConfig = Join-Path $Root 'nuget.config'
$feed = Join-Path $Root 'dist\nuget'

Write-Subject 'Run-ScheduledKitSampleSwap' "previous-release sample consumer binary-swap check for Sza.ScheduledKit; $(Get-TreeLabel $Root)"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Exit-Verdict 'Run-ScheduledKitSampleSwap' 2 'dotnet is not on PATH'
}
if (-not (Test-FileDoPath -Path $kitProject -PathType Leaf)) {
    Exit-Verdict 'Run-ScheduledKitSampleSwap' 2 'src/ScheduledKit/Sza.ScheduledKit.vbproj is missing'
}
if (-not (Test-FileDoPath -Path $sampleProject -PathType Leaf)) {
    Exit-Verdict 'Run-ScheduledKitSampleSwap' 2 'tests/ScheduledKit.SampleHost/ScheduledKit.SampleHost.vbproj is missing'
}
if (-not (Test-FileDoPath -Path $repoNuGetConfig -PathType Leaf)) {
    Exit-Verdict 'Run-ScheduledKitSampleSwap' 2 'nuget.config is missing at repository root'
}

$currentVersion = ([xml](Read-FileDoText -Path $kitProject)).Project.PropertyGroup |
    ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1
if (-not $currentVersion) {
    Exit-Verdict 'Run-ScheduledKitSampleSwap' 2 'src/ScheduledKit/Sza.ScheduledKit.vbproj declares no Version'
}
$nugetCurrentVersion = Get-NuGetVersion $currentVersion

$baselineRes = Resolve-KitBaselinePackage -FeedDir $feed -PackageId 'Sza.ScheduledKit' `
    -CurrentVersion $currentVersion -PreferredVersion $BaselineVersion `
    -RequireBaseline -ScriptLabel 'Run-ScheduledKitSampleSwap'
if (-not $baselineRes.Ok -or -not $baselineRes.Found) {
    Exit-Verdict 'Run-ScheduledKitSampleSwap' 2 $baselineRes.Error
}

$runId = [guid]::NewGuid().ToString('N').Substring(0, 8)
$swapWork = Join-Path $Root "temp\scheduledkit-sample-swap-$runId"
$extractScratch = Join-Path $swapWork 'extract-deps'
$storeWork = Join-Path $swapWork 'sample-work'
[void](New-FileDoDirectory -Path @($swapWork, $extractScratch, $storeWork))

try {
    $newBinaryList = [Collections.Generic.List[string]]::new()
    $selectedNupkg = ''
    if ($NewBinaryPath) {
        $binFull = [IO.Path]::GetFullPath($NewBinaryPath)
        if (-not (Test-FileDoPath -Path $binFull -PathType Leaf)) {
            Exit-Verdict 'Run-ScheduledKitSampleSwap' 2 "new binary not found: $binFull"
        }
        $newBinaryList.Add($binFull)
    } elseif ($NewPackageNupkg) {
        $pkgFull = [IO.Path]::GetFullPath($NewPackageNupkg)
        if (-not (Test-FileDoPath -Path $pkgFull -PathType Leaf)) {
            Exit-Verdict 'Run-ScheduledKitSampleSwap' 2 "new package not found: $pkgFull"
        }
        $selectedNupkg = $pkgFull
    } else {
        $feedCurrentNupkg = Join-Path $feed "Sza.ScheduledKit.$nugetCurrentVersion.nupkg"
        $builtDll = Join-Path $Root "src\ScheduledKit\bin\$Configuration\net10.0-windows\Sza.ScheduledKit.dll"
        if (Test-FileDoPath -Path $feedCurrentNupkg -PathType Leaf) {
            $selectedNupkg = $feedCurrentNupkg
        } elseif (Test-FileDoPath -Path $builtDll -PathType Leaf) {
            $newBinaryList.Add($builtDll)
        } else {
            Exit-Verdict 'Run-ScheduledKitSampleSwap' 2 "neither $feedCurrentNupkg nor $builtDll exists"
        }
    }

    if ($selectedNupkg) {
        $mainBins = Resolve-KitNewBinaries -NewPackageNupkg $selectedNupkg -ScratchDir (Join-Path $extractScratch 'main')
        if (-not $mainBins.Ok) {
            Exit-Verdict 'Run-ScheduledKitSampleSwap' 2 $mainBins.Error
        }
        foreach ($b in $mainBins.Binaries) { $newBinaryList.Add($b) }
    }

    # Current Sza.ScheduledKit may depend on newer or newly added sibling Sza.* kits (for example
    # Sza.FileEngineKit, absent in 0.8.3). Swap/add those dependency DLLs alongside Sza.ScheduledKit.dll.
    $siblingSpecs = @(
        @{ Id = 'Sza.FileEngineKit'; Proj = 'src\FileEngineKit\Sza.FileEngineKit.vbproj'; Tfm = 'net10.0-windows' }
        @{ Id = 'Sza.ExchangeKit';   Proj = 'src\ExchangeKit\Sza.ExchangeKit.vbproj';     Tfm = 'net10.0-windows' }
        @{ Id = 'Sza.UiKit';         Proj = 'src\UiKit\Sza.UiKit.vbproj';                 Tfm = 'net10.0-windows' }
    )
    $depMeta = [Collections.Generic.List[object]]::new()
    $addedDeps = [Collections.Generic.List[string]]::new()
    foreach ($dep in $siblingSpecs) {
        $depProjPath = Join-Path $Root $dep.Proj
        if (-not (Test-FileDoPath -Path $depProjPath -PathType Leaf)) { continue }
        $depVer = ([xml](Read-FileDoText -Path $depProjPath)).Project.PropertyGroup |
            ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1
        if (-not $depVer) { continue }
        $depNuGetVer = Get-NuGetVersion $depVer
        $depNupkg = Join-Path $feed "$($dep.Id).$depNuGetVer.nupkg"
        $depBuiltDll = Join-Path (Split-Path $depProjPath -Parent) "bin\$Configuration\$($dep.Tfm)\$($dep.Id).dll"
        if (Test-FileDoPath -Path $depNupkg -PathType Leaf) {
            $depBins = Resolve-KitNewBinaries -NewPackageNupkg $depNupkg -TargetFramework $dep.Tfm `
                -ScratchDir (Join-Path $extractScratch $dep.Id)
            if (-not $depBins.Ok) {
                Exit-Verdict 'Run-ScheduledKitSampleSwap' 2 $depBins.Error
            }
            foreach ($b in $depBins.Binaries) {
                $newBinaryList.Add($b)
                $depMeta.Add([pscustomobject]@{ Id = $dep.Id; Version = $depNuGetVer; FileName = [IO.Path]::GetFileName($b) })
            }
            $addedDeps.Add("$($dep.Id) $depNuGetVer")
        } elseif (Test-FileDoPath -Path $depBuiltDll -PathType Leaf) {
            $newBinaryList.Add($depBuiltDll)
            $depMeta.Add([pscustomobject]@{ Id = $dep.Id; Version = $depNuGetVer; FileName = [IO.Path]::GetFileName($depBuiltDll) })
            $addedDeps.Add("$($dep.Id) (bin)")
        }
    }

    # Build against the baseline package in an isolated cache using KitLibraryGate.ps1 helpers,
    # swap the kit DLL(s), register any newly added sibling kit DLL in .deps.json (so hostpolicy
    # includes it in TPA), and execute the sample host in --quick mode with a timeout.
    $workFull = Join-Path $swapWork 'swap'
    $baselineFeed = Join-Path $workFull 'baseline-feed'
    $packagesDir = Join-Path $workFull 'packages'
    $outDir = Join-Path $workFull 'out'
    [void](New-FileDoDirectory -Path @($workFull, $baselineFeed, $packagesDir, $outDir))

    Copy-FileDoItem -Source $baselineRes.Path -Destination (Join-Path $baselineFeed ([IO.Path]::GetFileName($baselineRes.Path))) -Replace -Permanent
    $overrideTargets = New-KitBaselineOverrideTargets -OutputPath (Join-Path $workFull 'baseline-override.targets') `
        -PackageId 'Sza.ScheduledKit' -BaselineVersion $baselineRes.Version
    $nugetCfg = New-KitBaselineNuGetConfig -OutputPath (Join-Path $workFull 'nuget.config') `
        -BaselineFeedDir $baselineFeed -PackageId 'Sza.ScheduledKit' -RepoNuGetConfigPath $repoNuGetConfig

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
            Error    = "consumer build against baseline Sza.ScheduledKit $($baselineRes.Version) failed (exit $buildExit)"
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
            $depsPath = Join-Path $outDir 'ScheduledKit.SampleHost.deps.json'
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

            $exePath = Join-Path $outDir 'ScheduledKit.SampleHost.exe'
            if (-not (Test-FileDoPath -Path $exePath -PathType Leaf)) {
                $swapRes = [pscustomobject]@{
                    Ok       = $false
                    ExitCode = 1
                    Output   = ''
                    Error    = "consumer executable not found in '$outDir'"
                }
            } else {
                $psi = New-Object Diagnostics.ProcessStartInfo
                $psi.FileName = $exePath
                $psi.Arguments = '"' + $storeWork.Replace('"', '\"') + '" --quick'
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
    if (-not $KeepWorkDir -and (Test-FileDoPath -Path $swapWork)) {
        Remove-FileDoItem -Path $swapWork -Permanent -IgnoreErrors
    }
}

if (-not $swapRes.Ok) {
    if ($swapRes.Output) {
        Write-Host $swapRes.Output
    }
    if ($swapRes.ExitCode -eq 2) {
        Exit-Verdict 'Run-ScheduledKitSampleSwap' 2 $swapRes.Error
    }
    Exit-Verdict 'Run-ScheduledKitSampleSwap' 1 $swapRes.Error
}

if ($swapRes.Output) {
    Write-Host $swapRes.Output
}
$newLabel = if ($selectedNupkg) { [IO.Path]::GetFileName($selectedNupkg) } else { [IO.Path]::GetFileName($newBinaryList[0]) }
$depNote = if ($addedDeps.Count -gt 0) { " + " + ($addedDeps -join ', ') } else { '' }
Exit-Verdict 'Run-ScheduledKitSampleSwap' 0 "compiled against Sza.ScheduledKit $($baselineRes.Version), swapped $newLabel$depNote, --quick exit 0"
