<#
.SYNOPSIS
    Builds and verifies the offline portable soak-test ZIP package for Fast Media Sorter & Sharing for Windows.
.DESCRIPTION
    Takes an explicitly selected existing portable application build (directory or portable ZIP),
    validates required x64 viewer binaries, native dependencies, and soak scripts, excludes logs,
    symbols, x86 fallback files, and credential-shaped files, records the actual application version
    in package-manifest.json, writes the ZIP atomically with a .sha256 sidecar, and verifies the archive.
    Compatible with Windows PowerShell 5.1 and PowerShell 7.
#>
[CmdletBinding()]
param(
    [string]$AppSource = '',

    [string]$OutZip = '',

    [string]$OutDir = '',

    [switch]$SkipVersionProbe,

    [switch]$KeepStage
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path $PSScriptRoot -Parent) 'lib\FileDoCli.ps1')

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Write-Verdict {
    param(
        [string]$Status,
        [string]$Detail,
        [int]$ExitCode
    )
    Write-Host ("Build-PortableSoakPackage: {0} ({1})" -f $Status, $Detail)
    exit $ExitCode
}

function Test-ExcludedFileName {
    param([string]$FileName)
    $lower = $FileName.ToLowerInvariant()
    if ($lower -match '\.(pdb|xml|log|key|pfx|p12|pem|env|cred|token)$') { return $true }
    if ($lower -match '\.log\.') { return $true }
    if ($lower -match '(^|[^a-z0-9])(secret|secrets|credential|credentials|password|apikey|token)([^a-z0-9]|$)') { return $true }
    if ($lower -in @('thumbs.db', '.ds_store', 'settings.json', 'user-settings.json', 'desktop.ini')) { return $true }
    if ($lower -like 'fastmediasorter_x86.*') { return $true }
    if ($lower -like 'fastmediasortercompanion.*') { return $true }
    if ($lower -like 'libvlcsharp*') { return $true }
    if ($lower -like 'system.*.dll') { return $true }
    if ($lower -in @('qrcoder.dll', 'tesseract.dll')) { return $true }
    return $false
}

$excludedTreeDirs = @('win-x86', 'x86', 'logs', 'temp', '.git')

function Copy-FilteredTree {
    param(
        [string]$SourceDir,
        [string]$DestDir
    )
    if (-not (Test-FileDoPath -Path $SourceDir -PathType Container)) { return }
    # A subtree with nothing to leave out goes in one call: every FileDO call is a process start (FMSWIN-1194).
    $unwanted = @(Get-FileDoDirectories -Path $SourceDir -Depth 0 | Where-Object { $_.name.ToLowerInvariant() -in $excludedTreeDirs }).Count
    if ($unwanted -eq 0) { $unwanted = @(Get-FileDoFiles -Path $SourceDir | Where-Object { Test-ExcludedFileName -FileName $_.name }).Count }
    if ($unwanted -eq 0) {
        Copy-FileDoItem -Source $SourceDir -Destination $DestDir -Replace -Permanent
        return
    }
    if (-not (Test-FileDoPath -Path $DestDir -PathType Container)) {
        New-FileDoDirectory -Path $DestDir | Out-Null
    }
    foreach ($dirItem in @(Get-FileDoDirectories -Path $SourceDir -Depth 1)) {
        $subLower = $dirItem.name.ToLowerInvariant()
        if ($subLower -in $excludedTreeDirs) { continue }
        Copy-FilteredTree -SourceDir $dirItem.fullPath -DestDir (Join-Path $DestDir $dirItem.name)
    }
    foreach ($fileItem in @(Get-FileDoFiles -Path $SourceDir -Depth 1)) {
        if (Test-ExcludedFileName -FileName $fileItem.name) { continue }
        Copy-FileDoItem -Source $fileItem.fullPath -Destination (Join-Path $DestDir $fileItem.name) -Replace -Permanent
    }
}

