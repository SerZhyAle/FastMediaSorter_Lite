[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$UserStage,
    [Parameter(Mandatory)][string]$Destination
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoNotices.ps1')

# Both editions must use the exact files selected for the User package. In particular,
# preparing FileDO a second time can fetch a different upstream release mid-build.
foreach ($relative in @('FastMediaSorterCompanion.exe', 'companion\fms-share-worker.exe',
                        'filedo\filedo.exe', 'filedo\filedo.sha256', 'filedo\release.json',
                        'filedo\filedo.carried', 'filedo\LICENSE', 'filedo\THIRD-PARTY-NOTICES.txt')) {
    if (-not (Test-Path -LiteralPath (Join-Path $UserStage $relative) -PathType Leaf)) {
        throw "Missing $relative in User stage '$UserStage'. Build the matching User installer first and retry."
    }
}
$filedo = Join-Path $UserStage 'filedo\filedo.exe'
$record = (Get-Content -LiteralPath (Join-Path $UserStage 'filedo\filedo.sha256') -Raw).Trim()
if ($record -notmatch '^([a-fA-F0-9]{64})\s+\*?filedo\.exe$' -or
    (Get-FileDoSha256 -Path $filedo -Upper) -ne $Matches[1]) {
    throw "FileDO checksum is invalid in User stage '$UserStage'. Rebuild the matching User installer."
}

foreach ($directory in @('companion', 'filedo')) {
    $target = Join-Path $Destination $directory
    if (Test-Path -LiteralPath $target) {
        throw "Destination '$target' already exists. Use an empty Server stage."
    }
}
if (Test-Path -LiteralPath (Join-Path $Destination 'FastMediaSorterCompanion.exe')) {
    throw "Destination already contains FastMediaSorterCompanion.exe. Use an empty Server stage."
}
New-Item -ItemType Directory -Path $Destination -Force | Out-Null
Copy-FileDoItem -Source (Join-Path $UserStage 'FastMediaSorterCompanion.exe') -Destination $Destination -Replace -Permanent
foreach ($directory in @('companion', 'filedo')) {
    $target = Join-Path $Destination $directory
    Copy-FileDoItem -Source (Join-Path $UserStage $directory) -Destination $target -Replace -Permanent
}
Add-FileDoNotices -PackageRoot $Destination
Write-Host 'Staged Share Manager, worker and FileDO from the matching User stage.'
