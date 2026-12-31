<#
.SYNOPSIS
    Fixture proof of L0307: the User (viewer-first) and the Server (server-first) installers make the same
    eligible set of capabilities and matching offline payloads available, and neither is ever packaged
    with a payload it claims but lacks.

.DESCRIPTION
    Three tiers, each a different kind of evidence:

    1. Mapping. Both .iss files are held to scripts\installer-components.json: every capability's
       component exists in the setup that must offer it, its Source line names the right stage path and
       Components clause, and no payload line may be skipped when its source is missing.
    2. Staging. Throw-away User stages (built under %TEMP% with real version-stamped executables, so the
       version rule is exercised on a version resource, not on a string) go through the real
       New-InstallerPayloadManifest and scripts\Stage-ServerViewerPayload.ps1 in every OCR mode and with
       the exchange gate shut and open. The positive cases inspect what lands under viewer\ and
       viewer-support\ file by file (and that the viewer staging never carries the share side or the
       exchange tree); the negative cases each break one thing - no manifest, a stale executable, a
       missing libvlc / PDFium / models, an option the stage contradicts, a file changed, removed or
       added after the record - and expect the packaging to stop with its own message.
    3. Compilation. Both setups are compiled by the real ISCC.exe from those stages in each mode; the
       compiler's own list of the files it embedded is compared per capability between the two setups,
       and a setup whose payload is missing must fail to compile. (An actual installation, upgrade and
       coexistence run needs a disposable machine and is not part of this check.)

    Nothing in the repository is written; ISCC output goes under %TEMP%. Tier 3 takes tens of seconds:
    this is a release-class check (scripts\check-placement.jsonl). -SkipCompile runs tiers 1 and 2 only and
    ends in COULD NOT VERIFY, never in PASS, because the setups were then not inspected.

    Ends in the shared one-line verdict (CHECK-VERDICT).
#>
[CmdletBinding()]
param([switch]$SkipCompile)

