<#
.SYNOPSIS
    Shared immutability guard, sidecar helper, and version-scoped cache cleanup for Pack-*Kit.ps1 (FMSWIN-1314).

.DESCRIPTION
    Dot-sourced alongside scripts/lib/FileDoCli.ps1 by scripts/Pack-UiKit.ps1, scripts/Pack-ExchangeKit.ps1,
    scripts/Pack-ScheduledKit.ps1, and scripts/Pack-FileEngineKit.ps1. Compatible with both PowerShell 7 and
    Windows PowerShell 5.1.

    Prevents same-version NuGet repacks from silently overwriting an existing <id>.<version>.nupkg in the local
    feed or poisoning the shared NuGet global-packages cache across repositories:
      - Raw SHA-256 match => 'identical' (keep existing feed package and sidecar untouched).
      - Raw SHA-256 mismatch, all normalized zip entry paths and raw entry bytes identical (zip entry timestamps
        only) => 'content-identical' (keep existing feed package and sidecar untouched).
      - Any differing, added, or removed entry, or an unreadable existing archive => 'different':
        refuse (Action = 'refuse') unless -AllowOverwriteSameVersion is specified (dev-only override).
      - Checks both the local feed (<feed>\<id>.<version>.nupkg) and the exact version entry in NuGet's
        global-packages cache (<global-packages>\<id_lower>\<version_lower>\<id_lower>.<version_lower>.nupkg).
      - Clears only <global-packages>\<id_lower>\<version_lower> on install/overwrite so other cached versions
        used by sibling repositories remain intact.
#>

Add-Type -AssemblyName System.IO.Compression.FileSystem

# NuGet drops leading zeros of numeric segments in the nuspec and the file name (26.1227.0756 -> 26.1227.756);
# the project and sza-library.json keep the date-time form. Every kit pack names its package with this form.
function Get-NuGetVersion([string]$Version) {
    if ($Version -notmatch '^\d+(\.\d+)*$') { return $Version }
    return (@($Version.Split('.') | ForEach-Object { [long]$_ }) -join '.')
}

function Get-NuGetGlobalPackagesDir {
    param(
        [string]$ScriptLabel = 'Pack-Kit'
    )
    $locals = & dotnet nuget locals global-packages -l
    if ($LASTEXITCODE -ne 0) {
        Write-Host "${ScriptLabel}: FAIL (dotnet nuget locals global-packages -l failed)"
        return $null
    }
    $globalPackages = $null
    foreach ($line in $locals) {
        if ($line -is [string] -and $line.StartsWith('global-packages:', [StringComparison]::Ordinal)) {
            $globalPackages = $line.Substring('global-packages:'.Length).Trim()
        }
    }
    if (-not $globalPackages) {
        Write-Host "${ScriptLabel}: FAIL (no global-packages folder in the dotnet nuget locals output)"
        return $null
    }
    return $globalPackages
}

function Test-KitPackageIdentityToken {
    param(
        [Parameter(Mandatory)][string]$PackageId,
        [Parameter(Mandatory)][string]$Version
    )
    if ($PackageId -notmatch '^[A-Za-z0-9._-]+$' -or $PackageId.Contains('..')) { return $false }
    if ($Version -notmatch '^[A-Za-z0-9._+-]+$' -or $Version.Contains('..')) { return $false }
    return $true
}

function Get-KitPackageEntryHashes {
    param(
        [Parameter(Mandatory)][string]$ArchivePath
    )
    $full = [IO.Path]::GetFullPath($ArchivePath)
    $map = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
    $zip = $null
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $zip = [IO.Compression.ZipFile]::OpenRead($full)
        foreach ($entry in $zip.Entries) {
            $norm = ([string]$entry.FullName).Replace('\', '/')
            if ($norm.EndsWith('/', [StringComparison]::Ordinal)) { continue }
            if ($map.ContainsKey($norm)) {
                throw "duplicate archive entry '$norm' in $full"
            }
            $stream = $null
            try {
                $stream = $entry.Open()
                $hashBytes = $sha.ComputeHash($stream)
                $hex = [BitConverter]::ToString($hashBytes).Replace('-', '').ToLowerInvariant()
                $map[$norm] = $hex
            } finally {
                if ($null -ne $stream) { $stream.Dispose() }
            }
        }
        return $map
    } finally {
        if ($null -ne $zip) { $zip.Dispose() }
        $sha.Dispose()
    }
}

