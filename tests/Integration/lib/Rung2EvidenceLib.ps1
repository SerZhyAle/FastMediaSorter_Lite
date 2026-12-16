# Shared library for the ANYWHERE-ACCESS rung 2 joint evidence kit (FMSWIN-0692).
# Pure helper functions: wire framing, TLS fingerprint pinning, FMSSFTP1/2 codec validation,
# single-tunnel loopback forwarder, third-party SFTP client driver (WinSCP / OpenSSH),
# deterministic vector redaction with canary leak guard, artifact emission, and CRLF-safe
# contract registry updating.

Set-StrictMode -Version Latest

if (-not (Get-Command Get-FileDoSha256 -ErrorAction SilentlyContinue)) {
    $fileDoHelper = Join-Path (Split-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) -Parent) 'scripts\lib\FileDoCli.ps1'
    if (Test-Path -LiteralPath $fileDoHelper -PathType Leaf) {
        . $fileDoHelper
    }
}

# --- ID and certificate helpers (DEVICE-EXCHANGE §2, §7; ANYWHERE-ACCESS §4.1, §6.2) ---

function New-ExchangeBase64UrlId {
    $bytes = [System.Security.Cryptography.RandomNumberGenerator]::GetBytes(16)
    $b64 = [Convert]::ToBase64String($bytes)
    return $b64.TrimEnd('=').Replace('+', '-').Replace('/', '_')
}

function Test-ExchangeBase64UrlId {
    param([Parameter(Mandatory)][AllowEmptyString()][string]$Id)
    if ($Id.Length -ne 22) { return $false }
    if ($Id -notmatch '^[A-Za-z0-9_-]{22}$') { return $false }
    # Strict unpadded 16-byte base64url: the 22nd character carries 2 payload bits (0, 16, 32, 48 -> A, Q, g, w).
    $lastChar = $Id[21]
    if ($lastChar -notin @('A', 'Q', 'g', 'w')) { return $false }
    $std = $Id.Replace('-', '+').Replace('_', '/') + '=='
    try {
        $raw = [Convert]::FromBase64String($std)
        return ($raw.Length -eq 16)
    } catch {
        return $false
    }
}

function Get-CertSha256Fingerprint {
    param([Parameter(Mandatory)][System.Security.Cryptography.X509Certificates.X509Certificate]$Certificate)
    $hash = [System.Security.Cryptography.SHA256]::HashData($Certificate.RawData)
    $b64 = [Convert]::ToBase64String($hash).TrimEnd('=')
    return "SHA256:$b64"
}

function Test-Sha256FingerprintString {
    param([AllowEmptyString()][string]$Fingerprint)
    if ([string]::IsNullOrEmpty($Fingerprint)) { return $false }
    if (-not $Fingerprint.StartsWith('SHA256:', [System.StringComparison]::Ordinal)) { return $false }
    $rest = $Fingerprint.Substring(7)
    if ($rest.Length -lt 43 -or $rest.Length -gt 44) { return $false }
    $padded = if ($rest.Length -eq 43) { $rest + '=' } else { $rest }
    try {
        $raw = [Convert]::FromBase64String($padded)
        return ($raw.Length -eq 32)
    } catch {
        return $false
    }
}

function Normalize-Sha256Fingerprint {
    param([AllowEmptyString()][string]$Fingerprint)
    if ([string]::IsNullOrWhiteSpace($Fingerprint)) { return '' }
    $trimmed = $Fingerprint.Trim()
    if ($trimmed.StartsWith('SHA256:', [System.StringComparison]::OrdinalIgnoreCase)) {
        $body = $trimmed.Substring(7).TrimEnd('=')
        return "SHA256:$body"
    }
    return $trimmed
}

# --- Length-prefixed JSON wire framing (DEVICE-EXCHANGE §7.1) ---

function ConvertTo-ExchangeWireFrame {
    param(
        [Parameter(Mandatory)][string]$Json,
        [int]$MaxBytes = 262144
    )
    $body = [System.Text.Encoding]::UTF8.GetBytes($Json)
    if ($body.Length -le 0 -or $body.Length -gt $MaxBytes) {
        throw "Wire frame JSON length $($body.Length) out of range (1..$MaxBytes)"
    }
    $frame = New-Object byte[] (4 + $body.Length)
    $frame[0] = [byte](($body.Length -shr 24) -band 0xFF)
    $frame[1] = [byte](($body.Length -shr 16) -band 0xFF)
    $frame[2] = [byte](($body.Length -shr 8) -band 0xFF)
    $frame[3] = [byte]($body.Length -band 0xFF)
    [Buffer]::BlockCopy($body, 0, $frame, 4, $body.Length)
    return ,$frame
}

