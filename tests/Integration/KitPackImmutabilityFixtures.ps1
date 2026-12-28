<#
.SYNOPSIS
    Offline fixture self-test for scripts/lib/KitPackImmutability.ps1 and Pack-*Kit.ps1 wiring (FMSWIN-1314).

.DESCRIPTION
    Exercises every decision branch of the shared kit packaging immutability guard against synthetic
    .nupkg archives in a temporary directory under temp\ (never touches dist\nuget or the real NuGet
    global-packages cache, and never invokes dotnet):
      1. First pack into an empty feed installs package, writes valid .sha256 sidecar.
      2. Byte-identical repack keeps existing feed package and leaves sidecar intact.
      3. Content-identical repack differing only in zip entry timestamps keeps existing feed bytes untouched.
      4. Missing or corrupt sidecar on an existing identical package is repaired without altering the package.
      5. Different DLL bytes, changed nuspec, or added entry in feed is refused (feed, sidecar, and cache untouched).
      6. Empty feed with a conflicting copy in global-packages cache is refused (feed stays empty, cache untouched).
      7. Unreadable/corrupt existing feed archive is refused (fail closed).
      8. -AllowOverwriteSameVersion overrides refusal, updates feed + sidecar, and clears only <id>\<version>
         while preserving sibling cached versions (e.g. 0.8.0).
      9. Unsafe package id / version tokens (traversal) are refused.
     10. All four Pack-*Kit.ps1 scripts parse cleanly in PowerShell, wire KitPackImmutability.ps1 and
         -AllowOverwriteSameVersion, and stage into a temporary folder before committing; Pack-ScheduledKit.ps1
         requires Sza.FileEngineKit; Pack-FileEngineKit.ps1 keeps all FileEnginePackageHygieneTests tokens.
     11. Sza.ScheduledKit.vbproj is above 0.8.3 and both SampleHost projects match the current kit versions.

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
. (Join-Path $root 'scripts\lib\KitPackImmutability.ps1')

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'KitPackImmutability' 2 'the fixture test itself failed'
}

Write-Subject 'KitPackImmutability' "offline kit pack immutability guard and script wiring; $(Get-TreeLabel $root)"

$failures = [Collections.Generic.List[string]]::new()
$checks = 0
function Assert-True([bool]$Condition, [string]$Label) {
    $script:checks++
    if (-not $Condition) { $script:failures.Add($Label) }
}

