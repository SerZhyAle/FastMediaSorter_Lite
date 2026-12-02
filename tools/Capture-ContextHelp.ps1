<#
.SYNOPSIS
    Opt-in real captures of the context-help windows of the viewer and the Share Manager (specification 267).
.DESCRIPTION
    Needs an unlocked desktop. help-map.json chooses the route of a topic:
    - a topic of a WinForms row: the ContextHelpCaptures harness. It uses isolated viewer/manager registry profiles,
      restores them in finally, and never starts capture, sign-in, a worker, a listener or a service: every window is
      shown with synthetic sample data and closed by disposal.
    - a topic whose row has 'window' (a kit window): tools/Capture-UiWindow.ps1 -Shown -Set live, the built program of
      bin\Release, one capture per locale and theme. A topic is written only when all of its captures were taken.
    The output is one PNG per topic, locale and theme plus a hash manifest
    (docs/help/context-help-capture-evidence.json); its hand-kept "declared" list (topics captured by the settings
    test, topics that cannot be captured) is preserved, and the kit route skips those topics. This check is hand-run,
    never a default test step. -Topics limits the run to some topics; their records replace only their own in the
    manifest.
#>
[CmdletBinding()]
param([string]$OutDir = '', [string[]]$Topics = @())
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'lib/Verdict.ps1')
trap { Write-Host $_.Exception.Message; Exit-Verdict 'Capture-ContextHelp' 2 'capture could not complete' }
if (!$OutDir) { $OutDir = Join-Path $root 'docs/help' }
$OutDir = [IO.Path]::GetFullPath($OutDir)
Write-Subject 'Capture-ContextHelp' "real viewer and Share Manager windows in 13 locales, light/dark; $OutDir"

