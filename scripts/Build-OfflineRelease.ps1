# -IncludeExchange is THE SHIPPING GATE of the exchange server (specification 133 section 8,
# ticket 141), off by default: nothing from the exchange module may reach a RELEASED package
# before rung 2 freezes the wire. Off, the stage (ZIP and both setups) has no exchange\ folder
# and ISCC is called with /DNoExchange. On, this script builds the Go module itself (it builds
# bin\Release itself too), stages the tree into the ZIP and both setups, and fails when the
# binary cannot be built - it never packages a component it lacks.
param(
    [string]$Version = (Get-Date -Format "yy.M.d.HHmm"),
    [switch]$NoClean,
    [switch]$IncludeExchange
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\InstallerPayloadSelection.ps1')

# An unexpected terminating error must still end in a verdict line: the release preflight reads a step
# that prints none as COULD NOT VERIFY (CHECK-VERDICT), so a build that died would never say so.
trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'Build-OfflineRelease' 1 'the package build failed'
}

$solutionDir = Split-Path $PSScriptRoot -Parent
$solutionFile = Join-Path $solutionDir "FastMediaSorter.sln"
$releaseDir = Join-Path $solutionDir "bin\Release"
$stageDir = Join-Path $solutionDir ("temp\build\stage\FastMediaSorter-" + $Version + "-windows-x64")
$distDir = Join-Path $solutionDir "dist"

Write-Subject 'Build-OfflineRelease' "the portable ZIP, the User setup and the Server setup of $Version; $(Get-TreeLabel $solutionDir)"

function Resolve-MsBuild {
    $fromVsWhere = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" `
        -latest -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe 2>$null |
        Select-Object -First 1

    if ($fromVsWhere -and (Test-FileDoPath -Path $fromVsWhere)) {
        return $fromVsWhere
    }

    $fallback = "C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe"
    if (Test-FileDoPath -Path $fallback) {
        return $fallback
    }

    throw "MSBuild not found."
}

function Resolve-Iscc {
    $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($cmd) {
        return $cmd.Source
    }

    $candidates = @(
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles}\Inno Setup 6\ISCC.exe"
    )

    foreach ($candidate in $candidates) {
        if (Test-FileDoPath -Path $candidate) {
            return $candidate
        }
    }

    return ""
}

