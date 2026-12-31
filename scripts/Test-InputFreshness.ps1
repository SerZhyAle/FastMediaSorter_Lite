<#
.SYNOPSIS
    Refuses a stale local Sza.UiKit package before any check or build step uses it (FMSWIN-1617).

.DESCRIPTION
    scripts/Release.ps1, scripts/Build-OfflineRelease.ps1 and scripts/Run-AllTests.ps1 take the kit
    from dist\nuget and never pack it, so they call this first. -SelfTest runs the fixtures of
    scripts/lib/Freshness.ps1, the test output half (tests/Integration/ReleaseVisualGate.ps1) included.
    Exit codes: 0 - fresh; 1 - stale or missing (the line names the file); 2 - could not verify.
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [switch]$SelfTest
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\Freshness.ps1')
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'Test-InputFreshness' 2 'the freshness check itself failed'
}

if (-not $SelfTest) {
    $problems = @(Get-KitPackageProblems $Root)
    if ($problems.Count) {
        foreach ($problem in $problems) { Write-Host "  STALE: $problem" }
        Write-Host '  fix: pwsh -NoProfile -File scripts/Pack-UiKit.ps1 (a changed kit needs a new <Version> and pins)'
        Exit-Verdict 'Test-InputFreshness' 1 "$($problems[0])"
    }
    Exit-Verdict 'Test-InputFreshness' 0 'the Sza.UiKit package matches its sources'
}

$fixture = Join-Path ([IO.Path]::GetTempPath()) ('fms-fresh-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$failures = [Collections.Generic.List[string]]::new()
$old = [DateTime]::UtcNow.AddHours(-2)
$built = [DateTime]::UtcNow.AddHours(-1)
function Set-Fixture([string]$Path, [string]$Text, [DateTime]$Time) {
    $full = Join-Path $fixture $Path
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $full)) # native: throwaway fixture
    [IO.File]::WriteAllText($full, $Text)
    [IO.File]::SetLastWriteTimeUtc($full, $Time)
}
function Assert-Problem([string]$Name, [object[]]$Problems, [string]$Expected) {
    $text = @($Problems) -join '; '
    if ($Expected) { if (-not $text.Contains($Expected)) { $failures.Add("$Name expected '$Expected', got '$text'") } }
    elseif ($text) { $failures.Add("$Name expected fresh, got '$text'") }
}
try {
    Set-Fixture 'src/UiKit/Sza.UiKit.vbproj' '<Project><PropertyGroup><Version>1.0201</Version></PropertyGroup></Project>' $old
    Set-Fixture 'src/UiKit/Rows.xaml' 'a' $old
    Assert-Problem 'kit-missing' @(Get-KitPackageProblems $fixture) 'Sza.UiKit.1.201.nupkg is missing'
    Set-Fixture 'dist/nuget/Sza.UiKit.1.201.nupkg' 'p' $built
    Assert-Problem 'kit-fresh-by-time' @(Get-KitPackageProblems $fixture) ''
    Set-Fixture 'src/UiKit/Rows.xaml' 'b' ([DateTime]::UtcNow)
    Assert-Problem 'kit-stale-by-time' @(Get-KitPackageProblems $fixture) 'src/UiKit/Rows.xaml'
    Set-Fixture 'dist/nuget/Sza.UiKit.1.201.nupkg.sources' (ConvertTo-KitStampText (Get-KitSourceStamp $fixture)) $built
    Assert-Problem 'kit-stamped' @(Get-KitPackageProblems $fixture) ''
    Set-Fixture 'src/UiKit/Rows.xaml' 'c' $old
    Assert-Problem 'kit-stamp-mismatch' @(Get-KitPackageProblems $fixture) 'older src/UiKit/Rows.xaml'

    Set-Fixture 'tests/T/T.vbproj' '<Project><ItemGroup><Compile Include="..\..\src\Linked\*.vb" /><ProjectReference Include="..\..\src\Lib\Lib.vbproj" /></ItemGroup></Project>' $old
    Set-Fixture 'src/Lib/Lib.vbproj' '<Project />' $old
    Set-Fixture 'src/Lib/A.vb' 'a' $old
    Set-Fixture 'src/Linked/B.vb' 'b' $old
    Set-Fixture 'src/Linked/VersionInfo.vb' 'v' ([DateTime]::UtcNow)
    Set-Fixture 'tests/T/bin/Debug/T.dll' 't' $built
    Set-Fixture 'tests/T/bin/Debug/Lib.dll' 'l' $built
    $check = { @(Get-TestOutputProblems $fixture 'tests/T/T.vbproj' 'tests/T/bin/Debug/T.dll') }
    Assert-Problem 'test-fresh' (& $check) ''
    Set-Fixture 'src/Linked/B.vb' 'b2' ([DateTime]::UtcNow)
    Assert-Problem 'test-stale-linked' (& $check) 'src/Linked/B.vb'
    Set-Fixture 'src/Linked/B.vb' 'b' $old
    Set-Fixture 'src/Lib/A.vb' 'a2' ([DateTime]::UtcNow)
    Assert-Problem 'test-stale-reference' (& $check) 'src/Lib/A.vb'
} finally {
    if ([IO.Directory]::Exists($fixture)) { [IO.Directory]::Delete($fixture, $true) } # native: this run's own fixture
}
if ($failures.Count) {
    foreach ($failure in $failures) { Write-Host "  $failure" }
    Exit-Verdict 'Test-InputFreshness' 1 "self-test: $($failures.Count) fixture(s) failed"
}
Exit-Verdict 'Test-InputFreshness' 0 'self-test: all freshness fixtures passed'
