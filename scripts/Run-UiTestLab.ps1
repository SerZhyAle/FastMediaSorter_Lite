<#
.SYNOPSIS
  Runs one UI/UX test-lab round: captures the built program's windows over the reference matrix and rebuilds the review gallery.
.DESCRIPTION
  The lab manual is docs/guides/UI_UX_TEST_LAB.md (FMSWIN-0654). The workspace is stable (default temp\ui-lab):
  captures land in captures\, the gallery page is index.html, one JSON line per round is appended to runs.jsonl, and
  the round's filtered target list is kept in lab-manifest.json. Targets come from the reference manifest
  (scripts\ui-standard-gallery.json): -Program picks one program's windows (viewer first, manager next, all = the whole
  manifest), -Window narrows the round to chosen windows so a fix can refresh one window in place - a re-capture
  replaces its picture and the gallery always shows the newest set.

  A round runs scripts\Capture-UiWindow.ps1 in its -Manifest mode (every target really shown by the built program,
  KIT_API 7.7) and then scripts\Build-UiGallery.ps1 -ReferenceManifest over the same folder. A round needs the desktop:
  an unlocked interactive session, no running copy of the program, a monitor at each matrix scale, the programs built
  under bin\Release (or FMS_UI_CAPTURE_PRODUCT_DIR), and the capture-profile rules of KIT_API 7.7 (a disposable
  capture profile, or FMS_UI_CAPTURE_OWN_PROFILE=1 in the owner's account). The first round builds the capture host
  (tests\Ui.Tests); -NoBuild reuses the built host, which needs scripts\Pack-UiKit.ps1 run once beforehand (FMSWIN-0576).
.EXAMPLE
  pwsh -NoProfile -File .\scripts\Run-UiTestLab.ps1                     # the viewer step: every viewer target of the matrix
  pwsh -NoProfile -File .\scripts\Run-UiTestLab.ps1 -Window settings,ask # refresh chosen windows after a fix
  pwsh -NoProfile -File .\scripts\Run-UiTestLab.ps1 -Program manager    # the Share Manager windows of the same manifest
  pwsh -NoProfile -File .\scripts\Run-UiTestLab.ps1 -Plan              # resolve and list the round, capture nothing
.NOTES
  Exit codes (CHECK-VERDICT): 0 the round's captures and gallery passed, 1 a capture group or the gallery failed,
  2 the lab could not run (missing build, manifest, dotnet, non-interactive session). -Plan lists the resolved
  groups and answers NOT APPLICABLE (exit 0): its work is switched off on purpose, so it is never read as a pass.
#>
[CmdletBinding()]
param(
    [ValidateSet('viewer', 'manager', 'all')][string]$Program = 'viewer',
    [string[]]$Window,
    [string[]]$Scale,
    [string]$Manifest = 'scripts\ui-standard-gallery.json',
    [string]$OutDir = 'temp\ui-lab',
    [string]$ProductDir = '',
    [string]$TestAssembly = '',
    [switch]$OwnProfile,
    [switch]$NoBuild,
    [switch]$SkipGallery,
    [switch]$Plan
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\UiCapture.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'Run-UiTestLab' 2 'the script itself failed' }

$manifestPath = if ([System.IO.Path]::IsPathRooted($Manifest)) { $Manifest } else { Join-Path $root $Manifest }
$manifestPath = [System.IO.Path]::GetFullPath($manifestPath)
if (-not (Test-FileDoPath -Path $manifestPath -PathType Leaf)) {
    Exit-Verdict 'Run-UiTestLab' 2 "reference manifest not found: $manifestPath"
}
$manifestObj = Read-FileDoText -Path $manifestPath | ConvertFrom-Json
if (-not $manifestObj -or -not $manifestObj.targets -or @($manifestObj.targets).Count -eq 0) {
    Exit-Verdict 'Run-UiTestLab' 2 "the reference manifest declares no targets: $manifestPath"
}
if (-not $manifestObj.matrix) {
    Exit-Verdict 'Run-UiTestLab' 2 "the reference manifest declares no matrix: $manifestPath"
}

# The window sets of each program ('viewer' is the floating-chrome surface of the viewer program;
# 'external-control' is captured through Share Manager per Get-UiWindowProgram).
$programs = Get-UiWindowPrograms
$viewerWindows = @($programs['viewer']) + @('viewer')
$managerWindows = @($programs['manager']) + @('external-control')
$selected = switch ($Program) {
    'viewer' { $viewerWindows; break }
    'manager' { $managerWindows; break }
    'all' { $viewerWindows + $managerWindows; break }
}

$targets = @($manifestObj.targets | Where-Object { [string]$_.window -in $selected })
$windowList = @(Split-UiList $Window)
if ($windowList) {
    $unknown = @($windowList | Where-Object { $_ -notin $selected })
    if ($unknown) {
        Exit-Verdict 'Run-UiTestLab' 2 ("window(s) $($unknown -join ', ') do not belong to program '$Program'; " +
            "its windows: $($selected -join ', ')")
    }
    $targets = @($targets | Where-Object { [string]$_.window -in $windowList })
    foreach ($w in $windowList) {
        if (-not @($targets | Where-Object { [string]$_.window -eq $w }).Count) {
            Exit-Verdict 'Run-UiTestLab' 2 "the reference manifest declares no target for window '$w'"
        }
    }
}
if (-not $targets.Count) {
    Exit-Verdict 'Run-UiTestLab' 2 "the reference manifest declares no target for program '$Program'"
}

# One group per window, kind and state - the same grouping the capture runner's -Manifest mode walks.
$groups = [System.Collections.Generic.List[object]]::new()
$groupMap = @{}
foreach ($t in $targets) {
    $w = [string]$t.window
    $k = [string]$t.kind
    $e = [string]$t.entry
    $st = if ($t.state) { [string]$t.state } else { 'default' }
    $gk = "$w|$k|$st"
    if (-not $groupMap.ContainsKey($gk)) {
        $g = [pscustomobject]@{ Window = $w; Kind = $k; State = $st; Entries = [System.Collections.Generic.List[string]]::new() }
        $groupMap[$gk] = $g
        $groups.Add($g)
    }
    if (-not $groupMap[$gk].Entries.Contains($e)) { $groupMap[$gk].Entries.Add($e) }
}

$outRoot = if ([System.IO.Path]::IsPathRooted($OutDir)) { $OutDir } else { Join-Path $root $OutDir }
$outRoot = [System.IO.Path]::GetFullPath($outRoot)
$capturesDir = Join-Path $outRoot 'captures'
$indexPath = Join-Path $outRoot 'index.html'
$runsFile = Join-Path $outRoot 'runs.jsonl'
$labManifest = Join-Path $outRoot 'lab-manifest.json'
[void](New-FileDoDirectory -Path $capturesDir)
[void](Write-FileDoText -Path $labManifest -Text (([ordered]@{ matrix = $manifestObj.matrix; targets = $targets } | ConvertTo-Json -Depth 8) + [Environment]::NewLine) -Replace)

$scaleList = @(Split-UiList $Scale)
foreach ($sc in $scaleList) {
    if ($sc -notmatch '^\d{2,3}$') {
        Exit-Verdict 'Run-UiTestLab' 2 "invalid -Scale value '$sc'; expected whole percents"
    }
}

$matrix = $manifestObj.matrix
$activeScales = if ($scaleList.Count -gt 0) { $scaleList } else { @($matrix.scales | ForEach-Object { "$_" }) }
$matrixText = "themes $(@($matrix.themes) -join '/'), scales $($activeScales -join '/') %, languages $(@($matrix.languages) -join '/'), set $($matrix.set), profile $($matrix.profile)"
$treeLabel = Get-TreeLabel $root
Write-Subject 'Run-UiTestLab' "program '$Program' ($($selected -join ', ')); $($targets.Count) targets in $($groups.Count) groups; $matrixText; $treeLabel"

if ($Plan) {
    foreach ($g in $groups) {
        Write-Host ("  {0} / {1} [{2}]: {3}" -f $g.Window, $g.State, $g.Kind, ($g.Entries -join ', '))
    }
    Write-Host "  workspace: $outRoot"
    Write-Host "  captures : Capture-UiWindow.ps1 -Manifest lab-manifest.json -OutDir captures"
    Write-Host "  gallery  : Build-UiGallery.ps1 -ReferenceManifest ui-standard-gallery.json -Dir captures -Out index.html"
    Exit-NotApplicable 'Run-UiTestLab' "plan only: $($groups.Count) groups over $($targets.Count) targets for program '$Program'; nothing was captured"
}

if (-not [Environment]::UserInteractive) {
    Exit-Verdict 'Run-UiTestLab' 2 'the session is not interactive; a lab round shows real windows on the desktop'
}
$resolvedTestAssembly = Resolve-UiTestAssembly -RepoRoot $root -ExplicitPath $TestAssembly
if ($TestAssembly -and -not $resolvedTestAssembly) {
    Exit-Verdict 'Run-UiTestLab' 2 "pre-built test assembly not found: $TestAssembly"
}
if (-not $resolvedTestAssembly -and -not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Exit-Verdict 'Run-UiTestLab' 2 'dotnet is not on PATH and no pre-built Ui.Tests.dll was found'
}
$productDir = if ($ProductDir) { $ProductDir } elseif ($env:FMS_UI_CAPTURE_PRODUCT_DIR) { $env:FMS_UI_CAPTURE_PRODUCT_DIR } else { Join-Path $root 'bin\Release' }
$productDir = [System.IO.Path]::GetFullPath($productDir, (Get-Location).ProviderPath)
$neededExe = if ($Program -eq 'viewer') { @('FastMediaSorter_LITE.exe') }
             elseif ($Program -eq 'manager') { @('FastMediaSorterCompanion.exe') }
             else { @('FastMediaSorter_LITE.exe', 'FastMediaSorterCompanion.exe') }
foreach ($exe in $neededExe) {
    if (-not (Test-FileDoPath -Path (Join-Path $productDir $exe) -PathType Leaf)) {
        Exit-Verdict 'Run-UiTestLab' 2 "$productDir has no $exe; run .\build.ps1 first"
    }
}

$watch = [Diagnostics.Stopwatch]::StartNew()
$results = [System.Collections.Generic.List[object]]::new()

$capArgs = @('-Manifest', $labManifest, '-OutDir', $capturesDir)
if ($scaleList.Count -gt 0) { $capArgs += @('-Scale', ($scaleList -join ',')) }
if ($NoBuild) { $capArgs += '-NoBuild' }
if ($ProductDir) { $capArgs += @('-ProductDir', $productDir) }
if ($TestAssembly) { $capArgs += @('-TestAssembly', $resolvedTestAssembly) }
if ($OwnProfile) { $capArgs += '-OwnProfile' }
$cap = Invoke-ChildCheck -Script (Join-Path $PSScriptRoot 'Capture-UiWindow.ps1') -Arguments $capArgs
$results.Add($cap)

$gal = $null
if (-not $SkipGallery) {
    $galArgs = @('-ReferenceManifest', $manifestPath, '-Dir', $capturesDir, '-Out', $indexPath)
    $gal = Invoke-ChildCheck -Script (Join-Path $PSScriptRoot 'Build-UiGallery.ps1') -Arguments $galArgs
    $results.Add($gal)
}
$watch.Stop()

[void](Add-FileDoDataRecord -Path $runsFile -Record ([ordered]@{
    at = (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')
    program = $Program
    windows = @($targets | ForEach-Object { [string]$_.window } | Sort-Object -Unique)
    scales = @($activeScales)
    targets = $targets.Count
    groups = $groups.Count
    captures = [int]$cap.Code
    gallery = if ($gal) { [int]$gal.Code } else { $null }
    minutes = [int][Math]::Round($watch.Elapsed.TotalMinutes)
}))

$agg = Get-AggregateCode @($results | ForEach-Object { [int]$_.Code })
$detail = "$($targets.Count) targets in $($groups.Count) groups for program '$Program'; $($cap.Verdict)"
if ($gal) { $detail += "; $($gal.Verdict)" }
$detail += "; gallery: $indexPath"
Exit-Verdict 'Run-UiTestLab' $agg $detail
