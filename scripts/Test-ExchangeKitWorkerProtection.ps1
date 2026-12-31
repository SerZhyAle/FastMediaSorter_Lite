<#
.SYNOPSIS
    Proves blocked paths, Recycle Bin deletion and kept file dates of the share worker packed in Sza.ExchangeKit.

.DESCRIPTION
    A host with nothing but the packed Sza.ExchangeKit + Sza.ExchangeKit.Core from dist/nuget: takes the assemblies and
    the worker out of the packages, starts that worker on its own pipe and data folder, serves one writable root that
    holds a blocked folder and a junction to it, and drives it over real SFTP on loopback (WORKER-IPC 0.21 items A-D):
      - both capabilities and roots[].recycleBin are reported before anything is deleted;
      - list, read, write, delete and rename of the blocked folder are refused, directly and through the junction,
        while the same operations beside it work;
      - a file removed over SFTP is found in the Recycle Bin with its content;
      - a modified time sent over SFTP after an upload is applied, reads back within 2 s and survives the rename;
      - a relative blocked path refuses the request, and a request without the list serves the folder again (the
        control that shows the refusals come from the list).
    The served root is a scratch folder under temp, or a whole drive with -DriveRoot. The worker, the scratch folder
    and the test's own Recycle Bin records are removed. The data folder is seeded lanOnly, so no router is asked.

.PARAMETER Version
    Package version; default is the newest Sza.ExchangeKit in dist/nuget.

.PARAMETER DriveRoot
    Serve this drive root (X:\) instead of a scratch folder. Only an empty disposable volume is accepted, such as a
    mounted VHDX: the root is served writable on the network for the seconds the check takes.

.NOTES
    Exit codes (CHECK-VERDICT): 0 pass, 1 a check failed, 2 could not verify (package, SSH.NET or worker missing).
