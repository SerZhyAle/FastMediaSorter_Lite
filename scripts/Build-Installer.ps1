<#
.SYNOPSIS
    Builds a standalone offline installer (setup.exe) you can copy to any Windows
    machine and run - no GitHub release, no tag, no internet needed at install time.

.DESCRIPTION
    A convenient LOCAL flow ("сборка", not "релиз" - never pushes a v* tag) that
    produces ONLY the copy-anywhere Inno Setup installer in dist\:

        dist\FastMediaSorter-<version>-windows-x64-setup.exe (+ .sha256)

    It reuses the frozen installer definition (publishing\installer\FastMediaSorter.iss)
    and the OCR offline-payload helper - nothing under publishing\ (installer\ / winget\ /
    msix\ / store\) is modified, and every technical identifier (AppId, exe name, ProgIDs)
    stays as published, so this installer coexists with the winget/Store channels.

    The installer is per-user by default (PrivilegesRequired=lowest) - it installs
    without admin rights, so a plain copy-and-double-click works on any machine.

    Difference from scripts\Build-OfflineRelease.ps1: that one builds BOTH the
    portable ZIP and the installer and always bundles the heavy tessdata_best
    models (~hundreds of MB). This script builds JUST the installer and, by
    default, bundles only the lighter fast OCR models - a smaller, quicker package
    to carry around. Use -IncludeBest for a fully-offline-including-best build.

.PARAMETER Version
    Version stamp (default: current yy.M.d.HHmm). Feeds both the build and the
    installer file name; independent of the build-time auto-stamp.

.PARAMETER IncludeBest
    Also bundle the tessdata_best OCR models (larger installer, best-quality OCR
    fully offline). Off by default; best models otherwise download on demand.

.PARAMETER SkipOcr
    Smallest/fastest installer: bundle no tessdata at all. OCR models download on
    demand the first time OCR is used (needs internet then).

.PARAMETER SkipBuild
    Reuse the existing bin\Release output instead of rebuilding (faster when you
    are only re-packaging). Fails if bin\Release has no exe yet.

.PARAMETER MaxCompress
    Use the published-release compression (lzma2/ultra, solid) - smallest file
    but several minutes slower. Off by default: a local installer uses the much
    faster lzma2/fast so repeat builds finish quickly (only the file size grows;
    every install-identity anchor is unchanged).

.PARAMETER NoClean
    Skip the pre-build housekeeping (scripts\Clean-Build.ps1). By default the build
    first prunes superseded temp\build\stage\ trees, old dist\ artifacts and temp files so
    they do not pile up; this keeps them.

.PARAMETER IncludeExchange
    THE SHIPPING GATE of the exchange server (specification 133 section 8, ticket 141): off by
    default. Off, the staged tree has no exchange\ folder and ISCC is called with /DNoExchange,
    so the unchecked `exchange` component and everything that belongs to it compile out of the
    setup. On, the build asserts bin\Release\exchange\fms-exchange-server.exe + .sha256 exist
    (with -SkipBuild they must already be there - build.ps1 deploys them; without it the module
    is built there first), stages the exchange\ tree (scripts\Stage-ExchangePayload.ps1) and
    compiles the component in. Flip it only once rung 2 has frozen the wire.

.PARAMETER Open
    Reveal the finished installer in Explorer when done.

.EXAMPLE
    .\scripts\Build-Installer.ps1
    Build + package a fast-OCR offline installer into dist\.

.EXAMPLE
    .\scripts\Build-Installer.ps1 -IncludeBest
    Fully offline installer including the best-quality OCR models.

.EXAMPLE
    .\scripts\Build-Installer.ps1 -SkipBuild -SkipOcr -Open
    Re-package the current build into the smallest installer and open dist\.
#>
param(
    [string]$Version = (Get-Date -Format "yy.M.d.HHmm"),
    [switch]$IncludeBest,
    [switch]$SkipOcr,
    [switch]$SkipBuild,
    [switch]$MaxCompress,
    [switch]$NoClean,
    [switch]$IncludeExchange,
    [switch]$Open
)

$ErrorActionPreference = "Stop"

if ($SkipOcr -and $IncludeBest) {
    throw "-SkipOcr and -IncludeBest cannot be combined. Choose either no bundled OCR models or the fast and best models."
}
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\InstallerPayloadSelection.ps1')

