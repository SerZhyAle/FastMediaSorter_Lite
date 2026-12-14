<#
.SYNOPSIS
    Lets the lab orchestrator reach this Windows machine over SSH with a key (FMSWIN-0724, the outer layer of
    W25). The owner runs it once, elevated, on the lab node itself; nothing else on the machine changes.

.DESCRIPTION
    Adds one public key to %ProgramData%\ssh\administrators_authorized_keys (the file the Windows OpenSSH
    server reads for members of the Administrators group) and sets the ACL that file must have: SYSTEM and
    Administrators full control, inheritance off. It is idempotent: a key already there is not added twice.
    It refuses to run unelevated, and it does not install, start or open anything - the OpenSSH server must
    already be running (Get-Service sshd).

    -PublicKey takes the key text ("ssh-ed25519 AAAA.. comment") or a path to a .pub file. -WhatIf shows what
    would change.

.EXAMPLE
    pwsh -NoProfile -File Grant-LabSshKey.ps1 -PublicKey C:\Users\me\Downloads\lab-orchestrator.pub

.NOTES
    Exit codes: 0 the key is in place (added now or already there); 1 refused (not elevated, no sshd, not a
    public key); 2 the file or its ACL could not be written.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][string]$PublicKey
)

$ErrorActionPreference = 'Stop'

$principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host 'Grant-LabSshKey: refused - run it from an elevated PowerShell (Run as administrator).'
    exit 1
}
$sshd = Get-Service -Name sshd -ErrorAction SilentlyContinue
if (-not $sshd) {
    Write-Host 'Grant-LabSshKey: refused - the OpenSSH server (sshd) is not installed on this machine.'
    exit 1
}

$keyText = if (Test-Path -LiteralPath $PublicKey -PathType Leaf) { (Get-Content -LiteralPath $PublicKey -Raw).Trim() } else { $PublicKey.Trim() }
if ($keyText -notmatch '^(ssh-ed25519|ssh-rsa|ecdsa-sha2-nistp(256|384|521)|sk-ssh-ed25519@openssh\.com) [A-Za-z0-9+/=]+( .*)?$') {
    Write-Host 'Grant-LabSshKey: refused - that is not one OpenSSH public key line (a private key is never accepted).'
    exit 1
}
$keyBody = ($keyText -split ' ')[1]

$file = Join-Path $env:ProgramData 'ssh\administrators_authorized_keys'
try {
    $existing = if (Test-Path -LiteralPath $file) { @(Get-Content -LiteralPath $file) } else { @() }
    $already = @($existing | Where-Object { ($_ -split ' ')[1] -eq $keyBody }).Count -gt 0
    if (-not $already) {
        if ($PSCmdlet.ShouldProcess($file, 'add the lab public key')) {
            $lines = @($existing | Where-Object { $_.Trim() }) + $keyText
            [IO.File]::WriteAllText($file, ($lines -join "`r`n") + "`r`n", [Text.UTF8Encoding]::new($false))
        }
    }
    if ($PSCmdlet.ShouldProcess($file, 'set the ACL sshd requires (SYSTEM and Administrators only)')) {
        $acl = [Security.AccessControl.FileSecurity]::new()
        $acl.SetAccessRuleProtection($true, $false)
        foreach ($sid in @('S-1-5-18', 'S-1-5-32-544')) {
            $id = [Security.Principal.SecurityIdentifier]::new($sid)
            $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($id, 'FullControl', 'Allow'))
        }
        $acl.SetOwner([Security.Principal.SecurityIdentifier]::new('S-1-5-32-544'))
        Set-Acl -LiteralPath $file -AclObject $acl
    }
} catch {
    Write-Host "Grant-LabSshKey: failed - $($_.Exception.Message)"
    exit 2
}

$state = if ($already) { 'was already there' } else { 'added' }
Write-Host "Grant-LabSshKey: done - the key $state; sshd is $($sshd.Status). Nothing else was changed."
exit 0
