<#
.SYNOPSIS
    Runs and records the release UI checks on STAGING, or self-tests the release gate wiring.

.DESCRIPTION
    The release run transfers only the versioned app stage, prebuilt test outputs, the UI scripts
    and their declared assets. windows-stage.ps1 owns the device lease and releases it on every
    return path. The default invocation is the fast offline regression check.
#>
[CmdletBinding(DefaultParameterSetName = 'SelfTest')]
param(
    [Parameter(ParameterSetName = 'Run', Mandatory)][switch]$Run,
    [Parameter(ParameterSetName = 'SelfTest')][switch]$SelfTest,
    [Parameter(ParameterSetName = 'Run', Mandatory)][ValidatePattern('^\d{2}\.\d{1,2}\.\d{1,2}\.\d{4}$')][string]$Version,
    [Parameter(ParameterSetName = 'Run', Mandatory)][string]$ProductDir,
    [Parameter(ParameterSetName = 'Run', Mandatory)][string]$EvidenceDir,
    [string]$StageScript = $(if ($env:SZA_WINDOWS_STAGE_SCRIPT) { $env:SZA_WINDOWS_STAGE_SCRIPT } else { 'P:\WEB\sza-unified-rules\tools\harness\devices\windows-stage.ps1' })
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)

function Convert-StageExitToCheckCode([int]$ExitCode) {
    if ($ExitCode -eq 0) { return 0 }
    if ($ExitCode -eq 1) { return 1 }
    # windows-stage uses 2 for could-not-verify and 3 for a busy lease. The CHECK-VERDICT
    # contract has only 0/1/2, so retain the exact stage code in the detail and aggregate as 2.
    return 2
}

function Write-VisualVerdict([int]$Code, [string]$Detail) {
    $word = switch ($Code) { 0 { 'PASS' } 1 { 'FAIL' } default { 'COULD NOT VERIFY' } }
    Write-Output "ReleaseVisualGate: $word ($Detail)"
    exit $Code
}

function Invoke-StageTool([string[]]$Arguments) {
    $pwsh = (Get-Process -Id $PID).Path
    $lines = @(& $pwsh -NoLogo -NoProfile -File $StageScript @Arguments 2>&1 | ForEach-Object { "$_" })
    return [pscustomobject]@{ Code = $LASTEXITCODE; Lines = $lines }
}

function Resolve-TestOutput([string[]]$Candidates) {
    foreach ($candidate in $Candidates) {
        $path = Join-Path $repoRoot $candidate
        if (Test-Path -LiteralPath $path -PathType Leaf) { return $path }
    }
    return ''
}

