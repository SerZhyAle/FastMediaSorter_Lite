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
    # language:theme combinations to capture instead of the full languages x themes product, such as ru:light,ar:dark.
    [Parameter(ParameterSetName = 'ByManifest')][string[]]$Pairs,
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

# The folder of the built programs for a live set; a program without its exe ends the run.
function Set-CaptureProductDir([string[]]$Programs) {
    # FMS_UI_CAPTURE_PRODUCT_DIR: another folder with the built programs (a fresh publish or pushed stage dir); the product host reads it too.
    $dir = if ($ProductDir) { $ProductDir } elseif ($env:FMS_UI_CAPTURE_PRODUCT_DIR) { $env:FMS_UI_CAPTURE_PRODUCT_DIR } else { Join-Path $root 'bin\Release' }
    # The test host runs from its own folder: a relative folder from the caller means nothing there, so the host gets the full path.
    $dir = [System.IO.Path]::GetFullPath($dir, (Get-Location).ProviderPath)
    $env:FMS_UI_CAPTURE_PRODUCT_DIR = $dir
    foreach ($name in $Programs) {
        $exeRel = if ($name -eq 'viewer') { 'FastMediaSorter_LITE.exe' } elseif ($name -eq 'manager') { 'FastMediaSorterCompanion.exe' } else {
            Exit-Verdict 'Capture-UiWindow' 2 "program '$name' has no product host"
        }
        if (-not (Test-FileDoPath -Path (Join-Path $dir $exeRel) -PathType Leaf)) {
            Exit-Verdict 'Capture-UiWindow' 2 "product folder ($dir) has no $exeRel; run the build or pass -ProductDir"
        }
    }
}

# '' means: run the test project; otherwise the pre-built Ui.Tests.dll to run.
function Resolve-CaptureAssembly([string]$Project) {
    if ($TestAssembly) {
        $dll = Resolve-UiTestAssembly -RepoRoot $root -ExplicitPath $TestAssembly
        if (-not $dll) { Exit-Verdict 'Capture-UiWindow' 2 "pre-built test assembly not found: $TestAssembly" }
        return $dll
    }
    if ((Test-FileDoPath -Path $Project -PathType Leaf) -and (Test-DotnetSdkAvailable)) { return '' }
    $dll = Resolve-UiTestAssembly -RepoRoot $root
    if ($dll) { return $dll }
    if (-not (Test-FileDoPath -Path $Project -PathType Leaf)) {
        Exit-Verdict 'Capture-UiWindow' 2 'tests\Ui.Tests\Ui.Tests.vbproj is absent and no pre-built Ui.Tests.dll was found (pass -TestAssembly)'
    }
    Exit-Verdict 'Capture-UiWindow' 2 'dotnet SDK is unavailable and no pre-built Ui.Tests.dll was found (pass -TestAssembly)'
}

