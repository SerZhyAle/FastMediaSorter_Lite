<#
.SYNOPSIS
    FMS_Win joint evidence kit for ANYWHERE-ACCESS §9 rung 2 (FMSWIN-0692).

.DESCRIPTION
    Coordinates a throw-away Media Exchange Server, an FMS_Win second consumer, a disposable
    member share and guest grant, a third-party SFTP client (WinSCP or OpenSSH with strict
    host-key pinning) against the producer publicPort, deterministic wire-tap redaction with
    a canary leak guard, provenance/registry-line emission, and clean teardown.

    Modes:
      -SelfTest    Runs all unit checks (FMSSFTP1/2 + amendment K, redaction leak guard,
                   SFTP command planning & pin check, CRLF/LF-preserving registry updater,
                   -WriteRegistry refusal guard) plus a real loopback run against
                   exchange-server/fms-exchange-server.exe in <= 5 seconds. Never mutates
                   the contracts catalog or user settings.
      Paired live  Starts the throw-away Go server, prints/exports bootstrap parameters for
                   the Android phone producer (FMS_A), waits for its sftp-share publication,
                   runs member resourceId tunnel, outsider shareId tunnel, plain-TCP
                   tls-required probe, disposable guest grant round-trip, and third-party
                   SFTP client check on publicPort, emits redacted vectors, and tears down.

.NOTES
    Exit codes (CHECK-VERDICT): 0 PASS, 1 FAIL, 2 COULD NOT VERIFY.
    The last line is `AnywhereAccessRung2Kit: <WORD> (..)`.
#>
[CmdletBinding()]
param(
    [switch]$SelfTest,
    [string]$ServerExe = '',
    [string]$ListenHost = '127.0.0.1',
    [int]$ListenPort = 0,
    [string]$EndpointHost = '',
    [string]$PortRange = '',
    [string]$Login = 'rung2-member',
    [string]$GuestLogin = 'rung2-guest',
    [string]$BootstrapFile = '',
    [string]$ProducerInfoFile = '',
    [int]$WaitSeconds = 180,
    [ValidateSet('Auto', 'WinSCP', 'OpenSSH')][string]$SftpClientKind = 'Auto',
    [string]$SftpClientPath = '',
    [string]$OutDir = '',
    [switch]$WriteRegistry,
    [string]$CatalogRoot = '',
    [switch]$UpdateAndroidRow,
    [switch]$KeepWorkDir
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $repoRoot 'scripts\lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\Rung2EvidenceLib.ps1')

$check = 'AnywhereAccessRung2Kit'

function Stop-ExchangeServerProcess {
    param(
        [string]$ExePath,
        [string]$ConfigPath,
        $Proc
    )
    if ($null -eq $Proc) { return }
    try {
        if (-not $Proc.HasExited) {
            if ($ExePath -and $ConfigPath -and (Test-Path -LiteralPath $ConfigPath)) {
                try { & $ExePath stop --config $ConfigPath 2>$null | Out-Null } catch {}
            }
            if (-not $Proc.WaitForExit(3000)) {
                try { $Proc.Kill() } catch {}
                try { $Proc.WaitForExit(3000) | Out-Null } catch {}
            }
        }
    } catch {}
}

$script:serverProc = $null
$script:resolvedServerExe = ''
$script:configPath = ''
$script:workDir = ''
$script:bootstrapCreated = $false

trap {
    Stop-ExchangeServerProcess -ExePath $script:resolvedServerExe -ConfigPath $script:configPath -Proc $script:serverProc
    if ($script:bootstrapCreated -and $BootstrapFile -and (Test-Path -LiteralPath $BootstrapFile)) {
        try { Remove-FileDoItem -Path $BootstrapFile -Permanent -IgnoreErrors } catch {}
    }
    if (-not $KeepWorkDir -and $script:workDir -and (Test-Path -LiteralPath $script:workDir)) {
        try { Remove-FileDoItem -Path $script:workDir -Permanent -IgnoreErrors } catch {}
    }
    Write-Host "  $($_.Exception.Message)"
    Write-Host "  at $($_.InvocationInfo.ScriptName):$($_.InvocationInfo.ScriptLineNumber): $($_.InvocationInfo.Line.Trim())" -ForegroundColor DarkGray
    Exit-Verdict $check 2 'the harness itself failed'
}

if ($SelfTest -and $WriteRegistry) {
    Write-Subject $check "refusal check; $(Get-TreeLabel $repoRoot)"
    Exit-Verdict $check 1 '-WriteRegistry is refused in -SelfTest mode'
}

function Get-FreeTcpPort {
    $l = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $l.Start()
    $p = ([Net.IPEndPoint]$l.LocalEndpoint).Port
    $l.Stop()
    return $p
}

function Get-FmsWinVersionString {
    param([string]$Root)
    $exe = Join-Path $Root 'bin\Release\FastMediaSorter_LITE.exe'
    if (Test-Path -LiteralPath $exe -PathType Leaf) {
        $v = (Get-Item -LiteralPath $exe).VersionInfo.FileVersion
        if ($v) { return $v }
    }
    return 'dev'
}

function Resolve-ServerExecutable {
    param([string]$Root, [string]$Explicit, [switch]$AllowBuild)
    if ($Explicit) {
        if (-not (Test-Path -LiteralPath $Explicit -PathType Leaf)) { return '' }
        return $Explicit
    }
    $bundled = Join-Path $Root 'exchange-server\fms-exchange-server.exe'
    if (Test-Path -LiteralPath $bundled -PathType Leaf) {
        return $bundled
    }
    if ($AllowBuild) {
        $buildScript = Join-Path $Root 'exchange-server\build.ps1'
        if (Test-Path -LiteralPath $buildScript -PathType Leaf) {
            $tmpOut = Join-Path $script:workDir 'server-bin'
            New-Item -ItemType Directory -Force -Path $tmpOut | Out-Null
            & $buildScript -OutDir $tmpOut -Version (Get-Date -Format 'yy.M.d.HHmm') | Out-Null
            $built = Join-Path $tmpOut 'fms-exchange-server.exe'
            if ($LASTEXITCODE -eq 0 -and (Test-Path -LiteralPath $built -PathType Leaf)) {
                return $built
            }
        }
    }
    return ''
}

