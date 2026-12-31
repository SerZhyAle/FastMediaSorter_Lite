<#
.SYNOPSIS
    Compile-only check of the parts whose sources changed since their last green run (FMSWIN-1114).

.DESCRIPTION
    The declared `commands.compileCheck` of .sza-profile.json (HARNESS-PROFILE rule 11). It restores nothing,
    packages nothing and runs no test. Each part is compiled when the size or write time of one of its inputs
    (or of this script) differs from what the last green run of that part saw; the record is
    temp\compile-check\state.json, and deleting it recompiles everything.

    Parts: go (both Go modules under exchange-server, test files included), uikit (the kit with its gallery and
    token tools), fileenginekit (Sza.FileEngineKit and its tests across net48, net8.0-windows, net10.0-windows),
    x86 (the net48 viewer), modern, companion, lite-tests (net48 and net10), companion-tests, ui-tests.

    Not covered: resources and packaging steps past compilation, the kit sample hosts (they consume packed
    packages), tests\Integration scene projects, scripts\DriveCommandVectors. The viewer, the Share Manager and
    ui-tests compile against the packed Sza.UiKit, so a kit API change reaches them only after a pack.

.PARAMETER Part
    Limit the run to these parts, ',' or '|' separated.

.PARAMETER All
    Compile the selected parts even when unchanged.

.NOTES
    Exit codes (CHECK-VERDICT): 0 pass, 1 a compile error, 2 could not verify (a missing tool, an unrestored
    project, a locked output). The last line is `compile-check: <WORD> (..)` and names every part.
#>
[CmdletBinding()]
param(
    [string]$Part = '',
    [switch]$All,
    [int]$MaxLines = 40
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'compile-check' 2 'the script itself failed'
}

$root = Split-Path $PSScriptRoot -Parent
$stateDir = Join-Path $root 'temp\compile-check'
$stateFile = Join-Path $stateDir 'state.json'

$sourceExt = '.vb', '.vbproj', '.resx', '.xaml', '.config', '.props', '.targets', '.go', '.mod', '.sum', '.c', '.rc', '.manifest'

# Inputs are folders or single files; 'skip' is a path regex relative to the root. Over-approximating is safe
# (one extra compile), missing an input is not.
$parts = [ordered]@{
    'go'              = @{ inputs = @('exchange-server') }
    'shared-host'     = @{ inputs = @('src\SharedHost', 'src\FastMediaSorterCompanion\app.manifest', 'scripts\lib\SharedRuntimeStaging.ps1') }
    'uikit'           = @{ inputs = @('src\UiKit', 'src\UiKitGallery', 'src\UiKitTokens') }
    'fileenginekit'   = @{ inputs = @('src\FileEngineKit', 'tests\FileEngineKit.Tests', 'nuget.config') }
    'exchangekit-core' = @{ inputs = @('src\ExchangeKitCore', 'src\Exchange', 'src\RemoteControl', 'src\ExchangeKit\ExchangeKitDrive.vb', 'src\ExchangeKit\ExchangeKitMemoryDrive.vb', 'nuget.config') }
    'x86'             = @{ inputs = @('src'); skip = '^src\\(Modern|FastMediaSorterCompanion|SharedHost|UiKit\w*|ScheduledKit|FileEngineKit|ExchangeKitCore)\\' }
    'modern'          = @{ inputs = @('src', 'help-map.json', 'nuget.config'); skip = '^src\\(FastMediaSorterCompanion|SharedHost|UiKit(Gallery|Tokens)?|ScheduledKit)\\' }
    'companion'       = @{ inputs = @('src', 'nuget.config'); skip = '^src\\(Modern|SharedHost|UiKit(Gallery|Tokens)?)\\' }
    'lite-tests'      = @{ inputs = @('tests\Lite.Tests', 'src', 'nuget.config'); skip = '^src\\(SharedHost|UiKit(Gallery|Tokens)?)\\' }
    'companion-tests' = @{ inputs = @('tests\Companion.Tests', 'src', 'nuget.config'); skip = '^src\\(Modern|SharedHost|UiKit(Gallery|Tokens)?)\\' }
    'ui-tests'        = @{ inputs = @('tests\Ui.Tests', 'tests\UiKit.NativeConsumer', 'src', 'nuget.config'); skip = '^src\\(SharedHost|UiKit(Gallery|Tokens)?)\\' }
}

