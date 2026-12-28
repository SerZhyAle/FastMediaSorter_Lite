<#
.SYNOPSIS
    Offline fixture self-test for scripts/lib/KitLibraryGate.ps1 (FMSWIN-1388).

.DESCRIPTION
    Exercises every decision branch of the shared canon library gate helper against synthetic fixtures
    under temp\ (never touches dist\nuget, never invokes dotnet, never modifies repository files):
      1. Date-time version validation and numeric comparison (leading zeros, SemVer vs YY.MMDD.HHmm).
      2. Write-KitLibraryManifest: schemaVersion 1, LF endings, UTF-8 without BOM, empty & non-empty
         contracts, plus negative cases (bad version, bad commit, unsafe slug, bad/duplicate contract id).
      3. Test-KitLocalPackageManifestAndNuspec: clean match with numeric leading-zero parity, plus
         negative cases (missing manifest, duplicate manifest, wrong casing, bad schemaVersion type,
         nuspec id mismatch, nuspec version mismatch).
      4. Invoke-KitLibraryPackGate: strict default refuses missing harness; -RequireGate overrides
         -AllowMissingExternalGate and refuses; CI-safe fallback validates local manifest+nuspec and
         emits an explicit NOTICE; CI-safe still fails on bad local manifest/nuspec; strict mode with
         the real canon pack-gate.ps1 (when SZA_HARNESS_ROOT is set) passes valid empty-contract package
         and rejects a mismatched version.
      5. Resolve-KitBaselinePackage: empty/missing feed clean-checkout safe vs -RequireBaseline refusal;
         numeric selection strictly older than -CurrentVersion; -PreferredVersion hit and miss; ignores
         .sha256 sidecars.
      6. Binary-swap helpers: New-KitBaselineOverrideTargets, New-KitBaselineNuGetConfig,
         Resolve-KitNewBinaries (from explicit DLL and from synthetic .nupkg by TFM),
         Swap-KitConsumerBinaries (replaces bytes and checks SHA-256, refuses missing target unless
         -AllowAddMissing), and Invoke-KitConsumerBinarySwap missing-input refusals.
      7. PowerShell syntax check of scripts/lib/KitLibraryGate.ps1 in current engine.

.NOTES
    Exit codes (CHECK-VERDICT):
      0 - PASS
      1 - FAIL
      2 - COULD NOT VERIFY
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $root 'scripts\lib\Verdict.ps1')
. (Join-Path $root 'scripts\lib\FileDoCli.ps1')
. (Join-Path $root 'scripts\lib\KitLibraryGate.ps1')

Add-Type -AssemblyName System.IO.Compression.FileSystem

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'KitLibraryGate' 2 'the fixture test itself failed'
}

Write-Subject 'KitLibraryGate' "offline shared kit library gate helper fixtures; $(Get-TreeLabel $root)"

$failures = [Collections.Generic.List[string]]::new()
$checks = 0
function Assert-True([bool]$Condition, [string]$Label) {
    $script:checks++
    if (-not $Condition) { $script:failures.Add($Label) }
}

function New-SyntheticNupkg {
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][hashtable]$Files
    )
    if (Test-Path -LiteralPath $Path) { Remove-Item -LiteralPath $Path -Force }
    $parent = Split-Path -Parent $Path
    if (-not (Test-Path -LiteralPath $parent)) { [void][IO.Directory]::CreateDirectory($parent) }
    $utf8NoBom = New-Object Text.UTF8Encoding($false)
    $zip = [IO.Compression.ZipFile]::Open($Path, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($key in ($Files.Keys | Sort-Object)) {
            $entry = $zip.CreateEntry($key, [IO.Compression.CompressionLevel]::Optimal)
            $bytes = $utf8NoBom.GetBytes([string]$Files[$key])
            $s = $entry.Open()
            try { $s.Write($bytes, 0, $bytes.Length) } finally { $s.Dispose() }
        }
    } finally {
        $zip.Dispose()
    }
}

