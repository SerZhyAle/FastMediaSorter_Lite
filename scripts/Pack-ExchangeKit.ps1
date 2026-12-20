<#
.SYNOPSIS
    Packs the Sza.ExchangeKit package into the local feed and reads it back (FMSWIN-0900).

.DESCRIPTION
    The pack step of the exchange client package, modelled on scripts/Pack-UiKit.ps1: packs
    src/ExchangeKit (which compiles src/Exchange and src/RemoteControl in place) at its package
    version with the MIT licence into dist\nuget - the local feed folder, git-ignored, the only
    destination - writes the package's SHA-256 beside it (<package>.nupkg.sha256), verifies the
    produced package by reading its nuspec and entries back (id, version, licence expression, the
    licence text and lib/net10.0-windows*/Sza.ExchangeKit.dll inside), then clears the
    Sza.ExchangeKit entry from the NuGet global packages cache: the version is fixed, so a consumer
    that restored it earlier would keep the stale cached copy.

.NOTES
    Exit codes:
      0 - packed, hashed, verified and cache-busted;
      1 - the pack, the hash, the cache-bust or a verification step failed;
      2 - could not verify (the project, LICENSE or dotnet is missing).
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }

trap {
    Write-Host "  $($_.Exception.Message)"
    Write-Host "Pack-ExchangeKit: COULD NOT VERIFY (the pack could not complete)"
    exit 2
}

$Root = [IO.Path]::GetFullPath($Root)
Write-Host "Pack-ExchangeKit: packing Sza.ExchangeKit into the local feed at $Root"

$kitProject = Join-Path $Root 'src\ExchangeKit\Sza.ExchangeKit.vbproj'
$licenceSource = Join-Path $Root 'LICENSE'
if (-not (Test-Path -LiteralPath $kitProject -PathType Leaf)) {
    Write-Host 'Pack-ExchangeKit: COULD NOT VERIFY (src/ExchangeKit/Sza.ExchangeKit.vbproj is missing)'
    exit 2
}
if (-not (Test-Path -LiteralPath $licenceSource -PathType Leaf)) {
    Write-Host 'Pack-ExchangeKit: COULD NOT VERIFY (LICENSE is missing at the repository root)'
    exit 2
}
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host 'Pack-ExchangeKit: COULD NOT VERIFY (dotnet is not on PATH)'
    exit 2
}
$feed = Join-Path $Root 'dist\nuget'
if (-not (Test-Path -LiteralPath $feed -PathType Container)) { New-Item -Path $feed -ItemType Directory | Out-Null }
$logDir = Join-Path $Root 'temp'
if (-not (Test-Path -LiteralPath $logDir -PathType Container)) { New-Item -Path $logDir -ItemType Directory | Out-Null }

# 1. the licence text, as the generated copy the project packs from the feed folder
Copy-FileDoItem -Source $licenceSource -Destination (Join-Path $feed 'LICENSE.txt') -Replace -Permanent

# 2. the package
$stepOutput = & dotnet pack $kitProject -c $Configuration -o $feed --nologo -v q
if ($LASTEXITCODE -ne 0) {
    $log = Join-Path $logDir 'pack-exchangekit-pack.log'
    Set-Content -LiteralPath $log -Value @($stepOutput | ForEach-Object { "$_" }) -Encoding utf8
    @($stepOutput | Where-Object { "$_" -match '\berror\b' } | Select-Object -Unique -First 20) | ForEach-Object { Write-Host "  $_" }
    Write-Host "  full output: $log"
    Write-Host "Pack-ExchangeKit: FAIL (dotnet pack exited with $LASTEXITCODE)"
    exit 1
}

# 3. the version the project declares, and its package
$version = ([xml][IO.File]::ReadAllText($kitProject)).Project.PropertyGroup |
    ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1
if (-not $version) {
    Write-Host 'Pack-ExchangeKit: FAIL (the project declares no Version)'
    exit 1
}
$nupkgPath = Join-Path $feed "Sza.ExchangeKit.$version.nupkg"
if (-not (Test-Path -LiteralPath $nupkgPath -PathType Leaf)) {
    Write-Host "Pack-ExchangeKit: FAIL (no Sza.ExchangeKit.$version.nupkg in the feed)"
    exit 1
}

# 4. the SHA-256 beside the package (sha256sum shape: "<hash>  <file name>")
$hash = (Get-FileHash -LiteralPath $nupkgPath -Algorithm SHA256).Hash.ToLowerInvariant()
$shaPath = "$nupkgPath.sha256"
[IO.File]::WriteAllText($shaPath, "$hash  $([IO.Path]::GetFileName($nupkgPath))`n", [Text.UTF8Encoding]::new($false))