function Get-RelativePath {
    param(
        [Parameter(Mandatory = $true)]
        [string]$BasePath,
        [Parameter(Mandatory = $true)]
        [string]$TargetPath
    )

    $baseResolved = (Resolve-FileDoPath -Path $BasePath).TrimEnd('\') + '\'
    $targetResolved = (Resolve-FileDoPath -Path $TargetPath)
    $baseUri = New-Object System.Uri($baseResolved)
    $targetUri = New-Object System.Uri($targetResolved)
    return [System.Uri]::UnescapeDataString($baseUri.MakeRelativeUri($targetUri).ToString().Replace('/', '\'))
}

# Inno Setup is a HARD requirement here, checked before anything is built. This
# script is the free pre-flight scripts\Release.ps1 runs before the billable tag push,
# and it promises to build what release.yml builds: the ZIP AND both installers.
# It used to warn and exit 0 without ISCC - a green pre-flight after which the two
# .iss files, [Code] included, were compiled for the first time on the paid runner.
$iscc = Resolve-Iscc
if (-not $iscc) {
    Write-Host @"
Inno Setup 6 (ISCC.exe) was not found - it is required: this pre-flight must compile
both installers (User and Server edition) exactly as release.yml does.
Install it, then re-run:
    winget install JRSoftware.InnoSetup
(or download from https://jrsoftware.org/isdl.php)
"@
    Exit-Verdict 'Build-OfflineRelease' 2 'Inno Setup 6 (ISCC.exe) was not found'
}

# Drift guard, before anything is built: this script is the free pre-flight scripts\Release.ps1 runs
# before the billable tag push, and it promises to build what release.yml builds. If the workflow's
# shipping gate was flipped (INCLUDE_EXCHANGE: 'true') while this run was started without
# -IncludeExchange, the pre-flight would prove a package the release does not build - stop instead
# of passing silently.
$workflowFile = Join-Path $solutionDir ".github\workflows\release.yml"
if ((-not $IncludeExchange) -and (Test-FileDoPath -Path $workflowFile) -and
    ((Read-FileDoText -Path $workflowFile) -match "(?m)^\s*INCLUDE_EXCHANGE:\s*'true'")) {
    throw "release.yml has INCLUDE_EXCHANGE: 'true' but -IncludeExchange was not given: this pre-flight would build a different package than the release. Pass -IncludeExchange (and make scripts\Release.ps1 pass it) or shut the gate in release.yml."
}

$msbuild = Resolve-MsBuild
$nuget = & (Join-Path $PSScriptRoot "Get-PinnedNuGet.ps1")

Write-Host "Using MSBuild: $msbuild"
Write-Host "Using NuGet:   $nuget"
Write-Host "Version:       $Version"

# Housekeeping: prune superseded temp\build\stage\ trees, old dist\ artifacts and temp
# files before packaging (keeps this run's version). Leaves bin\Release / obj.
if (-not $NoClean) {
    & (Join-Path $PSScriptRoot "Clean-Build.ps1") -Stage -Dist -Temp -KeepVersion $Version
}

& $nuget restore $solutionFile -NonInteractive
if ($LASTEXITCODE -ne 0) {
    throw "NuGet restore failed with exit code $LASTEXITCODE."
}

& $msbuild $solutionFile /p:Configuration=Release /p:Platform="Any CPU" /p:ReleaseVersion=$Version /t:Rebuild /v:minimal /nologo
if ($LASTEXITCODE -ne 0) {
    throw "MSBuild failed with exit code $LASTEXITCODE."
}

# The viewer ships as two exes (see CLAUDE.md "Project identity"): msbuild yields
# the net48 FastMediaSorter_x86.exe here; the .NET 10 mainline
# FastMediaSorter_LITE.exe comes from the dotnet publish staged further down.
if (-not (Test-FileDoPath -Path (Join-Path $releaseDir "FastMediaSorter_x86.exe"))) {
    throw "Release executable not found in $releaseDir"
}

# The exchange server, from source (nothing is vendored - owner answer Q-133-3), into the same
# bin\ExchangePublish build.ps1 uses. Exit 2 = no 64-bit Go: with the gate open that is a failure,
# never a quiet skip.
$exchangePublish = Join-Path $solutionDir "bin\ExchangePublish"
if ($IncludeExchange) {
    Write-Host "Building the exchange server (Go, windows/amd64).."
    Remove-FileDoItem -Path $exchangePublish -Permanent -IgnoreErrors
    & (Join-Path $solutionDir "exchange-server\build.ps1") -Version $Version -OutDir $exchangePublish
    if ($LASTEXITCODE -ne 0) {
        throw "exchange-server\build.ps1 exited with code $LASTEXITCODE (2 = no 64-bit Go). -IncludeExchange cannot ship without the binary."
    }
} else {
    Write-Host "Exchange server: not included (shipping gate shut - pass -IncludeExchange once rung 2 has frozen the wire)."
}

Remove-FileDoItem -Path $stageDir -Permanent -IgnoreErrors
# The record of an earlier run of this version must not outlive the stage it described.
Remove-FileDoItem -Path (Get-InstallerPayloadManifestPath -Stage $stageDir) -Permanent -IgnoreErrors
[void](New-FileDoDirectory -Path @($stageDir, $distDir))

# Exclude local runtime logs, including the Share Manager's rotated companion.log.old.
# The same goes for <name>.previous-<stamp>.exe, the rollback copy build.ps1 keeps of each exe it
# replaces: Build-Installer.ps1 already left it out, this copy shipped every one into the ZIP and
# both setups - old programs, and with them the ImageSharp specification 270 removed.
$stageCreatedDirs = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
Get-FileDoFiles -Path $releaseDir -ExcludeHidden |
    Where-Object { [IO.Path]::GetExtension($_.name) -notin '.pdb', '.xml', '.log' -and $_.name -notlike '*.log.old' -and $_.name -notlike '*.previous-*.exe' } |
    ForEach-Object {
        $relative = Get-RelativePath -BasePath $releaseDir -TargetPath $_.fullPath
        # The exchange server (specification 133) is never taken from this wildcard copy: a
        # development copy that build.ps1 deployed into bin\Release must not ride into the ZIP or
        # a setup.exe by luck. With the gate open the tree is staged below by
        # scripts\Stage-ExchangePayload.ps1; with it shut there is no exchange\ in the stage at all.
        if ($relative -like 'exchange\*') { return }
        if (Test-ExcludedLibVlcStagePath -RelativePath $relative) { return }
        $destination = Join-Path $stageDir $relative
        $destParent = Split-Path $destination -Parent
        if ($stageCreatedDirs.Add($destParent)) { [void](New-FileDoDirectory -Path $destParent) }
        Copy-FileDoItem -Source $_.fullPath -Destination $destination -Replace -Permanent
    }

foreach ($extra in @("README.md", "LICENSE", "THIRD-PARTY-NOTICES.txt")) {
    $source = Join-Path $solutionDir $extra
    if (Test-FileDoPath -Path $source) {
        Copy-FileDoItem -Source $source -Destination $stageDir -Replace -Permanent
    }
}

# The .NET 10 x64 mainline viewer (mirror of release.yml). msbuild above only
# produced the net48 x86 sibling; this is the exe that carries the frozen name and
# replaces the installed one. Self-contained single-file, so no runtime install.
# The support trees it needs (libvlc\win-x64, x64\ tesseract natives, flags\) are
# already in the staged bin\Release tree - but the publish output itself is NOT just
# the exe: IncludeNativeLibrariesForSelfExtract is false, so Magick.Native-Q8-x64.dll
# (the AVIF/HEIC/HEIF decoder) stays loose beside it. Staging the exe by name dropped
# it, shipping a viewer that could not open the iPhone photos it advertises.
$modernProj = Join-Path $solutionDir "src\Modern\FastMediaSorter.Modern.vbproj"
$modernOut  = Join-Path $stageDir "modern-publish-tmp"
Write-Host "Publishing the .NET 10 x64 viewer (self-contained single-file).."
& dotnet publish $modernProj -c Release -r win-x64 -p:ReleaseVersion=$Version -o $modernOut -v minimal --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish (modern viewer) failed with exit code $LASTEXITCODE."
}
$modernExe = Join-Path $modernOut "FastMediaSorter_LITE.exe"
if (-not (Test-FileDoPath -Path $modernExe)) {
    throw "Modern viewer exe not found at $modernExe after publish."
}
Get-FileDoFiles -Path $modernOut -Depth 1 -ExcludeHidden |
    Where-Object { [IO.Path]::GetExtension($_.name) -notin ".pdb", ".xml" } |
    ForEach-Object { Copy-FileDoItem -Source $_.fullPath -Destination (Join-Path $stageDir $_.name) -Replace -Permanent }
# Specification 275 section 9.2: the WebView2 loader sits in its own subfolder, not beside the exe.
$loader = Join-Path $modernOut "webview2\win-x64\WebView2Loader.dll"
if (-not (Test-FileDoPath -Path $loader)) { throw "The modern publish output has no webview2\win-x64\WebView2Loader.dll." }
[void](New-FileDoDirectory -Path (Join-Path $stageDir "webview2\win-x64"))
Copy-FileDoItem -Source $loader -Destination (Join-Path $stageDir "webview2\win-x64") -Replace -Permanent
# FMSWIN-1266: keep LGPL LibVLCSharp bindings as separate loose files under lib\net10\.
[void](New-FileDoDirectory -Path (Join-Path $stageDir "lib\net10"))
foreach ($binding in @("LibVLCSharp.dll", "LibVLCSharp.WinForms.dll")) {
    $bindingSrc = Join-Path $modernOut "lib\net10\$binding"
    if (-not (Test-FileDoPath -Path $bindingSrc)) { throw "The modern publish output has no lib\net10\$binding." }
    Copy-FileDoItem -Source $bindingSrc -Destination (Join-Path $stageDir "lib\net10\$binding") -Replace -Permanent
}
Remove-FileDoItem -Path $modernOut -Permanent -IgnoreErrors

# Android Folder Share payload (mirror of release.yml): publish the Companion app
# (Share Manager, net10) as a self-contained single-file exe next to the viewer exe,
# and stage the committed Go worker under companion\. Both feed the installer's
# `share` component and the portable ZIP.
$companionProj = Join-Path $solutionDir "src\FastMediaSorterCompanion\FastMediaSorterCompanion.vbproj"
$companionOut  = Join-Path $stageDir "companion-publish-tmp"
Write-Host "Publishing Companion (Share Manager, net10 self-contained).."
& dotnet publish $companionProj -c Release -r win-x64 -p:ReleaseVersion=$Version -o $companionOut -v minimal --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish (Companion) failed with exit code $LASTEXITCODE."
}
$companionExe = Join-Path $companionOut "FastMediaSorterCompanion.exe"
if (-not (Test-FileDoPath -Path $companionExe)) {
    throw "Companion exe not found at $companionExe after publish."
}
Copy-FileDoItem -Source $companionExe -Destination $stageDir -Replace -Permanent
Remove-FileDoItem -Path $companionOut -Permanent -IgnoreErrors

$workerSrc = Join-Path $solutionDir "payload\companion"
$worker    = Join-Path $workerSrc "fms-share-worker.exe"
if (-not (Test-FileDoPath -Path $worker)) {
    throw "SFTP worker not found at $worker (should be committed in the repo)."
}
$stageCompanion = Join-Path $stageDir "companion"
[void](New-FileDoDirectory -Path $stageCompanion)
Copy-FileDoItem -Source $workerSrc -Destination $stageCompanion -Replace -Permanent
& (Join-Path $PSScriptRoot "Stage-FileDoPayload.ps1") -Destination $stageDir
& (Join-Path $PSScriptRoot "Prepare-OcrOfflinePayload.ps1") -StageDir $stageDir -IncludeBest
& (Join-Path $PSScriptRoot "Remove-ExcludedLibVlcPlugins.ps1") -RootDir $stageDir -Quiet

# The exchange tree rides in the portable ZIP like every other support tree (Q141-1: it is the
# full package, nothing runs it until asked) and in both setups - only when the gate is open.
if ($IncludeExchange) {
    & (Join-Path $PSScriptRoot "Stage-ExchangePayload.ps1") -Source $exchangePublish -Destination $stageDir
    if (-not (Test-FileDoPath -Path (Join-Path $stageDir "exchange\fms-exchange-server.exe"))) {
        throw "-IncludeExchange was given but the stage has no exchange\fms-exchange-server.exe."
    }
} elseif (Test-FileDoPath -Path (Join-Path $stageDir "exchange")) {
    throw "The stage carries an exchange\ folder but the shipping gate is shut (-IncludeExchange not given)."
}
# Judge and record the stage (L0307): the release carries the best OCR models, the VLC codecs and
# PDFium, and the exchange tree only while the gate is open. Both setups below take their ISCC
# defines from this one record, and the Server stage is derived from it, so the pair cannot differ.
$payloadManifest = New-InstallerPayloadManifest -Stage $stageDir -Version $Version -OcrModels best -Exchange ([bool]$IncludeExchange)
$isccDefines = Get-InstallerIsccDefines -Manifest $payloadManifest

$zipName = "FastMediaSorter-$Version-windows-x64.zip"
$zipPath = Join-Path $distDir $zipName
New-FileDoZip -Source $stageDir -Destination $zipPath
$zipHash = Get-FileDoSha256 -Path $zipPath -Upper
[void](Write-FileDoText -Path ($zipPath + ".sha256") -Text ("$zipHash  $zipName" + [Environment]::NewLine) -Encoding 'ascii' -Replace)
Write-Host "ZIP:    $zipPath"
Write-Host "SHA256: $zipHash"

# ISCC was resolved (or the script stopped) at the top - see the note there.
$stageAbs = (Resolve-FileDoPath -Path $stageDir)
$distAbs = (Resolve-FileDoPath -Path $distDir)
& $iscc "/DVersion=$Version" "/DSourceDir=$stageAbs" "/O$distAbs" @isccDefines (Join-Path $solutionDir "publishing\installer\FastMediaSorter.iss")
if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup failed with exit code $LASTEXITCODE."
}

$setupName = "FastMediaSorter-$Version-windows-x64-setup.exe"
$setupPath = Join-Path $distDir $setupName
$setupHash = Get-FileDoSha256 -Path $setupPath -Upper
[void](Write-FileDoText -Path ($setupPath + ".sha256") -Text ("$setupHash  $setupName" + [Environment]::NewLine) -Encoding 'ascii' -Replace)
Write-Host "SETUP:  $setupPath"
Write-Host "SHA256: $setupHash"

# SERVER edition - the always-on Folder Share Server (a Windows service). A separate
# product entry with its own AppId, ARP name and winget package, so it is a separate
# asset rather than a mode of the one above.
#
# It is built HERE, and not only by build.ps1, because this script is what
# scripts\Release.ps1 runs as the free local check before the billable tag push: an
# asset the release workflow builds but the pre-flight does not is an asset whose
# first proof of compiling is a paid, red CI job.
#
# Mirror of release.yml's "Build Server edition installer" step: the Share Manager, the Go
# worker and the two elevated helper scripts, plus the viewer as an optional, unticked
# component (ticket 132) and, under it, the offline support the User setup carries - the VLC
# codecs, PDFium and the OCR models (L0307). All of it is taken from the stage above through its
# payload manifest, so the two setups of one build offer the same set.
$serverStage = Join-Path $solutionDir "temp\build\stage\FastMediaSorter-$Version-windows-x64-server"
Remove-FileDoItem -Path $serverStage -Permanent
[void](New-FileDoDirectory -Path $serverStage)

foreach ($extra in @("README.md", "LICENSE", "THIRD-PARTY-NOTICES.txt")) {
    $source = Join-Path $solutionDir $extra
    if (Test-FileDoPath -Path $source) {
        Copy-FileDoItem -Source $source -Destination $serverStage -Replace -Permanent
    }
}

# The sharing files come from the staged User tree, including its FileDO release.
& (Join-Path $PSScriptRoot "Stage-ServerSharePayload.ps1") -UserStage $stageDir -Destination $serverStage
# The optional, unticked viewer component of the Server edition (ticket 132), taken from the
# User stage above - this script is the free mirror of the release, so it requires it.
& (Join-Path $PSScriptRoot "Stage-ServerViewerPayload.ps1") -UserStage $stageDir -Destination $serverStage -Version $Version -Require
# The same exchange binary as the User stage (gate open only): the two setups of one build never
# differ in it.
if ($IncludeExchange) {
    & (Join-Path $PSScriptRoot "Stage-ExchangePayload.ps1") -Source (Join-Path $stageDir "exchange") -Destination $serverStage -Server
}

$serverStageAbs = (Resolve-FileDoPath -Path $serverStage)
& $iscc "/DVersion=$Version" "/DSourceDir=$serverStageAbs" "/O$distAbs" @isccDefines (Join-Path $solutionDir "publishing\installer\FastMediaSorterServer.iss")
if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup (Server edition) failed with exit code $LASTEXITCODE."
}

