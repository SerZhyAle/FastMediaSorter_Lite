<#
.SYNOPSIS
    Drives and inspects the owner's Google account's hidden appDataFolder queue for world-c exchange lab scenarios
    (F13-01..08, F4-08, F2-08) using strictly the https://www.googleapis.com/auth/drive.appdata scope.

.DESCRIPTION
    Wraps scripts\exchange-lab\lib\drive-probe.mjs and keeps the OAuth refresh token encrypted with Windows DPAPI
    (CurrentUser) at <lab>\drive-probe\token.dpapi. OAuth client credentials are resolved as one pair from
    FMS_DRIVE_CLIENT_ID + FMS_DRIVE_CLIENT_SECRET in the environment, else <lab>\secrets\drive-oauth-client.json
    ({clientId, clientSecret}). Secrets travel to Node via stdin only and are never printed.

    -Action SelfTest        runs an offline self-test on a loopback mock Google Drive v3 + OAuth server (no network/secrets)
    -Action SignIn          PKCE S256 loopback OAuth sign-in (drive.appdata only) and stores DPAPI refresh token
    -Action SignOut         revokes the probe refresh token with -OwnerPresent; other devices may be signed out
    -Action Quota           reads about.storageQuota and Drive's own Date header
    -Action Inspect         lists all records (judged on Drive's clock), cross_device_transfer packets and fillers
    -Action CleanQueue      removes lab packets, lists preserved packets, and optionally removes marked lab fillers
    -Action Delete          deletes one lab packet folder identified by its -FileId or -PacketId
    -Action CorruptPayload  limits payload changes to lab packets explicitly addressed to a lab device
    -Action WriteRequest    writes a REQUEST packet (list/fetch/changes) with -ResourceId and optional -RelPath
    -Action WriteReply      writes a REPLY packet with payload files uploaded before manifest.json
    -Action WriteCommand    writes a COMMAND_REQUEST packet (-Mode clear|duplicate|moved|expired|wrong-key)
    -Action WriteClipboard  refuses live writes because Clipboard is shared across the account
    -Action MutateUnknown   adds an unknown member to a record/manifest or writes a LAB_UNKNOWN_KIND packet
    -Action FillQuota       requires -SeparateAccount matching lab.driveQuotaTestAccount and the signed-in user
    -Action ClearFill       deletes marked lab filler files

    Live packet writes require -TargetId from a node's driveDeviceIds in the private nodes.json.

.NOTES
    Exit codes (CHECK-VERDICT): 0 passed/done; 1 failed/refused; 2 could not verify (missing client pair, no sign-in,
    missing node.exe, or unexpected error). Last line: `Invoke-LabDriveProbe: <WORD> (..)`.
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [ValidateSet(
        'SelfTest', 'SignIn', 'SignOut', 'Quota', 'Inspect', 'CleanQueue', 'Delete',
        'CorruptPayload', 'WriteRequest', 'WriteReply', 'WriteCommand', 'WriteClipboard',
        'MutateUnknown', 'FillQuota', 'ClearFill'
    )][string]$Action = 'Inspect',
    [string]$LabRoot = '',
    [string]$PacketId = '',
    [string]$FileId = '',
    [string]$FileName = '',
    [string]$TargetId = '',
    [string]$TargetName = '',
    [string]$ResourceId = '',
    [ValidateSet('list', 'fetch', 'changes')][string]$RequestAction = 'list',
    [string]$RelPath = '',
    [string]$ModifiedAfter = '',
    [ValidateSet('clear', 'duplicate', 'moved', 'expired', 'wrong-key')][string]$Mode = 'clear',
    [string]$SourcePacketId = '',
    [string]$BoxFile = '',
    [int]$TtlSeconds = 0,
    [string]$Text = '',
    [long]$Bytes = 0,
    [string]$SeparateAccount = '',
    [switch]$OwnerPresent,
    [switch]$IncludeFillers,
    [string]$Out = '',
    [switch]$NoBrowser
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $repoRoot 'scripts\lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\Lab.ps1')
$me = 'Invoke-LabDriveProbe'
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict $me 2 'the probe itself failed' }

$lab = Resolve-LabRoot $LabRoot
Write-Subject $me "$Action ($lab)"

$probeJs = Join-Path $PSScriptRoot 'lib\drive-probe.mjs'
if (-not (Test-FileDoPath -Path $probeJs -PathType Leaf)) {
    Exit-Verdict $me 2 "drive-probe.mjs missing: $probeJs"
}