# 5. read the package back: the hash, the nuspec fields and the packed entries
$problems = [System.Collections.Generic.List[string]]::new()
$readHash = ([IO.File]::ReadAllText($shaPath) -split '\s+')[0]
if ($readHash -cne (Get-FileHash -LiteralPath $nupkgPath -Algorithm SHA256).Hash.ToLowerInvariant()) {
    $problems.Add('the .sha256 file does not match the package')
}
$entries = @(Get-FileDoArchiveEntries -Path $nupkgPath)
$entryPaths = @($entries | Where-Object { -not $_.isDir } | ForEach-Object { $_.path })
$nuspecEntry = @($entries | Where-Object { -not $_.isDir -and $_.name -like '*.nuspec' }) | Select-Object -First 1
$inspectScratch = Join-Path $Root ("temp\pack-exchangekit-inspect-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
try {
    if (-not $nuspecEntry) {
        $problems.Add('no nuspec inside the package')
    } else {
        $nuspecOut = Join-Path $inspectScratch 'package.nuspec'
        Expand-FileDoArchiveEntry -ArchivePath $nupkgPath -EntryPath $nuspecEntry.path -Destination $nuspecOut -Replace
        $nuspec = [xml][IO.File]::ReadAllText($nuspecOut)
        $id = $nuspec.package.metadata.id
        $packedVersion = $nuspec.package.metadata.version
        $license = $nuspec.package.metadata.license
        if ($id -cne 'Sza.ExchangeKit') { $problems.Add("nuspec id is '$id'") }
        if ($packedVersion -cne $version) { $problems.Add("nuspec version is '$packedVersion', the project says '$version'") }
        if (-not $license -or $license.InnerText -cne 'MIT') { $problems.Add("licence expression is '$($license.InnerText)'") }
    }
    if (-not ($entryPaths | Where-Object { $_ -ceq 'LICENSE.txt' })) { $problems.Add("'LICENSE.txt' is not inside the package") }
    if (-not ($entryPaths | Where-Object { $_ -match '^lib/net10\.0-windows[^/]*/Sza\.ExchangeKit\.dll$' })) {
        $problems.Add("'lib/net10.0-windows*/Sza.ExchangeKit.dll' is not inside the package")
    }
    if (-not ($entryPaths | Where-Object { $_ -ceq 'tools/fms-share-worker/fms-share-worker.exe' })) {
        $problems.Add("'tools/fms-share-worker/fms-share-worker.exe' is not inside the package")
    }
    if (-not ($entryPaths | Where-Object { $_ -ceq 'tools/fms-share-worker/fms-share-worker.exe.sha256' })) {
        $problems.Add("'tools/fms-share-worker/fms-share-worker.exe.sha256' is not inside the package")
    }
    if (-not ($entryPaths | Where-Object { $_ -ceq 'buildTransitive/Sza.ExchangeKit.targets' })) {
        $problems.Add("'buildTransitive/Sza.ExchangeKit.targets' is not inside the package")
    }
} finally {
    Remove-FileDoItem -Path $inspectScratch -Permanent -IgnoreErrors
}
if ($problems.Count -gt 0) {
    foreach ($problem in $problems) { Write-Host "  $problem" }
    Write-Host "Pack-ExchangeKit: FAIL ($([IO.Path]::GetFileName($nupkgPath)))"
    exit 1
}

# 6. bust the stale same-version cache entry: the exact folder dotnet reports, never a glob
$locals = & dotnet nuget locals global-packages -l
if ($LASTEXITCODE -ne 0) {
    Write-Host 'Pack-ExchangeKit: FAIL (dotnet nuget locals global-packages -l failed)'
    exit 1
}
$globalPackages = $null
foreach ($line in $locals) {
    if ($line -is [string] -and $line.StartsWith('global-packages:', [StringComparison]::Ordinal)) {
        $globalPackages = $line.Substring('global-packages:'.Length).Trim()
    }
}
if (-not $globalPackages) {
    Write-Host 'Pack-ExchangeKit: FAIL (no global-packages folder in the dotnet nuget locals output)'
    exit 1
}
$cacheEntry = Join-Path $globalPackages 'sza.exchangekit'
if (Test-Path -LiteralPath $cacheEntry -PathType Container) {
    Remove-FileDoItem -Path $cacheEntry -Permanent
    if (Test-Path -LiteralPath $cacheEntry -PathType Container) {
        Write-Host "Pack-ExchangeKit: FAIL (the cached package copy is still present at $cacheEntry)"
        exit 1
    }
    Write-Host "Pack-ExchangeKit: cleared the cached package copy at $cacheEntry (same-version repack)"
}

Write-Host "Pack-ExchangeKit: packed Sza.ExchangeKit.$version.nupkg (id Sza.ExchangeKit, licence MIT, sha256 $hash)"
exit 0
