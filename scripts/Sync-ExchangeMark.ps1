<# Imports or verifies the unmodified EXCHANGE-MARK artwork. #>
[CmdletBinding()]
param([string]$CatalogRoot = '', [switch]$Check)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib/Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib/FileDoCli.ps1')
Write-Subject 'Sync-ExchangeMark' 'vendored EXCHANGE-MARK 0.6 artwork and provenance against the shared catalog'
trap { Write-Host "Sync-ExchangeMark: COULD NOT VERIFY ($($_.Exception.Message))"; exit 2 }
if (-not $CatalogRoot) { $CatalogRoot = $env:FMS_CONTRACTS_ROOT }
if (-not $CatalogRoot) { $CatalogRoot = [Environment]::GetEnvironmentVariable('FMS_CONTRACTS_ROOT', 'User') }
if (-not $CatalogRoot) { throw 'Pass -CatalogRoot or set FMS_CONTRACTS_ROOT (see CLAUDE.md)' }
$source = Join-Path $CatalogRoot 'exchange-mark/artwork'
$manifest = Read-FileDoText -Path (Join-Path $source 'MANIFEST.json') | ConvertFrom-Json
if ($manifest.contract -ne 'EXCHANGE-MARK' -or $manifest.version -ne '0.6') { throw 'Review the changed artwork contract before importing' }
$destination = Join-Path (Split-Path $PSScriptRoot -Parent) 'assets/exchange-mark'
$files = @($manifest.files | Where-Object { $_.path -match '^(png/(mark|mono)-\d+\.png|png/full-(128|256)\.png|ico/exchange-server\.ico|svg/exchange-mark(-small|-full|-mono)?\.svg)$' })
$provenance = @('EXCHANGE-MARK 0.6', 'Source: exchange-mark/artwork (shared contracts catalog)', '')
$drift = @()
if ($files.Count -ne 35) { throw 'The EXCHANGE-MARK artwork inventory changed; review it before importing' }
$srcHashes = Get-FileDoDirSha256Map -Path $source
$dstHashes = if ($Check -and (Test-FileDoPath -Path $destination -PathType Container)) { Get-FileDoDirSha256Map -Path $destination } else { @{} }
$dstExists = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
if ($Check) {
    $dstPaths = @($files | ForEach-Object { [IO.Path]::GetFullPath((Join-Path $destination $_.path)) })
    foreach ($row in @((Test-FileDoPaths -Path $dstPaths).paths)) {
        if ($row -and $row.exists) { [void]$dstExists.Add([IO.Path]::GetFullPath($row.path)) }
    }
}
$createdDirs = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
foreach ($file in $files) {
    $src = Join-Path $source $file.path
    $srcSha = if ($srcHashes.ContainsKey($file.path)) { $srcHashes[$file.path] } else { Get-FileDoSha256 -Path $src }
    if ($srcSha -ne $file.sha256) { throw "Catalog hash mismatch: $($file.path)" }
    $dst = Join-Path $destination $file.path
    $provenance += "$($file.sha256)  $($file.path)"
    if ($Check) {
        $dstFull = [IO.Path]::GetFullPath($dst)
        $hasDst = $dstExists.Contains($dstFull)
        $dstSha = if ($dstHashes.ContainsKey($file.path)) { $dstHashes[$file.path] } elseif ($hasDst) { Get-FileDoSha256 -Path $dst } else { '' }
        if (-not $hasDst -or $dstSha -ne $file.sha256) { $drift += $file.path }
    } else {
        $dstParent = Split-Path $dst -Parent
        if ($createdDirs.Add($dstParent)) { [void](New-FileDoDirectory -Path $dstParent) }
        Copy-FileDoItem -Source $src -Destination $dst -Replace -Permanent
    }
}
$record = ($provenance -join "`n") + "`n"
$recordPath = Join-Path $destination 'PROVENANCE.txt'
if ($Check) {
    foreach ($local in Get-FileDoFiles -Path $destination -ExcludeHidden) {
        $relative = [IO.Path]::GetRelativePath($destination, $local.fullPath).Replace('\', '/')
        if ($relative -ne 'PROVENANCE.txt' -and $relative -notin $files.path) { $drift += "undeclared: $relative" }
    }
    if (-not (Test-FileDoPath -Path $recordPath) -or (Read-FileDoText -Path $recordPath) -cne $record) { $drift += 'PROVENANCE.txt' }
} else { [void](Write-FileDoText -Path $recordPath -Text $record -Encoding 'utf-8' -Replace) }
if ($drift.Count) { $drift | ForEach-Object { Write-Host "  $_" }; Write-Host 'Sync-ExchangeMark: FAIL (artwork drift)'; exit 1 }
Write-Host "Sync-ExchangeMark: PASS ($($files.Count) files, EXCHANGE-MARK 0.6)"
exit 0