function Ensure-Rung2TlsPinValidatorType {
    if (-not ('FmsRung2TlsPinValidator' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

public sealed class FmsRung2TlsPinValidator {
    private readonly string _expected;
    public string Seen { get; private set; } = "";

    public FmsRung2TlsPinValidator(string expected) {
        _expected = expected ?? "";
    }

    public bool Validate(object sender, X509Certificate cert, X509Chain chain, SslPolicyErrors errors) {
        if (cert == null) return false;
        byte[] hash = SHA256.HashData(cert.GetRawCertData());
        string b64 = Convert.ToBase64String(hash).TrimEnd('=');
        Seen = "SHA256:" + b64;
        return string.Equals(Seen, _expected, StringComparison.Ordinal);
    }
}
'@
    }
}

function Connect-ExchangeTlsStream {
    param(
        [Parameter(Mandatory)][string]$ServerHost,
        [Parameter(Mandatory)][int]$Port,
        [Parameter(Mandatory)][string]$ExpectedFingerprint,
        [int]$TimeoutMs = 10000
    )
    $normExpected = Normalize-Sha256Fingerprint $ExpectedFingerprint
    if (-not (Test-Sha256FingerprintString $normExpected)) {
        throw "Invalid expected TLS fingerprint '$ExpectedFingerprint'"
    }
    Ensure-Rung2TlsPinValidatorType

    $tcp = New-Object System.Net.Sockets.TcpClient
    try {
        $connectTask = $tcp.ConnectAsync($ServerHost, $Port)
        if (-not $connectTask.Wait($TimeoutMs)) {
            throw "TCP connect to ${ServerHost}:${Port} timed out after $TimeoutMs ms"
        }
        $tcp.NoDelay = $true

        $validator = [FmsRung2TlsPinValidator]::new($normExpected)
        $callback = [System.Net.Security.RemoteCertificateValidationCallback]::CreateDelegate(
            [System.Net.Security.RemoteCertificateValidationCallback],
            $validator,
            'Validate'
        )

        $ssl = New-Object System.Net.Security.SslStream($tcp.GetStream(), $false, $callback)
        $authTask = $ssl.AuthenticateAsClientAsync($ServerHost, $null, [System.Security.Authentication.SslProtocols]::Tls12 -bor [System.Security.Authentication.SslProtocols]::Tls13, $false)
        if (-not $authTask.Wait($TimeoutMs)) {
            $ssl.Dispose()
            throw "TLS handshake to ${ServerHost}:${Port} timed out after $TimeoutMs ms"
        }

        return [pscustomobject]@{
            Tcp           = $tcp
            Stream        = $ssl
            Fingerprint   = $validator.Seen
            Authenticated = $false
            MaxFrame      = 16384
        }
    } catch {
        try { $tcp.Dispose() } catch {}
        throw
    }
}

function Close-ExchangeConnection {
    param($Conn)
    if ($null -eq $Conn) { return }
    try { if ($Conn.Stream) { $Conn.Stream.Dispose() } } catch {}
    try { if ($Conn.Tcp) { $Conn.Tcp.Dispose() } } catch {}
}

function Read-ExactStreamBytes {
    param(
        [Parameter(Mandatory)][System.IO.Stream]$Stream,
        [Parameter(Mandatory)][int]$Count,
        [int]$TimeoutMs = 10000
    )
    $buf = New-Object byte[] $Count
    $offset = 0
    $deadline = [DateTime]::UtcNow.AddMilliseconds($TimeoutMs)
    while ($offset -lt $Count) {
        $remaining = [int][Math]::Max(1, ($deadline - [DateTime]::UtcNow).TotalMilliseconds)
        if ($remaining -le 0) {
            throw "Timed out reading $Count bytes from stream (got $offset)"
        }
        $Stream.ReadTimeout = $remaining
        $n = $Stream.Read($buf, $offset, $Count - $offset)
        if ($n -le 0) {
            throw [System.IO.EndOfStreamException]::new("Stream closed after $offset of $Count bytes")
        }
        $offset += $n
    }
    return ,$buf
}

function Send-ExchangeFrame {
    param(
        [Parameter(Mandatory)]$Conn,
        [Parameter(Mandatory)][hashtable]$Envelope,
        [System.Collections.Generic.List[object]]$Transcript = $null,
        [string]$StreamId = ''
    )
    $ordered = [ordered]@{
        schemaVersion = 2
        type          = [string]$Envelope['type']
    }
    foreach ($k in $Envelope.Keys) {
        if ($k -eq 'schemaVersion' -or $k -eq 'type') { continue }
        $ordered[$k] = $Envelope[$k]
    }
    $json = ($ordered | ConvertTo-Json -Compress -Depth 16)
    $frame = ConvertTo-ExchangeWireFrame -Json $json -MaxBytes $Conn.MaxFrame
    $Conn.Stream.Write($frame, 0, $frame.Length)
    $Conn.Stream.Flush()

    if ($null -ne $Transcript) {
        $hex = [Convert]::ToHexString($frame).ToLowerInvariant()
        $Transcript.Add([ordered]@{
            stream    = $StreamId
            direction = 'client->server'
            type      = [string]$ordered['type']
            json      = $json
            hex       = $hex
        })
    }
    return $json
}

function Read-ExchangeFrame {
    param(
        [Parameter(Mandatory)]$Conn,
        [int]$TimeoutMs = 10000,
        [System.Collections.Generic.List[object]]$Transcript = $null,
        [string]$StreamId = ''
    )
    $lenBytes = Read-ExactStreamBytes -Stream $Conn.Stream -Count 4 -TimeoutMs $TimeoutMs
    $len = ([uint32]$lenBytes[0] -shl 24) -bor ([uint32]$lenBytes[1] -shl 16) -bor ([uint32]$lenBytes[2] -shl 8) -bor ([uint32]$lenBytes[3])
    if ($len -eq 0 -or $len -gt $Conn.MaxFrame) {
        throw "Wire frame length $len out of allowed range (1..$($Conn.MaxFrame))"
    }
    $body = Read-ExactStreamBytes -Stream $Conn.Stream -Count ([int]$len) -TimeoutMs $TimeoutMs
    $json = [System.Text.Encoding]::UTF8.GetString($body)
    $obj = $json | ConvertFrom-Json -Depth 32

    if (-not $Conn.Authenticated -and ($obj.type -eq 'welcome' -or $obj.type -eq 'enrolled')) {
        $Conn.Authenticated = $true
        $Conn.MaxFrame = 262144
    }

    if ($null -ne $Transcript) {
        $full = New-Object byte[] (4 + $body.Length)
        [Buffer]::BlockCopy($lenBytes, 0, $full, 0, 4)
        [Buffer]::BlockCopy($body, 0, $full, 4, $body.Length)
        $Transcript.Add([ordered]@{
            stream    = $StreamId
            direction = 'server->client'
            type      = [string]$obj.type
            json      = $json
            hex       = [Convert]::ToHexString($full).ToLowerInvariant()
        })
    }
    return $obj
}

function Read-ExchangeFrameUntilType {
    param(
        [Parameter(Mandatory)]$Conn,
        [Parameter(Mandatory)][string[]]$ExpectedTypes,
        [int]$TimeoutMs = 10000,
        [System.Collections.Generic.List[object]]$Transcript = $null,
        [string]$StreamId = '',
        [System.Collections.Generic.List[object]]$OtherFrames = $null
    )
    $deadline = [DateTime]::UtcNow.AddMilliseconds($TimeoutMs)
    while ($true) {
        $left = [int]($deadline - [DateTime]::UtcNow).TotalMilliseconds
        if ($left -le 0) {
            throw "Timed out waiting for envelope type(s): $($ExpectedTypes -join ', ')"
        }
        $msg = Read-ExchangeFrame -Conn $Conn -TimeoutMs $left -Transcript $Transcript -StreamId $StreamId
        if ($ExpectedTypes -contains [string]$msg.type) {
            return $msg
        }
        if ($null -ne $OtherFrames) {
            $OtherFrames.Add($msg)
        }
    }
}

function Invoke-PlainTcpConnectProbe {
    param(
        [Parameter(Mandatory)][string]$ServerHost,
        [Parameter(Mandatory)][int]$Port,
        [Parameter(Mandatory)][string]$ShareId,
        [System.Collections.Generic.List[object]]$Transcript = $null,
        [string]$StreamId = 'plain-probe',
        [int]$TimeoutMs = 5000
    )
    $tcp = New-Object System.Net.Sockets.TcpClient
    try {
        $connectTask = $tcp.ConnectAsync($ServerHost, $Port)
        if (-not $connectTask.Wait($TimeoutMs)) {
            throw "Plain TCP connect to ${ServerHost}:${Port} timed out"
        }
        $conn = [pscustomobject]@{
            Tcp           = $tcp
            Stream        = $tcp.GetStream()
            Fingerprint   = ''
            Authenticated = $false
            MaxFrame      = 16384
        }
        $null = Send-ExchangeFrame -Conn $conn -Envelope @{
            type    = 'connect'
            shareId = $ShareId
        } -Transcript $Transcript -StreamId $StreamId

        $reply = Read-ExchangeFrame -Conn $conn -TimeoutMs $TimeoutMs -Transcript $Transcript -StreamId $StreamId
        return [pscustomobject]@{
            Type   = [string]$reply.type
            Reason = if ($reply.PSObject.Properties['reason']) { [string]$reply.reason } else { '' }
            Passed = ($reply.type -eq 'refused' -and $reply.reason -eq 'tls-required')
        }
    } finally {
        try { $tcp.Dispose() } catch {}
    }
}

# --- FMSSFTP1 / FMSSFTP2 descriptor codec validator (ANYWHERE-ACCESS §4.1, §4.3, amendment K) ---

function Decode-FormUrlValue {
    param([AllowEmptyString()][string]$Value)
    $bytes = New-Object System.Collections.Generic.List[byte]
    $i = 0
    while ($i -lt $Value.Length) {
        $ch = $Value[$i]
        if ($ch -eq '+') {
            $bytes.Add([byte]0x20)
            $i++
        } elseif ($ch -eq '%') {
            if ($i + 2 -ge $Value.Length) {
                throw "Incomplete percent-escape in value"
            }
            $hex = $Value.Substring($i + 1, 2)
            if ($hex -notmatch '^[0-9A-Fa-f]{2}$') {
                throw "Invalid percent-escape '%$hex'"
            }
            $bytes.Add([Convert]::ToByte($hex, 16))
            $i += 3
        } else {
            $utf8 = [System.Text.Encoding]::UTF8.GetBytes([string]$ch)
            foreach ($b in $utf8) { $bytes.Add($b) }
            $i++
        }
    }
    return [System.Text.Encoding]::UTF8.GetString($bytes.ToArray())
}

function Split-HostPortEndpoint {
    param([Parameter(Mandatory)][string]$Endpoint)
    if ($Endpoint.StartsWith('[')) {
        $close = $Endpoint.IndexOf(']')
        if ($close -le 1 -or $close + 2 -ge $Endpoint.Length -or $Endpoint[$close + 1] -ne ':') {
            return $null
        }
        $h = $Endpoint.Substring(1, $close - 1)
        $pStr = $Endpoint.Substring($close + 2)
    } else {
        $idx = $Endpoint.LastIndexOf(':')
        if ($idx -le 0 -or $idx + 1 -ge $Endpoint.Length) { return $null }
        $h = $Endpoint.Substring(0, $idx)
        $pStr = $Endpoint.Substring($idx + 1)
        if ($h.Contains(':')) { return $null }
    }
    $port = 0
    if (-not [int]::TryParse($pStr, [ref]$port) -or $port -lt 1 -or $port -gt 65535) { return $null }
    if ([string]::IsNullOrWhiteSpace($h)) { return $null }
    return [pscustomobject]@{ Host = $h; Port = $port }
}

function Test-FmsSftpCode {
    param(
        [Parameter(Mandatory)][AllowEmptyString()][string]$Code,
        [switch]$RequireOutwardLink
    )
    $trimmed = $Code.Trim()
    $fail = {
        param([string]$msg)
        return [pscustomobject]@{
            Valid         = $false
            Version       = 0
            Hosts         = @()
            Port          = 0
            Username      = ''
            HasPassword   = $false
            Fingerprint   = ''
            Exchange      = ''
            ShareId       = ''
            Drive         = $false
            IsOutwardLink = $false
            Error         = $msg
        }
    }

    $version = 0
    $body = ''
    if ($trimmed.StartsWith('FMSSFTP1:', [System.StringComparison]::Ordinal)) {
        $version = 1
        $body = $trimmed.Substring(9)
    } elseif ($trimmed.StartsWith('FMSSFTP2:', [System.StringComparison]::Ordinal)) {
        $version = 2
        $body = $trimmed.Substring(9)
    } elseif ($trimmed -match '^FMSSFTP([3-9]|\d{2,}):') {
        return (& $fail "Unsupported prefix above FMSSFTP2; update required per ANYWHERE-ACCESS §4.3")
    } else {
        return (& $fail "Missing case-sensitive FMSSFTP1: or FMSSFTP2: prefix")
    }

    if ($body -match '\s') {
        return (& $fail "Whitespace or line break inside descriptor body")
    }

    $fields = @{}
    foreach ($part in ($body -split '&')) {
        $eq = $part.IndexOf('=')
        if ($eq -le 0) { continue }
        $k = $part.Substring(0, $eq)
        $vRaw = $part.Substring($eq + 1)
        try {
            if ($k -eq 'h') {
                $hostList = New-Object System.Collections.Generic.List[string]
                foreach ($hRaw in ($vRaw -split ',')) {
                    $decodedHost = Decode-FormUrlValue $hRaw
                    if ([string]::IsNullOrWhiteSpace($decodedHost)) {
                        return (& $fail "Blank host entry in h field")
                    }
                    $hostList.Add($decodedHost)
                }
                $fields['h'] = @($hostList)
            } else {
                $fields[$k] = Decode-FormUrlValue $vRaw
            }
        } catch {
            return (& $fail "Malformed percent encoding in '$k': $($_.Exception.Message)")
        }
    }

    if (-not $fields.ContainsKey('h') -or @($fields['h']).Count -eq 0) {
        return (& $fail "Missing required host list (h)")
    }
    $port = 0
    if (-not $fields.ContainsKey('p') -or -not [int]::TryParse([string]$fields['p'], [ref]$port) -or $port -lt 1 -or $port -gt 65535) {
        return (& $fail "Invalid or missing SFTP port (p)")
    }
    $user = if ($fields.ContainsKey('u')) { [string]$fields['u'] } else { '' }
    if ([string]::IsNullOrWhiteSpace($user)) {
        return (& $fail "Missing or blank username (u)")
    }
    $fp = if ($fields.ContainsKey('fp')) { [string]$fields['fp'] } else { '' }
    if (-not (Test-Sha256FingerprintString $fp)) {
        return (& $fail "Invalid or missing SHA256 host-key fingerprint (fp)")
    }

    $hasPw = $fields.ContainsKey('pw')
    if ($hasPw -and [string]::IsNullOrEmpty([string]$fields['pw'])) {
        return (& $fail "Empty password field (pw) when present")
    }

    $exchange = ''
    $shareId = ''
    $drive = $false
    if ($version -eq 2) {
        $hasX = $fields.ContainsKey('x')
        $hasSid = $fields.ContainsKey('sid')
        if ($hasX -ne $hasSid) {
            return (& $fail "x and sid must both be present or both absent in FMSSFTP2")
        }
        if ($hasX) {
            $exchange = [string]$fields['x']
            $shareId = [string]$fields['sid']
            if ($null -eq (Split-HostPortEndpoint $exchange)) {
                return (& $fail "Invalid exchange endpoint (x): '$exchange'")
            }
            if (-not (Test-ExchangeBase64UrlId $shareId)) {
                return (& $fail "Invalid shareId (sid) in FMSSFTP2")
            }
        }
        if ($fields.ContainsKey('drv')) {
            if ([string]$fields['drv'] -ne '1') {
                return (& $fail "Invalid drv value '$($fields['drv'])' (only drv=1 is valid)")
            }
            $drive = $true
        }
    }

    $isOutwardLink = ($version -eq 2 -and -not $hasPw -and $exchange.Length -gt 0 -and $shareId.Length -gt 0)
    if ($RequireOutwardLink -and -not $isOutwardLink) {
        return (& $fail "Outward link (ANYWHERE-ACCESS amendment K) requires FMSSFTP2 with u, x, sid and no pw")
    }

    return [pscustomobject]@{
        Valid         = $true
        Version       = $version
        Hosts         = @($fields['h'])
        Port          = $port
        Username      = $user
        HasPassword   = $hasPw
        Fingerprint   = $fp
        Exchange      = $exchange
        ShareId       = $shareId
        Drive         = $drive
        IsOutwardLink = $isOutwardLink
        Error         = ''
    }
}

# --- Single-tunnel loopback forwarder (for SFTP over an authenticated DEVICE-EXCHANGE tunnel) ---

function Ensure-Rung2TunnelBridgeType {
    if (-not ('FmsRung2TunnelBridge' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

public sealed class FmsRung2TunnelBridge : IDisposable {
    private readonly TcpListener _listener;
    private readonly Stream _tunnel;
    private readonly CancellationTokenSource _cts = new CancellationTokenSource();
    private readonly Task _worker;

    public int Port { get; }

    public FmsRung2TunnelBridge(Stream tunnelStream) {
        _tunnel = tunnelStream ?? throw new ArgumentNullException(nameof(tunnelStream));
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start(1);
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _worker = Task.Run(() => AcceptAndPumpAsync(_cts.Token));
    }

    private async Task AcceptAndPumpAsync(CancellationToken ct) {
        try {
            using (var client = await _listener.AcceptTcpClientAsync(ct).ConfigureAwait(false)) {
                client.NoDelay = true;
                try { _listener.Stop(); } catch { }
                using (var net = client.GetStream()) {
                    var up = net.CopyToAsync(_tunnel, 65536, ct);
                    var down = _tunnel.CopyToAsync(net, 65536, ct);
                    await Task.WhenAny(up, down).ConfigureAwait(false);
                    try { client.Client.Shutdown(SocketShutdown.Both); } catch { }
                }
            }
        } catch {
        }
    }

    public void Dispose() {
        try { _cts.Cancel(); } catch { }
        try { _listener.Stop(); } catch { }
        try { _tunnel.Dispose(); } catch { }
        try { _worker.Wait(1500); } catch { }
        try { _cts.Dispose(); } catch { }
    }
}
'@
    }
}

function Start-SingleTunnelForwarder {
    param([Parameter(Mandatory)][System.IO.Stream]$TlsStream)
    Ensure-Rung2TunnelBridgeType
    return [FmsRung2TunnelBridge]::new($TlsStream)
}

function Stop-SingleTunnelForwarder {
    param($Forwarder)
    if ($null -ne $Forwarder) {
        try { $Forwarder.Dispose() } catch {}
    }
}

# --- Third-party SFTP client driver (ANYWHERE-ACCESS §5.5, §9 rung 2) ---

function Resolve-ThirdPartySftpClient {
    param(
        [ValidateSet('Auto', 'WinSCP', 'OpenSSH')][string]$Kind = 'Auto',
        [string]$ExplicitPath = ''
    )
    if ($ExplicitPath) {
        if (-not (Test-Path -LiteralPath $ExplicitPath -PathType Leaf)) {
            throw "Explicit SFTP client path not found: $ExplicitPath"
        }
        $leaf = (Split-Path -Leaf $ExplicitPath).ToLowerInvariant()
        $resolvedKind = if ($leaf -like '*winscp*') { 'WinSCP' } else { 'OpenSSH' }
        $ver = (Get-Item -LiteralPath $ExplicitPath).VersionInfo.FileVersion
        $keygen = ''
        if ($resolvedKind -eq 'OpenSSH') {
            $kgCmd = Get-Command 'ssh-keygen' -ErrorAction SilentlyContinue
            if ($kgCmd) { $keygen = $kgCmd.Source }
        }
        return [pscustomobject]@{ Kind = $resolvedKind; ExePath = $ExplicitPath; Version = $ver; SshKeygenPath = $keygen }
    }

    if ($Kind -in @('Auto', 'WinSCP')) {
        $winscpCandidates = @(
            (Join-Path ${env:ProgramFiles(x86)} 'WinSCP\WinSCP.com'),
            (Join-Path $env:ProgramFiles 'WinSCP\WinSCP.com')
        ) | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Leaf) }
        $cmdWin = Get-Command 'WinSCP.com' -ErrorAction SilentlyContinue
        if ($cmdWin) { $winscpCandidates = @($cmdWin.Source) + @($winscpCandidates) }
        $firstWin = @($winscpCandidates | Select-Object -First 1)
        if ($firstWin.Count -eq 1 -and $firstWin[0]) {
            $ver = (Get-Item -LiteralPath $firstWin[0]).VersionInfo.FileVersion
            return [pscustomobject]@{ Kind = 'WinSCP'; ExePath = $firstWin[0]; Version = $ver; SshKeygenPath = '' }
        }
        if ($Kind -eq 'WinSCP') {
            throw 'WinSCP.com requested but not found on this machine'
        }
    }

    if ($Kind -in @('Auto', 'OpenSSH')) {
        $sftpCmd = Get-Command 'sftp' -ErrorAction SilentlyContinue
        $keygenCmd = Get-Command 'ssh-keygen' -ErrorAction SilentlyContinue
        $sshCmd = Get-Command 'ssh' -ErrorAction SilentlyContinue
        if ($sftpCmd -and $keygenCmd) {
            $verLine = ''
            if ($sshCmd) {
                $verLine = ((& $sshCmd.Source -V 2>&1) | Select-Object -First 1)
            }
            return [pscustomobject]@{
                Kind          = 'OpenSSH'
                ExePath       = $sftpCmd.Source
                Version       = ("$verLine").Trim()
                SshKeygenPath = $keygenCmd.Source
            }
        }
        if ($Kind -eq 'OpenSSH') {
            throw 'OpenSSH sftp.exe / ssh-keygen.exe requested but not found on PATH'
        }
    }

    throw 'No supported third-party SFTP client (WinSCP.com or OpenSSH sftp.exe) was found'
}