$solutionDir  = Split-Path $PSScriptRoot -Parent
$solutionFile = Join-Path $solutionDir "FastMediaSorter.sln"
$releaseDir   = Join-Path $solutionDir "bin\Release"
$payloadDir   = Join-Path $solutionDir "payload\companion"
$stageDir     = Join-Path $solutionDir ("temp\build\stage\FastMediaSorter-" + $Version + "-windows-x64")
$distDir      = Join-Path $solutionDir "dist"
$issFile      = Join-Path $solutionDir "publishing\installer\FastMediaSorter.iss"
# The viewer ships as two exes (CLAUDE.md "Project identity"): msbuild yields the
# net48 x86 sibling, the frozen-name x64 mainline comes from a dotnet publish.
$exeName      = "FastMediaSorter_LITE.exe"
$legacyExeName = "FastMediaSorter_x86.exe"

function Resolve-MsBuild {
    $fromVsWhere = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" `
        -latest -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe 2>$null |
        Select-Object -First 1
    if ($fromVsWhere -and (Test-FileDoPath -Path $fromVsWhere)) { return $fromVsWhere }

    foreach ($fallback in @(
        "C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe",
        "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe")) {
        if (Test-FileDoPath -Path $fallback) { return $fallback }
    }
    throw "MSBuild not found. Install Visual Studio or add MSBuild to PATH."
}

function Resolve-Iscc {
    $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    foreach ($candidate in @(
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles}\Inno Setup 6\ISCC.exe")) {
        if (Test-FileDoPath -Path $candidate) { return $candidate }
    }
    return ""
}

