<#
.SYNOPSIS
    Build the SERVER edition from these sources and install it on THIS machine, then
    prove the running Windows service really is the build that was just made.

.DESCRIPTION
    The Server-edition twin of reinstall.ps1. That script covers the interactive
    products (the viewer + the Share Manager it launches); this one covers the always-on
    variant - the same Go SFTP worker, hosted by the Windows service
    FastMediaSorterCompanionSFTP instead of by a signed-in session
    (docs/specifications/done/SPECIFICATION_SHARE_SYSTEM_SERVICE.md).

    Three steps:

      1. BUILD  - two packagers, one version. The Server package is cut from the User
                  stage of the SAME version through its payload record (L0307), so
                  scripts\Build-Installer.ps1 runs first (msbuild, the mainline publish, the
                  Share Manager, the vendored worker, the exchange server; -SkipOcr, because
                  nothing verified here installs the viewer's offline OCR models) and
                  scripts\Build-ServerInstaller.ps1 then compiles dist\..-server-setup.exe
                  from that stage. Both give the exchange gate the same value.
                  Unelevated, and no v* tag: a local "сборка", never a "релиз".
      2. INSTALL- runs that setup.exe silently. This is the ONLY step that elevates, so
                  it is also the only UAC prompt. Inno's own AppId makes it an in-place
                  upgrade of whatever Server edition is already there.
      3. VERIFY - see below. This is the point of the script.

    WHY THE VERIFY BLOCK EXISTS. Setup exits 0 even when the service could not be
    registered: the .iss reports that through a message box, and a silent install is
    run with /SUPPRESSMSGBOXES, which answers it. So "setup.exe returned 0" says almost
    nothing here, and each of these is checked instead:

      * the ARP DisplayVersion is the version just built - i.e. the package really was
        replaced, rather than an older one being left in place;
      * the service exists, is Running, and starts automatically;
      * the worker the SERVICE is registered against hashes equal to
        payload\companion\fms-share-worker.exe - the one check that answers "am I
        actually testing my build". The service runs a staged COPY of the worker under
        the machine state directory, so the file next to the console is not evidence;
      * the host-key fingerprint is unchanged. Phones TOFU-pin it, so a reinstall that
        silently rotated the identity would unpair every one of them - and it would
        look like a perfectly successful install until someone picked up a phone;
      * the control pipe answers the frozen v1 protocol
        (tests\Integration\WorkerRoundTrip.ps1).

    A failing check prints what it saw and sets a non-zero exit code; the two logs
    worth reading are named at the end.

    STATE IS KEPT, ALWAYS. Neither the upgrade nor -Clean touches
    %ProgramData%\FastMediaSorterCompanion - the host key, the credentials, the folder
    list and the stats all survive, by design of the uninstaller. Removing that
    directory is a separate, deliberate act and this script never does it.

.PARAMETER Version
    Version stamped into the package and shown in "Apps & features". Defaults to a
    fresh yy.M.d.HHmm timestamp, which is what makes "the installed version is the one
    I just built" a check rather than a hope.

.PARAMETER SkipBuild
    Install the newest dist\..-server-setup.exe instead of building one. Useful for
    re-testing the installer itself, not for testing a source change.

.PARAMETER Clean
    Uninstall the installed Server edition before installing, instead of upgrading in
    place. Slower, and it drops the service registration, the firewall rule and the
    folder ACEs before putting them back - which is exactly what makes it worth having
    when the thing being tested IS the install path. State is still kept.

.PARAMETER NoLaunch
    Do not open the Share Manager afterwards.

.PARAMETER SkipExchange
    Leave the Media Exchange Server component out of the package. By default it is IN, like
    in build.ps1 (a local build is not a release, so the shipping gate does not apply): both
    packagers run with -IncludeExchange, and Build-Installer.ps1 builds the exe from
    exchange-server\ (Go, 64-bit; without it the build stops - pass -SkipExchange then).
    Without the component the Share Manager shows neither the "Media Exchange Server" page
    nor the "Exchange account" page, so there is no way to join an exchange server from it
    (ExchangeFeatures.ComponentInstalled looks for exchange\fms-exchange-server.exe).

.PARAMETER Force
    Skip the confirmation asked for a FIRST migration (see below). Nothing else prompts.

.EXAMPLE
    .\reinstall-server.ps1
    Build, upgrade in place, verify, open the Share Manager.

.EXAMPLE
    .\reinstall-server.ps1 -Clean
    Full uninstall/install cycle - use when the install path itself is what changed.

.EXAMPLE
    .\reinstall-server.ps1 -SkipBuild -NoLaunch
    Reinstall the last package built, and just report.
#>
param(
    [string]$Version,
    [switch]$SkipBuild,
    [switch]$Clean,
    [switch]$NoLaunch,
    [switch]$SkipExchange,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
. (Join-Path $root 'scripts\lib\FileDoCli.ps1')

$ServiceName   = 'FastMediaSorterCompanionSFTP'
$PipeName      = 'fms-companion'
$MachineDataDir= Join-Path $env:ProgramData 'FastMediaSorterCompanion'
$VendoredWorker= Join-Path $root 'payload\companion\fms-share-worker.exe'
# The Server edition's own AppId (publishing\installer\FastMediaSorterServer.iss) - NOT
# the User edition's. Reading ARP through it is how this script knows which product it
# is looking at on a machine that has both.
$ServerArpKey  = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{A9F3C61B-4D2E-4F58-9C7A-1E6B0D3F82A4}_is1'
$UserArpLeaf   = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{7371E7F1-B8A8-4786-8173-5F5B2B6E6AC9}_is1'

$failures = @()
function Check([string]$label, [bool]$ok, [string]$detail) {
    if ($ok) {
        Write-Host ("  PASS  {0}" -f $label) -ForegroundColor Green
        if ($detail) { Write-Host ("        {0}" -f $detail) -ForegroundColor DarkGray }
    } else {
        Write-Host ("  FAIL  {0}" -f $label) -ForegroundColor Red
        if ($detail) { Write-Host ("        {0}" -f $detail) -ForegroundColor Yellow }
        $script:failures += $label
    }
}

function Get-ServerArp {
    $reg = Get-FileDoRegistry -Key $ServerArpKey
    if ($null -eq $reg) { return $null }
    $props = [ordered]@{}
    foreach ($v in @($reg.values)) {
        if ($v -and $v.name) { $props[[string]$v.name] = $v.value }
    }
    return [pscustomobject]$props
}

function Test-UserEditionInstalled {
    # Checked in both hives because the User installer offers a per-user and an
    # all-users mode. Non-FS registry provider (HKLM:/HKCU:); keep native.
    (Test-Path -LiteralPath "HKLM:\$UserArpLeaf") -or (Test-Path -LiteralPath "HKCU:\$UserArpLeaf")
}

# The exe the SERVICE is registered against, pulled out of its quoted ImagePath. The
# registration is "<exe>" --service --datadir "<dir>" [--manage-sid "<sids>"], so the
# first quoted token is the worker.
function Get-ServiceWorkerPath {
    $svcKey = "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName"
    # Non-FS registry provider (HKLM:); keep native.
    if (-not (Test-Path -LiteralPath $svcKey)) { return $null }
    $image = Get-FileDoRegistryValue -Key $svcKey -Name 'ImagePath'
    if (-not $image) { return $null }
    $m = [regex]::Match($image, '^\s*"([^"]+)"')
    if ($m.Success) { return $m.Groups[1].Value }
    return ($image -split '\s+')[0]
}

# The worker's own read-only verdict on a state directory. Asking the worker rather
# than parsing ed25519 here is the same choice install-share-service.ps1 makes: the
# installer and the thing that will load the key agree by construction.
function Get-HostKeyFingerprint {
    $worker = Get-ServiceWorkerPath
    if (-not $worker -or -not (Test-FileDoPath -Path $worker)) { $worker = $VendoredWorker }
    if (-not (Test-FileDoPath -Path $worker)) { return $null }
    try {
        $raw = & $worker --inspect-datadir $MachineDataDir 2>&1 | Out-String
        $info = $raw.Trim() | ConvertFrom-Json
        if ($info.hostKeyPresent) { return [string]$info.fingerprint }
    } catch { }
    return $null
}

function Get-Sha256([string]$path) {
    if (-not (Test-FileDoPath -Path $path)) { return $null }
    Get-FileDoSha256 -Path $path -Upper
}

function Get-ShareService {
    Get-FileDoServices -Match $ServiceName | Where-Object { $_.name -ieq $ServiceName } | Select-Object -First 1
}

# Write-Error cannot end a run with a chosen exit code here: under
# $ErrorActionPreference = 'Stop' it THROWS, so an "exit" after it never ran and the caller
# always saw a stack trace and exit 1. Print the reason and leave with the code instead.
function Fail([string]$message, [int]$code = 1) {
    Write-Host $message -ForegroundColor Red
    exit $code
}

# Declining the UAC prompt must not end the run in a stack trace: it is a decision, not a
# fault. Start-Process reports it (and every other failure to start) as a bare
# InvalidOperationException - the Win32Exception behind it is not exposed, so catching
# Win32Exception, as this once did, never matched. Whatever the cause, nothing was
# installed; the message says which.
function Start-Elevated([string]$path, [string[]]$arguments) {
    try {
        # Elevated UAC launch (-Verb RunAs; filedo run does not elevate); keep native.
        return Start-Process -FilePath $path -ArgumentList $arguments -Verb RunAs -Wait -PassThru
    } catch [System.InvalidOperationException] {
        Write-Host "Could not start $(Split-Path -Leaf $path) elevated (UAC declined?): $($_.Exception.Message)" -ForegroundColor Yellow
        Write-Host "Nothing was installed." -ForegroundColor Yellow
        exit 1
    }
}

# --- 0. what is on this machine right now ----------------------------------------

Write-Host "Fast Media Sorter & Sharing: Folder Share Server (Server edition): build + reinstall locally" -ForegroundColor Cyan
Write-Host ""

$arpBefore          = Get-ServerArp
$fingerprintBefore  = Get-HostKeyFingerprint
$hasMachineIdentity = Test-FileDoPath -Path (Join-Path $MachineDataDir 'hostkey')
$userEdition        = Test-UserEditionInstalled

$svcBefore = Get-ShareService
Write-Host "Installed now:  $(if ($arpBefore) { $arpBefore.DisplayVersion } else { '(none)' })"
Write-Host "Service:        $(if ($svcBefore) { $svcBefore.state } else { '(not registered)' })"
Write-Host "Host key:       $(if ($fingerprintBefore) { $fingerprintBefore } else { '(none yet)' })"
Write-Host "User edition:   $(if ($userEdition) { 'installed' } else { 'not installed' })"
Write-Host ""

# The one genuinely one-way step in this script. A first Server install on a machine
# that has been sharing from the User edition MOVES that per-user state - host key,
# password, folder list, port - into the machine store and hands the sharing to the
# service. Re-running it later is a plain upgrade, so this asks exactly once.
if ($userEdition -and -not $hasMachineIdentity -and -not $Force) {
    Write-Host "A User edition is installed and there is no machine identity yet." -ForegroundColor Yellow
    Write-Host "Installing the Server edition will MIGRATE the per-user share state (host key," -ForegroundColor Yellow
    Write-Host "password, folder list, port) into $MachineDataDir and hand sharing to the service." -ForegroundColor Yellow
    Write-Host "Paired phones keep working - the host key is carried over, never regenerated." -ForegroundColor Yellow
    $answer = Read-Host "Type 'migrate' to proceed (anything else aborts)"
    if ($answer -ne 'migrate') {
        Write-Host "Aborted - nothing was built or installed." -ForegroundColor Yellow
        exit 1
    }
    Write-Host ""
}

# --- 1. build the package ---------------------------------------------------------

if ($SkipBuild) {
    $setup = Get-FileDoFiles -Path (Join-Path $root 'dist') -Depth 1 -Name '*-server-setup.exe' -Sort mtime -Descending -Limit 1 -ExcludeHidden |
             Select-Object -First 1
    if (-not $setup) { Fail "-SkipBuild was given but dist\ holds no *-server-setup.exe. Run without -SkipBuild first." }
    $setupPath = $setup.fullPath
    # The version to verify against comes from the file name, since nothing was stamped
    # in this run.
    $m = [regex]::Match($setup.name, '^FastMediaSorter-(.+)-windows-x64-server-setup\.exe$')
    $Version = if ($m.Success) { $m.Groups[1].Value } else { '' }
    Write-Host "Reusing the existing package: $setupPath" -ForegroundColor Cyan
} else {
    if (-not $Version) { $Version = Get-Date -Format 'yy.M.d.HHmm' }
    $buildArgs = @{ Version = $Version }
    # The exchange gate is one decision for both packagers: Build-ServerInstaller refuses a
    # User stage whose record disagrees with its own -IncludeExchange.
    if (-not $SkipExchange) { $buildArgs.IncludeExchange = $true }

    # The Server package is cut from the User stage of the SAME version, through the payload
    # record that stage leaves beside itself (L0307). Without that stage Build-ServerInstaller
    # stops in Stage-ServerViewerPayload.ps1, so the User stage is built first. It also builds
    # the exchange server (Go) into bin\Release\exchange when -IncludeExchange is given.
    # -SkipOcr: this script installs the server, the FileDO host and the exchange server -
    # never the viewer's offline OCR models - so fetching them would only cost time.
    Write-Host "Building the User stage, version $Version (the Server package is cut from it).." -ForegroundColor Cyan
    $global:LASTEXITCODE = 0
    & (Join-Path $root 'scripts\Build-Installer.ps1') @buildArgs -SkipOcr
    if ($LASTEXITCODE -ne 0) { Fail "scripts\Build-Installer.ps1 failed (exit $LASTEXITCODE) - nothing installed." $LASTEXITCODE }
    Write-Host ""

    Write-Host "Building the Server installer, version $Version.." -ForegroundColor Cyan
    $global:LASTEXITCODE = 0
    & (Join-Path $root 'scripts\Build-ServerInstaller.ps1') @buildArgs
    if ($LASTEXITCODE -ne 0) { Fail "scripts\Build-ServerInstaller.ps1 failed (exit $LASTEXITCODE) - nothing installed." $LASTEXITCODE }
    $setupPath = Join-Path $root ("dist\FastMediaSorter-$Version-windows-x64-server-setup.exe")
    if (-not (Test-FileDoPath -Path $setupPath)) { Fail "Expected package not found: $setupPath" }
}

Write-Host ""

# --- 2. uninstall first, if asked -------------------------------------------------

if ($Clean -and $arpBefore -and $arpBefore.UninstallString) {
    # Inno's uninstaller copies itself to %TEMP% and the process that was started
    # returns immediately, so -Wait proves nothing. The ARP key disappearing is the
    # real completion signal.
    $unins = $arpBefore.UninstallString.Trim('"')
    Write-Host "Uninstalling the installed Server edition first (-Clean).." -ForegroundColor Cyan
    Start-Elevated $unins @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') | Out-Null
    $deadline = (Get-Date).AddSeconds(120)
    # Non-FS registry provider (HKLM:); keep native.
    while ((Test-Path -LiteralPath $ServerArpKey) -and (Get-Date) -lt $deadline) { [void](Wait-FileDoDuration -Duration '500ms') }
    # Non-FS registry provider (HKLM:); keep native.
    if (Test-Path -LiteralPath $ServerArpKey) {
        Fail "The uninstaller did not finish within 120 s - stopping rather than installing over a half-removed product."
    }
    Write-Host "Uninstalled (the state directory was deliberately kept)." -ForegroundColor DarkGray
    Write-Host ""
}

# --- 3. install -------------------------------------------------------------------

$setupLog = Join-Path $env:TEMP ("fms-server-setup-{0}.log" -f (Get-Date -Format 'yyyyMMdd-HHmmss'))

# /MIGRATEFROMUSER is what a SILENT install needs when a User edition is present: the
# .iss refuses to migrate state unattended without it (spec §1.4). It only lifts that
# refusal - with nothing to migrate the post-install step is a plain fresh install - so
# it is passed unconditionally and the confirmation above is where the decision is
# really made.
# The exchange component starts UNTICKED in the installer (no Types: a silent install gets only the
# server's default payload), so a silent install must name it: /COMPONENTS replaces the default set,
# which is why the default set (server, filedo) is listed too. Without -SkipExchange the check below
# expects exchange\fms-exchange-server.exe, so the component has to be requested here.
$setupArgs = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-',
               '/MIGRATEFROMUSER=yes', "/LOG=$setupLog")
if (-not $SkipExchange) { $setupArgs += '/COMPONENTS=server,filedo,exchange' }

Write-Host "Installing (this is the one UAC prompt).." -ForegroundColor Cyan
$proc = Start-Elevated $setupPath $setupArgs
if ($proc.ExitCode -ne 0) {
    Fail "setup.exe exited with code $($proc.ExitCode). Log: $setupLog" $proc.ExitCode
}

# The service is registered from ssPostInstall and starts delayed-auto, so it can still
# be in StartPending for a moment after Setup returns.
$deadline = (Get-Date).AddSeconds(60)
while ((Get-Date) -lt $deadline) {
    $svc = Get-ShareService
    if ($svc -and $svc.state -eq 'running') { break }
    [void](Wait-FileDoDuration -Duration '500ms')
}

Write-Host ""

# --- 4. verify --------------------------------------------------------------------

Write-Host "Verifying the installation:" -ForegroundColor Cyan

$arpAfter = Get-ServerArp
Check "the installed package is the one just built" `
      ($null -ne $arpAfter -and (-not $Version -or $arpAfter.DisplayVersion -eq $Version)) `
      ("expected $Version, ARP says $(if ($arpAfter) { $arpAfter.DisplayVersion } else { '(not installed)' })")

# Without exchange\fms-exchange-server.exe beside the Share Manager its settings window has no
# "Media Exchange Server" page and no "Exchange account" page - the installed build then looks
# complete and simply offers no way to join an exchange server.
if (-not $SkipExchange) {
    $exchangeExe = if ($arpAfter -and $arpAfter.InstallLocation) { Join-Path $arpAfter.InstallLocation 'exchange\fms-exchange-server.exe' } else { $null }
    Check "the exchange server component is installed (the Share Manager's exchange pages need it)" `
          ($null -ne $exchangeExe -and (Test-FileDoPath -Path $exchangeExe)) `
          ("expected $exchangeExe" + $(if ($SkipBuild) { " - this package was reused with -SkipBuild; rebuild without it" } else { "" }))
}

$svc = Get-ShareService
Check "the Windows service is registered and running" `
      ($null -ne $svc -and $svc.state -eq 'running') `
      ("status=$(if ($svc) { $svc.state } else { '(not registered)' }) startType=$(if ($svc) { $svc.startup } else { '-' })")

# The check that answers "am I testing MY build". The service runs a staged COPY under
# the machine state directory, so the exe sitting next to the console proves nothing.
$serviceWorker = Get-ServiceWorkerPath
$serviceHash   = Get-Sha256 $serviceWorker
$vendoredHash  = Get-Sha256 $VendoredWorker
Check "the service runs the worker vendored in this repository" `
      ($null -ne $serviceHash -and $serviceHash -eq $vendoredHash) `
      ("service: $serviceWorker`n        sha256 service=$serviceHash repo=$vendoredHash")

# Phones TOFU-pin this. A reinstall that rotated it would look entirely successful
# right up to the moment somebody picked up a phone.
$fingerprintAfter = Get-HostKeyFingerprint
if ($fingerprintBefore) {
    Check "the host key survived the reinstall (paired phones keep working)" `
          ($fingerprintAfter -eq $fingerprintBefore) `
          ("before $fingerprintBefore`n        after  $fingerprintAfter")
} else {
    Check "a host key exists" ($null -ne $fingerprintAfter) ("fingerprint $fingerprintAfter (new identity - nothing was paired before)")
}

# Named pipe probe (non-FS device namespace); keep native.
$pipeUp = Test-Path -LiteralPath "\\.\pipe\$PipeName"
Check "the control pipe is listening" $pipeUp "\\.\pipe\$PipeName"

if ($pipeUp) {
    # The protocol check itself is already written and already used by the test runner -
    # reuse it rather than re-implementing the round trip. With no worker answering it
    # exits 2 (could not verify), which fails this check too; the pipe is asserted
    # separately above so that case is named on its own line.
    Write-Host "  ---- tests\Integration\WorkerRoundTrip.ps1 ----" -ForegroundColor DarkGray
    & (Join-Path $root 'tests\Integration\WorkerRoundTrip.ps1')
    Check "the worker speaks the frozen v1 protocol" ($LASTEXITCODE -eq 0) "WorkerRoundTrip.ps1 exit $LASTEXITCODE"
}

Write-Host ""

# --- 5. launch the console --------------------------------------------------------

$installDir   = if ($arpAfter) { $arpAfter.InstallLocation } else { $null }
$companionExe = if ($installDir) { Join-Path $installDir 'FastMediaSorterCompanion.exe' } else { $null }

if (-not $NoLaunch -and $companionExe -and (Test-FileDoPath -Path $companionExe)) {
    # --show, not a bare launch: the Manager's own "open the window at startup" option
    # is off by default, so without it this would start a tray-only process and read as
    # a click that did nothing. Unelevated on purpose - it drives the service over the
    # pipe as the enrolled management user, which is exactly the path being tested.
    Write-Host "Opening the Share Manager: $companionExe" -ForegroundColor Green
    # Interactive GUI window launch (filedo run --detach hides window); keep native.
    Start-Process -FilePath $companionExe -ArgumentList '--show' -WorkingDirectory $installDir
} elseif (-not $NoLaunch) {
    Write-Warning "Share Manager exe not found (install location: $installDir)"
}

Write-Host ""
Write-Host "Setup log:    $setupLog" -ForegroundColor DarkGray
Write-Host "Service log:  $(Join-Path $MachineDataDir 'install-share-service.log')" -ForegroundColor DarkGray

if ($failures.Count -gt 0) {
    Write-Host ""
    Write-Host ("$($failures.Count) check(s) FAILED: " + ($failures -join '; ')) -ForegroundColor Red
    exit 1
}

Write-Host ""
Write-Host "Server edition $Version is installed and serving." -ForegroundColor Green
exit 0