$map = Get-LabNodeMap $lab
$quotaTestAccount = [string]$map.lab.driveQuotaTestAccount
if ($Action -eq 'FillQuota' -and (
    $SeparateAccount.Trim() -notmatch '^[^\s@]+@[^\s@]+$' -or
    $SeparateAccount.Trim() -ne $quotaTestAccount.Trim()
)) {
    Exit-Verdict $me 1 'FillQuota requires -SeparateAccount matching the disposable lab.driveQuotaTestAccount in the private node map'
}
if ($Action -eq 'SignOut' -and -not $OwnerPresent) {
    Exit-Verdict $me 1 'SignOut requires -OwnerPresent because revoking Drive access can sign out other devices'
}
if ($Action -eq 'WriteClipboard') {
    Exit-Verdict $me 1 'WriteClipboard is offline-only because Drive clipboard is shared across the account'
}
$nodeExe = ''
if ($map -and $map.agent -and $map.agent.node -and (Test-FileDoPath -Path $map.agent.node -PathType Leaf)) {
    $nodeExe = $map.agent.node
} else {
    $cmd = Get-Command node -ErrorAction SilentlyContinue
    if ($cmd) { $nodeExe = $cmd.Source }
}
if (-not $nodeExe) {
    Exit-Verdict $me 2 'node.exe not found'
}

function Invoke-DriveProbeNode([string[]]$ProbeArgs, $SecretsObject = $null) {
    # Native ProcessStartInfo: streams OAuth secrets over redirected stdin and captures UTF-8 stdout/stderr in memory.
    $psi = [Diagnostics.ProcessStartInfo]::new($nodeExe)
    $psi.ArgumentList.Add($probeJs)
    foreach ($a in $ProbeArgs) { $psi.ArgumentList.Add($a) }
    $psi.RedirectStandardInput = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.StandardOutputEncoding = [Text.Encoding]::UTF8
    $psi.StandardErrorEncoding = [Text.Encoding]::UTF8
    $p = [Diagnostics.Process]::Start($psi)
    if ($null -ne $SecretsObject) {
        $jsonIn = $SecretsObject | ConvertTo-Json -Depth 6 -Compress
        $p.StandardInput.Write($jsonIn)
    }
    $p.StandardInput.Close()
    $outTask = $p.StandardOutput.ReadToEndAsync()
    $errTask = $p.StandardError.ReadToEndAsync()
    $p.WaitForExit()
    return [pscustomobject]@{
        ExitCode = $p.ExitCode
        Stdout   = $outTask.Result.Trim()
        Stderr   = $errTask.Result.Trim()
    }
}

function Resolve-OAuthPair {
    $envId = if ($env:FMS_DRIVE_CLIENT_ID) { $env:FMS_DRIVE_CLIENT_ID.Trim() } else { '' }
    $envSecret = if ($env:FMS_DRIVE_CLIENT_SECRET) { $env:FMS_DRIVE_CLIENT_SECRET.Trim() } else { '' }
    if ($envId -and $envSecret) {
        return [pscustomobject]@{ clientId = $envId; clientSecret = $envSecret; source = 'env' }
    }
    $secretJson = Join-Path $lab 'secrets\drive-oauth-client.json'
    if (Test-FileDoPath -Path $secretJson -PathType Leaf) {
        $obj = (Read-FileDoText -Path $secretJson -Encoding 'utf-8' | ConvertFrom-Json)
        $fid = if ($obj.clientId) { ([string]$obj.clientId).Trim() } else { '' }
        $fsec = if ($obj.clientSecret) { ([string]$obj.clientSecret).Trim() } else { '' }
        if ($fid -and $fsec) {
            return [pscustomobject]@{ clientId = $fid; clientSecret = $fsec; source = 'file' }
        }
    }
    return $null
}

$tokenDir = Join-Path $lab 'drive-probe'
$tokenPath = Join-Path $tokenDir 'token.dpapi'

function Save-RefreshTokenDpapi([string]$RefreshToken) {
    New-FileDoDirectory -Path $tokenDir | Out-Null
    $sec = ConvertTo-SecureString -String $RefreshToken -AsPlainText -Force
    $enc = ConvertFrom-SecureString -SecureString $sec
    [void](Write-FileDoText -Path $tokenPath -Text ($enc + "`n") -Replace -Encoding 'utf-8')
}

function Read-RefreshTokenDpapi {
    if (-not (Test-FileDoPath -Path $tokenPath -PathType Leaf)) { return '' }
    $enc = (Read-FileDoText -Path $tokenPath -Encoding 'utf-8').Trim()
    if (-not $enc) { return '' }
    $sec = ConvertTo-SecureString -String $enc
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($sec)
    try {
        return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)
    } finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
    }
}

