<#
.SYNOPSIS
    Fixture self-test of scripts/Test-UiKitConsumption.ps1: proves a clean consumer tree passes,
    planted source references, missing or split package pins, kit source reaching the program
    or the fallback, cleared or unregistered feeds, late or missing pack steps, a fork
    reference, and an InternalsVisibleTo grant to the independent consumer fail, and
    missing inputs or kit-side projects exit 2 (tickets FMSWIN-0577 and FMSWIN-0784).

.DESCRIPTION
    Writes throw-away repository trees under %TEMP% and runs scripts/Test-UiKitConsumption.ps1
    against each as a child process with -Root. Nothing in the repository is mutated.

    Ends in the shared one-line verdict (CHECK-VERDICT): exit 0 PASS / 1 FAIL / 2 COULD NOT VERIFY.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $RepoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $RepoRoot 'scripts\lib\FileDoCli.ps1')

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'UiKitConsumption' 2 'the self-test could not run'
}

Write-Subject 'UiKitConsumption' 'scripts/Test-UiKitConsumption.ps1 against throw-away consumer trees'

$Check = Join-Path $RepoRoot 'scripts\Test-UiKitConsumption.ps1'
if (-not (Test-FileDoPath -Path $Check -PathType Leaf)) {
    Exit-Verdict 'UiKitConsumption' 2 "check script missing: $Check"
}

$selfRes = if (Test-FileDoCliOption -Name 'query processes' -Option '--pid') { Invoke-FileDoJson -Operation 'query processes' -Arguments @('query', 'processes', '--pid', [string]$PID) -AllowExitCodes @(0) } else { $null }
$pwsh = if ($selfRes -and $selfRes.Ok -and $selfRes.Json.data -and $selfRes.Json.data.PSObject.Properties['processes'] -and @($selfRes.Json.data.processes).Count -gt 0 -and @($selfRes.Json.data.processes)[0].path) { [string](@($selfRes.Json.data.processes)[0].path) } else { (Get-Process -Id $PID).Path }
$work = Join-Path ([IO.Path]::GetTempPath()) ('fms-uikit-consumption-' + [guid]::NewGuid().ToString('N'))

$modernClean = @'
<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup>
    <Compile Include="..\**\*.vb" Exclude="..\UiKit\**;..\UiKitTokens\**;..\Modern\**" />
  </ItemGroup>
  <ItemGroup>
    <PackageReference Include="Sza.UiKit" Version="0.1.0" />
    <InternalsVisibleTo Include="Ui.Tests" />
  </ItemGroup>
</Project>
'@

$companionClean = @'
<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup>
    <PackageReference Include="Sza.UiKit" Version="0.1.0" />
    <Compile Include="..\UiKitHost\**\*.vb" Link="UiKitHost\%(RecursiveDir)%(Filename)%(Extension)" />
  </ItemGroup>
</Project>
'@

$uiTestsClean = @'
<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup>
    <PackageReference Include="Sza.UiKit" Version="0.1.0" />
    <ProjectReference Include="..\..\src\Modern\FastMediaSorter.Modern.vbproj" />
  </ItemGroup>
</Project>
'@

$nativeConsumerClean = @'
<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup>
    <PackageReference Include="Sza.UiKit" Version="0.1.0" />
  </ItemGroup>
</Project>
'@

$net48Clean = @'
<Project>
  <ItemGroup>
    <Compile Include="Main_Form.vb" />
  </ItemGroup>
</Project>
'@

$nugetClean = @'
<configuration>
  <packageSources>
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
    <add key="sza-uikit-local" value="dist\nuget" />
  </packageSources>
</configuration>
'@

$buildClean = @'
Write-Host "Packing Sza.UiKit into the local feed..."
& (Join-Path $SolutionDir "scripts\Pack-UiKit.ps1")
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$nuget = "nuget.exe"
& $nuget restore $SolutionFile -NonInteractive
'@

$ymlClean = @'
jobs:
  release:
    steps:
      - name: Pack Sza.UiKit into the local feed
        run: pwsh -NoProfile -File scripts/Pack-UiKit.ps1
      - name: Restore NuGet packages
        run: nuget restore FastMediaSorter.sln
'@

$kitRef = '<ProjectReference Include="..\UiKit\Sza.UiKit.vbproj" />'

