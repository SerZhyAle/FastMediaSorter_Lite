# Shared .NET 10 runtime staging and native Win32 hostfxr launcher builder (FMSWIN-1569).
# Dot-source it:
#     . (Join-Path $PSScriptRoot 'lib\SharedRuntimeStaging.ps1')

. (Join-Path $PSScriptRoot 'FileDoCli.ps1')

function ConvertTo-CEscapedString {
    param([Parameter(Mandatory)][string]$Value)
    $Value.Replace('\', '\\').Replace('"', '\"')
}

function Test-DotNetRootLayout {
    param([string]$Candidate)
    if ([string]::IsNullOrWhiteSpace($Candidate)) { return $false }
    $fxr = Join-Path $Candidate 'host\fxr'
    $net = Join-Path $Candidate 'shared\Microsoft.NETCore.App'
    $desk = Join-Path $Candidate 'shared\Microsoft.WindowsDesktop.App'
    return (Test-FileDoPath -Path $fxr -PathType Container) -and
           (Test-FileDoPath -Path $net -PathType Container) -and
           (Test-FileDoPath -Path $desk -PathType Container)
}

function Resolve-DotNetRoot {
    $candidates = New-Object 'System.Collections.Generic.List[string]'
    if ($env:DOTNET_ROOT) { $candidates.Add($env:DOTNET_ROOT) }
    $dotnetCmd = (Get-Command dotnet.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
    if ($dotnetCmd) {
        $dir = Split-Path $dotnetCmd -Parent
        if ($dir) { $candidates.Add($dir) }
    }
    if ($env:ProgramFiles) {
        $candidates.Add((Join-Path $env:ProgramFiles 'dotnet'))
    }
    foreach ($candidate in ($candidates | Select-Object -Unique)) {
        if (Test-DotNetRootLayout -Candidate $candidate) {
            return [IO.Path]::GetFullPath($candidate).TrimEnd('\')
        }
    }
    throw "Could not find a .NET installation containing host\fxr, shared\Microsoft.NETCore.App, and shared\Microsoft.WindowsDesktop.App."
}

function ConvertTo-ComparableRuntimeVersion {
    param([string]$Name)
    if ($Name -notmatch '^(\d+\.\d+\.\d+)(?:\.\d+)?$') { return $null }
    try { return [version]$Matches[1] } catch { return $null }
}

function Resolve-SharedDotNetRuntimeVersion {
    param([string]$DotNetRoot = '')
    if (-not $DotNetRoot) { $DotNetRoot = Resolve-DotNetRoot }
    $netRoot = Join-Path $DotNetRoot 'shared\Microsoft.NETCore.App'
    $deskRoot = Join-Path $DotNetRoot 'shared\Microsoft.WindowsDesktop.App'
    $fxrRoot = Join-Path $DotNetRoot 'host\fxr'

    $netDirs = @{}
    foreach ($d in @(Get-FileDoDirectories -Path $netRoot -Depth 1)) {
        if ($d.name -match '^10\.0\.\d+$') { $netDirs[$d.name] = $true }
    }
    $common = @(
        foreach ($d in @(Get-FileDoDirectories -Path $deskRoot -Depth 1)) {
            if ($d.name -match '^10\.0\.\d+$' -and $netDirs.ContainsKey($d.name)) {
                [pscustomobject]@{ Name = $d.name; Ver = (ConvertTo-ComparableRuntimeVersion $d.name) }
            }
        }
    ) | Where-Object { $null -ne $_.Ver } | Sort-Object -Property Ver -Descending
    if ($common.Count -eq 0) {
        throw "No matching 10.0.* runtime found in both $netRoot and $deskRoot."
    }
    $runtimeVersion = [string]$common[0].Name

    $fxrDirs = @(
        foreach ($d in @(Get-FileDoDirectories -Path $fxrRoot -Depth 1)) {
            $dll = Join-Path $d.fullPath 'hostfxr.dll'
            if (Test-FileDoPath -Path $dll -PathType Leaf) {
                $v = ConvertTo-ComparableRuntimeVersion $d.name
                if ($null -ne $v) {
                    [pscustomobject]@{ Name = $d.name; Ver = $v }
                }
            }
        }
    )
    if ($fxrDirs.Count -eq 0) {
        throw "No hostfxr.dll version folder found under $fxrRoot."
    }
    $exactFxr = @($fxrDirs | Where-Object { $_.Name -eq $runtimeVersion })
    $net10Fxr = @($fxrDirs | Where-Object { $_.Name -match '^10\.0\.\d+$' } | Sort-Object -Property Ver -Descending)
    $allFxr = @($fxrDirs | Sort-Object -Property Ver -Descending)
    $hostFxrVersion = if ($exactFxr.Count -gt 0) {
        [string]$exactFxr[0].Name
    } elseif ($net10Fxr.Count -gt 0) {
        [string]$net10Fxr[0].Name
    } else {
        [string]$allFxr[0].Name
    }

    return [pscustomobject]@{
        DotNetRoot     = $DotNetRoot
        RuntimeVersion = $runtimeVersion
        HostFxrVersion = $hostFxrVersion
    }
}

function Resolve-VcVars64 {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-FileDoPath -Path $vswhere -PathType Leaf) {
        $vsPath = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
        if ($vsPath) {
            $vcvars = Join-Path $vsPath.Trim() 'VC\Auxiliary\Build\vcvars64.bat'
            if (Test-FileDoPath -Path $vcvars -PathType Leaf) { return $vcvars }
        }
    }
    foreach ($fallback in @(
        'C:\Program Files\Microsoft Visual Studio\18\Community\VC\Auxiliary\Build\vcvars64.bat',
        'C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat',
        'C:\Program Files\Microsoft Visual Studio\2022\Enterprise\VC\Auxiliary\Build\vcvars64.bat',
        'C:\Program Files\Microsoft Visual Studio\2022\Professional\VC\Auxiliary\Build\vcvars64.bat')) {
        if (Test-FileDoPath -Path $fallback -PathType Leaf) { return $fallback }
    }
    throw "Visual Studio C++ x64 build tools (vcvars64.bat) were not found."
}

function Build-SharedHostLauncher {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$RepoRoot,
        [Parameter(Mandatory)][ValidateSet('Viewer', 'Companion')][string]$App,
        [Parameter(Mandatory)][string]$Version,
        [Parameter(Mandatory)][string]$OutputExe,
        [switch]$DebugIcon
    )

    if ($Version -notmatch '^(\d{2})\.(\d{1,2})\.(\d{1,2})\.(\d{4})$') {
        throw "Invalid version '$Version' for Build-SharedHostLauncher; expected YY.M.D.HHmm."
    }
    $v1 = [int]$Matches[1]
    $v2 = [int]$Matches[2]
    $v3 = [int]$Matches[3]
    $v4 = [int]$Matches[4]

    $root = [IO.Path]::GetFullPath($RepoRoot).TrimEnd('\')
    $sharedHostDir = Join-Path $root 'src\SharedHost'
    $cFile = Join-Path $sharedHostDir 'fms_host.c'
    $rcFile = Join-Path $sharedHostDir 'fms_host.rc'
    if (-not (Test-FileDoPath -Path $cFile -PathType Leaf)) { throw "Missing launcher source: $cFile" }
    if (-not (Test-FileDoPath -Path $rcFile -PathType Leaf)) { throw "Missing launcher resource script: $rcFile" }

    if ($App -eq 'Viewer') {
        $dllName = 'FastMediaSorter_LITE.dll'
        $cfgName = 'FastMediaSorter_LITE.runtimeconfig.json'
        $origName = 'FastMediaSorter_LITE.exe'
        $productName = 'Fast Media Sorter & Sharing for Windows'
        $fileDesc = 'Fast Media Sorter & Sharing for Windows'
        $copyright = 'Copyright \x00A9 2013-2025'
        $iconPath = if ($DebugIcon) {
            Join-Path $root 'assets\identity\out\debug.ico'
        } else {
            Join-Path $root 'assets\icons\Fast_Media_Sorter.ico'
        }
        $manifestPath = Join-Path $sharedHostDir 'viewer.manifest'
    } else {
        $dllName = 'FastMediaSorterCompanion.dll'
        $cfgName = 'FastMediaSorterCompanion.runtimeconfig.json'
        $origName = 'FastMediaSorterCompanion.exe'
        $productName = 'Share Manager - Fast Media Sorter & Sharing'
        $fileDesc = 'Share Manager - Fast Media Sorter & Sharing'
        $copyright = 'Copyright \x00A9 2013-2025'
        $iconPath = if ($DebugIcon) {
            Join-Path $root 'assets\identity\out\debug.ico'
        } else {
            Join-Path $root 'assets\identity\out\share.ico'
        }
        $manifestPath = Join-Path $root 'src\FastMediaSorterCompanion\app.manifest'
    }

    if (-not (Test-FileDoPath -Path $iconPath -PathType Leaf)) { throw "Missing launcher icon: $iconPath" }
    if (-not (Test-FileDoPath -Path $manifestPath -PathType Leaf)) { throw "Missing launcher manifest: $manifestPath" }

    $vcvars = Resolve-VcVars64
    $outExeAbs = [IO.Path]::GetFullPath($OutputExe)
    $outDir = Split-Path $outExeAbs -Parent
    [void](New-FileDoDirectory -Path $outDir)

    $workDir = Join-Path $root ("temp\shared-host-build\" + [guid]::NewGuid().ToString('N'))
    [void](New-FileDoDirectory -Path $workDir)
    try {
        $headerLines = @(
            '#pragma once',
            ('#define FMS_APP_DLL_NAME L"' + (ConvertTo-CEscapedString $dllName) + '"'),
            ('#define FMS_APP_CONFIG_NAME L"' + (ConvertTo-CEscapedString $cfgName) + '"'),
            ('#define FMS_APP_DISPLAY_NAME L"' + (ConvertTo-CEscapedString $productName) + '"'),
            ('#define FMS_ICON_PATH "' + (ConvertTo-CEscapedString $iconPath) + '"'),
            ('#define FMS_MANIFEST_PATH "' + (ConvertTo-CEscapedString $manifestPath) + '"'),
            ('#define FMS_COMPANY_NAME "SZA"'),
            ('#define FMS_FILE_DESCRIPTION "' + (ConvertTo-CEscapedString $fileDesc) + '"'),
            ('#define FMS_PRODUCT_NAME "' + (ConvertTo-CEscapedString $productName) + '"'),
            ('#define FMS_ORIGINAL_FILENAME "' + (ConvertTo-CEscapedString $origName) + '"'),
            ('#define FMS_COPYRIGHT L"' + $copyright + '"'),
            ('#define FMS_VERSION_STR "' + $Version + '"'),
            ("#define FMS_VER_1 $v1"),
            ("#define FMS_VER_2 $v2"),
            ("#define FMS_VER_3 $v3"),
            ("#define FMS_VER_4 $v4")
        )
        $headerPath = Join-Path $workDir 'host_config.h'
        [void](Write-FileDoText -Path $headerPath -Text (($headerLines -join "`r`n") + "`r`n") -Encoding 'ascii' -Replace)

        $resFile = Join-Path $workDir 'fms_host.res'
        $cmd = "call `"$vcvars`" >nul && rc /nologo /I `"$workDir`" /fo `"$resFile`" `"$rcFile`" && cl /nologo /O2 /MT /W4 /WX /GS /UNICODE /D_UNICODE /I `"$workDir`" `"$cFile`" `"$resFile`" /Fe:`"$outExeAbs`" /Fo:`"$workDir\\`" /link /SUBSYSTEM:WINDOWS /DYNAMICBASE /NXCOMPAT /HIGHENTROPYVA user32.lib shell32.lib"
        $output = & cmd.exe /d /c $cmd 2>&1
        if ($LASTEXITCODE -ne 0) {
            $detail = ($output | ForEach-Object { "$_" }) -join [Environment]::NewLine
            throw "Failed to compile shared host launcher ($App, exit $LASTEXITCODE):`r`n$detail"
        }
        if (-not (Test-FileDoPath -Path $outExeAbs -PathType Leaf)) {
            throw "Shared host launcher was not produced at $outExeAbs."
        }
        $info = (Get-Item -LiteralPath $outExeAbs).VersionInfo
        $gotParts = @($info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart, $info.FilePrivatePart) -join '.'
        $wantParts = @($v1, $v2, $v3, $v4) -join '.'
        if ($gotParts -ne $wantParts) {
            throw "Shared host launcher $outExeAbs carries version $gotParts, expected $wantParts."
        }
    } finally {
        Remove-FileDoItem -Path $workDir -Permanent -IgnoreErrors
    }
}

function Test-DllHasClrMetadata {
    param([Parameter(Mandatory)][string]$Path)
    $fs = [IO.File]::OpenRead($Path)
    try {
        $pe = [System.Reflection.PortableExecutable.PEReader]::new($fs)
        try { return [bool]$pe.HasMetadata } finally { $pe.Dispose() }
    } catch {
        return $false
    } finally {
        $fs.Dispose()
    }
}

function Copy-SharedManagedPublish {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$PublishDir,
        [Parameter(Mandatory)][string]$TargetDir,
        [Parameter(Mandatory)][ValidateSet('Viewer', 'Companion')][string]$App
    )

    if (-not (Test-FileDoPath -Path $PublishDir -PathType Container)) {
        throw "Publish directory not found: $PublishDir"
    }
    $appDir = Join-Path $TargetDir 'app'
    [void](New-FileDoDirectory -Path @($TargetDir, $appDir))

    $excludedRootDirs = @('flags', 'libvlc', 'x64', 'x86', 'webview2', 'lib', 'runtimes')
    $forbiddenRootManaged = @('LibVLCSharp.dll', 'LibVLCSharp.WinForms.dll')

    foreach ($file in @(Get-FileDoFiles -Path $PublishDir -Depth 1 -ExcludeHidden)) {
        $ext = [IO.Path]::GetExtension($file.name).ToLowerInvariant()
        if ($ext -in '.pdb', '.xml', '.exe') { continue }

        if ($file.name -like '*.deps.json' -or $file.name -like '*.runtimeconfig.json') {
            Copy-FileDoItem -Source $file.fullPath -Destination (Join-Path $appDir $file.name) -Replace -Permanent
        } elseif ($ext -eq '.dll') {
            if ($forbiddenRootManaged -contains $file.name) {
                throw "Unexpected loose $App publish asset in root: $($file.name) (must live under lib\net10\)."
            }
            if (Test-DllHasClrMetadata -Path $file.fullPath) {
                Copy-FileDoItem -Source $file.fullPath -Destination (Join-Path $appDir $file.name) -Replace -Permanent
            } else {
                Copy-FileDoItem -Source $file.fullPath -Destination (Join-Path $TargetDir $file.name) -Replace -Permanent
            }
        } else {
            Copy-FileDoItem -Source $file.fullPath -Destination (Join-Path $appDir $file.name) -Replace -Permanent
        }
    }

    # Copy culture satellite resource directories (containing *.resources.dll) into app\<culture>\.
    foreach ($dir in @(Get-FileDoDirectories -Path $PublishDir -Depth 1)) {
        if ($excludedRootDirs -contains $dir.name.ToLowerInvariant()) { continue }
        $satFiles = @(Get-FileDoFiles -Path $dir.fullPath -Name '*.resources.dll' -Depth 1)
        if ($satFiles.Count -eq 0) { continue }
        $satTarget = Join-Path $appDir $dir.name
        [void](New-FileDoDirectory -Path $satTarget)
        foreach ($sf in $satFiles) {
            Copy-FileDoItem -Source $sf.fullPath -Destination (Join-Path $satTarget $sf.name) -Replace -Permanent
        }
    }

    if ($App -eq 'Viewer') {
        $required = @(
            (Join-Path $appDir 'FastMediaSorter_LITE.dll'),
            (Join-Path $appDir 'FastMediaSorter_LITE.deps.json'),
            (Join-Path $appDir 'FastMediaSorter_LITE.runtimeconfig.json'),
            (Join-Path $TargetDir 'Magick.Native-Q8-x64.dll'),
            (Join-Path $TargetDir 'pdfium.dll')
        )
        foreach ($req in $required) {
            if (-not (Test-FileDoPath -Path $req -PathType Leaf)) {
                throw "Viewer shared staging missing required file: $req"
            }
        }

        $loader = Join-Path $PublishDir 'webview2\win-x64\WebView2Loader.dll'
        if (-not (Test-FileDoPath -Path $loader -PathType Leaf)) {
            throw "The publish output has no webview2\win-x64\WebView2Loader.dll ($PublishDir)."
        }
        $loaderDir = Join-Path $TargetDir 'webview2\win-x64'
        [void](New-FileDoDirectory -Path $loaderDir)
        Copy-FileDoItem -Source $loader -Destination (Join-Path $loaderDir 'WebView2Loader.dll') -Replace -Permanent

        $vlcBindDir = Join-Path $TargetDir 'lib\net10'
        [void](New-FileDoDirectory -Path $vlcBindDir)
        foreach ($binding in @('LibVLCSharp.dll', 'LibVLCSharp.WinForms.dll')) {
            $bindingSrc = Join-Path $PublishDir "lib\net10\$binding"
            if (-not (Test-FileDoPath -Path $bindingSrc -PathType Leaf)) {
                throw "The publish output has no lib\net10\$binding ($PublishDir)."
            }
            Copy-FileDoItem -Source $bindingSrc -Destination (Join-Path $vlcBindDir $binding) -Replace -Permanent
        }
    } else {
        $required = @(
            (Join-Path $appDir 'FastMediaSorterCompanion.dll'),
            (Join-Path $appDir 'FastMediaSorterCompanion.deps.json'),
            (Join-Path $appDir 'FastMediaSorterCompanion.runtimeconfig.json'),
            (Join-Path $TargetDir 'Magick.Native-Q8-x64.dll')
        )
        foreach ($req in $required) {
            if (-not (Test-FileDoPath -Path $req -PathType Leaf)) {
                throw "Companion shared staging missing required file: $req"
            }
        }
    }
}

function Stage-SharedDotNetRuntime {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Destination,
        [switch]$SkipIfUpToDate,
        [string]$DotNetRoot = ''
    )

    $info = Resolve-SharedDotNetRuntimeVersion -DotNetRoot $DotNetRoot
    $destDotNet = Join-Path $Destination 'dotnet'
    $srcFxrDll = Join-Path $info.DotNetRoot "host\fxr\$($info.HostFxrVersion)\hostfxr.dll"
    $srcNetDir = Join-Path $info.DotNetRoot "shared\Microsoft.NETCore.App\$($info.RuntimeVersion)"
    $srcDeskDir = Join-Path $info.DotNetRoot "shared\Microsoft.WindowsDesktop.App\$($info.RuntimeVersion)"

    $dstFxrDir = Join-Path $destDotNet "host\fxr\$($info.HostFxrVersion)"
    $dstFxrDll = Join-Path $dstFxrDir 'hostfxr.dll'
    $dstNetDir = Join-Path $destDotNet "shared\Microsoft.NETCore.App\$($info.RuntimeVersion)"
    $dstDeskDir = Join-Path $destDotNet "shared\Microsoft.WindowsDesktop.App\$($info.RuntimeVersion)"

    if ($SkipIfUpToDate) {
        $dstCore = Join-Path $dstNetDir 'coreclr.dll'
        $dstForms = Join-Path $dstDeskDir 'System.Windows.Forms.dll'
        if ((Test-FileDoPath -Path $dstFxrDll -PathType Leaf) -and
            (Test-FileDoPath -Path $dstCore -PathType Leaf) -and
            (Test-FileDoPath -Path $dstForms -PathType Leaf)) {
            $srcNetCount = @(Get-FileDoFiles -Path $srcNetDir | Where-Object { [IO.Path]::GetExtension($_.name) -notin '.pdb', '.xml' }).Count
            $dstNetCount = @(Get-FileDoFiles -Path $dstNetDir).Count
            $srcDeskCount = @(Get-FileDoFiles -Path $srcDeskDir | Where-Object { [IO.Path]::GetExtension($_.name) -notin '.pdb', '.xml' }).Count
            $dstDeskCount = @(Get-FileDoFiles -Path $dstDeskDir).Count
            if ($srcNetCount -eq $dstNetCount -and $srcDeskCount -eq $dstDeskCount) {
                Write-Host "Shared .NET runtime already up to date -> $destDotNet ($($info.RuntimeVersion))"
                return $info
            }
        }
    }

    if (Test-FileDoPath -Path $destDotNet) {
        Remove-FileDoItem -Path $destDotNet -Permanent
    }
    [void](New-FileDoDirectory -Path @($dstFxrDir, $dstNetDir, $dstDeskDir))
    Copy-FileDoItem -Source $srcFxrDll -Destination $dstFxrDll -Replace -Permanent

    foreach ($pair in @(@($srcNetDir, $dstNetDir), @($srcDeskDir, $dstDeskDir))) {
        $srcRoot = [IO.Path]::GetFullPath($pair[0]).TrimEnd('\')
        $dstRoot = $pair[1]
        $created = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
        foreach ($f in @(Get-FileDoFiles -Path $srcRoot)) {
            if ([IO.Path]::GetExtension($f.name) -in '.pdb', '.xml') { continue }
            $rel = $f.fullPath.Substring($srcRoot.Length).TrimStart('\')
            $target = Join-Path $dstRoot $rel
            $parent = Split-Path $target -Parent
            if ($created.Add($parent)) { [void](New-FileDoDirectory -Path $parent) }
            Copy-FileDoItem -Source $f.fullPath -Destination $target -Replace -Permanent
        }
    }

    foreach ($checkFile in @($dstFxrDll, (Join-Path $dstNetDir 'coreclr.dll'), (Join-Path $dstDeskDir 'System.Windows.Forms.dll'))) {
        if (-not (Test-FileDoPath -Path $checkFile -PathType Leaf)) {
            throw "Shared .NET runtime staging incomplete; missing $checkFile"
        }
    }
    Write-Host "Staged shared .NET runtime ($($info.RuntimeVersion), hostfxr $($info.HostFxrVersion)) -> $destDotNet"
    return $info
}

function Get-AppDepsRelativeFiles {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$DepsJsonPath)

    if (-not (Test-FileDoPath -Path $DepsJsonPath -PathType Leaf)) {
        throw "deps.json not found: $DepsJsonPath"
    }
    $deps = Read-FileDoText -Path $DepsJsonPath -MaxBytes '16MB' | ConvertFrom-Json
    $depsLeaf = Split-Path $DepsJsonPath -Leaf
    $stem = if ($depsLeaf -like '*.deps.json') {
        $depsLeaf.Substring(0, $depsLeaf.Length - '.deps.json'.Length)
    } else {
        [IO.Path]::GetFileNameWithoutExtension($depsLeaf)
    }

    $set = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    [void]$set.Add("$stem.deps.json")
    [void]$set.Add("$stem.runtimeconfig.json")

    if ($deps.targets) {
        foreach ($targetProp in $deps.targets.PSObject.Properties) {
            $targetObj = $targetProp.Value
            if ($null -eq $targetObj) { continue }
            foreach ($libProp in $targetObj.PSObject.Properties) {
                $libObj = $libProp.Value
                if ($null -eq $libObj) { continue }
                if ($libObj.PSObject.Properties['runtime'] -and $libObj.runtime) {
                    foreach ($rtProp in $libObj.runtime.PSObject.Properties) {
                        $leaf = [IO.Path]::GetFileName(($rtProp.Name -replace '/', '\'))
                        if ($leaf) { [void]$set.Add($leaf) }
                    }
                }
                if ($libObj.PSObject.Properties['resources'] -and $libObj.resources) {
                    foreach ($resProp in $libObj.resources.PSObject.Properties) {
                        $localeProp = if ($resProp.Value) { $resProp.Value.PSObject.Properties['locale'] } else { $null }
                        $locale = if ($localeProp) { [string]$localeProp.Value } else { '' }
                        $normRes = ($resProp.Name -replace '/', '\').TrimStart('\')
                        $resRel = if (-not [string]::IsNullOrWhiteSpace($locale)) {
                            Join-Path $locale ([IO.Path]::GetFileName($normRes))
                        } else {
                            $normRes
                        }
                        if ($resRel) { [void]$set.Add($resRel) }
                    }
                }
            }
        }
    }

    return @($set | Sort-Object)
}

function Stage-SharedRuntimeForServerStage {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$UserStage,
        [Parameter(Mandatory)][string]$Destination
    )

    $userDotNet = Join-Path $UserStage 'dotnet'
    foreach ($reqDir in @('host\fxr', 'shared\Microsoft.NETCore.App', 'shared\Microsoft.WindowsDesktop.App')) {
        $fullReq = Join-Path $userDotNet $reqDir
        if (-not (Test-FileDoPath -Path $fullReq -PathType Container)) {
            throw "User stage '$UserStage' is missing shared .NET runtime directory '$reqDir'."
        }
    }

    $userApp = Join-Path $UserStage 'app'
    $depsPath = Join-Path $userApp 'FastMediaSorterCompanion.deps.json'
    if (-not (Test-FileDoPath -Path $depsPath -PathType Leaf)) {
        throw "User stage '$UserStage' is missing app\FastMediaSorterCompanion.deps.json."
    }

    $destDotNet = Join-Path $Destination 'dotnet'
    if (-not (Test-FileDoPath -Path $destDotNet)) {
        [void](New-FileDoDirectory -Path $destDotNet)
        Copy-FileDoItem -Source $userDotNet -Destination $destDotNet -Replace -Permanent
    }

    $destApp = Join-Path $Destination 'app'
    [void](New-FileDoDirectory -Path $destApp)
    $relFiles = @(Get-AppDepsRelativeFiles -DepsJsonPath $depsPath)
    $created = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    $copiedCount = 0
    foreach ($rel in $relFiles) {
        $src = Join-Path $userApp $rel
        if (-not (Test-FileDoPath -Path $src -PathType Leaf)) {
            if ($rel -in 'FastMediaSorterCompanion.dll', 'FastMediaSorterCompanion.deps.json', 'FastMediaSorterCompanion.runtimeconfig.json') {
                throw "User stage '$UserStage' is missing required Companion file app\$rel."
            }
            continue
        }
        $dst = Join-Path $destApp $rel
        $parent = Split-Path $dst -Parent
        if ($created.Add($parent)) { [void](New-FileDoDirectory -Path $parent) }
        Copy-FileDoItem -Source $src -Destination $dst -Replace -Permanent
        $copiedCount++
    }
    Write-Host "Staged shared .NET runtime and $copiedCount Companion app\ file(s) -> $Destination"
}
