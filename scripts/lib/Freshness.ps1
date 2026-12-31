<#
.SYNOPSIS
    Staleness of the local Sza.UiKit package and of prebuilt test outputs against their sources (FMSWIN-1617).

.DESCRIPTION
    Every function answers a list of problem lines, each naming the stale file; an empty list is fresh.
    The package is judged by the source stamp Pack-UiKit writes beside it (<nupkg>.sources, one
    "sha256  path" line per file); without a stamp, by file times. A test output is judged by file
    times, the way MSBuild decides to recompile: the sources of the test project and of every project
    it references against the assembly each one left in the output folder.
    Plain .NET file calls: hundreds of per-file reads must stay inside the 5 second limit.
#>

function Get-FreshnessRelative([string]$Root, [string]$Path) {
    return [IO.Path]::GetRelativePath($Root, $Path).Replace('\', '/')
}

function Get-FreshnessTree([string]$Directory) {
    if (-not [IO.Directory]::Exists($Directory)) { return }
    foreach ($file in [IO.Directory]::EnumerateFiles($Directory, '*', [IO.SearchOption]::AllDirectories)) { # native: in-process walk
        if ($file.Substring($Directory.Length) -notmatch '[\\/](bin|obj)[\\/]') { $file }
    }
}

function Get-FreshnessHash([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($Path) # native: in-process hash
    try { return [Convert]::ToHexString($sha.ComputeHash($stream)).ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}

function Get-KitSourceStamp([string]$Root) {
    $Root = [IO.Path]::GetFullPath($Root)
    $stamp = [Collections.Generic.SortedDictionary[string, string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($file in Get-FreshnessTree (Join-Path $Root 'src\UiKit')) {
        $stamp[(Get-FreshnessRelative $Root $file)] = Get-FreshnessHash $file
    }
    return $stamp
}

function ConvertTo-KitStampText($Stamp) {
    return (@($Stamp.Keys | ForEach-Object { "$($Stamp[$_])  $_" }) -join "`n") + "`n"
}

function Get-KitPackagePath([string]$Root) {
    $project = [xml][IO.File]::ReadAllText((Join-Path $Root 'src\UiKit\Sza.UiKit.vbproj')) # native: in-process read
    $version = @($project.SelectNodes("//*[local-name()='Version']"))[0].InnerText
    $version = @($version.Split('.') | ForEach-Object { [long]$_ }) -join '.'
    return Join-Path $Root "dist\nuget\Sza.UiKit.$version.nupkg"
}

function Get-KitPackageProblems([string]$Root) {
    $Root = [IO.Path]::GetFullPath($Root)
    $package = Get-KitPackagePath $Root
    $name = Get-FreshnessRelative $Root $package
    if (-not [IO.File]::Exists($package)) { return "$name is missing" }
    $stampPath = "$package.sources"
    if (-not [IO.File]::Exists($stampPath)) {
        $packed = [IO.File]::GetLastWriteTimeUtc($package)
        foreach ($file in Get-FreshnessTree (Join-Path $Root 'src\UiKit')) {
            if ([IO.File]::GetLastWriteTimeUtc($file) -gt $packed) {
                return "$name is older than its source $(Get-FreshnessRelative $Root $file)"
            }
        }
        return
    }
    $packedStamp = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($line in [IO.File]::ReadAllLines($stampPath)) { # native: in-process read
        if ($line -match '^([0-9a-f]{64})  (.+)$') { $packedStamp[$Matches[2]] = $Matches[1] }
    }
    $current = Get-KitSourceStamp $Root
    foreach ($key in $current.Keys) {
        if (-not $packedStamp.ContainsKey($key)) { return "$name was packed without the source $key" }
        if ($packedStamp[$key] -cne $current[$key]) { return "$name was packed from an older $key" }
    }
    foreach ($key in $packedStamp.Keys) {
        if (-not $current.ContainsKey($key)) { return "$name was packed from the removed source $key" }
    }
}

# MSBuild item globs: ** spans folders, * stays inside one.
function Resolve-FreshnessItems([string]$ProjectDir, [string]$Spec) {
    foreach ($part in $Spec.Split(';', [StringSplitOptions]::RemoveEmptyEntries)) {
        if ($part.Contains('$(') -or $part.Contains('@(')) { continue }
        $full = [IO.Path]::GetFullPath([IO.Path]::Combine($ProjectDir, $part.Trim().Replace('\', '/')))
        $star = $full.IndexOf('*')
        if ($star -lt 0) { if ([IO.File]::Exists($full)) { $full }; continue }
        $base = $full.Substring(0, $full.LastIndexOf([IO.Path]::DirectorySeparatorChar, $star))
        $pattern = '^' + [regex]::Escape($full.Replace('\', '/')).Replace('\*\*/', '(.*/)?').Replace('\*\*', '.*').Replace('\*', '[^/]*') + '$'
        foreach ($file in Get-FreshnessTree $base) { if ($file.Replace('\', '/') -match $pattern) { $file } }
    }
}

function Get-FreshnessProject([string]$ProjectPath) {
    $dir = Split-Path -Parent $ProjectPath
    $xml = [xml][IO.File]::ReadAllText($ProjectPath) # native: in-process read
    $items = { param($kind) @($xml.SelectNodes("//*[local-name()='ItemGroup']/*[local-name()='$kind']")) }
    $files = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $defaultsOff = @($xml.SelectNodes("//*[local-name()='EnableDefaultCompileItems' or local-name()='EnableDefaultItems']") |
        Where-Object { $_.InnerText -eq 'false' }).Count -gt 0
    if (-not $defaultsOff) {
        foreach ($file in Get-FreshnessTree $dir) { if ($file -match '\.(vb|cs|xaml|resx)$') { [void]$files.Add($file) } }
        foreach ($kind in 'Compile', 'EmbeddedResource', 'Page') {
            foreach ($item in & $items $kind) {
                if ($item.GetAttribute('Remove')) { foreach ($f in Resolve-FreshnessItems $dir $item.GetAttribute('Remove')) { [void]$files.Remove($f) } }
            }
        }
    }
    foreach ($kind in 'Compile', 'EmbeddedResource', 'Page', 'Resource', 'ApplicationDefinition') {
        foreach ($item in & $items $kind) {
            if (-not $item.GetAttribute('Include')) { continue }
            $excluded = @(if ($item.GetAttribute('Exclude')) { Resolve-FreshnessItems $dir $item.GetAttribute('Exclude') })
            $skip = [Collections.Generic.HashSet[string]]::new([string[]]$excluded, [StringComparer]::OrdinalIgnoreCase)
            foreach ($f in Resolve-FreshnessItems $dir $item.GetAttribute('Include')) { if (-not $skip.Contains($f)) { [void]$files.Add($f) } }
        }
    }
    [void]$files.Add($ProjectPath)
    $assembly = @($xml.SelectNodes("//*[local-name()='AssemblyName']"))
    return [pscustomobject]@{
        Assembly = if ($assembly.Count) { $assembly[0].InnerText } else { [IO.Path]::GetFileNameWithoutExtension($ProjectPath) }
        # VersionInfo.vb is rewritten with a new stamp by every net48 build; it is not an edit.
        Files = @($files | Where-Object { [IO.Path]::GetFileName($_) -ne 'VersionInfo.vb' })
        References = @(& $items 'ProjectReference' | ForEach-Object { $_.GetAttribute('Include') } | Where-Object { $_ } |
            ForEach-Object { [IO.Path]::GetFullPath([IO.Path]::Combine($dir, $_.Replace('\', '/'))) })
    }
}

function Get-TestOutputProblems([string]$Root, [string]$Project, [string]$Assembly) {
    $Root = [IO.Path]::GetFullPath($Root)
    $Assembly = [IO.Path]::GetFullPath($Assembly, $Root)
    $outDir = Split-Path -Parent $Assembly
    $output = Get-FreshnessRelative $Root $Assembly
    $queue = [Collections.Generic.Queue[string]]::new()
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $first = [IO.Path]::GetFullPath($Project, $Root)
    $queue.Enqueue($first)
    while ($queue.Count -gt 0) {
        $path = $queue.Dequeue()
        if (-not $seen.Add($path) -or -not [IO.File]::Exists($path)) { continue }
        $info = Get-FreshnessProject $path
        foreach ($reference in $info.References) { $queue.Enqueue($reference) }
        $built = if ($path -eq $first) { $Assembly } else { Join-Path $outDir "$($info.Assembly).dll" }
        # A reference of another target framework leaves no assembly here.
        if (-not [IO.File]::Exists($built)) { continue }
        $time = [IO.File]::GetLastWriteTimeUtc($built)
        foreach ($file in $info.Files) {
            if ([IO.File]::GetLastWriteTimeUtc($file) -gt $time) {
                return "$(Get-FreshnessRelative $Root $built) is older than its source $(Get-FreshnessRelative $Root $file)"
            }
        }
    }
    # A repacked kit does not recompile a consumer whose API did not change, so compare the bytes.
    $kit = Join-Path $outDir 'Sza.UiKit.dll'
    if (-not [IO.File]::Exists($kit)) { return }
    $package = Get-KitPackagePath $Root
    if (-not [IO.File]::Exists($package)) { return }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($package)
    try {
        $entry = @($zip.Entries | Where-Object { $_.FullName -like 'lib/*/Sza.UiKit.dll' })
        if (-not $entry.Count) { return }
        $sha = [Security.Cryptography.SHA256]::Create()
        $stream = $entry[0].Open()
        try { $packedHash = [Convert]::ToHexString($sha.ComputeHash($stream)).ToLowerInvariant() }
        finally { $stream.Dispose(); $sha.Dispose() }
    } finally { $zip.Dispose() }
    if ((Get-FreshnessHash $kit) -cne $packedHash) {
        return "$output carries a Sza.UiKit.dll other than the one in $(Get-FreshnessRelative $Root $package)"
    }
}
