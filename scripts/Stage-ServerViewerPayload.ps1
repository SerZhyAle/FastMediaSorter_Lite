<#
.SYNOPSIS
    Stages the OPTIONAL viewer component of the Server edition installer and its offline support
    payloads (ticket 132 Q132-1, L0307).

.DESCRIPTION
    The Server edition leads with the server role; the media and file manager rides along as an
    unchecked component. This script lays the viewer's files down under <Destination>\viewer\ and the
    offline support payloads it can be given under <Destination>\viewer-support\, where
    FastMediaSorterServer.iss looks for them (the viewer component exists only when
    <Destination>\viewer\FastMediaSorter_LITE.exe does).

    Everything comes from the User stage of THE SAME build, taken through its payload manifest
    (scripts\lib\InstallerPayloadSelection.ps1; the manifest is written by scripts\Build-Installer.ps1 and
    records the version, the pair's OCR and exchange options and every file's SHA-256):

        viewer\            both viewer exes, viewer-only managed files under viewer\app\, and the
                           libraries they load - omitting the shared .NET 10 runtime (dotnet\) and
                           Companion-owned app\ files already staged at the Server root
        viewer-support\    libvlc\ (video codecs), pdfium.dll (PDF preview), tessdata\ and
                           tessdata-best\ (OCR models) - exactly the trees the manifest records, so the
                           Server setup offers the same offline set the User setup does

    Nothing of the shared .NET 10 runtime (dotnet\), the share side (the Share Manager exe,
    Companion app\ files, companion\, filedo\: staged by Stage-ServerSharePayload.ps1), or the
    exchange tree is copied here: the exchange gate is judged on its own by the packagers, and a
    viewer-only selection can never carry the tree or duplicate the runtime.

    A missing or mismatched manifest, a stage that no longer matches it, or a file that did not arrive
    stops the script with an actionable message; nothing is ever staged with a warning.

.PARAMETER UserStage
    The User edition's staged tree (temp\build\stage\FastMediaSorter-<version>-windows-x64).

.PARAMETER Destination
    The Server edition's stage.

.PARAMETER Version
    Expected version of the staged viewer executables and of the payload manifest.

.PARAMETER Require
    Retained for callers of the earlier script. A missing viewer is always an error.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$UserStage,
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][string]$Version,
    [switch]$Require
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\InstallerPayloadSelection.ps1')
. (Join-Path $PSScriptRoot 'lib\SharedRuntimeStaging.ps1')

$mainline = 'FastMediaSorter_LITE.exe'
$remedy = "Run scripts\Build-Installer.ps1 -Version $Version with the required payload options first, then retry the Server package."

[void](ConvertTo-InstallerVersionNumbers $Version)
foreach ($exe in @($mainline, 'FastMediaSorter_x86.exe')) {
    Assert-InstallerExeVersion -Stage $UserStage -Relative $exe -Version $Version -Remedy $remedy
}
$manifest = Read-InstallerPayloadManifest -Stage $UserStage -Version $Version
Assert-InstallerStageMatchesManifest -Manifest $manifest -Stage $UserStage