$selected = @($parts.Keys)
if ($Part) {
    $asked = @($Part -split '[,|]' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $unknown = @($asked | Where-Object { $_ -notin $parts.Keys })
    if ($unknown.Count) { Exit-Verdict 'compile-check' 2 "unknown part: $($unknown -join ', ')" }
    $selected = @($parts.Keys | Where-Object { $_ -in $asked })
}

Write-Subject 'compile-check' "compile only, parts $($selected -join ', '); $(Get-TreeLabel $root)"

function Get-Fingerprint($spec) {
    $rows = [System.Collections.Generic.List[string]]::new()
    $files = @($PSCommandPath)
    foreach ($i in $spec.inputs) {
        $p = Join-Path $root $i
        if (Test-FileDoPath -Path $p -PathType Leaf) { $files += $p }
        elseif (Test-FileDoPath -Path $p) {
            $files += Get-FileDoFiles -Path $p | ForEach-Object { $_.fullPath }
        }
    }
    foreach ($f in $files) {
        $rel = $f.Substring($root.Length + 1)
        # VersionInfo.vb is rewritten by the net48 compile itself
        if ($rel -match '(^|\\)(bin|obj)\\' -or $rel -like '*\VersionInfo.vb') { continue }
        if ($spec.skip -and $rel -match $spec.skip) { continue }
        if ($f -ne $PSCommandPath -and [IO.Path]::GetExtension($f) -notin $sourceExt -and $rel -ne 'help-map.json') { continue }
        # Sub-second stat loop over already-listed source files; keep native.
        $info = [IO.FileInfo]::new($f)
        $rows.Add("$rel|$($info.Length)|$($info.LastWriteTimeUtc.Ticks)")
    }
    $rows.Sort([StringComparer]::Ordinal)
    $bytes = [Text.Encoding]::UTF8.GetBytes(($rows -join "`n"))
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
}

# Runs one tool call, returns { code; lines }.
function Invoke-Tool([string]$exe, [string[]]$arguments, [string]$dir = $root) {
    Push-Location -LiteralPath $dir
    $prev = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $lines = @(& $exe @arguments 2>&1 | ForEach-Object { "$_" })
        [pscustomobject]@{ code = $LASTEXITCODE; lines = $lines }
    } finally {
        $ErrorActionPreference = $prev
        Pop-Location
    }
}