function Compare-KitPackageArchive {
    param(
        [Parameter(Mandatory)][string]$ExistingPath,
        [Parameter(Mandatory)][string]$StagedPath
    )
    $existingHash = Get-FileDoSha256 -Path $ExistingPath
    $stagedHash = Get-FileDoSha256 -Path $StagedPath
    if ($existingHash -ceq $stagedHash) {
        return [pscustomobject]@{
            Status       = 'identical'
            ExistingHash = $existingHash
            StagedHash   = $stagedHash
            Differences  = @()
        }
    }

    $diffs = [Collections.Generic.List[string]]::new()
    try {
        $existingEntries = Get-KitPackageEntryHashes -ArchivePath $ExistingPath
    } catch {
        return [pscustomobject]@{
            Status       = 'different'
            ExistingHash = $existingHash
            StagedHash   = $stagedHash
            Differences  = @("existing archive unreadable: $($_.Exception.Message)")
        }
    }
    try {
        $stagedEntries = Get-KitPackageEntryHashes -ArchivePath $StagedPath
    } catch {
        return [pscustomobject]@{
            Status       = 'different'
            ExistingHash = $existingHash
            StagedHash   = $stagedHash
            Differences  = @("staged archive unreadable: $($_.Exception.Message)")
        }
    }

    $allKeys = [Collections.Generic.SortedSet[string]]::new([StringComparer]::Ordinal)
    foreach ($k in $existingEntries.Keys) { [void]$allKeys.Add($k) }
    foreach ($k in $stagedEntries.Keys) { [void]$allKeys.Add($k) }

    $totalDiffs = 0
    foreach ($k in $allKeys) {
        $inOld = $existingEntries.ContainsKey($k)
        $inNew = $stagedEntries.ContainsKey($k)
        if ($inOld -and -not $inNew) {
            $totalDiffs++
            if ($diffs.Count -lt 10) { $diffs.Add("removed: $k") }
        } elseif (-not $inOld -and $inNew) {
            $totalDiffs++
            if ($diffs.Count -lt 10) { $diffs.Add("added: $k") }
        } elseif ($existingEntries[$k] -cne $stagedEntries[$k]) {
            $totalDiffs++
            if ($diffs.Count -lt 10) { $diffs.Add("changed: $k") }
        }
    }

    if ($totalDiffs -eq 0) {
        return [pscustomobject]@{
            Status       = 'content-identical'
            ExistingHash = $existingHash
            StagedHash   = $stagedHash
            Differences  = @()
        }
    }

    if ($totalDiffs -gt $diffs.Count) {
        $diffs.Add("+$($totalDiffs - $diffs.Count) more")
    }
    return [pscustomobject]@{
        Status       = 'different'
        ExistingHash = $existingHash
        StagedHash   = $stagedHash
        Differences  = @($diffs)
    }
}

function Test-KitPackageSidecar {
    param(
        [Parameter(Mandatory)][string]$NupkgPath
    )
    $shaPath = "$NupkgPath.sha256"
    if (-not (Test-FileDoPath -Path $shaPath -PathType Leaf)) { return $false }
    $raw = Read-FileDoText -Path $shaPath
    $m = [regex]::Match($raw, '\A([0-9a-f]{64})  ([^\r\n]+)\n\z')
    if (-not $m.Success) { return $false }
    $expectedName = [IO.Path]::GetFileName($NupkgPath)
    if ($m.Groups[2].Value -cne $expectedName) { return $false }
    $actualHash = Get-FileDoSha256 -Path $NupkgPath
    return ($m.Groups[1].Value -ceq $actualHash)
}

function Write-KitPackageSidecar {
    param(
        [Parameter(Mandatory)][string]$NupkgPath
    )
    $nupkgName = [IO.Path]::GetFileName($NupkgPath)
    $hash = Get-FileDoSha256 -Path $NupkgPath
    $shaPath = "$NupkgPath.sha256"
    [void](Write-FileDoText -Path $shaPath -Text "$hash  $nupkgName`n" -Encoding 'utf-8' -Replace)
    if (-not (Test-KitPackageSidecar -NupkgPath $NupkgPath)) {
        return [pscustomobject]@{
            Ok     = $false
            Sha256 = $hash
            Error  = "the .sha256 file does not match $nupkgName"
        }
    }
    return [pscustomobject]@{
        Ok     = $true
        Sha256 = $hash
        Error  = ''
    }
}