function Start-ThrowAwayExchangeServer {
    param(
        [Parameter(Mandatory)][string]$ServerExePath,
        [Parameter(Mandatory)][string]$WorkDir,
        [Parameter(Mandatory)][string]$BindHost,
        [int]$BindPort,
        [string]$PubEndpointHost,
        [string]$RangeSpec,
        [Parameter(Mandatory)][string]$MemberLogin,
        [Parameter(Mandatory)][string]$GuestAcctLogin
    )
    if ($BindPort -le 0) {
        $BindPort = Get-FreeTcpPort
    }
    if (-not $RangeSpec) {
        $basePort = Get-FreeTcpPort
        if ($basePort -eq $BindPort -or ($basePort -ge $BindPort -and $basePort -le $BindPort + 9)) {
            $basePort = Get-FreeTcpPort
        }
        $RangeSpec = '{0}-{1}' -f $basePort, ($basePort + 9)
    }
    if (-not $PubEndpointHost) {
        $PubEndpointHost = '203.0.113.5'
    }

    $dataDir = Join-Path $WorkDir 'exchange-data'
    New-Item -ItemType Directory -Force -Path $dataDir | Out-Null
    $cfgPath = Join-Path $dataDir 'exchange.json'
    $script:configPath = $cfgPath

    $listenAddr = "${BindHost}:${BindPort}"
    $publicEndpoint = "${PubEndpointHost}:${BindPort}"

    $null = & $ServerExePath account add rung2-boot --generate --config $cfgPath 2>&1
    if ($LASTEXITCODE -ne 0) { throw "account add rung2-boot failed (exit $LASTEXITCODE)" }

    foreach ($step in @(
        @('set-listen', $listenAddr),
        @('set-port-range', $RangeSpec),
        @('set-endpoint', $publicEndpoint)
    )) {
        $null = & $ServerExePath $step[0] $step[1] --config $cfgPath 2>&1
        if ($LASTEXITCODE -ne 0) { throw "$($step[0]) failed (exit $LASTEXITCODE)" }
    }

    $serveOut = Join-Path $WorkDir 'serve.out.log'
    $serveErr = Join-Path $WorkDir 'serve.err.log'
    $proc = Start-Process -FilePath $ServerExePath -ArgumentList ('serve --config "{0}"' -f $cfgPath) `
        -RedirectStandardOutput $serveOut -RedirectStandardError $serveErr -PassThru -WindowStyle Hidden
    $script:serverProc = $proc

    $dialHost = if ($BindHost -eq '0.0.0.0' -or $BindHost -eq '::') { '127.0.0.1' } else { $BindHost }
    $ready = $false
    $deadline = [DateTime]::UtcNow.AddSeconds(10)
    while ([DateTime]::UtcNow -lt $deadline -and -not $proc.HasExited) {
        $probeTcp = $null
        try {
            $probeTcp = New-Object System.Net.Sockets.TcpClient
            $ar = $probeTcp.BeginConnect($dialHost, $BindPort, $null, $null)
            if ($ar.AsyncWaitHandle.WaitOne(40) -and $probeTcp.Connected) {
                $probeTcp.EndConnect($ar)
                $ready = $true
                break
            }
        } catch {
        } finally {
            if ($null -ne $probeTcp) { try { $probeTcp.Dispose() } catch {} }
        }
        [System.Threading.Thread]::Sleep(30)
    }
    if (-not $ready) {
        $tail = @((Get-Content -LiteralPath $serveErr -ErrorAction SilentlyContinue) + (Get-Content -LiteralPath $serveOut -ErrorAction SilentlyContinue)) |
            Select-Object -Last 5
        throw "fms-exchange-server did not listen on $listenAddr ($($tail -join ' | '))"
    }

    $memberOut = @(& $ServerExePath account add $MemberLogin --generate --config $cfgPath 2>$null | Where-Object { $_ })
    if ($LASTEXITCODE -ne 0 -or $memberOut.Count -eq 0) { throw "account add $MemberLogin failed" }
    $memberPw = [string]$memberOut[0]

    $guestOut = @(& $ServerExePath account add $GuestAcctLogin --kind guest --generate --config $cfgPath 2>$null | Where-Object { $_ })
    if ($LASTEXITCODE -ne 0 -or $guestOut.Count -eq 0) { throw "account add $GuestAcctLogin failed" }
    $guestPw = [string]$guestOut[0]

    $inspect = (& $ServerExePath inspect --config $cfgPath 2>$null | ConvertFrom-Json)
    if (-not $inspect.fingerprint) { throw 'inspect returned no TLS fingerprint' }

    $connStr = (@(& $ServerExePath connection-string --name 'Rung2 Kit' --login $MemberLogin --config $cfgPath 2>$null) | Select-Object -First 1)
    if ($LASTEXITCODE -ne 0 -or -not "$connStr".StartsWith('FMSEXCH1:')) {
        throw "connection-string failed (exit $LASTEXITCODE)"
    }

    return [pscustomobject]@{
        ConfigPath       = $cfgPath
        DataDir          = $dataDir
        BindHost         = $BindHost
        DialHost         = $dialHost
        Port             = $BindPort
        PortRange        = $RangeSpec
        PublicEndpoint   = $publicEndpoint
        Fingerprint      = [string]$inspect.fingerprint
        ConnectionString = [string]$connStr
        MemberLogin      = $MemberLogin
        MemberPassword   = $memberPw
        GuestLogin       = $GuestAcctLogin
        GuestPassword    = $guestPw
        ServerVersion    = ((& $ServerExePath version 2>$null) | Select-Object -First 1).Trim()
        Process          = $proc
    }
}

function Invoke-SelfTestSuite {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    Write-Subject $check "unit checks + loopback rung 2 wire/grant/publicPort proof against fms-exchange-server.exe; $(Get-TreeLabel $repoRoot)"

    # --- 1. Unit checks: FMSSFTP1 / FMSSFTP2 / Amendment K ---
    $c1 = Test-FmsSftpCode 'FMSSFTP1:h=192.168.1.10&p=2222&u=phone&pw=secret123&fp=SHA256%3A47DEQpj8HBSa%2B%2FTImW%2B5JCeuQeRkm5NMpJWZG3hSuFU'
    if (-not $c1.Valid -or $c1.Version -ne 1 -or -not $c1.HasPassword) { throw "FMSSFTP1 parse failed: $($c1.Error)" }

    $sid = New-ExchangeBase64UrlId
    $c2 = Test-FmsSftpCode "FMSSFTP2:h=192.168.1.10&p=2222&u=phone&pw=secret123&fp=SHA256%3A47DEQpj8HBSa%2B%2FTImW%2B5JCeuQeRkm5NMpJWZG3hSuFU&x=203.0.113.5%3A22022&sid=$sid&drv=1"
    if (-not $c2.Valid -or $c2.Version -ne 2 -or -not $c2.Drive -or $c2.ShareId -ne $sid) { throw "FMSSFTP2 parse failed: $($c2.Error)" }

    $cLink = Test-FmsSftpCode "FMSSFTP2:h=192.168.1.10&p=2222&u=guestlink1&fp=SHA256%3A47DEQpj8HBSa%2B%2FTImW%2B5JCeuQeRkm5NMpJWZG3hSuFU&x=203.0.113.5%3A22022&sid=$sid" -RequireOutwardLink
    if (-not $cLink.Valid -or -not $cLink.IsOutwardLink -or $cLink.HasPassword) { throw "Amendment K outward link validation failed: $($cLink.Error)" }

    $cLinkWithPw = Test-FmsSftpCode "FMSSFTP2:h=192.168.1.10&p=2222&u=guestlink1&pw=mustnotbehere&fp=SHA256%3A47DEQpj8HBSa%2B%2FTImW%2B5JCeuQeRkm5NMpJWZG3hSuFU&x=203.0.113.5%3A22022&sid=$sid" -RequireOutwardLink
    if ($cLinkWithPw.Valid) { throw 'Outward link with pw must be refused' }

    $cBadPair = Test-FmsSftpCode 'FMSSFTP2:h=192.168.1.10&p=2222&u=phone&fp=SHA256%3A47DEQpj8HBSa%2B%2FTImW%2B5JCeuQeRkm5NMpJWZG3hSuFU&x=203.0.113.5%3A22022'
    if ($cBadPair.Valid) { throw 'FMSSFTP2 with x but no sid must be refused' }

    $cBadPct = Test-FmsSftpCode 'FMSSFTP1:h=192.168.1.10&p=2222&u=bad%ZZ&fp=SHA256%3A47DEQpj8HBSa%2B%2FTImW%2B5JCeuQeRkm5NMpJWZG3hSuFU'
    if ($cBadPct.Valid) { throw 'Malformed percent escape must be refused' }

    $cV3 = Test-FmsSftpCode 'FMSSFTP3:h=192.168.1.10&p=2222&u=phone&fp=SHA256%3A47DEQpj8HBSa%2B%2FTImW%2B5JCeuQeRkm5NMpJWZG3hSuFU'
    if ($cV3.Valid -or $cV3.Error -notmatch 'ANYWHERE-ACCESS') { throw 'FMSSFTP3 must be refused naming ANYWHERE-ACCESS' }

    # --- 2. Unit check: Redaction & canary leak guard ---
    $canaryPw = 'CanaryPass!98765'
    $canaryTok = 'CanaryDeviceToken_abcdefghijklmnopqrstuvwxyz012'
    $canaryIp = '10.99.88.77'
    $canaryFp = 'SHA256:CanaryFingerprint0000000000000000000000000'
    $canarySid = 'CanaryShareId00000000A'
    $rawSteps = @(
        @{
            stream    = 'ctrl'
            direction = 'client->server'
            type      = 'enroll'
            json      = (@{ schemaVersion = 2; type = 'enroll'; login = 'alice'; password = $canaryPw; deviceId = 'dev1' } | ConvertTo-Json -Compress)
        },
        @{
            stream    = 'ctrl'
            direction = 'server->client'
            type      = 'enrolled'
            json      = (@{ schemaVersion = 2; type = 'enrolled'; deviceToken = $canaryTok } | ConvertTo-Json -Compress)
        },
        @{
            stream    = 'ctrl'
            direction = 'client->server'
            type      = 'publish'
            json      = (@{ schemaVersion = 2; type = 'publish'; resource = @{ resourceId = 'res1'; shareId = $canarySid; access = "FMSSFTP2:h=$canaryIp&p=2222&u=u&pw=$canaryPw&fp=$([Uri]::EscapeDataString($canaryFp))&x=127.0.0.1%3A22022&sid=$canarySid" } } | ConvertTo-Json -Compress -Depth 6)
        }
    )
    $secretMap = @{
        $canaryPw  = '<REDACTED_PASSWORD>'
        $canaryTok = '<REDACTED_TOKEN>'
        $canaryIp  = '203.0.113.10'
        $canaryFp  = 'SHA256:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA'
        $canarySid = 'AAAAAAAAAAAAAAAAAAAAAA'
    }
    $redactedDoc = ConvertTo-RedactedRung2Vectors -RawSteps $rawSteps -SecretMap $secretMap -Metadata @{ mode = 'unit-test' }
    $redactedJsonAll = $redactedDoc | ConvertTo-Json -Depth 32
    foreach ($canary in @($canaryPw, $canaryTok, $canaryIp, $canaryFp, $canarySid)) {
        if ($redactedJsonAll.Contains($canary)) { throw "Redaction canary '$canary' survived" }
    }
    # Verify hex matches redacted JSON length + UTF-8 bytes
    $step0HexBytes = [Convert]::FromHexString([string]$redactedDoc.steps[0].hex)
    $step0Decoded = [System.Text.Encoding]::UTF8.GetString($step0HexBytes, 4, $step0HexBytes.Length - 4)
    if ($step0Decoded -ne [string]$redactedDoc.steps[0].json) { throw 'Redacted hex does not match redacted JSON bytes' }

    # --- 3. Unit check: Third-party SFTP planning + host-key pin check ---
    $script:workDir = Join-Path ([IO.Path]::GetTempPath()) ('fms-rung2-selftest-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    New-Item -ItemType Directory -Force -Path $script:workDir | Out-Null

    $fakeOpenSsh = [pscustomobject]@{ Kind = 'OpenSSH'; ExePath = 'sftp.exe'; Version = 'OpenSSH_9.5'; SshKeygenPath = 'ssh-keygen.exe' }
    $planSsh = New-ThirdPartySftpPlan -ClientInfo $fakeOpenSsh -ServerHost '127.0.0.1' -Port 22050 -Username 'u1' -ExpectedFingerprint 'SHA256:47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU' -WorkDir $script:workDir
    if (($planSsh.Args -join ' ') -match 'CanaryPass|phonesecret|FMS_RUNG2_SFTP_PW') { throw 'OpenSSH args must not contain secret password' }
    $fakeWinScp = [pscustomobject]@{ Kind = 'WinSCP'; ExePath = 'WinSCP.com'; Version = '6.3'; SshKeygenPath = '' }
    $planWin = New-ThirdPartySftpPlan -ClientInfo $fakeWinScp -ServerHost '127.0.0.1' -Port 22050 -Username 'u1' -ExpectedFingerprint 'SHA256:47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU' -WorkDir $script:workDir
    if ($planWin.ScriptText -notmatch '-hostkey="SHA256:47DEQpj8HBSa\+/TImW\+5JCeuQeRkm5NMpJWZG3hSuFU="') { throw 'WinSCP plan missing -hostkey pin' }

    # --- 4. Unit check: Registry updater CRLF/LF preservation + -SelfTest refusal ---
    foreach ($nlKind in @('LF', 'CRLF')) {
        $nl = if ($nlKind -eq 'CRLF') { "`r`n" } else { "`n" }
        $regFixture = Join-Path $script:workDir "reg-$nlKind.md"
        $fixtureLines = @(
            '| Contract | Product | Role | Status | Version | Date | Notes |'
            '| --- | --- | --- | --- | --- | --- | --- |'
            '| `ANYWHERE-ACCESS` | fms-lite | P/C | partial 1.0 | 1.0 | 2026-11-26 | Existing note. |'
        )
        [IO.File]::WriteAllText($regFixture, ($fixtureLines -join $nl) + $nl, [System.Text.UTF8Encoding]::new($false))
        $null = Update-ContractRegistryFile -RegistryPath $regFixture -ProductPrefix 'fms-lite' -ContractId 'ANYWHERE-ACCESS' -EvidenceNote '2026-12-10 (FMSWIN-0692): Rung 2 verified.' -NewDate '2026-12-10'
        $afterText = [IO.File]::ReadAllText($regFixture, [System.Text.UTF8Encoding]::new($false))
        $hasCr = $afterText.Contains("`r`n")
        if (($nlKind -eq 'CRLF') -ne $hasCr) { throw "Registry updater flipped line endings on $nlKind fixture" }
        if (-not $afterText.Contains('Rung 2 verified.') -or -not $afterText.Contains('| 2026-12-10 |')) { throw "Registry updater lost expected fields on $nlKind" }
    }
    $refusedSelfTestWrite = $false
    try {
        $null = Update-ContractRegistryFile -RegistryPath (Join-Path $script:workDir 'reg-LF.md') -ProductPrefix 'fms-lite' -ContractId 'ANYWHERE-ACCESS' -EvidenceNote 'bad' -IsSelfTest
    } catch { $refusedSelfTestWrite = $true }
    if (-not $refusedSelfTestWrite) { throw 'Update-ContractRegistryFile did not refuse -IsSelfTest' }

    # --- 5. Live loopback run against real fms-exchange-server.exe ---
    $srvExe = Resolve-ServerExecutable -Root $repoRoot -Explicit $ServerExe
    if (-not $srvExe) {
        Exit-Verdict $check 2 'exchange-server/fms-exchange-server.exe not found for -SelfTest'
    }
    $script:resolvedServerExe = $srvExe

    $srv = Start-ThrowAwayExchangeServer -ServerExePath $srvExe -WorkDir $script:workDir `
        -BindHost '127.0.0.1' -BindPort 0 -PubEndpointHost '203.0.113.5' -RangeSpec '' `
        -MemberLogin $Login -GuestAcctLogin $GuestLogin

    $transcript = New-Object System.Collections.Generic.List[object]
    $prodDeviceId = New-ExchangeBase64UrlId
    $consDeviceId = New-ExchangeBase64UrlId
    $guestDeviceId = New-ExchangeBase64UrlId
    $shareId = New-ExchangeBase64UrlId
    $resourceId = New-ExchangeBase64UrlId

    function Complete-SelfTestProducerAttach {
        param(
            $ProdCtrl,
            [string]$SrvHost,
            [int]$SrvPort,
            [string]$Fp,
            [string]$ProdDevId,
            [string]$ProdTok,
            $Transcript
        )
        $openMsg = Read-ExchangeFrameUntilType -Conn $ProdCtrl -ExpectedTypes @('open') -TimeoutMs 3000 -Transcript $Transcript -StreamId 'producer-control'
        $pData = Connect-ExchangeTlsStream -ServerHost $SrvHost -Port $SrvPort -ExpectedFingerprint $Fp -TimeoutMs 3000
        $null = Send-ExchangeFrame -Conn $pData -Envelope @{
            type           = 'hello'
            deviceId       = $ProdDevId
            deviceToken    = $ProdTok
            productVersion = 'test-producer'
        } -Transcript $Transcript -StreamId 'producer-attach'
        $w = Read-ExchangeFrame -Conn $pData -TimeoutMs 3000 -Transcript $Transcript -StreamId 'producer-attach'
        if ($w.type -ne 'welcome') { Close-ExchangeConnection $pData; throw "attach hello failed: $($w.type)" }
        $null = Send-ExchangeFrame -Conn $pData -Envelope @{
            type     = 'attach'
            tunnelId = [string]$openMsg.tunnelId
        } -Transcript $Transcript -StreamId 'producer-attach'
        $banner = [System.Text.Encoding]::ASCII.GetBytes("SSH-2.0-FMS_Rung2_SelfTest`r`n")
        $pData.Stream.Write($banner, 0, $banner.Length)
        $pData.Stream.Flush()
        return $pData
    }

    $prodCtrl = $null
    $consCtrl = $null
    $consHello = $null
    $guestCtrl = $null
    $prodToken = ''
    $consToken = ''
    $guestToken = ''

    try {
        $winVer = Get-FmsWinVersionString -Root $repoRoot

        # 5a. Simulated producer enroll + subscribe + publish (with publicPort: 0, shareId, FMSSFTP2 access)
        $prodCtrl = Connect-ExchangeTlsStream -ServerHost $srv.DialHost -Port $srv.Port -ExpectedFingerprint $srv.Fingerprint -TimeoutMs 3000
        $null = Send-ExchangeFrame -Conn $prodCtrl -Envelope @{
            type             = 'enroll'
            login            = $srv.MemberLogin
            password         = $srv.MemberPassword
            deviceId         = $prodDeviceId
            deviceName       = 'SelfTest Phone Producer'
            product          = 'fms-android'
            productVersion   = 'test-producer'
            platform         = 'android'
            roles            = @('resource-producer')
            keepaliveSeconds = 30
        } -Transcript $transcript -StreamId 'producer-control'
        $prodEn = Read-ExchangeFrame -Conn $prodCtrl -TimeoutMs 3000 -Transcript $transcript -StreamId 'producer-control'
        if ($prodEn.type -ne 'enrolled') { throw "producer enroll failed: $($prodEn.type)" }
        $prodToken = [string]$prodEn.deviceToken

        $null = Send-ExchangeFrame -Conn $prodCtrl -Envelope @{ type = 'subscribe' } -Transcript $transcript -StreamId 'producer-control'
        $code = "FMSSFTP2:h=10.55.66.77&p=2222&u=phoneuser&pw=phonesecret&fp=SHA256%3A47DEQpj8HBSa%2B%2FTImW%2B5JCeuQeRkm5NMpJWZG3hSuFU&x=203.0.113.5%3A$($srv.Port)&sid=$shareId"
        $null = Send-ExchangeFrame -Conn $prodCtrl -Envelope @{
            type     = 'publish'
            resource = @{
                resourceId = $resourceId
                deviceId   = $prodDeviceId
                kind       = 'sftp-share'
                name       = 'Rung2 SelfTest Share'
                shareId    = $shareId
                publicPort = 0
                access     = @{ descriptor = $code; root = '/' }
            }
        } -Transcript $transcript -StreamId 'producer-control'
        $pubMsg = Read-ExchangeFrameUntilType -Conn $prodCtrl -ExpectedTypes @('published', 'refused') -TimeoutMs 3000 -Transcript $transcript -StreamId 'producer-control'
        if ($pubMsg.type -ne 'published' -or -not $pubMsg.publicPort) { throw "producer publish failed: $($pubMsg.type)" }
        $grantedPublicPort = [int]$pubMsg.publicPort

        # 5b. FMS_Win second consumer enroll + subscribe + list
        $consCtrl = Connect-ExchangeTlsStream -ServerHost $srv.DialHost -Port $srv.Port -ExpectedFingerprint $srv.Fingerprint -TimeoutMs 3000
        $null = Send-ExchangeFrame -Conn $consCtrl -Envelope @{
            type             = 'enroll'
            login            = $srv.MemberLogin
            password         = $srv.MemberPassword
            deviceId         = $consDeviceId
            deviceName       = 'FMS_Win SelfTest Consumer'
            product          = 'fms-windows'
            productVersion   = $winVer
            platform         = 'windows'
            roles            = @('resource-consumer')
            keepaliveSeconds = 30
        } -Transcript $transcript -StreamId 'consumer-control'
        $consEn = Read-ExchangeFrame -Conn $consCtrl -TimeoutMs 3000 -Transcript $transcript -StreamId 'consumer-control'
        if ($consEn.type -ne 'enrolled') { throw "consumer enroll failed: $($consEn.type)" }
        $consToken = [string]$consEn.deviceToken

        $null = Send-ExchangeFrame -Conn $consCtrl -Envelope @{ type = 'subscribe' } -Transcript $transcript -StreamId 'consumer-control'
        $null = Send-ExchangeFrame -Conn $consCtrl -Envelope @{ type = 'list' } -Transcript $transcript -StreamId 'consumer-control'
        $dirMsg = Read-ExchangeFrameUntilType -Conn $consCtrl -ExpectedTypes @('directory') -TimeoutMs 3000 -Transcript $transcript -StreamId 'consumer-control'
        $resMatch = @($dirMsg.resources | Where-Object { $_.resourceId -eq $resourceId })
        if ($resMatch.Count -ne 1 -or [int]$resMatch[0].publicPort -ne $grantedPublicPort) {
            throw "directory did not expose published resource with publicPort $grantedPublicPort"
        }

        $bannerBuf = New-Object byte[] 26

        # 5c. Member hello + connect {resourceId} -> attach -> SSH banner
        $consHello = Connect-ExchangeTlsStream -ServerHost $srv.DialHost -Port $srv.Port -ExpectedFingerprint $srv.Fingerprint -TimeoutMs 3000
        $null = Send-ExchangeFrame -Conn $consHello -Envelope @{
            type           = 'hello'
            deviceId       = $consDeviceId
            deviceToken    = $consToken
            productVersion = $winVer
        } -Transcript $transcript -StreamId 'consumer-tunnel-resource'
        $wel = Read-ExchangeFrame -Conn $consHello -TimeoutMs 3000 -Transcript $transcript -StreamId 'consumer-tunnel-resource'
        if ($wel.type -ne 'welcome') { throw "consumer hello failed: $($wel.type)" }
        $null = Send-ExchangeFrame -Conn $consHello -Envelope @{ type = 'connect'; resourceId = $resourceId } -Transcript $transcript -StreamId 'consumer-tunnel-resource'
        $pData1 = Complete-SelfTestProducerAttach -ProdCtrl $prodCtrl -SrvHost $srv.DialHost -SrvPort $srv.Port -Fp $srv.Fingerprint -ProdDevId $prodDeviceId -ProdTok $prodToken -Transcript $transcript
        try {
            $connRes = Read-ExchangeFrame -Conn $consHello -TimeoutMs 3000 -Transcript $transcript -StreamId 'consumer-tunnel-resource'
            if ($connRes.type -ne 'connected') { throw "connect resourceId failed: $($connRes.type)" }
            $consHello.Stream.ReadTimeout = 3000
            $bn = $consHello.Stream.Read($bannerBuf, 0, $bannerBuf.Length)
            $bannerStr = [System.Text.Encoding]::ASCII.GetString($bannerBuf, 0, $bn)
            if (-not $bannerStr.StartsWith('SSH-2.0-FMS_Rung2_SelfTest')) { throw "Unexpected resourceId tunnel banner: '$bannerStr'" }
        } finally {
            Close-ExchangeConnection $pData1
            Close-ExchangeConnection $consHello
            $consHello = $null
        }

        # 5d. Outsider TLS connect {shareId} -> attach -> SSH banner
        $outConn = Connect-ExchangeTlsStream -ServerHost $srv.DialHost -Port $srv.Port -ExpectedFingerprint $srv.Fingerprint -TimeoutMs 3000
        $pData2 = $null
        try {
            $null = Send-ExchangeFrame -Conn $outConn -Envelope @{ type = 'connect'; shareId = $shareId } -Transcript $transcript -StreamId 'outsider-tunnel-share'
            $pData2 = Complete-SelfTestProducerAttach -ProdCtrl $prodCtrl -SrvHost $srv.DialHost -SrvPort $srv.Port -Fp $srv.Fingerprint -ProdDevId $prodDeviceId -ProdTok $prodToken -Transcript $transcript
            $connSh = Read-ExchangeFrame -Conn $outConn -TimeoutMs 3000 -Transcript $transcript -StreamId 'outsider-tunnel-share'
            if ($connSh.type -ne 'connected') { throw "outsider connect shareId failed: $($connSh.type)" }
            $outConn.Stream.ReadTimeout = 3000
            $bn2 = $outConn.Stream.Read($bannerBuf, 0, $bannerBuf.Length)
            $bannerStr2 = [System.Text.Encoding]::ASCII.GetString($bannerBuf, 0, $bn2)
            if (-not $bannerStr2.StartsWith('SSH-2.0-FMS_Rung2_SelfTest')) { throw "Unexpected shareId tunnel banner: '$bannerStr2'" }
        } finally {
            Close-ExchangeConnection $pData2
            Close-ExchangeConnection $outConn
        }

        # 5e. Plain TCP connect {shareId} -> refused {reason: "tls-required"} (amendment I)
        $plainProbe = Invoke-PlainTcpConnectProbe -ServerHost $srv.DialHost -Port $srv.Port -ShareId $shareId -Transcript $transcript -StreamId 'plain-tcp-probe'
        if (-not $plainProbe.Passed) { throw "Plain TCP probe expected refused/tls-required, got $($plainProbe.Type)/$($plainProbe.Reason)" }

        # 5f. Guest enroll -> refused before grant -> grant add -> guest connect succeeds -> grant remove
        $guestCtrl = Connect-ExchangeTlsStream -ServerHost $srv.DialHost -Port $srv.Port -ExpectedFingerprint $srv.Fingerprint -TimeoutMs 3000
        $null = Send-ExchangeFrame -Conn $guestCtrl -Envelope @{
            type             = 'enroll'
            login            = $srv.GuestLogin
            password         = $srv.GuestPassword
            deviceId         = $guestDeviceId
            deviceName       = 'FMS_Win SelfTest Guest'
            product          = 'fms-windows'
            productVersion   = $winVer
            platform         = 'windows'
            roles            = @('resource-consumer')
            keepaliveSeconds = 30
        } -Transcript $transcript -StreamId 'guest-control'
        $gEn = Read-ExchangeFrame -Conn $guestCtrl -TimeoutMs 3000 -Transcript $transcript -StreamId 'guest-control'
        if ($gEn.type -ne 'enrolled') { throw "guest enroll failed: $($gEn.type)" }
        $guestToken = [string]$gEn.deviceToken

        $gTry1 = Connect-ExchangeTlsStream -ServerHost $srv.DialHost -Port $srv.Port -ExpectedFingerprint $srv.Fingerprint -TimeoutMs 3000
        try {
            $null = Send-ExchangeFrame -Conn $gTry1 -Envelope @{ type = 'hello'; deviceId = $guestDeviceId; deviceToken = $guestToken; productVersion = $winVer } -Transcript $transcript -StreamId 'guest-before-grant'
            $null = Read-ExchangeFrame -Conn $gTry1 -TimeoutMs 3000 -Transcript $transcript -StreamId 'guest-before-grant'
            $null = Send-ExchangeFrame -Conn $gTry1 -Envelope @{ type = 'connect'; resourceId = $resourceId } -Transcript $transcript -StreamId 'guest-before-grant'
            $gRef = Read-ExchangeFrame -Conn $gTry1 -TimeoutMs 3000 -Transcript $transcript -StreamId 'guest-before-grant'
            if ($gRef.type -ne 'refused' -or $gRef.reason -ne 'unavailable') { throw "Expected guest pre-grant refusal 'unavailable', got $($gRef.type)/$($gRef.reason)" }
        } finally { Close-ExchangeConnection $gTry1 }

        $null = & $srvExe grant add $srv.MemberLogin $srv.GuestLogin $resourceId --kind resource --config $srv.ConfigPath 2>&1
        if ($LASTEXITCODE -ne 0) { throw "grant add failed (exit $LASTEXITCODE)" }

        $gTry2 = Connect-ExchangeTlsStream -ServerHost $srv.DialHost -Port $srv.Port -ExpectedFingerprint $srv.Fingerprint -TimeoutMs 3000
        $pData3 = $null
        try {
            $null = Send-ExchangeFrame -Conn $gTry2 -Envelope @{ type = 'hello'; deviceId = $guestDeviceId; deviceToken = $guestToken; productVersion = $winVer } -Transcript $transcript -StreamId 'guest-after-grant'
            $null = Read-ExchangeFrame -Conn $gTry2 -TimeoutMs 3000 -Transcript $transcript -StreamId 'guest-after-grant'
            $null = Send-ExchangeFrame -Conn $gTry2 -Envelope @{ type = 'connect'; resourceId = $resourceId } -Transcript $transcript -StreamId 'guest-after-grant'
            $pData3 = Complete-SelfTestProducerAttach -ProdCtrl $prodCtrl -SrvHost $srv.DialHost -SrvPort $srv.Port -Fp $srv.Fingerprint -ProdDevId $prodDeviceId -ProdTok $prodToken -Transcript $transcript
            $gOk = Read-ExchangeFrame -Conn $gTry2 -TimeoutMs 3000 -Transcript $transcript -StreamId 'guest-after-grant'
            if ($gOk.type -ne 'connected') { throw "guest connect after grant failed: $($gOk.type)" }
            $gTry2.Stream.ReadTimeout = 3000
            $bn3 = $gTry2.Stream.Read($bannerBuf, 0, $bannerBuf.Length)
            $bannerStr3 = [System.Text.Encoding]::ASCII.GetString($bannerBuf, 0, $bn3)
            if (-not $bannerStr3.StartsWith('SSH-2.0-FMS_Rung2_SelfTest')) { throw "Unexpected guest tunnel banner: '$bannerStr3'" }
        } finally {
            Close-ExchangeConnection $pData3
            Close-ExchangeConnection $gTry2
        }

        $null = & $srvExe grant remove $srv.MemberLogin $srv.GuestLogin $resourceId --config $srv.ConfigPath 2>&1
        if ($LASTEXITCODE -ne 0) { throw "grant remove failed (exit $LASTEXITCODE)" }

        # 5g. Plain-TCP third-party publicPort bridge check
        $pubTcp = New-Object System.Net.Sockets.TcpClient
        $pData4 = $null
        try {
            $arPub = $pubTcp.BeginConnect($srv.DialHost, $grantedPublicPort, $null, $null)
            if (-not $arPub.AsyncWaitHandle.WaitOne(3000)) { throw "publicPort $grantedPublicPort connect timed out" }
            $pubTcp.EndConnect($arPub)
            $pData4 = Complete-SelfTestProducerAttach -ProdCtrl $prodCtrl -SrvHost $srv.DialHost -SrvPort $srv.Port -Fp $srv.Fingerprint -ProdDevId $prodDeviceId -ProdTok $prodToken -Transcript $transcript
            $pubStream = $pubTcp.GetStream()
            $pubStream.ReadTimeout = 3000
            $bn4 = $pubStream.Read($bannerBuf, 0, $bannerBuf.Length)
            $bannerStr4 = [System.Text.Encoding]::ASCII.GetString($bannerBuf, 0, $bn4)
            if (-not $bannerStr4.StartsWith('SSH-2.0-FMS_Rung2_SelfTest')) { throw "Unexpected publicPort banner: '$bannerStr4'" }
        } finally {
            Close-ExchangeConnection $pData4
            try { $pubTcp.Dispose() } catch {}
        }

        # 5h. Cleanup frames: unpublish + revoke producer/guest/consumer + bye
        $null = Send-ExchangeFrame -Conn $prodCtrl -Envelope @{ type = 'unpublish'; resourceId = $resourceId } -Transcript $transcript -StreamId 'producer-control'
        $null = Send-ExchangeFrame -Conn $prodCtrl -Envelope @{ type = 'revoke'; deviceId = $prodDeviceId } -Transcript $transcript -StreamId 'producer-control'
        $null = Send-ExchangeFrame -Conn $prodCtrl -Envelope @{ type = 'bye' } -Transcript $transcript -StreamId 'producer-control'
        $null = Send-ExchangeFrame -Conn $guestCtrl -Envelope @{ type = 'revoke'; deviceId = $guestDeviceId } -Transcript $transcript -StreamId 'guest-control'
        $null = Send-ExchangeFrame -Conn $guestCtrl -Envelope @{ type = 'bye' } -Transcript $transcript -StreamId 'guest-control'
        $null = Send-ExchangeFrame -Conn $consCtrl -Envelope @{ type = 'revoke'; deviceId = $consDeviceId } -Transcript $transcript -StreamId 'consumer-control'
        $null = Send-ExchangeFrame -Conn $consCtrl -Envelope @{ type = 'bye' } -Transcript $transcript -StreamId 'consumer-control'

        # 5i. Redact & emit artifacts into temp out dir
        $outTarget = Join-Path $script:workDir 'out'
        $secretMap = @{
            $srv.MemberPassword = '<REDACTED_PASSWORD>'
            $srv.GuestPassword  = '<REDACTED_PASSWORD>'
            'phonesecret'       = '<REDACTED_PASSWORD>'
            $consToken          = '<REDACTED_DEVICE_TOKEN>'
            $guestToken         = '<REDACTED_DEVICE_TOKEN>'
            $prodToken          = '<REDACTED_DEVICE_TOKEN>'
            $shareId            = 'AAAAAAAAAAAAAAAAAAAAAA'
            $resourceId         = 'BBBBBBBBBBBBBBBBBBBBBB'
            $prodDeviceId       = 'DDDDDDDDDDDDDDDDDDDDDD'
            $consDeviceId       = 'EEEEEEEEEEEEEEEEEEEEEE'
            $guestDeviceId      = 'FFFFFFFFFFFFFFFFFFFFFF'
            $srv.Fingerprint    = 'SHA256:BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB'
            '10.55.66.77'       = '203.0.113.10'
        }
        $meta = @{
            mode            = 'self-test'
            fmsWinVersion   = $winVer
            serverVersion   = $srv.ServerVersion
            producer        = 'simulated-selftest-producer'
            sftpClient      = 'plain-tcp-banner-probe'
            publicPortTried = $true
        }
        $vecDoc = ConvertTo-RedactedRung2Vectors -RawSteps $transcript.ToArray() -SecretMap $secretMap -Metadata $meta
        $summary = @{
            date                = (Get-Date -Format 'yyyy-MM-dd')
            timestamp           = (Get-Date -Format 'yyyy-MM-ddTHH:mm:ssK')
            mode                = 'self-test'
            ticket              = 'FMSWIN-0692'
            fmsWinVersion       = $winVer
            serverVersion       = $srv.ServerVersion
            producerDescription = 'simulated loopback producer'
            sftpClientLabel     = 'plain-tcp-banner-probe'
            vectorsRelativePath = 'proposed-vectors/rung2-selftest/joint-vectors-rung2.json'
        }
        $art = Write-Rung2Artifacts -OutDir $outTarget -VectorDocument $vecDoc -Summary $summary
        foreach ($p in @($art.VectorsPath, $art.ProvenancePath, $art.RegistryLinesPath)) {
            if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { throw "Missing emitted artifact: $p" }
        }
        $null = Get-Content -LiteralPath $art.VectorsPath -Raw | ConvertFrom-Json -Depth 32
    } finally {
        Close-ExchangeConnection $consHello
        Close-ExchangeConnection $consCtrl
        Close-ExchangeConnection $guestCtrl
        Close-ExchangeConnection $prodCtrl
        Stop-ExchangeServerProcess -ExePath $srvExe -ConfigPath $srv.ConfigPath -Proc $srv.Process
        $script:serverProc = $null
        if (-not $KeepWorkDir -and (Test-Path -LiteralPath $script:workDir)) {
            Remove-FileDoItem -Path $script:workDir -Permanent
        }
    }

    if (Test-Path -LiteralPath $script:workDir) { throw "Cleanup failed: $($script:workDir) still exists" }
    $sw.Stop()
    $elapsed = [Math]::Round($sw.Elapsed.TotalSeconds, 2)
    Exit-Verdict $check 0 "unit checks + loopback rung 2 wire/grant/publicPort/redaction/teardown passed in ${elapsed}s ($($transcript.Count) frames)"
}