function Get-FileSha256Hex {
    param([string]$Path)
    return (Get-FileDoSha256 -Path $Path)
}

function Write-Utf8NoBom {
    param(
        [string]$Path,
        [string]$Content
    )
    [void](Write-FileDoText -Path $Path -Text $Content -Encoding 'utf-8' -Replace)
}

if ([string]::IsNullOrWhiteSpace($AppSource)) {
    Write-Verdict -Status 'COULD NOT VERIFY' -Detail 'missing required -AppSource (directory or portable ZIP)' -ExitCode 2
}
if (-not (Test-FileDoPath -Path $AppSource)) {
    Write-Verdict -Status 'COULD NOT VERIFY' -Detail ("-AppSource not found: {0}" -f $AppSource) -ExitCode 2
}

$soakRoot = $PSScriptRoot
$repoRoot = Split-Path -Parent (Split-Path -Parent $soakRoot)

$requiredSoakFiles = @(
    'Invoke-PortableSoak.ps1',
    'New-SoakReport.ps1',
    'README.md',
    'lib\SoakCore.ps1',
    'lib\SoakCorpus.ps1',
    'lib\SoakReport.ps1',
    'package\Run-Soak.ps1',
    'package\Run-Soak.cmd',
    'package\Compare-SoakRuns.ps1',
    'package\START_HERE.md'
)
$missingSoak = New-Object System.Collections.Generic.List[string]
$soakCheck = Test-FileDoPaths -Path @($requiredSoakFiles | ForEach-Object { Join-Path $soakRoot $_ })
for ($i = 0; $i -lt $requiredSoakFiles.Count; $i++) {
    $row = $soakCheck.paths[$i]
    if (-not $row -or -not $row.exists -or $row.kind -ne 'file') {
        $missingSoak.Add($requiredSoakFiles[$i])
    }
}
if ($missingSoak.Count -gt 0) {
    Write-Verdict -Status 'COULD NOT VERIFY' -Detail ("missing soak scripts: {0}" -f ($missingSoak -join ', ')) -ExitCode 2
}

$workBase = Join-Path ([System.IO.Path]::GetTempPath()) ("fms-soak-pkg-{0}" -f ([Guid]::NewGuid().ToString('N').Substring(0, 12)))
$extractDir = Join-Path $workBase 'src'
$stageDir = Join-Path $workBase 'stage'
New-FileDoDirectory -Path $stageDir | Out-Null