function Find-Tool([string]$name, [string]$fallback) {
    $found = (Get-Command $name -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
    if (-not $found -and $fallback -and (Test-FileDoPath -Path $fallback)) { $found = $fallback }
    return $found
}

function Invoke-Dotnet([string]$project, [string]$framework = '') {
    $dotnet = Find-Tool 'dotnet' (Join-Path $env:ProgramFiles 'dotnet\dotnet.exe')
    if (-not $dotnet) { return [pscustomobject]@{ code = -1; lines = @('dotnet not found') } }
    # PrepareResources runs the XAML markup pass; no copy of the project's own output, no apphost.
    $a = @('build', (Join-Path $root $project), '--no-restore', '-t:PrepareResources;Compile', '-c', 'Debug', '--nologo', '-v', 'q', '-p:NuGetAudit=false')
    if ($framework) { $a += "-p:TargetFramework=$framework" }
    Invoke-Tool $dotnet $a
}

function Invoke-X86 {
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    $msbuild = if (Test-FileDoPath -Path $vswhere) {
        & $vswhere -latest -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
    }
    if (-not $msbuild) { return [pscustomobject]@{ code = -1; lines = @('MSBuild not found') } }
    $a = @((Join-Path $root 'src\FastMediaSorter.vbproj'), '/t:Compile', '/p:Configuration=Debug', '/v:quiet', '/nologo')
    # Keep the stamp the file already carries, so the check does not change a source file.
    $versionFile = Join-Path $root 'src\My Project\VersionInfo.vb'
    if ((Test-FileDoPath -Path $versionFile) -and (Read-FileDoText -Path $versionFile) -match 'AssemblyVersion\("([\d\.]+)"\)') {
        $a += "/p:ReleaseVersion=$($Matches[1])"
    }
    Invoke-Tool $msbuild $a
}

function Invoke-Go {
    $go = Find-Tool 'go' (Join-Path $env:ProgramFiles 'Go\bin\go.exe')
    if (-not $go) { return [pscustomobject]@{ code = -1; lines = @('go not found') } }
    $saved = $env:GOARCH, $env:GOFLAGS
    $env:GOARCH = 'amd64'; $env:GOFLAGS = ''
    try {
        $lines = @(); $code = 0
        foreach ($module in 'exchange-server', 'exchange-server\cmd\exchange-fakeproducer') {
            $dir = Join-Path $root $module
            # `test -c` compiles the test files and runs nothing
            foreach ($a in @(@('build', './...'), @('test', '-c', '-o', 'NUL', './...'))) {
                $r = Invoke-Tool $go $a $dir
                $lines += $r.lines | ForEach-Object { $_ -replace '^(?:\.[\\/])?(?=[^\s:]+\.go:\d+)', "$module\" }
                if ($r.code -ne 0) { $code = $r.code }
            }
        }
        [pscustomobject]@{ code = $code; lines = $lines }
    } finally { $env:GOARCH, $env:GOFLAGS = $saved }
}

function Invoke-SharedHost {
    $lib = Join-Path $PSScriptRoot 'lib\SharedRuntimeStaging.ps1'
    if (-not (Test-FileDoPath -Path $lib -PathType Leaf)) {
        return [pscustomobject]@{ code = -1; lines = @("missing $lib") }
    }
    . $lib
    $outDir = Join-Path $stateDir 'shared-host'
    try {
        [void](New-FileDoDirectory -Path $outDir)
        $stamp = '26.1.1.0000'
        Build-SharedHostLauncher -RepoRoot $root -App Viewer -Version $stamp -OutputExe (Join-Path $outDir 'FastMediaSorter_LITE.exe')
        Build-SharedHostLauncher -RepoRoot $root -App Companion -Version $stamp -OutputExe (Join-Path $outDir 'FastMediaSorterCompanion.exe')
        return [pscustomobject]@{ code = 0; lines = @() }
    } catch {
        $msg = $_.Exception.Message
        $lines = @($msg -split "`r?`n")
        if ($msg -match 'vcvars64\.bat.*not found') {
            return [pscustomobject]@{ code = -1; lines = $lines }
        }
        return [pscustomobject]@{ code = 1; lines = $lines }
    } finally {
        Remove-FileDoItem -Path $outDir -Permanent -IgnoreErrors
    }
}

function Invoke-Part([string]$name) {
    $runs = switch ($name) {
        'go'              { Invoke-Go }
        'shared-host'     { Invoke-SharedHost }
        'uikit'           { Invoke-Dotnet 'src\UiKitGallery\UiKitGallery.vbproj'; Invoke-Dotnet 'src\UiKitTokens\UiKitTokens.vbproj' }
        'fileenginekit'   {
            Invoke-Dotnet 'src\FileEngineKit\Sza.FileEngineKit.vbproj' 'net48'
            Invoke-Dotnet 'src\FileEngineKit\Sza.FileEngineKit.vbproj' 'net8.0-windows'
            Invoke-Dotnet 'src\FileEngineKit\Sza.FileEngineKit.vbproj' 'net10.0-windows'
            Invoke-Dotnet 'tests\FileEngineKit.Tests\FileEngineKit.Tests.vbproj' 'net48'
            Invoke-Dotnet 'tests\FileEngineKit.Tests\FileEngineKit.Tests.vbproj' 'net8.0-windows'
            Invoke-Dotnet 'tests\FileEngineKit.Tests\FileEngineKit.Tests.vbproj' 'net10.0-windows'
        }
        'exchangekit-core' {
            Invoke-Dotnet 'src\ExchangeKitCore\Sza.ExchangeKit.Core.vbproj' 'net48'
            Invoke-Dotnet 'src\ExchangeKitCore\Sza.ExchangeKit.Core.vbproj' 'net8.0-windows'
            Invoke-Dotnet 'src\ExchangeKitCore\Sza.ExchangeKit.Core.vbproj' 'net10.0-windows'
        }
        'x86'             { Invoke-X86 }
        'modern'          { Invoke-Dotnet 'src\Modern\FastMediaSorter.Modern.vbproj' }
        'companion'       { Invoke-Dotnet 'src\FastMediaSorterCompanion\FastMediaSorterCompanion.vbproj' }
        'lite-tests'      { Invoke-Dotnet 'tests\Lite.Tests\Lite.Tests.vbproj' 'net10.0-windows'; Invoke-Dotnet 'tests\Lite.Tests\Lite.Tests.vbproj' 'net48' }
        'companion-tests' { Invoke-Dotnet 'tests\Companion.Tests\Companion.Tests.vbproj' }
        'ui-tests'        { Invoke-Dotnet 'tests\Ui.Tests\Ui.Tests.vbproj' }
    }
    $lines = @($runs | ForEach-Object { $_.lines })
    $failed = @($runs | Where-Object { $_.code -ne 0 })
    $errors = [System.Collections.Generic.List[string]]::new()
    $seen = [System.Collections.Generic.HashSet[string]]::new()
    foreach ($l in $lines) {
        if ($l -notmatch ':\s*error [A-Z]+\d+:|\.go:\d+:\d+:') { continue }
        $row = ($l -replace '\s*\[[^\]]+proj[^\]]*\]\s*$', '').Replace("$root\", '').Trim()
        while ($row -match '[^\\/:]+(?<!\.\.)[\\/]\.\.[\\/]') { $row = $row.Replace($Matches[0], '') }
        if ($seen.Add($row)) { $errors.Add($row) }
    }
    $verdict = 0
    if ($failed.Count) {
        # A missing restore, a locked output or a missing tool says nothing about the sources.
        $environment = '\b(NETSDK1004|NETSDK1064|NU\d{4}|MSB3021|MSB3026|MSB3027)\b|being used by another process'
        $source = @($errors | Where-Object { $_ -notmatch $environment })
        $verdict = if ($source.Count) { 1 } else { 2 }
    }
    foreach ($e in ($errors | Select-Object -First $MaxLines)) { Write-Host "  ERROR $e" }
    if ($errors.Count -gt $MaxLines) { Write-Host "  .. $($errors.Count - $MaxLines) more errors" }
    if ($verdict -eq 2) { $lines | Select-Object -Last 8 | ForEach-Object { Write-Host "    $_" } }
    return $verdict
}

$state = @{}
if (Test-FileDoPath -Path $stateFile) {
    try { $state = Read-FileDoText -Path $stateFile | ConvertFrom-Json -AsHashtable } catch { $state = @{} }
}

$passed = @(); $broken = @(); $unverified = @(); $unchanged = @()
foreach ($name in $selected) {
    $print = Get-Fingerprint $parts[$name]
    if (-not $All -and $state[$name] -eq $print) { $unchanged += $name; continue }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $code = Invoke-Part $name
    $seconds = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
    Write-Host "== $name  $(Get-VerdictWord $code)  ($seconds s)"
    switch ($code) {
        0 { $passed += $name; $state[$name] = $print }
        1 { $broken += $name; $state.Remove($name) }
        default { $unverified += $name; $state.Remove($name) }
    }
    [void](New-FileDoDirectory -Path $stateDir)
    [void](Write-FileDoText -Path $stateFile -Text (($state | ConvertTo-Json) + [Environment]::NewLine) -Encoding 'utf-8' -Replace)
}

$summary = @(
    if ($broken.Count) { "errors: $($broken -join ', ')" }
    if ($unverified.Count) { "not verified: $($unverified -join ', ')" }
    if ($passed.Count) { "compiled: $($passed -join ', ')" }
    if ($unchanged.Count) { "unchanged since green: $($unchanged -join ', ')" }
) -join '; '
$exitCode = if ($broken.Count) { 1 } elseif ($unverified.Count) { 2 } else { 0 }
Exit-Verdict 'compile-check' $exitCode $summary
