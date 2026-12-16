$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repo 'scripts\lib\Verdict.ps1')
. (Join-Path $repo 'scripts\lib\FileDoCli.ps1')
trap { Exit-Verdict 'ServerSharePayload' 1 $_.Exception.Message }
$helper = Join-Path $repo 'scripts\Stage-ServerSharePayload.ps1'
$fixture = Join-Path $env:TEMP ('fms-share-parity-' + [Guid]::NewGuid().ToString('N'))
$source = Join-Path $fixture 'user'
$target = Join-Path $fixture 'server'
try {
    New-Item -ItemType Directory -Path (Join-Path $source 'companion'), (Join-Path $source 'filedo') -Force | Out-Null
    Set-Content -LiteralPath (Join-Path $source 'FastMediaSorterCompanion.exe') -Value 'manager'
    Set-Content -LiteralPath (Join-Path $source 'companion\fms-share-worker.exe') -Value 'worker'
    Set-Content -LiteralPath (Join-Path $source 'filedo\filedo.exe') -Value 'filedo'
    Set-Content -LiteralPath (Join-Path $source 'filedo\release.json') -Value '{}'
    $hash = Get-FileDoSha256 -Path (Join-Path $source 'filedo\filedo.exe') -Upper
    Set-Content -LiteralPath (Join-Path $source 'filedo\filedo.sha256') -Value "$hash  filedo.exe"

    & $helper -UserStage $source -Destination $target
    foreach ($relative in @('FastMediaSorterCompanion.exe', 'companion\fms-share-worker.exe',
                            'filedo\filedo.exe', 'filedo\filedo.sha256', 'filedo\release.json')) {
        if ((Get-FileDoSha256 -Path (Join-Path $source $relative)) -ne
            (Get-FileDoSha256 -Path (Join-Path $target $relative))) {
            throw "Staged file differs: $relative"
        }
    }

    Set-Content -LiteralPath (Join-Path $source 'filedo\filedo.exe') -Value 'corrupt'
    $rejected = $false
    try { & $helper -UserStage $source -Destination (Join-Path $fixture 'bad-hash') } catch { $rejected = $_.Exception.Message -like '*checksum*' }
    if (-not $rejected) { throw 'A mismatched FileDO checksum was not rejected.' }

    Remove-FileDoItem -Path (Join-Path $source 'companion\fms-share-worker.exe') -Permanent
    $rejected = $false
    try { & $helper -UserStage $source -Destination (Join-Path $fixture 'missing-worker') } catch { $rejected = $_.Exception.Message -like '*fms-share-worker.exe*' }
    if (-not $rejected) { throw 'A missing worker was not rejected.' }
} finally {
    Remove-FileDoItem -Path $fixture -Permanent -IgnoreErrors
}
Exit-Verdict 'ServerSharePayload' 0 'matching sharing files copied; corrupt checksum and missing worker rejected'
