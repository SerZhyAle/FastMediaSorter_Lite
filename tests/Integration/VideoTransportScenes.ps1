<# Exercises the video bar and exact frame inspection with generated clips.
   The scene uses a unique registry application name and a no-op persistence scheduler;
   it suppresses lifecycle events and deletes only its own isolated profile on exit. #>
param(
    [string]$WorkDir = (Join-Path $env:TEMP 'fms-video-transport-scenes'),
    [switch]$FrameOnly,
    [switch]$BuildOnly,
    [string]$HarnessExe = '',
    [string]$NativeLibVlcDir = '',
    [string]$Ffmpeg = ''
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$callerPwd = (Get-Location).ProviderPath
$WorkDir = [IO.Path]::GetFullPath($WorkDir, $callerPwd)
if ($HarnessExe) { $HarnessExe = [IO.Path]::GetFullPath($HarnessExe, $callerPwd) }
. (Join-Path $repo 'scripts/lib/Verdict.ps1')
. (Join-Path $repo 'scripts/lib/FileDoCli.ps1')
trap { Exit-Verdict 'VideoTransportScenes' 2 $_.Exception.Message }
Write-Subject 'VideoTransportScenes' $(if ($BuildOnly) { "build-only harness in $WorkDir" } elseif ($FrameOnly) { 'silent frame playback and decoded forward/backward frame identities' } else { 'the modern video viewer: real LibVLC playback, pointer transport, full-screen round trips, menu exit, speeds, auto-hide and frame playback' })

function Build-VideoTransportHarness([string]$targetDir) {
    New-FileDoDirectory -Path $targetDir | Out-Null
    $project = [System.Security.SecurityElement]::Escape((Join-Path $repo 'src/Modern/FastMediaSorter.Modern.vbproj'))
    @"
<Project Sdk="Microsoft.NET.Sdk">
 <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWindowsForms>true</UseWindowsForms><PlatformTarget>x64</PlatformTarget><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>
 <ItemGroup><Compile Include="VideoTransportScenes.cs"/><ProjectReference Include="$project" /></ItemGroup>
</Project>
"@ | ForEach-Object { [void](Write-FileDoText -Path (Join-Path $targetDir 'VideoTransportScenes.csproj') -Text $_ -Replace) }
    Copy-FileDoItem -Source (Join-Path $PSScriptRoot 'VideoTransportScenes.cs') -Destination $targetDir -Replace -Permanent
    & dotnet build (Join-Path $targetDir 'VideoTransportScenes.csproj') -v:q
    if ($LASTEXITCODE -ne 0) { Exit-Verdict 'VideoTransportScenes' 2 'scene harness could not build' }
    return (Join-Path $targetDir 'bin/Debug/net10.0-windows/VideoTransportScenes.exe')
}

if ($BuildOnly) {
    $builtExe = Build-VideoTransportHarness $WorkDir
    Exit-NotApplicable 'VideoTransportScenes' "build-only harness: $builtExe"
}

$ffmpegExe = if ($Ffmpeg) {
    $resolvedFfmpeg = [IO.Path]::GetFullPath($Ffmpeg, $callerPwd)
    if (Test-FileDoPath -Path $resolvedFfmpeg -PathType Leaf) { $resolvedFfmpeg } else { '' }
} else {
    $cmd = Get-Command ffmpeg -ErrorAction SilentlyContinue
    if ($cmd) { $cmd.Source } else { '' }
}
if (-not $ffmpegExe) {
    Exit-Verdict 'VideoTransportScenes' 2 'ffmpeg is needed to generate the test clip'
}

$native = if ($NativeLibVlcDir) {
    [IO.Path]::GetFullPath($NativeLibVlcDir, $callerPwd)
} elseif (Test-FileDoPath -Path (Join-Path $repo 'bin/ModernPublish/libvlc/win-x64/libvlc.dll')) {
    Join-Path $repo 'bin/ModernPublish/libvlc/win-x64'
} else {
    Join-Path $repo 'bin/Release/libvlc/win-x64'
}
if (-not (Test-FileDoPath -Path (Join-Path $native 'libvlc.dll'))) {
    Exit-Verdict 'VideoTransportScenes' 2 "native LibVLC payload not found at $native - build the modern viewer or pass -NativeLibVlcDir"
}

$exeToRun = ''
if ($HarnessExe) {
    if (-not (Test-FileDoPath -Path $HarnessExe -PathType Leaf)) {
        Exit-Verdict 'VideoTransportScenes' 2 "harness exe not found: $HarnessExe"
    }
    $exeToRun = $HarnessExe
} else {
    $exeToRun = Build-VideoTransportHarness $WorkDir
}

New-FileDoDirectory -Path $WorkDir | Out-Null
$clip = Join-Path $WorkDir 'clip.mp4'
& $ffmpegExe -hide_banner -loglevel error -f lavfi -i 'color=c=blue:s=320x180:r=25' -t 4 -c:v mpeg4 -y $clip
if ($LASTEXITCODE -ne 0) { Exit-Verdict 'VideoTransportScenes' 2 'could not generate the test clip' }
$frames = Join-Path $WorkDir 'frames.mkv'
& $ffmpegExe -hide_banner -loglevel error -f lavfi -i "nullsrc=s=160x90:r=5,geq=r='N*20':g=0:b=0" -f lavfi -i 'anullsrc=r=44100:cl=mono' -t 2 -c:v ffv1 -c:a pcm_s16le -y $frames
if ($LASTEXITCODE -ne 0) { Exit-Verdict 'VideoTransportScenes' 2 'could not generate the frame-identity clip' }
$variable = Join-Path $WorkDir 'frames-vfr.mkv'
& $ffmpegExe -hide_banner -loglevel error -f lavfi -i "nullsrc=s=160x90:r=20,geq=r='N*20':g=0:b=0" -f lavfi -i 'anullsrc=r=44100:cl=mono' -vf "setpts='N*4+3*mod(N,2)'" -frames:v 10 -t 2.1 -fps_mode vfr -c:v ffv1 -c:a pcm_s16le -y $variable
if ($LASTEXITCODE -ne 0) { Exit-Verdict 'VideoTransportScenes' 2 'could not generate the variable-frame-rate clip' }

& $exeToRun $native $clip $frames $(if ($FrameOnly) { 'frames' } else { 'all' }) $ffmpegExe $variable
$detail = if ($FrameOnly) { 'decoded frame identities, one-second cadence, backward/forward steps, EOF, silence and sound restoration' } else { 'pointer transport, full-screen round trips, menu exit, speeds, auto-hide and decoded forward/backward frame identities' }
Exit-Verdict 'VideoTransportScenes' $LASTEXITCODE "$detail; evidence: $WorkDir"
