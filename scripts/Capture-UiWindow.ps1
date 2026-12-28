<#
.SYNOPSIS
  Renders kit window review captures (headless over fixture data, local) or acceptance captures (-Shown, on the stage machine via windows-stage.ps1 run).
  Contract of the switches and of the verdict line: KIT_API.md section 7.7 (ticket FMSWIN-0393).
.EXAMPLE
  pwsh -NoProfile -File .\scripts\Capture-UiWindow.ps1 -Window settings -Theme light,dark -Scale 100,175 -Language ru,ar
#>
[CmdletBinding(DefaultParameterSetName = 'ByWindow')]
param(
    [Parameter(Mandatory, ParameterSetName = 'ByWindow')][string]$Window,
    [Parameter(Mandatory, ParameterSetName = 'ByManifest')][string]$Manifest,
    # Windows the captured package does not ship; their manifest targets are left out.
    [Parameter(ParameterSetName = 'ByManifest')][string[]]$ExcludeWindow,
    [Parameter(ParameterSetName = 'ByWindow')][string[]]$Page,
    [Parameter(ParameterSetName = 'ByWindow')][string[]]$Dialog,
    [string[]]$Theme = 'light',
    [string[]]$Scale = '100',
    [string[]]$Language = 'ru',
    [Parameter(ParameterSetName = 'ByWindow')][string[]]$Set,
    [Parameter(ParameterSetName = 'ByWindow')][string[]]$State = 'default',
    [Parameter(ParameterSetName = 'ByWindow')][string]$Size = 'default',
    [Alias('Profile')][ValidateSet('compact', 'ordinary')][string]$UiProfile = 'compact',
    [int]$Interface = 100,
    [int]$Text = 100,
    [Parameter(ParameterSetName = 'ByWindow')][switch]$Shown,
    [switch]$NoBuild,
    [string]$ProductDir = '',
    [string]$TestAssembly = '',
    [switch]$OwnProfile,
    [string]$OutDir = (Join-Path (Split-Path $PSScriptRoot -Parent) 'temp\ui-captures')
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\UiCapture.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'Capture-UiWindow' 2 'the script itself failed' }

if ($PSCmdlet.ParameterSetName -eq 'ByManifest') {
    $manifestPath = if ([System.IO.Path]::IsPathRooted($Manifest)) { $Manifest } else { Join-Path (Get-Location).Path $Manifest }
    $manifestPath = [System.IO.Path]::GetFullPath($manifestPath)
    $treeLabel = Get-TreeLabel $root
    Write-Subject 'Capture-UiWindow' "manifest $manifestPath; $treeLabel"
    if (-not (Test-FileDoPath -Path $manifestPath)) {
        Exit-Verdict 'Capture-UiWindow' 2 "manifest not found: $manifestPath"
    }
    $manifestObj = Read-FileDoText -Path $manifestPath | ConvertFrom-Json
    if (-not $manifestObj -or -not $manifestObj.targets -or @($manifestObj.targets).Count -eq 0) {
        Exit-Verdict 'Capture-UiWindow' 2 "manifest declares no targets: $manifestPath"
    }
    $mTheme = if ($PSBoundParameters.ContainsKey('Theme')) { Split-UiList $Theme } else { @($manifestObj.matrix.themes) }
    $mScale = if ($PSBoundParameters.ContainsKey('Scale')) { Split-UiList $Scale } else { @($manifestObj.matrix.scales | ForEach-Object { "$_" }) }
    $mLang = if ($PSBoundParameters.ContainsKey('Language')) { Split-UiList $Language } else { @($manifestObj.matrix.languages) }
    $mProfile = if ($PSBoundParameters.ContainsKey('UiProfile')) { $UiProfile } elseif ($manifestObj.matrix.profile) { [string]$manifestObj.matrix.profile } else { 'compact' }
    $mSet = if ($manifestObj.matrix.set) { [string]$manifestObj.matrix.set } else { 'live' }
    $resolvedOutManifest = if ([System.IO.Path]::IsPathRooted($OutDir)) { $OutDir } else { Join-Path (Get-Location).Path $OutDir }
    $resolvedOutManifest = [System.IO.Path]::GetFullPath($resolvedOutManifest)

    $groups = [System.Collections.Generic.List[object]]::new()
    $groupMap = @{}
    foreach ($t in @($manifestObj.targets)) {
        $w = [string]$t.window
        if ($w -in (Split-UiList $ExcludeWindow)) { continue }
        $k = [string]$t.kind
        $e = [string]$t.entry
        $st = if ($t.state) { [string]$t.state } else { 'default' }
        $gk = "$w|$k|$st"
        if (-not $groupMap.ContainsKey($gk)) {
            $g = [pscustomobject]@{ Window = $w; Kind = $k; State = $st; Entries = [System.Collections.Generic.List[string]]::new() }
            $groupMap[$gk] = $g
            $groups.Add($g)
        }
        if (-not $groupMap[$gk].Entries.Contains($e)) {
            $groupMap[$gk].Entries.Add($e)
        }
    }

    $results = [System.Collections.Generic.List[object]]::new()
    $firstGroup = $true
    foreach ($grp in $groups) {
        $entryParam = if ($grp.Kind -eq 'dialog') { '-Dialog' } else { '-Page' }
        $childArgs = @(
            '-Window', $grp.Window,
            $entryParam, ($grp.Entries -join ','),
            '-Theme', ($mTheme -join ','),
            '-Scale', ($mScale -join ','),
            '-Language', ($mLang -join ','),
            '-Set', $mSet,
            '-State', $grp.State,
            '-UiProfile', $mProfile,
            '-Interface', "$Interface",
            '-Text', "$Text",
            '-Shown',
            '-OutDir', $resolvedOutManifest
        )
        if ($NoBuild -or -not $firstGroup) { $childArgs += '-NoBuild' }
        if ($ProductDir) { $childArgs += @('-ProductDir', $ProductDir) }
        if ($TestAssembly) { $childArgs += @('-TestAssembly', $TestAssembly) }
        if ($OwnProfile) { $childArgs += '-OwnProfile' }
        $firstGroup = $false
        $res = Invoke-ChildCheck -Script $PSCommandPath -Arguments $childArgs
        $results.Add($res)
    }

    # A listed target that nothing can capture is a gap in the release gate, never a pass: a group that answered
    # NOT APPLICABLE becomes COULD NOT VERIFY here. An intentional gap belongs in the manifest's notCaptured list.
    foreach ($res in $results) {
        if ($res.NotApplicable) {
            $res.Code = 2
            $res.NotApplicable = $false
            $res.Verdict = "$($res.Name): COULD NOT VERIFY - a manifest target has no page, set or state to capture (fix the typo or move the gap to notCaptured)"
            Write-Host $res.Verdict -ForegroundColor Magenta
        }
    }

    $codes = @($results | ForEach-Object { [int]$_.Code })
    $agg = Get-AggregateCode $codes
    $passed = @($results | Where-Object { $_.Code -eq 0 }).Count
    $failed = @($results | Where-Object { $_.Code -ne 0 }).Count
    Exit-Verdict 'Capture-UiWindow' $agg "$passed/$($results.Count) manifest groups passed, $failed failed, $resolvedOutManifest"
}

