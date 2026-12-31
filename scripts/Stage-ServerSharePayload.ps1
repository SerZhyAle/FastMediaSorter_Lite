[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$UserStage,
    [Parameter(Mandatory)][string]$Destination
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoNotices.ps1')
. (Join-Path $PSScriptRoot 'lib\InstallerPayloadSelection.ps1')
. (Join-Path $PSScriptRoot 'lib\SharedRuntimeStaging.ps1')

# Both editions must use the exact files selected for the User package. In particular,
# preparing FileDO a second time can fetch a different upstream release mid-build.
$required = @('FastMediaSorterCompanion.exe', 'Magick.Native-Q8-x64.dll',
              'app\FastMediaSorterCompanion.dll', 'app\FastMediaSorterCompanion.deps.json', 'app\FastMediaSorterCompanion.runtimeconfig.json',
              'companion\fms-share-worker.exe',
              'filedo\filedo.exe', 'filedo\filedo.sha256', 'filedo\release.json',
              'filedo\filedo.carried', 'filedo\LICENSE', 'filedo\THIRD-PARTY-NOTICES.txt')
$requiredFull = @($required | ForEach-Object { [IO.Path]::GetFullPath((Join-Path $UserStage $_)) })
$requiredByPath = @{}
foreach ($row in @((Test-FileDoPaths -Path $requiredFull).paths)) {
    $requiredByPath[[IO.Path]::GetFullPath($row.path)] = $row
}
for ($i = 0; $i -lt $required.Count; $i++) {
    $row = $requiredByPath[$requiredFull[$i]]
    if (-not $row -or -not $row.exists -or $row.kind -ne 'file') {
        throw "Missing $($required[$i]) in User stage '$UserStage'. Build the matching User installer first and retry."
    }
}
$filedo = Join-Path $UserStage 'filedo\filedo.exe'
$record = (Read-FileDoText -Path (Join-Path $UserStage 'filedo\filedo.sha256')).Trim()
if ($record -notmatch '^([a-fA-F0-9]{64})\s+\*?filedo\.exe$' -or
    (Get-FileDoSha256 -Path $filedo -Upper) -ne $Matches[1]) {
    throw "FileDO checksum is invalid in User stage '$UserStage'. Rebuild the matching User installer."
}
Assert-SharedDotNetRuntimeStage -Stage $UserStage -Remedy 'Build the matching User installer first and retry.'

foreach ($directory in @('companion', 'filedo', 'dotnet', 'app')) {
    $target = Join-Path $Destination $directory
    if (Test-FileDoPath -Path $target) {
        throw "Destination '$target' already exists. Use an empty Server stage."
    }
}
# The Share Manager and the native image library it loads from beside itself (FMSWIN-1268: LGPL parts, so a
# separate file). The User stage holds one copy of the library for both programs.
$managerFiles = @('FastMediaSorterCompanion.exe', 'Magick.Native-Q8-x64.dll')
foreach ($file in $managerFiles) {
    if (Test-FileDoPath -Path (Join-Path $Destination $file)) {
        throw "Destination already contains $file. Use an empty Server stage."
    }
}
[void](New-FileDoDirectory -Path $Destination)
foreach ($file in $managerFiles) {
    Copy-FileDoItem -Source (Join-Path $UserStage $file) -Destination $Destination -Replace -Permanent
}
foreach ($directory in @('companion', 'filedo')) {
    $target = Join-Path $Destination $directory
    Copy-FileDoItem -Source (Join-Path $UserStage $directory) -Destination $target -Replace -Permanent
}
Stage-SharedRuntimeForServerStage -UserStage $UserStage -Destination $Destination
Add-FileDoNotices -PackageRoot $Destination
Write-Host 'Staged Share Manager, shared .NET 10 runtime, Companion app\ files, worker and FileDO from the matching User stage.'