function Test-SftpHostKeyPin {
    param(
        [Parameter(Mandatory)][string]$KnownHostsFile,
        [Parameter(Mandatory)][string]$ExpectedFingerprint,
        [string]$SshKeygenPath = 'ssh-keygen'
    )
    if (-not (Test-Path -LiteralPath $KnownHostsFile -PathType Leaf)) {
        return [pscustomobject]@{ Matched = $false; Seen = ''; Error = 'known_hosts file not written' }
    }
    $lines = @(& $SshKeygenPath -lf $KnownHostsFile -E sha256 2>&1)
    if ($LASTEXITCODE -ne 0 -or $lines.Count -eq 0) {
        return [pscustomobject]@{ Matched = $false; Seen = ''; Error = 'ssh-keygen -lf failed' }
    }
    $normExpected = Normalize-Sha256Fingerprint $ExpectedFingerprint
    $seenList = New-Object System.Collections.Generic.List[string]
    foreach ($line in $lines) {
        $text = "$line"
        if ($text -match '(SHA256:[A-Za-z0-9+/=]+)') {
            $seen = Normalize-Sha256Fingerprint $Matches[1]
            $seenList.Add($seen)
            if ([string]::Equals($seen, $normExpected, [System.StringComparison]::Ordinal)) {
                return [pscustomobject]@{ Matched = $true; Seen = $seen; Error = '' }
            }
        }
    }
    return [pscustomobject]@{
        Matched = $false
        Seen    = ($seenList -join ', ')
        Error   = "Host-key fingerprint mismatch: expected $normExpected, saw $($seenList -join ', ')"
    }
}

