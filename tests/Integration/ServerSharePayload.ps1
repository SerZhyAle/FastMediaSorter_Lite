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
    [void](New-FileDoDirectory -Path @((Join-Path $source 'companion'), (Join-Path $source 'filedo')))
    [void](Write-FileDoText -Path (Join-Path $source 'FastMediaSorterCompanion.exe') -Text 'manager' -Replace)
    [void](Write-FileDoText -Path (Join-Path $source 'Magick.Native-Q8-x64.dll') -Text 'native image library' -Replace)
    [void](Write-FileDoText -Path (Join-Path $source 'companion\fms-share-worker.exe') -Text 'worker' -Replace)
    [void](Write-FileDoText -Path (Join-Path $source 'filedo\filedo.exe') -Text 'filedo' -Replace)
    [void](Write-FileDoText -Path (Join-Path $source 'filedo\release.json') -Text '{}' -Replace)
    [void](Write-FileDoText -Path (Join-Path $source 'filedo\filedo.carried') -Text '' -Replace)
    [void](Write-FileDoText -Path (Join-Path $source 'filedo\LICENSE') -Text 'filedo licence' -Replace)
    [void](Write-FileDoText -Path (Join-Path $source 'filedo\THIRD-PARTY-NOTICES.txt') -Text 'filedo module notices' -Replace)
    [void](New-FileDoDirectory -Path $target)
    [void](Write-FileDoText -Path (Join-Path $target 'THIRD-PARTY-NOTICES.txt') -Text 'product notices' -Replace)
    $hash = Get-FileDoSha256 -Path (Join-Path $source 'filedo\filedo.exe') -Upper
    [void](Write-FileDoText -Path (Join-Path $source 'filedo\filedo.sha256') -Text "$hash  filedo.exe" -Replace)

    & $helper -UserStage $source -Destination $target
    foreach ($relative in @('FastMediaSorterCompanion.exe', 'Magick.Native-Q8-x64.dll', 'companion\fms-share-worker.exe',
                            'filedo\filedo.exe', 'filedo\filedo.sha256', 'filedo\release.json',
                            'filedo\filedo.carried', 'filedo\LICENSE', 'filedo\THIRD-PARTY-NOTICES.txt')) {
        if ((Get-FileDoSha256 -Path (Join-Path $source $relative)) -ne
            (Get-FileDoSha256 -Path (Join-Path $target $relative))) {
            throw "Staged file differs: $relative"
        }
    }

    $folded = Read-FileDoText -Path (Join-Path $target 'THIRD-PARTY-NOTICES.txt') -MaxBytes '8MB'
    if ($folded -notmatch '(?s)product notices.*filedo module notices') { throw 'The FileDO notices are not in the product notices.' }

    [void](Write-FileDoText -Path (Join-Path $source 'filedo\filedo.exe') -Text 'corrupt' -Replace)
    $rejected = $false
    try { & $helper -UserStage $source -Destination (Join-Path $fixture 'bad-hash') } catch { $rejected = $_.Exception.Message -like '*checksum*' }
    if (-not $rejected) { throw 'A mismatched FileDO checksum was not rejected.' }

    Remove-FileDoItem -Path (Join-Path $source 'companion\fms-share-worker.exe') -Permanent
    $rejected = $false
    try { & $helper -UserStage $source -Destination (Join-Path $fixture 'missing-worker') } catch { $rejected = $_.Exception.Message -like '*fms-share-worker.exe*' }
    if (-not $rejected) { throw 'A missing worker was not rejected.' }
    [void](Write-FileDoText -Path (Join-Path $source 'companion\fms-share-worker.exe') -Text 'worker' -Replace)

    # FMSWIN-1268: the Share Manager loads this library from beside itself, so a Server stage without it is refused.
    Remove-FileDoItem -Path (Join-Path $source 'Magick.Native-Q8-x64.dll') -Permanent
    $rejected = $false
    try { & $helper -UserStage $source -Destination (Join-Path $fixture 'missing-native') } catch { $rejected = $_.Exception.Message -like '*Magick.Native-Q8-x64.dll*' }
    if (-not $rejected) { throw 'A missing native image library was not rejected.' }
} finally {
    Remove-FileDoItem -Path $fixture -Permanent -IgnoreErrors
}
Exit-Verdict 'ServerSharePayload' 0 'matching sharing files copied; corrupt checksum, missing worker and missing native image library rejected'
