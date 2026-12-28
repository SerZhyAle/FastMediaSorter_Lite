<#
.SYNOPSIS
    Opt-in real captures of the context-help windows of the viewer and the Share Manager (specification 267).
.DESCRIPTION
    Runs on the stage machine via windows-stage.ps1 run (pushing the built bin\Release programs,
    pre-built Ui.Tests.dll, help-map.json, assets\glyphs, assets\exchange-mark, scripts\lib, and
    this script with -NoBuild -OwnProfile). help-map.json chooses the route of a topic:
    - a topic of a WinForms row: retired (no WinForms capture harness remains);
    - a topic whose row has 'window' (a kit window): scripts/Capture-UiWindow.ps1 -Shown -Set live, the built program of
      bin\Release (or -ProductDir), one capture per locale and theme. A topic is written only when all of its captures were taken.
    The output is one PNG per topic, locale and theme plus a hash manifest
    (docs/help/context-help-capture-evidence.json); its hand-kept "declared" list (topics captured by the settings
    test, topics that cannot be captured) is preserved, and the kit route skips those topics. This check is hand-run,
    never a default test step. -Topics limits the run to some topics; their records replace only their own in the
    manifest.
#>
[CmdletBinding()]
param([string]$OutDir = '', [string[]]$Topics = @(), [switch]$NoBuild, [string]$ProductDir = '', [string]$TestAssembly = '', [switch]$OwnProfile)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'lib/Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib/UiCapture.ps1')
. (Join-Path $PSScriptRoot 'lib/FileDoCli.ps1')
trap { Write-Host $_.Exception.Message; Exit-Verdict 'Capture-ContextHelp' 2 'capture could not complete' }
if (!$OutDir) { $OutDir = Join-Path $root 'docs/help' }
else { $OutDir = [IO.Path]::GetFullPath($OutDir, (Get-Location).ProviderPath) }
Write-Subject 'Capture-ContextHelp' "real viewer and Share Manager windows in 13 locales, light/dark; $OutDir"