$work = Join-Path $root ("temp\kit-libgate-test-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
$feedDir = Join-Path $work 'feed'
$stageDir = Join-Path $work 'stage'
$outDir = Join-Path $work 'consumer-out'
$newBinDir = Join-Path $work 'new-bins'
[void](New-FileDoDirectory -Path @($feedDir, $stageDir, $outDir, $newBinDir))

$savedHarness = $env:SZA_HARNESS_ROOT
$savedCatalog = $env:SZA_CONTRACTS_ROOT

try {
    $validSha = '0123456789abcdef0123456789abcdef01234567'
    $validVer = '26.1227.0942'
    $nugetVer = '26.1227.942'

    # 1. Version helpers
    Assert-True (Test-KitDateTimeVersion '26.1227.0942') 'case 1: valid YY.MMDD.HHmm accepted'
    Assert-True (-not (Test-KitDateTimeVersion '0.19.2')) 'case 1: SemVer rejected as date-time version'
    Assert-True (-not (Test-KitDateTimeVersion '26.1227.942')) 'case 1: missing leading zero rejected'
    Assert-True (-not (Test-KitDateTimeVersion '26.1332.2561')) 'case 1: invalid calendar stamp rejected'
    Assert-True (Test-KitSameVersion '26.1227.0942' '26.1227.942') 'case 1: leading-zero numeric equality holds'
    Assert-True ((Compare-KitVersion '0.8.3' '0.15.0') -lt 0) 'case 1: 0.8.3 < 0.15.0'
    Assert-True ((Compare-KitVersion '0.15.0' '26.1227.755') -lt 0) 'case 1: 0.15.0 < 26.1227.755'
    Assert-True ((Compare-KitVersion '26.1227.755' '26.1227.1036') -lt 0) 'case 1: 26.1227.755 < 26.1227.1036'

    # 2. Write-KitLibraryManifest (positive + LF + UTF-8 no BOM + negative)
    $mEmpty = Write-KitLibraryManifest -FeedDir $feedDir -KitSlug 'demokit' -LibraryId 'Sza.DemoKit' `
        -Version $validVer -SourceCommit $validSha -Contracts @() -ScriptLabel 'TestKit'
    Assert-True ($mEmpty.Ok -and (Test-FileDoPath -Path $mEmpty.Path -PathType Leaf)) 'case 2a: empty-contract manifest written'
    $rawBytes = [IO.File]::ReadAllBytes($mEmpty.Path)
    $hasBom = ($rawBytes.Length -ge 3 -and $rawBytes[0] -eq 0xEF -and $rawBytes[1] -eq 0xBB -and $rawBytes[2] -eq 0xBF)
    Assert-True (-not $hasBom) 'case 2a: manifest has no UTF-8 BOM'
    Assert-True (-not ($rawBytes -contains 0x0D)) 'case 2a: manifest uses LF line endings only'
    Assert-True ($rawBytes[$rawBytes.Length - 1] -eq 0x0A) 'case 2a: manifest ends with LF'
    $parsedEmpty = ([Text.Encoding]::UTF8.GetString($rawBytes)) | ConvertFrom-Json
    Assert-True ($parsedEmpty.schemaVersion -eq 1 -and $parsedEmpty.libraryId -ceq 'Sza.DemoKit' -and $parsedEmpty.version -ceq $validVer -and $parsedEmpty.sourceCommit -ceq $validSha -and @($parsedEmpty.contracts).Count -eq 0) 'case 2a: manifest fields match'

    $mOne = Write-KitLibraryManifest -FeedDir $feedDir -KitSlug 'demokit-one' -LibraryId 'Sza.DemoKit' `
        -Version $validVer -SourceCommit $validSha.ToUpperInvariant() `
        -Contracts @([ordered]@{ id = 'WINDOWS-FILE-ENGINE'; version = '0.1' }) -ScriptLabel 'TestKit'
    Assert-True $mOne.Ok 'case 2b: single-contract manifest written'
    $rawOne = Read-FileDoText -Path $mOne.Path
    Assert-True ($rawOne -match '"contracts"\s*:\s*\[') 'case 2b: single contract stays a JSON array'
    Assert-True ($mOne.SourceCommit -ceq $validSha) 'case 2b: sourceCommit normalized to lowercase'

    Assert-True (-not (Write-KitLibraryManifest -FeedDir $feedDir -KitSlug 'demokit' -LibraryId 'Sza.DemoKit' -Version '0.19.2' -SourceCommit $validSha).Ok) 'case 2c: bad version refused'
    Assert-True (-not (Write-KitLibraryManifest -FeedDir $feedDir -KitSlug '../evil' -LibraryId 'Sza.DemoKit' -Version $validVer -SourceCommit $validSha).Ok) 'case 2d: traversal slug refused'
    Assert-True (-not (Write-KitLibraryManifest -FeedDir $feedDir -KitSlug 'demokit' -LibraryId 'Sza.DemoKit' -Version $validVer -SourceCommit 'abc123').Ok) 'case 2e: short commit refused'
    Assert-True (-not (Write-KitLibraryManifest -FeedDir $feedDir -KitSlug 'demokit' -LibraryId 'Sza.DemoKit' -Version $validVer -SourceCommit $validSha -Contracts @(@{ id = 'bad_id'; version = '1.0' })).Ok) 'case 2f: invalid contract id refused'
    Assert-True (-not (Write-KitLibraryManifest -FeedDir $feedDir -KitSlug 'demokit' -LibraryId 'Sza.DemoKit' -Version $validVer -SourceCommit $validSha -Contracts @(@{ id = 'FOO'; version = '1.0' }, @{ id = 'FOO'; version = '1.0' })).Ok) 'case 2g: duplicate contract id refused'

    # 3. Local manifest + nuspec parity
    $goodManifestJson = Read-FileDoText -Path $mEmpty.Path
    $goodNuspec = '<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"><metadata><id>Sza.DemoKit</id><version>' + $nugetVer + '</version></metadata></package>'
    $goodPkg = Join-Path $stageDir "Sza.DemoKit.$nugetVer.nupkg"
    New-SyntheticNupkg -Path $goodPkg -Files @{
        'sza-library.json' = $goodManifestJson
        'Sza.DemoKit.nuspec' = $goodNuspec
        'lib/net10.0-windows7.0/Sza.DemoKit.dll' = 'dll-v2'
    }
    $locOk = Test-KitLocalPackageManifestAndNuspec -PackagePath $goodPkg -ExpectedLibraryId 'Sza.DemoKit' -ExpectedVersion $validVer -ExpectedSourceCommit $validSha -ScratchRoot $work
    Assert-True $locOk.Ok 'case 3a: valid package with leading-zero parity passes local check'

    $noMfPkg = Join-Path $stageDir 'no-manifest.nupkg'
    New-SyntheticNupkg -Path $noMfPkg -Files @{ 'Sza.DemoKit.nuspec' = $goodNuspec }
    Assert-True (-not (Test-KitLocalPackageManifestAndNuspec -PackagePath $noMfPkg -ScratchRoot $work).Ok) 'case 3b: missing sza-library.json fails'

    $badCasePkg = Join-Path $stageDir 'bad-case.nupkg'
    New-SyntheticNupkg -Path $badCasePkg -Files @{ 'Sza-Library.json' = $goodManifestJson; 'Sza.DemoKit.nuspec' = $goodNuspec }
    Assert-True (-not (Test-KitLocalPackageManifestAndNuspec -PackagePath $badCasePkg -ScratchRoot $work).Ok) 'case 3c: wrong-cased manifest fails'

    $badSchemaPkg = Join-Path $stageDir 'bad-schema.nupkg'
    $badSchemaJson = $goodManifestJson -replace '"schemaVersion"\s*:\s*1', '"schemaVersion": "1"'
    New-SyntheticNupkg -Path $badSchemaPkg -Files @{ 'sza-library.json' = $badSchemaJson; 'Sza.DemoKit.nuspec' = $goodNuspec }
    Assert-True (-not (Test-KitLocalPackageManifestAndNuspec -PackagePath $badSchemaPkg -ScratchRoot $work).Ok) 'case 3d: string schemaVersion fails'

    $badNsVerPkg = Join-Path $stageDir 'bad-nuspec-ver.nupkg'
    New-SyntheticNupkg -Path $badNsVerPkg -Files @{
        'sza-library.json' = $goodManifestJson
        'Sza.DemoKit.nuspec' = '<package><metadata><id>Sza.DemoKit</id><version>26.1227.999</version></metadata></package>'
    }
    Assert-True (-not (Test-KitLocalPackageManifestAndNuspec -PackagePath $badNsVerPkg -ScratchRoot $work).Ok) 'case 3e: nuspec version mismatch fails'

    # 4. Invoke-KitLibraryPackGate modes
    $env:SZA_HARNESS_ROOT = ''
    $env:SZA_CONTRACTS_ROOT = ''
    $gStrictMiss = Invoke-KitLibraryPackGate -PackagePath $goodPkg -PublishedDir $feedDir `
        -ExpectedLibraryId 'Sza.DemoKit' -ExpectedVersion $validVer -ExpectedSourceCommit $validSha -ScriptLabel 'TestKit'
    Assert-True ((-not $gStrictMiss.Ok) -and $gStrictMiss.ExitCode -eq 2 -and $gStrictMiss.Mode -eq 'strict') 'case 4a: default strict mode refuses missing harness'

    $gReqOverride = Invoke-KitLibraryPackGate -PackagePath $goodPkg -PublishedDir $feedDir `
        -ExpectedLibraryId 'Sza.DemoKit' -ExpectedVersion $validVer -ExpectedSourceCommit $validSha `
        -RequireGate -AllowMissingExternalGate -ScriptLabel 'TestKit'
    Assert-True ((-not $gReqOverride.Ok) -and $gReqOverride.ExitCode -eq 2 -and $gReqOverride.Mode -eq 'strict') 'case 4b: -RequireGate overrides -AllowMissingExternalGate'

    $gFallbackOk = Invoke-KitLibraryPackGate -PackagePath $goodPkg -PublishedDir $feedDir `
        -ExpectedLibraryId 'Sza.DemoKit' -ExpectedVersion $validVer -ExpectedSourceCommit $validSha `
        -AllowMissingExternalGate -ScratchRoot $work -ScriptLabel 'TestKit'
    Assert-True ($gFallbackOk.Ok -and $gFallbackOk.ExitCode -eq 0 -and $gFallbackOk.Mode -eq 'ci-fallback' -and ($gFallbackOk.Notice -match 'CI-safe fallback')) 'case 4c: CI-safe fallback passes valid package with notice'

    $gFallbackBad = Invoke-KitLibraryPackGate -PackagePath $noMfPkg -PublishedDir $feedDir `
        -ExpectedLibraryId 'Sza.DemoKit' -ExpectedVersion $validVer -ExpectedSourceCommit $validSha `
        -AllowMissingExternalGate -ScratchRoot $work -ScriptLabel 'TestKit'
    Assert-True ((-not $gFallbackBad.Ok) -and $gFallbackBad.ExitCode -eq 1 -and $gFallbackBad.Mode -eq 'ci-fallback') 'case 4d: CI-safe fallback still rejects missing manifest'

    if ($savedHarness -and (Test-FileDoPath -Path (Join-Path $savedHarness 'libraries\pack-gate.ps1') -PathType Leaf)) {
        $gRealOk = Invoke-KitLibraryPackGate -PackagePath $goodPkg -PublishedDir $feedDir `
            -ExpectedLibraryId 'Sza.DemoKit' -ExpectedVersion $validVer -ExpectedSourceCommit $validSha `
            -HarnessRoot $savedHarness -AllowMissingExternalGate -ScriptLabel 'TestKit'
        Assert-True ($gRealOk.Ok -and $gRealOk.ExitCode -eq 0 -and $gRealOk.Mode -eq 'strict') 'case 4e: strict mode with real pack-gate.ps1 passes valid package'

        $gRealBad = Invoke-KitLibraryPackGate -PackagePath $badNsVerPkg -PublishedDir $feedDir `
            -ExpectedLibraryId 'Sza.DemoKit' -ExpectedVersion $validVer -ExpectedSourceCommit $validSha `
            -HarnessRoot $savedHarness -ScriptLabel 'TestKit'
        Assert-True ((-not $gRealBad.Ok) -and $gRealBad.ExitCode -eq 1 -and $gRealBad.Mode -eq 'strict') 'case 4f: strict mode with real pack-gate.ps1 rejects nuspec mismatch'
    }

    # 5. Resolve-KitBaselinePackage
    $emptyFeed = Join-Path $work 'empty-feed'
    $bClean = Resolve-KitBaselinePackage -FeedDir $emptyFeed -PackageId 'Sza.DemoKit' -ScriptLabel 'TestKit'
    Assert-True ($bClean.Ok -and -not $bClean.Found) 'case 5a: missing feed is clean-checkout safe'

    $bReqMiss = Resolve-KitBaselinePackage -FeedDir $emptyFeed -PackageId 'Sza.DemoKit' -RequireBaseline -ScriptLabel 'TestKit'
    Assert-True ((-not $bReqMiss.Ok) -and -not $bReqMiss.Found) 'case 5b: -RequireBaseline fails when no baseline exists'

    $baseFeed = Join-Path $work 'base-feed'
    [void](New-FileDoDirectory -Path $baseFeed)
    foreach ($v in @('0.8.3', '0.15.0', '26.1227.755', '26.1227.1036')) {
        $p = Join-Path $baseFeed "Sza.DemoKit.$v.nupkg"
        New-SyntheticNupkg -Path $p -Files @{ 'Sza.DemoKit.nuspec' = "<package><metadata><id>Sza.DemoKit</id><version>$v</version></metadata></package>" }
    }
    [void](Write-FileDoText -Path (Join-Path $baseFeed 'Sza.DemoKit.26.1228.0001.nupkg.sha256') -Text "deadbeef`n" -Replace)

    $bPrev = Resolve-KitBaselinePackage -FeedDir $baseFeed -PackageId 'Sza.DemoKit' -CurrentVersion '26.1227.1036' -ScriptLabel 'TestKit'
    Assert-True ($bPrev.Ok -and $bPrev.Found -and $bPrev.Version -ceq '26.1227.755' -and $bPrev.MsBuildArgs.Count -eq 2) 'case 5c: selects highest version strictly older than current'

    $bLeadZero = Resolve-KitBaselinePackage -FeedDir $baseFeed -PackageId 'Sza.DemoKit' -CurrentVersion '26.1227.0755' -ScriptLabel 'TestKit'
    Assert-True ($bLeadZero.Ok -and $bLeadZero.Found -and $bLeadZero.Version -ceq '0.15.0') 'case 5d: numeric leading-zero comparison excludes same version'

    $bPrefOk = Resolve-KitBaselinePackage -FeedDir $baseFeed -PackageId 'Sza.DemoKit' -PreferredVersion '0.8.3' -ScriptLabel 'TestKit'
    Assert-True ($bPrefOk.Ok -and $bPrefOk.Found -and $bPrefOk.Version -ceq '0.8.3') 'case 5e: -PreferredVersion hit selected'

    $bPrefMiss = Resolve-KitBaselinePackage -FeedDir $baseFeed -PackageId 'Sza.DemoKit' -PreferredVersion '0.9.9' -RequireBaseline -ScriptLabel 'TestKit'
    Assert-True ((-not $bPrefMiss.Ok) -and -not $bPrefMiss.Found) 'case 5f: missing -PreferredVersion with -RequireBaseline fails'

    # 6. Binary-swap helpers
    $tgtPath = New-KitBaselineOverrideTargets -OutputPath (Join-Path $work 'override.targets') -PackageId 'Sza.DemoKit' -BaselineVersion '0.8.3'
    $tgtText = Read-FileDoText -Path $tgtPath
    Assert-True ($tgtText -match 'PackageReference Update="Sza\.DemoKit" Version="0\.8\.3"') 'case 6a: override targets updates exact PackageReference'

    $cfgPath = New-KitBaselineNuGetConfig -OutputPath (Join-Path $work 'nuget.config') -BaselineFeedDir $baseFeed -PackageId 'Sza.DemoKit' -IsolatedFeedOnly
    $cfgText = Read-FileDoText -Path $cfgPath
    Assert-True ($cfgText -match 'key="kit-baseline"' -and $cfgText -match 'package pattern="Sza\.DemoKit"') 'case 6b: isolated nuget.config maps PackageId to kit-baseline'

    $extracted = Resolve-KitNewBinaries -NewPackageNupkg $goodPkg -TargetFramework 'net10.0-windows' -ScratchDir $work
    Assert-True ($extracted.Ok -and $extracted.Binaries.Count -eq 1 -and ([IO.Path]::GetFileName($extracted.Binaries[0]) -ceq 'Sza.DemoKit.dll')) 'case 6c: extracts matching TFM DLL from .nupkg'

    $oldDll = Join-Path $outDir 'Sza.DemoKit.dll'
    $newDll = Join-Path $newBinDir 'Sza.DemoKit.dll'
    [void](Write-FileDoText -Path $oldDll -Text 'old-dll-bytes' -Encoding 'utf-8' -Replace)
    [void](Write-FileDoText -Path $newDll -Text 'new-dll-bytes-v2' -Encoding 'utf-8' -Replace)
    $expectedNewHash = Get-FileDoSha256 -Path $newDll
    $swapOk = Swap-KitConsumerBinaries -OutputDir $outDir -NewBinaryPaths @($newDll)
    Assert-True ($swapOk.Ok -and $swapOk.Swapped.Count -eq 1 -and (Get-FileDoSha256 -Path $oldDll) -ceq $expectedNewHash) 'case 6d: swaps kit DLL and verifies SHA-256'

    $missingDll = Join-Path $newBinDir 'NoSuch.dll'
    [void](Write-FileDoText -Path $missingDll -Text 'ghost' -Encoding 'utf-8' -Replace)
    $swapMiss = Swap-KitConsumerBinaries -OutputDir $outDir -NewBinaryPaths @($missingDll)
    Assert-True (-not $swapMiss.Ok) 'case 6e: refuses unmatched DLL without -AllowAddMissing'

    $swapRunMiss = Invoke-KitConsumerBinarySwap -ConsumerProject (Join-Path $work 'missing.vbproj') -BaselineNupkg $goodPkg -PackageId 'Sza.DemoKit' -NewBinaryPaths @($newDll)
    Assert-True ((-not $swapRunMiss.Ok) -and $swapRunMiss.ExitCode -eq 2) 'case 6f: missing consumer project returns exit 2'

    # 7. Parse check of KitLibraryGate.ps1
    $errors = $null
    [void][Management.Automation.Language.Parser]::ParseFile((Join-Path $root 'scripts\lib\KitLibraryGate.ps1'), [ref]$null, [ref]$errors)
    Assert-True ($errors.Count -eq 0) 'case 7: KitLibraryGate.ps1 parses with zero syntax errors'
} finally {
    $env:SZA_HARNESS_ROOT = $savedHarness
    $env:SZA_CONTRACTS_ROOT = $savedCatalog
    Remove-FileDoItem -Path $work -Permanent -IgnoreErrors
}

if ($failures.Count -gt 0) {
    foreach ($f in $failures) { Write-Host "  FAIL $f" }
    Exit-Verdict 'KitLibraryGate' 1 "$($failures.Count) of $checks check(s) failed"
}
Exit-Verdict 'KitLibraryGate' 0 "$checks checks passed"
