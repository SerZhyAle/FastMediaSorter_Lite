<#
.SYNOPSIS
    Builds the Linux and macOS packages of the Media Exchange Server (ticket FMSWIN-0903): one
    .tar.gz per target with the program, install.sh, uninstall.sh, the service definition and
    README.txt, plus a .sha256 sidecar per archive.

.DESCRIPTION
    This is a BUILD step, not a check: it prints a plain result instead of a CHECK-VERDICT line.

    Targets: linux/amd64, linux/arm64, darwin/amd64, darwin/arm64 - pure Go, CGO_ENABLED=0,
    -trimpath, stamped with -X main.version (the same ldflags as build.ps1). The folder
    package\unix holds the files that travel with each program; the archive's top folder is
    fms-exchange-server-<version>-<os>-<arch>.

    The archive is written and verified through FileDoCli.ps1 (New-FileDoTarGz with exact Unix
    executable modes, and Get-FileDoArchiveEntries), falling back to Windows tar.exe (bsdtar)
    on CI or older FileDO builds without tar.gz archive support.

    Shipping: nothing calls this from release.yml yet. The exchange module ships only behind the
    owner's shipping gate (INCLUDE_EXCHANGE); publishing these archives is FMSWIN-0903's open question.

.PARAMETER Version
    The build stamp, YY.M.D.HHmm. Default: the current minute.

.PARAMETER OutDir
    Output folder. Default: exchange-server\bin\unix.

.PARAMETER Target
    Limit to some of os/arch (e.g. linux/amd64). Default: all four.

.OUTPUTS
    Exit codes: 0 built; 1 a build step failed; 2 could not build (no Go, or no tar.exe fallback when FileDO archive is unavailable).

.EXAMPLE
    .\exchange-server\package-unix.ps1 -Version 26.12.17.0900
#>
[CmdletBinding()]
param(
    [string]$Version = (Get-Date -Format 'yy.M.d.HHmm'),
    [string]$OutDir = (Join-Path $PSScriptRoot 'bin\unix'),
    [string[]]$Target = @('linux/amd64', 'linux/arm64', 'darwin/amd64', 'darwin/arm64')
)

$ErrorActionPreference = 'Stop'
$ModuleDir = $PSScriptRoot
. (Join-Path (Split-Path $ModuleDir -Parent) 'scripts\lib\FileDoCli.ps1')
$PackDir = Join-Path $ModuleDir 'package\unix'
$Prog = 'fms-exchange-server'

if ($Version -notmatch '^\d{1,2}\.\d{1,2}\.\d{1,2}\.\d{4}$') {
    Write-Host "exchange unix packages: FAILED - version '$Version' is not YY.M.D.HHmm."
    exit 1
}

$go = (Get-Command go -ErrorAction SilentlyContinue | Select-Object -First 1).Source
if (-not $go) { Write-Host 'exchange unix packages: SKIPPED (no Go found; nothing was built)'; exit 2 }
$hasFileDoTarGz = (Test-FileDoCliOperation 'archive') -and (Test-FileDoCliOption -Name 'archive' -Option 'to')
$hasFileDoArchiveList = Test-FileDoCliOperation 'archive list'
$tar = Join-Path $env:SystemRoot 'System32\tar.exe'
if ((-not $hasFileDoTarGz -or -not $hasFileDoArchiveList) -and -not (Test-FileDoPath -Path $tar)) { Write-Host 'exchange unix packages: SKIPPED (no FileDO archive or tar.exe fallback; nothing was built)'; exit 2 }
$unixModes = @('*.sh=0755', "$Prog=0755", 'fms-exchange=0755', 'fms-exchange.macos=0755')