$evidenceName = 'context-help-capture-evidence.json'
$kitMethod = 'Shown kit window; PrintWindow by process-owned HWND'
$Topics = @($Topics | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$map = Read-FileDoText -Path (Join-Path $root 'help-map.json') | ConvertFrom-Json
$evidenceInput = Join-Path $root "docs/help/$evidenceName"
if (-not (Test-FileDoPath -Path $evidenceInput)) {
    $evidenceInput = Join-Path $OutDir $evidenceName
}
if (-not (Test-FileDoPath -Path $evidenceInput)) {
    Exit-Verdict 'Capture-ContextHelp' 2 "missing $evidenceName in docs/help or $OutDir"
}
$declared = (Read-FileDoText -Path $evidenceInput -MaxBytes '16MB' | ConvertFrom-Json).declared
$declaredTopics = @($declared | ForEach-Object topic)
$windowRows = @($map.surfaces | Where-Object { $_.form -in @('page', 'both') -and $_.help -and $_.PSObject.Properties['window'] })
$windowTopics = @($windowRows | ForEach-Object help | Sort-Object -Unique)
$kitCaptureTargets = [ordered]@{
    'settings'                       = @{ Window = 'settings';          Kind = 'page';   Entry = 'general' }
    'hotkeys'                        = @{ Window = 'settings';          Kind = 'page';   Entry = 'hotkeys' }
    'resource-manager'               = @{ Window = 'settings';          Kind = 'page';   Entry = 'resources' }
    'image-editor'                   = @{ Window = 'editor';            Kind = 'page';   Entry = 'editor-body' }
    'thumbnail-panel'                = @{ Window = 'files';             Kind = 'page';   Entry = 'files-body' }
    'welcome'                        = @{ Window = 'ask';               Kind = 'dialog'; Entry = 'welcome' }
    'file-details'                   = @{ Window = 'ask';               Kind = 'dialog'; Entry = 'file-details' }
    'resource-edit'                  = @{ Window = 'settings';          Kind = 'dialog'; Entry = 'res_Edit' }
    'exchange-connect'               = @{ Window = 'ask';               Kind = 'dialog'; Entry = 'exchange-connect' }
    'share-main'                     = @{ Window = 'share-main';        Kind = 'page';   Entry = 'folders' }
    'share-overview'                 = @{ Window = 'share-main';        Kind = 'page';   Entry = 'overview' }
    'share-settings'                 = @{ Window = 'share-main';        Kind = 'page';   Entry = 'startup' }
    'sftp-settings'                  = @{ Window = 'share-main';        Kind = 'page';   Entry = 'network' }
    'share-settings-drive'           = @{ Window = 'share-main';        Kind = 'page';   Entry = 'drive' }
    'scheduled-history'              = @{ Window = 'scheduled-history'; Kind = 'page';   Entry = 'scheduled-history' }
    'exchange-server-settings'       = @{ Window = 'exchange-server';   Kind = 'page';   Entry = 'exchange' }
    'share-disks'                    = @{ Window = 'share-main';        Kind = 'page';   Entry = 'disks' }
    'internet-access'                = @{ Window = 'share-main';        Kind = 'page';   Entry = 'internet' }
    'exchange-account'               = @{ Window = 'share-main';        Kind = 'page';   Entry = 'exchange-account' }
    'share-live-broadcast'           = @{ Window = 'share-main';        Kind = 'page';   Entry = 'live' }
    'share-broadcasts'               = @{ Window = 'share-main';        Kind = 'page';   Entry = 'broadcasts' }
    'scheduled-operation'            = @{ Window = 'scheduled-manager'; Kind = 'dialog'; Entry = 'scheduled-operation' }
    'share-root-params'              = @{ Window = 'share-main';        Kind = 'dialog'; Entry = 'resource-params'; State = 'edit' }
    'share-resource-add'             = @{ Window = 'share-main';        Kind = 'dialog'; Entry = 'resource-params'; State = 'add' }
    'share-exchange-password-change' = @{ Window = 'share-main';        Kind = 'dialog'; Entry = 'dlg-password-change' }
    'exchange-account-admin'         = @{ Window = 'exchange-server';   Kind = 'dialog'; Entry = 'exchange.account.add' }
    'exchange-account-limits'        = @{ Window = 'exchange-server';   Kind = 'dialog'; Entry = 'exchange.account.limits' }
    'exchange-invitation-create'     = @{ Window = 'exchange-server';   Kind = 'dialog'; Entry = 'exchange.inv.create.dialog' }
    'exchange-shared-invitation'     = @{ Window = 'exchange-server';   Kind = 'dialog'; Entry = 'exchange.reg.shared.dialog' }
}
$allKitTopics = @((@($windowTopics) + @($kitCaptureTargets.Keys)) | Sort-Object -Unique)
$kitTopics = @($allKitTopics | Where-Object { $_ -cnotin $declaredTopics -and ($Topics.Count -eq 0 -or $_ -cin $Topics) })
$harnessTopics = @($Topics | Where-Object { $_ -cnotin $allKitTopics })
foreach ($skipped in @($Topics | Where-Object { $_ -cin $allKitTopics -and $_ -cin $declaredTopics })) {
    Write-Host "  $skipped is a declared topic; it is not captured"
}

# The page of a kit topic: the page whose help id or id is the topic or the row id, else the row's first page row.
function Find-KitPage($row) {
    $uiRoots = @((Join-Path $root 'src/Ui'), (Join-Path $root 'src/FastMediaSorterCompanion/Ui')) | Where-Object { Test-FileDoPath -Path $_ -PathType Container }
    $pages = if ($uiRoots) {
        foreach ($uiRoot in @($uiRoots)) {
            foreach ($file in @(Get-FileDoFiles -Path $uiRoot -Name '*.vb' -ExcludeHidden)) {
                $text = Read-FileDoText -Path $file.fullPath
            $nodes = @([regex]::Matches($text, 'New PageNode\(\s*(?:"([^"]+)"|([A-Za-z_][A-Za-z0-9_]*)\b)'))
            for ($i = 0; $i -lt $nodes.Count; $i++) {
                $nodeId = if ($nodes[$i].Groups[1].Success) {
                    $nodes[$i].Groups[1].Value
                } else {
                    $constName = [regex]::Escape($nodes[$i].Groups[2].Value)
                    $constMatch = [regex]::Match($text, "\bConst\s+$constName\s+As\s+String\s*=\s*""([^""]+)""")
                    if ($constMatch.Success) { $constMatch.Groups[1].Value } else { '' }
                }
                if (-not $nodeId) { continue }
                $end = if ($i + 1 -lt $nodes.Count) { $nodes[$i + 1].Index } else { $text.Length }
                $helpId = [regex]::Match($text.Substring($nodes[$i].Index, $end - $nodes[$i].Index), '\.HelpId\s*=\s*"([^"]+)"')
                [pscustomobject]@{ Id = $nodeId; HelpId = $helpId.Groups[1].Value }
            }
            }
        }
    } else { @() }
    $keySets = @(, @($row.help, $row.id))
    $first = @($row.pages | Where-Object { $_ }) | Select-Object -First 1
    if ($first) { $keySets += , @($first.id, ($first.id -creplace ('^(' + [regex]::Escape($row.id) + '|' + [regex]::Escape($row.window) + ')\.'), '')) }
    foreach ($keys in $keySets) {
        $found = @($pages | Where-Object { $_.HelpId -cin $keys -or $_.Id -cin $keys }) | Select-Object -First 1
        if ($found) { return $found.Id }
    }
    return $null
}

# Replaces the records of one topic; every other record and the declared list stay.
function Write-KitEvidence([string]$topic, [object[]]$records) {
    $file = Join-Path $OutDir $evidenceName
    $evidence = if (Test-FileDoPath -Path $file) { Read-FileDoText -Path $file -MaxBytes '16MB' | ConvertFrom-Json }
        else { [pscustomobject]@{ schema = 1; declared = @($declared); screenshots = @() } }
    $items = [object[]](@($evidence.screenshots | Where-Object { $_.topic -cne $topic }) + $records)
    $paths = [string[]]@($items | ForEach-Object { $_.path })
    [Array]::Sort([Array]$paths, [Array]$items, [Collections.IComparer][StringComparer]::Ordinal)
    $evidence.screenshots = $items
    [void](Write-FileDoText -Path $file -Text ($evidence | ConvertTo-Json -Depth 5) -Replace -Encoding 'utf-8')
}

if ($harnessTopics.Count -gt 0) {
    $harnessDir = Join-Path $root 'tests/Integration/ContextHelpCaptures'
    $harnessSources = @(Get-FileDoFiles -Path $harnessDir -Name '*.cs' -ExcludeHidden)
    if ($harnessSources.Count -eq 0) {
        Exit-Verdict 'Capture-ContextHelp' 2 "WinForms capture harness sources were retired; no kit capture target is declared for: $($harnessTopics -join ', ')"
    }
    if (-not $NoBuild) {
        & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'Invoke-Tests.ps1') -Build modern
        if ($LASTEXITCODE -ne 0) { Exit-Verdict 'Capture-ContextHelp' $LASTEXITCODE 'viewer build did not pass' }
    }
    $harnessArgs = @($OutDir, '--topics', ($harnessTopics -join ','))
    & dotnet run --project (Join-Path $harnessDir 'ContextHelpCaptures.csproj') -- @harnessArgs
    $captureCode = $LASTEXITCODE
    if ($captureCode -notin @(0, 1, 2)) { $captureCode = 2 }
    if ($captureCode -ne 0) { Exit-Verdict 'Capture-ContextHelp' $captureCode 'see capture diagnostics above; no complete capture set accepted' }
}