$serverName = "FastMediaSorter-$Version-windows-x64-server-setup.exe"
$serverPath = Join-Path $distDir $serverName
if (-not (Test-FileDoPath -Path $serverPath)) {
    throw "Server installer not produced at $serverPath."
}
$serverHash = Get-FileDoSha256 -Path $serverPath -Upper
[void](Write-FileDoText -Path ($serverPath + ".sha256") -Text ("$serverHash  $serverName" + [Environment]::NewLine) -Encoding 'ascii' -Replace)
Write-Host "SERVER: $serverPath"
Write-Host "SHA256: $serverHash"

. (Join-Path $PSScriptRoot 'lib\ReleaseLedgerHook.ps1')
Invoke-ReleaseLedgerBuild -RepoRoot $solutionDir -Package 'user' -Flavor 'setup' -Kind 'test' -Version $Version -Artifact $setupPath
Invoke-ReleaseLedgerBuild -RepoRoot $solutionDir -Package 'user' -Flavor 'zip' -Kind 'test' -Version $Version -Artifact $zipPath
Invoke-ReleaseLedgerBuild -RepoRoot $solutionDir -Package 'server' -Flavor 'setup' -Kind 'test' -Version $Version -Artifact $serverPath

Exit-Verdict 'Build-OfflineRelease' 0 "the ZIP, the User setup and the Server setup of $Version built"
