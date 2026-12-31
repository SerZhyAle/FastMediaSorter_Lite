# The release preflight's memory (FMSWIN-1619), dot-sourced by scripts/Release.ps1.
#
# dist\release-receipt.json holds one row per step (verdict, seconds, the key of its inputs) and the
# versions whose package outputs this preflight made. A passed row is reused only while its key is
# unchanged. The key is a fingerprint of the files on disk, the Sza.UiKit package included; a row that
# consumes the candidate package adds the fingerprint of that package.
# A fingerprint that cannot be taken is $null and reuses nothing.
# Plain .NET file calls: thousands of per-file reads.

# Written by the preflight itself or by ticket work, never an input of a step.
# VersionInfo.vb is rewritten with the version by every net48 build; the version is part of the key.
# Also skipped, being tracked outputs: the FileDO payload records the package build rewrites, and the
# proof producer's exe that a Go build leaves beside its sources.
$script:ReceiptIgnored = '^(PLAN|temp|dist|dev/releases|docs/releases)/|^src/My Project/VersionInfo\.vb$|^publishing/store/channel-evidence\.jsonl$|^payload/filedo/(filedo\.sha256|release\.json)$|^exchange-server/cmd/exchange-fakeproducer/exchange-fakeproducer\.exe$'

function Get-ReceiptFileHash([string]$Path) {
    $stream = [IO.File]::OpenRead($Path) # native: in-process hash
    try { return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
    finally { $stream.Dispose() }
}

function Get-ReceiptTextHash([string[]]$Lines) {
    $bytes = [Text.Encoding]::UTF8.GetBytes(($Lines -join "`n"))
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
}

# Tracked and untracked-not-ignored files by content, so committing what a dry run judged changes nothing.
function Get-ReceiptTreeFingerprint([string]$Root) {
    $previous = [Console]::OutputEncoding
    try {
        [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
        $listed = @(git -C $Root ls-files -z -co --exclude-standard)
        $listCode = $LASTEXITCODE
    } finally { [Console]::OutputEncoding = $previous }
    if ($listCode -ne 0) { return $null }
    $names = @(($listed -join "`n") -split "[`0`n]" | Where-Object { $_ -and $_ -notmatch $script:ReceiptIgnored } | Sort-Object -Unique -CaseSensitive)
    if ($names.Count -eq 0) { return $null }
    $lines = [Collections.Generic.List[string]]::new()
    foreach ($name in $names) {
        $path = [IO.Path]::Combine($Root, $name)
        if ([IO.File]::Exists($path)) { $lines.Add("$(Get-ReceiptFileHash $path)  $name") }
        elseif (-not [IO.Directory]::Exists($path)) { $lines.Add("deleted  $name") }
    }
    # The kit package is git-ignored and every build consumes it.
    $feed = [IO.Path]::Combine($Root, 'dist', 'nuget')
    if ([IO.Directory]::Exists($feed)) {
        foreach ($package in @([IO.Directory]::GetFiles($feed, 'Sza.UiKit.*.nupkg') | Sort-Object)) { # native: in-process list
            $lines.Add("$(Get-ReceiptFileHash $package)  dist/nuget/$([IO.Path]::GetFileName($package))")
        }
    }
    return Get-ReceiptTextHash $lines
}

# The files and stage folders the package build makes for one version.
function Get-ReceiptPackageOutputs([string]$Root, [string]$Version) {
    $base = "FastMediaSorter-$Version-windows-x64"
    $stages = @((Join-Path $Root "temp\build\stage\$base"), (Join-Path $Root "temp\build\stage\$base-server"))
    $files = @(foreach ($name in "$base.zip", "$base-setup.exe", "$base-server-setup.exe") {
        Join-Path $Root "dist\$name"
        Join-Path $Root "dist\$name.sha256"
    })
    return [pscustomobject]@{ Stages = $stages; Files = $files }
}

# $null unless the whole candidate is there: both stages, the ZIP and both setups.
function Get-ReceiptCandidateFingerprint([string]$Root, [string]$Version) {
    $outputs = Get-ReceiptPackageOutputs $Root $Version
    foreach ($stage in $outputs.Stages) { if (-not [IO.Directory]::Exists($stage)) { return $null } }
    foreach ($file in $outputs.Files) { if (-not [IO.File]::Exists($file)) { return $null } }
    $lines = [Collections.Generic.List[string]]::new()
    foreach ($file in $outputs.Files) { $lines.Add("$(Get-ReceiptFileHash $file)  $([IO.Path]::GetFileName($file))") }
    foreach ($stage in $outputs.Stages) {
        $inside = @([IO.Directory]::GetFiles($stage, '*', [IO.SearchOption]::AllDirectories) | Sort-Object) # native: in-process walk
        foreach ($file in $inside) {
            if ($file -like '*.log') { continue }   # a started program's log is not part of the package
            $lines.Add("$(Get-ReceiptFileHash $file)  $($file.Substring($Root.Length))")
        }
    }
    return Get-ReceiptTextHash $lines
}

function Get-ReceiptPath([string]$Root) { Join-Path $Root 'dist\release-receipt.json' }

# An unreadable receipt is an empty one: everything runs again.
function Read-ReleaseReceipt([string]$Root) {
    $receipt = @{ steps = @{}; owned = @() }
    $path = Get-ReceiptPath $Root
    if ([IO.File]::Exists($path)) {
        try {
            $read = [IO.File]::ReadAllText($path) | ConvertFrom-Json -AsHashtable # native: in-process read
            if ($read.steps) { $receipt.steps = $read.steps }
            if ($read.owned) { $receipt.owned = @($read.owned) }
        } catch { Write-Warning "The release receipt is unreadable and is ignored: $($_.Exception.Message)" }
    }
    return $receipt
}

function Save-ReleaseReceipt([string]$Root, $Receipt) {
    $path = Get-ReceiptPath $Root
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $path)) # native: in-process write
    [IO.File]::WriteAllText($path, ($Receipt | ConvertTo-Json -Depth 5)) # native: in-process write
}

# The passed row for these inputs, or $null.
function Find-ReceiptPass($Receipt, [string]$Name, [string]$Key) {
    $row = $Receipt.steps[$Name]
    if ($Key -and $row -and $row.key -ceq $Key -and $row.code -eq 0) { return $row }
    return $null
}

function Set-ReceiptStep($Receipt, [string]$Name, [string]$Key, [int]$Code, [double]$Seconds, [string]$Verdict, [string]$Version) {
    $Receipt.steps[$Name] = @{
        key = $Key; code = $Code; seconds = [Math]::Round($Seconds, 1); verdict = $Verdict
        version = $Version; at = (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')
    }
}