function New-ThirdPartySftpPlan {
    param(
        [Parameter(Mandatory)]$ClientInfo,
        [Parameter(Mandatory)][string]$ServerHost,
        [Parameter(Mandatory)][int]$Port,
        [Parameter(Mandatory)][string]$Username,
        [Parameter(Mandatory)][string]$ExpectedFingerprint,
        [Parameter(Mandatory)][string]$WorkDir,
        [string]$ExpectedFile = ''
    )
    $normPin = Normalize-Sha256Fingerprint $ExpectedFingerprint
    if (-not (Test-Sha256FingerprintString $normPin)) {
        throw "Invalid expected SFTP host-key fingerprint '$ExpectedFingerprint'"
    }

    if ($ClientInfo.Kind -eq 'WinSCP') {
        $scriptPath = Join-Path $WorkDir 'winscp-script.txt'
        $logPath = Join-Path $WorkDir 'winscp.log'
        $dlLocal = if ($ExpectedFile) { Join-Path $WorkDir 'downloaded.bin' } else { '' }
        $escapedPin = "$normPin="
        if ($normPin.Length -eq 51) { $escapedPin = "$normPin=" } # 7 + 43 + '=' = 44 base64 chars
        elseif ($normPin.Length -eq 50) { $escapedPin = "$normPin=" }
        $openLine = 'open sftp://{0}:%FMS_RUNG2_SFTP_PW%@{1}:{2}/ -hostkey="{3}"' -f $Username, $ServerHost, $Port, $escapedPin
        $lines = New-Object System.Collections.Generic.List[string]
        $lines.Add('option batch abort')
        $lines.Add('option confirm off')
        $lines.Add($openLine)
        $lines.Add('ls')
        if ($ExpectedFile) {
            $lines.Add("get `"$ExpectedFile`" `"$dlLocal`"")
        }
        $lines.Add('exit')

        return [pscustomobject]@{
            Kind           = 'WinSCP'
            Args           = @('/ini=nul', "/log=$logPath", "/script=$scriptPath")
            ScriptPath     = $scriptPath
            ScriptText     = ($lines -join "`r`n")
            KnownHostsPath = ''
            AskPassPath    = ''
            DownloadPath   = $dlLocal
            LogPath        = $logPath
        }
    }

    # OpenSSH sftp.exe: batch file + SSH_ASKPASS_REQUIRE=force + dedicated known_hosts + strict post-connect pin verification
    $batchPath = Join-Path $WorkDir 'sftp-batch.txt'
    $knownPath = Join-Path $WorkDir 'sftp-known-hosts.txt'
    $askPassPath = Join-Path $WorkDir 'sftp-askpass.cmd'
    $dlLocal = if ($ExpectedFile) { Join-Path $WorkDir 'downloaded.bin' } else { '' }
    $batchLines = New-Object System.Collections.Generic.List[string]
    $batchLines.Add('ls -la')
    if ($ExpectedFile) {
        $batchLines.Add("get `"$ExpectedFile`" `"$dlLocal`"")
    }
    $batchLines.Add('bye')

    $askPassText = "@echo off`r`necho %FMS_RUNG2_SFTP_PW%`r`n"
    $args = @(
        '-P', [string]$Port,
        '-b', $batchPath,
        '-o', 'StrictHostKeyChecking=accept-new',
        '-o', "UserKnownHostsFile=$knownPath",
        '-o', 'GlobalKnownHostsFile=NUL',
        '-o', 'BatchMode=no',
        '-o', 'PreferredAuthentications=password,keyboard-interactive',
        '-o', 'PubkeyAuthentication=no',
        '-o', 'NumberOfPasswordPrompts=1',
        '-o', 'ConnectTimeout=10',
        "$Username@$ServerHost"
    )

    return [pscustomobject]@{
        Kind           = 'OpenSSH'
        Args           = $args
        ScriptPath     = $batchPath
        ScriptText     = ($batchLines -join "`n")
        KnownHostsPath = $knownPath
        AskPassPath    = $askPassPath
        AskPassText    = $askPassText
        DownloadPath   = $dlLocal
        LogPath        = ''
    }
}

function Invoke-ThirdPartySftpCheck {
    param(
        [Parameter(Mandatory)]$ClientInfo,
        [Parameter(Mandatory)][string]$ServerHost,
        [Parameter(Mandatory)][int]$Port,
        [Parameter(Mandatory)][string]$Username,
        [Parameter(Mandatory)][string]$Password,
        [Parameter(Mandatory)][string]$ExpectedFingerprint,
        [Parameter(Mandatory)][string]$WorkDir,
        [string]$ExpectedFile = ''
    )
    $plan = New-ThirdPartySftpPlan -ClientInfo $ClientInfo -ServerHost $ServerHost -Port $Port `
        -Username $Username -ExpectedFingerprint $ExpectedFingerprint -WorkDir $WorkDir -ExpectedFile $ExpectedFile

    $savedEnv = @{
        FMS_RUNG2_SFTP_PW   = [Environment]::GetEnvironmentVariable('FMS_RUNG2_SFTP_PW', 'Process')
        SSH_ASKPASS         = [Environment]::GetEnvironmentVariable('SSH_ASKPASS', 'Process')
        SSH_ASKPASS_REQUIRE = [Environment]::GetEnvironmentVariable('SSH_ASKPASS_REQUIRE', 'Process')
        DISPLAY             = [Environment]::GetEnvironmentVariable('DISPLAY', 'Process')
    }

    try {
        [IO.File]::WriteAllText($plan.ScriptPath, $plan.ScriptText, [System.Text.UTF8Encoding]::new($false))
        $env:FMS_RUNG2_SFTP_PW = $Password

        if ($plan.Kind -eq 'OpenSSH') {
            [IO.File]::WriteAllText($plan.AskPassPath, $plan.AskPassText, [System.Text.Encoding]::ASCII)
            if (Test-Path -LiteralPath $plan.KnownHostsPath) { Remove-FileDoItem -Path $plan.KnownHostsPath -Permanent }
            $env:SSH_ASKPASS = $plan.AskPassPath
            $env:SSH_ASKPASS_REQUIRE = 'force'
            $env:DISPLAY = 'none:0'
        }

        $out = @(& $ClientInfo.ExePath @($plan.Args) 2>&1 | ForEach-Object { "$_" })
        $exitCode = $LASTEXITCODE
        if ($exitCode -ne 0) {
            return [pscustomobject]@{
                Passed             = $false
                ClientKind         = $ClientInfo.Kind
                ClientVersion      = $ClientInfo.Version
                HostKeyPinVerified = $false
                EntryCount         = 0
                DownloadedSha256   = ''
                Error              = "$($ClientInfo.Kind) exited $exitCode`: $(($out | Select-Object -Last 4) -join ' | ')"
            }
        }

        $pinVerified = $true
        if ($plan.Kind -eq 'OpenSSH') {
            $pinCheck = Test-SftpHostKeyPin -KnownHostsFile $plan.KnownHostsPath -ExpectedFingerprint $ExpectedFingerprint -SshKeygenPath $ClientInfo.SshKeygenPath
            if (-not $pinCheck.Matched) {
                return [pscustomobject]@{
                    Passed             = $false
                    ClientKind         = $ClientInfo.Kind
                    ClientVersion      = $ClientInfo.Version
                    HostKeyPinVerified = $false
                    EntryCount         = 0
                    DownloadedSha256   = ''
                    Error              = $pinCheck.Error
                }
            }
            $pinVerified = $true
        }

        $dlHash = ''
        if ($plan.DownloadPath -and (Test-Path -LiteralPath $plan.DownloadPath -PathType Leaf)) {
            $dlHash = Get-FileDoSha256 -Path $plan.DownloadPath
        }

        $entries = @($out | Where-Object { $_ -and $_ -notmatch '^(sftp>|Connected to )' })
        return [pscustomobject]@{
            Passed             = $true
            ClientKind         = $ClientInfo.Kind
            ClientVersion      = $ClientInfo.Version
            HostKeyPinVerified = $pinVerified
            EntryCount         = $entries.Count
            DownloadedSha256   = $dlHash
            Error              = ''
        }
    } finally {
        foreach ($k in $savedEnv.Keys) {
            [Environment]::SetEnvironmentVariable($k, $savedEnv[$k], 'Process')
        }
        foreach ($f in @($plan.ScriptPath, $plan.AskPassPath, $plan.KnownHostsPath, $plan.DownloadPath, $plan.LogPath)) {
            if ($f -and (Test-Path -LiteralPath $f)) {
                try { Remove-FileDoItem -Path $f -Permanent -IgnoreErrors } catch {}
            }
        }
    }
}