function Get-RelativePath {
    param([string]$BasePath, [string]$TargetPath)
    $baseResolved = (Resolve-FileDoPath -Path $BasePath).TrimEnd('\') + '\'
    $targetResolved = (Resolve-FileDoPath -Path $TargetPath)
    $baseUri = New-Object System.Uri($baseResolved)
    $targetUri = New-Object System.Uri($targetResolved)
    return [System.Uri]::UnescapeDataString($baseUri.MakeRelativeUri($targetUri).ToString().Replace('/', '\'))
}

# Inno Setup is a hard requirement to emit setup.exe - fail early with a fix hint
# instead of building for minutes and only then discovering it is missing.
$iscc = Resolve-Iscc
if (-not $iscc) {
    Write-Error @"
Inno Setup 6 (ISCC.exe) was not found - it is required to build the installer.
Install it, then re-run:
    winget install JRSoftware.InnoSetup
(or download from https://jrsoftware.org/isdl.php)
"@
    exit 1
}

$msbuild = Resolve-MsBuild
Write-Host "MSBuild:     $msbuild"
Write-Host "Inno Setup:  $iscc"
Write-Host "Version:     $Version"

# --- housekeeping: drop superseded builds + temp files before we start ------
# Keeps this run's version so an in-place re-run is not self-sabotaging; leaves
# bin\Release / obj alone so -SkipBuild still finds the compiled output.
if (-not $NoClean) {
    & (Join-Path $PSScriptRoot "Clean-Build.ps1") -Stage -Dist -Temp -KeepVersion $Version
}

# --- build ------------------------------------------------------------------
if ($SkipBuild) {
    Write-Host "Skipping build - reusing existing bin\Release."
} else {
    $nuget = & (Join-Path $PSScriptRoot "Get-PinnedNuGet.ps1")
    Write-Host "NuGet:       $nuget"
    & $nuget restore $solutionFile -NonInteractive
    if ($LASTEXITCODE -ne 0) { throw "NuGet restore failed with exit code $LASTEXITCODE." }

    & $msbuild $solutionFile /p:Configuration=Release /p:Platform="Any CPU" /p:ReleaseVersion=$Version /t:Rebuild /v:minimal /nologo
    if ($LASTEXITCODE -ne 0) { throw "MSBuild failed with exit code $LASTEXITCODE." }
}

if (-not (Test-FileDoPath -Path (Join-Path $releaseDir $legacyExeName))) {
    throw "Release executable not found in $releaseDir. Run without -SkipBuild first."
}

# --- the exchange server (specification 133, ticket 141) ---------------------
# Behind the shipping gate: nothing below happens, and the installer compiles WITHOUT the
# component (/DNoExchange), unless -IncludeExchange was given. When it was, a package that
# claims the component but lacks the binary is worse than a failed build, so the exe and its
# sidecar must exist before anything is staged.
$exchangeBin = Join-Path $releaseDir "exchange"
if ($IncludeExchange) {
    if (-not $SkipBuild) {
        # msbuild does not build the Go module; build it straight into the tree the stage reads.
        Write-Host "Building the exchange server (Go, windows/amd64).."
        & (Join-Path $solutionDir "exchange-server\build.ps1") -Version $Version -OutDir $exchangeBin
        if ($LASTEXITCODE -ne 0) { throw "exchange-server\build.ps1 exited with code $LASTEXITCODE (2 = no 64-bit Go). -IncludeExchange cannot ship without the binary." }
    }
    foreach ($f in @("fms-exchange-server.exe", "fms-exchange-server.exe.sha256")) {
        if (-not (Test-FileDoPath -Path (Join-Path $exchangeBin $f))) {
            throw "-IncludeExchange: $exchangeBin\$f is missing. Run .\build.ps1 (it builds and deploys the exchange server) or drop -SkipBuild."
        }
    }
} else {
    Write-Host "Exchange server: not included (shipping gate shut - pass -IncludeExchange once rung 2 has frozen the wire)."
}

# --- stage (bin\Release minus pdb/xml/log) ----------------------------------
Remove-FileDoItem -Path $stageDir -Permanent -IgnoreErrors
# The record of an earlier run of this version must not outlive the stage it described.
Remove-FileDoItem -Path (Get-InstallerPayloadManifestPath -Stage $stageDir) -Permanent -IgnoreErrors
[void](New-FileDoDirectory -Path @($stageDir, $distDir))

# Exclude local runtime logs, including the Share Manager's rotated companion.log.old.
# Keep local executable backups on disk, outside the distributed payload.
$stageCreatedDirs = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
Get-FileDoFiles -Path $releaseDir -ExcludeHidden |
    Where-Object { [IO.Path]::GetExtension($_.name) -notin '.pdb', '.xml', '.log' -and $_.name -notlike '*.log.old' -and $_.name -notlike '*.previous-*.exe' } |
    ForEach-Object {
        $relative = Get-RelativePath -BasePath $releaseDir -TargetPath $_.fullPath
        # The exchange server (specification 133) is never taken from this wildcard copy: a
        # development copy that build.ps1 deployed into bin\Release must not ride into a setup.exe
        # by luck. With the gate open the tree is staged below by scripts\Stage-ExchangePayload.ps1
        # (exactly five files, checked); with it shut there is no exchange\ in the stage at all.
        if (-not (Test-InstallerStageFile -RelativePath $relative -SkipOcr:$SkipOcr)) { return }
        $destination = Join-Path $stageDir $relative
        $destParent = Split-Path $destination -Parent
        if ($stageCreatedDirs.Add($destParent)) { [void](New-FileDoDirectory -Path $destParent) }
        Copy-FileDoItem -Source $_.fullPath -Destination $destination -Replace -Permanent
    }

foreach ($extra in @("README.md", "LICENSE", "THIRD-PARTY-NOTICES.txt")) {
    $source = Join-Path $solutionDir $extra
    if (Test-FileDoPath -Path $source) { Copy-FileDoItem -Source $source -Destination $stageDir -Replace -Permanent }
}

if ($IncludeExchange) {
    & (Join-Path $PSScriptRoot "Stage-ExchangePayload.ps1") -Source $exchangeBin -Destination $stageDir
}

# The Android-share worker must ship in companion\ next to the exe or the Share
# Manager finds nothing at runtime. MSBuild does not stage it - mirror the
# vendored payload in explicitly (same rule as build.ps1's Deploy-Companion).
if (Test-FileDoPath -Path (Join-Path $payloadDir 'fms-share-worker.exe') -PathType Leaf) {
    $companionDest = Join-Path $stageDir "companion"
    [void](New-FileDoDirectory -Path $companionDest)
    Copy-FileDoItem -Source $payloadDir -Destination $companionDest -Replace -Permanent
    & (Join-Path $PSScriptRoot "Stage-FileDoPayload.ps1") -Destination $stageDir
    Write-Host "Bundled companion worker -> companion\"
} else {
    throw "SFTP worker not found at '$payloadDir\fms-share-worker.exe'. Restore the required payload before packaging."
}

# The .NET 10 x64 mainline viewer - the exe that carries the frozen name and
# replaces the installed one. msbuild above only built its net48 x86 sibling.
# The support trees it needs (libvlc\win-x64, x64\ tesseract natives, flags\) already
# came from the staged bin\Release tree - but the whole publish output is staged, not
# the exe alone: IncludeNativeLibrariesForSelfExtract is false, so the loose
# Magick.Native-Q8-x64.dll beside it is what decodes AVIF/HEIC/HEIF.
$modernProj = Join-Path $solutionDir "src\Modern\FastMediaSorter.Modern.vbproj"
if (Test-FileDoPath -Path $modernProj) {
    $modernPub = Join-Path $stageDir "modern-publish-tmp"
    Write-Host "Publishing the .NET 10 x64 viewer (self-contained single-file).."
    & dotnet publish $modernProj -c Release -r win-x64 -p:ReleaseVersion=$Version -o $modernPub -v minimal --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish (modern viewer) failed with exit code $LASTEXITCODE." }
    $modernExe = Join-Path $modernPub $exeName
    if (-not (Test-FileDoPath -Path $modernExe)) { throw "Modern viewer exe not found at $modernExe after publish." }
    Get-FileDoFiles -Path $modernPub -Depth 1 -ExcludeHidden |
        Where-Object { [IO.Path]::GetExtension($_.name) -notin ".pdb", ".xml" } |
        ForEach-Object { Copy-FileDoItem -Source $_.fullPath -Destination (Join-Path $stageDir $_.name) -Replace -Permanent }
    # Specification 275 section 9.2: the WebView2 loader sits in its own subfolder, not beside the exe.
    $loader = Join-Path $modernPub "webview2\win-x64\WebView2Loader.dll"
    if (-not (Test-FileDoPath -Path $loader)) { throw "The modern publish output has no webview2\win-x64\WebView2Loader.dll." }
    [void](New-FileDoDirectory -Path (Join-Path $stageDir "webview2\win-x64"))
    Copy-FileDoItem -Source $loader -Destination (Join-Path $stageDir "webview2\win-x64") -Replace -Permanent
    # FMSWIN-1266: keep LGPL LibVLCSharp bindings as separate loose files under lib\net10\.
    [void](New-FileDoDirectory -Path (Join-Path $stageDir "lib\net10"))
    foreach ($binding in @("LibVLCSharp.dll", "LibVLCSharp.WinForms.dll")) {
        $bindingSrc = Join-Path $modernPub "lib\net10\$binding"
        if (-not (Test-FileDoPath -Path $bindingSrc)) { throw "The modern publish output has no lib\net10\$binding." }
        Copy-FileDoItem -Source $bindingSrc -Destination (Join-Path $stageDir "lib\net10\$binding") -Replace -Permanent
    }
    Remove-FileDoItem -Path $modernPub -Permanent -IgnoreErrors
    Write-Host "Bundled the x64 mainline viewer -> $exeName"
} else {
    throw "Modern viewer project not found ($modernProj) - the package would ship without its mainline exe."
}

# The Companion app itself (Share Manager, net10) - published self-contained next
# to the viewer exe, so the installer's `share` component can ship it.
$companionProj = Join-Path $solutionDir "src\FastMediaSorterCompanion\FastMediaSorterCompanion.vbproj"
if (Test-FileDoPath -Path $companionProj) {
    $companionPub = Join-Path $stageDir "companion-publish-tmp"
    Write-Host "Publishing Companion (Share Manager, net10 self-contained).."
    & dotnet publish $companionProj -c Release -r win-x64 -p:ReleaseVersion=$Version -o $companionPub -v minimal --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish (Companion) failed with exit code $LASTEXITCODE." }
    $companionExe = Join-Path $companionPub "FastMediaSorterCompanion.exe"
    if (-not (Test-FileDoPath -Path $companionExe)) { throw "Companion exe not found at $companionExe after publish." }
    Copy-FileDoItem -Source $companionExe -Destination $stageDir -Replace -Permanent
    Remove-FileDoItem -Path $companionPub -Permanent -IgnoreErrors
    Write-Host "Bundled Companion exe -> FastMediaSorterCompanion.exe"
} else {
    throw "Companion project not found ($companionProj). Restore the required project before packaging."
}

# --- OCR offline payload ----------------------------------------------------
if ($SkipOcr) {
    Write-Host "Skipping OCR payload (-SkipOcr) - models download on demand."
    # The initial copy excluded models and downloadable x86 runtimes, while retaining
    # x86\libwebpdecoder.dll for the fallback viewer.
} else {
    $ocrArgs = @{ StageDir = $stageDir }
    if ($IncludeBest) { $ocrArgs.IncludeBest = $true }
    & (Join-Path $PSScriptRoot "Prepare-OcrOfflinePayload.ps1") @ocrArgs
}

& (Join-Path $PSScriptRoot "Remove-ExcludedLibVlcPlugins.ps1") -RootDir $stageDir -Quiet

# Specification 275 section 9.2, judged on the stage the installer is compiled from: one x64
# WebView2 loader in webview2\win-x64, from the pinned SDK, and the notices naming it.
& (Join-Path $PSScriptRoot "Test-HtmlHostArtifacts.ps1") -Path $stageDir
if ($LASTEXITCODE -ne 0) { throw "The installer stage does not hold the WebView2 host of specification 275 (exit $LASTEXITCODE)." }
& (Join-Path $PSScriptRoot "Test-LibVlcComplianceArtifacts.ps1") -Path $stageDir
if ($LASTEXITCODE -ne 0) { throw "The installer stage does not hold the LibVLC compliance rules of FMSWIN-1266 (exit $LASTEXITCODE)." }

# --- judge and record the stage (L0307) ---------------------------------------
# One User stage feeds BOTH setups. It is judged against the options this run was given - the
# viewer, the Share Manager, the worker and FileDO at this version, the offline support payloads
# (VLC codecs, PDFium, the OCR models the options select) and the exchange gate - and recorded in a
# payload manifest beside it. scripts\Build-ServerInstaller.ps1 packages the Server setup from that
# record, so the pair cannot silently differ. An incomplete stage stops here, before ISCC.
$ocrMode = if ($SkipOcr) { 'none' } elseif ($IncludeBest) { 'best' } else { 'fast' }
$payloadManifest = New-InstallerPayloadManifest -Stage $stageDir -Version $Version -OcrModels $ocrMode -Exchange ([bool]$IncludeExchange)

# --- compile installer ------------------------------------------------------
$stageAbs = (Resolve-FileDoPath -Path $stageDir)
$distAbs  = (Resolve-FileDoPath -Path $distDir)
$isccArgs = @("/DVersion=$Version", "/DSourceDir=$stageAbs", "/O$distAbs")
# The shipping gate, proven on the stage rather than assumed: the component is compiled in
# exactly when the stage carries the tree, and a stage with an exchange\ that the gate did not
# ask for (or none when it did) stops the build. The manifest above already refused both; the
# defines (/DNoExchange, /DNoOcrModels, /DOcrBest) are derived from the same record the Server
# setup is packaged from.
$isccArgs += Get-InstallerIsccDefines -Manifest $payloadManifest
if (-not $MaxCompress) {
    $isccArgs += "/DFastCompression"
    Write-Host "Compression: lzma2/fast (local build - pass -MaxCompress for the smaller ultra build)"
} else {
    Write-Host "Compression: lzma2/ultra (max ratio)"
}
& $iscc @isccArgs $issFile
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed with exit code $LASTEXITCODE." }

$setupName = "FastMediaSorter-$Version-windows-x64-setup.exe"
$setupPath = Join-Path $distDir $setupName
if (-not (Test-FileDoPath -Path $setupPath)) { throw "Installer was not produced at $setupPath." }

$setupHash = Get-FileDoSha256 -Path $setupPath -Upper
[void](Write-FileDoText -Path ($setupPath + ".sha256") -Text ("$setupHash  $setupName" + [Environment]::NewLine) -Encoding 'ascii' -Replace)

$sizeMb = [Math]::Round((Get-FileDoInfo -Path $setupPath).sizeBytes / 1MB, 1)
Write-Host ""
Write-Host "Installer ready - copy this file to any Windows machine and run it:" -ForegroundColor Green
Write-Host "  $setupPath  ($sizeMb MB)"
Write-Host "  SHA256: $setupHash"

# Interactive Explorer GUI launch; keep native.
if ($Open) { Start-Process explorer.exe "/select,`"$setupPath`"" }

. (Join-Path $PSScriptRoot 'lib\ReleaseLedgerHook.ps1')
Invoke-ReleaseLedgerBuild -RepoRoot $solutionDir -Package 'user' -Flavor 'setup' -Kind 'test' -Version $Version -Artifact $setupPath
