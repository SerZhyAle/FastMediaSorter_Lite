<#
    Builds an MSIX package for Fast Media Sorter & Sharing for Windows (Microsoft Store / sideload).

    What it does:
      1. Builds Release with MSBuild (unless -NoBuild) and publishes the .NET 10 x64 viewer
         (framework-dependent multi-file into app\, plus a native Win32 hostfxr launcher).
      2. Derives a Store-legal 4-part version (revision forced to 0) from FastMediaSorter_LITE.dll's
         YY.M.D.HHmm stamp.
      3. Stages the offline payload (viewer + Share Manager launchers, app\ assemblies, one shared
         private dotnet\ .NET 10 runtime, LibVLC, tessdata, flags, FileDO, minus *.pdb/*.xml,
         x86/net48 files, exchange\, and obsolete single-file root DLLs) and copies the viewer and
         Share Manager logo PNGs and their scale and target-size variants from the PRODUCT-IDENTITY
         manifest.
      4. Fills the AppxManifest.xml placeholders (Identity Name / Publisher / display name / version).
      5. Packs it into msix\dist\FastMediaSorter_LITE-<version>-x64.msix with makeappx.

    For the STORE you submit the UNSIGNED .msix - Microsoft re-signs it during certification, so you
    don't need a paid code-signing certificate. The identity (Name / Publisher / PublisherDisplayName,
    the exact values reserved in Partner Center under Product > Product identity) is read from
    identity.json beside this script; the run stops before it builds when that file is missing or
    incomplete. -IdentityName / -Publisher / -PublisherDisplayName override a single value of it.

    For LOCAL testing add -SelfSign: it creates a self-signed cert whose subject equals -Publisher,
    signs the package, and prints how to trust + install it. (Self-signing requires the manifest
    Publisher to match the cert subject - keep them equal.)

    Examples:
      # Store-ready package (the identity comes from identity.json):
      .\build-msix.ps1 -ReleaseVersion "<the release tag without the v>"

      # Local sideload test (self-signed), reusing an existing Release build:
      .\build-msix.ps1 -SelfSign -NoBuild

    Tessdata: by default only the smaller `tessdata_fast` packs are bundled (offline OCR works out of
    the box; `best` models download on demand to %LOCALAPPDATA%). Add -IncludeBestOcr to also bundle
    the larger `tessdata_best` packs, or -SkipOcrPayload to skip the download entirely (faster local
    iteration; OCR then downloads packs on first use).
#>
[CmdletBinding()]
param(
    # Pins the packaged exe to a release version (YY.M.D.HHmm) instead of letting the
    # project stamp the current minute. At release time the Store package must carry
    # the version of the tag it belongs to - without this, packing an hour after the
    # tag produced a different stamp than the GitHub/winget artifacts of the same
    # release, and the Store listing no longer lined up with the changelog entry.
    [string] $ReleaseVersion       = '',
    # No defaults: the three identity values come from identity.json (Read-StoreIdentity) unless given.
    [string] $IdentityName         = '',
    [string] $Publisher            = '',
    [string] $PublisherDisplayName = '',
    [string] $Configuration        = 'Release',
    [switch] $NoBuild,
    [switch] $SelfSign,
    [switch] $IncludeBestOcr,
    [switch] $SkipOcrPayload,
    # Specification L0308 section 2.1: the Store package's Share Manager carries the Google Drive client pair.
    # Either the client file Google Cloud downloads for a Desktop client (its "installed" section), or the
    # owner's shell variables FMS_DRIVE_CLIENT_ID and FMS_DRIVE_CLIENT_SECRET. The values reach the Companion
    # publish only and are never printed; the packed archive is checked by scripts\Test-DriveClientArtifact.ps1.
    [string] $DriveClientJson      = '',
    # A development package without Google Drive sign-in. Never for a Store upload: such a package says
    # "not configured" to every Store user.
    [switch] $AllowUnconfiguredDrive
)
$ErrorActionPreference = 'Stop'

$MsixDir    = $PSScriptRoot
# msix lives at <repo>\publishing\msix, so the repo root is two levels up.
$RepoRoot   = Split-Path (Split-Path $MsixDir -Parent) -Parent
. (Join-Path $RepoRoot 'scripts\lib\FileDoCli.ps1')
. (Join-Path $RepoRoot 'scripts\lib\SharedRuntimeStaging.ps1')
$Solution   = Join-Path $RepoRoot 'FastMediaSorter.sln'
$ReleaseDir = Join-Path $RepoRoot ("bin\" + $Configuration)
$IdentityManifest = Join-Path $RepoRoot 'assets\identity\identity-manifest.json'
$OcrPayload = Join-Path $RepoRoot 'scripts\Prepare-OcrOfflinePayload.ps1'
$Stage      = Join-Path $MsixDir 'stage'
$Dist       = Join-Path $MsixDir 'dist'
$Manifest   = Join-Path $MsixDir 'AppxManifest.xml'

function Find-SdkTool([string] $name) {
    $kitsBin = 'C:\Program Files (x86)\Windows Kits\10\bin'
    $tool = $null
    if (Test-FileDoPath -Path $kitsBin -PathType Container) {
        $tool = Get-FileDoDirectories -Path $kitsBin -Depth 1 |
            Sort-Object name -Descending |
            ForEach-Object { Join-Path $_.fullPath "x64\$name" } |
            Where-Object { Test-FileDoPath -Path $_ -PathType Leaf } |
            Select-Object -First 1
    }
    if (-not $tool) { throw "$name not found. Install the Windows 10/11 SDK (winget install Microsoft.WindowsSDK)." }
    return $tool
}

function Resolve-MsBuild {
    $fromVsWhere = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" `
        -latest -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe 2>$null |
        Select-Object -First 1
    if ($fromVsWhere -and (Test-FileDoPath -Path $fromVsWhere)) { return $fromVsWhere }
    $fallback = "C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe"
    if (Test-FileDoPath -Path $fallback) { return $fallback }
    throw "MSBuild not found (install Visual Studio 2022 or the Build Tools)."
}

function Get-RelativePath([string] $BasePath, [string] $TargetPath) {
    $baseResolved   = (Resolve-FileDoPath -Path $BasePath).TrimEnd('\') + '\'
    $targetResolved = (Resolve-FileDoPath -Path $TargetPath)
    $baseUri   = New-Object System.Uri($baseResolved)
    $targetUri = New-Object System.Uri($targetResolved)
    return [System.Uri]::UnescapeDataString($baseUri.MakeRelativeUri($targetUri).ToString().Replace('/', '\'))
}

# The product's Store identity is one machine-readable record beside this script. A missing or incomplete
# file stops the run here, before any build step - a package must never be built under a guessed identity.
function Read-StoreIdentity([string] $Path) {
    if (-not (Test-FileDoPath -Path $Path)) { throw "Store identity file not found: $Path" }
    try { $identity = Read-FileDoText -Path $Path | ConvertFrom-Json }
    catch { throw "Store identity file $Path is not valid JSON: $($_.Exception.Message)" }
    foreach ($field in 'IdentityName', 'Publisher', 'PublisherDisplayName') {
        if ([string]::IsNullOrWhiteSpace([string]$identity.$field)) { throw "Store identity file $Path has no $field." }
    }
    return $identity
}

# --- 0a. Identity ----------------------------------------------------------
$StoreIdentity = Read-StoreIdentity (Join-Path $MsixDir 'identity.json')
if (-not $PSBoundParameters.ContainsKey('IdentityName'))         { $IdentityName         = [string]$StoreIdentity.IdentityName }
if (-not $PSBoundParameters.ContainsKey('Publisher'))            { $Publisher            = [string]$StoreIdentity.Publisher }
if (-not $PSBoundParameters.ContainsKey('PublisherDisplayName')) { $PublisherDisplayName = [string]$StoreIdentity.PublisherDisplayName }
if (-not $IdentityName -or -not $Publisher -or -not $PublisherDisplayName) {
    throw 'The Store identity is incomplete: -IdentityName, -Publisher and -PublisherDisplayName must not be empty.'
}

# --- 0. Version ------------------------------------------------------------
if ($ReleaseVersion) {
    if ($ReleaseVersion -notmatch '^\d{2}\.\d{1,2}\.\d{1,2}\.\d{4}$') {
        throw "-ReleaseVersion '$ReleaseVersion' is not of the form YY.M.D.HHmm (the release tag without its 'v')."
    }
} elseif (-not $SelfSign) {
    # A Store package without it gets the CURRENT minute, which matches no GitHub or
    # winget artifact of the release it is meant to belong to.
    Write-Warning 'No -ReleaseVersion: the package is stamped with the current minute. For a Store upload pass -ReleaseVersion <release tag without the v>.'
}

# --- 1. Build --------------------------------------------------------------
if (-not $NoBuild) {
    Write-Host 'Building Release...' -ForegroundColor Cyan
    $msbuild = Resolve-MsBuild
    $nuget   = & (Join-Path $RepoRoot 'scripts\Get-PinnedNuGet.ps1')
    & $nuget restore $Solution -NonInteractive
    if ($LASTEXITCODE -ne 0) { throw "NuGet restore failed (exit $LASTEXITCODE)." }
    $msbuildVersionArgs = @()
    if ($ReleaseVersion) { $msbuildVersionArgs = @("/p:ReleaseVersion=$ReleaseVersion") }
    & $msbuild $Solution /p:Configuration=$Configuration /p:Platform="Any CPU" @msbuildVersionArgs /t:Rebuild /v:minimal /nologo
    if ($LASTEXITCODE -ne 0) { throw "MSBuild failed (exit $LASTEXITCODE)." }
}
# The viewer ships as two exes, but the Store package carries only the x64
# mainline: the manifest declares FastMediaSorter_LITE.exe, the Store gates by
# architecture anyway, and the net48 x86 sibling exists for machines that cannot
# get the package at all. msbuild only builds that sibling, so publish the
# mainline here (framework-dependent multi-file into app\ with a native Win32
# hostfxr launcher sharing dotnet\ with the Share Manager) and package that.
$ModernProj    = Join-Path $RepoRoot 'src\Modern\FastMediaSorter.Modern.vbproj'
$ModernPublish = Join-Path $MsixDir 'modern-publish-tmp'
Write-Host 'Publishing the .NET 10 x64 viewer (framework-dependent shared runtime)...' -ForegroundColor Cyan
if (Test-FileDoPath -Path $ModernPublish) { Remove-FileDoItem -Path $ModernPublish -Permanent }
$versionArgs = @()
if ($ReleaseVersion) { $versionArgs = @("-p:ReleaseVersion=$ReleaseVersion") }
& dotnet publish $ModernProj -c Release -r win-x64 -o $ModernPublish -v minimal --nologo @versionArgs
if ($LASTEXITCODE -ne 0) { throw "dotnet publish (modern viewer) failed (exit $LASTEXITCODE)." }
$modernDll = Join-Path $ModernPublish 'FastMediaSorter_LITE.dll'
if (-not (Test-FileDoPath -Path $modernDll -PathType Leaf)) { throw "FastMediaSorter_LITE.dll not found at $modernDll (modern publish failed?)." }

# --- 2. Store-legal version (revision must be 0) ---------------------------
# Managed assembly is stamped YY.M.D.HHmm. Map to Major.Minor.Build.0 within the 0..65535 per-part limit:
#   Major = YY, Minor = M*100+D, Build = HHmm, Revision = 0  (monotonic over time, unique per minute).
# PE FileVersionInfo metadata not exposed by FileDO; keep native.
$vi = (Get-Item -LiteralPath $modernDll).VersionInfo
$yy = [int]$vi.FileMajorPart; $m = [int]$vi.FileMinorPart; $d = [int]$vi.FileBuildPart; $hhmm = [int]$vi.FilePrivatePart
if (($yy + $m + $d + $hhmm) -eq 0 -or ($vi.FileVersion -and $vi.FileVersion.Split('.').Count -lt 4)) {
    throw "Unexpected FastMediaSorter_LITE.dll version '$($vi.FileVersion)' (want YY.M.D.HHmm)."
}
$fileVer = "$yy.$m.$d.$hhmm"
$MsixVersion = "$yy.$($m*100+$d).$hhmm.0"
# The stamp the package must read back as: the release tag's when one was pinned, else the DLL's own, with
# HHmm padded to the four digits the checks expect (the resource keeps 0108 as 108).
$PackageStamp = if ($ReleaseVersion) { $ReleaseVersion } else { '{0}.{1}.{2}.{3:0000}' -f $yy, $m, $d, $hhmm }
$Exe = Join-Path $ModernPublish 'FastMediaSorter_LITE.exe'
Build-SharedHostLauncher -RepoRoot $RepoRoot -App Viewer -Version $PackageStamp -OutputExe $Exe
Write-Host "Viewer version $fileVer  ->  MSIX version $MsixVersion" -ForegroundColor Green

# --- 3. Stage the offline payload ------------------------------------------
if (Test-FileDoPath -Path $Stage) { Remove-FileDoItem -Path $Stage -Permanent }
[void](New-FileDoDirectory -Path (Join-Path $Stage 'Assets'))

Write-Host 'Staging release payload (excluding *.pdb / *.xml)...'
# This package is x64-only and carries no x86 viewer, so nothing that exists only for
# FastMediaSorter_x86.exe has a consumer in it: the exe and its .exe.config, the
# net48 managed assemblies msbuild copies loose beside it (the x64 mainline carries
# its own inside its single-file bundle), and the 32-bit native trees. The ZIP and the
# Inno installer DO ship the x86 exe, so they keep these - only this package drops them.
$net48OnlyFiles = @(
    'FastMediaSorter_x86.exe', 'FastMediaSorter_x86.exe.config',
    'LibVLCSharp.dll', 'LibVLCSharp.WinForms.dll',
    'Tesseract.dll', 'QRCoder.dll', 'System.Buffers.dll', 'System.Memory.dll',
    'System.Numerics.Vectors.dll', 'System.Runtime.CompilerServices.Unsafe.dll'
)
$obsoleteSingleFileRootDlls = @(
    'D3DCompiler_47_cor3.dll', 'PenImc_cor3.dll', 'PresentationNative_cor3.dll',
    'vcruntime140_cor3.dll', 'wpfgfx_cor3.dll'
)
$freshSharedRootFiles = @('FastMediaSorter_LITE.exe', 'FastMediaSorterCompanion.exe')
$x86OnlyTrees = @('x86\', 'libvlc\win-x86\', 'runtimes\win-x86\', 'lib\net48\')
# The exchange server (specification 133) is not part of the Store package in v1: the Store channel
# is the viewer edition's and stays lean. A local build deploys its tree into bin\Release for
# development, so it is excluded here by name rather than by luck.
# The FileDO tool tree (filedo\, a capability of sharing; FMSWIN-0975) ships in every package:
# build.ps1 stages it into bin\Release and the loop below copies it into the stage with the rest.
$notInThisPackageTrees = @('exchange\')
# <name>.previous-<stamp>.exe is build.ps1's local rollback copy of an exe it replaced - an old
# program, never part of a package (the same filter as Build-Installer.ps1).
$stageCreatedDirs = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
Get-FileDoFiles -Path $ReleaseDir -ExcludeHidden |
    Where-Object { [IO.Path]::GetExtension($_.name) -notin '.pdb', '.xml', '.log' -and $_.name -notlike '*.log.old' -and $_.name -notlike '*.previous-*.exe' } |
    ForEach-Object {
        $rel  = Get-RelativePath $ReleaseDir $_.fullPath
        if ($net48OnlyFiles -contains $rel) { return }
        if ($obsoleteSingleFileRootDlls -contains $rel) { return }
        if ($freshSharedRootFiles -contains $rel) { return }
        if ($rel.StartsWith('app\', [StringComparison]::OrdinalIgnoreCase) -or $rel.StartsWith('dotnet\', [StringComparison]::OrdinalIgnoreCase)) { return }
        foreach ($tree in $x86OnlyTrees) { if ($rel.StartsWith($tree, [StringComparison]::OrdinalIgnoreCase)) { return } }
        foreach ($tree in $notInThisPackageTrees) { if ($rel.StartsWith($tree, [StringComparison]::OrdinalIgnoreCase)) { return } }
        $dest = Join-Path $Stage $rel
        $destParent = Split-Path $dest -Parent
        if ($stageCreatedDirs.Add($destParent)) { [void](New-FileDoDirectory -Path $destParent) }
        Copy-FileDoItem -Source $_.fullPath -Destination $dest -Replace -Permanent
    }

# The mainline viewer (published above, not an msbuild output) - managed assemblies in app\,
# native libraries in root (Magick.Native-Q8-x64.dll, pdfium.dll), WebView2 loader in
# webview2\win-x64\, LGPL LibVLCSharp bindings in lib\net10\, and the native Win32 hostfxr
# launcher exe in root.
Copy-SharedManagedPublish -PublishDir $ModernPublish -TargetDir $Stage -App Viewer
Copy-FileDoItem -Source $Exe -Destination (Join-Path $Stage 'FastMediaSorter_LITE.exe') -Replace -Permanent
Remove-FileDoItem -Path $ModernPublish -Permanent -IgnoreErrors
foreach ($extra in 'README.md', 'LICENSE', 'THIRD-PARTY-NOTICES.txt') {
    $src = Join-Path $RepoRoot $extra
    if (Test-FileDoPath -Path $src) { Copy-FileDoItem -Source $src -Destination $Stage -Replace -Permanent }
}

# Android Folder Share payload: the Companion app (Share Manager, net10) published
# framework-dependent into app\ plus its native Win32 hostfxr launcher sharing dotnet\
# with the viewer exe, and the committed Go SFTP worker under companion\. The manifest
# declares both as <Application> nodes; these are their files.
$companionProj = Join-Path $RepoRoot 'src\FastMediaSorterCompanion\FastMediaSorterCompanion.vbproj'
$companionPub  = Join-Path $MsixDir 'companion-publish-tmp'
$companionVersionArgs = @("-p:ReleaseVersion=$PackageStamp")
Write-Host 'Publishing Companion (Share Manager, net10 shared runtime)...'
# The Google Drive pair (L0308 section 2.1): MSBuild reads the environment variables FmsDriveClientId and
# FmsDriveClientSecret as the properties that emit the assembly's AssemblyMetadata. They are set for this publish
# only and removed in finally, so nothing later in the script (or the shell) holds them.
$driveId = ''; $driveSecret = ''
if ($DriveClientJson) {
    if (-not (Test-FileDoPath -Path $DriveClientJson)) { throw "The Google Drive client file named by -DriveClientJson does not exist. Name the client JSON downloaded from Google Cloud for the Desktop client." }
    $installed = (Read-FileDoText -Path $DriveClientJson | ConvertFrom-Json).installed
    if ($null -eq $installed) { throw "The Google Drive client file has no 'installed' section: it is not the file of a Desktop client. Download the JSON of the Desktop client from Google Cloud > Clients." }
    $driveId = [string]$installed.client_id; $driveSecret = [string]$installed.client_secret
} elseif ($env:FMS_DRIVE_CLIENT_ID -and $env:FMS_DRIVE_CLIENT_SECRET) {
    $driveId = $env:FMS_DRIVE_CLIENT_ID; $driveSecret = $env:FMS_DRIVE_CLIENT_SECRET
}
if ((-not $driveId -or -not $driveSecret) -and -not $AllowUnconfiguredDrive) {
    throw "No Google Drive client pair for the Share Manager: pass -DriveClientJson <the Desktop client JSON from Google Cloud>, or set both FMS_DRIVE_CLIENT_ID and FMS_DRIVE_CLIENT_SECRET in this shell. A development package without Google Drive takes -AllowUnconfiguredDrive; never upload one to the Store."
}
$priorDriveId = $env:FmsDriveClientId; $priorDriveSecret = $env:FmsDriveClientSecret
try {
    if ($driveId -and $driveSecret) { $env:FmsDriveClientId = $driveId; $env:FmsDriveClientSecret = $driveSecret }
    # Non-FS Env: provider; keep native.
    else { Remove-Item Env:FmsDriveClientId, Env:FmsDriveClientSecret -ErrorAction SilentlyContinue }
    & dotnet publish $companionProj -c Release -r win-x64 -o $companionPub -v minimal --nologo @companionVersionArgs
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish (Companion) failed (exit $LASTEXITCODE)." }
} finally {
    # the shell gets back exactly what it had (usually nothing)
    $env:FmsDriveClientId = $priorDriveId; $env:FmsDriveClientSecret = $priorDriveSecret
    $driveId = $null; $driveSecret = $null; $priorDriveId = $null; $priorDriveSecret = $null
}
$companionDll = Join-Path $companionPub 'FastMediaSorterCompanion.dll'
if (-not (Test-FileDoPath -Path $companionDll -PathType Leaf)) { throw "Companion managed assembly not found at $companionDll after publish." }
$companionExe = Join-Path $companionPub 'FastMediaSorterCompanion.exe'
Build-SharedHostLauncher -RepoRoot $RepoRoot -App Companion -Version $PackageStamp -OutputExe $companionExe
$driveExpect = if ($AllowUnconfiguredDrive) { $null } else { 'Configured' }
if ($driveExpect) {
    & pwsh -NoProfile -File (Join-Path $RepoRoot 'scripts\Test-DriveClientArtifact.ps1') -Path $companionExe -Expect Configured
    if ($LASTEXITCODE -ne 0) { throw "The published Share Manager carries no usable Google Drive client (the check's lines above say why). Check the client file or the two FMS_DRIVE_CLIENT_* variables and build again." }
}
Copy-SharedManagedPublish -PublishDir $companionPub -TargetDir $Stage -App Companion
Copy-FileDoItem -Source $companionExe -Destination (Join-Path $Stage 'FastMediaSorterCompanion.exe') -Replace -Permanent
Remove-FileDoItem -Path $companionPub -Permanent

# Stage the single shared .NET 10 runtime once for both mainline programs.
Stage-SharedDotNetRuntime -Destination $Stage | Out-Null

$workerSrc = Join-Path $RepoRoot 'payload\companion'
if (-not (Test-FileDoPath -Path (Join-Path $workerSrc 'fms-share-worker.exe'))) { throw "SFTP worker missing at $workerSrc (should be committed in the repo)." }
$stageCompanion = Join-Path $Stage 'companion'
[void](New-FileDoDirectory -Path $stageCompanion)
Copy-FileDoItem -Source $workerSrc -Destination $stageCompanion -Replace -Permanent
Write-Host 'Staged Companion exe + SFTP worker.'

# Bundle offline tessdata (same tool the GitHub release uses). The x86-only trees it
# would also trim were already left out of the stage above - with -SkipOcrPayload
# too, which used to keep ~100 MB of 32-bit natives in an x64-only package.
if (-not $SkipOcrPayload) {
    if (-not (Test-FileDoPath -Path $OcrPayload)) { throw "OCR payload tool not found: $OcrPayload" }
    if ($IncludeBestOcr) { & $OcrPayload -StageDir $Stage -IncludeBest }
    else                 { & $OcrPayload -StageDir $Stage }
}

# The Store package never carries the exchange server (specification 133 section 6, ticket 141):
# the exclusion above keeps bin\Release's development copy out, and this proves it on the stage -
# no exchange\ folder and no copy of the binary anywhere - so a future staging change that
# bypasses the list cannot ship it unnoticed. It holds with the shipping gate open too: the gate
# governs the GitHub and winget setups, never the MSIX.
if (Test-FileDoPath -Path (Join-Path $Stage 'exchange')) {
    throw "The MSIX stage carries an exchange\ folder - the exchange server is not part of the Store package."
}
if (-not (Test-FileDoPath -Path (Join-Path $Stage 'filedo\filedo.exe'))) {
    throw "The MSIX stage carries no filedo\filedo.exe - FileDO ships in every package (FMSWIN-0975)."
}
# Shared .NET 10 runtime invariants (FMSWIN-1571): both managed app DLLs and one dotnet\ runtime
# tree present; no x86/net48 artifacts or obsolete single-file root DLLs.
foreach ($reqApp in @('app\FastMediaSorter_LITE.dll', 'app\FastMediaSorterCompanion.dll')) {
    if (-not (Test-FileDoPath -Path (Join-Path $Stage $reqApp) -PathType Leaf)) {
        throw "The MSIX stage is missing $reqApp."
    }
}
foreach ($rtCheck in @(
    @{ Dir = 'dotnet\host\fxr'; Leaf = 'hostfxr.dll'; Pattern = 'dotnet\host\fxr\<ver>\hostfxr.dll' },
    @{ Dir = 'dotnet\shared\Microsoft.NETCore.App'; Leaf = 'coreclr.dll'; Pattern = 'dotnet\shared\Microsoft.NETCore.App\<ver>\coreclr.dll' },
    @{ Dir = 'dotnet\shared\Microsoft.WindowsDesktop.App'; Leaf = 'System.Windows.Forms.dll'; Pattern = 'dotnet\shared\Microsoft.WindowsDesktop.App\<ver>\System.Windows.Forms.dll' }
)) {
    $rtBase = Join-Path $Stage $rtCheck.Dir
    $rtOk = $false
    if (Test-FileDoPath -Path $rtBase -PathType Container) {
        foreach ($d in @(Get-FileDoDirectories -Path $rtBase -Depth 1)) {
            if (Test-FileDoPath -Path (Join-Path $d.fullPath $rtCheck.Leaf) -PathType Leaf) { $rtOk = $true; break }
        }
    }
    if (-not $rtOk) { throw "The MSIX stage is missing shared .NET 10 runtime file '$($rtCheck.Pattern)'." }
}
foreach ($forbidden in @('FastMediaSorter_x86.exe', 'FastMediaSorter_x86.exe.config', 'x86', 'libvlc\win-x86', 'runtimes\win-x86', 'lib\net48') + $obsoleteSingleFileRootDlls) {
    if (Test-FileDoPath -Path (Join-Path $Stage $forbidden)) {
        throw "The MSIX stage carries forbidden x86/net48/obsolete path '$forbidden'."
    }
}
& (Join-Path $RepoRoot 'scripts\Test-ArtifactVersion.ps1') -Expect $PackageStamp -Path "$Stage\FastMediaSorter_LITE.exe,$Stage\FastMediaSorterCompanion.exe"
if ($LASTEXITCODE -ne 0) { throw "The MSIX stage launchers or managed assemblies do not carry $PackageStamp (exit $LASTEXITCODE)." }
# Specification 270: no ImageSharp in the staged programs or bundles, Magick.Native beside the
# mainline and the Share Manager as one separate file, notices that name what ships.
& (Join-Path $RepoRoot 'scripts\Test-ImageBackendArtifacts.ps1') -Path $Stage
if ($LASTEXITCODE -ne 0) { throw "The MSIX stage does not hold the image backend of specification 270 (exit $LASTEXITCODE)." }
& (Join-Path $RepoRoot 'scripts\Remove-ExcludedLibVlcPlugins.ps1') -RootDir $Stage -Quiet
# Specification 275 section 9.2: one x64 WebView2 loader in webview2\win-x64, from the pinned SDK.
& (Join-Path $RepoRoot 'scripts\Test-HtmlHostArtifacts.ps1') -Path $Stage
if ($LASTEXITCODE -ne 0) { throw "The MSIX stage does not hold the WebView2 host of specification 275 (exit $LASTEXITCODE)." }
& (Join-Path $RepoRoot 'scripts\Test-LibVlcComplianceArtifacts.ps1') -Path $Stage
if ($LASTEXITCODE -ne 0) { throw "The MSIX stage does not hold the LibVLC compliance rules of FMSWIN-1266 (exit $LASTEXITCODE)." }
& (Join-Path $RepoRoot 'scripts\Test-ViewerStartGate.ps1') -Path $Stage
if ($LASTEXITCODE -ne 0) { throw "The MSIX stage viewer failed the startup gate of FMSWIN-1484 (exit $LASTEXITCODE)." }
$strayExchange = @(Get-FileDoFiles -Path $Stage -Name 'fms-exchange-server*')
if ($strayExchange.Count -gt 0) {
    throw "The MSIX stage carries the exchange server binary ($($strayExchange[0].fullPath)) - it is not part of the Store package."
}

# The logo PNGs are renditions of the product's master (PRODUCT-IDENTITY rule 2): rendered and hashed by
# scripts\Build-ProductIdentity.ps1 into assets\identity\out\msix, copied here byte for byte, never resized here.
$identity = Read-FileDoText -Path $IdentityManifest | ConvertFrom-Json
$logos = @($identity.renditions | Where-Object { $_.surface -like 'msix.*' })
if ($logos.Count -eq 0) { throw "No MSIX renditions in $IdentityManifest." }
$msixLogoDir = Join-Path $RepoRoot 'assets\identity\out\msix'
$msixLogoHashes = Get-FileDoDirSha256Map -Path $msixLogoDir -Upper
foreach ($logo in $logos) {
    if ($logo.path -cnotmatch '^assets/identity/out/msix/[A-Za-z0-9._-]+\.png$') {
        throw "Invalid MSIX rendition path: $($logo.path)"
    }
    $logoFile = [IO.Path]::GetFullPath((Join-Path $RepoRoot $logo.path))
    $logoHash = if ($msixLogoHashes.ContainsKey($logoFile)) { $msixLogoHashes[$logoFile] } else { Get-FileDoSha256 -Path $logoFile -Upper }
    if ($logoHash -ne $logo.sha256) {
        throw "MSIX rendition differs from the identity manifest: $logoFile"
    }
    Copy-FileDoItem -Source $logoFile -Destination (Join-Path $Stage 'Assets') -Replace -Permanent
}
Write-Host "Copied $($logos.Count) MSIX logo assets."

# --- 4. Fill the manifest placeholders -------------------------------------
$xml = Read-FileDoText -Path $Manifest
$xml = $xml.Replace('__IDENTITY_NAME__',     $IdentityName)
$xml = $xml.Replace('__PUBLISHER__',         $Publisher)
$xml = $xml.Replace('__PUBLISHER_DISPLAY__', $PublisherDisplayName)
$xml = $xml.Replace('__VERSION__',           $MsixVersion)
# AppxManifest.xml must be at the package root.
[void](Write-FileDoText -Path (Join-Path $Stage 'AppxManifest.xml') -Text $xml -Encoding 'utf-8' -Replace)

# --- 5. Pack ----------------------------------------------------------------
[void](New-FileDoDirectory -Path $Dist)
$MsixPath = Join-Path $Dist "FastMediaSorter_LITE-$MsixVersion-x64.msix"
$makeappx = Find-SdkTool 'makeappx.exe'
& $makeappx pack /d $Stage /p $MsixPath /o
if ($LASTEXITCODE -ne 0) { throw "makeappx failed (exit $LASTEXITCODE)." }
Write-Host "Packed: $MsixPath" -ForegroundColor Green

# --- 5b. Read the package back (WINDOWS-STORE rung 3, BUILD-EVIDENCE rule 2) ------------------
# The identity, the unsigned state, the notices, the container declarations and the version are read out
# of the PACKED archive - not out of the sources that made it - before it is signed (a -SelfSign package
# carries a signature on purpose) and before it is offered. A package that breaks a rule is deleted: a bad
# file left in dist\ is the one that gets uploaded.
$packageReadBack = $true
& (Join-Path $RepoRoot 'scripts\Test-ArtifactVersion.ps1') -Expect $PackageStamp -Msix -Path $MsixPath
if ($LASTEXITCODE -ne 0) { $packageReadBack = $false }
& (Join-Path $RepoRoot 'scripts\Test-WindowsStoreConformance.ps1') -MsixPath $MsixPath -ExpectedVersion $MsixVersion `
    -ExpectedIdentityName $IdentityName -ExpectedPublisher $Publisher -ExpectedPublisherDisplayName $PublisherDisplayName
if ($LASTEXITCODE -ne 0) { $packageReadBack = $false }
if ($driveExpect) {
    # L0308 section 2.1: the Share Manager inside the PACKED archive carries the Google Drive pair.
    & pwsh -NoProfile -File (Join-Path $RepoRoot 'scripts\Test-DriveClientArtifact.ps1') -Path $MsixPath -Expect Configured
    if ($LASTEXITCODE -ne 0) { $packageReadBack = $false }
}
if (-not $packageReadBack) {
    Remove-FileDoItem -Path $MsixPath -Permanent -IgnoreErrors
    throw "The packed MSIX does not read back as the package this build meant to make; it was deleted and nothing is offered."
}

# --- 6. Optional self-sign for local sideload testing -----------------------
if ($SelfSign) {
    Write-Host 'Self-signing for local testing...' -ForegroundColor Cyan
    # Non-FS Cert: provider; keep native.
    $cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -eq $Publisher } | Select-Object -First 1
    if (-not $cert) {
        $cert = New-SelfSignedCertificate -Type Custom -Subject $Publisher `
            -KeyUsage DigitalSignature -FriendlyName 'FastMediaSorter MSIX test cert' `
            -CertStoreLocation 'Cert:\CurrentUser\My' `
            -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
        Write-Host "Created test cert: $($cert.Thumbprint)"
    }
    $signtool = Find-SdkTool 'signtool.exe'
    & $signtool sign /fd SHA256 /sha1 $cert.Thumbprint $MsixPath
    if ($LASTEXITCODE -ne 0) { throw "signtool failed (exit $LASTEXITCODE)." }

    $cer = Join-Path $Dist 'FastMediaSorter-test-cert.cer'
    Export-Certificate -Cert $cert -FilePath $cer | Out-Null
    Write-Host ''
    Write-Host 'Signed. To install locally, trust the cert once (RUN AS ADMIN):' -ForegroundColor Yellow
    Write-Host "  Import-Certificate -FilePath `"$cer`" -CertStoreLocation Cert:\LocalMachine\TrustedPeople"
    Write-Host 'Then install the package:'
    Write-Host "  Add-AppxPackage `"$MsixPath`""
    Write-Host 'Launch it (Add-AppxPackage installs but does not start the app):'
    Write-Host "  explorer.exe shell:AppsFolder\$IdentityName`_$($cert.Subject -replace '^CN=','')!FastMediaSorterLITE   # or just use the Start menu"
}
else {
    Write-Host ''
    Write-Host 'Unsigned package ready for the Store (Microsoft re-signs on certification).' -ForegroundColor Yellow
    Write-Host 'For a LOCAL test build instead, re-run with -SelfSign.'
}

. (Join-Path $RepoRoot 'scripts\lib\ReleaseLedgerHook.ps1')
$ledgerKind = if ($ReleaseVersion -and -not $SelfSign) { 'release' } else { 'test' }
Invoke-ReleaseLedgerBuild -RepoRoot $RepoRoot -Package 'user-msix' -Flavor 'msix' -Kind $ledgerKind -Version $MsixVersion -Artifact $MsixPath