# --- Deterministic redaction and canary leak guard ---

function New-SecretScrubPairs {
    param([Parameter(Mandatory)][hashtable]$SecretMap)
    $pairs = New-Object System.Collections.Generic.List[object]
    foreach ($raw in $SecretMap.Keys) {
        if ([string]::IsNullOrEmpty($raw)) { continue }
        $rep = [string]$SecretMap[$raw]
        $pairs.Add([pscustomobject]@{ Raw = [string]$raw; Rep = $rep })
        $url = [Uri]::EscapeDataString([string]$raw)
        if ($url -ne [string]$raw) {
            $pairs.Add([pscustomobject]@{ Raw = $url; Rep = [Uri]::EscapeDataString($rep) })
        }
    }
    return ,@($pairs | Sort-Object { $_.Raw.Length } -Descending)
}

function Invoke-LiteralSecretScrub {
    param(
        [AllowEmptyString()][string]$Text,
        [Parameter(Mandatory)][hashtable]$SecretMap,
        [object[]]$Pairs = $null
    )
    if ([string]::IsNullOrEmpty($Text)) { return $Text }
    if ($null -eq $Pairs) { $Pairs = New-SecretScrubPairs -SecretMap $SecretMap }
    $result = $Text
    foreach ($p in $Pairs) {
        if ($result.Contains($p.Raw)) {
            $result = $result.Replace($p.Raw, $p.Rep)
        }
    }
    return $result
}