if ($Action -eq 'SelfTest') {
    $res = Invoke-DriveProbeNode @('self-test')
    if ($res.ExitCode -ne 0) {
        if ($res.Stderr) { Write-Host "  $($res.Stderr)" }
        Exit-Verdict $me 1 'self-test failed'
    }
    $data = $res.Stdout | ConvertFrom-Json
    Write-Host "  packets=$($data.packetsTested), preserved=$($data.preservedPackets), quotaGuard=$($data.quotaGuard), targetGuard=$($data.targetGuard), clock=$($data.clockCheck), shaChanged=$($data.corruptedShaChanged)"
    Exit-Verdict $me 0 'offline self-test passed'
}

$pair = Resolve-OAuthPair
if (-not $pair) {
    Exit-Verdict $me 2 'no OAuth client pair (set FMS_DRIVE_CLIENT_ID + FMS_DRIVE_CLIENT_SECRET or secrets\drive-oauth-client.json)'
}

if ($Action -eq 'SignIn') {
    $argsList = @('auth-signin')
    if ($NoBrowser) { $argsList += '--no-browser' }
    $res = Invoke-DriveProbeNode $argsList @{ clientId = $pair.clientId; clientSecret = $pair.clientSecret }
    if ($res.ExitCode -ne 0) {
        if ($res.Stderr) { Write-Host "  $($res.Stderr)" }
        $vCode = if ($res.ExitCode -eq 2) { 2 } else { 1 }
        Exit-Verdict $me $vCode 'Drive sign-in did not complete'
    }
    $data = $res.Stdout | ConvertFrom-Json
    Save-RefreshTokenDpapi ([string]$data.refreshToken)
    Write-Host "  scope=$($data.scope), token saved to drive-probe\token.dpapi"
    Exit-Verdict $me 0 'signed in (drive.appdata)'
}

$refresh = Read-RefreshTokenDpapi
if ($Action -eq 'SignOut') {
    if ($refresh) {
        $res = Invoke-DriveProbeNode @('auth-revoke') @{ refreshToken = $refresh; ownerPresent = [bool]$OwnerPresent }
        if ($res.ExitCode -ne 0 -or -not $res.Stdout -or -not (($res.Stdout | ConvertFrom-Json).revoked)) {
            Exit-Verdict $me 2 'Google did not confirm revocation; the local probe token was retained'
        }
        if (Test-FileDoPath -Path $tokenPath -PathType Leaf) { Remove-FileDoItem -Path $tokenPath -Permanent }
        Exit-Verdict $me 0 'signed out (revoked=True)'
    }
    if (Test-FileDoPath -Path $tokenPath -PathType Leaf) { Remove-FileDoItem -Path $tokenPath -Permanent }
    Exit-Verdict $me 0 'already signed out'
}

if (-not $refresh) {
    Exit-Verdict $me 2 'no stored Drive probe token (run -Action SignIn first)'
}

