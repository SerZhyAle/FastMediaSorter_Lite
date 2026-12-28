# Shared viewer session-log lookup (FMSWIN-1424).
# Resolves the newest DiagnosticSessionLog file (viewer-*.log) in a directory with fallback to legacy current.log,
# and supports cross-session byte-offset snapshots (a newly created viewer-*.log is read from byte 0).

if (-not (Get-Command Get-FileDoFiles -ErrorAction SilentlyContinue)) {
    . (Join-Path $PSScriptRoot 'FileDoCli.ps1')
}

function ConvertTo-ViewerLogTimestamp {
    param($Value)
    if ($null -eq $Value) { return [DateTimeOffset]::MinValue }
    if ($Value -is [DateTimeOffset]) { return $Value }
    if ($Value -is [DateTime]) { return [DateTimeOffset]$Value }
    $parsed = [DateTimeOffset]::MinValue
    if ([DateTimeOffset]::TryParse([string]$Value, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind, [ref]$parsed)) {
        return $parsed
    }
    return [DateTimeOffset]::MinValue
}

function Resolve-ViewerLogPath {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Directory,
        [switch]$FastNative
    )
    $legacy = Join-Path $Directory 'current.log'
    if ($FastNative) {
        # native: called inside sub-second timing/polling loops where spawning filedo per tick perturbs timing
        if (-not [IO.Directory]::Exists($Directory)) { return $legacy }
        $matches = @([IO.Directory]::GetFiles($Directory, 'viewer-*.log'))
        if ($matches.Count -eq 0) { return $legacy }
        $newest = $matches |
            Sort-Object -Property @{ Expression = { [IO.File]::GetLastWriteTimeUtc($_) }; Descending = $true },
                                  @{ Expression = { [IO.Path]::GetFileName($_) }; Descending = $true } |
            Select-Object -First 1
        return [string]$newest
    }
    if (-not (Test-FileDoPath -Path $Directory -PathType Container)) { return $legacy }
    $files = @(Get-FileDoFiles -Path $Directory -Name 'viewer-*.log' -Depth 1 -Sort mtime -Descending)
    if ($files.Count -eq 0) { return $legacy }
    $newest = $files |
        Sort-Object -Property @{ Expression = { ConvertTo-ViewerLogTimestamp $_.modTime }; Descending = $true },
                              @{ Expression = { [string]$_.name }; Descending = $true } |
        Select-Object -First 1
    return [string]$newest.fullPath
}

function Get-ViewerLogSnapshot {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Directory,
        [switch]$FastNative
    )
    $path = Resolve-ViewerLogPath -Directory $Directory -FastNative:$FastNative
    $size = [long]0
    if ($FastNative) {
        # native: paired with -FastNative polling loop
        if ([IO.File]::Exists($path)) { $size = [long]([IO.FileInfo]::new($path).Length) }
    } else {
        if (Test-FileDoPath -Path $path -PathType Leaf) { $size = [long](Get-FileDoInfo -Path $path).sizeBytes }
    }
    [pscustomobject]@{
        Directory = $Directory
        Path      = $path
        SizeBytes = $size
    }
}

function Read-ViewerLogNewText {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Snapshot,
        [switch]$FastNative
    )
    $path = Resolve-ViewerLogPath -Directory $Snapshot.Directory -FastNative:$FastNative
    # native: live shared-read with FileShare.ReadWrite|Delete and byte-offset seek on active viewer log
    if (-not [IO.File]::Exists($path)) { return '' }
    $sameFile = [string]::Equals($path, [string]$Snapshot.Path, [StringComparison]::OrdinalIgnoreCase)
    $from = if ($sameFile) { [long]$Snapshot.SizeBytes } else { [long]0 }
    $stream = [IO.FileStream]::new($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, ([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
    try {
        if ($sameFile -and $stream.Length -eq $from) { return '' }
        # A log that got shorter was rolled over, and a new viewer-*.log has $from = 0: read all of it.
        if ($stream.Length -ge $from) { [void]$stream.Seek($from, [IO.SeekOrigin]::Begin) }
        $reader = [IO.StreamReader]::new($stream, [Text.Encoding]::UTF8, $true)
        return $reader.ReadToEnd()
    }
    finally {
        $stream.Dispose()
    }
}