function Scrub-JsonNode {
    param(
        $Node,
        [Parameter(Mandatory)][hashtable]$SecretMap,
        [int]$Depth = 0,
        [object[]]$Pairs = $null
    )
    if ($Depth -gt 32) { throw 'Scrub-JsonNode exceeded max recursion depth 32' }
    if ($null -eq $Node) { return $null }
    if ($null -eq $Pairs) { $Pairs = New-SecretScrubPairs -SecretMap $SecretMap }
    if ($Node -is [string]) {
        return (Invoke-LiteralSecretScrub -Text $Node -SecretMap $SecretMap -Pairs $Pairs)
    }
    if ($Node -is [ValueType]) {
        return $Node
    }
    if ($Node -is [System.Collections.IDictionary]) {
        $out = [ordered]@{}
        foreach ($k in $Node.Keys) {
            $ks = [string]$k
            if ($ks -in @('password', 'deviceToken', 'pw', 'pairingCode', 'invitation', 'invitationPassword', 'sharedPassword')) {
                $out[$ks] = '<REDACTED>'
            } else {
                $out[$ks] = Scrub-JsonNode -Node $Node[$k] -SecretMap $SecretMap -Depth ($Depth + 1) -Pairs $Pairs
            }
        }
        return $out
    }
    if ($Node -is [System.Collections.IEnumerable]) {
        $arr = New-Object System.Collections.Generic.List[object]
        foreach ($item in $Node) {
            $arr.Add((Scrub-JsonNode -Node $item -SecretMap $SecretMap -Depth ($Depth + 1) -Pairs $Pairs))
        }
        return ,$arr.ToArray()
    }
    if ($Node -is [System.Management.Automation.PSCustomObject]) {
        $out = [ordered]@{}
        foreach ($prop in $Node.PSObject.Properties) {
            $ks = [string]$prop.Name
            if ($ks -in @('password', 'deviceToken', 'pw', 'pairingCode', 'invitation', 'invitationPassword', 'sharedPassword')) {
                $out[$ks] = '<REDACTED>'
            } else {
                $out[$ks] = Scrub-JsonNode -Node $prop.Value -SecretMap $SecretMap -Depth ($Depth + 1) -Pairs $Pairs
            }
        }
        return $out
    }
    return $Node
}