#>
[CmdletBinding()]
param(
    [string]$Version = '',
    [string]$DriveRoot = '',
    [string]$HostWork = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
$check = 'Test-ExchangeKitWorkerProtection'

# --- the host process: loads the packaged assemblies, so their files are free again when it ends ---------------
if ($HostWork) {
    $script:failed = 0
    function Confirm-That([string]$What, [bool]$Holds, [string]$Actual = '') {
        if ($Holds) { Write-Host "  ok    $What" } else { $script:failed++; Write-Host "  FAIL  $What $Actual" }
    }
    # Refused means the server answered "permission denied"; a dropped connection or a missing path is not a refusal.
    function Confirm-Refused([string]$What, [scriptblock]$Action) {
        $actual = 'it was allowed'
        try { [void](& $Action) } catch {
            $inner = $_.Exception
            while ($inner.InnerException) { $inner = $inner.InnerException }
            $actual = "$($inner.GetType().Name): $($inner.Message)"
        }
        Confirm-That "refused: $What" ($actual -like 'SftpPermissionDeniedException*') "(actual: $actual)"
    }

    try {
        $plan = Read-FileDoText -Path (Join-Path $HostWork 'plan.json') | ConvertFrom-Json
        foreach ($dll in $plan.assemblies) { [void][Reflection.Assembly]::LoadFrom($dll) }

        $options = [ExchangeKitShareWorkerOptions]::new()
        $options.WorkerPath = $plan.worker
        $options.DataDir = $plan.dataDir
        $options.PipeName = $plan.pipe
        $worker = [ExchangeKitShareWorker]::new($options)
        $first = $worker.EnsureRunning()
        if ($null -eq $first) { throw 'the packaged worker did not answer' }
        Confirm-That 'status.blockedPathsSupported' $first.Status.BlockedPathsSupported
        Confirm-That 'status.recycleDeleteSupported' $first.Status.RecycleDeleteSupported

        $folder = [ExchangeKitSharedFolder]::new()
        $folder.Name = 'drive'
        $folder.HostPath = $plan.served
        $folders = [ExchangeKitSharedFolder[]]@($folder)

        $relative = $worker.SetSharedFolders($folders, [string[]]@('relative\secret'), 5000)
        Confirm-That 'a relative blocked path refuses the request' (-not $relative.Ok)

        $set = $worker.SetSharedFolders($folders, [string[]]@($plan.blocked), 5000)
        if (-not $set.Ok) { throw "SetSharedFolders: $($set.ErrorText)" }
        $started = $worker.StartSharing()
        if (-not $started.Ok -or -not $started.Status.Running) { throw "StartSharing: $($started.ErrorText) $($started.Status.LastStartError)" }
        Confirm-That 'roots[0].recycleBin is reported before a delete' ($started.Status.Roots.Count -eq 1 -and $started.Status.Roots[0].RecycleBin)

        $connect = {
            param($Status)
            $client = [Renci.SshNet.SftpClient]::new('127.0.0.1', $Status.ListenPort, $Status.Username, $Status.Password)
            $client.OperationTimeout = [TimeSpan]::FromSeconds(10)
            $client.Connect()
            $client
        }
        $base = '/drive' + $plan.sub
        $sftp = & $connect $started.Status
        try {
            $names = @($sftp.ListDirectory($base) | ForEach-Object Name)
            Confirm-That 'the served root lists its open file' ($names -contains 'open.txt') "(names: $($names -join ', '))"
            Confirm-That 'the open file reads' ($sftp.ReadAllText("$base/open.txt") -ceq 'open')
            $sftp.WriteAllText("$base/written.txt", 'written')
            Confirm-That 'a new file is written beside the blocked folder' ($sftp.ReadAllText("$base/written.txt") -ceq 'written')

            # The order every client uses: upload under a temporary name, send the date, read it back, rename.
            $date = [datetime]::new(2020, 2, 29, 12, 34, 56, [DateTimeKind]::Utc)
            $sftp.WriteAllText("$base/dated.part", 'dated')
            $sftp.SetLastWriteTimeUtc("$base/dated.part", $date)
            $back = $sftp.GetAttributes("$base/dated.part").LastWriteTimeUtc
            Confirm-That 'a date sent over SFTP reads back within 2 s' ([Math]::Abs(($back - $date).TotalSeconds) -le 2) "(read back: $($back.ToString('o')))"
            $sftp.RenameFile("$base/dated.part", "$base/dated.txt")
            $onDisk = [IO.File]::GetLastWriteTimeUtc((Join-Path ([IO.Path]::GetDirectoryName($plan.deletedPath)) 'dated.txt')) # native: read-back inside the host process
            Confirm-That 'the date is on disk after the rename' ([Math]::Abs(($onDisk - $date).TotalSeconds) -le 2) "(on disk: $($onDisk.ToString('o')))"

            foreach ($way in 'secret', 'SECRET', 'junction', 'open/../secret') {
                Confirm-Refused "list $way" { $sftp.ListDirectory("$base/$way") }
                Confirm-Refused "read $way/key.txt" { $sftp.ReadAllText("$base/$way/key.txt") }
                Confirm-Refused "write $way/new.txt" { $sftp.WriteAllText("$base/$way/new.txt", 'x') }
                Confirm-Refused "delete $way/key.txt" { $sftp.DeleteFile("$base/$way/key.txt") }
            }
            Confirm-Refused 'rename of the blocked folder' { $sftp.RenameFile("$base/secret", "$base/moved") }
            $held = @([IO.Directory]::GetFiles($plan.blocked)) # native: read-back of the blocked folder inside the host process
            Confirm-That 'the blocked folder is unchanged on disk' ($held.Count -eq 1 -and [IO.File]::ReadAllText($held[0]) -ceq 'secret') # native: same read-back

            $sftp.DeleteFile("$base/$($plan.deleted)")
            $gone = -not [IO.File]::Exists($plan.deletedPath) # native: same read-back
            # A $I record holds the original path in UTF-16; its $R twin holds the content.
            $bin = Join-Path ([IO.Path]::GetPathRoot($plan.deletedPath)) ('$Recycle.Bin\' + [Security.Principal.WindowsIdentity]::GetCurrent().User.Value)
            $records = @()
            if ([IO.Directory]::Exists($bin)) { # native: the bin is a protected system folder read by record name
                $records = @([IO.Directory]::GetFiles($bin, '$I*' + [IO.Path]::GetExtension($plan.deletedPath)) |
                    Where-Object { [Text.Encoding]::Unicode.GetString([IO.File]::ReadAllBytes($_)).Contains($plan.deletedPath) })
            }
            Confirm-That 'the file deleted over SFTP left the folder' $gone
            $content = if ($records.Count -eq 1) { [IO.File]::ReadAllText((Join-Path $bin ('$R' + [IO.Path]::GetFileName($records[0]).Substring(2)))) } else { '' }
            Confirm-That 'it is in the Recycle Bin with its content' ($content -ceq 'bin me') "(records: $($records.Count))"
            foreach ($record in $records) { # native: removes this test's own two bin files, named by the record above
                [IO.File]::Delete((Join-Path $bin ('$R' + [IO.Path]::GetFileName($record).Substring(2))))
                [IO.File]::Delete($record)
            }
            Confirm-That 'the connection outlived the refusals' $sftp.IsConnected
        } finally { $sftp.Dispose() }

        $plain = $worker.SetSharedFolders($folders)
        if (-not $plain.Ok) { throw "SetSharedFolders without the list: $($plain.ErrorText)" }
        $sftp = & $connect $worker.TryStatus(2000).Status
        try {
            Confirm-That 'control: a request without the list drops it' ($sftp.ReadAllText("$base/secret/key.txt") -ceq 'secret')
        } finally { $sftp.Dispose() }
        [void]$worker.StopSharing()
    } catch {
        Write-Host "  $($_.Exception.Message) (line $($_.InvocationInfo.ScriptLineNumber))"
        exit 2
    }
    exit ([int]($script:failed -gt 0))
}

# --- the runner: prepares the packages and the served root, and always cleans up --------------------------------
trap {
    Write-Host "  $($_.Exception.Message) (line $($_.InvocationInfo.ScriptLineNumber))"
    Exit-Verdict $check 2 'the check could not run'
}
$feed = Join-Path $root 'dist\nuget'
if (-not $Version) {
    $newest = Get-FileDoFiles -Path $feed -Name 'Sza.ExchangeKit.*.nupkg' -Depth 1 |
        ForEach-Object { if ([IO.Path]::GetFileName([string]$_.path) -match '^Sza\.ExchangeKit\.(\d[\d.]*)\.nupkg$') { [version]$Matches[1] } } |
        Sort-Object -Descending | Select-Object -First 1
    if (-not $newest) { Exit-Verdict $check 2 "no Sza.ExchangeKit package in $feed" }
    $Version = "$newest"
}
Write-Subject $check "worker and assemblies of Sza.ExchangeKit $Version; $(Get-TreeLabel $root)"

$outer = Join-Path $feed "Sza.ExchangeKit.$Version.nupkg"
$cache = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget\packages' }
$ssh = @( # SSH.NET with its dependencies, as restored for this repository; the driver of the check, not its subject
    (Join-Path $cache 'microsoft.extensions.dependencyinjection.abstractions\8.0.2\lib\net8.0\Microsoft.Extensions.DependencyInjection.Abstractions.dll')
    (Join-Path $cache 'microsoft.extensions.logging.abstractions\8.0.3\lib\net8.0\Microsoft.Extensions.Logging.Abstractions.dll')
    (Join-Path $cache 'bouncycastle.cryptography\2.7.0\lib\net6.0\BouncyCastle.Cryptography.dll')
    (Join-Path $cache 'ssh.net\2026.0.0\lib\net10.0\Renci.SshNet.dll')
)
foreach ($file in @($outer) + $ssh) {
    if (-not (Test-FileDoPath -Path $file -PathType Leaf)) { Exit-Verdict $check 2 "missing: $file" }
}

$id = [guid]::NewGuid().ToString('N').Substring(0, 8)
$work = Join-Path $root "temp\exchangekit-protection-$id"
$pipe = "fms-kit-protection-$id"
$sub = ''
$served = Join-Path $work 'served'
if ($DriveRoot) {
    $served = [IO.Path]::GetPathRoot([IO.Path]::GetFullPath($DriveRoot))
    if ($served -ne [IO.Path]::GetFullPath($DriveRoot)) { Exit-Verdict $check 2 "-DriveRoot is not a drive root: $DriveRoot" }
    $foreign = @([IO.Directory]::GetFileSystemEntries($served) | Where-Object { [IO.Path]::GetFileName($_) -notin '$RECYCLE.BIN', 'System Volume Information' }) # native: emptiness guard on a drive root
    if ($foreign.Count -gt 0) { Exit-Verdict $check 2 "$served is not empty; only a disposable volume is served" }
    $sub = "/protection-$id"
}
$scene = if ($sub) { Join-Path $served $sub.Substring(1) } else { $served }
$deleted = "delete-$id.txt"

$code = 2
try {
    $data = Join-Path $work 'data'
    $blocked = Join-Path $scene 'secret'
    [void](New-FileDoDirectory -Path @($data, $blocked))
    [void](Write-FileDoText -Path (Join-Path $data 'settings.json') -Text '{"lanOnly":true}')
    [void](Write-FileDoText -Path (Join-Path $scene 'open.txt') -Text 'open')
    [void](Write-FileDoText -Path (Join-Path $scene $deleted) -Text 'bin me')
    [void](Write-FileDoText -Path (Join-Path $blocked 'key.txt') -Text 'secret')
    [void](New-FileDoLink -Path (Join-Path $scene 'junction') -Target $blocked -Junction -Permanent)

    $lib = 'lib/net10.0-windows7.0'
    $workerExe = Join-Path $work 'fms-share-worker.exe'
    $nuspec = Join-Path $work 'outer.nuspec'
    Expand-FileDoArchiveEntry -ArchivePath $outer -EntryPath 'Sza.ExchangeKit.nuspec' -Destination $nuspec | Out-Null
    $coreVersion = [regex]::Match((Read-FileDoText -Path $nuspec), 'id="Sza\.ExchangeKit\.Core" version="\[?([\d.]+)').Groups[1].Value
    if (-not $coreVersion) { throw "Sza.ExchangeKit $Version names no Sza.ExchangeKit.Core dependency" }
    $core = Join-Path $feed "Sza.ExchangeKit.Core.$coreVersion.nupkg"
    $coreDll = Join-Path $work 'Sza.ExchangeKit.Core.dll'
    $outerDll = Join-Path $work 'Sza.ExchangeKit.dll'
    Expand-FileDoArchiveEntry -ArchivePath $core -EntryPath "$lib/Sza.ExchangeKit.Core.dll" -Destination $coreDll | Out-Null
    Expand-FileDoArchiveEntry -ArchivePath $outer -EntryPath "$lib/Sza.ExchangeKit.dll" -Destination $outerDll | Out-Null
    Expand-FileDoArchiveEntry -ArchivePath $outer -EntryPath 'tools/fms-share-worker/fms-share-worker.exe' -Destination $workerExe | Out-Null

    $plan = [ordered]@{
        assemblies = @($ssh + $coreDll + $outerDll); worker = $workerExe; dataDir = $data; pipe = $pipe
        served = $served; sub = $sub; blocked = $blocked; deleted = $deleted; deletedPath = (Join-Path $scene $deleted)
    }
    [void](Write-FileDoText -Path (Join-Path $work 'plan.json') -Text ($plan | ConvertTo-Json))
    & (Join-Path $PSHOME 'pwsh.exe') -NoProfile -File $PSCommandPath -HostWork $work
    $code = $LASTEXITCODE
} finally {
    foreach ($proc in @(Get-FileDoProcessDetails -Name 'fms-share-worker.exe' | Where-Object { ([string]$_.commandLine).Contains($pipe) })) {
        try { [void](Stop-FileDoProcess -ProcessId ([int]$proc.pid) -Name 'fms-share-worker' -Force) } catch { }
        [void](Wait-FileDoPid -ProcessId ([int]$proc.pid) -Timeout '5s')
    }
    # The junction goes first, as a link, so nothing below it is ever walked.
    $junction = Join-Path $scene 'junction'
    if ([IO.Directory]::Exists($junction)) { [IO.Directory]::Delete($junction) } # native: removes the link only, never its target
    if ($sub) { Remove-FileDoItem -Path $scene -Permanent -IgnoreErrors }
    Remove-FileDoItem -Path $work -Permanent -IgnoreErrors
}
Exit-Verdict $check $code "Sza.ExchangeKit $Version, served $(if ($sub) { "drive root $served" } else { 'a scratch folder' })"
