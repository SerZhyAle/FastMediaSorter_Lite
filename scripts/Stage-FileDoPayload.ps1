[CmdletBinding()]
param([string]$Destination)
# The FileDO that ships beside the worker is never pinned: every run takes the freshest one and rewrites
# payload\filedo (exe + filedo.sha256 + release.json, LICENSE and THIRD-PARTY-NOTICES.txt of the same release,
# and the empty filedo.carried that marks a private copy, SIBLING-INVOCATION rule 7). Owner decision 2026-10-04: no fixing on releases,
# always build with the fresh one. The sha256 and release.json are RECORDS of what was staged this run,
# not expectations the next run must meet.
#
# Where "fresh" comes from, in order:
#   1. $env:FMS_FILEDO_EXE - an explicit filedo.exe.
#   2. The FileDO repository's own build output, <FMS_FILEDO_REPO or ..\FileDo>\exe_to_download\filedo.exe.
#   3. The latest stable GitHub release of SerZhyAle/FileDO (a clean checkout / CI has no local FileDO).
# Nothing here falls back to an older copy: if none of the three yields an exe the run fails.
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$payload = Join-Path $repoRoot 'payload\filedo'
New-Item -ItemType Directory -Path $payload -Force | Out-Null
$exe = Join-Path $payload 'filedo.exe'
$noticeFiles = @('LICENSE', 'THIRD-PARTY-NOTICES.txt')
. (Join-Path $PSScriptRoot 'lib\FileDoNotices.ps1')

$localExe = $null
if ($env:FMS_FILEDO_EXE) {
    if (-not (Test-Path -LiteralPath $env:FMS_FILEDO_EXE)) { throw "FMS_FILEDO_EXE does not exist: $env:FMS_FILEDO_EXE" }
    $localExe = (Resolve-Path -LiteralPath $env:FMS_FILEDO_EXE).Path
} else {
    $fileDoRepo = if ($env:FMS_FILEDO_REPO) { $env:FMS_FILEDO_REPO } else { Join-Path (Split-Path $repoRoot -Parent) 'FileDo' }
    $candidate = Join-Path $fileDoRepo 'exe_to_download\filedo.exe'
    if (Test-Path -LiteralPath $candidate) { $localExe = (Resolve-Path -LiteralPath $candidate).Path }
}