function ConvertTo-RedactedRung2Vectors {
    param(
        [Parameter(Mandatory)][object[]]$RawSteps,
        [Parameter(Mandatory)][hashtable]$SecretMap,
        [Parameter(Mandatory)][hashtable]$Metadata
    )
    $pairs = New-SecretScrubPairs -SecretMap $SecretMap
    $redactedSteps = New-Object System.Collections.Generic.List[object]
    foreach ($s in $RawSteps) {
        $jsonText = [string]$s['json']
        $parsed = $jsonText | ConvertFrom-Json -Depth 32
        $scrubbedNode = Scrub-JsonNode -Node $parsed -SecretMap $SecretMap -Pairs $pairs
        $redactedJson = ($scrubbedNode | ConvertTo-Json -Compress -Depth 32)
        $redactedJson = Invoke-LiteralSecretScrub -Text $redactedJson -SecretMap $SecretMap -Pairs $pairs
        $redactedFrame = ConvertTo-ExchangeWireFrame -Json $redactedJson -MaxBytes 262144
        $redactedHex = [Convert]::ToHexString($redactedFrame).ToLowerInvariant()

        $redactedSteps.Add([ordered]@{
            stream    = Invoke-LiteralSecretScrub -Text ([string]$s['stream']) -SecretMap $SecretMap -Pairs $pairs
            direction = [string]$s['direction']
            type      = [string]$s['type']
            json      = $redactedJson
            hex       = $redactedHex
        })
    }

    $scrubbedMeta = Scrub-JsonNode -Node $Metadata -SecretMap $SecretMap -Pairs $pairs
    $doc = [ordered]@{
        schema       = 'anywhere-access-rung2-vectors-v1'
        contract     = 'ANYWHERE-ACCESS 1.0 §9 rung 2 / DEVICE-EXCHANGE 1.32 §7'
        metadata     = $scrubbedMeta
        steps        = $redactedSteps.ToArray()
    }

    # Mandatory canary leak guard: verify zero raw or URL-encoded secret literals survive anywhere.
    $serialized = ($doc | ConvertTo-Json -Depth 32)
    foreach ($raw in $SecretMap.Keys) {
        if ([string]::IsNullOrEmpty($raw)) { continue }
        $s = [string]$raw
        if ($serialized.Contains($s)) {
            throw "Redaction leak guard refused output: raw secret matched"
        }
        $esc = [Uri]::EscapeDataString($s)
        if ($esc.Length -ge 6 -and $serialized.Contains($esc)) {
            throw "Redaction leak guard refused output: URL-encoded secret matched"
        }
    }

    return $doc
}

# --- Artifact emission and CRLF/LF-preserving contract registry updating ---

