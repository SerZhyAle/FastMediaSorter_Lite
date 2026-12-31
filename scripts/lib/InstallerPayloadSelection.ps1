# The shared payload rules of the two Windows installers (L0307). Dot-source it:
#     . (Join-Path $PSScriptRoot 'lib\InstallerPayloadSelection.ps1')
#
# One User stage per version feeds BOTH setups. This file holds what that stage must carry, how the
# stage is judged complete and recorded (a payload manifest beside it), how the Server setup's stage is
# derived from it, and which ISCC defines the recorded options turn into - so the two installers cannot
# disagree about the pair's options. The component and file mapping lives in scripts\installer-components.json.

$script:InstallerLibRoot = $PSScriptRoot
. (Join-Path $PSScriptRoot 'FileDoCli.ps1')

$script:ObsoleteSingleFileRootDlls = @(
    'D3DCompiler_47_cor3.dll',
    'PenImc_cor3.dll',
    'PresentationNative_cor3.dll',
    'vcruntime140_cor3.dll',
    'wpfgfx_cor3.dll'
)

$script:LibVlcPolicyCache = $null
function Get-LibVlcCompliancePolicy {
    if ($null -eq $script:LibVlcPolicyCache) {
        $p = Join-Path $script:InstallerLibRoot '..\libvlc-plugin-policy.json'
        if (Test-FileDoPath -Path $p -PathType Leaf) {
            $script:LibVlcPolicyCache = Read-FileDoText -Path $p -MaxBytes '1MB' | ConvertFrom-Json
        } else {
            $script:LibVlcPolicyCache = [pscustomobject]@{ excludedPlugins = @(); excludedDirectories = @() }
        }
    }
    return $script:LibVlcPolicyCache
}