# The files that travel with every program, per OS. A carriage return would break the shell
# scripts and the service files on the target, so every one of them must be LF only.
$common = @('install.sh', 'uninstall.sh', 'README.txt')
$perOs = @{
    linux  = @('fms-exchange', "$Prog.service")
    darwin = @('fms-exchange.macos', 'ua.od.sza.fms-exchange-server.plist')
}
foreach ($name in ($common + $perOs.linux + $perOs.darwin)) {
    $p = Join-Path $PackDir $name
    if (-not (Test-FileDoPath -Path $p)) { Write-Host "exchange unix packages: FAILED - package\unix\$name is missing."; exit 1 }
    # Binary raw-byte CR (0x0D) check on Unix packaging files; keep native.
    if ([System.IO.File]::ReadAllBytes($p) -contains 13) { Write-Host "exchange unix packages: FAILED - package\unix\$name has CR line endings; Unix needs LF."; exit 1 }
}

[void](New-FileDoDirectory -Path $OutDir)
$OutDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutDir)
$stageRoot = Join-Path $OutDir ".stage-$Version"
Remove-FileDoItem -Path $stageRoot -Permanent -IgnoreErrors
$ldflags = "-s -w -X main.version=$Version"
$built = @()

try {
    foreach ($t in $Target) {
        if ($t -notmatch '^(linux|darwin)/(amd64|arm64)$') { Write-Host "exchange unix packages: FAILED - unknown target '$t'."; exit 1 }
        $os = $Matches[1]; $arch = $Matches[2]
        $folder = "$Prog-$Version-$os-$arch"
        $stage = Join-Path $stageRoot $folder
        [void](New-FileDoDirectory -Path $stage)

        $saved = @{}
        $envs = @{ GOOS = $os; GOARCH = $arch; CGO_ENABLED = '0'; GOFLAGS = '' }
        foreach ($k in $envs.Keys) { $saved[$k] = [Environment]::GetEnvironmentVariable($k, 'Process'); [Environment]::SetEnvironmentVariable($k, $envs[$k], 'Process') }
        Push-Location $ModuleDir
        try {
            $out = @(& $go build -trimpath -ldflags $ldflags -o (Join-Path $stage $Prog) ./cmd/fms-exchange-server 2>&1 | ForEach-Object { "$_" })
            $code = $LASTEXITCODE
        } finally {
            Pop-Location
            foreach ($k in $saved.Keys) { [Environment]::SetEnvironmentVariable($k, $saved[$k], 'Process') }
        }
        if ($code -ne 0 -or -not (Test-FileDoPath -Path (Join-Path $stage $Prog))) {
            $out | ForEach-Object { Write-Host "  $_" }
            Write-Host "exchange unix packages: FAILED (go build $os/$arch)."
            exit 1
        }

        foreach ($name in ($common + $perOs[$os])) { Copy-FileDoItem -Source (Join-Path $PackDir $name) -Destination $stage -Replace -Permanent }

        $archive = Join-Path $OutDir "$folder.tar.gz"
        Remove-FileDoItem -Path $archive -Permanent -IgnoreErrors
        [void](New-FileDoTarGz -Source $stage -Destination $archive -Mode $unixModes)
        if (-not (Test-FileDoPath -Path $archive)) { Write-Host "exchange unix packages: FAILED (archive $folder)."; exit 1 }

        # Read the archive back: every file that was staged must be in it, under the top folder.
        $listed = @(Get-FileDoArchiveEntries -Path $archive | ForEach-Object { $_.path.TrimEnd('/') })
        foreach ($name in (@($Prog) + $common + $perOs[$os])) {
            if ($listed -notcontains "$folder/$name") { Write-Host "exchange unix packages: FAILED - $folder.tar.gz lacks $name."; exit 1 }
        }

        $hash = Get-FileDoSha256 -Path $archive
        [void](Write-FileDoText -Path "$archive.sha256" -Text "$hash  $folder.tar.gz" -Encoding 'ascii' -Replace)
        $built += "$folder.tar.gz"
    }
} finally {
    Remove-FileDoItem -Path $stageRoot -Permanent -IgnoreErrors
}

Write-Host "exchange unix packages: built $($built.Count) in $OutDir (version $Version): $($built -join ', ')"
exit 0