$evidenceName = 'context-help-capture-evidence.json'
$kitMethod = 'Shown kit window; PrintWindow by process-owned HWND'
$Topics = @($Topics | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$map = Get-Content -LiteralPath (Join-Path $root 'help-map.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$declared = (Get-Content -LiteralPath (Join-Path $root "docs/help/$evidenceName") -Raw -Encoding UTF8 | ConvertFrom-Json).declared
$declaredTopics = @($declared | ForEach-Object topic)
$windowRows = @($map.surfaces | Where-Object { $_.form -in @('page', 'both') -and $_.help -and $_.PSObject.Properties['window'] })
$windowTopics = @($windowRows | ForEach-Object help | Sort-Object -Unique)
$kitTopics = @($windowTopics | Where-Object { $_ -cnotin $declaredTopics -and ($Topics.Count -eq 0 -or $_ -cin $Topics) })
$harnessTopics = @($Topics | Where-Object { $_ -cnotin $windowTopics })
foreach ($skipped in @($Topics | Where-Object { $_ -cin $windowTopics -and $_ -cin $declaredTopics })) {
    Write-Host "  $skipped is a declared topic; it is not captured"
}

# The page of a kit topic: the page whose help id or id is the topic or the row id, else the row's first page row.
function Find-KitPage($row) {
    $pages = foreach ($file in (Get-ChildItem (Join-Path $root 'src/Ui'), (Join-Path $root 'src/FastMediaSorterCompanion/Ui') -Filter '*.vb' -Recurse)) {
        $text = [IO.File]::ReadAllText($file.FullName)
        $nodes = @([regex]::Matches($text, 'New PageNode\(\s*"([^"]+)"'))
        for ($i = 0; $i -lt $nodes.Count; $i++) {
            $end = if ($i + 1 -lt $nodes.Count) { $nodes[$i + 1].Index } else { $text.Length }
            $helpId = [regex]::Match($text.Substring($nodes[$i].Index, $end - $nodes[$i].Index), '\.HelpId\s*=\s*"([^"]+)"')
            [pscustomobject]@{ Id = $nodes[$i].Groups[1].Value; HelpId = $helpId.Groups[1].Value }
        }
    }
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
    $evidence = if (Test-Path -LiteralPath $file) { Get-Content -LiteralPath $file -Raw -Encoding UTF8 | ConvertFrom-Json }
        else { [pscustomobject]@{ schema = 1; declared = @($declared); screenshots = @() } }
    $items = [object[]](@($evidence.screenshots | Where-Object { $_.topic -cne $topic }) + $records)
    $paths = [string[]]@($items | ForEach-Object { $_.path })
    [Array]::Sort([Array]$paths, [Array]$items, [Collections.IComparer][StringComparer]::Ordinal)
    $evidence.screenshots = $items
    [IO.File]::WriteAllText($file, ($evidence | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
}

if ($Topics.Count -eq 0 -or $harnessTopics.Count -gt 0) {
    & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'Invoke-Tests.ps1') -Build modern
    if ($LASTEXITCODE -ne 0) { Exit-Verdict 'Capture-ContextHelp' $LASTEXITCODE 'viewer build did not pass' }
    $harnessArgs = @($OutDir)
    if ($harnessTopics.Count -gt 0) { $harnessArgs += @('--topics', ($harnessTopics -join ',')) }
    & dotnet run --project (Join-Path $root 'tests/Integration/ContextHelpCaptures/ContextHelpCaptures.csproj') -- @harnessArgs
    $captureCode = $LASTEXITCODE
    if ($captureCode -notin @(0, 1, 2)) { $captureCode = 2 }
    if ($captureCode -ne 0) { Exit-Verdict 'Capture-ContextHelp' $captureCode 'see capture diagnostics above; no complete capture set accepted' }
}

$scratch = Join-Path $root "temp/scratch/context-help-kit/$([Guid]::NewGuid().ToString('N'))"
$built = $false
foreach ($topic in $kitTopics) {
    $row = $windowRows | Where-Object { $_.help -ceq $topic } | Select-Object -First 1
    $page = Find-KitPage $row
    # A window without a page tree has none to name; a window with pages then yields several pictures and is refused below.
    if (-not $page -and $row.pages) { Exit-Verdict 'Capture-ContextHelp' 2 "no page of window '$($row.window)' answers topic '$topic'" }
    $shots = [Collections.Generic.List[object]]::new()
    foreach ($locale in @('en', 'ru', 'uk', 'de', 'it', 'es', 'fr', 'pt', 'ar', 'hi', 'bn', 'ur', 'zh')) {
        foreach ($theme in @('light', 'dark')) {
            $dir = Join-Path $scratch "$topic/$locale-$theme"
            $captureArgs = @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'Capture-UiWindow.ps1'), '-Window', $row.window,
                '-Theme', $theme, '-Scale', '100', '-Language', $locale, '-Set', 'live', '-Shown', '-OutDir', $dir)
            if ($page) { $captureArgs += @('-Page', $page) }
            if ($built) { $captureArgs += '-NoBuild' }
            & pwsh @captureArgs
            $code = $LASTEXITCODE
            $built = $true
            $png = @(Get-ChildItem -LiteralPath $dir -Filter '*.png' -ErrorAction SilentlyContinue)
            if ($code -ne 0 -or $png.Count -ne 1) {
                $verdict = if ($code -eq 1) { 1 } else { 2 }
                Exit-Verdict 'Capture-ContextHelp' $verdict "no capture of $topic ($locale, $theme); nothing was written for this topic"
            }
            $sidecar = Get-Content -LiteralPath ([IO.Path]::ChangeExtension($png[0].FullName, '.json')) -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($sidecar.method -cne $kitMethod -or $sidecar.host -cne 'product-exe') {
                Exit-Verdict 'Capture-ContextHelp' 2 "the capture of $topic ($locale, $theme) is not one of the built program"
            }
            if ($sidecar.language -cne $locale -or $sidecar.theme -cne $theme) {
                Exit-Verdict 'Capture-ContextHelp' 2 "the built program did not verify the capture language and theme for $topic ($locale, $theme)"
            }
            $shots.Add([pscustomobject]@{ Locale = $locale; Theme = $theme; File = $png[0].FullName; Sidecar = $sidecar })
        }
    }
    $records = foreach ($shot in $shots) {
        $relative = "$($shot.Locale)/$topic-$($shot.Theme).png"
        $target = Join-Path $OutDir $relative
        New-Item -ItemType Directory -Force (Split-Path $target -Parent) | Out-Null
        Copy-Item -LiteralPath $shot.File -Destination $target -Force
        [pscustomobject][ordered]@{
            locale = $shot.Locale; theme = $shot.Theme; topic = $topic; path = $relative
            sha256 = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
            width = $shot.Sidecar.pixelWidth; height = $shot.Sidecar.pixelHeight; dpi = 96
            os = [Environment]::OSVersion.VersionString
            architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
            capturedUtc = [DateTime]::UtcNow.ToString('o'); method = $kitMethod
            isolatedProfile = $shot.Sidecar.isolatedProfile
            state = "built program, window $($row.window)$(if ($page) { ", page $page" })"
        }
    }
    Write-KitEvidence $topic @($records)
}

$evidence = Get-Content -LiteralPath (Join-Path $OutDir $evidenceName) -Raw -Encoding UTF8 | ConvertFrom-Json
$count = @($evidence.screenshots).Count
Exit-Verdict 'Capture-ContextHelp' 0 "$count real captures in the hash manifest; $(@($evidence.declared).Count) topics declared there"