if (-not $Run) {
    $release = Get-Content -LiteralPath (Join-Path $repoRoot 'scripts\Release.ps1') -Raw
    $buildAt = $release.IndexOf("Invoke-Step `"Local package build", [StringComparison]::Ordinal)
    $gateAt = $release.IndexOf("'..\tests\Integration\ReleaseVisualGate.ps1'", [StringComparison]::Ordinal)
    $artifactAt = $release.IndexOf("Invoke-Step `"The staged packages hold neither conformance verb", [StringComparison]::Ordinal)
    $verdictAt = $release.IndexOf('# --- The verdict', [StringComparison]::Ordinal)
    $tagGuardAt = $release.IndexOf('if ($code -ne 0)', $verdictAt, [StringComparison]::Ordinal)
    $tagAt = $release.IndexOf("Step `"Creating and pushing the tag", $tagGuardAt, [StringComparison]::Ordinal)
    . (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
    $cases = @(
        @{ Stage = 0; Expected = 0 },
        @{ Stage = 1; Expected = 1 },
        @{ Stage = 2; Expected = 2 },
        @{ Stage = 3; Expected = 2 },
        @{ Stage = 124; Expected = 2 }
    )
    $mappingOk = @($cases | Where-Object { (Convert-StageExitToCheckCode $_.Stage) -ne $_.Expected }).Count -eq 0
    $skipsFailClosed = $release.Contains("Add-Step 'ReleaseVisualGate' `$null 'skipped'") -and
        $release.Contains("Add-Step 'ReleaseVisualGate' `$null 'not run'") -and
        $release.Contains('if ($code -eq 0 -and $missing.Count -gt 0) { $code = 2 }')
    $visualPassRequired = $release.Contains("Invoke-Step `"STAGING visual and UI checks`" '..\tests\Integration\ReleaseVisualGate.ps1'") -and
        $release.Contains('if (@($packageChecks | Where-Object { $_.Code -ne 0 }).Count -eq 0) {') -and
        $release.Contains('$ran     = @($steps | Where-Object { $null -ne $_.Code })') -and
        $release.Contains('$code    = Get-AggregateCode @($ran | ForEach-Object Code)') -and
        $release.Contains("Add-Step 'ReleaseVisualGate' `$null 'not run' 'not run - a package artifact check did not pass'")
    $aggregateOk = (Get-AggregateCode @((Convert-StageExitToCheckCode 0), 0)) -eq 0 -and
        (Get-AggregateCode @((Convert-StageExitToCheckCode 1), 0)) -eq 1 -and
        (Get-AggregateCode @((Convert-StageExitToCheckCode 2), 0)) -eq 2 -and
        (Get-AggregateCode @((Convert-StageExitToCheckCode 3), 0)) -eq 2
    if (-not $mappingOk -or -not $skipsFailClosed -or -not $visualPassRequired -or -not $aggregateOk -or $buildAt -lt 0 -or $gateAt -le $artifactAt -or $artifactAt -le $buildAt -or $verdictAt -le $gateAt -or $tagGuardAt -lt $verdictAt -or $tagAt -le $tagGuardAt) {
        Write-VisualVerdict 1 'release ordering or stage failure mapping regression'
    }
    Write-VisualVerdict 0 'visual PASS is required; failure, unverifiable, busy, timeout and skipped cases block the release verdict before tag creation'
}

$productFull = [IO.Path]::GetFullPath($ProductDir, $repoRoot)
$evidenceFull = [IO.Path]::GetFullPath($EvidenceDir, $repoRoot)
if (-not (Test-Path -LiteralPath $StageScript -PathType Leaf)) { Write-VisualVerdict 2 "windows-stage.ps1 missing: $StageScript" }
if (-not (Test-Path -LiteralPath (Join-Path $productFull 'FastMediaSorter_LITE.exe') -PathType Leaf)) { Write-VisualVerdict 2 "release viewer missing from $productFull" }
if (Test-Path -LiteralPath $evidenceFull) { Write-VisualVerdict 2 "evidence directory already exists and is preserved: $evidenceFull" }

$liteTests = Resolve-TestOutput @(
    'tests\Lite.Tests\bin\Release\net10.0-windows\Lite.Tests.dll',
    'tests\Lite.Tests\bin\Debug\net10.0-windows\Lite.Tests.dll'
)
$managerTests = Resolve-TestOutput @(
    'tests\Companion.Tests\bin\Release\net10.0-windows10.0.19041\Companion.Tests.dll',
    'tests\Companion.Tests\bin\Debug\net10.0-windows10.0.19041\Companion.Tests.dll'
)
$uiTests = Resolve-TestOutput @(
    'tests\Ui.Tests\bin\Debug\net10.0-windows10.0.19041\Ui.Tests.dll',
    'tests\Ui.Tests\bin\Release\net10.0-windows10.0.19041\Ui.Tests.dll'
)
foreach ($required in @($liteTests, $managerTests, $uiTests)) {
    if (-not $required -or -not (Test-Path -LiteralPath $required -PathType Leaf)) {
        Write-VisualVerdict 2 "required prebuilt UI test input is missing: $required"
    }
}

$null = New-Item -ItemType Directory -Path (Split-Path -Parent $evidenceFull) -Force
$workName = "fms-release-visual-$Version-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
$workEvidence = "temp/FMSWIN-1017/$Version/evidence"
$localRunner = Join-Path (Split-Path -Parent $evidenceFull) 'Run-VisualChecks.ps1'
if (Test-Path -LiteralPath $localRunner) { Write-VisualVerdict 2 "stage runner already exists and is preserved: $localRunner" }

$stageRunner = @'
param([string]$ProductDir, [string]$EvidenceDir, [string]$Version, [string]$UiTestAssembly)
$ErrorActionPreference = 'Continue'
$env:DOTNET_CLI_UI_LANGUAGE = 'en'
$env:VSLANG = '1033'
$workRoot = (Get-Location).Path
$ProductDir = [IO.Path]::GetFullPath($ProductDir, $workRoot)
$EvidenceDir = [IO.Path]::GetFullPath($EvidenceDir, $workRoot)
$UiTestAssembly = [IO.Path]::GetFullPath($UiTestAssembly, $workRoot)
$records = [Collections.Generic.List[object]]::new()
$failed = $false
$unverified = $false
function Invoke-Recorded([string]$Name, [string]$Command, [scriptblock]$Action, [switch]$RequireTestCount) {
    Write-Output "== $Name =="
    Write-Output "COMMAND: $Command"
    $output = @(& $Action 2>&1 | ForEach-Object { $line = "$_"; [Console]::WriteLine($line); $line })
    $exit = $LASTEXITCODE
    if ($null -eq $exit) { $exit = 0 }
    $detail = ($output -join "`n")
    $count = 0
    foreach ($match in [regex]::Matches($detail, '(?im)(?:Total tests:\s*|Total:\s*|Всего тестов:\s*)(\d+)')) { $count = [Math]::Max($count, [int]$match.Groups[1].Value) }
    $code = if ($exit -eq 0) { 0 } elseif ($exit -eq 1) { 1 } else { 2 }
    if ($RequireTestCount -and $count -lt 1 -and $code -eq 0) { $code = 2 }
    $verdict = switch ($code) { 0 { 'PASS' } 1 { 'FAIL' } default { 'COULD NOT VERIFY' } }
    $records.Add([pscustomobject]@{ name = $Name; command = $Command; exitCode = $exit; tests = $count; verdict = $verdict })
    Write-Output "$Name`: $verdict (exit $exit; tests $count)"
    if ($code -eq 1) { $script:failed = $true }
    if ($code -eq 2) { $script:unverified = $true }
}

function Pick-Assembly([string[]]$Candidates) {
    foreach ($c in $Candidates) {
        $full = [IO.Path]::GetFullPath($c, $workRoot)
        if (Test-Path -LiteralPath $full -PathType Leaf) { return $full }
    }
    return ''
}

New-Item -ItemType Directory -Force -Path $EvidenceDir | Out-Null
$liteDll = Pick-Assembly @(
    'tests\Lite.Tests\bin\Release\net10.0-windows\Lite.Tests.dll',
    'tests\Lite.Tests\bin\Debug\net10.0-windows\Lite.Tests.dll'
)
Invoke-Recorded 'Viewer UI forms (Kind=UiForm)' 'dotnet vstest Lite.Tests.dll /TestCaseFilter:Kind=UiForm' {
    if (-not $liteDll) { [Console]::WriteLine('Lite.Tests.dll missing'); $global:LASTEXITCODE = 2; return }
    & dotnet vstest $liteDll '/TestCaseFilter:Kind=UiForm'
} -RequireTestCount

$companionDll = Pick-Assembly @(
    'tests\Companion.Tests\bin\Release\net10.0-windows10.0.19041\Companion.Tests.dll',
    'tests\Companion.Tests\bin\Debug\net10.0-windows10.0.19041\Companion.Tests.dll'
)
Invoke-Recorded 'Share Manager UI forms (Kind=UiForm)' 'dotnet vstest Companion.Tests.dll /TestCaseFilter:Kind=UiForm' {
    if (-not $companionDll) { [Console]::WriteLine('Companion.Tests.dll missing'); $global:LASTEXITCODE = 2; return }
    & dotnet vstest $companionDll '/TestCaseFilter:Kind=UiForm'
} -RequireTestCount

$layoutRequest = Join-Path $EvidenceDir 'layout-request.json'
$layoutFaults = Join-Path $EvidenceDir 'layout-faults.txt'
$layoutSummary = Join-Path $EvidenceDir 'layout-summary.jsonl'
[ordered]@{
    pages = @(); dialogs = @(); languages = @('ru', 'ar'); scales = @(100, 175)
    sets = @(); states = @(); themes = @('light', 'dark'); profile = 'compact'
    extended = $false; faultFile = $layoutFaults; summaryFile = $layoutSummary
} | ConvertTo-Json | Set-Content -LiteralPath $layoutRequest -Encoding utf8NoBOM
$layoutFilter = '/TestCaseFilter:Kind=UiLayout&(Window=settings|Window=files|Window=editor|Window=ask|Window=share-main|Window=scheduled-manager|Window=scheduled-history|Window=exchange-server)'
Invoke-Recorded 'Kit-window layout' 'Test-UiLayout probe; Kind=UiLayout across all eight kit windows, ru/ar, 100/175%, light/dark' {
    $env:FMS_UI_PROBE_REQUEST = $layoutRequest
    & dotnet vstest $UiTestAssembly $layoutFilter
    $testExit = $LASTEXITCODE
    Remove-Item Env:FMS_UI_PROBE_REQUEST -ErrorAction SilentlyContinue
    $rows = @()
    if (Test-Path -LiteralPath $layoutSummary) { $rows = @(Get-Content -LiteralPath $layoutSummary | ForEach-Object { $_ | ConvertFrom-Json }) }
    $faults = @(if (Test-Path -LiteralPath $layoutFaults) { Get-Content -LiteralPath $layoutFaults | Where-Object { $_ } })
    $windows = @($rows | ForEach-Object window | Sort-Object -Unique)
    $scenes = [int](($rows | Measure-Object -Property scenes -Sum).Sum)
    if ($faults.Count -gt 0) { $faults | ForEach-Object { [Console]::WriteLine("LAYOUT FAULT: $_") }; $global:LASTEXITCODE = 1 }
    elseif ($testExit -ne 0) { $global:LASTEXITCODE = $testExit }
    elseif ($windows.Count -ne 8 -or $scenes -lt 1) { [Console]::WriteLine("Layout evidence incomplete: $($windows.Count) windows, $scenes scenes"); $global:LASTEXITCODE = 2 }
    else { [Console]::WriteLine("Layout evidence: $($windows.Count) windows, $scenes scenes, 0 faults"); $global:LASTEXITCODE = 0 }
}

$captureArgs = @{
    Manifest     = (Join-Path $workRoot 'scripts\ui-standard-gallery.json')
    NoBuild      = $true
    OwnProfile   = $true
    ProductDir   = $ProductDir
    TestAssembly = $UiTestAssembly
    OutDir       = $EvidenceDir
}
Invoke-Recorded 'Shown kit-window captures' 'scripts/Capture-UiWindow.ps1 -Manifest ui-standard-gallery.json' {
    & (Join-Path $workRoot 'scripts\Capture-UiWindow.ps1') @captureArgs
}

$code = if ($script:failed) { 1 } elseif ($script:unverified) { 2 } else { 0 }
$summary = [ordered]@{
    schema = 1
    version = $Version
    stageWork = (Get-Location).Path
    scope = [ordered]@{
        uiForms = 'All Kind=UiForm tests from viewer net10 and Share Manager'
        layout = 'All kit windows; languages ru,ar; scales 100,175; themes light,dark'
        captures = 'Every target in scripts/ui-standard-gallery.json; shown live app; light,100,ru'
    }
    commands = @($records)
    exitCode = $code
}
$summary | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $EvidenceDir 'summary.json') -Encoding utf8NoBOM
if ($code -eq 0) { Write-Output 'ReleaseVisualChecks: PASS' }
elseif ($code -eq 1) { Write-Output 'ReleaseVisualChecks: FAIL'; exit 1 }
else { Write-Output 'ReleaseVisualChecks: COULD NOT VERIFY'; exit 2 }
'@
[IO.File]::WriteAllText($localRunner, $stageRunner, [Text.UTF8Encoding]::new($false))

$stageCheck = Invoke-StageTool @('check')
if ($stageCheck.Code -ne 0) {
    $detail = ($stageCheck.Lines -join ' ') + " (windows-stage exit $($stageCheck.Code))"
    Remove-Item -LiteralPath $localRunner -Force -ErrorAction SilentlyContinue
    Write-VisualVerdict (Convert-StageExitToCheckCode $stageCheck.Code) $detail
}
$readyLine = @($stageCheck.Lines | Where-Object { $_ -match 'windows-stage: .+ screen \d+x\d+ at \d+%, session [1-9]' } | Select-Object -Last 1)
if (-not $readyLine) {
    Remove-Item -LiteralPath $localRunner -Force -ErrorAction SilentlyContinue
    Write-VisualVerdict 2 "STAGING identity, dimensions or scale were not reported: $($stageCheck.Lines -join ' ')"
}
$stageLine = [string]$readyLine[0]
$computer = if ($stageLine -match '^windows-stage: (?<computer>\S+)') { $Matches.computer } else { 'unknown' }
if (($stageCheck.Lines -join "`n") -match '(?i)(another session holds|lease held by|busy lease)') {
    Remove-Item -LiteralPath $localRunner -Force -ErrorAction SilentlyContinue
    Write-VisualVerdict 2 "STAGING lease is busy (windows-stage exit 3 semantics): $($stageCheck.Lines -join ' ')"
}
if ($stageLine -notmatch 'screen (?<width>\d+)x(?<height>\d+) at (?<scale>\d+)%') {
    Remove-Item -LiteralPath $localRunner -Force -ErrorAction SilentlyContinue
    Write-VisualVerdict 2 "STAGING display metadata is unreadable: $stageLine"
}
$display = [pscustomobject]@{ line = $stageLine; width = [int]$Matches.width; height = [int]$Matches.height; scale = [int]$Matches.scale }
if ($display.scale -ne 100) {
    Remove-Item -LiteralPath $localRunner -Force -ErrorAction SilentlyContinue
    Write-VisualVerdict 2 "STAGING scale must be 100% for the configured release gate: $stageLine"
}

$relativeProduct = [IO.Path]::GetRelativePath($repoRoot, $productFull).Replace('\', '/')
$relativeUiTests = [IO.Path]::GetRelativePath($repoRoot, $uiTests).Replace('\', '/')
$push = @(
    $relativeProduct,
    'tests/Lite.Tests/bin',
    'tests/Companion.Tests/bin',
    'tests/Ui.Tests/bin',
    'scripts/lib',
    'scripts/Capture-UiWindow.ps1',
    'scripts/ui-standard-gallery.json',
    'assets/glyphs',
    'assets/exchange-mark',
    'help-map.json',
    'FastMediaSorter.sln',
    ([IO.Path]::GetRelativePath($repoRoot, $localRunner).Replace('\', '/'))
)
$runArgs = @(
    'run', '-Base', $repoRoot, '-Work', $workName,
    '-Push', ($push -join ','),
    '-Command', "& .\$(([IO.Path]::GetRelativePath($repoRoot, $localRunner).Replace('\', '/'))) -ProductDir '.\$relativeProduct' -EvidenceDir '.\$workEvidence' -Version '$Version' -UiTestAssembly '.\$relativeUiTests'",
    '-Pull', $workEvidence,
    '-Out', $repoRoot,
    '-TimeoutSeconds', '7200',
    '-Reason', 'run-spec-queue FMSWIN-1017 release visual gate'
)
$stageSdk = Invoke-StageTool @('setup', '-Package', 'Microsoft.DotNet.SDK.10', '-Reason', 'run-spec-queue FMSWIN-1017 stage test runtime setup')
if ($stageSdk.Code -ne 0) {
    Remove-Item -LiteralPath $localRunner -Force -ErrorAction SilentlyContinue
    [ordered]@{
        schema = 1; version = $Version
        stage = [ordered]@{ id = 'node:STAGING'; computer = $computer; width = $display.width; height = $display.height; scale = $display.scale }
        setupExitCode = $stageSdk.Code; setupVerdict = 'COULD NOT VERIFY'; setupOutput = @($stageSdk.Lines)
    } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path (Split-Path -Parent $evidenceFull) 'release-visual-summary.json') -Encoding utf8NoBOM
    Write-VisualVerdict 2 "STAGING runtime setup; windows-stage exit $($stageSdk.Code); evidence $evidenceFull"
}
$stageRun = Invoke-StageTool $runArgs
$stageEvidence = Join-Path $repoRoot $workEvidence
$commands = @()
$remoteSummary = Join-Path $stageEvidence 'summary.json'
if (Test-Path -LiteralPath $remoteSummary -PathType Leaf) {
    try { $commands = @((Get-Content -LiteralPath $remoteSummary -Raw | ConvertFrom-Json).commands) } catch { $commands = @() }
}
$leaseKey = 'node:STAGING'
$metadata = [ordered]@{
    schema = 1
    version = $Version
    stage = [ordered]@{ id = $leaseKey; computer = $computer; width = $display.width; height = $display.height; scale = $display.scale }
    checkScope = [ordered]@{
        uiForms = 'All Kind=UiForm tests from viewer net10 and Share Manager'
        layout = 'All kit windows; languages ru,ar; scales 100,175; themes light,dark'
        captures = 'Every target in scripts/ui-standard-gallery.json, shown live app'
    }
    stageCommandExitCode = $stageRun.Code
    stageCommandVerdict = if ($stageRun.Code -eq 0) { 'PASS' } elseif ($stageRun.Code -eq 1) { 'FAIL' } else { 'COULD NOT VERIFY' }
    stageRuntimeSetupExitCode = $stageSdk.Code
    sdkSetupOutput = @($stageSdk.Lines)
    commands = $commands
    stageOutput = @($stageRun.Lines)
}
$metadata | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path (Split-Path -Parent $evidenceFull) 'release-visual-summary.json') -Encoding utf8NoBOM
Remove-Item -LiteralPath $localRunner -Force -ErrorAction SilentlyContinue

$checkCode = Convert-StageExitToCheckCode $stageRun.Code
if ($checkCode -ne 0) {
    Write-VisualVerdict $checkCode "STAGING visual checks; windows-stage exit $($stageRun.Code); evidence $evidenceFull"
}
if (@($commands | Where-Object { $_.verdict -ne 'PASS' }).Count -gt 0 -or -not $commands.Count) {
    Write-VisualVerdict 2 "STAGING returned incomplete command verdicts; windows-stage exit 0; evidence $evidenceFull"
}
Write-VisualVerdict 0 "node:STAGING $($display.width)x$($display.height) at $($display.scale)%; all visual checks passed; evidence $evidenceFull"