$clean = @{
    'src/Modern/FastMediaSorter.Modern.vbproj'        = $modernClean
    'src/FastMediaSorterCompanion/FastMediaSorterCompanion.vbproj' = $companionClean
    'tests/Ui.Tests/Ui.Tests.vbproj'                  = $uiTestsClean
    'tests/UiKit.NativeConsumer/UiKit.NativeConsumer.vbproj' = $nativeConsumerClean
    'src/FastMediaSorter.vbproj'                       = $net48Clean
    'src/UiKit/Sza.UiKit.vbproj'                       = "<Project>`n  <Version>0.1.0</Version>`n</Project>`n"
    'nuget.config'                                     = $nugetClean
    'build.ps1'                                        = $buildClean
    '.github/workflows/release.yml'                    = $ymlClean
    '.gitignore'                                      = "dist/`n"
    'FastMediaSorter.sln'                              = "Project(...) = `"Sza.UiKit`", `"src\UiKit\Sza.UiKit.vbproj`", `"..`"`n"
    'src/UiKitGallery/UiKitGallery.vbproj'             = "<Project>`n  $kitRef`n</Project>`n"
    'src/UiKitTokens/UiKitTokens.vbproj'              = "<Project>`n  $kitRef`n</Project>`n"
}

$failures = [Collections.Generic.List[string]]::new()
$cases = 0

function Invoke-Case([string]$name, [int]$expectedCode, [string[]]$expectedFragments, [hashtable]$files) {
    $script:cases++
    $root = Join-Path $work "case$script:cases"
    [void](New-FileDoDirectory -Path $root)
    foreach ($key in $files.Keys) {
        $val = $files[$key]
        if ($null -eq $val) { continue }
        $full = Join-Path $root $key
        [void](Write-FileDoText -Path $full -Text ([string]$val) -Replace)
    }

    $out = @(& $pwsh -NoProfile -File $Check -Root $root 2>&1 | ForEach-Object { "$_" })
    $got = $LASTEXITCODE
    $text = $out -join "`n"
    $missing = @($expectedFragments | Where-Object { -not $text.Contains($_) })
    if ($got -eq $expectedCode -and $missing.Count -eq 0) {
        Write-Host "  ok    $name" -ForegroundColor Green
    } else {
        Write-Host "  WRONG $name (wanted exit $expectedCode, got exit $got; missing: $($missing -join ' | '))" -ForegroundColor Red
        $out | ForEach-Object { Write-Host "        $_" }
        $failures.Add($name)
    }
}