$nodeArgs = [Collections.Generic.List[string]]::new()
switch ($Action) {
    'Quota' { $nodeArgs.Add('quota') }
    'Inspect' { $nodeArgs.Add('inspect') }
    'CleanQueue' {
        $nodeArgs.Add('clean-queue')
        if ($IncludeFillers) { $nodeArgs.Add('--include-fillers') }
    }
    'Delete' {
        $nodeArgs.Add('delete')
        if ($FileId) { $nodeArgs.Add('--file-id'); $nodeArgs.Add($FileId) }
        if ($PacketId) { $nodeArgs.Add('--packet-id'); $nodeArgs.Add($PacketId) }
    }
    'CorruptPayload' {
        $nodeArgs.Add('corrupt-payload')
        if ($PacketId) { $nodeArgs.Add('--packet-id'); $nodeArgs.Add($PacketId) }
        if ($FileName) { $nodeArgs.Add('--file-name'); $nodeArgs.Add($FileName) }
    }
    'WriteRequest' {
        $nodeArgs.Add('write-request')
        $nodeArgs.Add('--request-action'); $nodeArgs.Add($RequestAction)
        if ($PacketId) { $nodeArgs.Add('--packet-id'); $nodeArgs.Add($PacketId) }
        if ($ResourceId) { $nodeArgs.Add('--resource-id'); $nodeArgs.Add($ResourceId) }
        if ($TargetId) { $nodeArgs.Add('--target-id'); $nodeArgs.Add($TargetId) }
        if ($TargetName) { $nodeArgs.Add('--target-name'); $nodeArgs.Add($TargetName) }
        if ($PSBoundParameters.ContainsKey('RelPath')) { $nodeArgs.Add('--path'); $nodeArgs.Add($RelPath) }
        if ($ModifiedAfter) { $nodeArgs.Add('--modified-after'); $nodeArgs.Add($ModifiedAfter) }
        if ($TtlSeconds -gt 0) { $nodeArgs.Add('--ttl-seconds'); $nodeArgs.Add([string]$TtlSeconds) }
    }
    'WriteReply' {
        $nodeArgs.Add('write-reply')
        if ($PacketId) { $nodeArgs.Add('--packet-id'); $nodeArgs.Add($PacketId) }
        if ($SourcePacketId) { $nodeArgs.Add('--in-reply-to'); $nodeArgs.Add($SourcePacketId) }
        if ($TargetId) { $nodeArgs.Add('--target-id'); $nodeArgs.Add($TargetId) }
        if ($TargetName) { $nodeArgs.Add('--target-name'); $nodeArgs.Add($TargetName) }
        if ($FileName) { $nodeArgs.Add('--file-name'); $nodeArgs.Add($FileName) }
        if ($Text) { $nodeArgs.Add('--text'); $nodeArgs.Add($Text) }
        if ($TtlSeconds -gt 0) { $nodeArgs.Add('--ttl-seconds'); $nodeArgs.Add([string]$TtlSeconds) }
    }
    'WriteCommand' {
        $nodeArgs.Add('write-command')
        $nodeArgs.Add('--mode'); $nodeArgs.Add($Mode)
        if ($PacketId) { $nodeArgs.Add('--packet-id'); $nodeArgs.Add($PacketId) }
        if ($TargetId) { $nodeArgs.Add('--target-id'); $nodeArgs.Add($TargetId) }
        if ($TargetName) { $nodeArgs.Add('--target-name'); $nodeArgs.Add($TargetName) }
        if ($SourcePacketId) { $nodeArgs.Add('--source-packet-id'); $nodeArgs.Add($SourcePacketId) }
        if ($BoxFile) { $nodeArgs.Add('--box-file'); $nodeArgs.Add($BoxFile) }
        if ($TtlSeconds -gt 0) { $nodeArgs.Add('--ttl-seconds'); $nodeArgs.Add([string]$TtlSeconds) }
        if ($Mode -eq 'wrong-key' -and $map -and $map.agent -and $map.agent.client) {
            $nodeArgs.Add('--agent-client-dir'); $nodeArgs.Add((Split-Path $map.agent.client -Parent))
        }
    }
    'MutateUnknown' {
        $nodeArgs.Add('mutate-unknown')
        if ($PacketId) { $nodeArgs.Add('--packet-id'); $nodeArgs.Add($PacketId) }
        if ($FileId) { $nodeArgs.Add('--file-id'); $nodeArgs.Add($FileId) }
        if ($TargetId) { $nodeArgs.Add('--target-id'); $nodeArgs.Add($TargetId) }
    }
    'FillQuota' {
        $nodeArgs.Add('fill-quota')
        $nodeArgs.Add('--bytes'); $nodeArgs.Add([string]$Bytes)
    }
    'ClearFill' { $nodeArgs.Add('clear-fill') }
}

$res = Invoke-DriveProbeNode $nodeArgs.ToArray() @{
    clientId     = $pair.clientId
    clientSecret = $pair.clientSecret
    refreshToken = $refresh
    labDeviceIds = @($map.nodes | ForEach-Object { $_.driveDeviceIds } | Where-Object { $_ })
    separateAccount = $SeparateAccount
    quotaTestAccount = $quotaTestAccount
}
if ($res.ExitCode -ne 0) {
    if ($res.Stderr) { Write-Host "  $($res.Stderr)" }
    $vCode = if ($res.ExitCode -eq 2) { 2 } else { 1 }
    Exit-Verdict $me $vCode "$Action failed"
}

if ($Out) {
    $parent = Split-Path $Out -Parent
    if ($parent -and -not (Test-FileDoPath -Path $parent -PathType Container)) { New-FileDoDirectory -Path $parent | Out-Null }
    [void](Write-FileDoText -Path $Out -Text ($res.Stdout + "`n") -Replace -Encoding 'utf-8')
    Write-Host "  wrote $Out"
} else {
    Write-Host "  $($res.Stdout)"
}
Exit-Verdict $me 0 $Action