$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $RepoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $RepoRoot 'scripts\lib\FileDoCli.ps1')
. (Join-Path $RepoRoot 'scripts\lib\InstallerPayloadSelection.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'InstallerComponentParity' 2 'the check could not run' }
Write-Subject 'InstallerComponentParity' 'both installer scripts against scripts\installer-components.json, throw-away User stages, the real staging scripts and ISCC.exe'

$Version = '26.11.13.0018'
$OldVersion = '26.11.12.2359'
$installerDir = Join-Path $RepoRoot 'publishing\installer'
$userIss = Join-Path $installerDir 'FastMediaSorter.iss'
$serverIss = Join-Path $installerDir 'FastMediaSorterServer.iss'
$stageViewer = Join-Path $RepoRoot 'scripts\Stage-ServerViewerPayload.ps1'
$stageShare = Join-Path $RepoRoot 'scripts\Stage-ServerSharePayload.ps1'
$stageExchange = Join-Path $RepoRoot 'scripts\Stage-ExchangePayload.ps1'
$map = Get-InstallerComponentMap

$failures = [Collections.Generic.List[string]]::new()
function Pass([string]$name) { Write-Host "  ok    $name" -ForegroundColor Green }
function Fail([string]$name, [string]$why) { Write-Host "  WRONG $name - $why" -ForegroundColor Red; $failures.Add($name) }
function Expect-True([string]$name, [bool]$condition, [string]$why) { if ($condition) { Pass $name } else { Fail $name $why } }
function Expect-Ok([string]$name, [scriptblock]$action) {
    try { & $action | Out-Null; Pass $name } catch { Fail $name "unexpected error: $($_.Exception.Message)" }
}
function Expect-Throw([string]$name, [string]$message, [scriptblock]$action) {
    try { & $action | Out-Null; Fail $name 'it did not stop' }
    catch {
        if ($_.Exception.Message.Contains($message)) { Pass $name }
        else { Fail $name "stopped for another reason: $($_.Exception.Message)" }
    }
}

# --- tier 1: the mapping against both scripts --------------------------------------------------
Write-Host 'Tier 1 - the mapping'
# A fresh Windows clone (core.autocrlf=true) holds the scripts in CRLF, and a (?m) '$' matches only before a
# bare LF, so every '[^\r\n]*$' below would miss every line there: read them as LF.
$userText = (Read-FileDoText -Path $userIss -MaxBytes '8MB').Replace("`r`n", "`n")
$serverText = (Read-FileDoText -Path $serverIss -MaxBytes '8MB').Replace("`r`n", "`n")

function Get-SourceLines([string]$text, [string]$stagePath, [string]$prefix) {
    $esc = [regex]::Escape($stagePath)
    $pre = if ($prefix) { [regex]::Escape($prefix) + '\\' } else { '' }
    @([regex]::Matches($text, '(?m)^Source: "\{#SourceDir\}\\' + $pre + $esc + '(\\\*)?";[^\r\n]*$') | ForEach-Object { $_.Value })
}
function Test-ComponentDeclared([string]$text, [string]$component) {
    [regex]::IsMatch($text, '(?m)^Name: "' + [regex]::Escape($component) + '";')
}

foreach ($capability in $map.capabilities) {
    $label = $capability.id
    foreach ($component in ([string]$capability.user.component -split ' ')) {
        Expect-True "User setup declares '$component' ($label)" (Test-ComponentDeclared $userText $component) "no Name: ""$component"" line"
    }
    Expect-True "Server setup declares '$($capability.server.component)' ($label)" (Test-ComponentDeclared $serverText ([string]$capability.server.component)) 'no such Name line'

    foreach ($stagePath in @($capability.stage | Where-Object { $_ })) {
        $userComponents = [string]$capability.user.component
        $lines = @(Get-SourceLines $userText $stagePath '')
        $withComponent = @($lines | Where-Object { $_ -match ('Components: ' + [regex]::Escape($userComponents) + '(;|\s*$)') })
        Expect-True "User setup installs $stagePath through '$userComponents'" ($withComponent.Count -ge 1) "no Source line for $stagePath with Components: $userComponents"
        Expect-True "User setup never skips a missing $stagePath" (@($lines | Where-Object { $_ -match 'skipifsourcedoesntexist' }).Count -eq 0) 'the Source line carries skipifsourcedoesntexist'

        $serverComponent = [string]$capability.server.component
        $serverRoot = [string]$capability.server.root
        if ($serverRoot -eq [string]$map.serverSupportRoot -or $serverComponent -in @('filedo', 'exchange')) {
            $prefix = if ($serverRoot) { $serverRoot } else { '' }
            $lines = @(Get-SourceLines $serverText $stagePath $prefix)
            $withComponent = @($lines | Where-Object { $_ -match ('Components: ' + [regex]::Escape($serverComponent) + '(;|\s*$)') })
            Expect-True "Server setup installs $stagePath through '$serverComponent'" ($withComponent.Count -ge 1) "no Source line for $stagePath with Components: $serverComponent"
            Expect-True "Server setup never skips a missing $stagePath" (@($lines | Where-Object { $_ -match 'skipifsourcedoesntexist' }).Count -eq 0) 'the Source line carries skipifsourcedoesntexist'
        }
    }
}
Expect-True 'Server setup installs the viewer tree through the unticked viewer item' ([regex]::IsMatch($serverText, '(?m)^Source: "\{#SourceDir\}\\viewer\\\*";[^\r\n]*Components: viewer\s*$')) 'no Source line for viewer\*'
$supportItems = @($map.capabilities | Where-Object { [string]$_.server.root -eq [string]$map.serverSupportRoot } | ForEach-Object { [string]$_.server.component } | Sort-Object -Unique)
$expectedRows = $supportItems.Count
$expectedRowsNoOcr = @($supportItems | Where-Object { $_ -ne 'viewer\ocr' }).Count
Expect-True "Server wizard disables $expectedRows support rows with the viewer (2 without OCR models)" ([regex]::IsMatch($serverText, "(?s)#ifdef NoOcrModels\s*#define ViewerSupportRows $expectedRowsNoOcr\s*#else\s*#define ViewerSupportRows $expectedRows\s*#endif")) 'ViewerSupportRows does not match the component map'
foreach ($item in $supportItems) {
    $declared = [regex]::Match($serverText, '(?m)^Name: "' + [regex]::Escape($item) + '";[^\r\n]*$').Value
    Expect-True "Server item '$item' has no Types (starts unticked)" ($declared -and $declared -notmatch 'Types:') 'it has a Types clause, so it would start ticked'
}
foreach ($item in @('codecs', 'pdf', 'ocr')) {
    $declared = [regex]::Match($userText, '(?m)^Name: "' + $item + '";[^\r\n]*$').Value
    Expect-True "User item '$item' keeps its default (ticked in full)" ($declared -match 'Types: full') 'its Types clause changed'
}
$filedoDeclared = [regex]::Match($userText, '(?m)^Name: "' + [regex]::Escape('share\filedo') + '";[^\r\n]*$').Value
Expect-True "User item 'share\filedo' is fixed in every type (always installed)" ($filedoDeclared -match 'Types: full compact custom' -and $filedoDeclared -match 'Flags: fixed') 'it is not fixed in all types'
foreach ($dir in @('dotnet', 'app')) {
    $lines = @(Get-SourceLines $serverText $dir '')
    $unconditional = @($lines | Where-Object { $_ -notmatch 'Components:' -and $_ -notmatch 'skipifsourcedoesntexist' })
    Expect-True "Server setup installs $dir\* unconditionally (no Components, no skipifsourcedoesntexist)" ($unconditional.Count -ge 1) "no unconditional Source line for $dir\*"
}
Expect-True 'Server setup rejects a duplicate viewer\dotnet\ folder' ($serverText -match 'DirExists\(AddBackslash\(SourceDir\) \+ "viewer\\dotnet"\)') 'missing duplicate viewer\dotnet guard'
foreach ($stale in @('bundles its own .NET runtime', 'включает свой рантайм .NET', 'містить власний рантайм .NET')) {
    Expect-True "User setup CompShare no longer claims '$stale'" ($userText -notmatch [regex]::Escape($stale)) "stale text '$stale' still present"
}
$obsoleteRootDlls = @('D3DCompiler_47_cor3.dll', 'PenImc_cor3.dll', 'PresentationNative_cor3.dll', 'vcruntime140_cor3.dll', 'wpfgfx_cor3.dll')
function Get-IssSectionText([string]$text, [string]$section) {
    $m = [regex]::Match($text, '(?ms)^\[(?:' + [regex]::Escape($section) + ')\]\s*\n(?<body>.*?)(?=^\[|\z)')
    if ($m.Success) { $m.Groups['body'].Value } else { '' }
}
foreach ($pair in @(@{ Label = 'User'; Text = $userText }, @{ Label = 'Server'; Text = $serverText })) {
    $installDelete = Get-IssSectionText $pair.Text 'InstallDelete'
    $uninstallDelete = Get-IssSectionText $pair.Text 'UninstallDelete'
    foreach ($dll in $obsoleteRootDlls) {
        Expect-True "$($pair.Label) [InstallDelete] removes obsolete root $dll" ([regex]::IsMatch($installDelete, '(?m)^Type:\s*files;\s*Name:\s*"\{app\}\\' + [regex]::Escape($dll) + '"')) "missing [InstallDelete] for {app}\$dll"
    }
    foreach ($dir in @('dotnet', 'app')) {
        Expect-True "$($pair.Label) [InstallDelete] removes {app}\$dir" ([regex]::IsMatch($installDelete, '(?m)^Type:\s*filesandordirs;\s*Name:\s*"\{app\}\\' + $dir + '"')) "missing [InstallDelete] for {app}\$dir"
        Expect-True "$($pair.Label) [UninstallDelete] removes {app}\$dir" ([regex]::IsMatch($uninstallDelete, '(?m)^Type:\s*filesandordirs;\s*Name:\s*"\{app\}\\' + $dir + '"')) "missing [UninstallDelete] for {app}\$dir"
    }
}
Expect-True 'User setup preserves frozen anchors' (($userText -match 'AppId=\{\{7371E7F1-B8A8-4786-8173-5F5B2B6E6AC9\}') -and ($userText -match '#define AppNameArp\s+"FastMediaSorter LITE"') -and ($userText -match 'DefaultDirName=\{autopf\}\\FastMediaSorter_LITE') -and ($userText -match 'OutputBaseFilename=FastMediaSorter-\{#Version\}-windows-x64-setup') -and ($userText -match '#define AppName\s+"Fast Media Sorter & Sharing for Windows"')) 'a frozen anchor changed in FastMediaSorter.iss'
Expect-True 'Server setup preserves frozen anchors' (($serverText -match 'AppId=\{\{A9F3C61B-4D2E-4F58-9C7A-1E6B0D3F82A4\}') -and ($serverText -match '#define AppNameArp\s+"Fast Media Sorter Folder Share Server"') -and ($serverText -match 'DefaultDirName=\{autopf\}\\FastMediaSorter_Server') -and ($serverText -match 'OutputBaseFilename=FastMediaSorter-\{#Version\}-windows-x64-server-setup') -and ($serverText -match '#define AppGroupName\s+"Fast Media Sorter & Sharing for Windows"')) 'a frozen anchor changed in FastMediaSorterServer.iss'

# --- tier 2: staging -------------------------------------------------------------------------
Write-Host 'Tier 2 - staging'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-FileDoPath -Path $csc -PathType Leaf)) { Exit-Verdict 'InstallerComponentParity' 2 'the .NET Framework C# compiler (csc.exe) was not found' }
$work = Join-Path ([IO.Path]::GetTempPath()) ('fms-installer-parity-' + [guid]::NewGuid().ToString('N'))
[void](New-FileDoDirectory -Path $work)
$rng = [Random]::new(307)