# The verdict of one result file: Code 0 or 2, and the line that says why.
function Get-CaptureOutcome([string]$ResultFile, [string]$Log) {
    if (-not (Test-FileDoPath -Path $ResultFile)) { return [pscustomobject]@{ Code = 2; Detail = "capture produced no result file: $Log"; Ok = @() } }
    $rows = @(Read-FileDoLines -Path $ResultFile | Where-Object { $_.Trim() } | ForEach-Object { $_ | ConvertFrom-Json })
    if (-not $rows) { return [pscustomobject]@{ Code = 2; Detail = "capture result file is empty: $Log"; Ok = @() } }
    $bad = @($rows | Where-Object { $_.status -eq 'blank' }) + @($rows | Where-Object { $_.status -eq 'error' })
    if ($bad) {
        $detail = if ($bad[0].detail) { $bad[0].detail } elseif ($bad[0].status -eq 'blank') { 'blank render' } else { "capture error: $Log" }
        return [pscustomobject]@{ Code = 2; Detail = $detail; Ok = @() }
    }
    return [pscustomobject]@{ Code = 0; Detail = ''; Ok = @($rows | Where-Object { $_.status -eq 'ok' }) }
}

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

    # One test host serves every group: each group and language:theme combination is one request of the batch.
    if ($mSet -ne 'live' -and -not (Split-UiList $mSet)) { Exit-Verdict 'Capture-UiWindow' 2 'the manifest names no set' }
    $combos = @(if ($Pairs) {
            foreach ($pair in @(Split-UiList $Pairs)) {
                if ($pair -notmatch '^(?<language>[^:]+):(?<theme>light|dark|contrast)$') { throw "-Pairs takes language:theme; got '$pair'" }
                [pscustomobject]@{ Languages = @($Matches.language); Themes = @($Matches.theme) }
            }
        } else { [pscustomobject]@{ Languages = @($mLang); Themes = @($mTheme) } })
    $work = Join-Path $env:TEMP 'fms-tests'
    New-FileDoDirectory -Path $work | Out-Null
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $request = Join-Path $work "ui-capture-$stamp.request.json"
    $log = Join-Path $work "ui-capture-$stamp.log"
    $treeLabel = Get-TreeLabel $root
    $index = 0
    $batch = @(foreach ($grp in $groups) {
            $index++
            $resultFile = Join-Path $work "ui-capture-$stamp-$index.results.jsonl"
            $grp | Add-Member -NotePropertyName ResultFile -NotePropertyValue $resultFile
            foreach ($combo in $combos) {
                [ordered]@{
                    window = $grp.Window
                    pages = @(if ($grp.Kind -ne 'dialog') { $grp.Entries })
                    dialogs = @(if ($grp.Kind -eq 'dialog') { $grp.Entries })
                    themes = @($combo.Themes)
                    scales = @($mScale | ForEach-Object { [int]$_ })
                    languages = @($combo.Languages)
                    sets = @(Split-UiList $mSet)
                    states = @(Split-UiList $grp.State)
                    size = 'default'
                    profile = $mProfile
                    interface = $Interface
                    text = $Text
                    shown = $true
                    outDir = $resolvedOutManifest
                    resultFile = $resultFile
                    treeLabel = $treeLabel
                }
            }
        })
    if (-not $batch.Count) { Exit-Verdict 'Capture-UiWindow' 2 'every manifest target is excluded' }
    [void](Write-FileDoText -Path $request -Text ([ordered]@{ shown = $true; batch = $batch } | ConvertTo-Json -Depth 6) -Replace -Encoding 'utf-8')

    $prevProductDir = $env:FMS_UI_CAPTURE_PRODUCT_DIR
    $prevOwnProfile = $env:FMS_UI_CAPTURE_OWN_PROFILE
    try {
        if ($OwnProfile) { $env:FMS_UI_CAPTURE_OWN_PROFILE = '1' }
        if ('live' -in (Split-UiList $mSet)) {
            Set-CaptureProductDir @($groups | ForEach-Object { Get-UiWindowProgram -WindowId $_.Window } | Select-Object -Unique)
        }
        $proj = Join-Path $root 'tests\Ui.Tests\Ui.Tests.vbproj'
        $assembly = Resolve-CaptureAssembly $proj
        $logText = Invoke-UiTestHost -ProjectPath $proj -Filter 'Kind=UiLayout&FullyQualifiedName~ShownCapture' -Variable 'FMS_UI_CAPTURE_REQUEST' `
            -RequestPath $request -LogPath $log -NoBuild:$NoBuild -TestAssembly $assembly -RepoRoot $root
    } finally {
        [System.Environment]::SetEnvironmentVariable('FMS_UI_CAPTURE_PRODUCT_DIR', $prevProductDir, 'Process')
        [System.Environment]::SetEnvironmentVariable('FMS_UI_CAPTURE_OWN_PROFILE', $prevOwnProfile, 'Process')
    }
    if ($logText -match 'No test matches the given testcase filter') {
        Exit-Verdict 'Capture-UiWindow' 2 'no capture fact matched the shown captures'
    }

    $codes = @(foreach ($grp in $groups) {
            $outcome = Get-CaptureOutcome $grp.ResultFile $log
            # A listed target that nothing can capture is a gap in the release gate, never a pass. An intentional gap
            # belongs in the manifest's notCaptured list.
            if ($outcome.Code -eq 0 -and -not $outcome.Ok.Count) {
                $outcome.Code = 2
                $outcome.Detail = 'a manifest target has no page, set or state to capture (fix the typo or move the gap to notCaptured)'
            }
            $line = if ($outcome.Code -eq 0) { "PASS - $($outcome.Ok.Count) captures" } else { "COULD NOT VERIFY - $($outcome.Detail)" }
            Write-Host "  $($grp.Window) $($grp.Kind) $($grp.State): $line"
            foreach ($capture in $outcome.Ok) { if ($capture.detail) { Write-Host "    $($capture.detail)" } }
            $outcome.Code
        })
    $passed = @($codes | Where-Object { $_ -eq 0 }).Count
    Exit-Verdict 'Capture-UiWindow' (Get-AggregateCode $codes) "$passed/$($codes.Count) manifest groups passed, $($codes.Count - $passed) failed, $resolvedOutManifest"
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
        Set-CaptureProductDir @($program)
    }
}

$proj = Join-Path $root 'tests\Ui.Tests\Ui.Tests.vbproj'
$resolvedTestAssembly = Resolve-CaptureAssembly $proj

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

$outcome = Get-CaptureOutcome $resultFile $log
if ($outcome.Code -ne 0) { Exit-Verdict 'Capture-UiWindow' $outcome.Code $outcome.Detail }
$ok = @($outcome.Ok)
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