$map = Get-InstallerComponentMap
$userRoot = (Resolve-FileDoPath -Path $UserStage).TrimEnd('\')
$stageFiles = @($manifest.files | ForEach-Object { [string]$_.path })
$sizes = @{}
foreach ($f in $manifest.files) { $sizes[[string]$f.path] = [int64]$f.size }

$companionDepsPath = Join-Path $userRoot 'app\FastMediaSorterCompanion.deps.json'
if (-not (Test-FileDoPath -Path $companionDepsPath -PathType Leaf)) {
    throw "User stage '$UserStage' is missing app\FastMediaSorterCompanion.deps.json. $remedy"
}
$companionAppSet = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($rel in @(Get-AppDepsRelativeFiles -DepsJsonPath $companionDepsPath)) {
    [void]$companionAppSet.Add($rel)
}

# What goes where: the viewer's own files under viewer\ (omitting app\ files already owned by
# Companion's deps.json and never copying dotnet\), each support capability the pair carries under
# viewer-support\. A capability the options leave out (no OCR models, ..) was already proven absent from
# the stage; it is simply not in the manifest.
$plan = New-Object Collections.Generic.List[object]
foreach ($capability in $map.capabilities) {
    $root = [string]$capability.server.root
    if ($capability.server.component -ne 'viewer' -and $root -ne [string]$map.serverSupportRoot) { continue }
    if (-not (Test-InstallerCapabilityExpected -Capability $capability -OcrModels ([string]$manifest.ocrModels) -Exchange ([bool]$manifest.exchange))) { continue }
    $files = @(Get-InstallerCapabilityFiles -Map $map -Capability $capability -StageFiles $stageFiles)
    if ([string]$capability.id -eq 'viewer') {
        $files = @($files | Where-Object {
            -not ($_.StartsWith('app\', [StringComparison]::OrdinalIgnoreCase) -and $companionAppSet.Contains($_.Substring(4)))
        })
    }
    if ($files.Count -eq 0) { throw "The payload manifest of '$UserStage' records no files for '$($capability.label)'. $remedy" }
    foreach ($rel in $files) { $plan.Add([pscustomobject]@{ Capability = [string]$capability.id; Source = $rel; Target = (Join-Path $root $rel) }) }
}
if (-not ($plan | Where-Object { $_.Source -eq $mainline })) { throw "The viewer payload was planned without $mainline - refusing to hand the installer a half-viewer." }
foreach ($reqViewerApp in @('app\FastMediaSorter_LITE.dll', 'app\FastMediaSorter_LITE.deps.json', 'app\FastMediaSorter_LITE.runtimeconfig.json')) {
    if (-not ($plan | Where-Object { $_.Source -ieq $reqViewerApp })) {
        throw "The viewer payload was planned without $reqViewerApp - refusing to hand the installer a half-viewer."
    }
}
if ($plan | Where-Object { $_.Source.StartsWith('dotnet\', [StringComparison]::OrdinalIgnoreCase) }) {
    throw "The viewer payload plan unexpectedly includes dotnet\ files; the shared runtime must live only at the Server root."
}

foreach ($root in @([string]$map.serverViewerRoot, [string]$map.serverSupportRoot)) {
    $dir = Join-Path $Destination $root
    if (Test-FileDoPath -Path $dir) { throw "Destination '$dir' already exists. Use an empty Server stage." }
}
$createdDirs = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
foreach ($step in $plan) {
    $target = Join-Path $Destination $step.Target
    $parent = Split-Path $target -Parent
    if ($createdDirs.Add($parent)) { [void](New-FileDoDirectory -Path $parent) }
    Copy-FileDoItem -Source (Join-Path $userRoot $step.Source) -Destination $target -Replace -Permanent
}

# Verify what arrived: every planned file is there with the recorded size, and each root holds nothing else.
$targetFulls = @($plan | ForEach-Object { [IO.Path]::GetFullPath((Join-Path $Destination $_.Target)) })
$targetByPath = @{}
foreach ($row in @((Test-FileDoPaths -Path $targetFulls).paths)) {
    $targetByPath[[IO.Path]::GetFullPath($row.path)] = $row
}
for ($i = 0; $i -lt $plan.Count; $i++) {
    $step = $plan[$i]
    $row = $targetByPath[$targetFulls[$i]]
    if (-not $row -or -not $row.exists -or $row.kind -ne 'file' -or $row.sizeBytes -ne $sizes[$step.Source]) {
        throw "Staging failed for $($step.Source) ($($step.Capability)): the copy under '$($step.Target)' is missing or has another size."
    }
}
foreach ($root in @([string]$map.serverViewerRoot, [string]$map.serverSupportRoot)) {
    $dir = Join-Path $Destination $root
    if (-not (Test-FileDoPath -Path $dir)) { continue }
    $wanted = @($plan | Where-Object { $_.Target -like "$root\*" }).Count
    $found = @(Get-FileDoFiles -Path $dir).Count
    if ($found -ne $wanted) { throw "The Server stage folder '$root\' holds $found files but the payload manifest plans $wanted." }
}

$viewerMb = [Math]::Round((@($plan | Where-Object { $_.Target -like "$($map.serverViewerRoot)\*" } | ForEach-Object { $sizes[$_.Source] } | Measure-Object -Sum).Sum) / 1MB, 1)
$supportMb = [Math]::Round((@($plan | Where-Object { $_.Target -like "$($map.serverSupportRoot)\*" } | ForEach-Object { $sizes[$_.Source] } | Measure-Object -Sum).Sum) / 1MB, 1)
Write-Host "Staged the optional viewer -> $($map.serverViewerRoot)\ ($viewerMb MB) and its offline support -> $($map.serverSupportRoot)\ ($supportMb MB; OCR models '$($manifest.ocrModels)')"