function New-Exe([string]$name, [string]$version) {
    $src = Join-Path $work "$name.cs"
    [void](Write-FileDoText -Path $src -Text "[assembly: System.Reflection.AssemblyFileVersion(`"$version`")]`n[assembly: System.Reflection.AssemblyVersion(`"$version`")]`nclass P { static void Main() { } }`n" -Replace)
    $exe = Join-Path $work "$name.exe"
    $out = & $csc /nologo /target:exe "/out:$exe" $src 2>&1
    if ($LASTEXITCODE -ne 0) { throw "csc failed for ${name}: $out" }
    $exe
}
function Write-Blob([string]$path, [int]$bytes = 2048) {
    $parent = Split-Path $path -Parent
    if (-not (Test-FileDoPath -Path $parent -PathType Container)) { [void](New-FileDoDirectory -Path $parent) }
    $b = New-Object byte[] $bytes
    $rng.NextBytes($b)
    # Synthetic random binary payload blob.
    [IO.File]::WriteAllBytes($path, $b)
}

# A User stage shaped like the real one: every payload the options ask for, nothing the options leave out.
# -Omit removes relative paths afterwards (a payload that went missing); -Extra adds one file.
function New-FixtureStage {
    param([Parameter(Mandatory)][string]$Name, [string]$OcrModels = 'fast', [bool]$Exchange = $false,
          [string]$Exe = $script:goodExe, [string[]]$Omit = @(), [string[]]$Extra = @())
    $stage = Join-Path $work "stages\$Name\FastMediaSorter-$Version-windows-x64"
    [void](New-FileDoDirectory -Path $stage)
    foreach ($n in 'FastMediaSorter_LITE.exe', 'FastMediaSorter_x86.exe', 'FastMediaSorterCompanion.exe') { Copy-FileDoItem -Source $Exe -Destination (Join-Path $stage $n) -Replace -Permanent }
    foreach ($rel in 'Magick.Native-Q8-x64.dll', 'x86\libwebpdecoder.dll', 'webview2\win-x64\WebView2Loader.dll', 'companion\fms-share-worker.exe',
                     'libvlc\win-x64\libvlc.dll', 'libvlc\win-x64\libvlccore.dll', 'libvlc\win-x64\plugins\plugin.dll', 'pdfium.dll',
                     'dotnet\host\fxr\10.0.16\hostfxr.dll',
                     'dotnet\shared\Microsoft.NETCore.App\10.0.16\coreclr.dll',
                     'dotnet\shared\Microsoft.WindowsDesktop.App\10.0.16\System.Windows.Forms.dll',
                     'app\FastMediaSorter_LITE.dll', 'app\FastMediaSorterCompanion.dll',
                     'app\SharedLib.dll', 'app\ViewerOnly.dll', 'app\CompanionOnly.dll') {
        Write-Blob (Join-Path $stage $rel)
    }
    $viewerDeps = @{
        runtimeTarget = @{ name = '.NETCoreApp,Version=v10.0/win-x64' }
        targets = @{
            '.NETCoreApp,Version=v10.0/win-x64' = @{
                'FastMediaSorter_LITE/1.0.0' = @{
                    runtime = @{
                        'FastMediaSorter_LITE.dll' = @{}
                        'SharedLib.dll' = @{}
                        'ViewerOnly.dll' = @{}
                    }
                }
            }
        }
    } | ConvertTo-Json -Depth 6
    $companionDeps = @{
        runtimeTarget = @{ name = '.NETCoreApp,Version=v10.0/win-x64' }
        targets = @{
            '.NETCoreApp,Version=v10.0/win-x64' = @{
                'FastMediaSorterCompanion/1.0.0' = @{
                    runtime = @{
                        'FastMediaSorterCompanion.dll' = @{}
                        'SharedLib.dll' = @{}
                        'CompanionOnly.dll' = @{}
                    }
                }
            }
        }
    } | ConvertTo-Json -Depth 6
    [void](Write-FileDoText -Path (Join-Path $stage 'app\FastMediaSorter_LITE.deps.json') -Text $viewerDeps -Replace)
    [void](Write-FileDoText -Path (Join-Path $stage 'app\FastMediaSorter_LITE.runtimeconfig.json') -Text '{"runtimeOptions":{}}' -Replace)
    [void](Write-FileDoText -Path (Join-Path $stage 'app\FastMediaSorterCompanion.deps.json') -Text $companionDeps -Replace)
    [void](Write-FileDoText -Path (Join-Path $stage 'app\FastMediaSorterCompanion.runtimeconfig.json') -Text '{"runtimeOptions":{}}' -Replace)
    [void](Write-FileDoText -Path (Join-Path $stage 'LICENSE') -Text "fixture licence`n" -Replace)
    Write-Blob (Join-Path $stage 'filedo\filedo.exe') 4096
    $hash = Get-FileDoSha256 -Path (Join-Path $stage 'filedo\filedo.exe') -Upper
    [void](Write-FileDoText -Path (Join-Path $stage 'filedo\filedo.sha256') -Text "$hash  filedo.exe`n" -Replace)
    [void](Write-FileDoText -Path (Join-Path $stage 'filedo\release.json') -Text '{"fixture":true}' -Replace)
    foreach ($n in 'filedo.carried', 'LICENSE', 'THIRD-PARTY-NOTICES.txt') { [void](Write-FileDoText -Path (Join-Path $stage "filedo\$n") -Text '' -Replace) }
    if ($OcrModels -ne 'none') { Write-Blob (Join-Path $stage 'tessdata\eng.traineddata') }
    if ($OcrModels -eq 'best') { Write-Blob (Join-Path $stage 'tessdata-best\eng.traineddata') }
    if ($Exchange) {
        Write-Blob (Join-Path $stage 'exchange\fms-exchange-server.exe') 4096
        $xh = Get-FileDoSha256 -Path (Join-Path $stage 'exchange\fms-exchange-server.exe') -Upper
        [void](Write-FileDoText -Path (Join-Path $stage 'exchange\fms-exchange-server.exe.sha256') -Text "$xh  fms-exchange-server.exe`n" -Replace)
    }
    foreach ($rel in $Omit) { Remove-FileDoItem -Path (Join-Path $stage $rel) -Permanent }
    foreach ($rel in $Extra) { Write-Blob (Join-Path $stage $rel) }
    $stage
}
function Record-Stage([string]$Stage, [string]$OcrModels = 'fast', [bool]$Exchange = $false, [string]$StageVersion = $Version) {
    # Fixture stages carry a non-runnable FileDO blob, so they skip the verb gate here;
    # the 'unrunnable-filedo' case below proves the gate on the same blob without the skip.
    New-InstallerPayloadManifest -Stage $Stage -Version $StageVersion -OcrModels $OcrModels -Exchange $Exchange -SkipFileDoVerbCheck 6>$null
}
function Invoke-ViewerStaging([string]$Stage, [string]$Destination, [string]$StageVersion = $Version) {
    & $stageViewer -UserStage $Stage -Destination $Destination -Version $StageVersion 6>$null
}
function Get-Relative([string]$Root) {
    if (-not (Test-FileDoPath -Path $Root)) { return @() }
    @(Get-InstallerStageRelativePaths -Stage $Root)
}
function Test-Under([string[]]$Files, [string]$Prefix) { @($Files | Where-Object { $_ -eq $Prefix -or $_.StartsWith($Prefix + '\') }).Count -gt 0 }

try {
    $script:goodExe = New-Exe 'good' $((ConvertTo-InstallerVersionNumbers $Version))
    $staleExe = New-Exe 'stale' $((ConvertTo-InstallerVersionNumbers $OldVersion))

    # One positive run per OCR mode and gate state: what lands where.
    $modes = @(
        @{ Name = 'fast';  Ocr = 'fast'; Exchange = $false },
        @{ Name = 'full';  Ocr = 'best'; Exchange = $true },
        @{ Name = 'none';  Ocr = 'none'; Exchange = $false }
    )
    $staged = @{}
    foreach ($mode in $modes) {
        $stage = New-FixtureStage -Name $mode.Name -OcrModels $mode.Ocr -Exchange $mode.Exchange
        $manifest = Record-Stage $stage $mode.Ocr $mode.Exchange
        $dest = Join-Path $work "server\$($mode.Name)"
        Invoke-ViewerStaging $stage $dest
        $viewer = Get-Relative (Join-Path $dest 'viewer')
        $support = Get-Relative (Join-Path $dest 'viewer-support')
        $all = Get-Relative $dest
        $staged[$mode.Name] = @{ Stage = $stage; Manifest = $manifest; Dest = $dest; Mode = $mode }
        $n = "[$($mode.Name): OCR '$($mode.Ocr)', exchange gate $(if ($mode.Exchange) { 'open' } else { 'shut' })]"

        Expect-True "$n viewer tree holds both executables and the libraries they load" ((@('FastMediaSorter_LITE.exe', 'FastMediaSorter_x86.exe', 'Magick.Native-Q8-x64.dll', 'x86\libwebpdecoder.dll', 'LICENSE', 'app\FastMediaSorter_LITE.dll', 'app\FastMediaSorter_LITE.deps.json', 'app\FastMediaSorter_LITE.runtimeconfig.json', 'app\ViewerOnly.dll') | Where-Object { $_ -notin $viewer }).Count -eq 0) 'a viewer file did not arrive under viewer\'
        Expect-True "$n viewer tree carries no shared runtime, no Companion-owned app files, no support payload and nothing of the share side" (-not ((Test-Under $viewer 'dotnet') -or ('app\FastMediaSorterCompanion.dll' -in $viewer) -or ('app\FastMediaSorterCompanion.deps.json' -in $viewer) -or ('app\FastMediaSorterCompanion.runtimeconfig.json' -in $viewer) -or ('app\CompanionOnly.dll' -in $viewer) -or ('app\SharedLib.dll' -in $viewer) -or (Test-Under $viewer 'libvlc') -or (Test-Under $viewer 'tessdata') -or (Test-Under $viewer 'tessdata-best') -or ('pdfium.dll' -in $viewer) -or (Test-Under $viewer 'companion') -or (Test-Under $viewer 'filedo') -or (Test-Under $viewer 'exchange') -or ('FastMediaSorterCompanion.exe' -in $viewer))) 'viewer\ holds a file that belongs elsewhere'
        Expect-True "$n codecs and PDFium are offered" (('libvlc\win-x64\libvlc.dll' -in $support) -and ('libvlc\win-x64\libvlccore.dll' -in $support) -and ('libvlc\win-x64\plugins\plugin.dll' -in $support) -and ('pdfium.dll' -in $support)) 'viewer-support\ lacks libvlc or pdfium.dll'
        Expect-True "$n the fast OCR models are offered exactly when the options carry them" ((Test-Under $support 'tessdata') -eq ($mode.Ocr -ne 'none')) 'viewer-support\tessdata does not follow the OCR option'
        Expect-True "$n the best OCR models are offered exactly in the best mode" ((Test-Under $support 'tessdata-best') -eq ($mode.Ocr -eq 'best')) 'viewer-support\tessdata-best does not follow the OCR option'
        Expect-True "$n the viewer staging never carries the share side or the exchange tree" (-not ((Test-Under $all 'exchange') -or (Test-Under $all 'companion') -or (Test-Under $all 'filedo') -or ('FastMediaSorterCompanion.exe' -in $all))) 'the Server stage holds share or exchange files after the viewer staging'
        $defines = [string[]](Get-InstallerIsccDefines -Manifest $manifest)
        $wanted = @(); if (-not $mode.Exchange) { $wanted += '/DNoExchange' }; if ($mode.Ocr -eq 'none') { $wanted += '/DNoOcrModels' }; if ($mode.Ocr -eq 'best') { $wanted += '/DOcrBest' }
        Expect-True "$n both setups take the defines '$($wanted -join ' ')' from the one record" (($defines -join ' ') -eq ($wanted -join ' ')) "got '$($defines -join ' ')'"
    }

    # The record is bound to its stage: every way it can be wrong stops the packaging, with its reason.
    $s = New-FixtureStage -Name 'nomanifest'
    Expect-Throw 'a stage with no manifest is refused' 'has no payload manifest' { Invoke-ViewerStaging $s (Join-Path $work 'server\nomanifest') }

    $s = $staged['fast'].Stage
    Expect-Throw 'a stage staged for another version is refused' 'version 26.11.13.18, expected 26.11.14.1' { Invoke-ViewerStaging $s (Join-Path $work 'server\wrongversion') '26.11.14.0001' }

    $s = New-FixtureStage -Name 'staleexe' -Exe $staleExe
    Expect-Throw 'a stage whose executables are of the previous build cannot be recorded' 'expected 26.11.13.18' { Record-Stage $s }

    foreach ($case in @(
        @{ Name = 'libvlc';        Omit = 'libvlc';        Ocr = 'fast'; Text = 'no libvlc' },
        @{ Name = 'pdfium';        Omit = 'pdfium.dll';    Ocr = 'fast'; Text = 'no pdfium.dll' },
        @{ Name = 'tessdata';      Omit = 'tessdata';      Ocr = 'fast'; Text = 'no tessdata' },
        @{ Name = 'tessdata-best'; Omit = 'tessdata-best'; Ocr = 'best'; Text = 'no tessdata-best' },
        @{ Name = 'magick';        Omit = 'Magick.Native-Q8-x64.dll'; Ocr = 'fast'; Text = 'Magick.Native-Q8-x64.dll' },
        @{ Name = 'worker';        Omit = 'companion\fms-share-worker.exe'; Ocr = 'fast'; Text = 'companion\fms-share-worker.exe' },
        @{ Name = 'filedo';        Omit = 'filedo\release.json'; Ocr = 'fast'; Text = 'filedo\release.json' },
        @{ Name = 'dotnet';        Omit = 'dotnet'; Ocr = 'fast'; Text = 'dotnet\host\fxr\<ver>\hostfxr.dll' },
        @{ Name = 'hostfxr';       Omit = 'dotnet\host\fxr\10.0.16\hostfxr.dll'; Ocr = 'fast'; Text = 'dotnet\host\fxr\<ver>\hostfxr.dll' },
        @{ Name = 'viewer-app';    Omit = 'app\FastMediaSorter_LITE.dll'; Ocr = 'fast'; Text = 'app\FastMediaSorter_LITE.dll' },
        @{ Name = 'companion-app'; Omit = 'app\FastMediaSorterCompanion.dll'; Ocr = 'fast'; Text = 'app\FastMediaSorterCompanion.dll' }
    )) {
        $s = New-FixtureStage -Name "missing-$($case.Name)" -OcrModels $case.Ocr -Omit @($case.Omit)
        Expect-Throw "a stage without $($case.Omit) cannot be recorded (the setups are never packaged without it)" $case.Text { Record-Stage $s $case.Ocr }
    }
    $s = New-FixtureStage -Name 'obsolete-root-dll' -Extra @('D3DCompiler_47_cor3.dll')
    Expect-Throw 'a stage carrying an obsolete single-file root DLL cannot be recorded' 'obsolete single-file root library' { Record-Stage $s }

    $s = New-FixtureStage -Name 'badfiledo'
    # Binary fixture blob tamper; filedo write-text is text-only.
    [IO.File]::AppendAllText((Join-Path $s 'filedo\filedo.exe'), 'x')
    Expect-Throw 'a FileDO that does not match its checksum cannot be recorded' 'FileDO checksum is invalid' { Record-Stage $s }

    $s = New-FixtureStage -Name 'unrunnable-filedo'
    Expect-Throw 'a stage whose FileDO cannot answer is refused by the verb gate' 'does not advertise every verb' { New-InstallerPayloadManifest -Stage $s -Version $Version -OcrModels 'fast' -Exchange $false 6>$null }

    $s = New-FixtureStage -Name 'ocr-contradiction' -OcrModels 'fast'
    Expect-Throw 'models in a stage whose options say none are refused' 'not part of this package' { Record-Stage $s 'none' }
    $s = New-FixtureStage -Name 'exchange-contradiction' -OcrModels 'fast' -Exchange $true
    Expect-Throw 'an exchange tree in a stage whose gate is shut is refused' 'not part of this package' { Record-Stage $s 'fast' $false }
    $s = New-FixtureStage -Name 'exchange-missing' -OcrModels 'fast' -Exchange $false
    Expect-Throw 'an open gate without an exchange tree is refused' 'no exchange' { Record-Stage $s 'fast' $true }

    # After the record: changed, removed, added, or a record that claims more than the stage holds.
    $s = New-FixtureStage -Name 'tamper-changed'
    [void](Record-Stage $s)
    # Binary fixture blob tamper; filedo write-text is text-only.
    [IO.File]::AppendAllText((Join-Path $s 'libvlc\win-x64\libvlc.dll'), 'x')
    Expect-Throw 'a payload file changed after the record stops the Server packaging' 'changed: libvlc\win-x64\libvlc.dll' { Invoke-ViewerStaging $s (Join-Path $work 'server\tamper-changed') }
    $s = New-FixtureStage -Name 'tamper-removed'
    [void](Record-Stage $s)
    Remove-FileDoItem -Path (Join-Path $s 'pdfium.dll') -Permanent
    Expect-Throw 'a payload file removed after the record stops the Server packaging' 'missing: pdfium.dll' { Invoke-ViewerStaging $s (Join-Path $work 'server\tamper-removed') }
    $s = New-FixtureStage -Name 'tamper-added'
    [void](Record-Stage $s)
    Write-Blob (Join-Path $s 'tessdata-best\eng.traineddata')
    Expect-Throw 'a payload added after the record stops the Server packaging' 'unexpected: tessdata-best\eng.traineddata' { Invoke-ViewerStaging $s (Join-Path $work 'server\tamper-added') }
    $s = New-FixtureStage -Name 'claims-more'
    $manifestPath = Get-InstallerPayloadManifestPath -Stage $s
    [void](Record-Stage $s 'fast')
    [void](Write-FileDoText -Path $manifestPath -Text ((Read-FileDoText -Path $manifestPath -MaxBytes '8MB').Replace('"ocrModels": "fast"', '"ocrModels": "best"')) -Replace)
    Expect-Throw 'a record that claims the best models the stage does not hold stops the Server packaging' 'records no files' { Invoke-ViewerStaging $s (Join-Path $work 'server\claims-more') }

    $s = $staged['fast'].Stage
    $busy = Join-Path $work 'server\busy'
    [void](New-FileDoDirectory -Path (Join-Path $busy 'viewer'))
    Expect-Throw 'staging into a Server stage that already has a viewer folder is refused' 'already exists' { Invoke-ViewerStaging $s $busy }

    # --- tier 3: the real compiler ------------------------------------------------------------
    $compiled = $false
    if (-not $SkipCompile) {
        Write-Host 'Tier 3 - ISCC.exe'
        $iscc = $null
        $candidates = @(
            (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
            "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
            "${env:ProgramFiles}\Inno Setup 6\ISCC.exe")
        $onPath = Get-Command ISCC.exe -ErrorAction SilentlyContinue
        if ($onPath) { $candidates = @($onPath.Source) + $candidates }
        foreach ($c in $candidates) { if ($c -and (Test-FileDoPath -Path $c -PathType Leaf)) { $iscc = $c; break } }
        if (-not $iscc) { Fail 'Inno Setup is installed' 'ISCC.exe was not found: the setups could not be compiled' }
        else {
            $compiled = $true
            function Invoke-Iscc([string]$Script, [string]$Stage, [string[]]$Defines) {
                $out = Join-Path $work ('iscc-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
                [void](New-FileDoDirectory -Path $out)
                $arguments = @("/DVersion=$Version", "/DSourceDir=$Stage", "/O$out", '/DFastCompression') + $Defines + @($Script)
                $lines = @(& $iscc @arguments 2>&1 | ForEach-Object { "$_" })
                $embedded = @($lines | Where-Object { $_ -match '^\s*Compressing: ' } | ForEach-Object { ($_ -replace '^\s*Compressing: ', '').Trim() })
                [pscustomobject]@{ Code = $LASTEXITCODE; Lines = $lines; Embedded = $embedded; OutDir = $out }
            }
            # What a setup embedded, per capability, from the compiler's own list of files.
            function Test-Embedded($Result, [string]$Stage, [string]$Relative) {
                $needle = (Join-Path $Stage $Relative).TrimEnd('\')
                @($Result.Embedded | Where-Object { $_.Equals($needle, [StringComparison]::OrdinalIgnoreCase) -or $_.StartsWith($needle + '\', [StringComparison]::OrdinalIgnoreCase) }).Count -gt 0
            }

            foreach ($mode in $modes) {
                $info = $staged[$mode.Name]
                $defines = [string[]](Get-InstallerIsccDefines -Manifest $info.Manifest)
                $n = "[$($mode.Name)]"

                # The Server stage exactly as scripts\Build-ServerInstaller.ps1 assembles it.
                $serverStage = $info.Dest
                [void](Write-FileDoText -Path (Join-Path $serverStage 'LICENSE') -Text "fixture licence`n" -Replace)
                & $stageShare -UserStage $info.Stage -Destination $serverStage 6>$null
                if ($mode.Exchange) { & $stageExchange -Source (Join-Path $info.Stage 'exchange') -Destination $serverStage -Server 6>$null }

                $user = Invoke-Iscc $userIss $info.Stage $defines
                $server = Invoke-Iscc $serverIss $serverStage $defines
                foreach ($r in @(@{ Setup = 'User'; Result = $user; Stage = $info.Stage; Name = 'FastMediaSorter-%V-windows-x64-setup.exe' }, @{ Setup = 'Server'; Result = $server; Stage = $serverStage; Name = 'FastMediaSorter-%V-windows-x64-server-setup.exe' })) {
                    $exe = Join-Path $r.Result.OutDir ($r.Name.Replace('%V', $Version))
                    $exeLen = if (Test-FileDoPath -Path $exe -PathType Leaf) { [int64](Get-FileDoInfo -Path $exe).sizeBytes } else { 0L }
                    $ok = ($r.Result.Code -eq 0) -and ($exeLen -gt 0)
                    if ($ok) { Pass "$n the $($r.Setup) setup compiles from the staged payload ($([Math]::Round($exeLen / 1KB)) KB)" }
                    else { Fail "$n the $($r.Setup) setup compiles from the staged payload" "ISCC exit $($r.Result.Code): $((@($r.Result.Lines | Select-Object -Last 4)) -join ' | ')" }
                }
                if ($user.Code -ne 0 -or $server.Code -ne 0) { continue }
                if ($user.Embedded.Count -eq 0) { Fail "$n the compiler's list of embedded files is readable" 'no "Compressing:" lines in the ISCC output'; continue }

                # FMSWIN-1268: the Share Manager's native image library is in the Server setup without the viewer.
                Expect-True "$n the Server setup embeds the Share Manager's native image library" (Test-Embedded $server $serverStage 'Magick.Native-Q8-x64.dll') 'Magick.Native-Q8-x64.dll is not among the embedded files of the Server stage root'

                foreach ($capability in $map.capabilities) {
                    if (-not $capability.stage) { continue }
                    $expected = Test-InstallerCapabilityExpected -Capability $capability -OcrModels $mode.Ocr -Exchange $mode.Exchange
                    foreach ($stagePath in @($capability.stage)) {
                        $serverRel = if ([string]$capability.server.root) { Join-Path ([string]$capability.server.root) $stagePath } else { $stagePath }
                        $inUser = Test-Embedded $user $info.Stage $stagePath
                        $inServer = Test-Embedded $server $serverStage $serverRel
                        Expect-True "$n $($capability.label): $stagePath is embedded in the User setup exactly when the options carry it" ($inUser -eq $expected) "embedded=$inUser, expected=$expected"
                        Expect-True "$n $($capability.label): $stagePath is embedded in the Server setup exactly when the options carry it" ($inServer -eq $expected) "embedded=$inServer, expected=$expected"
                    }
                }
                Expect-True "$n the Server setup embeds the viewer" (Test-Embedded $server $serverStage 'viewer\FastMediaSorter_LITE.exe') 'viewer\FastMediaSorter_LITE.exe was not embedded'
                Expect-True "$n the User setup embeds the viewer" (Test-Embedded $user $info.Stage 'FastMediaSorter_LITE.exe') 'FastMediaSorter_LITE.exe was not embedded'
                Expect-True "$n the User setup embeds the shared .NET 10 runtime and both app\ payloads" ((Test-Embedded $user $info.Stage 'dotnet\host\fxr\10.0.16\hostfxr.dll') -and (Test-Embedded $user $info.Stage 'app\FastMediaSorter_LITE.dll') -and (Test-Embedded $user $info.Stage 'app\FastMediaSorterCompanion.dll')) 'User setup is missing dotnet\ or app\ payload'
                Expect-True "$n the Server setup embeds the shared .NET 10 runtime and Companion app\ files at root" ((Test-Embedded $server $serverStage 'dotnet\host\fxr\10.0.16\hostfxr.dll') -and (Test-Embedded $server $serverStage 'app\FastMediaSorterCompanion.dll') -and (Test-Embedded $server $serverStage 'app\SharedLib.dll') -and (Test-Embedded $server $serverStage 'app\CompanionOnly.dll')) 'Server setup is missing root dotnet\ or Companion app\ payload'
                Expect-True "$n the Server setup embeds viewer-only app\ files without duplicating dotnet\ or Companion" ((Test-Embedded $server $serverStage 'viewer\app\FastMediaSorter_LITE.dll') -and (Test-Embedded $server $serverStage 'viewer\app\ViewerOnly.dll') -and -not (Test-Embedded $server $serverStage 'viewer\dotnet') -and -not (Test-Embedded $server $serverStage 'viewer\app\FastMediaSorterCompanion.dll')) 'Server setup duplicated dotnet\ or Companion or missed viewer app\ payload'
            }

            # A setup whose payload is missing must not compile (never a smaller, apparently complete installer).
            $fast = $staged['fast']
            $defines = [string[]](Get-InstallerIsccDefines -Manifest $fast.Manifest)
            $serverBroken = Join-Path $work 'server\broken'
            Copy-FileDoItem -Source $fast.Dest -Destination $serverBroken -Replace -Permanent
            Remove-FileDoItem -Path (Join-Path $serverBroken 'viewer-support\pdfium.dll') -Permanent
            $r = Invoke-Iscc $serverIss $serverBroken $defines
            Expect-True 'the Server setup does not compile without the viewer PDF payload' (($r.Code -ne 0) -and (($r.Lines -join "`n") -match 'pdfium')) "ISCC exit $($r.Code)"
            $serverBroken2 = Join-Path $work 'server\broken2'
            Copy-FileDoItem -Source $fast.Dest -Destination $serverBroken2 -Replace -Permanent
            Remove-FileDoItem -Path (Join-Path $serverBroken2 'viewer-support\tessdata') -Permanent
            $r = Invoke-Iscc $serverIss $serverBroken2 $defines
            Expect-True 'the Server setup does not compile without the OCR models its options carry' ($r.Code -ne 0) "ISCC exit $($r.Code)"
            $serverBrokenDotnet = Join-Path $work 'server\broken-dotnet'
            Copy-FileDoItem -Source $fast.Dest -Destination $serverBrokenDotnet -Replace -Permanent
            Remove-FileDoItem -Path (Join-Path $serverBrokenDotnet 'dotnet') -Permanent
            $r = Invoke-Iscc $serverIss $serverBrokenDotnet $defines
            Expect-True 'the Server setup does not compile without the shared .NET 10 runtime' ($r.Code -ne 0) "ISCC exit $($r.Code)"
            $serverDupDotnet = Join-Path $work 'server\dup-dotnet'
            Copy-FileDoItem -Source $fast.Dest -Destination $serverDupDotnet -Replace -Permanent
            [void](New-FileDoDirectory -Path (Join-Path $serverDupDotnet 'viewer\dotnet'))
            $r = Invoke-Iscc $serverIss $serverDupDotnet $defines
            Expect-True 'the Server setup does not compile with a duplicate viewer\dotnet\ folder' ($r.Code -ne 0) "ISCC exit $($r.Code)"
            $userBroken = New-FixtureStage -Name 'user-broken'
            Remove-FileDoItem -Path (Join-Path $userBroken 'libvlc') -Permanent
            $r = Invoke-Iscc $userIss $userBroken $defines
            Expect-True 'the User setup does not compile without the codecs' ($r.Code -ne 0) "ISCC exit $($r.Code)"
            $userBrokenDotnet = New-FixtureStage -Name 'user-broken-dotnet'
            Remove-FileDoItem -Path (Join-Path $userBrokenDotnet 'dotnet') -Permanent
            $r = Invoke-Iscc $userIss $userBrokenDotnet $defines
            Expect-True 'the User setup does not compile without the shared .NET 10 runtime' ($r.Code -ne 0) "ISCC exit $($r.Code)"
        }
    }
} finally {
    Remove-FileDoItem -Path $work -Permanent -IgnoreErrors
}

if ($failures.Count -gt 0) { Exit-Verdict 'InstallerComponentParity' 1 "$($failures.Count) case(s) wrong: $((@($failures | Select-Object -First 6)) -join '; ')" }
if ($SkipCompile) { Exit-Verdict 'InstallerComponentParity' 2 'the mapping and the staging hold; the setups were not compiled (-SkipCompile), so they were not inspected' }
if (-not $compiled) { Exit-Verdict 'InstallerComponentParity' 2 'the mapping and the staging hold; the setups could not be compiled' }
Exit-Verdict 'InstallerComponentParity' 0 'both setups offer the same capabilities and carry matching payloads in every OCR mode and gate state; every missing payload stops the packaging'