try {
    $resolvedAppSource = Resolve-FileDoPath -Path $AppSource
    $sourceKind = 'directory'
    $appRoot = $resolvedAppSource

    if (Test-FileDoPath -Path $resolvedAppSource -PathType Leaf) {
        if (-not $resolvedAppSource.EndsWith('.zip', [System.StringComparison]::OrdinalIgnoreCase)) {
            Write-Verdict -Status 'COULD NOT VERIFY' -Detail ("-AppSource file must be a .zip archive: {0}" -f $AppSource) -ExitCode 2
        }
        $sourceKind = 'zip'
        New-FileDoDirectory -Path $extractDir | Out-Null
        Expand-FileDoArchive -ArchivePath $resolvedAppSource -Destination $extractDir -Replace
        if (Test-FileDoPath -Path (Join-Path $extractDir 'FastMediaSorter_LITE.exe') -PathType Leaf) {
            $appRoot = $extractDir
        } else {
            $nestedExe = Get-FileDoFiles -Path $extractDir -Name 'FastMediaSorter_LITE.exe' | Select-Object -First 1
            if ($null -eq $nestedExe) {
                Write-Verdict -Status 'COULD NOT VERIFY' -Detail 'FastMediaSorter_LITE.exe not found inside -AppSource ZIP' -ExitCode 2
            }
            $appRoot = [IO.Path]::GetDirectoryName($nestedExe.fullPath)
        }
    }

    $requiredAppFiles = @(
        'FastMediaSorter_LITE.exe',
        'Magick.Native-Q8-x64.dll',
        'pdfium.dll',
        'libvlc\win-x64\libvlc.dll',
        'libvlc\win-x64\libvlccore.dll',
        'webview2\win-x64\WebView2Loader.dll'
    )
    $missingApp = New-Object System.Collections.Generic.List[string]
    $appCheck = Test-FileDoPaths -Path @($requiredAppFiles | ForEach-Object { Join-Path $appRoot $_ })
    for ($i = 0; $i -lt $requiredAppFiles.Count; $i++) {
        $row = $appCheck.paths[$i]
        if (-not $row -or -not $row.exists -or $row.kind -ne 'file') {
            $missingApp.Add($requiredAppFiles[$i])
        }
    }
    if ($missingApp.Count -gt 0) {
        Write-Verdict -Status 'COULD NOT VERIFY' -Detail ("missing required application files: {0}" -f ($missingApp -join ', ')) -ExitCode 2
    }

    $viewerExe = Join-Path $appRoot 'FastMediaSorter_LITE.exe'
    $fvi = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($viewerExe)
    $productVersion = if ($null -ne $fvi -and -not [string]::IsNullOrWhiteSpace($fvi.ProductVersion)) { $fvi.ProductVersion.Trim() } else { '' }
    $fileVersion = if ($null -ne $fvi -and -not [string]::IsNullOrWhiteSpace($fvi.FileVersion)) { $fvi.FileVersion.Trim() } else { '' }
    $exeSha256 = Get-FileSha256Hex -Path $viewerExe

    $cliVersion = ''
    if (-not $SkipVersionProbe) {
        try {
            $rawVer = & $viewerExe version --json 2>$null
            if ($LASTEXITCODE -eq 0 -and $null -ne $rawVer) {
                $verText = ($rawVer -join "`n").Trim()
                $verObj = $verText | ConvertFrom-Json
                if ($null -ne $verObj -and $null -ne $verObj.data -and -not [string]::IsNullOrWhiteSpace([string]$verObj.data.version)) {
                    $cliVersion = ([string]$verObj.data.version).Trim()
                }
            }
        } catch {
            $cliVersion = ''
        }
    }

    $effectiveVersion = $cliVersion
    if ([string]::IsNullOrWhiteSpace($effectiveVersion)) {
        $effectiveVersion = ($productVersion -split '\+')[0].Trim()
    }
    if ([string]::IsNullOrWhiteSpace($effectiveVersion)) {
        $effectiveVersion = $fileVersion
    }
    if ([string]::IsNullOrWhiteSpace($effectiveVersion)) {
        $effectiveVersion = 'unknown'
    }
    $safeVersion = ($effectiveVersion -replace '[^0-9A-Za-z._-]', '_')

    if ([string]::IsNullOrWhiteSpace($OutZip)) {
        $targetDir = if ([string]::IsNullOrWhiteSpace($OutDir)) { Join-Path $repoRoot 'dist' } else { $OutDir }
        if (-not (Test-FileDoPath -Path $targetDir -PathType Container)) {
            New-FileDoDirectory -Path $targetDir | Out-Null
        }
        $OutZip = Join-Path $targetDir ("FastMediaSorter-Soak-{0}-windows-x64.zip" -f $safeVersion)
    } else {
        $outParent = Split-Path -Parent $OutZip
        if (-not [string]::IsNullOrWhiteSpace($outParent) -and -not (Test-FileDoPath -Path $outParent -PathType Container)) {
            New-FileDoDirectory -Path $outParent | Out-Null
        }
    }

    # Stage app/
    $stageApp = Join-Path $stageDir 'app'
    New-FileDoDirectory -Path $stageApp | Out-Null

    foreach ($rootFile in @(Get-FileDoFiles -Path $appRoot -Depth 1)) {
        if (Test-ExcludedFileName -FileName $rootFile.name) { continue }
        Copy-FileDoItem -Source $rootFile.fullPath -Destination (Join-Path $stageApp $rootFile.name) -Replace -Permanent
    }

    $allowedSubTrees = @(
        'libvlc\win-x64',
        'webview2\win-x64',
        'x64',
        'flags',
        'tessdata'
    )
    $subCheck = Test-FileDoPaths -Path @($allowedSubTrees | ForEach-Object { Join-Path $appRoot $_ })
    for ($i = 0; $i -lt $allowedSubTrees.Count; $i++) {
        $row = $subCheck.paths[$i]
        if ($row -and $row.exists -and $row.kind -eq 'folder') {
            $sub = $allowedSubTrees[$i]
            Copy-FilteredTree -SourceDir (Join-Path $appRoot $sub) -DestDir (Join-Path $stageApp $sub)
        }
    }

    # Stage soak/
    $stageSoak = Join-Path $stageDir 'soak'
    $stageSoakLib = Join-Path $stageSoak 'lib'
    New-FileDoDirectory -Path $stageSoakLib | Out-Null
    foreach ($f in @('Invoke-PortableSoak.ps1', 'New-SoakReport.ps1', 'README.md')) {
        Copy-FileDoItem -Source (Join-Path $soakRoot $f) -Destination (Join-Path $stageSoak $f) -Replace -Permanent
    }
    foreach ($f in @('SoakCore.ps1', 'SoakCorpus.ps1', 'SoakReport.ps1')) {
        Copy-FileDoItem -Source (Join-Path $soakRoot ("lib\{0}" -f $f)) -Destination (Join-Path $stageSoakLib $f) -Replace -Permanent
    }

    # Stage root wrappers and startup guide
    foreach ($f in @('Run-Soak.ps1', 'Run-Soak.cmd', 'Compare-SoakRuns.ps1', 'START_HERE.md')) {
        Copy-FileDoItem -Source (Join-Path $soakRoot ("package\{0}" -f $f)) -Destination (Join-Path $stageDir $f) -Replace -Permanent
    }

    $requiredZipEntries = @(
        'START_HERE.md',
        'Run-Soak.ps1',
        'Run-Soak.cmd',
        'Compare-SoakRuns.ps1',
        'package-manifest.json',
        'app/FastMediaSorter_LITE.exe',
        'app/Magick.Native-Q8-x64.dll',
        'app/pdfium.dll',
        'app/libvlc/win-x64/libvlc.dll',
        'app/libvlc/win-x64/libvlccore.dll',
        'app/webview2/win-x64/WebView2Loader.dll',
        'soak/Invoke-PortableSoak.ps1',
        'soak/New-SoakReport.ps1',
        'soak/README.md',
        'soak/lib/SoakCore.ps1',
        'soak/lib/SoakCorpus.ps1',
        'soak/lib/SoakReport.ps1'
    )

    $stagedFiles = @(Get-FileDoFiles -Path $stageDir)
    $manifestObj = [ordered]@{
        schema     = 'fms-soak-package/v1'
        builtUtc   = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
        sourceKind = $sourceKind
        viewer     = [ordered]@{
            exeName        = 'FastMediaSorter_LITE.exe'
            version        = $effectiveVersion
            cliVersion     = if ([string]::IsNullOrWhiteSpace($cliVersion)) { $null } else { $cliVersion }
            productVersion = if ([string]::IsNullOrWhiteSpace($productVersion)) { $null } else { $productVersion }
            fileVersion    = if ([string]::IsNullOrWhiteSpace($fileVersion)) { $null } else { $fileVersion }
            exeSha256      = $exeSha256
            architecture   = 'x64'
        }
        fileCount       = ($stagedFiles.Count + 1)
        requiredEntries = $requiredZipEntries
        privacyNote     = 'No user profile data, logs, or credentials were bundled. Review soak-report.md and soak-report.json before sharing.'
    }
    $manifestJson = ($manifestObj | ConvertTo-Json -Depth 6)
    Write-Utf8NoBom -Path (Join-Path $stageDir 'package-manifest.json') -Content ($manifestJson + "`n")

    # Atomic ZIP creation: filedo backup refuses non-.zip destinations with exit 10 by design (verified on FileDO 2612242211), so .tmp.zip is permanent.
    $tmpZip = [IO.Path]::ChangeExtension($OutZip, $null).TrimEnd('.') + '.tmp.zip'
    if (Test-FileDoPath -Path $tmpZip -PathType Leaf) {
        Remove-FileDoItem -Path $tmpZip -Permanent
    }
    New-FileDoZip -Source $stageDir -Destination $tmpZip
    Move-FileDoItem -Source $tmpZip -Destination $OutZip -Replace -Permanent

    # Verify archive
    $zipSha256 = Get-FileSha256Hex -Path $OutZip
    $zipName = [System.IO.Path]::GetFileName($OutZip)
    Write-Utf8NoBom -Path ($OutZip + '.sha256') -Content ("{0}  {1}`n" -f $zipSha256, $zipName)

    $archiveEntries = @(Get-FileDoArchiveEntries -Path $OutZip)
    $entrySet = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    $forbiddenHits = New-Object System.Collections.Generic.List[string]
    foreach ($entry in $archiveEntries) {
        $norm = ([string]$entry.path).Replace('\', '/')
        [void]$entrySet.Add($norm)
        $leaf = [string]$entry.name
        if (-not $entry.isDir -and -not [string]::IsNullOrEmpty($leaf) -and (Test-ExcludedFileName -FileName $leaf)) {
            $forbiddenHits.Add($norm)
        }
    }
    if ($forbiddenHits.Count -gt 0) {
        Write-Verdict -Status 'FAIL' -Detail ("archive contains excluded/sensitive files: {0}" -f ($forbiddenHits -join ', ')) -ExitCode 1
    }
    $missingInZip = New-Object System.Collections.Generic.List[string]
    foreach ($req in $requiredZipEntries) {
        if (-not $entrySet.Contains($req)) {
            $missingInZip.Add($req)
        }
    }
    if ($missingInZip.Count -gt 0) {
        Write-Verdict -Status 'FAIL' -Detail ("archive missing required entries: {0}" -f ($missingInZip -join ', ')) -ExitCode 1
    }
    $manifestTmp = Join-Path $workBase 'verify-package-manifest.json'
    try {
        Expand-FileDoArchiveEntry -ArchivePath $OutZip -EntryPath 'package-manifest.json' -Destination $manifestTmp -Replace
        $parsedManifest = Read-FileDoText -Path $manifestTmp -Encoding 'utf-8' | ConvertFrom-Json
        if ($parsedManifest.schema -ne 'fms-soak-package/v1' -or [string]::IsNullOrWhiteSpace([string]$parsedManifest.viewer.version)) {
            Write-Verdict -Status 'FAIL' -Detail 'package-manifest.json failed schema or version verification' -ExitCode 1
        }
    } finally {
        Remove-FileDoItem -Path $manifestTmp -Permanent -IgnoreErrors
    }
    $totalEntries = $archiveEntries.Count

    $sizeMb = [Math]::Round(([int64](Get-FileDoInfo -Path $OutZip).sizeBytes / 1MB), 2)
    Write-Verdict -Status 'PASS' -Detail ("{0}, version={1}, files={2}, size={3} MB, sha256={4}" -f $OutZip, $effectiveVersion, $totalEntries, $sizeMb, $zipSha256) -ExitCode 0
} finally {
    if (-not $KeepStage -and (Test-FileDoPath -Path $workBase)) {
        Remove-FileDoItem -Path $workBase -Permanent -IgnoreErrors
    }
}