function Test-ExcludedLibVlcStagePath {
    param([Parameter(Mandatory)][string]$RelativePath)
    $norm = ($RelativePath -replace '/', '\').TrimStart('\')
    if ($norm -ieq 'LibVLCSharp.dll' -or $norm -ieq 'LibVLCSharp.WinForms.dll') { return $true }
    if ($norm -notlike 'libvlc\win-x64\*' -and $norm -notlike 'libvlc\win-x86\*') { return $false }
    $sub = ($norm -replace '^libvlc\\win-(?:x64|x86)\\', '') -replace '\\', '/'
    $policy = Get-LibVlcCompliancePolicy
    foreach ($dir in @($policy.excludedDirectories)) {
        if ($sub -like "$dir/*") { return $true }
    }
    foreach ($ex in @($policy.excludedPlugins)) {
        if ($sub -ieq [string]$ex) { return $true }
    }
    return $false
}

function Test-InstallerStageFile {
    param([Parameter(Mandatory)][string]$RelativePath, [switch]$SkipOcr)

    # Models are populated separately from the verified manifest, according to the options.
    if ($RelativePath -like 'exchange\*' -or $RelativePath -like 'tessdata\*' -or
        $RelativePath -like 'tessdata-best\*') { return $false }
    if (Test-ExcludedLibVlcStagePath -RelativePath $RelativePath) { return $false }
    $normRoot = ($RelativePath -replace '/', '\').TrimStart('\')
    if ($script:ObsoleteSingleFileRootDlls -contains $normRoot) { return $false }
    if ($SkipOcr -and (($RelativePath -like 'x86\*' -and $RelativePath -ne 'x86\libwebpdecoder.dll') -or
        $RelativePath -like 'libvlc\win-x86\*' -or $RelativePath -like 'runtimes\win-x86\*')) { return $false }
    return $true
}

function Get-InstallerComponentMap {
    $path = Join-Path $script:InstallerLibRoot '..\installer-components.json'
    if (-not (Test-FileDoPath -Path $path -PathType Leaf)) { throw "The installer component map is missing: $path" }
    Read-FileDoText -Path $path | ConvertFrom-Json
}

# YY.M.D.HHmm -> the numeric form a version resource holds (26.7.30.0108 is stored as 26.7.30.108).
function ConvertTo-InstallerVersionNumbers {
    param([Parameter(Mandatory)][string]$Version)
    if ($Version -notmatch '^\d{2}\.\d{1,2}\.\d{1,2}\.\d{4}$') { throw "Invalid version '$Version'; expected YY.M.D.HHmm." }
    ($Version.Split('.') | ForEach-Object { [int]$_ }) -join '.'
}

function Get-InstallerPayloadManifestPath {
    param([Parameter(Mandatory)][string]$Stage)
    $Stage.TrimEnd('\', '/') + '.payload.json'
}

# Does a capability's payload belong in a stage built with these options?
function Test-InstallerCapabilityExpected {
    param([Parameter(Mandatory)]$Capability, [Parameter(Mandatory)][string]$OcrModels, [Parameter(Mandatory)][bool]$Exchange)
    switch ([string]$Capability.payload) {
        'always'   { return $true }
        'ocr-fast' { return @('fast', 'best') -contains $OcrModels }
        'ocr-best' { return $OcrModels -eq 'best' }
        'gate'     { return $Exchange }
        default    { throw "Unknown payload rule '$($Capability.payload)' for '$($Capability.id)' in installer-components.json." }
    }
}

# The version resource of one staged executable must equal the requested version.
function Assert-InstallerExeVersion {
    param([Parameter(Mandatory)][string]$Stage, [Parameter(Mandatory)][string]$Relative, [Parameter(Mandatory)][string]$Version, [string]$Remedy)
    $expected = ConvertTo-InstallerVersionNumbers $Version
    $path = Join-Path $Stage $Relative
    if (-not (Test-FileDoPath -Path $path -PathType Leaf)) {
        throw "Missing $Relative in the User stage '$Stage'. $Remedy"
    }
    # PE FileVersionInfo metadata not exposed by FileDO; keep native.
    $info = (Get-Item -LiteralPath $path).VersionInfo
    $actual = @($info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart, $info.FilePrivatePart) -join '.'
    if ($actual -ne $expected) {
        throw "User stage '$Stage' contains $Relative version $actual, expected $expected. $Remedy"
    }
}

function Get-InstallerStageRelativePaths {
    param([Parameter(Mandatory)][string]$Stage)
    $root = (Resolve-FileDoPath -Path $Stage).TrimEnd('\')
    foreach ($file in Get-FileDoFiles -Path $root) {
        ($file.path -replace '/', '\').TrimStart('\')
    }
}

function Test-InstallerStagePathPresent {
    param([Parameter(Mandatory)][string]$Stage, [Parameter(Mandatory)][string]$Relative)
    $path = Join-Path $Stage $Relative
    if (Test-FileDoPath -Path $path -PathType Container) {
        return (@(Get-FileDoFiles -Path $path -Limit 1).Count -gt 0)
    }
    return (Test-FileDoPath -Path $path -PathType Leaf)
}

# The stage-relative files a capability owns ('viewer' owns the rest of the stage).
function Get-InstallerCapabilityFiles {
    param([Parameter(Mandatory)]$Map, [Parameter(Mandatory)]$Capability, [Parameter(Mandatory)][string[]]$StageFiles)
    if ([string]$Capability.id -eq 'viewer') {
        $claimed = @($Map.capabilities | Where-Object { [string]$_.id -ne 'viewer' } | ForEach-Object { @($_.stage) })
        foreach ($rel in $StageFiles) {
            $taken = $false
            foreach ($prefix in $claimed) {
                if ($rel -eq $prefix -or $rel.StartsWith($prefix + '\', [StringComparison]::OrdinalIgnoreCase)) { $taken = $true; break }
            }
            if (-not $taken) { $rel }
        }
        return
    }
    foreach ($prefix in @($Capability.stage)) {
        foreach ($rel in $StageFiles) {
            if ($rel -eq $prefix -or $rel.StartsWith($prefix + '\', [StringComparison]::OrdinalIgnoreCase)) { $rel }
        }
    }
}

function Assert-SharedDotNetRuntimeStage {
    param(
        [Parameter(Mandatory)][string]$Stage,
        [string]$Remedy = ''
    )
    $checks = @(
        @{ Dir = 'dotnet\host\fxr'; Leaf = 'hostfxr.dll'; Pattern = 'dotnet\host\fxr\<ver>\hostfxr.dll' },
        @{ Dir = 'dotnet\shared\Microsoft.NETCore.App'; Leaf = 'coreclr.dll'; Pattern = 'dotnet\shared\Microsoft.NETCore.App\<ver>\coreclr.dll' },
        @{ Dir = 'dotnet\shared\Microsoft.WindowsDesktop.App'; Leaf = 'System.Windows.Forms.dll'; Pattern = 'dotnet\shared\Microsoft.WindowsDesktop.App\<ver>\System.Windows.Forms.dll' }
    )
    foreach ($check in $checks) {
        $base = Join-Path $Stage $check.Dir
        $found = $false
        if (Test-FileDoPath -Path $base -PathType Container) {
            foreach ($dir in @(Get-FileDoDirectories -Path $base -Depth 1)) {
                if (Test-FileDoPath -Path (Join-Path $dir.fullPath $check.Leaf) -PathType Leaf) {
                    $found = $true
                    break
                }
            }
        }
        if (-not $found) {
            $suffix = if ($Remedy) { " $Remedy" } else { '' }
            throw "Missing shared .NET 10 runtime file '$($check.Pattern)' in stage '$Stage'.$suffix"
        }
    }
}

# Judge a freshly built User stage against the options the pair was requested with. Throws an
# actionable message on the first thing that is wrong; returns nothing.
function Assert-InstallerStageComplete {
    param(
        [Parameter(Mandatory)][string]$Stage,
        [Parameter(Mandatory)][string]$Version,
        [Parameter(Mandatory)][ValidateSet('none', 'fast', 'best')][string]$OcrModels,
        [Parameter(Mandatory)][bool]$Exchange,
        [switch]$SkipFileDoVerbCheck
    )
    $remedy = "Run scripts\Build-Installer.ps1 -Version $Version with the intended payload options, then retry."
    if (-not (Test-FileDoPath -Path $Stage -PathType Container)) { throw "The User stage '$Stage' does not exist. $remedy" }
    foreach ($exe in @('FastMediaSorter_LITE.exe', 'FastMediaSorter_x86.exe', 'FastMediaSorterCompanion.exe')) {
        Assert-InstallerExeVersion -Stage $Stage -Relative $exe -Version $Version -Remedy $remedy
    }

    # The component map gives Magick.Native to the viewer, but the Share Manager loads it too (FMSWIN-1268).
    $sharing = @('Magick.Native-Q8-x64.dll',
                 'app\FastMediaSorter_LITE.dll', 'app\FastMediaSorter_LITE.deps.json', 'app\FastMediaSorter_LITE.runtimeconfig.json',
                 'app\FastMediaSorterCompanion.dll', 'app\FastMediaSorterCompanion.deps.json', 'app\FastMediaSorterCompanion.runtimeconfig.json',
                 'companion\fms-share-worker.exe', 'filedo\filedo.exe', 'filedo\filedo.sha256', 'filedo\release.json',
                 'filedo\filedo.carried', 'filedo\LICENSE', 'filedo\THIRD-PARTY-NOTICES.txt')
    $sharingFull = @($sharing | ForEach-Object { [IO.Path]::GetFullPath((Join-Path $Stage $_)) })
    $sharingByPath = @{}
    foreach ($row in @((Test-FileDoPaths -Path $sharingFull).paths)) {
        $sharingByPath[[IO.Path]::GetFullPath($row.path)] = $row
    }
    for ($i = 0; $i -lt $sharing.Count; $i++) {
        $row = $sharingByPath[$sharingFull[$i]]
        if (-not $row -or -not $row.exists -or $row.kind -ne 'file') { throw "Missing $($sharing[$i]) in the User stage '$Stage'. $remedy" }
    }
    Assert-SharedDotNetRuntimeStage -Stage $Stage -Remedy $remedy
    $obsoleteFull = @($script:ObsoleteSingleFileRootDlls | ForEach-Object { [IO.Path]::GetFullPath((Join-Path $Stage $_)) })
    $obsoleteRows = @((Test-FileDoPaths -Path $obsoleteFull).paths)
    for ($i = 0; $i -lt $script:ObsoleteSingleFileRootDlls.Count; $i++) {
        $row = $obsoleteRows[$i]
        if ($row -and $row.exists -and $row.kind -eq 'file') {
            throw "User stage '$Stage' contains obsolete single-file root library '$($script:ObsoleteSingleFileRootDlls[$i])'. $remedy"
        }
    }
    $record = (Read-FileDoText -Path (Join-Path $Stage 'filedo\filedo.sha256')).Trim()
    if ($record -notmatch '^([a-fA-F0-9]{64})\s+\*?filedo\.exe$' -or
        (Get-FileDoSha256 -Path (Join-Path $Stage 'filedo\filedo.exe') -Upper) -ne $Matches[1]) {
        throw "The FileDO checksum is invalid in the User stage '$Stage'. $remedy"
    }

    # FMSWIN-0975: the staged tool stays unpinned, so the build itself proves it speaks
    # every verb the programs call before anything is packaged. Fixture stages carry a
    # non-runnable blob and pass -SkipFileDoVerbCheck (parity test only); real packagers
    # never skip.
    if (-not $SkipFileDoVerbCheck) {
        & (Join-Path $PSScriptRoot '..\Test-FileDoPayloadVerbs.ps1') -FileDoDir (Join-Path $Stage 'filedo')
        if ($LASTEXITCODE -ne 0) {
            throw "The staged FileDO in '$Stage' does not advertise every verb the programs call (exit $LASTEXITCODE). $remedy"
        }
        # FMSWIN-1157: also prove the staged FileDO answers the disk-sharing capability probe
        # with an accepted FDD-BEHAVIOUR outcome (11 or pre-2.0 5) and a single schema-1 result.
        & (Join-Path $PSScriptRoot '..\Test-FileDoDiskProbe.ps1') -FileDoDir (Join-Path $Stage 'filedo') -WorkerDir (Join-Path $Stage 'companion')
        if ($LASTEXITCODE -ne 0) {
            throw "The staged FileDO in '$Stage' failed the disk-sharing capability probe (exit $LASTEXITCODE). $remedy"
        }
    }

    $map = Get-InstallerComponentMap
    foreach ($capability in $map.capabilities) {
        if (-not $capability.stage) { continue }   # the viewer owns the rest of the stage, no named path
        $expected = Test-InstallerCapabilityExpected -Capability $capability -OcrModels $OcrModels -Exchange $Exchange
        foreach ($rel in @($capability.stage)) {
            $present = Test-InstallerStagePathPresent -Stage $Stage -Relative $rel
            if ($expected -and -not $present) {
                throw "The User stage '$Stage' has no $rel, the payload of '$($capability.label)' (options: OCR models '$OcrModels', exchange gate $(if ($Exchange) { 'open' } else { 'shut' })). A setup is never packaged without a payload its options ask for. $remedy"
            }
            if (-not $expected -and $present) {
                throw "The User stage '$Stage' carries $rel, the payload of '$($capability.label)', but the options say it is not part of this package (OCR models '$OcrModels', exchange gate $(if ($Exchange) { 'open' } else { 'shut' })). Rebuild the stage with the options you mean."
            }
        }
    }
    $deep = @('libvlc\win-x64\libvlc.dll', 'libvlc\win-x64\libvlccore.dll')
    if ($OcrModels -ne 'none') { $deep += 'tessdata\eng.traineddata' }
    if ($OcrModels -eq 'best') { $deep += 'tessdata-best\eng.traineddata' }
    if ($Exchange) { $deep += 'exchange\fms-exchange-server.exe' }
    $deepFull = @($deep | ForEach-Object { [IO.Path]::GetFullPath((Join-Path $Stage $_)) })
    $deepByPath = @{}
    foreach ($row in @((Test-FileDoPaths -Path $deepFull).paths)) {
        $deepByPath[[IO.Path]::GetFullPath($row.path)] = $row
    }
    for ($i = 0; $i -lt $deep.Count; $i++) {
        $row = $deepByPath[$deepFull[$i]]
        if (-not $row -or -not $row.exists -or $row.kind -ne 'file') { throw "Missing $($deep[$i]) in the User stage '$Stage'. $remedy" }
    }
}

# Record the stage: version, the pair's options and every file with its size and SHA-256. The record
# sits BESIDE the stage (never inside it: the User setup compiles the stage's wildcard into core).
function New-InstallerPayloadManifest {
    param(
        [Parameter(Mandatory)][string]$Stage,
        [Parameter(Mandatory)][string]$Version,
        [Parameter(Mandatory)][ValidateSet('none', 'fast', 'best')][string]$OcrModels,
        [Parameter(Mandatory)][bool]$Exchange,
        [switch]$SkipFileDoVerbCheck
    )
    Assert-InstallerStageComplete -Stage $Stage -Version $Version -OcrModels $OcrModels -Exchange $Exchange -SkipFileDoVerbCheck:$SkipFileDoVerbCheck
    $root = (Resolve-FileDoPath -Path $Stage).TrimEnd('\')
    $hashMap = Get-FileDoDirSha256Map -Path $root -Upper
    $sizeByRel = @{}
    foreach ($entry in @(Get-FileDoFiles -Path $root)) {
        $rel = ($entry.path -replace '/', '\').TrimStart('\')
        $sizeByRel[$rel] = [int64]$entry.sizeBytes
    }
    $files = foreach ($rel in ($sizeByRel.Keys | Sort-Object)) {
        $full = [IO.Path]::GetFullPath((Join-Path $root $rel))
        $sha = if ($hashMap.ContainsKey($full)) { $hashMap[$full] } else { Get-FileDoSha256 -Path $full -Upper }
        [ordered]@{ path = $rel; size = $sizeByRel[$rel]; sha256 = $sha }
    }
    $manifest = [ordered]@{
        schema    = 1
        version   = $Version
        ocrModels = $OcrModels
        exchange  = $Exchange
        files     = @($files)
    }
    $path = Get-InstallerPayloadManifestPath -Stage $root
    [void](Write-FileDoText -Path $path -Text ($manifest | ConvertTo-Json -Depth 5) -Encoding 'utf-8' -Replace)
    Write-Host "Payload manifest: $path ($(@($files).Count) files; OCR models '$OcrModels'; exchange gate $(if ($Exchange) { 'open' } else { 'shut' }))"
    Read-FileDoText -Path $path | ConvertFrom-Json
}

function Read-InstallerPayloadManifest {
    param([Parameter(Mandatory)][string]$Stage, [Parameter(Mandatory)][string]$Version)
    $remedy = "Run scripts\Build-Installer.ps1 -Version $Version with the intended payload options first (it records the stage), then retry."
    $path = Get-InstallerPayloadManifestPath -Stage $Stage
    if (-not (Test-FileDoPath -Path $path -PathType Leaf)) {
        throw "The User stage '$Stage' has no payload manifest ($path): it was not produced by this version's User packaging, so its options and freshness cannot be established. $remedy"
    }
    $manifest = Read-FileDoText -Path $path | ConvertFrom-Json
    if ([int]$manifest.schema -ne 1) { throw "Unsupported payload manifest schema '$($manifest.schema)' in $path." }
    if ([string]$manifest.version -ne $Version) {
        throw "The payload manifest $path records version $($manifest.version), but this packaging is for $Version. The stage belongs to another build. $remedy"
    }
    if (@('none', 'fast', 'best') -notcontains [string]$manifest.ocrModels) { throw "The payload manifest $path records an unknown OCR mode '$($manifest.ocrModels)'." }
    $manifest
}

# The stage on disk must still be exactly what the manifest recorded: no file missing, none added,
# none changed. A stale or half-rebuilt stage cannot pass.
function Assert-InstallerStageMatchesManifest {
    param([Parameter(Mandatory)]$Manifest, [Parameter(Mandatory)][string]$Stage)
    $root = (Resolve-FileDoPath -Path $Stage).TrimEnd('\')
    $remedy = "Rebuild the User stage with scripts\Build-Installer.ps1 -Version $($Manifest.version) and retry."
    $expected = @{}
    foreach ($f in $Manifest.files) { $expected[[string]$f.path] = $f }
    $actual = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $sizeByRel = @{}
    foreach ($entry in @(Get-FileDoFiles -Path $root)) {
        $rel = ($entry.path -replace '/', '\').TrimStart('\')
        [void]$actual.Add($rel)
        $sizeByRel[$rel] = [int64]$entry.sizeBytes
    }
    $missing = @($expected.Keys | Where-Object { -not $actual.Contains($_) } | Sort-Object)
    $extra = @($actual | Where-Object { -not $expected.ContainsKey($_) } | Sort-Object)
    $changed = New-Object Collections.Generic.List[string]
    $hashMap = Get-FileDoDirSha256Map -Path $root -Upper
    foreach ($rel in ($expected.Keys | Where-Object { $actual.Contains($_) } | Sort-Object)) {
        $full = [IO.Path]::GetFullPath((Join-Path $root $rel))
        $f = $expected[$rel]
        $actualSha = if ($hashMap.ContainsKey($full)) { $hashMap[$full] } else { Get-FileDoSha256 -Path $full -Upper }
        if ($sizeByRel[$rel] -ne [int64]$f.size -or
            $actualSha -ne [string]$f.sha256) { $changed.Add($rel) }
    }
    if ($missing.Count -or $extra.Count -or $changed.Count) {
        $parts = @()
        if ($missing.Count) { $parts += "missing: $((@($missing | Select-Object -First 5)) -join ', ')$(if ($missing.Count -gt 5) { ' ..' })" }
        if ($extra.Count)   { $parts += "unexpected: $((@($extra | Select-Object -First 5)) -join ', ')$(if ($extra.Count -gt 5) { ' ..' })" }
        if ($changed.Count) { $parts += "changed: $((@($changed | Select-Object -First 5)) -join ', ')$(if ($changed.Count -gt 5) { ' ..' })" }
        throw "The User stage '$Stage' no longer matches its payload manifest ($($parts -join '; ')). The stage is stale or was modified after it was recorded. $remedy"
    }
}

# The ISCC defines both setups take from the pair's recorded options.
function Get-InstallerIsccDefines {
    param([Parameter(Mandatory)]$Manifest)
    $defines = @()
    if (-not [bool]$Manifest.exchange) { $defines += '/DNoExchange' }
    if ([string]$Manifest.ocrModels -eq 'none') { $defines += '/DNoOcrModels' }
    if ([string]$Manifest.ocrModels -eq 'best') { $defines += '/DOcrBest' }
    , $defines
}