$locales = @('en', 'ru', 'uk', 'de', 'it', 'es', 'fr', 'pt', 'ar', 'hi', 'bn', 'ur', 'zh')
$themes = @('light', 'dark')
$scratch = Join-Path $root "temp/scratch/context-help-kit/$([Guid]::NewGuid().ToString('N'))"
$built = [bool]$NoBuild
foreach ($topic in $kitTopics) {
    if ($kitCaptureTargets.Contains($topic)) {
        $target = $kitCaptureTargets[$topic]
        $targetWindow = $target.Window
        $targetKind = $target.Kind
        $targetEntry = $target.Entry
        $targetState = if ($target.ContainsKey('State') -and $target.State) { [string]$target.State } else { 'default' }
    } else {
        $row = $windowRows | Where-Object { $_.help -ceq $topic } | Select-Object -First 1
        $targetWindow = $row.window
        $targetKind = 'page'
        $targetEntry = Find-KitPage $row
        $targetState = 'default'
        # A window without a page tree has none to name; a window with pages then yields several pictures and is refused below.
        if (-not $targetEntry -and $row.pages) { Exit-Verdict 'Capture-ContextHelp' 2 "no page of window '$targetWindow' answers topic '$topic'" }
    }
    $dir = Join-Path $scratch $topic
    $captureArgs = @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'Capture-UiWindow.ps1'),
        '-Window', $targetWindow,
        '-Theme', ($themes -join ','),
        '-Scale', '100',
        '-Language', ($locales -join ','),
        '-Set', 'live', '-Shown', '-OutDir', $dir)
    if ($targetState -cne 'default') { $captureArgs += @('-State', $targetState) }
    if ($targetKind -eq 'dialog') { $captureArgs += @('-Dialog', $targetEntry) }
    elseif ($targetEntry) { $captureArgs += @('-Page', $targetEntry) }
    if ($built) { $captureArgs += '-NoBuild' }
    if ($ProductDir) { $captureArgs += @('-ProductDir', $ProductDir) }
    if ($TestAssembly) { $captureArgs += @('-TestAssembly', $TestAssembly) }
    if ($OwnProfile) { $captureArgs += '-OwnProfile' }
    & pwsh @captureArgs
    $code = $LASTEXITCODE
    $built = $true
    if ($code -ne 0) {
        $verdict = if ($code -eq 1) { 1 } else { 2 }
        Exit-Verdict 'Capture-ContextHelp' $verdict "capture failed for $topic (exit $code); nothing was written for this topic"
    }
    $shots = [Collections.Generic.List[object]]::new()
    foreach ($locale in $locales) {
        foreach ($theme in $themes) {
            $pngPath = $null
            if ($targetEntry) {
                $pngPath = Join-Path $dir (Get-UiCaptureName -Window $targetWindow -Entry $targetEntry -State $targetState -Set 'live' -Language $locale -Theme $theme -Scale 100 -UiProfile 'compact')
            } else {
                $matched = @(Get-FileDoFiles -Path $dir -Name "*__live__${locale}__${theme}__100__compact.png" -Depth 1 -ExcludeHidden)
                if ($matched.Count -eq 1) { $pngPath = $matched[0].fullPath }
            }
            if (-not $pngPath -or -not (Test-FileDoPath -Path $pngPath -PathType Leaf) -or [int64](Get-FileDoInfo -Path $pngPath).sizeBytes -le 0) {
                Exit-Verdict 'Capture-ContextHelp' 2 "no capture of $topic ($locale, $theme); nothing was written for this topic"
            }
            $sidecarPath = [IO.Path]::ChangeExtension($pngPath, '.json')
            if (-not (Test-FileDoPath -Path $sidecarPath -PathType Leaf)) {
                Exit-Verdict 'Capture-ContextHelp' 2 "missing capture sidecar for $topic ($locale, $theme); nothing was written for this topic"
            }
            $sidecar = Read-FileDoText -Path $sidecarPath | ConvertFrom-Json
            if ($sidecar.method -cne $kitMethod -or $sidecar.host -cne 'product-exe' -or
                $sidecar.language -cne $locale -or $sidecar.theme -cne $theme -or
                [int]$sidecar.scale -ne 100 -or [string]::IsNullOrWhiteSpace($sidecar.isolatedProfile)) {
                Exit-Verdict 'Capture-ContextHelp' 2 "invalid capture attestation for $topic ($locale, $theme); nothing was written for this topic"
            }
            $shots.Add([pscustomobject]@{ Locale = $locale; Theme = $theme; File = $pngPath; Sidecar = $sidecar })
        }
    }
    $records = foreach ($shot in $shots) {
        $relative = "$($shot.Locale)/$topic-$($shot.Theme).png"
        $targetPath = Join-Path $OutDir $relative
        New-FileDoDirectory -Path (Split-Path $targetPath -Parent) | Out-Null
        Copy-FileDoItem -Source $shot.File -Destination $targetPath -Replace
        [pscustomobject][ordered]@{
            locale = $shot.Locale; theme = $shot.Theme; topic = $topic; path = $relative
            sha256 = (Get-FileDoSha256 -Path $targetPath)
            width = $shot.Sidecar.pixelWidth; height = $shot.Sidecar.pixelHeight; dpi = 96
            os = [Environment]::OSVersion.VersionString
            architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
            capturedUtc = [DateTime]::UtcNow.ToString('o'); method = $kitMethod
            isolatedProfile = $shot.Sidecar.isolatedProfile
            state = "built program, window $targetWindow$(if ($targetEntry) { ", $targetKind $targetEntry" })$(if ($targetState -cne 'default') { " ($targetState)" })"
        }
    }
    Write-KitEvidence $topic @($records)
}

$evidence = Read-FileDoText -Path (Join-Path $OutDir $evidenceName) -MaxBytes '16MB' | ConvertFrom-Json
$count = @($evidence.screenshots).Count
Exit-Verdict 'Capture-ContextHelp' 0 "$count real captures in the hash manifest; $(@($evidence.declared).Count) topics declared there"