function Invoke-PairedLiveRun {
    Write-Subject $check "paired ANYWHERE-ACCESS §9 rung 2 run (FMS_Win + phone producer); $(Get-TreeLabel $repoRoot)"

    $script:workDir = Join-Path ([IO.Path]::GetTempPath()) ('fms-rung2-live-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    New-Item -ItemType Directory -Force -Path $script:workDir | Out-Null

    $srvExe = Resolve-ServerExecutable -Root $repoRoot -Explicit $ServerExe -AllowBuild
    if (-not $srvExe) {
        Exit-Verdict $check 2 'fms-exchange-server.exe not found and could not be built'
    }
    $script:resolvedServerExe = $srvExe

    $sftpClient = $null
    try {
        $sftpClient = Resolve-ThirdPartySftpClient -Kind $SftpClientKind -ExplicitPath $SftpClientPath
    } catch {
        Exit-Verdict $check 2 $_.Exception.Message
    }

    if (-not $EndpointHost) {
        $ip = @(Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue |
            Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } |
            Select-Object -First 1)
        if ($ip.Count -eq 1 -and $ip[0].IPAddress) { $EndpointHost = [string]$ip[0].IPAddress }
        else { $EndpointHost = '203.0.113.5' }
    }

    $srv = Start-ThrowAwayExchangeServer -ServerExePath $srvExe -WorkDir $script:workDir `
        -BindHost $ListenHost -BindPort $ListenPort -PubEndpointHost $EndpointHost -RangeSpec $PortRange `
        -MemberLogin $Login -GuestAcctLogin $GuestLogin

    if (-not $OutDir) {
        $OutDir = Join-Path $repoRoot ('temp\FMSWIN-0692\rung2-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
    }

    $winVer = Get-FmsWinVersionString -Root $repoRoot
    $consDeviceId = New-ExchangeBase64UrlId
    $guestDeviceId = New-ExchangeBase64UrlId
    $transcript = New-Object System.Collections.Generic.List[object]

    $consCtrl = $null
    $guestCtrl = $null
    $consToken = ''
    $guestToken = ''
    $grantedResourceId = ''

    try {
        if ($BootstrapFile) {
            $bDir = Split-Path -Parent $BootstrapFile
            if ($bDir -and -not (Test-Path -LiteralPath $bDir)) { New-Item -ItemType Directory -Force -Path $bDir | Out-Null }
            $bootObj = [ordered]@{
                listen           = "$($srv.BindHost):$($srv.Port)"
                publicEndpoint   = $srv.PublicEndpoint
                fingerprint      = $srv.Fingerprint
                connectionString = $srv.ConnectionString
                memberLogin      = $srv.MemberLogin
                memberPassword   = $srv.MemberPassword
                guestLogin       = $srv.GuestLogin
                guestPassword    = $srv.GuestPassword
                portRange        = $srv.PortRange
            }
            [IO.File]::WriteAllText($BootstrapFile, ($bootObj | ConvertTo-Json -Depth 4), [System.Text.UTF8Encoding]::new($false))
            $script:bootstrapCreated = $true
        }

        Write-Host "  Exchange listen=$($srv.BindHost):$($srv.Port) public=$($srv.PublicEndpoint) portRange=$($srv.PortRange)" -ForegroundColor DarkGray
        Write-Host "  TLS pin=$($srv.Fingerprint) member=$($srv.MemberLogin) guest=$($srv.GuestLogin)" -ForegroundColor DarkGray
        Write-Host "  SFTP client=$($sftpClient.Kind) ($($sftpClient.Version))" -ForegroundColor DarkGray

        $consCtrl = Connect-ExchangeTlsStream -ServerHost $srv.DialHost -Port $srv.Port -ExpectedFingerprint $srv.Fingerprint -TimeoutMs 10000
        $null = Send-ExchangeFrame -Conn $consCtrl -Envelope @{
            type             = 'enroll'
            login            = $srv.MemberLogin
            password         = $srv.MemberPassword
            deviceId         = $consDeviceId
            deviceName       = 'FMS_Win Joint Consumer'
            product          = 'fms-windows'
            productVersion   = $winVer
            platform         = 'windows'
            roles            = @('resource-consumer')
            keepaliveSeconds = 30
        } -Transcript $transcript -StreamId 'consumer-control'
        $en = Read-ExchangeFrame -Conn $consCtrl -TimeoutMs 10000 -Transcript $transcript -StreamId 'consumer-control'
        if ($en.type -ne 'enrolled') { throw "Consumer enroll failed: $($en.type)" }
        $consToken = [string]$en.deviceToken
        $null = Send-ExchangeFrame -Conn $consCtrl -Envelope @{ type = 'subscribe' } -Transcript $transcript -StreamId 'consumer-control'

        # Wait for producer sftp-share publication
        $targetRes = $null
        $waitDeadline = [DateTime]::UtcNow.AddSeconds($WaitSeconds)
        while ([DateTime]::UtcNow -lt $waitDeadline) {
            $null = Send-ExchangeFrame -Conn $consCtrl -Envelope @{ type = 'list' } -Transcript $transcript -StreamId 'consumer-control'
            $dir = Read-ExchangeFrameUntilType -Conn $consCtrl -ExpectedTypes @('directory') -TimeoutMs 5000 -Transcript $transcript -StreamId 'consumer-control'
            $matches = @($dir.resources | Where-Object { $_.kind -eq 'sftp-share' -and $_.deviceId -ne $consDeviceId })
            if ($matches.Count -gt 0) {
                $targetRes = $matches[0]
                break
            }
            [System.Threading.Thread]::Sleep(1000)
        }
        if ($null -eq $targetRes) {
            Exit-Verdict $check 2 "no phone sftp-share resource published within ${WaitSeconds}s"
        }

        $resId = [string]$targetRes.resourceId
        $shareId = if ($targetRes.PSObject.Properties['shareId']) { [string]$targetRes.shareId } else { '' }
        $pubPort = if ($targetRes.PSObject.Properties['publicPort']) { [int]$targetRes.publicPort } else { 0 }

        $prodInfo = $null
        if ($ProducerInfoFile -and (Test-Path -LiteralPath $ProducerInfoFile -PathType Leaf)) {
            $prodInfo = Get-Content -LiteralPath $ProducerInfoFile -Raw | ConvertFrom-Json -Depth 12
        }

        $sftpUser = if ($prodInfo -and $prodInfo.PSObject.Properties['sftpUser']) { [string]$prodInfo.sftpUser } else { '' }
        $sftpPass = if ($prodInfo -and $prodInfo.PSObject.Properties['sftpPassword']) { [string]$prodInfo.sftpPassword } else { '' }
        $sftpFp = if ($prodInfo -and $prodInfo.PSObject.Properties['sftpHostKeyFingerprint']) { [string]$prodInfo.sftpHostKeyFingerprint } else { '' }
        $expectedFile = if ($prodInfo -and $prodInfo.PSObject.Properties['expectedFile']) { [string]$prodInfo.expectedFile } else { '' }
        $fmsCode = if ($prodInfo -and $prodInfo.PSObject.Properties['fmssftp2Code']) { [string]$prodInfo.fmssftp2Code } else { '' }
        $publicLinkCode = if ($prodInfo -and $prodInfo.PSObject.Properties['publicLinkCode']) { [string]$prodInfo.publicLinkCode } else { '' }
        $producerVer = if ($prodInfo -and $prodInfo.PSObject.Properties['producerVersion']) { [string]$prodInfo.producerVersion } else { 'unknown' }
        $producerDev = if ($prodInfo -and $prodInfo.PSObject.Properties['producerDevice']) { [string]$prodInfo.producerDevice } else { 'Android producer' }

        if ($fmsCode) {
            $parsedCode = Test-FmsSftpCode $fmsCode
            if (-not $parsedCode.Valid) { throw "Producer fmssftp2Code invalid: $($parsedCode.Error)" }
            if (-not $sftpUser) { $sftpUser = $parsedCode.Username }
            if (-not $sftpFp) { $sftpFp = $parsedCode.Fingerprint }
        }
        if ($publicLinkCode) {
            $parsedLink = Test-FmsSftpCode $publicLinkCode -RequireOutwardLink
            if (-not $parsedLink.Valid) { throw "Producer publicLinkCode invalid: $($parsedLink.Error)" }
        }

        # Member tunnel connect {resourceId}
        $tRes = Connect-ExchangeTlsStream -ServerHost $srv.DialHost -Port $srv.Port -ExpectedFingerprint $srv.Fingerprint -TimeoutMs 10000
        try {
            $null = Send-ExchangeFrame -Conn $tRes -Envelope @{ type = 'hello'; deviceId = $consDeviceId; deviceToken = $consToken; productVersion = $winVer } -Transcript $transcript -StreamId 'consumer-tunnel-resource'
            $w = Read-ExchangeFrame -Conn $tRes -TimeoutMs 10000 -Transcript $transcript -StreamId 'consumer-tunnel-resource'
            if ($w.type -ne 'welcome') { throw "Tunnel hello refused: $($w.type)" }
            $null = Send-ExchangeFrame -Conn $tRes -Envelope @{ type = 'connect'; resourceId = $resId } -Transcript $transcript -StreamId 'consumer-tunnel-resource'
            $cr = Read-ExchangeFrame -Conn $tRes -TimeoutMs 10000 -Transcript $transcript -StreamId 'consumer-tunnel-resource'
            if ($cr.type -ne 'connected') { throw "connect resourceId failed: $($cr.type)" }
        } finally { Close-ExchangeConnection $tRes }

        if ($shareId) {
            $tSh = Connect-ExchangeTlsStream -ServerHost $srv.DialHost -Port $srv.Port -ExpectedFingerprint $srv.Fingerprint -TimeoutMs 10000
            try {
                $null = Send-ExchangeFrame -Conn $tSh -Envelope @{ type = 'connect'; shareId = $shareId } -Transcript $transcript -StreamId 'outsider-tunnel-share'
                $cs = Read-ExchangeFrame -Conn $tSh -TimeoutMs 10000 -Transcript $transcript -StreamId 'outsider-tunnel-share'
                if ($cs.type -ne 'connected') { throw "connect shareId failed: $($cs.type)" }
            } finally { Close-ExchangeConnection $tSh }

            $plain = Invoke-PlainTcpConnectProbe -ServerHost $srv.DialHost -Port $srv.Port -ShareId $shareId -Transcript $transcript -StreamId 'plain-tcp-probe'
            if (-not $plain.Passed) { throw "Plain TCP probe expected tls-required, got $($plain.Type)/$($plain.Reason)" }
        }

        # Guest grant check
        $guestCtrl = Connect-ExchangeTlsStream -ServerHost $srv.DialHost -Port $srv.Port -ExpectedFingerprint $srv.Fingerprint -TimeoutMs 10000
        $null = Send-ExchangeFrame -Conn $guestCtrl -Envelope @{
            type = 'enroll'; login = $srv.GuestLogin; password = $srv.GuestPassword
            deviceId = $guestDeviceId; deviceName = 'FMS_Win Joint Guest'; product = 'fms-windows'
            productVersion = $winVer; platform = 'windows'; roles = @('resource-consumer'); keepaliveSeconds = 30
        } -Transcript $transcript -StreamId 'guest-control'
        $ge = Read-ExchangeFrame -Conn $guestCtrl -TimeoutMs 10000 -Transcript $transcript -StreamId 'guest-control'
        if ($ge.type -ne 'enrolled') { throw "Guest enroll failed: $($ge.type)" }
        $guestToken = [string]$ge.deviceToken

        $null = & $srvExe grant add $srv.MemberLogin $srv.GuestLogin $resId --kind resource --config $srv.ConfigPath 2>&1
        if ($LASTEXITCODE -ne 0) { throw "grant add failed (exit $LASTEXITCODE)" }
        $grantedResourceId = $resId

        $gConn = Connect-ExchangeTlsStream -ServerHost $srv.DialHost -Port $srv.Port -ExpectedFingerprint $srv.Fingerprint -TimeoutMs 10000
        try {
            $null = Send-ExchangeFrame -Conn $gConn -Envelope @{ type = 'hello'; deviceId = $guestDeviceId; deviceToken = $guestToken; productVersion = $winVer } -Transcript $transcript -StreamId 'guest-tunnel-resource'
            $null = Read-ExchangeFrame -Conn $gConn -TimeoutMs 10000 -Transcript $transcript -StreamId 'guest-tunnel-resource'
            $null = Send-ExchangeFrame -Conn $gConn -Envelope @{ type = 'connect'; resourceId = $resId } -Transcript $transcript -StreamId 'guest-tunnel-resource'
            $gc = Read-ExchangeFrame -Conn $gConn -TimeoutMs 10000 -Transcript $transcript -StreamId 'guest-tunnel-resource'
            if ($gc.type -ne 'connected') { throw "Guest connect resourceId failed: $($gc.type)" }
        } finally { Close-ExchangeConnection $gConn }

        if ($pubPort -le 0 -or -not $sftpUser -or -not $sftpPass -or -not $sftpFp) {
            Exit-Verdict $check 2 'third-party SFTP client check requires publicPort and producer SFTP credentials/fingerprint (-ProducerInfoFile)'
        }
        $sftpWork = Join-Path $script:workDir 'sftp-run'
        New-Item -ItemType Directory -Force -Path $sftpWork | Out-Null
        $sftpVerdict = Invoke-ThirdPartySftpCheck -ClientInfo $sftpClient -ServerHost $srv.DialHost -Port $pubPort `
            -Username $sftpUser -Password $sftpPass -ExpectedFingerprint $sftpFp -WorkDir $sftpWork -ExpectedFile $expectedFile
        if (-not $sftpVerdict.Passed) {
            Exit-Verdict $check 1 "third-party SFTP check failed: $($sftpVerdict.Error)"
        }

        $secretMap = @{
            $srv.MemberPassword = '<REDACTED_PASSWORD>'
            $srv.GuestPassword  = '<REDACTED_PASSWORD>'
            $sftpPass           = '<REDACTED_PASSWORD>'
            $consToken          = '<REDACTED_DEVICE_TOKEN>'
            $guestToken         = '<REDACTED_DEVICE_TOKEN>'
            $resId              = 'BBBBBBBBBBBBBBBBBBBBBB'
            $consDeviceId       = 'EEEEEEEEEEEEEEEEEEEEEE'
            $guestDeviceId      = 'FFFFFFFFFFFFFFFFFFFFFF'
            $srv.Fingerprint    = 'SHA256:BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB'
            $sftpFp             = 'SHA256:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA'
        }
        if ($shareId) { $secretMap[$shareId] = 'AAAAAAAAAAAAAAAAAAAAAA' }

        $dateStr = Get-Date -Format 'yyyy-MM-dd'
        $meta = @{
            mode            = 'paired-live'
            fmsWinVersion   = $winVer
            serverVersion   = $srv.ServerVersion
            producer        = "$producerDev ($producerVer)"
            sftpClient      = "$($sftpVerdict.ClientKind) $($sftpVerdict.ClientVersion)"
            hostKeyVerified = $sftpVerdict.HostKeyPinVerified
        }
        $vecDoc = ConvertTo-RedactedRung2Vectors -RawSteps $transcript.ToArray() -SecretMap $secretMap -Metadata $meta
        $summary = @{
            date                = $dateStr
            timestamp           = (Get-Date -Format 'yyyy-MM-ddTHH:mm:ssK')
            mode                = 'paired-live'
            ticket              = 'FMSWIN-0692'
            fmsWinVersion       = $winVer
            serverVersion       = $srv.ServerVersion
            producerDescription = "$producerDev $producerVer"
            sftpClientLabel     = "$($sftpVerdict.ClientKind) $($sftpVerdict.ClientVersion)"
            vectorsRelativePath = "proposed-vectors/rung2-$dateStr/joint-vectors-rung2.json"
        }
        $art = Write-Rung2Artifacts -OutDir $OutDir -VectorDocument $vecDoc -Summary $summary

        if ($WriteRegistry) {
            $catRoot = if ($CatalogRoot) { $CatalogRoot } else { $env:FMS_CONTRACTS_ROOT }
            if (-not $catRoot -or -not (Test-Path -LiteralPath (Join-Path $catRoot '_meta\REGISTRY.md'))) {
                Exit-Verdict $check 2 'CatalogRoot (-CatalogRoot or FMS_CONTRACTS_ROOT) not found for -WriteRegistry'
            }
            $propDir = Join-Path $catRoot "anywhere-access\proposed-vectors\rung2-$dateStr"
            New-Item -ItemType Directory -Force -Path $propDir | Out-Null
            Copy-FileDoItem -Source $art.VectorsPath -Destination (Join-Path $propDir 'joint-vectors-rung2.json') -Replace -Permanent
            Copy-FileDoItem -Source $art.ProvenancePath -Destination (Join-Path $propDir 'PROVENANCE.txt') -Replace -Permanent

            $regPath = Join-Path $catRoot '_meta\REGISTRY.md'
            $null = Update-ContractRegistryFile -RegistryPath $regPath -ProductPrefix 'fms-lite' -ContractId 'ANYWHERE-ACCESS' -EvidenceNote $art.Notes.AnywhereAccess -NewDate $dateStr
            $null = Update-ContractRegistryFile -RegistryPath $regPath -ProductPrefix 'fms-lite' -ContractId 'DEVICE-EXCHANGE' -EvidenceNote $art.Notes.DeviceExchange -NewDate $dateStr
            if ($UpdateAndroidRow) {
                $null = Update-ContractRegistryFile -RegistryPath $regPath -ProductPrefix 'fms-a' -ContractId 'ANYWHERE-ACCESS' -EvidenceNote $art.Notes.AnywhereAccess -NewDate $dateStr
            }
        }

        Exit-Verdict $check 0 "paired rung 2 run passed ($($sftpVerdict.ClientKind); vectors sha256 $($art.VectorsSha256))"
    } finally {
        if ($grantedResourceId) {
            try { & $srvExe grant remove $srv.MemberLogin $srv.GuestLogin $grantedResourceId --config $srv.ConfigPath 2>$null | Out-Null } catch {}
        }
        if ($null -ne $guestCtrl) {
            try { $null = Send-ExchangeFrame -Conn $guestCtrl -Envelope @{ type = 'revoke'; deviceId = $guestDeviceId } } catch {}
            try { $null = Send-ExchangeFrame -Conn $guestCtrl -Envelope @{ type = 'bye' } } catch {}
            Close-ExchangeConnection $guestCtrl
        }
        if ($null -ne $consCtrl) {
            try { $null = Send-ExchangeFrame -Conn $consCtrl -Envelope @{ type = 'revoke'; deviceId = $consDeviceId } } catch {}
            try { $null = Send-ExchangeFrame -Conn $consCtrl -Envelope @{ type = 'bye' } } catch {}
            Close-ExchangeConnection $consCtrl
        }
        Stop-ExchangeServerProcess -ExePath $srvExe -ConfigPath $srv.ConfigPath -Proc $srv.Process
        $script:serverProc = $null
        if ($script:bootstrapCreated -and $BootstrapFile -and (Test-Path -LiteralPath $BootstrapFile)) {
            Remove-FileDoItem -Path $BootstrapFile -Permanent -IgnoreErrors
        }
        if (-not $KeepWorkDir -and (Test-Path -LiteralPath $script:workDir)) {
            Remove-FileDoItem -Path $script:workDir -Permanent -IgnoreErrors
        }
    }
}

if ($SelfTest) {
    Invoke-SelfTestSuite
} else {
    Invoke-PairedLiveRun
}