function Clear-KitGlobalCacheVersion {
    param(
        [Parameter(Mandatory)][string]$GlobalPackagesDir,
        [Parameter(Mandatory)][string]$PackageId,
        [Parameter(Mandatory)][string]$Version,
        [string]$ScriptLabel = 'Pack-Kit'
    )
    if (-not (Test-KitPackageIdentityToken -PackageId $PackageId -Version $Version)) {
        Write-Host "${ScriptLabel}: FAIL (refusing cache path with unsafe package id '$PackageId' or version '$Version')"
        return $false
    }
    $rootFull = [IO.Path]::GetFullPath($GlobalPackagesDir).TrimEnd('\', '/')
    $idFolder = Join-Path $rootFull $PackageId.ToLowerInvariant()
    $cacheEntry = [IO.Path]::GetFullPath((Join-Path $idFolder $Version.ToLowerInvariant()))
    $prefix = $rootFull + [IO.Path]::DirectorySeparatorChar
    if (-not $cacheEntry.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        Write-Host "${ScriptLabel}: FAIL (computed cache entry escapes global-packages root: $cacheEntry)"
        return $false
    }
    if (Test-FileDoPath -Path $cacheEntry -PathType Container) {
        try {
            Remove-FileDoItem -Path $cacheEntry -Permanent
        } catch {
            Write-Host "${ScriptLabel}: FAIL (the cached package copy could not be removed: $($_.Exception.Message))"
            return $false
        }
        if (Test-FileDoPath -Path $cacheEntry -PathType Container) {
            Write-Host "${ScriptLabel}: FAIL (the cached package copy is still present at $cacheEntry)"
            return $false
        }
        Write-Host "${ScriptLabel}: cleared cached package copy at $cacheEntry"
    } else {
        Write-Host "${ScriptLabel}: no cached package copy at $cacheEntry"
    }
    return $true
}

function Invoke-KitPackImmutabilityGuard {
    param(
        [Parameter(Mandatory)][string]$PackageId,
        [Parameter(Mandatory)][string]$Version,
        [Parameter(Mandatory)][string]$ProjectRelPath,
        [Parameter(Mandatory)][string]$StagedNupkgPath,
        [Parameter(Mandatory)][string]$FeedDir,
        [string]$GlobalPackagesDir = '',
        [string]$ScriptLabel = 'Pack-Kit',
        [switch]$AllowOverwriteSameVersion
    )
    if (-not (Test-KitPackageIdentityToken -PackageId $PackageId -Version $Version)) {
        Write-Host "${ScriptLabel}: FAIL (unsafe package id '$PackageId' or version '$Version')"
        return [pscustomobject]@{
            Action         = 'refuse'
            Status         = 'invalid-identity'
            FinalNupkgPath = ''
            Sha256         = ''
            Conflicts      = @()
        }
    }

    $nupkgName = "$PackageId.$Version.nupkg"
    $finalPath = Join-Path $FeedDir $nupkgName
    $stagedHash = Get-FileDoSha256 -Path $StagedNupkgPath

    $feedExists = Test-FileDoPath -Path $finalPath -PathType Leaf
    $cachePath = ''
    if ($GlobalPackagesDir) {
        $idLower = $PackageId.ToLowerInvariant()
        $verLower = $Version.ToLowerInvariant()
        $cachePath = Join-Path (Join-Path (Join-Path $GlobalPackagesDir $idLower) $verLower) "$idLower.$verLower.nupkg"
    }
    $cacheExists = [bool]($cachePath -and (Test-FileDoPath -Path $cachePath -PathType Leaf))

    $feedCmp = $null
    $cacheCmp = $null
    $conflicts = [Collections.Generic.List[object]]::new()

    if ($feedExists) {
        $feedCmp = Compare-KitPackageArchive -ExistingPath $finalPath -StagedPath $StagedNupkgPath
        if ($feedCmp.Status -eq 'different') {
            $conflicts.Add([pscustomobject]@{
                Kind         = 'feed'
                Path         = $finalPath
                ExistingHash = $feedCmp.ExistingHash
                StagedHash   = $feedCmp.StagedHash
                Differences  = $feedCmp.Differences
            })
        }
    }
    if ($cacheExists) {
        $cacheCmp = Compare-KitPackageArchive -ExistingPath $cachePath -StagedPath $StagedNupkgPath
        if ($cacheCmp.Status -eq 'different') {
            $conflicts.Add([pscustomobject]@{
                Kind         = 'global-packages cache'
                Path         = $cachePath
                ExistingHash = $cacheCmp.ExistingHash
                StagedHash   = $cacheCmp.StagedHash
                Differences  = $cacheCmp.Differences
            })
        }
    }

    if ($conflicts.Count -gt 0) {
        if (-not $AllowOverwriteSameVersion) {
            Write-Host "${ScriptLabel}: REFUSED same-version overwrite of $PackageId $Version (content differs)"
            foreach ($c in $conflicts) {
                Write-Host "  conflict [$($c.Kind)]: $($c.Path)"
                Write-Host "    existing sha256: $($c.ExistingHash)"
                Write-Host "    staged   sha256: $($c.StagedHash)"
                if ($c.Differences -and $c.Differences.Count -gt 0) {
                    Write-Host "    differences: $($c.Differences -join '; ')"
                }
            }
            Write-Host "  fix: bump <Version> in $ProjectRelPath before packing, or pass -AllowOverwriteSameVersion for an explicit dev-only override (may poison shared NuGet global-packages caches across repos)."
            return [pscustomobject]@{
                Action         = 'refuse'
                Status         = 'different'
                FinalNupkgPath = $finalPath
                Sha256         = $stagedHash
                Conflicts      = @($conflicts)
            }
        }
        Write-Host "${ScriptLabel}: WARNING overwriting $PackageId $Version via -AllowOverwriteSameVersion (dev-only override; may poison shared NuGet global-packages caches across repos)"
        foreach ($c in $conflicts) {
            Write-Host "  override [$($c.Kind)]: $($c.Path) ($($c.ExistingHash) -> $($c.StagedHash))"
        }
        return [pscustomobject]@{
            Action         = 'overwrite'
            Status         = 'different'
            FinalNupkgPath = $finalPath
            Sha256         = $stagedHash
            Conflicts      = @($conflicts)
        }
    }

    if ($feedExists) {
        $status = if ($feedCmp.Status -eq 'identical') { 'identical' } else { 'content-identical' }
        return [pscustomobject]@{
            Action         = 'keep-existing'
            Status         = $status
            FinalNupkgPath = $finalPath
            Sha256         = $feedCmp.ExistingHash
            Conflicts      = @()
        }
    }

    $installStatus = if ($cacheExists) { $cacheCmp.Status } else { 'new' }
    return [pscustomobject]@{
        Action         = 'install'
        Status         = $installStatus
        FinalNupkgPath = $finalPath
        Sha256         = $stagedHash
        Conflicts      = @()
    }
}

function Complete-KitPackCommit {
    param(
        [Parameter(Mandatory)]$GuardResult,
        [Parameter(Mandatory)][string]$StagedNupkgPath,
        [Parameter(Mandatory)][string]$GlobalPackagesDir,
        [Parameter(Mandatory)][string]$PackageId,
        [Parameter(Mandatory)][string]$Version,
        [string]$ScriptLabel = 'Pack-Kit'
    )
    $finalPath = $GuardResult.FinalNupkgPath
    $nupkgName = [IO.Path]::GetFileName($finalPath)

    if ($GuardResult.Action -eq 'refuse') {
        return [pscustomobject]@{ Ok = $false; Sha256 = $GuardResult.Sha256; Action = 'refuse' }
    }

    if ($GuardResult.Action -eq 'keep-existing') {
        if (-not (Test-KitPackageSidecar -NupkgPath $finalPath)) {
            $sidecar = Write-KitPackageSidecar -NupkgPath $finalPath
            if (-not $sidecar.Ok) {
                Write-Host "${ScriptLabel}: FAIL ($($sidecar.Error))"
                return [pscustomobject]@{ Ok = $false; Sha256 = $sidecar.Sha256; Action = 'keep-existing' }
            }
            Write-Host "${ScriptLabel}: repaired sidecar for existing $nupkgName"
        }
        Write-Host "${ScriptLabel}: kept existing $nupkgName ($($GuardResult.Status), sha256 $($GuardResult.Sha256)); cache left untouched"
        return [pscustomobject]@{ Ok = $true; Sha256 = $GuardResult.Sha256; Action = 'keep-existing' }
    }

    Copy-FileDoItem -Source $StagedNupkgPath -Destination $finalPath -Replace -Permanent
    $sidecar = Write-KitPackageSidecar -NupkgPath $finalPath
    if (-not $sidecar.Ok) {
        Write-Host "${ScriptLabel}: FAIL ($($sidecar.Error))"
        return [pscustomobject]@{ Ok = $false; Sha256 = $sidecar.Sha256; Action = $GuardResult.Action }
    }
    if (-not (Clear-KitGlobalCacheVersion -GlobalPackagesDir $GlobalPackagesDir -PackageId $PackageId -Version $Version -ScriptLabel $ScriptLabel)) {
        return [pscustomobject]@{ Ok = $false; Sha256 = $sidecar.Sha256; Action = $GuardResult.Action }
    }
    return [pscustomobject]@{ Ok = $true; Sha256 = $sidecar.Sha256; Action = $GuardResult.Action }
}