function Format-Rung2RegistryNotes {
    param([Parameter(Mandatory)][hashtable]$Summary)
    $date = [string]$Summary['date']
    $winVer = [string]$Summary['fmsWinVersion']
    $prodDesc = [string]$Summary['producerDescription']
    $sftpClient = [string]$Summary['sftpClientLabel']
    $vecSha = [string]$Summary['vectorsSha256']
    $vecRel = [string]$Summary['vectorsRelativePath']

    $anywhereNote = "$date ($($Summary['ticket'])): ANYWHERE-ACCESS §9 rung 2 paired evidence run ($prodDesc + FMS_Win $winVer; third-party client $sftpClient on plain TCP publicPort; TLS connect resourceId & shareId; plain-TCP tls-required refusal; amendment K outward code validated; disposable grant round-trip; joint vectors $vecRel sha256 $vecSha)."
    $exchangeNote = "$date ($($Summary['ticket'])): DEVICE-EXCHANGE §7 & §20 paired rung 2 evidence ($prodDesc + FMS_Win $winVer; enroll/hello/subscribe/list/publish/grant/connect/unpublish/revoke/bye; joint vectors $vecRel sha256 $vecSha)."
    return [pscustomobject]@{
        AnywhereAccess = $anywhereNote
        DeviceExchange = $exchangeNote
    }
}

function Write-Rung2Artifacts {
    param(
        [Parameter(Mandatory)][string]$OutDir,
        [Parameter(Mandatory)][hashtable]$VectorDocument,
        [Parameter(Mandatory)][hashtable]$Summary
    )
    if (-not (Test-Path -LiteralPath $OutDir)) {
        New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
    }
    $utf8NoBom = [System.Text.UTF8Encoding]::new($false)
    $vectorsPath = Join-Path $OutDir 'joint-vectors-rung2.json'
    $jsonText = (($VectorDocument | ConvertTo-Json -Depth 32) -replace "`r`n", "`n") + "`n"
    [IO.File]::WriteAllText($vectorsPath, $jsonText, $utf8NoBom)

    $sha = Get-FileDoSha256 -Path $vectorsPath
    $Summary['vectorsSha256'] = $sha
    if (-not $Summary.ContainsKey('vectorsRelativePath') -or -not $Summary['vectorsRelativePath']) {
        $Summary['vectorsRelativePath'] = "proposed-vectors/rung2-$($Summary['date'])/joint-vectors-rung2.json"
    }

    $notes = Format-Rung2RegistryNotes -Summary $Summary

    $provLines = @(
        "# ANYWHERE-ACCESS Rung 2 Joint Evidence Provenance"
        "Generated: $($Summary['timestamp'])"
        "Mode: $($Summary['mode'])"
        "Ticket: $($Summary['ticket'])"
        "FMS_Win version: $($Summary['fmsWinVersion'])"
        "Exchange server version: $($Summary['serverVersion'])"
        "Producer: $($Summary['producerDescription'])"
        "Third-party SFTP client: $($Summary['sftpClientLabel'])"
        "File: joint-vectors-rung2.json"
        "SHA256: $sha"
    )
    $provPath = Join-Path $OutDir 'PROVENANCE.txt'
    [IO.File]::WriteAllText($provPath, (($provLines -join "`n") + "`n"), $utf8NoBom)

    $regLines = @(
        "# Ready-to-record contract registry lines"
        ""
        "## ANYWHERE-ACCESS"
        $notes.AnywhereAccess
        ""
        "## DEVICE-EXCHANGE"
        $notes.DeviceExchange
    )
    $regPath = Join-Path $OutDir 'registry-lines.md'
    [IO.File]::WriteAllText($regPath, (($regLines -join "`n") + "`n"), $utf8NoBom)

    return [pscustomobject]@{
        VectorsPath       = $vectorsPath
        ProvenancePath    = $provPath
        RegistryLinesPath = $regPath
        VectorsSha256     = $sha
        Notes             = $notes
    }
}

function Update-ContractRegistryFile {
    param(
        [Parameter(Mandatory)][string]$RegistryPath,
        [Parameter(Mandatory)][string]$ProductPrefix,
        [Parameter(Mandatory)][string]$ContractId,
        [Parameter(Mandatory)][string]$EvidenceNote,
        [string]$NewDate = '',
        [switch]$IsSelfTest
    )
    if ($IsSelfTest) {
        throw 'Refusing to mutate contract registry during -SelfTest'
    }
    if (-not (Test-Path -LiteralPath $RegistryPath -PathType Leaf)) {
        throw "Registry file not found: $RegistryPath"
    }
    $rawBytes = [IO.File]::ReadAllBytes($RegistryPath)
    $rawText = [System.Text.Encoding]::UTF8.GetString($rawBytes)
    $hasCr = $rawText.Contains("`r`n")
    $newline = if ($hasCr) { "`r`n" } else { "`n" }
    $lines = $rawText -split '\r?\n'

    $pattern = '^\|\s*`' + [regex]::Escape($ContractId) + '`\s*\|\s*' + [regex]::Escape($ProductPrefix) + '\s*\|'
    $matchIdx = New-Object System.Collections.Generic.List[int]
    for ($i = 0; $i -lt $lines.Length; $i++) {
        if ($lines[$i] -match $pattern) {
            $matchIdx.Add($i)
        }
    }
    if ($matchIdx.Count -ne 1) {
        throw "Expected exactly 1 registry row for '$ContractId' / '$ProductPrefix', found $($matchIdx.Count)"
    }

    $idx = $matchIdx[0]
    $cells = $lines[$idx].Split('|')
    # Markdown table row: "" | Contract | Product | Role | Status | Version | Date | Notes | ""
    if ($cells.Length -lt 9) {
        throw "Unexpected table column count ($($cells.Length)) on registry row $($idx + 1)"
    }
    if ($NewDate) {
        $cells[6] = " $NewDate "
    }
    $existingNotes = $cells[7].Trim()
    $cleanNote = ($EvidenceNote -replace '\|', '/').Trim()
    if ([string]::IsNullOrWhiteSpace($existingNotes)) {
        $cells[7] = " $cleanNote "
    } else {
        $cells[7] = " $cleanNote Before that: $existingNotes "
    }
    $lines[$idx] = ($cells -join '|')

    $updatedText = ($lines -join $newline)
    $dir = Split-Path -Parent $RegistryPath
    $tmp = Join-Path $dir ('.tmp-registry-' + [Guid]::NewGuid().ToString('N') + '.md')
    $utf8NoBom = [System.Text.UTF8Encoding]::new($false)
    [IO.File]::WriteAllText($tmp, $updatedText, $utf8NoBom)
    [IO.File]::Move($tmp, $RegistryPath, $true)
    return $idx + 1
}