if ($localExe) {
    Copy-Item -LiteralPath $localExe -Destination $exe -Force
    # Beside the exe, else the repository root above its exe_to_download folder.
    foreach ($name in $noticeFiles) {
        $besideDir = Split-Path $localExe -Parent
        $found = @($besideDir, (Split-Path $besideDir -Parent)) | ForEach-Object { Join-Path $_ $name } |
            Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
        if (-not $found) { throw "No $name for the local FileDO '$localExe': a FileDO is never packaged without it." }
        Copy-Item -LiteralPath $found -Destination (Join-Path $payload $name) -Force
    }
    $binaryHash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
    $manifest = [ordered]@{ version = (Get-Item -LiteralPath $exe).VersionInfo.FileVersion; origin = 'local build'; source = $localExe; binarySha256 = $binaryHash }
} else {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $release = Invoke-RestMethod 'https://api.github.com/repos/SerZhyAle/FileDO/releases/latest' -Headers @{ 'User-Agent' = 'FMS-FileDO-Payload' }
    if ($release.tag_name -notmatch '^v\d{10}$' -or $release.draft -or $release.prerelease) { throw 'Latest FileDO release is not a stable stamped release.' }
    $asset = @($release.assets | Where-Object name -like '*-windows-x64.zip')
    if ($asset.Count -ne 1) { throw 'Expected exactly one FileDO x64 zip asset.' }
    $checksum = @($release.assets | Where-Object name -eq ($asset[0].name + '.sha256'))
    if ($checksum.Count -ne 1) { throw 'FileDO release is missing the archive checksum.' }
    # Keep the download evidence in an ignored build directory. No recursive cleanup.
    $scratch = Join-Path $repoRoot ('bin\filedo-download-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $scratch -Force | Out-Null
    $zipPath = Join-Path $scratch 'release.zip'
    $hashPath = Join-Path $scratch 'release.sha256'
    Invoke-WebRequest $asset[0].browser_download_url -OutFile $zipPath
    Invoke-WebRequest $checksum[0].browser_download_url -OutFile $hashPath
    $expected = (Get-Content -LiteralPath $hashPath -Raw).Trim().Split([char[]]" `t`r`n", [StringSplitOptions]::RemoveEmptyEntries)[0]
    if ($expected -notmatch '^[a-fA-F0-9]{64}$') { throw 'Invalid release SHA-256.' }
    if ((Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash -ne $expected) { throw 'FileDO archive SHA-256 mismatch.' }
    $archive = [IO.Compression.ZipFile]::OpenRead($zipPath)
    try {
        foreach ($name in @('filedo.exe') + $noticeFiles) {
            $entries = @($archive.Entries | Where-Object { $_.Name -ceq $name })
            if ($entries.Count -ne 1) { throw "Expected exactly one $name in release zip." }
            # Extract only these members to explicit destinations; zip paths are never used.
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entries[0], (Join-Path $payload $name), $true)
        }
    } finally { $archive.Dispose() }
    $binaryHash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
    $manifest = [ordered]@{ version = $release.tag_name; origin = 'github release'; asset = $asset[0].name; archiveSha256 = $expected.ToLowerInvariant(); binarySha256 = $binaryHash; source = $asset[0].browser_download_url }
}

# Both records are tracked files. Rewrite one only when what it says changed: a fresh Windows clone holds them
# in CRLF, and rewriting the same record in LF left the release preflight's tree dirty (git reports the
# line-ending change as a modification), which refused the tag. Written in LF, compared line-ending-blind.
function Write-PayloadRecord([string]$path, [string]$text) {
    $text = $text.Replace("`r`n", "`n")
    if (Test-Path -LiteralPath $path) {
        $current = [IO.File]::ReadAllText($path).Replace("`r`n", "`n")
        if ($current -ceq $text) { return }
    }
    [IO.File]::WriteAllText($path, $text, [Text.UTF8Encoding]::new($false))
}
Write-PayloadRecord (Join-Path $payload 'filedo.sha256') "$binaryHash  filedo.exe`n"
Write-PayloadRecord (Join-Path $payload 'release.json') (($manifest | ConvertTo-Json) + "`n")

[IO.File]::WriteAllBytes((Join-Path $payload 'filedo.carried'), [byte[]]@())

# The disk-sharing worker refuses a FileDO that has no `vd` command; say so at build time, not at the first share.
$probe = Join-Path $env:TEMP ('filedo-vd-probe-' + [Guid]::NewGuid().ToString('N') + '.jsonl')
try {
    # The probe is best-effort by design (see the finally below), but under the caller's
    # inherited $ErrorActionPreference 'Stop' a redirected native stderr line becomes a
    # terminating NativeCommandError - and a FileDO that HAS the vd command but wants a
    # verb under it answers the bare probe with exactly that. Swallow the invocation's own
    # failure; only the "Unknown command" verdict matters.
    try { & $exe vd --events $probe --no-history *> $null } catch { }
    $text = if (Test-Path -LiteralPath $probe) { Get-Content -LiteralPath $probe -Raw } else { '' }
    if ($text -match 'Unknown command') { Write-Warning ('Staged FileDO ' + $manifest.version + ' has no "vd" command: disk sharing will be refused by the worker.') }
} finally {
    Remove-Item -LiteralPath $probe -Force -ErrorAction SilentlyContinue
    # The probe's own exit code (2: usage) must not become this script's.
    $global:LASTEXITCODE = 0
}

# Copy one staged file into a deploy target. A target that already holds the same bytes is left alone:
# a FileDO started from bin\Release (a Share Manager backup or fill run, the Disk Manager, a parallel
# test, a scanner) keeps the exe open, and overwriting identical bytes is what failed a local build.
# A real change gets a short retry for a momentary hold, then an error that names the holders it can see.
function Copy-PayloadFile([string]$source, [string]$targetDir) {
    $dest = Join-Path $targetDir (Split-Path $source -Leaf)
    if (Test-Path -LiteralPath $dest) {
        $same = $false
        try {
            $same = ((Get-Item -LiteralPath $dest).Length -eq (Get-Item -LiteralPath $source).Length) -and
                ((Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash)
        } catch { $same = $false }   # an unreadable target is not proven equal: copy and let that answer
        if ($same) { return }
    }
    for ($attempt = 1; ; $attempt++) {
        try { Copy-Item -LiteralPath $source -Destination $dest -Force; return }
        catch {
            $failure = $_.Exception.Message
            if ($attempt -lt 6) { Start-Sleep -Milliseconds 500; continue }
            $prefix = Join-Path $targetDir ''
            $holders = @(Get-Process -Name 'filedo', 'filedo_win' -ErrorAction SilentlyContinue | Where-Object {
                    $p = $null; try { $p = $_.Path } catch { }
                    $p -and $p.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)
                } | ForEach-Object { '{0} (PID {1})' -f $_.ProcessName, $_.Id })
            $who = if ($holders.Count -gt 0) { 'running from there: ' + ($holders -join ', ') } else { 'no FileDO process from that folder is visible - an elevated process, a test run or a scanner may hold it' }
            throw ('Cannot replace ' + $dest + ' with a different FileDO: the file is in use (' + $who + '). Close it and build again. ' + $failure)
        }
    }
}

if ($Destination) {
    $target = Join-Path $Destination 'filedo'
    New-Item -ItemType Directory -Path $target -Force | Out-Null
    foreach ($fileName in @('filedo.exe', 'filedo.sha256', 'release.json', 'filedo.carried') + $noticeFiles) {
        Copy-PayloadFile (Join-Path $payload $fileName) $target
    }
    Add-FileDoNotices -PackageRoot $Destination
}
Write-Host ('Staged FileDO ' + $manifest.version + ' (' + $manifest.origin + '): ' + $binaryHash)