$program = Get-UiWindowProgram -WindowId $Window
$themeList = Split-UiList $Theme
if (-not $themeList) { $themeList = @('light') }
foreach ($t in $themeList) {
    if ($t -notin 'light', 'dark', 'contrast') { throw "-Theme accepts light, dark, contrast; got '$t'" }
}
$scaleList = @(Split-UiList $Scale | ForEach-Object {
        if ($_ -notmatch '^\d{2,3}$') { throw "-Scale takes whole percents, got '$_'" }
        [int]$_ })
if (-not $scaleList) { $scaleList = @(100) }
$langList = Split-UiList $Language
if (-not $langList) { $langList = @('ru') }
$setList = Split-UiList $Set
$stateList = Split-UiList $State
if (-not $stateList) { $stateList = @('default') }
$pageList = Split-UiList $Page
$dialogList = Split-UiList $Dialog

$treeLabel = Get-TreeLabel $root
$modeWord = if ($Shown) { 'shown' } else { 'review' }
Write-Subject 'Capture-UiWindow' "$Window ($modeWord); $treeLabel"

$prevProductDir = $env:FMS_UI_CAPTURE_PRODUCT_DIR
$prevOwnProfile = $env:FMS_UI_CAPTURE_OWN_PROFILE
try {
if ($OwnProfile) {
    $env:FMS_UI_CAPTURE_OWN_PROFILE = '1'
}

if ($Shown) {
    if (-not $setList) {
        Exit-Verdict 'Capture-UiWindow' 2 '-Set is required with -Shown'
    }
    if ('live' -in $setList) {
        # FMS_UI_CAPTURE_PRODUCT_DIR: another folder with the built programs (a fresh publish or pushed stage dir); the product host reads it too.
        $productDir = if ($ProductDir) { $ProductDir } elseif ($env:FMS_UI_CAPTURE_PRODUCT_DIR) { $env:FMS_UI_CAPTURE_PRODUCT_DIR } else { Join-Path $root 'bin\Release' }
        # The test host runs from its own folder: a relative folder from the caller means nothing there, so the host gets the full path.
        $productDir = [System.IO.Path]::GetFullPath($productDir, (Get-Location).ProviderPath)
        $env:FMS_UI_CAPTURE_PRODUCT_DIR = $productDir
        if ($program -eq 'viewer') {
            $exeRel = 'FastMediaSorter_LITE.exe'
            $exePath = Join-Path $productDir $exeRel
        } elseif ($program -eq 'manager') {
            $exeRel = 'FastMediaSorterCompanion.exe'
            $exePath = Join-Path $productDir $exeRel
        } else {
            Exit-Verdict 'Capture-UiWindow' 2 "window '$Window' has no product host"
        }
        if (-not (Test-FileDoPath -Path $exePath -PathType Leaf)) {
            Exit-Verdict 'Capture-UiWindow' 2 "product folder ($productDir) has no $exeRel; run the build or pass -ProductDir"
        }
    }
}

$proj = Join-Path $root 'tests\Ui.Tests\Ui.Tests.vbproj'
$resolvedTestAssembly = ''
if ($TestAssembly) {
    $resolvedTestAssembly = Resolve-UiTestAssembly -RepoRoot $root -ExplicitPath $TestAssembly
    if (-not $resolvedTestAssembly) {
        Exit-Verdict 'Capture-UiWindow' 2 "pre-built test assembly not found: $TestAssembly"
    }
} elseif (-not (Test-FileDoPath -Path $proj -PathType Leaf) -or -not (Test-DotnetSdkAvailable)) {
    $resolvedTestAssembly = Resolve-UiTestAssembly -RepoRoot $root
    if (-not $resolvedTestAssembly) {
        if (-not (Test-FileDoPath -Path $proj -PathType Leaf)) {
            Exit-Verdict 'Capture-UiWindow' 2 'tests\Ui.Tests\Ui.Tests.vbproj is absent and no pre-built Ui.Tests.dll was found (pass -TestAssembly)'
        }
        Exit-Verdict 'Capture-UiWindow' 2 'dotnet SDK is unavailable and no pre-built Ui.Tests.dll was found (pass -TestAssembly)'
    }
}

$resolvedOut = if ([System.IO.Path]::IsPathRooted($OutDir)) { $OutDir } else { Join-Path (Get-Location).ProviderPath $OutDir }
$resolvedOut = [System.IO.Path]::GetFullPath($resolvedOut)

$work = Join-Path $env:TEMP 'fms-tests'
New-FileDoDirectory -Path $work | Out-Null
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$resultFile = Join-Path $work "ui-capture-$stamp.results.jsonl"
$request = Join-Path $work "ui-capture-$stamp.request.json"
$log = Join-Path $work "ui-capture-$stamp.log"

$requestJson = [ordered]@{
    window = $Window
    pages = @($pageList)
    dialogs = @($dialogList)
    themes = @($themeList)
    scales = @($scaleList)
    languages = @($langList)
    sets = @($setList)
    states = @($stateList)
    size = $Size
    profile = $UiProfile
    interface = $Interface
    text = $Text
    shown = [bool]$Shown
    outDir = $resolvedOut
    resultFile = $resultFile
    treeLabel = $treeLabel
} | ConvertTo-Json
[void](Write-FileDoText -Path $request -Text $requestJson -Replace -Encoding 'utf-8')

$filter = if ($Shown) { 'Kind=UiLayout&FullyQualifiedName~ShownCapture' } else { 'Kind=UiLayout&FullyQualifiedName~ReviewCapture' }
$logText = Invoke-UiTestHost -ProjectPath $proj -Filter $filter -Variable 'FMS_UI_CAPTURE_REQUEST' `
    -RequestPath $request -LogPath $log -NoBuild:$NoBuild -TestAssembly $resolvedTestAssembly -RepoRoot $root
} finally {
    [System.Environment]::SetEnvironmentVariable('FMS_UI_CAPTURE_PRODUCT_DIR', $prevProductDir, 'Process')
    [System.Environment]::SetEnvironmentVariable('FMS_UI_CAPTURE_OWN_PROFILE', $prevOwnProfile, 'Process')
}

if ($logText -match 'No test matches the given testcase filter') {
    Exit-Verdict 'Capture-UiWindow' 2 "no capture fact matched $filter"
}
if (-not (Test-FileDoPath -Path $resultFile)) {
    Exit-Verdict 'Capture-UiWindow' 2 "capture produced no result file: $log"
}

$rows = @(Read-FileDoLines -Path $resultFile | Where-Object { $_.Trim() } | ForEach-Object { $_ | ConvertFrom-Json })
if (-not $rows) {
    Exit-Verdict 'Capture-UiWindow' 2 "capture result file is empty: $log"
}

$blank = @($rows | Where-Object { $_.status -eq 'blank' })
if ($blank) {
    $detail = if ($blank[0].detail) { $blank[0].detail } else { 'blank render' }
    Exit-Verdict 'Capture-UiWindow' 2 $detail
}
$errors = @($rows | Where-Object { $_.status -eq 'error' })
if ($errors) {
    $detail = if ($errors[0].detail) { $errors[0].detail } else { "capture error: $log" }
    Exit-Verdict 'Capture-UiWindow' 2 $detail
}
$ok = @($rows | Where-Object { $_.status -eq 'ok' })
foreach ($capture in $ok) {
    if ($capture.detail) { Write-Host "  $($capture.detail)" }
}
if ($ok.Count -eq 1) {
    Exit-Verdict 'Capture-UiWindow' 0 "1 capture, $($ok[0].file)"
}
if ($ok.Count -gt 1) {
    Exit-Verdict 'Capture-UiWindow' 0 "$($ok.Count) captures, $resolvedOut"
}
Exit-NotApplicable 'Capture-UiWindow' "$Window has no such page, set or state"