function New-SyntheticNupkg {
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][hashtable]$Files,
        [Parameter(Mandatory)][DateTimeOffset]$Timestamp
    )
    if (Test-Path -LiteralPath $Path) { Remove-Item -LiteralPath $Path -Force }
    $parent = Split-Path -Parent $Path
    if (-not (Test-Path -LiteralPath $parent)) { [void][IO.Directory]::CreateDirectory($parent) }
    $zip = [IO.Compression.ZipFile]::Open($Path, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($key in ($Files.Keys | Sort-Object)) {
            $entry = $zip.CreateEntry($key, [IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime = $Timestamp
            $bytes = [Text.Encoding]::UTF8.GetBytes([string]$Files[$key])
            $s = $entry.Open()
            try { $s.Write($bytes, 0, $bytes.Length) } finally { $s.Dispose() }
        }
    } finally {
        $zip.Dispose()
    }
}

$work = Join-Path $root ("temp\kit-immutability-test-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
$feedDir = Join-Path $work 'feed'
$stageDir = Join-Path $work 'stage'
$cacheRoot = Join-Path $work 'global-packages'
[void](New-FileDoDirectory -Path @($feedDir, $stageDir, $cacheRoot))

try {
    $t1 = [DateTimeOffset]::Parse('2026-12-26T10:00:00+00:00')
    $t2 = [DateTimeOffset]::Parse('2026-12-27T12:34:56+00:00')
    $baseFiles = @{
        'Sza.DemoKit.nuspec' = '<package><metadata><id>Sza.DemoKit</id><version>1.0.0</version></metadata></package>'
        'LICENSE.txt' = 'MIT License'
        'lib/net10.0-windows7.0/Sza.DemoKit.dll' = 'dll-bytes-v1'
    }
    $pkgId = 'Sza.DemoKit'
    $pkgVer = '1.0.0'
    $staged1 = Join-Path $stageDir 'staged1.nupkg'
    $staged2SameContent = Join-Path $stageDir 'staged2.nupkg'
    $staged3DiffDll = Join-Path $stageDir 'staged3.nupkg'
    $staged4Extra = Join-Path $stageDir 'staged4.nupkg'
    New-SyntheticNupkg -Path $staged1 -Files $baseFiles -Timestamp $t1
    New-SyntheticNupkg -Path $staged2SameContent -Files $baseFiles -Timestamp $t2
    $diffFiles = $baseFiles.Clone()
    $diffFiles['lib/net10.0-windows7.0/Sza.DemoKit.dll'] = 'dll-bytes-v2-changed'
    New-SyntheticNupkg -Path $staged3DiffDll -Files $diffFiles -Timestamp $t2
    $extraFiles = $baseFiles.Clone()
    $extraFiles['content/extra.txt'] = 'extra'
    New-SyntheticNupkg -Path $staged4Extra -Files $extraFiles -Timestamp $t2

    # 1. Install into empty feed
    $g1 = Invoke-KitPackImmutabilityGuard -PackageId $pkgId -Version $pkgVer -ProjectRelPath 'src/Demo/Demo.vbproj' `
        -StagedNupkgPath $staged1 -FeedDir $feedDir -GlobalPackagesDir $cacheRoot -ScriptLabel 'TestKit'
    $c1 = Complete-KitPackCommit -GuardResult $g1 -StagedNupkgPath $staged1 -GlobalPackagesDir $cacheRoot `
        -PackageId $pkgId -Version $pkgVer -ScriptLabel 'TestKit'
    Assert-True ($g1.Action -eq 'install' -and $g1.Status -eq 'new') 'case 1: empty feed yields install/new'
    Assert-True ($c1.Ok -and (Test-KitPackageSidecar -NupkgPath $g1.FinalNupkgPath)) 'case 1: installed package has valid sidecar'
    $origFeedHash = Get-FileDoSha256 -Path $g1.FinalNupkgPath

    # 2. Byte-identical repack keeps existing package untouched
    $g2 = Invoke-KitPackImmutabilityGuard -PackageId $pkgId -Version $pkgVer -ProjectRelPath 'src/Demo/Demo.vbproj' `
        -StagedNupkgPath $staged1 -FeedDir $feedDir -GlobalPackagesDir $cacheRoot -ScriptLabel 'TestKit'
    $c2 = Complete-KitPackCommit -GuardResult $g2 -StagedNupkgPath $staged1 -GlobalPackagesDir $cacheRoot `
        -PackageId $pkgId -Version $pkgVer -ScriptLabel 'TestKit'
    Assert-True ($g2.Action -eq 'keep-existing' -and $g2.Status -eq 'identical' -and $c2.Ok) 'case 2: byte-identical repack keeps existing'

    # 3. Timestamp-only difference keeps existing feed bytes untouched
    Assert-True ((Get-FileDoSha256 -Path $staged2SameContent) -cne $origFeedHash) 'case 3 precondition: zip bytes differ due to timestamp'
    $g3 = Invoke-KitPackImmutabilityGuard -PackageId $pkgId -Version $pkgVer -ProjectRelPath 'src/Demo/Demo.vbproj' `
        -StagedNupkgPath $staged2SameContent -FeedDir $feedDir -GlobalPackagesDir $cacheRoot -ScriptLabel 'TestKit'
    $c3 = Complete-KitPackCommit -GuardResult $g3 -StagedNupkgPath $staged2SameContent -GlobalPackagesDir $cacheRoot `
        -PackageId $pkgId -Version $pkgVer -ScriptLabel 'TestKit'
    Assert-True ($g3.Action -eq 'keep-existing' -and $g3.Status -eq 'content-identical' -and $c3.Ok) 'case 3: timestamp-only diff keeps existing'
    Assert-True ((Get-FileDoSha256 -Path $g1.FinalNupkgPath) -ceq $origFeedHash) 'case 3: existing feed hash unchanged'

    # 4. Corrupt sidecar is repaired on keep-existing without changing package bytes
    [void](Write-FileDoText -Path "$($g1.FinalNupkgPath).sha256" -Text "deadbeef`n" -Replace)
    $c4 = Complete-KitPackCommit -GuardResult $g3 -StagedNupkgPath $staged2SameContent -GlobalPackagesDir $cacheRoot `
        -PackageId $pkgId -Version $pkgVer -ScriptLabel 'TestKit'
    Assert-True ($c4.Ok -and (Test-KitPackageSidecar -NupkgPath $g1.FinalNupkgPath)) 'case 4: corrupt sidecar repaired'
    Assert-True ((Get-FileDoSha256 -Path $g1.FinalNupkgPath) -ceq $origFeedHash) 'case 4: feed package hash unchanged during sidecar repair'

    # 5. Conflicting DLL and extra entry in feed are refused without mutating feed, sidecar, or cache
    $siblingCacheDir = Join-Path $cacheRoot 'sza.demokit\0.9.0'
    $sameVerCacheDir = Join-Path $cacheRoot 'sza.demokit\1.0.0'
    [void](New-FileDoDirectory -Path @($siblingCacheDir, $sameVerCacheDir))
    Copy-FileDoItem -Source $staged1 -Destination (Join-Path $sameVerCacheDir 'sza.demokit.1.0.0.nupkg') -Replace -Permanent
    Copy-FileDoItem -Source $staged1 -Destination (Join-Path $siblingCacheDir 'sza.demokit.0.9.0.nupkg') -Replace -Permanent

    $g5a = Invoke-KitPackImmutabilityGuard -PackageId $pkgId -Version $pkgVer -ProjectRelPath 'src/Demo/Demo.vbproj' `
        -StagedNupkgPath $staged3DiffDll -FeedDir $feedDir -GlobalPackagesDir $cacheRoot -ScriptLabel 'TestKit'
    $c5a = Complete-KitPackCommit -GuardResult $g5a -StagedNupkgPath $staged3DiffDll -GlobalPackagesDir $cacheRoot `
        -PackageId $pkgId -Version $pkgVer -ScriptLabel 'TestKit'
    Assert-True ($g5a.Action -eq 'refuse' -and -not $c5a.Ok) 'case 5a: changed DLL refused'
    Assert-True ((Get-FileDoSha256 -Path $g1.FinalNupkgPath) -ceq $origFeedHash) 'case 5a: feed unchanged after refusal'
    Assert-True (Test-FileDoPath -Path $sameVerCacheDir -PathType Container) 'case 5a: cache untouched after refusal'
    Assert-True (@($g5a.Conflicts[0].Differences | Where-Object { $_ -like 'changed: lib/net10.0-windows7.0/Sza.DemoKit.dll' }).Count -eq 1) 'case 5a: diff names changed DLL'

    $g5b = Invoke-KitPackImmutabilityGuard -PackageId $pkgId -Version $pkgVer -ProjectRelPath 'src/Demo/Demo.vbproj' `
        -StagedNupkgPath $staged4Extra -FeedDir $feedDir -GlobalPackagesDir $cacheRoot -ScriptLabel 'TestKit'
    Assert-True ($g5b.Action -eq 'refuse' -and (@($g5b.Conflicts[0].Differences | Where-Object { $_ -like 'added: content/extra.txt' }).Count -eq 1)) 'case 5b: added entry refused and reported'

    # 6. Empty feed with conflicting copy in global-packages cache is refused
    $emptyFeed = Join-Path $work 'empty-feed'
    [void](New-FileDoDirectory -Path $emptyFeed)
    $g6 = Invoke-KitPackImmutabilityGuard -PackageId $pkgId -Version $pkgVer -ProjectRelPath 'src/Demo/Demo.vbproj' `
        -StagedNupkgPath $staged3DiffDll -FeedDir $emptyFeed -GlobalPackagesDir $cacheRoot -ScriptLabel 'TestKit'
    Assert-True ($g6.Action -eq 'refuse' -and @($g6.Conflicts | Where-Object { $_.Kind -eq 'global-packages cache' }).Count -eq 1) 'case 6: cache-only conflict refused'
    Assert-True (-not (Test-FileDoPath -Path (Join-Path $emptyFeed 'Sza.DemoKit.1.0.0.nupkg'))) 'case 6: empty feed stays empty on cache conflict'

    # 7. Corrupt existing feed archive fails closed (refused)
    $corruptFeed = Join-Path $work 'corrupt-feed'
    [void](New-FileDoDirectory -Path $corruptFeed)
    [void](Write-FileDoText -Path (Join-Path $corruptFeed 'Sza.DemoKit.1.0.0.nupkg') -Text 'not-a-zip' -Replace)
    $g7 = Invoke-KitPackImmutabilityGuard -PackageId $pkgId -Version $pkgVer -ProjectRelPath 'src/Demo/Demo.vbproj' `
        -StagedNupkgPath $staged1 -FeedDir $corruptFeed -GlobalPackagesDir $cacheRoot -ScriptLabel 'TestKit'
    Assert-True ($g7.Action -eq 'refuse' -and (@($g7.Conflicts[0].Differences | Where-Object { $_ -like 'existing archive unreadable*' }).Count -eq 1)) 'case 7: corrupt existing archive refused'

    # 8. -AllowOverwriteSameVersion overwrites feed, updates sidecar, clears only <id>\<version>, keeps sibling version
    $g8 = Invoke-KitPackImmutabilityGuard -PackageId $pkgId -Version $pkgVer -ProjectRelPath 'src/Demo/Demo.vbproj' `
        -StagedNupkgPath $staged3DiffDll -FeedDir $feedDir -GlobalPackagesDir $cacheRoot -ScriptLabel 'TestKit' `
        -AllowOverwriteSameVersion
    $c8 = Complete-KitPackCommit -GuardResult $g8 -StagedNupkgPath $staged3DiffDll -GlobalPackagesDir $cacheRoot `
        -PackageId $pkgId -Version $pkgVer -ScriptLabel 'TestKit'
    $v2Hash = Get-FileDoSha256 -Path $staged3DiffDll
    Assert-True ($g8.Action -eq 'overwrite' -and $c8.Ok) 'case 8: override allowed'
    Assert-True ((Get-FileDoSha256 -Path $g1.FinalNupkgPath) -ceq $v2Hash) 'case 8: feed updated to new bytes'
    Assert-True (Test-KitPackageSidecar -NupkgPath $g1.FinalNupkgPath) 'case 8: sidecar matches overwritten package'
    Assert-True (-not (Test-FileDoPath -Path $sameVerCacheDir)) 'case 8: overridden version folder removed from cache'
    Assert-True (Test-FileDoPath -Path $siblingCacheDir -PathType Container) 'case 8: sibling cached version preserved'

    # 9. Traversal tokens refused
    $g9 = Invoke-KitPackImmutabilityGuard -PackageId '../evil' -Version '1.0.0' -ProjectRelPath 'x.vbproj' `
        -StagedNupkgPath $staged1 -FeedDir $feedDir -GlobalPackagesDir $cacheRoot -ScriptLabel 'TestKit'
    Assert-True ($g9.Action -eq 'refuse' -and -not (Clear-KitGlobalCacheVersion -GlobalPackagesDir $cacheRoot -PackageId 'Sza.DemoKit' -Version '../bad' -ScriptLabel 'TestKit')) 'case 9: traversal tokens refused'

    # 10. All five Pack-*Kit*.ps1 scripts parse cleanly and wire the guard + override switch + staging
    foreach ($scriptName in 'Pack-UiKit.ps1', 'Pack-ExchangeKitCore.ps1', 'Pack-ExchangeKit.ps1', 'Pack-ScheduledKit.ps1', 'Pack-FileEngineKit.ps1') {
        $sp = Join-Path $root "scripts\$scriptName"
        $errors = $null
        [void][Management.Automation.Language.Parser]::ParseFile($sp, [ref]$null, [ref]$errors)
        Assert-True ($errors.Count -eq 0) "case 10 ($scriptName): parses with zero syntax errors"
        $text = Read-FileDoText -Path $sp
        Assert-True ($text.Contains('KitPackImmutability.ps1')) "case 10 ($scriptName): dot-sources KitPackImmutability.ps1"
        Assert-True ($text.Contains('AllowOverwriteSameVersion')) "case 10 ($scriptName): exposes -AllowOverwriteSameVersion"
        Assert-True ($text.Contains('Invoke-KitPackImmutabilityGuard')) "case 10 ($scriptName): calls Invoke-KitPackImmutabilityGuard"
        Assert-True ($text.Contains('Complete-KitPackCommit')) "case 10 ($scriptName): calls Complete-KitPackCommit"
        Assert-True ($text -match '-o\s+\$stageDir') "case 10 ($scriptName): packs into staging dir before feed"
    }
    $exchCorePackText = Read-FileDoText -Path (Join-Path $root 'scripts\Pack-ExchangeKitCore.ps1')
    foreach ($tok in 'Sza.ExchangeKit.Core.vbproj', 'sza-library.json', 'LICENSE.txt', 'lib/net48', 'lib/net8.0-windows', 'lib/net10.0-windows', 'fms-share-worker', 'zxing', 'BROADCAST-RESOURCE', 'DEVICE-EXCHANGE', 'ANYWHERE-ACCESS', 'REMOTE-CONTROL') {
        Assert-True ($exchCorePackText.IndexOf($tok, [StringComparison]::OrdinalIgnoreCase) -ge 0) "case 10 (Pack-ExchangeKitCore.ps1): retains token '$tok'"
    }
    $exchPackText = Read-FileDoText -Path (Join-Path $root 'scripts\Pack-ExchangeKit.ps1')
    foreach ($tok in 'Sza.ExchangeKit.Core', 'BROADCAST-RESOURCE', 'fms-share-worker.exe', 'buildTransitive/Sza.ExchangeKit.targets') {
        Assert-True ($exchPackText.IndexOf($tok, [StringComparison]::OrdinalIgnoreCase) -ge 0) "case 10 (Pack-ExchangeKit.ps1): retains token '$tok'"
    }
    $schedPackText = Read-FileDoText -Path (Join-Path $root 'scripts\Pack-ScheduledKit.ps1')
    Assert-True ($schedPackText.Contains("'Sza.FileEngineKit'")) 'case 10 (Pack-ScheduledKit.ps1): requires Sza.FileEngineKit dependency'
    $fePackText = Read-FileDoText -Path (Join-Path $root 'scripts\Pack-FileEngineKit.ps1')
    foreach ($tok in 'FileDoCli.ps1', 'Sza.FileEngineKit.vbproj', 'LICENSE.txt', '.sha256', 'MIT License', 'lib/net48', 'lib/net8.0-windows', 'lib/net10.0-windows', 'frameworkReference', 'dependency', 'sza.fileenginekit') {
        Assert-True ($fePackText.IndexOf($tok, [StringComparison]::OrdinalIgnoreCase) -ge 0) "case 10 (Pack-FileEngineKit.ps1): retains token '$tok'"
    }

    # 11. Project versions and sample host pins aligned
    $schedProj = [xml](Read-FileDoText -Path (Join-Path $root 'src\ScheduledKit\Sza.ScheduledKit.vbproj'))
    $schedVer = ($schedProj.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1)
    $exchProj = [xml](Read-FileDoText -Path (Join-Path $root 'src\ExchangeKit\Sza.ExchangeKit.vbproj'))
    $exchVer = ($exchProj.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1)
    $schedSampleText = Read-FileDoText -Path (Join-Path $root 'tests\ScheduledKit.SampleHost\ScheduledKit.SampleHost.vbproj')
    $exchSampleText = Read-FileDoText -Path (Join-Path $root 'tests\ExchangeKit.SampleHost\ExchangeKit.SampleHost.vbproj')
    Assert-True ([version]$schedVer -gt [version]'0.8.3') "case 11: Sza.ScheduledKit version ($schedVer) > 0.8.3"
    Assert-True ($schedSampleText -match "Include=""Sza\.ScheduledKit""\s+Version=""$([regex]::Escape($schedVer))""") "case 11: ScheduledKit.SampleHost pins $schedVer"
    Assert-True ($exchSampleText -match "Include=""Sza\.ExchangeKit""\s+Version=""$([regex]::Escape($exchVer))""") "case 11: ExchangeKit.SampleHost pins $exchVer"
} finally {
    Remove-FileDoItem -Path $work -Permanent -IgnoreErrors
}

if ($failures.Count -gt 0) {
    foreach ($f in $failures) { Write-Host "  FAIL $f" }
    Exit-Verdict 'KitPackImmutability' 1 "$($failures.Count) of $checks check(s) failed"
}
Exit-Verdict 'KitPackImmutability' 0 "$checks checks passed"