try {
    # 1. Clean tree: the package everywhere, the feed registered and packed first, no fork.
    Invoke-Case 'clean consumer tree passes' 0 @(
        'Test-UiKitConsumption: PASS (4 consumers pin Sza.UiKit 0.1.0 from the local feed'
    ) $clean

    # 2. Planted violations in one tree: source reference plus split pin and lost exclude in
    #    the Modern project, no package in the Companion, kit source in the fallback, a
    #    cleared feed, a late pack in build.ps1, no pack in the workflow, and a fork file.
    $bad = $clean.Clone()
    $bad['src/Modern/FastMediaSorter.Modern.vbproj'] = $modernClean.
        Replace('<Compile Include="..\**\*.vb" Exclude="..\UiKit\**;..\UiKitTokens\**;..\Modern\**" />', '<Compile Include="..\**\*.vb" />').
        Replace('Version="0.1.0"', 'Version="0.2.0"').
        Replace('<InternalsVisibleTo Include="Ui.Tests" />', '<InternalsVisibleTo Include="Ui.Tests" />' + "`n    $kitRef")
    $bad['src/FastMediaSorterCompanion/FastMediaSorterCompanion.vbproj'] = $companionClean.
        Replace('    <PackageReference Include="Sza.UiKit" Version="0.1.0" />' + "`n", '')
    $bad['src/FastMediaSorter.vbproj'] = $net48Clean.
        Replace('<Compile Include="Main_Form.vb" />', '<Compile Include="Main_Form.vb" />' + "`n    <Compile Include=`"..\UiKit\Rows\RowBody.vb`" />")
    $bad['nuget.config'] = $nugetClean.
        Replace('  <packageSources>', "  <packageSources>`n    <clear />")
    $bad['build.ps1'] = @'
Write-Host "Restoring..."
$nuget = "nuget.exe"
& $nuget restore $SolutionFile -NonInteractive
& (Join-Path $SolutionDir "scripts\Pack-UiKit.ps1")
'@
    $bad['.github/workflows/release.yml'] = @'
jobs:
  release:
    steps:
      - name: Restore NuGet packages
        run: nuget restore FastMediaSorter.sln
'@
    $bad['src/Other/Other.vbproj'] = "<Project>`n  $kitRef`n</Project>`n"
    Invoke-Case 'planted source reference, split pin, lost exclude, fallback kit source, cleared feed, late and missing pack steps, fork file' 1 @(
        'src\Modern\FastMediaSorter.Modern.vbproj: project reference to the kit'
        'src\FastMediaSorterCompanion\FastMediaSorterCompanion.vbproj: no PackageReference to Sza.UiKit'
        'the pinned Sza.UiKit version splits across consumers: 0.1.0, 0.2.0'
        'compile glob no longer excludes'
        'case-insensitive'
        "the net48 fallback lists no kit file"
        'hides machine-level sources'
        'build.ps1: the pack step runs after the first restore'
        '.github\workflows\release.yml: no Pack-UiKit.ps1 step'
        'src\Other\Other.vbproj: references the kit'
        'Test-UiKitConsumption: FAIL (11 violation(s)'
    ) $bad

    # A kit bumped past the pins: the pack step would produce no package they can restore.
    $stale = $clean.Clone()
    $stale['src/UiKit/Sza.UiKit.vbproj'] = "<Project>`n  <Version>0.2.0</Version>`n</Project>`n"
    Invoke-Case 'kit version ahead of the pins fails' 1 @(
        'consumers pin Sza.UiKit 0.1.0 but src\UiKit is at 0.2.0'
    ) $stale

    # 3. The Ui.Tests suite keeps a source reference while the program switched.
    $badTests = $clean.Clone()
    $badTests['tests/Ui.Tests/Ui.Tests.vbproj'] = $uiTestsClean.
        Replace('<PackageReference Include="Sza.UiKit" Version="0.1.0" />', '<ProjectReference Include="..\..\src\UiKit\Sza.UiKit.vbproj" />')
    Invoke-Case 'test suite back on the source project fails' 1 @(
        'tests\Ui.Tests\Ui.Tests.vbproj: project reference to the kit'
        'tests\Ui.Tests\Ui.Tests.vbproj: no PackageReference to Sza.UiKit'
    ) $badTests

    # 4. The independent consumer cannot receive friend access to package internals.
    $badConsumer = $clean.Clone()
    $badConsumer['tests/UiKit.NativeConsumer/UiKit.NativeConsumer.vbproj'] = $nativeConsumerClean.
        Replace('</ItemGroup>', '    <InternalsVisibleTo Include="UiKit.NativeConsumer" />' + "`n  </ItemGroup>")
    Invoke-Case 'native consumer friend grant fails' 1 @(
        'tests\UiKit.NativeConsumer\UiKit.NativeConsumer.vbproj: a consumer assembly must not receive an InternalsVisibleTo grant'
    ) $badConsumer

    # 4. A required input is missing: nothing was inspected.
    $noConfig = $clean.Clone()
    $noConfig['nuget.config'] = $null
    Invoke-Case 'missing nuget.config exits 2' 2 @(
        'required input missing: nuget.config'
        'Test-UiKitConsumption: COULD NOT VERIFY'
    ) $noConfig

    # 5. A kit-side project is missing: the fork scan has nothing to compare against.
    $noTokens = $clean.Clone()
    $noTokens['src/UiKitTokens/UiKitTokens.vbproj'] = $null
    Invoke-Case 'missing kit-side token generator exits 2' 2 @(
        'kit-side project missing'
        'Test-UiKitConsumption: COULD NOT VERIFY'
    ) $noTokens

    # 6. Pruned build/scratch/output folders with stray project files are skipped without failing.
    $pruned = $clean.Clone()
    $pruned['temp/scratch/Fake.vbproj'] = "<Project>`n  $kitRef`n</Project>`n"
    $pruned['dist/pkg/Fake.vbproj'] = "<Project>`n  $kitRef`n</Project>`n"
    $pruned['bin/Debug/Fake.vbproj'] = "<Project>`n  $kitRef`n</Project>`n"
    $pruned['obj/Debug/Fake.vbproj'] = "<Project>`n  $kitRef`n</Project>`n"
    Invoke-Case 'pruned scratch and build folders are skipped' 0 @(
        'Test-UiKitConsumption: PASS (4 consumers pin Sza.UiKit 0.1.0 from the local feed'
    ) $pruned
} finally {
    Remove-FileDoItem -Path $work -Permanent -IgnoreErrors
}

if ($failures.Count -gt 0) {
    Exit-Verdict 'UiKitConsumption' 1 "$($failures.Count) case(s) wrong: $($failures -join '; ')"
}
Exit-Verdict 'UiKitConsumption' 0 "clean tree passes, planted source references, split pins, fallback kit source, cleared feed, late and missing pack steps and a fork file rejected, missing inputs exit 2; run=$cases skipped=0"
