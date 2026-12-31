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
    [void](New-FileDoDirectory -Path @(
        (Join-Path $source 'companion'),
        (Join-Path $source 'filedo'),
        (Join-Path $source 'dotnet\host\fxr\10.0.16'),
        (Join-Path $source 'dotnet\shared\Microsoft.NETCore.App\10.0.16'),
        (Join-Path $source 'dotnet\shared\Microsoft.WindowsDesktop.App\10.0.16'),
        (Join-Path $source 'app')))
    [void](Write-FileDoText -Path (Join-Path $source 'FastMediaSorterCompanion.exe') -Text 'manager' -Replace)
    [void](Write-FileDoText -Path (Join-Path $source 'Magick.Native-Q8-x64.dll') -Text 'native image library' -Replace)
    [void](Write-FileDoText -Path (Join-Path $source 'dotnet\host\fxr\10.0.16\hostfxr.dll') -Text 'hostfxr' -Replace)
    [void](Write-FileDoText -Path (Join-Path $source 'dotnet\shared\Microsoft.NETCore.App\10.0.16\coreclr.dll') -Text 'coreclr' -Replace)
    [void](Write-FileDoText -Path (Join-Path $source 'dotnet\shared\Microsoft.WindowsDesktop.App\10.0.16\System.Windows.Forms.dll') -Text 'winforms' -Replace)
    [void](Write-FileDoText -Path (Join-Path $source 'app\FastMediaSorterCompanion.dll') -Text 'companion-dll' -Replace)
    [void](Write-FileDoText -Path (Join-Path $source 'app\SharedLib.dll') -Text 'shared-dll' -Replace)
    [void](Write-FileDoText -Path (Join-Path $source 'app\ViewerOnly.dll') -Text 'viewer-only-dll' -Replace)
    [void](Write-FileDoText -Path (Join-Path $source 'app\FastMediaSorterCompanion.runtimeconfig.json') -Text '{"runtimeOptions":{}}' -Replace)
    $companionDeps = '{"runtimeTarget":{"name":".NETCoreApp,Version=v10.0/win-x64"},"targets":{".NETCoreApp,Version=v10.0/win-x64":{"FastMediaSorterCompanion/1.0.0":{"runtime":{"FastMediaSorterCompanion.dll":{},"SharedLib.dll":{}}}}}}'
    [void](Write-FileDoText -Path (Join-Path $source 'app\FastMediaSorterCompanion.deps.json') -Text $companionDeps -Replace)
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
    foreach ($relative in @('FastMediaSorterCompanion.exe', 'Magick.Native-Q8-x64.dll',
                            'dotnet\host\fxr\10.0.16\hostfxr.dll',
                            'dotnet\shared\Microsoft.NETCore.App\10.0.16\coreclr.dll',
                            'dotnet\shared\Microsoft.WindowsDesktop.App\10.0.16\System.Windows.Forms.dll',
                            'app\FastMediaSorterCompanion.dll', 'app\FastMediaSorterCompanion.deps.json',
                            'app\FastMediaSorterCompanion.runtimeconfig.json', 'app\SharedLib.dll',
                            'companion\fms-share-worker.exe',
                            'filedo\filedo.exe', 'filedo\filedo.sha256', 'filedo\release.json',
                            'filedo\filedo.carried', 'filedo\LICENSE', 'filedo\THIRD-PARTY-NOTICES.txt')) {
        if ((Get-FileDoSha256 -Path (Join-Path $source $relative)) -ne
            (Get-FileDoSha256 -Path (Join-Path $target $relative))) {
            throw "Staged file differs: $relative"
        }
    }
    if (Test-FileDoPath -Path (Join-Path $target 'app\ViewerOnly.dll')) {
        throw 'Viewer-only app\ViewerOnly.dll must not be staged by Stage-ServerSharePayload.ps1.'
    }

    $folded = Read-FileDoText -Path (Join-Path $target 'THIRD-PARTY-NOTICES.txt') -MaxBytes '8MB'
    if ($folded -notmatch '(?s)product notices.*filedo module notices') { throw 'The FileDO notices are not in the product notices.' }

    [void](Write-FileDoText -Path (Join-Path $source 'filedo\filedo.exe') -Text 'corrupt' -Replace)
    $rejected = $false
    try { & $helper -UserStage $source -Destination (Join-Path $fixture 'bad-hash') } catch { $rejected = $_.Exception.Message -like '*checksum*' }
    if (-not $rejected) { throw 'A mismatched FileDO checksum was not rejected.' }

    # Restore valid FileDO before subsequent negative checks.
    [void](Write-FileDoText -Path (Join-Path $source 'filedo\filedo.exe') -Text 'filedo' -Replace)

    Remove-FileDoItem -Path (Join-Path $source 'dotnet\host\fxr\10.0.16\hostfxr.dll') -Permanent
    $rejected = $false
    try { & $helper -UserStage $source -Destination (Join-Path $fixture 'missing-hostfxr') } catch { $rejected = $_.Exception.Message -like '*hostfxr.dll*' }
    if (-not $rejected) { throw 'A missing dotnet hostfxr.dll was not rejected.' }
    [void](Write-FileDoText -Path (Join-Path $source 'dotnet\host\fxr\10.0.16\hostfxr.dll') -Text 'hostfxr' -Replace)

    Remove-FileDoItem -Path (Join-Path $source 'app\FastMediaSorterCompanion.dll') -Permanent
    $rejected = $false
    try { & $helper -UserStage $source -Destination (Join-Path $fixture 'missing-companion-dll') } catch { $rejected = $_.Exception.Message -like '*FastMediaSorterCompanion.dll*' }
    if (-not $rejected) { throw 'A missing app\FastMediaSorterCompanion.dll was not rejected.' }
    [void](Write-FileDoText -Path (Join-Path $source 'app\FastMediaSorterCompanion.dll') -Text 'companion-dll' -Replace)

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
Exit-Verdict 'ServerSharePayload' 0 'matching sharing files, shared runtime and Companion app\ copied; corrupt checksum, missing runtime/dll/worker and missing native image library rejected'
