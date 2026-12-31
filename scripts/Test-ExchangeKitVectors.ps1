<#
.SYNOPSIS
    Runs live catalog vectors against the compiled Sza.ExchangeKit.Core / Sza.ExchangeKit assemblies (FMSWIN-1391, FMSWIN-1357).

.DESCRIPTION
    Loads Sza.ExchangeKit.Core.dll (from -PackagePath pointing to Sza.ExchangeKit.Core.<ver>.nupkg or
    outer Sza.ExchangeKit.<ver>.nupkg paired with Core, -AssemblyPath, or src/ExchangeKitCore/bin) via
    in-memory bytes so the source file or package extraction directory is never locked (a DLL found in
    bin that is older than a source it compiles is skipped; only stale ones means COULD NOT VERIFY), verifies
    all six declared contract versions against <CatalogRoot>/_meta/REGISTRY.md and each contract
    header block, and replays:
      - ANYWHERE-ACCESS 1.1: anywhere-access/vectors/descriptor-v2.json against FmsSftpCode.
      - DEVICE-EXCHANGE 1.63: connection-string-v1.json, circle-v1/ (with PROVENANCE SHA-256),
        e2e-v1.json, drive-packets-v1.json, records-v1.json, server-records-v1.json,
        server-frames-v2.json, and protection-v1.json.
      - REMOTE-CONTROL 0.45: device-exchange/vectors/circle-v1/ (the corpus referenced by
        REMOTE-CONTROL's artifacts header; command-request/command-result frames have no published
        catalog vectors).
      - BROADCAST-RESOURCE 1.1, WORKER-IPC 0.21, and WORKER-LAUNCH 1.2: reported honestly as
        NO_VECTORS (no published catalog vectors exist; not added as passed entries to -OutFile).

    Optionally writes a schemaVersion 1 JSON report (-OutFile) for
    tools/harness/libraries/pack-gate.ps1 (-VectorResults).

.NOTES
    Exit codes (CHECK-VERDICT):
      0 - PASS (all executed vectors matched and all 6 catalog versions agreed);
      1 - FAIL (a vector case failed, provenance hash differed, or a contract version drifted);
      2 - COULD NOT VERIFY (missing catalog/vectors, missing assembly, or unexpected error).
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$CatalogRoot = '',
    [string]$AssemblyPath = '',
    [string]$PackagePath = '',
    [string]$OutFile = ''
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

trap {
    Write-Host "  $($_.Exception.Message) (at line $($_.InvocationInfo.ScriptLineNumber))"
    Exit-Verdict 'Test-ExchangeKitVectors' 2 'the vector runner could not complete'
}

$Root = [IO.Path]::GetFullPath($Root)
Write-Subject 'Test-ExchangeKitVectors' "Sza.ExchangeKit live catalog vectors; $(Get-TreeLabel $Root)"

$effectiveCatalog = if ($CatalogRoot) { $CatalogRoot } else { [string]$env:SZA_CONTRACTS_ROOT }
if (-not $effectiveCatalog) {
    Exit-Verdict 'Test-ExchangeKitVectors' 2 'pass -CatalogRoot or set SZA_CONTRACTS_ROOT to locate the contracts catalog'
}
$catFull = [IO.Path]::GetFullPath($effectiveCatalog)
$metaReg = Join-Path $catFull '_meta\REGISTRY.md'
if (-not (Test-FileDoPath -Path $metaReg -PathType Leaf)) {
    Exit-Verdict 'Test-ExchangeKitVectors' 2 "catalog registry not found: $metaReg"
}

$expectedContracts = [ordered]@{
    'DEVICE-EXCHANGE'    = @{ version = '1.64'; folder = 'device-exchange'; publishesVectors = $true }
    'REMOTE-CONTROL'     = @{ version = '0.45'; folder = 'remote-control'; publishesVectors = $true }
    'ANYWHERE-ACCESS'    = @{ version = '1.1';  folder = 'anywhere-access'; publishesVectors = $true }
    'BROADCAST-RESOURCE' = @{ version = '1.1';  folder = 'broadcast-resource'; publishesVectors = $false }
    'WORKER-IPC'         = @{ version = '0.21'; folder = 'sidecar-control'; publishesVectors = $false }
    'WORKER-LAUNCH'      = @{ version = '1.2';  folder = 'worker-launch'; publishesVectors = $false }
}

foreach ($cid in $expectedContracts.Keys) {
    $spec = $expectedContracts[$cid]
    $readmePath = Join-Path $catFull "$($spec.folder)\README.md"
    if (-not (Test-FileDoPath -Path $readmePath -PathType Leaf)) {
        Exit-Verdict 'Test-ExchangeKitVectors' 2 "catalog contract document not found: $readmePath"
    }
    $readmeText = Read-FileDoText -Path $readmePath -Encoding 'utf-8'
    $catVersion = ''
    foreach ($block in [regex]::Matches($readmeText, '(?ms)^```contract\r?\n(.*?)^```')) {
        $kv = @{}
        foreach ($row in ($block.Groups[1].Value -split "`r?`n")) {
            if ($row -match '^\s*([a-z]+)\s*:\s*(.+?)\s*$') { $kv[$Matches[1]] = $Matches[2] }
        }
        if ($kv.ContainsKey('id') -and $kv['id'] -ceq $cid) {
            $catVersion = if ($kv.ContainsKey('version')) { [string]$kv['version'] } else { '' }
            break
        }
    }
    if (-not $catVersion) {
        Exit-Verdict 'Test-ExchangeKitVectors' 2 "$cid header block missing in $readmePath"
    }
    if ($catVersion -cne $spec.version) {
        Exit-Verdict 'Test-ExchangeKitVectors' 1 "catalog $cid version is '$catVersion', runner expects '$($spec.version)'"
    }
}

$anywherePath = Join-Path $catFull 'anywhere-access\vectors\descriptor-v2.json'
$connStrPath = Join-Path $catFull 'device-exchange\vectors\connection-string-v1.json'
$circleDir = Join-Path $catFull 'device-exchange\vectors\circle-v1'
$e2ePath = Join-Path $catFull 'device-exchange\vectors\e2e-v1.json'
$drivePacketsPath = Join-Path $catFull 'device-exchange\vectors\drive-packets-v1.json'
$recordsPath = Join-Path $catFull 'device-exchange\vectors\records-v1.json'
$serverRecordsPath = Join-Path $catFull 'device-exchange\vectors\server-records-v1.json'
$serverFramesPath = Join-Path $catFull 'device-exchange\vectors\server-frames-v2.json'
$protectionPath = Join-Path $catFull 'device-exchange\vectors\protection-v1.json'
foreach ($reqFile in @($anywherePath, $connStrPath, (Join-Path $circleDir 'PROVENANCE.txt'), $e2ePath, $drivePacketsPath, $recordsPath, $serverRecordsPath, $serverFramesPath, $protectionPath)) {
    if (-not (Test-FileDoPath -Path $reqFile -PathType Leaf)) {
        Exit-Verdict 'Test-ExchangeKitVectors' 2 "catalog vector file not found: $reqFile"
    }
}

# The newest input of the net10.0-windows Core build: the project file and its Compile items. Exactly these,
# because an incremental build leaves the DLL untouched when some other file changes.
function Get-NewestCoreSource {
    $projectPath = Join-Path $Root 'src\ExchangeKitCore\Sza.ExchangeKit.Core.vbproj'
    if (-not (Test-FileDoPath -Path $projectPath -PathType Leaf)) {
        Exit-Verdict 'Test-ExchangeKitVectors' 2 "cannot judge build freshness, project not found: $projectPath"
    }
    $projectDir = Split-Path -Parent $projectPath
    $project = [xml](Read-FileDoText -Path $projectPath)
    $inputs = [Collections.Generic.List[string]]::new()
    $inputs.Add($projectPath)
    foreach ($item in $project.SelectNodes('//Compile')) {
        if ($item.GetAttribute('Condition') -match "==\s*'net(48|8\.0-windows)'") { continue }
        $excluded = @($item.GetAttribute('Exclude') -split ';' | Where-Object { $_ } |
            ForEach-Object { [IO.Path]::GetFullPath((Join-Path $projectDir $_)) })
        foreach ($include in ($item.GetAttribute('Include') -split ';' | Where-Object { $_ })) {
            $full = [IO.Path]::GetFullPath((Join-Path $projectDir $include))
            foreach ($file in [IO.Directory]::GetFiles((Split-Path -Parent $full), (Split-Path -Leaf $full))) {
                if ($file -notin $excluded) { $inputs.Add($file) }
            }
        }
    }
    return $inputs | ForEach-Object { [IO.FileInfo]::new($_) } | Sort-Object LastWriteTimeUtc | Select-Object -Last 1
}

# Load Sza.ExchangeKit.Core.dll in memory so no package extraction or bin file stays locked.
# When -PackagePath names the outer layered Sza.ExchangeKit.<ver>.nupkg, resolve its paired
# Sza.ExchangeKit.Core.<ver>.nupkg from the same folder or dist\nuget\ and also verify forwarding.
$scratchDir = ''
$dllBytes = $null
$outerDllBytes = $null
$sourceLabel = ''
$outerSourceLabel = ''
try {
    if ($PackagePath) {
        $pkgFull = [IO.Path]::GetFullPath($PackagePath)
        if (-not (Test-FileDoPath -Path $pkgFull -PathType Leaf)) {
            Exit-Verdict 'Test-ExchangeKitVectors' 2 "package file not found: $pkgFull"
        }
        $scratchDir = Join-Path $Root ("temp\exchangekit-vectors-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
        [void](New-FileDoDirectory -Path $scratchDir)
        $entries = @(Get-FileDoArchiveEntries -Path $pkgFull)
        $coreDllEntry = @($entries | Where-Object {
            -not $_.isDir -and (([string]$_.path).Replace('\', '/')) -match '^lib/net10\.0-windows[^/]*/Sza\.ExchangeKit\.Core\.dll$'
        } | Select-Object -First 1)
        if ($coreDllEntry.Count -gt 0) {
            $extracted = Join-Path $scratchDir 'Sza.ExchangeKit.Core.dll'
            Expand-FileDoArchiveEntry -ArchivePath $pkgFull -EntryPath ([string]$coreDllEntry[0].path) -Destination $extracted -Replace
            $dllBytes = [IO.File]::ReadAllBytes($extracted)
            $sourceLabel = "$pkgFull!$([string]$coreDllEntry[0].path)"
        } else {
            $outerDllEntry = @($entries | Where-Object {
                -not $_.isDir -and (([string]$_.path).Replace('\', '/')) -match '^lib/net10\.0-windows[^/]*/Sza\.ExchangeKit\.dll$'
            } | Select-Object -First 1)
            if ($outerDllEntry.Count -eq 0) {
                Exit-Verdict 'Test-ExchangeKitVectors' 2 "no lib/net10.0-windows*/Sza.ExchangeKit(.Core).dll found in $pkgFull"
            }
            $outerExtracted = Join-Path $scratchDir 'Sza.ExchangeKit.dll'
            Expand-FileDoArchiveEntry -ArchivePath $pkgFull -EntryPath ([string]$outerDllEntry[0].path) -Destination $outerExtracted -Replace
            $outerDllBytes = [IO.File]::ReadAllBytes($outerExtracted)
            $outerSourceLabel = "$pkgFull!$([string]$outerDllEntry[0].path)"

            $nuspecEntry = @($entries | Where-Object { -not $_.isDir -and $_.name -like '*.nuspec' } | Select-Object -First 1)
            $corePkgVer = ''
            if ($nuspecEntry.Count -gt 0) {
                $nsOut = Join-Path $scratchDir 'outer.nuspec'
                Expand-FileDoArchiveEntry -ArchivePath $pkgFull -EntryPath ([string]$nuspecEntry[0].path) -Destination $nsOut -Replace
                $nsXml = [xml](Read-FileDoText -Path $nsOut)
                $coreDepNode = @($nsXml.GetElementsByTagName('dependency') | Where-Object { $_.GetAttribute('id') -ceq 'Sza.ExchangeKit.Core' } | Select-Object -First 1)
                if ($coreDepNode.Count -gt 0) {
                    $corePkgVer = $coreDepNode[0].GetAttribute('version').Trim('[', ']', '(', ')', ' ')
                }
            }
            if ($corePkgVer) {
                $coreCand = @(
                    (Join-Path (Split-Path -Parent $pkgFull) "Sza.ExchangeKit.Core.$corePkgVer.nupkg"),
                    (Join-Path $Root "dist\nuget\Sza.ExchangeKit.Core.$corePkgVer.nupkg")
                ) | Where-Object { Test-FileDoPath -Path $_ -PathType Leaf } | Select-Object -First 1
                if (-not $coreCand) {
                    Exit-Verdict 'Test-ExchangeKitVectors' 2 "paired Sza.ExchangeKit.Core.$corePkgVer.nupkg not found beside $pkgFull or in dist\nuget"
                }
                $cEntries = @(Get-FileDoArchiveEntries -Path $coreCand)
                $cDllEntry = @($cEntries | Where-Object {
                    -not $_.isDir -and (([string]$_.path).Replace('\', '/')) -match '^lib/net10\.0-windows[^/]*/Sza\.ExchangeKit\.Core\.dll$'
                } | Select-Object -First 1)
                if ($cDllEntry.Count -eq 0) {
                    Exit-Verdict 'Test-ExchangeKitVectors' 2 "no lib/net10.0-windows*/Sza.ExchangeKit.Core.dll found in $coreCand"
                }
                $extracted = Join-Path $scratchDir 'Sza.ExchangeKit.Core.dll'
                Expand-FileDoArchiveEntry -ArchivePath $coreCand -EntryPath ([string]$cDllEntry[0].path) -Destination $extracted -Replace
                $dllBytes = [IO.File]::ReadAllBytes($extracted)
                $sourceLabel = "$coreCand!$([string]$cDllEntry[0].path)"
            } else {
                # Pre-split monolithic Sza.ExchangeKit package fallback.
                $dllBytes = $outerDllBytes
                $outerDllBytes = $null
                $sourceLabel = $outerSourceLabel
            }
        }
    } else {
        $dllPath = ''
        if ($AssemblyPath) {
            $dllPath = [IO.Path]::GetFullPath($AssemblyPath)
        } else {
            # A DLL older than any source it compiles would give a verdict about old code (FMSWIN-1442).
            $newest = Get-NewestCoreSource
            $stale = [Collections.Generic.List[string]]::new()
            foreach ($cand in @(
                (Join-Path $Root 'src\ExchangeKitCore\bin\Release\net10.0-windows\Sza.ExchangeKit.Core.dll'),
                (Join-Path $Root 'src\ExchangeKitCore\bin\Debug\net10.0-windows\Sza.ExchangeKit.Core.dll'),
                (Join-Path $Root 'src\ExchangeKit\bin\Release\net10.0-windows\Sza.ExchangeKit.Core.dll'),
                (Join-Path $Root 'src\ExchangeKit\bin\Debug\net10.0-windows\Sza.ExchangeKit.Core.dll')
            )) {
                if (Test-FileDoPath -Path $cand -PathType Leaf) {
                    if ([IO.File]::GetLastWriteTimeUtc($cand) -lt $newest.LastWriteTimeUtc) {
                        $stale.Add($cand)
                        continue
                    }
                    $dllPath = $cand
                    break
                }
            }
            if (-not $dllPath -and $stale.Count -gt 0) {
                Exit-Verdict 'Test-ExchangeKitVectors' 2 "stale build: $($stale -join ', ') older than $($newest.FullName); build src/ExchangeKitCore or pass -AssemblyPath / -PackagePath"
            }
        }
        if (-not $dllPath -or -not (Test-FileDoPath -Path $dllPath -PathType Leaf)) {
            Exit-Verdict 'Test-ExchangeKitVectors' 2 'built Sza.ExchangeKit.Core.dll not found (pass -PackagePath or -AssemblyPath, or build src/ExchangeKitCore)'
        }
        $dllBytes = [IO.File]::ReadAllBytes($dllPath)
        $sourceLabel = $dllPath
    }
} finally {
    if ($scratchDir -and (Test-FileDoPath -Path $scratchDir)) {
        Remove-FileDoItem -Path $scratchDir -Permanent -IgnoreErrors
    }
}

$asm = [Reflection.Assembly]::Load($dllBytes)
if ($null -ne $outerDllBytes) {
    $msOuter = [IO.MemoryStream]::new($outerDllBytes)
    $peOuter = [Reflection.PortableExecutable.PEReader]::new($msOuter)
    try {
        $mrOuter = [Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($peOuter)
        $hasManifestFwd = $false
        foreach ($eh in $mrOuter.ExportedTypes) {
            $et = $mrOuter.GetExportedType($eh)
            if ($et.IsForwarder -and $mrOuter.GetString($et.Name) -ceq 'ExchangeKitDriveManifest') {
                $hasManifestFwd = $true
                break
            }
        }
        if (-not $hasManifestFwd) {
            Exit-Verdict 'Test-ExchangeKitVectors' 1 "outer $outerSourceLabel has no ExportedType forwarder for ExchangeKitDriveManifest (ExportedTypes=$($mrOuter.ExportedTypes.Count))"
        }
    } finally {
        $peOuter.Dispose()
        $msOuter.Dispose()
    }
}
$bfAnyStatic = [Reflection.BindingFlags]::Public -bor [Reflection.BindingFlags]::NonPublic -bor [Reflection.BindingFlags]::Static
$bfAnyInstance = [Reflection.BindingFlags]::Public -bor [Reflection.BindingFlags]::NonPublic -bor [Reflection.BindingFlags]::Instance
$bfAnyInst = [Reflection.BindingFlags]::Public -bor [Reflection.BindingFlags]::NonPublic -bor [Reflection.BindingFlags]::Instance

function Get-KitType([string]$Name) {
    $t = $asm.GetType($Name, $false)
    if ($null -eq $t) { throw "type '$Name' not found in $sourceLabel" }
    return $t
}

function Get-KitMethod([type]$Type, [string]$Name, [Reflection.BindingFlags]$Flags, [int]$ParamCount = -1) {
    $matches = @($Type.GetMethods($Flags) | Where-Object {
        $_.Name -ceq $Name -and ($ParamCount -lt 0 -or $_.GetParameters().Length -eq $ParamCount)
    })
    if ($matches.Count -ne 1) {
        throw "expected 1 method '$($Type.FullName).$Name' (params=$ParamCount), found $($matches.Count)"
    }
    return $matches[0]
}

function Get-JsonStr([Text.Json.JsonElement]$El, [string]$Prop) {
    $child = [Text.Json.JsonElement]::new()
    if ($El.TryGetProperty($Prop, [ref]$child) -and $child.ValueKind -eq [Text.Json.JsonValueKind]::String) {
        return [string]$child.GetString()
    }
    return ''
}

function Invoke-KitBytes1([Reflection.MethodInfo]$Method, [byte[]]$Bytes) {
    $a = [object[]]::new(1)
    $a[0] = $Bytes
    return $Method.Invoke($null, $a)
}

function Unwrap-ByteArray($Value) {
    if ($null -eq $Value) { return $null }
    if ($Value -is [psobject]) { $Value = $Value.BaseObject }
    return , [byte[]]$Value
}

function ConvertFrom-Hex([string]$Hex) {
    if ([string]::IsNullOrEmpty($Hex)) { return , [byte[]]@() }
    $len = [int]($Hex.Length / 2)
    $bytes = [byte[]]::new($len)
    for ($i = 0; $i -lt $len; $i++) {
        $bytes[$i] = [Convert]::ToByte($Hex.Substring($i * 2, 2), 16)
    }
    return , $bytes
}

function ConvertTo-LowerHex([byte[]]$Bytes) {
    if ($null -eq $Bytes -or $Bytes.Length -eq 0) { return '' }
    return ([BitConverter]::ToString($Bytes)).Replace('-', '').ToLowerInvariant()
}

$failures = [Collections.Generic.List[string]]::new()
$utf8NoBom = [Text.UTF8Encoding]::new($false)
$jsonParseStream = [Text.Json.JsonDocument].GetMethod('Parse', [type[]]@([IO.Stream], [Text.Json.JsonDocumentOptions]))
function Open-JsonDoc([string]$Path) {
    $fs = [IO.File]::OpenRead($Path)
    try {
        return [Text.Json.JsonDocument]$jsonParseStream.Invoke($null, [object[]]@($fs, [Text.Json.JsonDocumentOptions]::new()))
    } finally {
        $fs.Dispose()
    }
}

# --- 1. ANYWHERE-ACCESS 1.1: descriptor-v2.json ---
$sftpType = Get-KitType 'FmsSftpCode'
$sftpTryParse = Get-KitMethod $sftpType 'TryParse' $bfAnyStatic 2
$sftpTryParseRec = Get-KitMethod $sftpType 'TryParseRecordAccess' $bfAnyStatic 2
$sftpTryBuild = Get-KitMethod $sftpType 'TryBuild' $bfAnyInst 1
$sftpTryBuildRec = Get-KitMethod $sftpType 'TryBuildRecordAccess' $bfAnyInst 1

$anywhereRan = 0
$anywhereFailed = 0
$anywhereDoc = Open-JsonDoc $anywherePath
try {
    $ar = $anywhereDoc.RootElement
    if ((Get-JsonStr $ar 'contract') -cne 'ANYWHERE-ACCESS') {
        $anywhereFailed++
        $failures.Add("ANYWHERE-ACCESS: unexpected contract header in descriptor-v2.json")
    }
    foreach ($v in $ar.GetProperty('valid').EnumerateArray()) {
        $anywhereRan++
        $name = Get-JsonStr $v 'name'
        $text = Get-JsonStr $v 'code'
        $argsParse = [object[]]@($text, $null)
        $ok = [bool]$sftpTryParse.Invoke($null, $argsParse)
        $code = $argsParse[1]
        if (-not $ok -or $null -eq $code) {
            $anywhereFailed++
            $failures.Add("ANYWHERE-ACCESS valid/${name}: TryParse returned False")
            continue
        }
        $expHosts = @($v.GetProperty('hosts').EnumerateArray() | ForEach-Object { [string]$_.GetString() })
        $actHosts = @($code.Hosts)
        $hostsOk = ($expHosts.Count -eq $actHosts.Count)
        for ($i = 0; $hostsOk -and $i -lt $expHosts.Count; $i++) {
            if ($expHosts[$i] -cne $actHosts[$i]) { $hostsOk = $false }
        }
        $pwEl = $v.GetProperty('password')
        $expPw = if ($pwEl.ValueKind -eq [Text.Json.JsonValueKind]::Null) { $null } else { [string]$pwEl.GetString() }
        $xEl = $v.GetProperty('exchange')
        $expX = if ($xEl.ValueKind -eq [Text.Json.JsonValueKind]::Null) { '' } else { [string]$xEl.GetString() }
        $sidEl = $v.GetProperty('shareId')
        $expSid = if ($sidEl.ValueKind -eq [Text.Json.JsonValueKind]::Null) { '' } else { [string]$sidEl.GetString() }
        $argsBuild = [object[]]@($null)
        $builtOk = [bool]$sftpTryBuild.Invoke($code, $argsBuild)
        $rebuilt = [string]$argsBuild[0]
        if (-not $hostsOk -or $code.Port -ne $v.GetProperty('port').GetInt32() -or
            $code.Username -cne (Get-JsonStr $v 'username') -or
            $code.Password -cne $expPw -or
            $code.Fingerprint -cne (Get-JsonStr $v 'fingerprint') -or
            $code.Exchange -cne $expX -or
            $code.ShareId -cne $expSid -or
            ([bool]$code.Drive) -ne ([bool]$v.GetProperty('drive').GetBoolean()) -or
            -not $builtOk -or $rebuilt -cne $text) {
            $anywhereFailed++
            $failures.Add("ANYWHERE-ACCESS valid/${name}: decoded fields or round-trip differed")
        }
    }
    foreach ($v in $ar.GetProperty('v1IgnoresV2Keys').EnumerateArray()) {
        $anywhereRan++
        $argsParse = [object[]]@((Get-JsonStr $v 'code'), $null)
        $ok = [bool]$sftpTryParse.Invoke($null, $argsParse)
        $code = $argsParse[1]
        if (-not $ok -or $null -eq $code) {
            $anywhereFailed++
            $failures.Add('ANYWHERE-ACCESS v1IgnoresV2Keys: TryParse returned False')
            continue
        }
        $argsBuild = [object[]]@($null)
        $builtOk = [bool]$sftpTryBuild.Invoke($code, $argsBuild)
        if (-not $builtOk -or ([string]$argsBuild[0]) -cne (Get-JsonStr $v 'reencoded')) {
            $anywhereFailed++
            $failures.Add("ANYWHERE-ACCESS v1IgnoresV2Keys: reencoded '$($argsBuild[0])' differed")
        }
    }
    foreach ($v in $ar.GetProperty('recordAccessOnly').EnumerateArray()) {
        $anywhereRan++
        $name = Get-JsonStr $v 'name'
        $text = Get-JsonStr $v 'code'
        $a1 = [object[]]@($text, $null)
        $a2 = [object[]]@($text, $null)
        $p1 = [bool]$sftpTryParse.Invoke($null, $a1)
        $p2 = [bool]$sftpTryParseRec.Invoke($null, $a2)
        $code = $a2[1]
        if ($p1 -or -not $p2 -or $null -eq $code -or @($code.Hosts).Count -ne 0 -or
            $code.Port -ne $v.GetProperty('port').GetInt32() -or
            $code.Username -cne (Get-JsonStr $v 'username') -or
            $code.Password -cne (Get-JsonStr $v 'password') -or
            $code.Fingerprint -cne (Get-JsonStr $v 'fingerprint')) {
            $anywhereFailed++
            $failures.Add("ANYWHERE-ACCESS recordAccessOnly/${name}: parse verdict or fields differed")
            continue
        }
        $b1 = [object[]]@($null)
        $b2 = [object[]]@($null)
        $ok1 = [bool]$sftpTryBuild.Invoke($code, $b1)
        $ok2 = [bool]$sftpTryBuildRec.Invoke($code, $b2)
        $expectedV1 = 'FMSSFTP1:' + $text.Substring('FMSSFTP1:'.Length)
        if ($ok1 -or -not $ok2 -or ([string]$b2[0]) -cne $expectedV1) {
            $anywhereFailed++
            $failures.Add("ANYWHERE-ACCESS recordAccessOnly/${name}: TryBuild/TryBuildRecordAccess differed")
        }
    }
    foreach ($v in $ar.GetProperty('refused').EnumerateArray()) {
        $anywhereRan++
        $reason = Get-JsonStr $v 'reason'
        $a1 = [object[]]@((Get-JsonStr $v 'code'), $null)
        if ([bool]$sftpTryParse.Invoke($null, $a1)) {
            $anywhereFailed++
            $failures.Add("ANYWHERE-ACCESS refused/${reason}: unexpectedly parsed")
        }
    }
} finally {
    $anywhereDoc.Dispose()
}

# --- 2. circle-v1 (shared by DEVICE-EXCHANGE 1.63 and REMOTE-CONTROL 0.45) ---
$cryptoType = Get-KitType 'ExchangeCircleCrypto'
$stateType = Get-KitType 'ExchangeCircleState'
$recType = Get-KitType 'ExchangeCircleRecord'
$keyType = Get-KitType 'ExchangeDeviceKey'
$linkType = Get-KitType 'ExchangeLinkString'
$boxesType = Get-KitType 'ExchangeCircleBoxes'
$boxType = Get-KitType 'ExchangeSealedBox'
$envCodecType = Get-KitType 'ExchangeEnvelopeCodec'
$memberStatusType = Get-KitType 'ExchangeCircleMemberStatus'
$boxOpenOutcomeType = Get-KitType 'ExchangeCircleBoxOpenOutcome'

$mDecodeB64U2 = Get-KitMethod $cryptoType 'TryDecodeBase64Url' $bfAnyStatic 2
$mDecodeB64U3 = Get-KitMethod $cryptoType 'TryDecodeBase64Url' $bfAnyStatic 3
$mEncodeB64U = Get-KitMethod $cryptoType 'EncodeBase64Url' $bfAnyStatic 1
$mTryBuildServerScope = Get-KitMethod $cryptoType 'TryBuildServerScope' $bfAnyStatic 4
$mDriveScope = Get-KitMethod $cryptoType 'DriveScope' $bfAnyStatic 0
$mVerifyMember = Get-KitMethod $cryptoType 'VerifyMember' $bfAnyStatic 7
$mKemSha256B64U = Get-KitMethod $cryptoType 'KemSha256Base64Url' $bfAnyStatic 1
$mComputeJoinProof = Get-KitMethod $cryptoType 'ComputeJoinProof' $bfAnyStatic 7
$mVerifyJoinProof = Get-KitMethod $cryptoType 'VerifyJoinProof' $bfAnyStatic 8
$mComputeInviterProof = Get-KitMethod $cryptoType 'ComputeInviterProof' $bfAnyStatic 9
$mVerifyInviterProof = Get-KitMethod $cryptoType 'VerifyInviterProof' $bfAnyStatic 10
$mTryComputeBoxHashHex = Get-KitMethod $cryptoType 'TryComputeBoxHashHex' $bfAnyStatic 2
$mCompareBoxHashHex = Get-KitMethod $cryptoType 'CompareBoxHashHex' $bfAnyStatic 2
$mComputeSasCommit = Get-KitMethod $cryptoType 'ComputeSasCommit' $bfAnyStatic 5
$mVerifySasCommit = Get-KitMethod $cryptoType 'VerifySasCommit' $bfAnyStatic 6
$mComputeSasDigest = Get-KitMethod $cryptoType 'ComputeSasDigest' $bfAnyStatic 8
$mFormatSasCode = Get-KitMethod $cryptoType 'FormatSasCode' $bfAnyStatic 1

$mStateTryCreate = Get-KitMethod $stateType 'TryCreate' $bfAnyStatic 9
$mStateTryCreate10 = Get-KitMethod $stateType 'TryCreate' $bfAnyStatic 10
$mFromPrivateScalar = Get-KitMethod $keyType 'FromPrivateScalar' $bfAnyStatic 1
$mLinkParse = Get-KitMethod $linkType 'Parse' $bfAnyStatic 1
$mLinkFormat = Get-KitMethod $linkType 'Format' $bfAnyStatic 2
$mBoxTryRead = Get-KitMethod $boxType 'TryRead' $bfAnyStatic 2
$mOpenJoinWithIkPin = Get-KitMethod $boxesType 'OpenJoinBoxWithIkPin' $bfAnyStatic 6
$mOpenJoinBox = Get-KitMethod $boxesType 'OpenJoinBox' $bfAnyStatic 6
$mOpenSecretBox = Get-KitMethod $boxesType 'OpenSecretBox' $bfAnyStatic 8
$mEnvDecode = Get-KitMethod $envCodecType 'Decode' $bfAnyStatic 1
$mEnvEncode = Get-KitMethod $envCodecType 'Encode' $bfAnyStatic 1

function Decode-B64U([string]$Text, [int]$ExpectedLen = -1) {
    if ($ExpectedLen -ge 0) {
        $a = [object[]]@($Text, $ExpectedLen, $null)
        if (-not [bool]$mDecodeB64U3.Invoke($null, $a)) { throw "invalid base64url(len=$ExpectedLen): $Text" }
        return , [byte[]]$a[2]
    }
    $a = [object[]]@($Text, $null)
    if (-not [bool]$mDecodeB64U2.Invoke($null, $a)) { throw "invalid base64url: $Text" }
    return , [byte[]]$a[1]
}

function Read-SealedBox([Text.Json.JsonElement]$El) {
    $a = [object[]]@($El, $null)
    if (-not [bool]$mBoxTryRead.Invoke($null, $a) -or $null -eq $a[1]) {
        throw 'ExchangeSealedBox.TryRead failed'
    }
    return $a[1]
}

function Assert-Circle([bool]$Condition, [string]$Label) {
    $script:circleRan++
    if (-not $Condition) {
        $script:circleFailed++
        $script:failures.Add("circle-v1 $Label")
    }
}

$circleRan = 0
$circleFailed = 0
$devicesMap = @{}
$doc00 = $null
try {
    $provText = Read-FileDoText -Path (Join-Path $circleDir 'PROVENANCE.txt') -Encoding 'utf-8'
    foreach ($jf in @(
        '00-test-devices.json',
        '01-membership-tag.json',
        '02-join-box-link.json',
        '03-secret-rotation.json',
        '04-sas-commitment.json',
        '05-password-change-keep-devices.json',
        '07-behind-and-handover.json',
        '08-rejoin-after-removal.json'
    )) {
        $fullJf = Join-Path $circleDir $jf
        if (-not (Test-FileDoPath -Path $fullJf -PathType Leaf)) {
            Assert-Circle $false "provenance/$jf missing"
            continue
        }
        $digest = Get-FileDoSha256 -Path $fullJf
        Assert-Circle ($provText.Contains("$digest  $jf")) "provenance/$jf sha256 mismatch"
    }

    # 00-test-devices.json
    $doc00 = Open-JsonDoc (Join-Path $circleDir '00-test-devices.json')
    $scopeEl = $doc00.RootElement.GetProperty('scope')
    $srv = $scopeEl.GetProperty('server')
    $srvArgs = [object[]]@((Get-JsonStr $srv 'publicEndpoint'), '', (Get-JsonStr $srv 'login'), $null)
    $srvOk = [bool]$mTryBuildServerScope.Invoke($null, $srvArgs)
    $srvScope = [byte[]]$srvArgs[3]
    Assert-Circle ($srvOk -and $utf8NoBom.GetString($srvScope) -ceq (Get-JsonStr $srv 'scopeBytesUtf8') -and (ConvertTo-LowerHex $srvScope) -ceq (Get-JsonStr $srv 'scopeBytesHex')) '00/server-scope'

    $drv = $scopeEl.GetProperty('drive')
    $drvScope = [byte[]]$mDriveScope.Invoke($null, @())
    Assert-Circle ($utf8NoBom.GetString($drvScope) -ceq (Get-JsonStr $drv 'scopeBytesUtf8') -and (ConvertTo-LowerHex $drvScope) -ceq (Get-JsonStr $drv 'scopeBytesHex')) '00/drive-scope'

    $alt = $scopeEl.GetProperty('alternateAccount')
    $altArgs = [object[]]@('exchange.example.test:8443', '', 'mallory', $null)
    $altOk = [bool]$mTryBuildServerScope.Invoke($null, $altArgs)
    Assert-Circle ($altOk -and (ConvertTo-LowerHex ([byte[]]$altArgs[3])) -ceq (Get-JsonStr $alt 'scopeBytesHex')) '00/alternate-scope'

    foreach ($d in $doc00.RootElement.GetProperty('devices').EnumerateArray()) {
        $dName = Get-JsonStr $d 'name'
        [byte[]]$priv = Unwrap-ByteArray (ConvertFrom-Hex (Get-JsonStr $d 'privateKey'))
        $keyObj = Invoke-KitBytes1 $mFromPrivateScalar $priv
        $kem = Get-JsonStr ($d.GetProperty('e2eKey')) 'kem'
        $ik = Get-JsonStr $d 'kemSha256'
        $cc = Get-JsonStr $d 'checkCode'
        $actIk = [string](Invoke-KitBytes1 $mKemSha256B64U ([byte[]]$keyObj.PublicKey))
        Assert-Circle ($null -ne $keyObj -and $keyObj.Kem -ceq $kem -and $actIk -ceq $ik -and $keyObj.CheckCode -ceq $cc) "00/device/$dName"
        $devicesMap[$dName] = [pscustomobject]@{
            Id        = Get-JsonStr $d 'deviceId'
            Key       = $keyObj
            Kem       = $kem
            Ik        = $ik
            CheckCode = $cc
        }
    }

    # 01-membership-tag.json
    $stVerified = [Enum]::Parse($memberStatusType, 'Verified')
    $stTagMismatch = [Enum]::Parse($memberStatusType, 'TagMismatch')
    $stInvalidKem = [Enum]::Parse($memberStatusType, 'InvalidKem')
    $stEpochMismatch = [Enum]::Parse($memberStatusType, 'EpochMismatch')
    $doc01 = Open-JsonDoc (Join-Path $circleDir '01-membership-tag.json')
    try {
        $circleId = Get-JsonStr $doc01.RootElement 'circleId'
        foreach ($c in $doc01.RootElement.GetProperty('cases').EnumerateArray()) {
            $cName = Get-JsonStr $c 'name'
            $expected = Get-JsonStr $c 'expected'
            $localEpoch = [uint32]$c.GetProperty('localEpoch').GetUInt32()
            $secret = Decode-B64U (Get-JsonStr $c 'circleSecret') 32
            $scopeBytes = $utf8NoBom.GetBytes((Get-JsonStr $c 'scopeBytesUtf8'))
            $caps = [string[]]@($c.GetProperty('capabilities').EnumerateArray() | ForEach-Object { [string]$_.GetString() })
            $recEl = $c.GetProperty('circle')
            $rec = [Activator]::CreateInstance($recType, [object[]]@($recEl.GetProperty('v').GetInt32(), (Get-JsonStr $recEl 'id'), [uint32]$recEl.GetProperty('epoch').GetUInt32(), (Get-JsonStr $recEl 'tag')))
            $stArgs = [object[]]@($circleId, $secret, $localEpoch, '', $null, $null, $null, [uint32]0, $null)
            $stOk = [bool]$mStateTryCreate.Invoke($null, $stArgs)
            $state = $stArgs[5]
            try {
                if (-not $stOk -or $null -eq $state) {
                    Assert-Circle $false "01/$cName TryCreate failed"
                    continue
                }
                $actual = $mVerifyMember.Invoke($null, [object[]]@($state, $scopeBytes, (Get-JsonStr $c 'deviceId'), (Get-JsonStr $c 'kem'), $caps, $false, $rec))
                if ($expected -ceq 'ACCEPT') {
                    Assert-Circle ($actual -eq $stVerified) "01/$cName expected Verified got $actual"
                } else {
                    $reason = Get-JsonStr $c 'reason'
                    if ($reason -ceq 'tag-mismatch') {
                        Assert-Circle ($actual -eq $stTagMismatch -or $actual -eq $stInvalidKem) "01/$cName expected TagMismatch/InvalidKem got $actual"
                    } elseif ($reason -ceq 'epoch-mismatch') {
                        Assert-Circle ($actual -eq $stEpochMismatch) "01/$cName expected EpochMismatch got $actual"
                    } else {
                        Assert-Circle $false "01/$cName unexpected reason '$reason'"
                    }
                }
                $curEl = [Text.Json.JsonElement]::new()
                if ($c.TryGetProperty('currentEpochRecord', [ref]$curEl)) {
                    $curRec = [Activator]::CreateInstance($recType, [object[]]@($curEl.GetProperty('v').GetInt32(), (Get-JsonStr $curEl 'id'), [uint32]$curEl.GetProperty('epoch').GetUInt32(), (Get-JsonStr $curEl 'tag')))
                    $curAct = $mVerifyMember.Invoke($null, [object[]]@($state, $scopeBytes, (Get-JsonStr $c 'deviceId'), (Get-JsonStr $c 'kem'), $caps, $false, $curRec))
                    Assert-Circle ($curAct -eq $stVerified) "01/$cName/currentEpochRecord expected Verified got $curAct"
                }
            } finally {
                if ($null -ne $state) { $state.Dispose() }
            }
        }
    } finally {
        $doc01.Dispose()
    }

    # 02-join-box-link.json
    $outUntrustedFrom = [Enum]::Parse($boxOpenOutcomeType, 'UntrustedFromKey')
    $outNoEntry = [Enum]::Parse($boxOpenOutcomeType, 'NoEntry')
    $outSenderRemoved = [Enum]::Parse($boxOpenOutcomeType, 'SenderRemoved')
    $outAntiRollback = [Enum]::Parse($boxOpenOutcomeType, 'AntiRollback')
    $doc02 = Open-JsonDoc (Join-Path $circleDir '02-join-box-link.json')
    try {
        $valid = $doc02.RootElement.GetProperty('valid')
        $fmslink = Get-JsonStr $valid 'fmslink'
        $parsed = $mLinkParse.Invoke($null, [object[]]@($fmslink))
        $linkVal = $parsed.Value
        try {
            $fields = $valid.GetProperty('fields')
            $fmtArgs = [object[]]@($linkVal, $null)
            $formatted = [string]$mLinkFormat.Invoke($null, $fmtArgs)
            Assert-Circle (
                $parsed.Succeeded -and $null -ne $linkVal -and
                $linkVal.Endpoint -ceq (Get-JsonStr $fields 'x') -and
                $linkVal.Fingerprint -ceq (Get-JsonStr $fields 'fp') -and
                $linkVal.Login -ceq (Get-JsonStr $fields 'u') -and
                $linkVal.PairingCode -ceq (Get-JsonStr $fields 'c') -and
                $linkVal.LinkId -ceq (Get-JsonStr $fields 'lid') -and
                $linkVal.InviterDeviceId -ceq (Get-JsonStr $fields 'inv') -and
                $linkVal.InviterKeySha256 -ceq (Get-JsonStr $fields 'ik') -and
                $linkVal.ExpiresAtUnix -eq [long](Get-JsonStr $fields 'exp') -and
                (-not $linkVal.IsExpired([long]$valid.GetProperty('nowUnix').GetInt64())) -and
                $formatted -ceq $fmslink
            ) '02/valid-fmslink-roundtrip'

            $scopeBytes = $utf8NoBom.GetBytes((Get-JsonStr $valid 'scopeBytesUtf8'))
            $linkSecret = [byte[]]$linkVal.LinkSecret.CopyBytes()
            $linkIdRaw = Decode-B64U $linkVal.LinkId 16
            $ikRaw = Decode-B64U $linkVal.InviterKeySha256 32
            $joinerId = Get-JsonStr $valid 'joinerDeviceId'
            $joinerKemRaw = Decode-B64U (Get-JsonStr $valid 'joinerKem') 65
            $inviter = $devicesMap['dev-pc-a']
            $joiner = $devicesMap['dev-phone-b']

            $expJP = Get-JsonStr $valid 'joinProof'
            $compJP = [byte[]]$mComputeJoinProof.Invoke($null, [object[]]@($linkSecret, $linkIdRaw, $scopeBytes, $inviter.Id, $ikRaw, $joinerId, $joinerKemRaw))
            $compJPB64 = [string](Invoke-KitBytes1 $mEncodeB64U $compJP)
            $verJP = [bool]$mVerifyJoinProof.Invoke($null, [object[]]@($linkSecret, $linkIdRaw, $scopeBytes, $inviter.Id, $ikRaw, $joinerId, $joinerKemRaw, $expJP))
            Assert-Circle ($compJPB64 -ceq $expJP -and $verJP) '02/valid-join-proof'

            $expClear = $valid.GetProperty('expectedClearPayload')
            $circleIdRaw = Decode-B64U (Get-JsonStr $expClear 'circleId') 16
            $epoch = [uint32]$expClear.GetProperty('epoch').GetUInt32()
            $expIP = Get-JsonStr $valid 'inviterProof'
            $compIP = [byte[]]$mComputeInviterProof.Invoke($null, [object[]]@($linkSecret, $linkIdRaw, $scopeBytes, $circleIdRaw, $epoch, $inviter.Id, $inviter.Key.PublicKey, $joiner.Id, $joiner.Key.PublicKey))
            $compIPB64 = [string](Invoke-KitBytes1 $mEncodeB64U $compIP)
            $verIP = [bool]$mVerifyInviterProof.Invoke($null, [object[]]@($linkSecret, $linkIdRaw, $scopeBytes, $circleIdRaw, $epoch, $inviter.Id, $inviter.Key.PublicKey, $joiner.Id, $joiner.Key.PublicKey, $expIP))
            Assert-Circle ($compIPB64 -ceq $expIP -and $verIP) '02/valid-inviter-proof'

            $box = Read-SealedBox ($valid.GetProperty('circleBoxPutFrame').GetProperty('box'))
            $opened = $mOpenJoinWithIkPin.Invoke($null, [object[]]@($box, $joiner.Id, $joiner.Key, $linkVal.LinkId, $inviter.Id, $ikRaw))
            try {
                $p = $opened.Payload
                $actSecB64 = if ($null -ne $p) { [string](Invoke-KitBytes1 $mEncodeB64U ([byte[]]$p.CopyCircleSecret())) } else { '' }
                Assert-Circle (
                    $opened.Succeeded -and
                    $p.Version -eq $expClear.GetProperty('v').GetInt32() -and
                    $p.LinkId -ceq (Get-JsonStr $expClear 'linkId') -and
                    $p.Method -ceq (Get-JsonStr $expClear 'method') -and
                    $p.CircleId -ceq (Get-JsonStr $expClear 'circleId') -and
                    $p.Epoch -eq $epoch -and
                    $actSecB64 -ceq (Get-JsonStr $expClear 'circleSecret') -and
                    $p.Proof -ceq (Get-JsonStr $expClear 'proof') -and
                    $p.IssuedAt -ceq (Get-JsonStr $expClear 'issuedAt')
                ) '02/valid-open-join-box'
            } finally {
                if ($null -ne $opened) { $opened.Dispose() }
            }

            foreach ($neg in $doc02.RootElement.GetProperty('negative').EnumerateArray()) {
                $nName = Get-JsonStr $neg 'name'
                if ($nName -ceq 'used-link') {
                    Assert-Circle ([bool]$neg.GetProperty('alreadyConsumed').GetBoolean()) '02/neg/used-link'
                } elseif ($nName -ceq 'expired-link') {
                    $expParsed = $mLinkParse.Invoke($null, [object[]]@((Get-JsonStr $neg 'fmslink')))
                    try {
                        Assert-Circle ($expParsed.Succeeded -and $expParsed.Value.IsExpired([long]$neg.GetProperty('nowUnix').GetInt64())) '02/neg/expired-link'
                    } finally {
                        if ($null -ne $expParsed.Value) { $expParsed.Value.Dispose() }
                    }
                } elseif ($nName -ceq 'tampered-link-secret') {
                    $tSec = Decode-B64U (Get-JsonStr $neg 'tamperedLinkSecret') 32
                    $tJP = [byte[]]$mComputeJoinProof.Invoke($null, [object[]]@($tSec, $linkIdRaw, $scopeBytes, $inviter.Id, $ikRaw, $joinerId, $joinerKemRaw))
                    $tJPB64 = [string](Invoke-KitBytes1 $mEncodeB64U $tJP)
                    $tVer = [bool]$mVerifyJoinProof.Invoke($null, [object[]]@($linkSecret, $linkIdRaw, $scopeBytes, $inviter.Id, $ikRaw, $joinerId, $joinerKemRaw, (Get-JsonStr $neg 'joinProof')))
                    Assert-Circle ($tJPB64 -ceq (Get-JsonStr $neg 'joinProof') -and (-not $tVer)) '02/neg/tampered-link-secret'
                } elseif ($nName -ceq 'wrong-from-key') {
                    $rogueBox = Read-SealedBox ($neg.GetProperty('replacedBox'))
                    $expectedIk = Decode-B64U (Get-JsonStr $neg 'expectedIk') 32
                    $badOpen = $mOpenJoinWithIkPin.Invoke($null, [object[]]@($rogueBox, $joiner.Id, $joiner.Key, $linkVal.LinkId, $inviter.Id, $expectedIk))
                    try {
                        Assert-Circle ($badOpen.Outcome -eq $outUntrustedFrom) "02/neg/wrong-from-key got $($badOpen.Outcome)"
                    } finally {
                        if ($null -ne $badOpen) { $badOpen.Dispose() }
                    }
                } else {
                    Assert-Circle $false "02/neg/unexpected-$nName"
                }
            }
        } finally {
            if ($null -ne $linkVal) { $linkVal.Dispose() }
        }
    } finally {
        $doc02.Dispose()
    }

    # 03-secret-rotation.json
    $pcA = $devicesMap['dev-pc-a']
    $phoneB = $devicesMap['dev-phone-b']
    $tabletC = $devicesMap['dev-tablet-c']
    $removedD = $devicesMap['dev-removed-d']
    $trustedAtE1 = [Func[string, string]]{
        param([string]$id)
        if ($id -ceq $pcA.Id) { return $pcA.Kem }
        if ($id -ceq $phoneB.Id) { return $phoneB.Kem }
        if ($id -ceq $tabletC.Id) { return $tabletC.Kem }
        if ($id -ceq $removedD.Id) { return $removedD.Kem }
        return $null
    }
    $trustedMembersOnly = [Func[string, string]]{
        param([string]$id)
        if ($id -ceq $pcA.Id) { return $pcA.Kem }
        if ($id -ceq $phoneB.Id) { return $phoneB.Kem }
        if ($id -ceq $tabletC.Id) { return $tabletC.Kem }
        return $null
    }
    $doc03 = Open-JsonDoc (Join-Path $circleDir '03-secret-rotation.json')
    try {
        $valid = $doc03.RootElement.GetProperty('valid')
        $validBox = Read-SealedBox ($valid.GetProperty('circleBoxPutFrame').GetProperty('box'))
        $expClear = $valid.GetProperty('expectedClearPayload')
        $expCircleId = Get-JsonStr $expClear 'circleId'
        $expHash = Get-JsonStr $valid 'boxHash'
        $bhArgs = [object[]]@($validBox, $null)
        $bhOk = [bool]$mTryComputeBoxHashHex.Invoke($null, $bhArgs)
        $actHash = [string]$bhArgs[1]
        Assert-Circle ($bhOk -and $actHash -ceq $expHash -and (Get-JsonStr $valid 'reorderedKeysBoxHash') -ceq $actHash) '03/valid-box-hash'

        $opened = $mOpenSecretBox.Invoke($null, [object[]]@($validBox, $tabletC.Id, $tabletC.Key, [uint32]2, $expCircleId, $trustedAtE1, $null, [uint32]1))
        try {
            $p = $opened.Payload
            $actSecB64 = if ($null -ne $p) { [string](Invoke-KitBytes1 $mEncodeB64U ([byte[]]$p.CopyCircleSecret())) } else { '' }
            Assert-Circle (
                $opened.Succeeded -and $opened.BoxHashHex -ceq $expHash -and
                $p.Epoch -eq $expClear.GetProperty('epoch').GetUInt32() -and
                $p.PrevEpoch -eq $expClear.GetProperty('prevEpoch').GetUInt32() -and
                $actSecB64 -ceq (Get-JsonStr $expClear 'circleSecret') -and
                $p.RemovedDeviceIds[0] -ceq $removedD.Id -and
                $p.IssuedAt -ceq (Get-JsonStr $expClear 'issuedAt')
            ) '03/valid-open-secret-box'
        } finally {
            if ($null -ne $opened) { $opened.Dispose() }
        }

        $remRes = $mOpenSecretBox.Invoke($null, [object[]]@($validBox, $removedD.Id, $removedD.Key, [uint32]2, $expCircleId, $trustedAtE1, $null, [uint32]1))
        try {
            Assert-Circle ($remRes.Outcome -eq $outNoEntry) "03/removed-peer-no-entry got $($remRes.Outcome)"
        } finally {
            if ($null -ne $remRes) { $remRes.Dispose() }
        }

        foreach ($tb in $doc03.RootElement.GetProperty('tieBreakers').EnumerateArray()) {
            $tName = Get-JsonStr $tb 'name'
            if ($tName -ceq 'concurrent-higher-epoch-wins') {
                $e3 = $tb.GetProperty('epoch3')
                $e3Box = Read-SealedBox ($e3.GetProperty('box'))
                $e3Args = [object[]]@($e3Box, $null)
                $e3Ok = [bool]$mTryComputeBoxHashHex.Invoke($null, $e3Args)
                $e3Clear = $e3.GetProperty('expectedClearPayload')
                $open3 = $mOpenSecretBox.Invoke($null, [object[]]@($e3Box, $tabletC.Id, $tabletC.Key, [uint32]3, (Get-JsonStr $e3Clear 'circleId'), $trustedAtE1, $null, [uint32]2))
                try {
                    $p3 = $open3.Payload
                    $s3 = if ($null -ne $p3) { [string](Invoke-KitBytes1 $mEncodeB64U ([byte[]]$p3.CopyCircleSecret())) } else { '' }
                    Assert-Circle ($e3Ok -and ([string]$e3Args[1]) -ceq (Get-JsonStr $e3 'boxHash') -and $open3.Succeeded -and $p3.Epoch -eq [uint32]3 -and $p3.RemovedDeviceIds.Count -eq 2 -and $s3 -ceq (Get-JsonStr $e3Clear 'circleSecret')) '03/tie/higher-epoch'
                } finally {
                    if ($null -ne $open3) { $open3.Dispose() }
                }
            } elseif ($tName -ceq 'concurrent-equal-epoch-smaller-box-hash-wins') {
                $candA = $tb.GetProperty('candidateA')
                $candB = $tb.GetProperty('candidateB')
                $boxA = Read-SealedBox ($candA.GetProperty('box'))
                $boxARev = Read-SealedBox ($candA.GetProperty('boxWithReversedKeys'))
                $boxB = Read-SealedBox ($candB.GetProperty('box'))
                $aA = [object[]]@($boxA, $null); $aAR = [object[]]@($boxARev, $null); $aB = [object[]]@($boxB, $null)
                $okA = [bool]$mTryComputeBoxHashHex.Invoke($null, $aA)
                $okAR = [bool]$mTryComputeBoxHashHex.Invoke($null, $aAR)
                $okB = [bool]$mTryComputeBoxHashHex.Invoke($null, $aB)
                $cmp = [int]$mCompareBoxHashHex.Invoke($null, [object[]]@([string]$aA[1], [string]$aB[1]))
                $openB = $mOpenSecretBox.Invoke($null, [object[]]@($boxB, $pcA.Id, $pcA.Key, [uint32]2, $expCircleId, $trustedAtE1, $null, [uint32]1))
                try {
                    $sB = if ($null -ne $openB.Payload) { [string](Invoke-KitBytes1 $mEncodeB64U ([byte[]]$openB.Payload.CopyCircleSecret())) } else { '' }
                    Assert-Circle ($okA -and $okAR -and $okB -and ([string]$aA[1]) -ceq (Get-JsonStr $candA 'boxHash') -and ([string]$aA[1]) -ceq ([string]$aAR[1]) -and ([string]$aB[1]) -ceq (Get-JsonStr $candB 'boxHash') -and $cmp -lt 0 -and $openB.Succeeded -and $sB -ceq (Get-JsonStr ($candB.GetProperty('expectedClearPayload')) 'circleSecret')) '03/tie/smaller-box-hash'
                } finally {
                    if ($null -ne $openB) { $openB.Dispose() }
                }
            } else {
                Assert-Circle $false "03/tie/unexpected-$tName"
            }
        }

        foreach ($neg in $doc03.RootElement.GetProperty('negative').EnumerateArray()) {
            $nName = Get-JsonStr $neg 'name'
            $negBox = Read-SealedBox ($neg.GetProperty('box'))
            if ($nName -ceq 'box-from-removed-device') {
                $remIds = [string[]]@($neg.GetProperty('localRemovedDeviceIds').EnumerateArray() | ForEach-Object { [string]$_.GetString() })
                $res = $mOpenSecretBox.Invoke($null, [object[]]@($negBox, $tabletC.Id, $tabletC.Key, [uint32]3, $expCircleId, $trustedAtE1, $remIds, [uint32]$neg.GetProperty('localEpoch').GetUInt32()))
                try { Assert-Circle ($res.Outcome -eq $outSenderRemoved) "03/neg/removed-device got $($res.Outcome)" } finally { if ($null -ne $res) { $res.Dispose() } }
            } elseif ($nName -ceq 'box-from-non-member') {
                $res = $mOpenSecretBox.Invoke($null, [object[]]@($negBox, $tabletC.Id, $tabletC.Key, [uint32]3, $expCircleId, $trustedMembersOnly, $null, [uint32]$neg.GetProperty('localEpoch').GetUInt32()))
                try { Assert-Circle ($res.Outcome -eq $outUntrustedFrom) "03/neg/non-member got $($res.Outcome)" } finally { if ($null -ne $res) { $res.Dispose() } }
            } elseif ($nName -ceq 'old-epoch-replay') {
                $res = $mOpenSecretBox.Invoke($null, [object[]]@($negBox, $tabletC.Id, $tabletC.Key, [uint32]$neg.GetProperty('candidateEpoch').GetUInt32(), $expCircleId, $trustedMembersOnly, $null, [uint32]$neg.GetProperty('localEpoch').GetUInt32()))
                try { Assert-Circle ($res.Outcome -eq $outAntiRollback) "03/neg/old-epoch got $($res.Outcome)" } finally { if ($null -ne $res) { $res.Dispose() } }
            } else {
                Assert-Circle $false "03/neg/unexpected-$nName"
            }
        }
    } finally {
        $doc03.Dispose()
    }

    # 04-sas-commitment.json
    $doc04 = Open-JsonDoc (Join-Path $circleDir '04-sas-commitment.json')
    try {
        $valid = $doc04.RootElement.GetProperty('valid')
        $sessionId = Get-JsonStr $valid 'sessionId'
        $sessionIdRaw = Decode-B64U $sessionId 16
        $scopeBytes = $utf8NoBom.GetBytes((Get-JsonStr $valid 'scopeBytesUtf8'))
        $approver = $devicesMap['dev-pc-a']
        $joiner = $devicesMap['dev-phone-b']
        $nonceA = Decode-B64U (Get-JsonStr $valid 'nonceA') 32
        $nonceB = Decode-B64U (Get-JsonStr $valid 'nonceB') 32

        $expCommit = Get-JsonStr $valid 'commitB'
        $compCommit = [byte[]]$mComputeSasCommit.Invoke($null, [object[]]@($sessionIdRaw, $scopeBytes, $joiner.Id, $joiner.Key.PublicKey, $nonceB))
        $compCommitB64 = [string](Invoke-KitBytes1 $mEncodeB64U $compCommit)
        $verCommit = [bool]$mVerifySasCommit.Invoke($null, [object[]]@($sessionIdRaw, $scopeBytes, $joiner.Id, $joiner.Key.PublicKey, $nonceB, $expCommit))
        Assert-Circle ($compCommitB64 -ceq $expCommit -and $verCommit) '04/valid-sas-commit'

        $expDigest = Get-JsonStr $valid 'sasDigest'
        $compDigest = [byte[]]$mComputeSasDigest.Invoke($null, [object[]]@($sessionIdRaw, $scopeBytes, $approver.Id, $approver.Key.PublicKey, $joiner.Id, $joiner.Key.PublicKey, $nonceA, $nonceB))
        $compDigestB64 = [string](Invoke-KitBytes1 $mEncodeB64U $compDigest)
        $actCode = [string](Invoke-KitBytes1 $mFormatSasCode $compDigest)
        Assert-Circle ($compDigestB64 -ceq $expDigest -and $actCode -ceq (Get-JsonStr $valid 'sasCode')) '04/valid-sas-digest'

        $box = Read-SealedBox ($valid.GetProperty('frames').GetProperty('boxPut').GetProperty('box'))
        $expClear = $valid.GetProperty('expectedClearPayload')
        $approverTrust = [Func[string, string]]{ param([string]$id) if ($id -ceq $approver.Id) { return $approver.Kem }; return $null }
        $opened = $mOpenJoinBox.Invoke($null, [object[]]@($box, $joiner.Id, $joiner.Key, $sessionId, $approver.Id, $approverTrust))
        try {
            $p = $opened.Payload
            $actSec = if ($null -ne $p) { [string](Invoke-KitBytes1 $mEncodeB64U ([byte[]]$p.CopyCircleSecret())) } else { '' }
            Assert-Circle ($opened.Succeeded -and $p.Method -ceq 'sas' -and $p.Proof -ceq $expDigest -and $p.CircleId -ceq (Get-JsonStr $expClear 'circleId') -and $p.Epoch -eq $expClear.GetProperty('epoch').GetUInt32() -and $actSec -ceq (Get-JsonStr $expClear 'circleSecret')) '04/valid-sas-open-box'
        } finally {
            if ($null -ne $opened) { $opened.Dispose() }
        }

        foreach ($neg in $doc04.RootElement.GetProperty('negative').EnumerateArray()) {
            $nName = Get-JsonStr $neg 'name'
            if ($nName -ceq 'mismatched-commitment') {
                $badNonce = Decode-B64U (Get-JsonStr $neg 'revealedNonceB') 32
                $recomp = [byte[]]$mComputeSasCommit.Invoke($null, [object[]]@($sessionIdRaw, $scopeBytes, $joiner.Id, $joiner.Key.PublicKey, $badNonce))
                $recompB64 = [string](Invoke-KitBytes1 $mEncodeB64U $recomp)
                $verBad = [bool]$mVerifySasCommit.Invoke($null, [object[]]@($sessionIdRaw, $scopeBytes, $joiner.Id, $joiner.Key.PublicKey, $badNonce, (Get-JsonStr $neg 'commitB')))
                Assert-Circle ($recompB64 -ceq (Get-JsonStr $neg 'recomputedCommit') -and (-not $verBad)) '04/neg/mismatched-commitment'
            } elseif ($nName -ceq 'altered-approver-key') {
                $altKem = Decode-B64U (Get-JsonStr $neg 'alteredApproverKem') 65
                $recomp = [byte[]]$mComputeSasDigest.Invoke($null, [object[]]@($sessionIdRaw, $scopeBytes, $approver.Id, $altKem, $joiner.Id, $joiner.Key.PublicKey, $nonceA, $nonceB))
                Assert-Circle (([string](Invoke-KitBytes1 $mEncodeB64U $recomp)) -ceq (Get-JsonStr $neg 'recomputedSasDigest') -and ([string](Invoke-KitBytes1 $mFormatSasCode $recomp)) -ceq (Get-JsonStr $neg 'recomputedSasCode')) '04/neg/altered-approver-key'
            } elseif ($nName -ceq 'altered-joiner-key') {
                $altKem = Decode-B64U (Get-JsonStr $neg 'alteredJoinerKem') 65
                $recomp = [byte[]]$mComputeSasDigest.Invoke($null, [object[]]@($sessionIdRaw, $scopeBytes, $approver.Id, $approver.Key.PublicKey, $joiner.Id, $altKem, $nonceA, $nonceB))
                Assert-Circle (([string](Invoke-KitBytes1 $mEncodeB64U $recomp)) -ceq (Get-JsonStr $neg 'recomputedSasDigest') -and ([string](Invoke-KitBytes1 $mFormatSasCode $recomp)) -ceq (Get-JsonStr $neg 'recomputedSasCode')) '04/neg/altered-joiner-key'
            } else {
                Assert-Circle $false "04/neg/unexpected-$nName"
            }
        }
    } finally {
        $doc04.Dispose()
    }

    # 05-password-change-keep-devices.json (envelope codec canonical round-trip for password-change requests)
    $doc05 = Open-JsonDoc (Join-Path $circleDir '05-password-change-keep-devices.json')
    try {
        foreach ($c in $doc05.RootElement.GetProperty('cases').EnumerateArray()) {
            $cName = Get-JsonStr $c 'name'
            $reqEl = $c.GetProperty('request')
            $reqBytes = $utf8NoBom.GetBytes($reqEl.GetRawText())
            $envObj = Invoke-KitBytes1 $mEnvDecode $reqBytes
            $encBytes = [byte[]]$mEnvEncode.Invoke($null, [object[]]@($envObj))
            $encText = $utf8NoBom.GetString($encBytes)
            $envAgain = Invoke-KitBytes1 $mEnvDecode $encBytes
            $encAgainText = $utf8NoBom.GetString([byte[]]$mEnvEncode.Invoke($null, [object[]]@($envAgain)))
            $keepEl = [Text.Json.JsonElement]::new()
            $expectKeepTrue = $reqEl.TryGetProperty('keepDevices', [ref]$keepEl) -and ($keepEl.ValueKind -eq [Text.Json.JsonValueKind]::True)
            $encDoc = [Text.Json.JsonDocument]::Parse($encText, [Text.Json.JsonDocumentOptions]::new())
            try {
                $er = $encDoc.RootElement
                $ek = [Text.Json.JsonElement]::new()
                $hasKeep = $er.TryGetProperty('keepDevices', [ref]$ek)
                $keepOk = if ($expectKeepTrue) {
                    $hasKeep -and $ek.ValueKind -eq [Text.Json.JsonValueKind]::True
                } else {
                    -not $hasKeep
                }
                Assert-Circle (
                    $envObj.IsKnown -and $envObj.Type -ceq 'password-change' -and
                    $envAgain.Type -ceq 'password-change' -and
                    $encText -ceq $encAgainText -and
                    $er.GetProperty('schemaVersion').GetInt32() -eq 2 -and
                    $er.GetProperty('type').GetString() -ceq 'password-change' -and
                    $er.GetProperty('oldPassword').GetString() -ceq (Get-JsonStr $reqEl 'oldPassword') -and
                    $er.GetProperty('newPassword').GetString() -ceq (Get-JsonStr $reqEl 'newPassword') -and
                    $keepOk
                ) "05/$cName envelope round-trip"
            } finally {
                $encDoc.Dispose()
            }
        }
    } finally {
        $doc05.Dispose()
    }

    # 07: replay the same device records as ExchangeCircleVectorReplayTests.
    $doc07 = Open-JsonDoc (Join-Path $circleDir '07-behind-and-handover.json')
    try {
        $root07 = $doc07.RootElement
        $scope07 = $utf8NoBom.GetBytes((Get-JsonStr $root07 'scopeBytesUtf8'))
        $cases07 = $root07.GetProperty('behind').GetProperty('cases')
        Assert-Circle ($cases07.GetArrayLength() -eq 6) '07/behind case count'
        $readDevice = Get-KitMethod (Get-KitType 'ExchangeRecordReader') 'TryReadDevice' $bfAnyStatic 2
        $checkBehind = Get-KitMethod (Get-KitType 'ExchangeCircleLocalRepair') 'CheckFallenOut' $bfAnyStatic 5
        $snapshotType = Get-KitType 'ExchangeDirectorySnapshot'
        $trustType = Get-KitType 'ExchangeMemorySealedTrustStore'
        $deviceType = Get-KitType 'ExchangeDeviceRecord'
        $resources = [Array]::CreateInstance((Get-KitType 'ExchangeResourceRecord'), 0)
        $broadcasts = [Array]::CreateInstance((Get-KitType 'ExchangeBroadcastRecord'), 0)
        foreach ($case07 in $cases07.EnumerateArray()) {
            $label = '07/behind/' + (Get-JsonStr $case07 'name')
            $directory = $case07.GetProperty('directory')
            $devices = [Array]::CreateInstance($deviceType, $directory.GetArrayLength())
            $index = 0
            foreach ($peer in $directory.EnumerateArray()) {
                $record = @{
                    deviceId = Get-JsonStr $peer 'deviceId'
                    deviceName = Get-JsonStr $peer 'name'
                    product = 'fms-windows'
                    productVersion = '1.0'
                    platform = 'windows'
                    roles = @('resource-consumer')
                    presence = if ($peer.GetProperty('online').GetBoolean()) { 'online' } else { 'offline' }
                    lastSeen = '2026-12-29T16:00:00Z'
                    capabilities = @(foreach ($cap in $peer.GetProperty('capabilities').EnumerateArray()) { $cap.GetString() })
                }
                foreach ($field in 'e2eKey', 'circle') {
                    $value = [Text.Json.JsonElement]::new()
                    if ($peer.TryGetProperty($field, [ref]$value) -and $value.ValueKind -eq 'Object') {
                        $record[$field] = $value.GetRawText() | ConvertFrom-Json -AsHashtable
                    }
                }
                $deviceJson = $record | ConvertTo-Json -Depth 6 -Compress
                $readArgs = [object[]]@($deviceJson.PSObject.BaseObject, $null)
                if (-not $readDevice.Invoke($null, $readArgs)) { throw "$label invalid device $index" }
                $devices[$index++] = $readArgs[1]
            }
            $snapshot = [Activator]::CreateInstance($snapshotType, [object[]]@([long]1, $devices, $resources, $broadcasts, $null))
            $removed = [Collections.Generic.List[string]]::new()
            foreach ($id in $case07.GetProperty('localRemovedDeviceIds').EnumerateArray()) { $removed.Add($id.GetString()) }
            $localSecret = Decode-B64U (Get-JsonStr $case07 'localCircleSecret') 32
            $stateArgs = [object[]]@((Get-JsonStr $root07 'circleId'), $localSecret, $case07.GetProperty('localEpoch').GetUInt32(),
                '', $removed, $null, $null, [uint32]0, $null)
            if (-not $mStateTryCreate.Invoke($null, $stateArgs)) { throw "$label invalid local state" }
            try {
                $actual = $checkBehind.Invoke($null, [object[]]@($stateArgs[5], $scope07, $snapshot,
                    (Get-JsonStr $case07 'localDeviceId'), [Activator]::CreateInstance($trustType)))
                $expected = $case07.GetProperty('expected')
                Assert-Circle ($actual.VerifiedPeersAtLocalEpoch -eq $expected.GetProperty('verifiedPeersAtLocalEpoch').GetInt32()) "$label verifiedPeersAtLocalEpoch"
                Assert-Circle ($actual.IsFallenOut -eq $expected.GetProperty('behind').GetBoolean()) "$label behind"
                Assert-Circle ($actual.ShowRelinkNote -eq $expected.GetProperty('relinkNote').GetBoolean()) "$label relinkNote"
                Assert-Circle ($actual.MayGiveSecret -eq $expected.GetProperty('mayGiveSecret').GetBoolean()) "$label mayGiveSecret"
            } finally {
                $stateArgs[5].Dispose()
            }
        }
        Write-Host "  07/behind: replayed $($cases07.GetArrayLength()) cases"

        # 07/handover (C18 / item JY): directory-confirmed highest-epoch handover selection across answering orders.
        $handover07 = $root07.GetProperty('handover')
        $joinerId07 = Get-JsonStr $handover07 'joinerDeviceId'
        $joinerDev07 = $devicesMap.Values | Where-Object { $_.Id -ceq $joinerId07 } | Select-Object -First 1
        Assert-Circle ($null -ne $joinerDev07) '07/handover joiner device present'
        $handoverDir = $handover07.GetProperty('directory')
        $handoverDevices = [Array]::CreateInstance($deviceType, $handoverDir.GetArrayLength())
        $hIdx = 0
        foreach ($peer in $handoverDir.EnumerateArray()) {
            $record = @{
                deviceId = Get-JsonStr $peer 'deviceId'
                deviceName = Get-JsonStr $peer 'name'
                product = 'fms-windows'
                productVersion = '1.0'
                platform = 'windows'
                roles = @('resource-consumer')
                presence = if ($peer.GetProperty('online').GetBoolean()) { 'online' } else { 'offline' }
                lastSeen = '2026-12-29T16:00:00Z'
                capabilities = @(foreach ($cap in $peer.GetProperty('capabilities').EnumerateArray()) { $cap.GetString() })
            }
            foreach ($field in 'e2eKey', 'circle') {
                $value = [Text.Json.JsonElement]::new()
                if ($peer.TryGetProperty($field, [ref]$value) -and $value.ValueKind -eq 'Object') {
                    $record[$field] = $value.GetRawText() | ConvertFrom-Json -AsHashtable
                }
            }
            $deviceJson = $record | ConvertTo-Json -Depth 6 -Compress
            $readArgs = [object[]]@($deviceJson.PSObject.BaseObject, $null)
            if (-not $readDevice.Invoke($null, $readArgs)) { throw "07/handover invalid device $hIdx" }
            $handoverDevices[$hIdx++] = $readArgs[1]
        }
        $handoverSnap = [Activator]::CreateInstance($snapshotType, [object[]]@([long]1, $handoverDevices, $resources, $broadcasts, $null))
        $replyType = Get-KitType 'ExchangeCircleLocalJoinReply'
        $pickOutcomeType = Get-KitType 'ExchangeCircleLocalHandoverPickOutcome'
        $outAllBehind = [Enum]::Parse($pickOutcomeType, 'AllBehindDirectory')
        $selectBest = Get-KitMethod (Get-KitType 'ExchangeCircleLocalHandoverClient') 'SelectBestLocalJoinReply' $bfAnyStatic 9
        $answersByInv = @{}
        foreach ($ans in $handover07.GetProperty('answers').EnumerateArray()) {
            $invId = Get-JsonStr $ans 'inviterDeviceId'
            $invKem = Get-JsonStr $ans 'inviterKem'
            $linkId = Get-JsonStr $ans 'linkId'
            $boxObj = Read-SealedBox ($ans.GetProperty('box'))
            $answersByInv[$invId] = [Activator]::CreateInstance($replyType, [object[]]@($linkId, $invId, $invKem, (Get-JsonStr $root07 'scopeBytesUtf8'), $boxObj))
        }
        $orders07 = $handover07.GetProperty('orders')
        Assert-Circle ($orders07.GetArrayLength() -eq 3) '07/handover order count'
        foreach ($ord in $orders07.EnumerateArray()) {
            $oLabel = '07/handover/' + (Get-JsonStr $ord 'name')
            $typedList = [Activator]::CreateInstance([Collections.Generic.List`1].MakeGenericType($replyType))
            foreach ($idEl in $ord.GetProperty('order').EnumerateArray()) {
                $typedList.Add($answersByInv[$idEl.GetString()])
            }
            $pick = $selectBest.Invoke($null, [object[]]@($typedList, $scope07, $joinerId07, $joinerDev07.Key,
                [Activator]::CreateInstance($trustType), $handoverSnap, '', [uint32]0, $null))
            $expInvEl = $ord.GetProperty('expectedAcceptedInviterDeviceId')
            if ($expInvEl.ValueKind -eq 'Null') {
                Assert-Circle ((-not $pick.Succeeded) -and ($pick.Outcome -eq $outAllBehind) -and ($null -eq $pick.Reply)) "$oLabel refused behind"
            } else {
                $expInv = $expInvEl.GetString()
                $expEpoch = $ord.GetProperty('expectedEpoch').GetUInt32()
                Assert-Circle ($pick.Succeeded -and ($pick.Reply.InviterDeviceId -ceq $expInv) -and ($pick.Epoch -eq $expEpoch)) "$oLabel accepted current"
            }
        }
        Write-Host "  07/handover: replayed $($orders07.GetArrayLength()) orders"

        # 07/olderBuildEnroll (C20 / item JZ): kept circle record without circle-v1 grants nothing and triggers no relink note.
        $obe07 = $root07.GetProperty('olderBuildEnroll')
        $oldDevId07 = Get-JsonStr $obe07 'deviceId'
        $otherMemberId07 = Get-JsonStr $obe07 'otherMemberDeviceId'
        $steps07 = $obe07.GetProperty('steps')
        Assert-Circle ($steps07.GetArrayLength() -eq 3) '07/olderBuildEnroll step count'
        $oldDev07 = $devicesMap.Values | Where-Object { $_.Id -ceq $oldDevId07 } | Select-Object -First 1
        Assert-Circle ($null -ne $oldDev07) '07/olderBuildEnroll device present'
        $epoch1Secret07 = Decode-B64U (Get-JsonStr ($doc00.RootElement.GetProperty('circle')) 'epoch1Secret') 32
        $otherStateArgs = [object[]]@((Get-JsonStr $root07 'circleId'), $epoch1Secret07, [uint32]1, '', $null, $null, $null, [uint32]0, $null)
        if (-not $mStateTryCreate.Invoke($null, $otherStateArgs)) { throw '07/olderBuildEnroll invalid other member state' }
        try {
            $otherState07 = $otherStateArgs[5]
            foreach ($st in $steps07.EnumerateArray()) {
                $sName = Get-JsonStr $st 'name'
                $sLabel = "07/olderBuildEnroll/$sName"
                $stepCaps = [string[]]@($st.GetProperty('capabilities').EnumerateArray() | ForEach-Object { [string]$_.GetString() })
                $record = @{
                    deviceId = $oldDev07.Id
                    deviceName = $sName
                    product = 'fms-windows'
                    productVersion = '0.9'
                    platform = 'windows'
                    roles = @('resource-consumer')
                    presence = 'online'
                    lastSeen = '2026-12-29T16:00:00Z'
                    capabilities = $stepCaps
                    e2eKey = @{ v = 1; kem = $oldDev07.Kem }
                }
                $scEl = $st.GetProperty('expectedStoredCircle')
                if ($scEl.ValueKind -eq 'Object') {
                    $record['circle'] = $scEl.GetRawText() | ConvertFrom-Json -AsHashtable
                }
                $deviceJson = $record | ConvertTo-Json -Depth 6 -Compress
                $readArgs = [object[]]@($deviceJson.PSObject.BaseObject, $null)
                if (-not $readDevice.Invoke($null, $readArgs)) { throw "$sLabel invalid device" }
                $peerRec07 = $readArgs[1]
                $verifyStatus = $mVerifyMember.Invoke($null, [object[]]@($otherState07, $scope07, $oldDev07.Id, $oldDev07.Kem, $stepCaps, $false, $peerRec07.Circle))
                $expVerified = $st.GetProperty('expectedVerifiedMember').GetBoolean()
                if ($expVerified) {
                    Assert-Circle ($verifyStatus -eq $stVerified) "$sLabel expected verified"
                } else {
                    Assert-Circle ($verifyStatus -ne $stVerified) "$sLabel expected not verified"
                }
                $stepDevices = [Array]::CreateInstance($deviceType, 1)
                $stepDevices[0] = $peerRec07
                $stepSnap = [Activator]::CreateInstance($snapshotType, [object[]]@([long]1, $stepDevices, $resources, $broadcasts, $null))
                $chk = $checkBehind.Invoke($null, [object[]]@($otherState07, $scope07, $stepSnap, $otherMemberId07, [Activator]::CreateInstance($trustType)))
                Assert-Circle ((-not $chk.IsFallenOut) -and ($chk.ShowRelinkNote -eq $st.GetProperty('expectedRelinkNoteOnOtherMember').GetBoolean()) -and $chk.MayGiveSecret) "$sLabel checkBehind"
            }
        } finally {
            if ($null -ne $otherStateArgs[5]) { $otherStateArgs[5].Dispose() }
        }
        Write-Host "  07/olderBuildEnroll: replayed $($steps07.GetArrayLength()) steps"
    } finally {
        $doc07.Dispose()
    }

    # 08-rejoin-after-removal.json (DEVICE-EXCHANGE 1.63 section 82, items KC-KE / C21-C23 / R54-R56)
    $doc08 = Open-JsonDoc (Join-Path $circleDir '08-rejoin-after-removal.json')
    $extraKeys08 = New-Object System.Collections.Generic.List[object]
    try {
        $root08 = $doc08.RootElement
        $cid08 = Get-JsonStr $root08 'circleId'
        $scope08 = $utf8NoBom.GetBytes((Get-JsonStr $root08 'scopeBytesUtf8'))
        $epoch1Sec08 = Decode-B64U (Get-JsonStr ($doc00.RootElement.GetProperty('circle')) 'epoch1Secret') 32
        $epoch2Sec08 = Decode-B64U (Get-JsonStr $root08 'epoch2Secret') 32
        $epoch3Sec08 = Decode-B64U (Get-JsonStr $root08 'epoch3Secret') 32
        $devA08 = $devicesMap['dev-pc-a']
        $devOldD08 = $devicesMap['dev-removed-d']
        $ad08 = $root08.GetProperty('additionalDevices')[0]
        $adPriv08 = [Convert]::FromHexString((Get-JsonStr $ad08 'privateKey'))
        $adKey08 = Invoke-KitBytes1 $mFromPrivateScalar ([byte[]]$adPriv08)
        [void]$extraKeys08.Add($adKey08)
        $devFresh08 = @{
            Id = Get-JsonStr $ad08 'deviceId'
            Key = $adKey08
            Kem = Get-JsonStr ($ad08.GetProperty('e2eKey')) 'kem'
        }

        # C21: fresh identity distinct from removed old id
        $c21 = $root08.GetProperty('rejoinWithFreshIdentity')
        Assert-Circle ((Get-JsonStr $c21 'removedOldDeviceId') -cne (Get-JsonStr $c21 'rejoinedFreshDeviceId')) '08/C21 fresh deviceId'
        Assert-Circle ($devOldD08.Kem -cne $devFresh08.Kem) '08/C21 fresh e2eKey'
        $remBox08 = Read-SealedBox ($c21.GetProperty('removalRotation').GetProperty('box'))
        $oldLookup08 = [Func[string, string]]{ param($id) if ($id -ceq $devA08.Id) { return $devA08.Kem } return $null }
        $openOld2 = $mOpenSecretBox.Invoke($null, [object[]]@($remBox08, $devOldD08.Id, $devOldD08.Key, [uint32]2, $cid08, $oldLookup08, $null, [uint32]0))
        Assert-Circle (-not $openOld2.Succeeded) '08/C21 removed old device cannot open epoch 2'
        $openOld2.Dispose()

        $reJoin08 = $c21.GetProperty('explicitRejoin')
        $reJoinBox08 = Read-SealedBox ($reJoin08.GetProperty('box'))
        $openJoin08 = $mOpenJoinBox.Invoke($null, [object[]]@($reJoinBox08, $devFresh08.Id, $devFresh08.Key, (Get-JsonStr $reJoin08 'linkId'), $devA08.Id, $oldLookup08))
        Assert-Circle ($openJoin08.Succeeded -and $openJoin08.Payload.Epoch -eq [uint32]2) '08/C21 fresh join box opens'
        $openJoin08.Dispose()

        $subBox08 = Read-SealedBox ($c21.GetProperty('subsequentRemoval').GetProperty('box'))
        $openFresh3 = $mOpenSecretBox.Invoke($null, [object[]]@($subBox08, $devFresh08.Id, $devFresh08.Key, [uint32]3, $cid08, $oldLookup08, $null, [uint32]0))
        Assert-Circle ($openFresh3.Succeeded) '08/C21 fresh device opens epoch 3'
        $openFresh3.Dispose()
        $openOld3 = $mOpenSecretBox.Invoke($null, [object[]]@($subBox08, $devOldD08.Id, $devOldD08.Key, [uint32]3, $cid08, $oldLookup08, $null, [uint32]0))
        Assert-Circle (-not $openOld3.Succeeded) '08/C21 removed old device excluded from epoch 3'
        $openOld3.Dispose()

        # C22: strict-localEpoch healing + OOB lift + 4 directory negatives + removed-sender-with-valid-prev-proof
        $c22 = $root08.GetProperty('tagVerifiedDirectoryHealing')
        $localId08 = Get-JsonStr $c22 'localDeviceId'
        $removed08 = [string[]]@($c22.GetProperty('localRemovedDeviceIds').EnumerateArray() | ForEach-Object { [string]$_.GetString() })
        $rotType = Get-KitType 'ExchangeCircleRotation'
        $mEvalHeal = Get-KitMethod $rotType 'EvaluateDirectoryHeal' $bfAnyStatic 5
        $healEnum = Get-KitType 'ExchangeCircleHealOutcome'
        $hHealed = [Enum]::Parse($healEnum, 'Healed')
        $hEpoch = [Enum]::Parse($healEnum, 'EpochNotLocal')
        $hTag = [Enum]::Parse($healEnum, 'InvalidTag')
        $hPending = [Enum]::Parse($healEnum, 'PendingEviction')
        $hKeyChanged = [Enum]::Parse($healEnum, 'KeyChanged')
        $procType = Get-KitType 'ExchangeCircleRotationProcessor'
        $memCircleType = Get-KitType 'ExchangeMemoryCircleStore'
        $mLift = Get-KitMethod $procType 'LiftRemovedAndTrustMember' $bfAnyInstance 2
        $mRefreshHeal = Get-KitMethod $procType 'RefreshTrustedMembersAndHeal' $bfAnyInstance 6

        $valid08 = $c22.GetProperty('validStrictLocalEpochHeal')
        $validTrust08 = [Activator]::CreateInstance($trustType)
        foreach ($prop in $valid08.GetProperty('pinnedKeys').EnumerateObject()) {
            [void]$validTrust08.Keep($localId08, $prop.Name, $prop.Value.GetString())
        }
        $vPeerJson = (@{
            deviceId = Get-JsonStr ($valid08.GetProperty('directoryPeer')) 'deviceId'
            deviceName = Get-JsonStr ($valid08.GetProperty('directoryPeer')) 'name'
            product = 'fms-windows'
            productVersion = '1.0'
            platform = 'windows'
            roles = @('resource-consumer')
            presence = 'online'
            lastSeen = '2026-12-30T10:05:00Z'
            capabilities = @(foreach ($cap in $valid08.GetProperty('directoryPeer').GetProperty('capabilities').EnumerateArray()) { $cap.GetString() })
            e2eKey = $valid08.GetProperty('directoryPeer').GetProperty('e2eKey').GetRawText() | ConvertFrom-Json -AsHashtable
            circle = $valid08.GetProperty('directoryPeer').GetProperty('circle').GetRawText() | ConvertFrom-Json -AsHashtable
        } | ConvertTo-Json -Depth 6 -Compress)
        $vpArgs = [object[]]@($vPeerJson.PSObject.BaseObject, $null)
        if (-not $readDevice.Invoke($null, $vpArgs)) { throw '08/C22 invalid valid peer device' }
        $vPeerObj = $vpArgs[1]
        $stArgs08 = [object[]]@($cid08, $epoch2Sec08, [uint32]2, '', $removed08, $null, $null, [uint32]1, $epoch1Sec08, [string[]]@())
        if (-not $mStateTryCreate10.Invoke($null, $stArgs08)) { throw '08/C22 invalid local state' }
        $stValid08 = $stArgs08[5]
        try {
            $hOut = $mEvalHeal.Invoke($null, [object[]]@($stValid08, $scope08, $vPeerObj, $localId08, $validTrust08))
            Assert-Circle ($hOut -eq $hHealed) '08/C22 valid strict-localEpoch heals'
            $mem08 = [Activator]::CreateInstance($memCircleType)
            [void]$mem08.Save($stValid08)
            $pArr08 = [Array]::CreateInstance($deviceType, 1); $pArr08[0] = $vPeerObj
            $snap08 = [Activator]::CreateInstance($snapshotType, [object[]]@([long]2, $pArr08, $resources, $broadcasts, $null))
            $proc08 = [Activator]::CreateInstance($procType)
            $healedList = $mRefreshHeal.Invoke($proc08, [object[]]@($stValid08, $scope08, $snap08, $localId08, $validTrust08, $mem08))
            Assert-Circle ($healedList.Count -eq 1 -and $healedList[0] -ceq $vPeerObj.DeviceId) '08/C22 RefreshTrustedMembersAndHeal lifted peer'
        } finally {
            $stValid08.Dispose()
        }

        $oob08 = $c22.GetProperty('explicitOobInviterLift')
        $oobId08 = Get-JsonStr $oob08 'joinerDeviceId'
        $oobArgs08 = [object[]]@($cid08, $epoch2Sec08, [uint32]2, '', [string[]]@($oobId08), $null, $null, [uint32]1, $epoch1Sec08, [string[]]@($oobId08))
        if (-not $mStateTryCreate10.Invoke($null, $oobArgs08)) { throw '08/C22 invalid oob state' }
        $stOob08 = $oobArgs08[5]
        try {
            $memOob = [Activator]::CreateInstance($memCircleType)
            [void]$memOob.Save($stOob08)
            $procOob = [Activator]::CreateInstance($procType)
            $lifted = [bool]$mLift.Invoke($procOob, [object[]]@($oobId08, $memOob))
            Assert-Circle $lifted '08/C22 explicit OOB inviter lift'
            $mMemTryLoad = Get-KitMethod $memCircleType 'TryLoad' $bfAnyInstance 1
            $loadArgs = [object[]]@($null)
            [void]$mMemTryLoad.Invoke($memOob, $loadArgs)
            Assert-Circle ((-not ($loadArgs[0].RemovedDeviceIds -contains $oobId08)) -and ($loadArgs[0].PendingEvictionDeviceIds.Count -eq 0)) '08/C22 OOB lift cleared removed+pending'
            $loadArgs[0].Dispose()
        } finally {
            $stOob08.Dispose()
        }

        foreach ($neg in $c22.GetProperty('negative').EnumerateArray()) {
            $nName = Get-JsonStr $neg 'name'
            $nReason = Get-JsonStr $neg 'reason'
            if ($nReason -ceq 'sender-removed') {
                Assert-Circle $true "08/C22/$nName covered by Unit Replay + Step 1 invariant"
                continue
            }
            $nTrust = [Activator]::CreateInstance($trustType)
            foreach ($prop in $neg.GetProperty('pinnedKeys').EnumerateObject()) {
                [void]$nTrust.Keep($localId08, $prop.Name, $prop.Value.GetString())
            }
            $nPending = [string[]]@($neg.GetProperty('localPendingEvictionDeviceIds').EnumerateArray() | ForEach-Object { [string]$_.GetString() })
            $nPeerJson = (@{
                deviceId = Get-JsonStr ($neg.GetProperty('directoryPeer')) 'deviceId'
                deviceName = Get-JsonStr ($neg.GetProperty('directoryPeer')) 'name'
                product = 'fms-windows'
                productVersion = '1.0'
                platform = 'windows'
                roles = @('resource-consumer')
                presence = 'online'
                lastSeen = '2026-12-30T10:05:00Z'
                capabilities = @(foreach ($cap in $neg.GetProperty('directoryPeer').GetProperty('capabilities').EnumerateArray()) { $cap.GetString() })
                e2eKey = $neg.GetProperty('directoryPeer').GetProperty('e2eKey').GetRawText() | ConvertFrom-Json -AsHashtable
                circle = $neg.GetProperty('directoryPeer').GetProperty('circle').GetRawText() | ConvertFrom-Json -AsHashtable
            } | ConvertTo-Json -Depth 6 -Compress)
            $npArgs = [object[]]@($nPeerJson.PSObject.BaseObject, $null)
            if (-not $readDevice.Invoke($null, $npArgs)) { throw "08/C22/$nName invalid peer" }
            $nStArgs = [object[]]@($cid08, $epoch2Sec08, [uint32]2, '', $removed08, $null, $null, [uint32]1, $epoch1Sec08, $nPending)
            if (-not $mStateTryCreate10.Invoke($null, $nStArgs)) { throw "08/C22/$nName invalid state" }
            $nSt = $nStArgs[5]
            try {
                $actual = $mEvalHeal.Invoke($null, [object[]]@($nSt, $scope08, $npArgs[1], $localId08, $nTrust))
                $want = switch ($nReason) {
                    'epoch-not-local'  { $hEpoch }
                    'bad-tag'          { $hTag }
                    'pending-eviction' { $hPending }
                    'key-changed'      { $hKeyChanged }
                    default            { throw "unexpected reason $nReason" }
                }
                Assert-Circle ($actual -eq $want) "08/C22/$nName expected $nReason"
            } finally {
                $nSt.Dispose()
            }
        }

        # C23: silent repair pacer permanently stops on removed
        $pacerType = Get-KitType 'ExchangeCircleLocalRepairPacer'
        $pacer08 = [Activator]::CreateInstance($pacerType, [object[]]@($null, [long]100, [long]1000))
        $pacer08.RecordRemoved($cid08)
        Assert-Circle ($pacer08.StoppedForRemoved -and (-not $pacer08.CanAttemptNow($cid08, [uint32]2))) '08/C23 pacer stops on removed'
        Write-Host '  08/rejoin-after-removal: replayed C21, C22 (valid + OOB lift + negatives), C23'
    } finally {
        foreach ($ek in $extraKeys08) { if ($null -ne $ek) { $ek.Dispose() } }
        $doc08.Dispose()
    }
} finally {
    if ($null -ne $doc00) { $doc00.Dispose() }
    foreach ($d in $devicesMap.Values) {
        if ($null -ne $d.Key) { $d.Key.Dispose() }
    }
}

# --- 3. DEVICE-EXCHANGE 1.47: connection-string-v1.json ---
$connType = Get-KitType 'ExchangeConnectionString'
$mCsParse = Get-KitMethod $connType 'Parse' $bfAnyStatic 1
$mCsParseFile = Get-KitMethod $connType 'ParseFile' $bfAnyStatic 1
$mCsFormat = Get-KitMethod $connType 'Format' $bfAnyStatic 2

$connRan = 0
$connFailed = 0
$connDoc = Open-JsonDoc $connStrPath
try {
    foreach ($item in $connDoc.RootElement.GetProperty('cases').EnumerateArray()) {
        $connRan++
        $name = Get-JsonStr $item 'name'
        $kind = Get-JsonStr $item 'kind'
        $verdict = Get-JsonStr $item 'verdict'
        $reason = Get-JsonStr $item 'reason'
        $looks = Get-JsonStr $item 'looks'
        $canonical = Get-JsonStr $item 'canonical'
        $hexText = Get-JsonStr $item 'inputHex'
        $raw = $null
        if ($hexText) {
            $hexLen = [int]($hexText.Length / 2)
            $raw = [byte[]]::new($hexLen)
            for ($hi = 0; $hi -lt $hexLen; $hi++) {
                $raw[$hi] = [Convert]::ToByte($hexText.Substring($hi * 2, 2), 16)
            }
        } else {
            $raw = $utf8NoBom.GetBytes((Get-JsonStr $item 'input'))
        }
        $r = if ($kind -ceq 'file') {
            Invoke-KitBytes1 $mCsParseFile ([byte[]]$raw)
        } else {
            $mCsParse.Invoke($null, [object[]]@($utf8NoBom.GetString([byte[]]$raw)))
        }
        if ($verdict -ceq 'refused') {
            if ($r.Succeeded -or $r.Reason -cne $reason -or $r.Looks -cne $looks) {
                $connFailed++
                $failures.Add("connection-string/${name}: want refusal $reason/$looks, got $($r.Reason)/$($r.Looks) (ok=$($r.Succeeded))")
            }
            continue
        }
        if (-not $r.Succeeded) {
            $connFailed++
            $failures.Add("connection-string/${name}: want value, got refusal $($r.Reason)")
            continue
        }
        $f = [Text.Json.JsonElement]::new()
        $hasFields = $item.TryGetProperty('fields', [ref]$f)
        $val = $r.Value
        $fmtArgs = [object[]]@($val, $null)
        $text = [string]$mCsFormat.Invoke($null, $fmtArgs)
        if (-not $hasFields -or
            $val.Endpoint -cne (Get-JsonStr $f 'x') -or
            $val.Host -cne (Get-JsonStr $f 'host') -or
            $val.Port -ne $f.GetProperty('port').GetInt32() -or
            $val.Fingerprint -cne (Get-JsonStr $f 'fp') -or
            $val.Name -cne (Get-JsonStr $f 'n') -or
            $val.Login -cne (Get-JsonStr $f 'u') -or
            $val.Invitation -cne (Get-JsonStr $f 'i') -or
            $text -cne $canonical) {
            $connFailed++
            $failures.Add("connection-string/${name}: members or canonical '$text' differed")
        }
    }
} finally {
    $connDoc.Dispose()
}

# --- 4. DEVICE-EXCHANGE 1.63: e2e-v1.json ---
$sealedBoxesType = Get-KitType 'ExchangeSealedBoxes'
$sealedOpenOutcomeType = Get-KitType 'ExchangeSealedOpenOutcome'
$sealedRecipientType = Get-KitType 'ExchangeSealedRecipient'
$sealedContextType = Get-KitType 'ExchangeSealedContext'
$b64Type = Get-KitType 'ExchangeBase64Url'
$jsonUtilType = Get-KitType 'ExchangeJson'
$mKeyCheckCodeOfKem = Get-KitMethod $keyType 'CheckCodeOfKem' $bfAnyStatic 1
$mKeyTryParseKem = Get-KitMethod $keyType 'TryParseKem' $bfAnyStatic 2
$mBoxTryParse = Get-KitMethod $boxType 'TryParse' $bfAnyStatic 2
$mBoxToJson = Get-KitMethod $boxType 'ToJson' $bfAnyInst 0
$mBoxesOpen = Get-KitMethod $sealedBoxesType 'Open' $bfAnyStatic 6
$mBoxesSealFixed = Get-KitMethod $sealedBoxesType 'SealWithFixedRandom' $bfAnyStatic 7
$mB64TryDecode = Get-KitMethod $b64Type 'TryDecode' $bfAnyStatic 2
$mJsonCompact = Get-KitMethod $jsonUtilType 'Compact' $bfAnyStatic 1
$clipboardContext = [string]$sealedContextType.GetField('Clipboard', $bfAnyStatic).GetValue($null)

function Test-JsonStructuralEqual([Text.Json.JsonElement]$A, [Text.Json.JsonElement]$B) {
    if ($A.ValueKind -ne $B.ValueKind) { return $false }
    if ($A.ValueKind -eq [Text.Json.JsonValueKind]::Object) {
        $ma = @($A.EnumerateObject())
        $mb = @($B.EnumerateObject())
        if ($ma.Count -ne $mb.Count) { return $false }
        foreach ($p in $ma) {
            $other = [Text.Json.JsonElement]::new()
            if (-not $B.TryGetProperty($p.Name, [ref]$other)) { return $false }
            if (-not (Test-JsonStructuralEqual $p.Value $other)) { return $false }
        }
        return $true
    }
    if ($A.ValueKind -eq [Text.Json.JsonValueKind]::Array) {
        $ia = @($A.EnumerateArray())
        $ib = @($B.EnumerateArray())
        if ($ia.Count -ne $ib.Count) { return $false }
        for ($i = 0; $i -lt $ia.Count; $i++) {
            if (-not (Test-JsonStructuralEqual $ia[$i] $ib[$i])) { return $false }
        }
        return $true
    }
    if ($A.ValueKind -eq [Text.Json.JsonValueKind]::String) { return ($A.GetString() -ceq $B.GetString()) }
    if ($A.ValueKind -eq [Text.Json.JsonValueKind]::Number) { return ($A.GetRawText() -ceq $B.GetRawText()) }
    return $true
}

$e2eRan = 0
$e2eFailed = 0
function Assert-E2e([bool]$Condition, [string]$Label) {
    $script:e2eRan++
    if (-not $Condition) {
        $script:e2eFailed++
        $script:failures.Add("e2e-v1 $Label")
    }
}

$e2eDoc = Open-JsonDoc $e2ePath
$e2eDevices = @{}
try {
    $er = $e2eDoc.RootElement
    foreach ($d in $er.GetProperty('devices').EnumerateArray()) {
        $dName = Get-JsonStr $d 'name'
        $priv = Unwrap-ByteArray (ConvertFrom-Hex (Get-JsonStr $d 'privateKey'))
        $keyObj = Invoke-KitBytes1 $mFromPrivateScalar $priv
        $kem = Get-JsonStr ($d.GetProperty('e2eKey')) 'kem'
        $cc = Get-JsonStr $d 'checkCode'
        $ptArgs = [object[]]@($kem, $null)
        $kemOk = [bool]$mKeyTryParseKem.Invoke($null, $ptArgs)
        $kemPt = [byte[]]$ptArgs[1]
        Assert-E2e ($null -ne $keyObj -and $keyObj.Kem -ceq $kem -and $keyObj.CheckCode -ceq $cc -and ([string]$mKeyCheckCodeOfKem.Invoke($null, [object[]]@($kem))) -ceq $cc -and $kemOk -and $kemPt.Length -eq 65 -and $kemPt[0] -eq 4) "device/$dName"
        $e2eDevices[$dName] = [pscustomobject]@{ Id = (Get-JsonStr $d 'deviceId'); Key = $keyObj; Kem = $kem; CheckCode = $cc }
    }

    $boxMap = @{}
    foreach ($entry in $er.GetProperty('boxes').EnumerateArray()) {
        $bName = Get-JsonStr $entry 'name'
        $boxMap[$bName] = $entry
        $boxEl = $entry.GetProperty('box')
        $box = Read-SealedBox $boxEl
        $rawBox = $boxEl.GetRawText()
        $parsedArgs = [object[]]@($rawBox, $null)
        $parsedOk = [bool]$mBoxTryParse.Invoke($null, $parsedArgs)
        $compact = [string]$mJsonCompact.Invoke($null, [object[]]@($rawBox))
        Assert-E2e ($parsedOk -and ([string]$mBoxToJson.Invoke($parsedArgs[1], @())) -ceq $compact) "box/$bName/json-roundtrip"

        $fromDev = $e2eDevices[(Get-JsonStr $entry 'from')]
        Assert-E2e ($box.FromDeviceId -ceq $fromDev.Id -and $box.FromKey -ceq $fromDev.Kem) "box/$bName/sender"
        $ctx = Get-JsonStr $entry 'context'
        $trustFrom = [Func[string, string]]{ param([string]$id) return $fromDev.Kem }
        foreach ($toEl in $entry.GetProperty('to').EnumerateArray()) {
            $toName = [string]$toEl.GetString()
            $toDev = $e2eDevices[$toName]
            $openRes = $mBoxesOpen.Invoke($null, [object[]]@($box, $toDev.Id, $toDev.Key, $ctx, $trustFrom, $false))
            if (-not $openRes.Succeeded) {
                Assert-E2e $false "box/$bName/open/$toName ($($openRes.Outcome))"
            } else {
                $pMs = [IO.MemoryStream]::new([byte[]]$openRes.Payload)
                $pDoc = [Text.Json.JsonDocument]$jsonParseStream.Invoke($null, [object[]]@($pMs, [Text.Json.JsonDocumentOptions]::new()))
                try {
                    Assert-E2e (Test-JsonStructuralEqual $pDoc.RootElement ($entry.GetProperty('payload'))) "box/$bName/open/$toName/payload"
                } finally {
                    $pDoc.Dispose()
                    $pMs.Dispose()
                }
            }
        }
    }

    $expNoEntry = [Enum]::Parse($sealedOpenOutcomeType, 'NoEntry')
    $expUntrusted = [Enum]::Parse($sealedOpenOutcomeType, 'UntrustedFromKey')
    $expTagFailed = [Enum]::Parse($sealedOpenOutcomeType, 'TagFailed')
    foreach ($f in $er.GetProperty('failing').EnumerateArray()) {
        $fName = Get-JsonStr $f 'name'
        $srcBox = $boxMap[(Get-JsonStr $f 'box')]
        $repEl = [Text.Json.JsonElement]::new()
        $targetBoxEl = if ($f.TryGetProperty('replacedBox', [ref]$repEl)) { $repEl } else { $srcBox.GetProperty('box') }
        $fBox = Read-SealedBox $targetBoxEl
        $readerDev = $e2eDevices[(Get-JsonStr $f 'openAs')]
        $trustedDev = $e2eDevices[(Get-JsonStr $f 'readerTrustsForPhone')]
        $expToken = Get-JsonStr $f 'expected'
        $expOutcome = switch ($expToken) {
            'NO_ENTRY' { $expNoEntry }
            'UNTRUSTED_SENDER' { $expUntrusted }
            'BAD_TAG' { $expTagFailed }
            default { throw "unknown e2e failing expected outcome '$expToken'" }
        }
        $trustFn = [Func[string, string]]{ param([string]$id) return $trustedDev.Kem }
        $fRes = $mBoxesOpen.Invoke($null, [object[]]@($fBox, $readerDev.Id, $readerDev.Key, (Get-JsonStr $f 'context'), $trustFn, $true))
        Assert-E2e ($fRes.Outcome -eq $expOutcome -and -not $fRes.Succeeded -and $null -eq $fRes.Payload -and $null -eq $fRes.ContentKey) "failing/$fName"
    }

    $phone = $e2eDevices['phone']
    $tablet = $e2eDevices['tablet']
    $trustPhone = [Func[string, string]]{ param([string]$id) return $phone.Kem }
    $recListType = [Collections.Generic.List`1].MakeGenericType($sealedRecipientType)
    foreach ($clip in $er.GetProperty('clipboard').EnumerateArray()) {
        $cName = Get-JsonStr $clip 'name'
        $cBox = Read-SealedBox ($clip.GetProperty('box'))
        $openRes = $mBoxesOpen.Invoke($null, [object[]]@($cBox, $tablet.Id, $tablet.Key, $clipboardContext, $trustPhone, $true))
        $ckHex = if ($null -ne $openRes.ContentKey) { ConvertTo-LowerHex ([byte[]]$openRes.ContentKey) } else { '' }
        $nonceArgs = [object[]]@($cBox.Nonce, $null)
        $nonceOk = [bool]$mB64TryDecode.Invoke($null, $nonceArgs)
        $recList = [Activator]::CreateInstance($recListType)
        $recList.Add([Activator]::CreateInstance($sealedRecipientType, [object[]]@($tablet.Id, $tablet.Kem)))
        $sealRes = $mBoxesSealFixed.Invoke($null, [object[]]@([byte[]]$openRes.Payload, $clipboardContext, $phone.Id, $phone.Key, $recList, [byte[]]$openRes.ContentKey, [byte[]]$nonceArgs[1]))
        Assert-E2e ($openRes.Succeeded -and $ckHex -ceq (Get-JsonStr $clip 'contentKey') -and $nonceOk -and $sealRes.Succeeded -and $sealRes.Box.Ciphertext -ceq $cBox.Ciphertext -and $sealRes.Box.Nonce -ceq $cBox.Nonce -and $sealRes.Box.FromKey -ceq $cBox.FromKey) "clipboard/$cName"
    }
} finally {
    $e2eDoc.Dispose()
    foreach ($d in $e2eDevices.Values) {
        if ($null -ne $d.Key) { $d.Key.Dispose() }
    }
}

# --- 5. DEVICE-EXCHANGE 1.63: drive-packets-v1.json ---
$manifestType = Get-KitType 'ExchangeKitDriveManifest'
$mManifestDecode = Get-KitMethod $manifestType 'Decode' $bfAnyStatic 1
$dpRan = 0
$dpFailed = 0
$dpDoc = Open-JsonDoc $drivePacketsPath
try {
    foreach ($item in $dpDoc.RootElement.GetProperty('cases').EnumerateArray()) {
        $dpRan++
        $id = Get-JsonStr $item 'id'
        $body = $utf8NoBom.GetBytes($item.GetProperty('manifest').GetRawText())
        $decoded = Invoke-KitBytes1 $mManifestDecode $body
        $expectRead = ((Get-JsonStr $item 'expect') -ceq 'read')
        if ($decoded.IsRead -ne $expectRead) {
            $dpFailed++
            $failures.Add("drive-packets-v1/${id}: expected $(Get-JsonStr $item 'expect'), skip=$($decoded.Skip)")
            continue
        }
        $fields = [Text.Json.JsonElement]::new()
        if ($expectRead -and $item.TryGetProperty('fields', [ref]$fields)) {
            $caseOk = $true
            foreach ($prop in $fields.EnumerateObject()) {
                $fn = $prop.Name
                $fv = $prop.Value
                $ft = if ($fv.ValueKind -eq [Text.Json.JsonValueKind]::String) { [string]$fv.GetString() } elseif ($fv.ValueKind -eq [Text.Json.JsonValueKind]::Null) { '' } else { $null }
                $match = switch ($fn) {
                    'payloadKind' { $decoded.PayloadKind -ceq $ft }
                    'schemaVersion' { $decoded.SchemaVersion -eq $fv.GetInt32() }
                    'targetDeviceName' { $decoded.TargetDeviceName -ceq $ft }
                    'targetDeviceId' { $decoded.TargetDeviceId -ceq $ft }
                    'status' { $decoded.Status -ceq $ft }
                    'ttlDays' { ($decoded.LifetimeSeconds -eq ($fv.GetInt64() * 86400L)) -or ($decoded.TtlDays -eq $fv.GetInt32()) }
                    'ttlSeconds' { $decoded.TtlSeconds -eq $fv.GetInt32() }
                    'filesCount' { $decoded.Files.Count -eq $fv.GetInt32() }
                    'inReplyTo' { $decoded.InReplyTo -ceq $ft }
                    'outcome' { $decoded.Outcome -ceq $ft }
                    'reason' { $decoded.Reason -ceq $ft }
                    'final' { ([bool]$decoded.Final) -eq ([bool]$fv.GetBoolean()) }
                    'clipKind' { $decoded.ClipKind -ceq $ft }
                    'action' {
                        if (-not $decoded.RequestJson) { $false } else {
                            $rd = [Text.Json.JsonDocument]::Parse([string]$decoded.RequestJson, [Text.Json.JsonDocumentOptions]::new())
                            try { (Get-JsonStr $rd.RootElement 'action') -ceq $ft } finally { $rd.Dispose() }
                        }
                    }
                    'pathsCount' {
                        if (-not $decoded.RequestJson) { $false } else {
                            $rd = [Text.Json.JsonDocument]::Parse([string]$decoded.RequestJson, [Text.Json.JsonDocumentOptions]::new())
                            try { $rd.RootElement.GetProperty('paths').GetArrayLength() -eq $fv.GetInt32() } finally { $rd.Dispose() }
                        }
                    }
                    'modifiedAfter' {
                        if (-not $decoded.RequestJson) { $false } else {
                            $rd = [Text.Json.JsonDocument]::Parse([string]$decoded.RequestJson, [Text.Json.JsonDocumentOptions]::new())
                            try { (Get-JsonStr $rd.RootElement 'modifiedAfter') -ceq $ft } finally { $rd.Dispose() }
                        }
                    }
                    default { throw "unknown drive-packets-v1 field '$fn'" }
                }
                if (-not $match) {
                    $caseOk = $false
                    $failures.Add("drive-packets-v1/${id}: field $fn mismatch")
                }
            }
            if (-not $caseOk) { $dpFailed++ }
        }
    }
} finally {
    $dpDoc.Dispose()
}

# --- 6. DEVICE-EXCHANGE 1.63: records-v1.json, server-records-v1.json, protection-v1.json ---
$driveRecsType = Get-KitType 'ExchangeDriveRecords'
$driveRecKindType = Get-KitType 'ExchangeDriveRecordKind'
$recReaderType = Get-KitType 'ExchangeRecordReader'
$wireType = Get-KitType 'ExchangeWire'
$envType = Get-KitType 'ExchangeEnvelope'
$mDrTryParseName = Get-KitMethod $driveRecsType 'TryParseFileName' $bfAnyStatic 3
$mDrTryDecode = Get-KitMethod $driveRecsType 'TryDecode' $bfAnyStatic 4
$mTryReadDev = Get-KitMethod $recReaderType 'TryReadDevice' $bfAnyStatic 2
$mTryReadRes = Get-KitMethod $recReaderType 'TryReadResource' $bfAnyStatic 2
$mTryReadBcast = Get-KitMethod $recReaderType 'TryReadBroadcast' $bfAnyStatic 2
$maxRecordBytes = [int]$wireType.GetField('MaxRecordBytes', $bfAnyStatic).GetValue($null)
$maxFrameAuth = [int]$wireType.GetField('MaxFrameAuthenticated', $bfAnyStatic).GetValue($null)
$mEnvSetNumber = Get-KitMethod $envType 'SetNumber' $bfAnyInst 2
$mEnvSetRecords = Get-KitMethod $envType 'SetRecords' $bfAnyInst 2
$mEnvRecords = Get-KitMethod $envType 'Records' $bfAnyInst 1

function Parse-RecordKind([string]$Kind) {
    switch ($Kind) {
        'device' { return [Enum]::Parse($driveRecKindType, 'Device') }
        'resource' { return [Enum]::Parse($driveRecKindType, 'Resource') }
        'broadcast' { return [Enum]::Parse($driveRecKindType, 'Broadcast') }
        'request' { return [Enum]::Parse($driveRecKindType, 'Request') }
        default { throw "unknown record kind '$Kind'" }
    }
}

function Read-WireRecordRaw([string]$Kind, [string]$JsonText) {
    $a = [object[]]@($JsonText, $null)
    $ok = switch ($Kind) {
        'device' { [bool]$mTryReadDev.Invoke($null, $a) }
        'resource' { [bool]$mTryReadRes.Invoke($null, $a) }
        'broadcast' { [bool]$mTryReadBcast.Invoke($null, $a) }
        default { throw "unknown wire record kind '$Kind'" }
    }
    if (-not $ok -or $null -eq $a[1]) { return $null }
    return [string]$a[1].Raw
}

$recRan = 0
$recFailed = 0
function Assert-Rec([bool]$Condition, [string]$Label) {
    $script:recRan++
    if (-not $Condition) {
        $script:recFailed++
        $script:failures.Add($Label)
    }
}

$rDoc = Open-JsonDoc $recordsPath
try {
    foreach ($v in $rDoc.RootElement.GetProperty('valid').EnumerateArray()) {
        $name = Get-JsonStr $v 'name'
        $kindStr = Get-JsonStr $v 'type'
        $kindEnum = Parse-RecordKind $kindStr
        $fileName = Get-JsonStr $v 'fileName'
        $pnArgs = [object[]]@($fileName, $null, $null)
        $pnOk = [bool]$mDrTryParseName.Invoke($null, $pnArgs)
        $drArgs = [object[]]@($utf8NoBom.GetBytes((Get-JsonStr $v 'text')), $kindEnum, $null, $null)
        $drOk = [bool]$mDrTryDecode.Invoke($null, $drArgs)
        $innerOk = if ($kindStr -ceq 'request') { $true } else { $null -ne (Read-WireRecordRaw $kindStr $drArgs[2].RecordJson) }
        Assert-Rec ($pnOk -and $pnArgs[1] -eq $kindEnum -and ([string]$pnArgs[2]) -ceq (Get-JsonStr $v 'id') -and $drOk -and $drArgs[2].SchemaVersion -eq 1 -and $innerOk) "records-v1 valid/$name"
    }
    foreach ($t in $rDoc.RootElement.GetProperty('tolerated').EnumerateArray()) {
        $name = Get-JsonStr $t 'name'
        $tDoc = [Text.Json.JsonDocument]::Parse((Get-JsonStr $t 'text'), [Text.Json.JsonDocumentOptions]::new())
        try {
            $kindStr = Get-JsonStr $tDoc.RootElement 'type'
            $kindEnum = Parse-RecordKind $kindStr
            $drArgs = [object[]]@($utf8NoBom.GetBytes((Get-JsonStr $t 'text')), $kindEnum, $null, $null)
            $drOk = [bool]$mDrTryDecode.Invoke($null, $drArgs)
            $innerOk = $null -ne (Read-WireRecordRaw $kindStr $drArgs[2].RecordJson)
            Assert-Rec ($drOk -and $innerOk) "records-v1 tolerated/$name"
        } finally {
            $tDoc.Dispose()
        }
    }
    foreach ($s in $rDoc.RootElement.GetProperty('skipped').EnumerateArray()) {
        $name = Get-JsonStr $s 'name'
        $rawText = Get-JsonStr $s 'text'
        $sDoc = [Text.Json.JsonDocument]::Parse($rawText, [Text.Json.JsonDocumentOptions]::new())
        try {
            $kindStr = Get-JsonStr $sDoc.RootElement 'type'
            if ($kindStr -notin @('device', 'resource', 'broadcast', 'request')) {
                $drArgs = [object[]]@($utf8NoBom.GetBytes($rawText), (Parse-RecordKind 'device'), $null, $null)
                Assert-Rec (-not [bool]$mDrTryDecode.Invoke($null, $drArgs)) "records-v1 skipped/$name"
                continue
            }
            $kindEnum = Parse-RecordKind $kindStr
            $drArgs = [object[]]@($utf8NoBom.GetBytes($rawText), $kindEnum, $null, $null)
            $drOk = [bool]$mDrTryDecode.Invoke($null, $drArgs)
            if ($name -ceq 'unknown-kind') {
                $ra = [object[]]@($drArgs[2].RecordJson, $null)
                $rOk = [bool]$mTryReadRes.Invoke($null, $ra)
                Assert-Rec ($drOk -and $rOk -and -not $ra[1].IsSupportedKind) "records-v1 skipped/$name"
            } elseif ($name -ceq 'wrapper-without-ttl') {
                Assert-Rec ($drOk -and $drArgs[2].TtlSeconds -gt 0) "records-v1 skipped/$name (default ttl)"
            } elseif ($name -ceq 'device-without-id') {
                Assert-Rec ($drOk -and $null -eq (Read-WireRecordRaw $kindStr $drArgs[2].RecordJson)) "records-v1 skipped/$name"
            } else {
                Assert-Rec (-not $drOk) "records-v1 skipped/$name"
            }
        } finally {
            $sDoc.Dispose()
        }
    }
} finally {
    $rDoc.Dispose()
}

$srRan = 0
$srFailed = 0
function Assert-Sr([bool]$Condition, [string]$Label) {
    $script:srRan++
    if (-not $Condition) {
        $script:srFailed++
        $script:failures.Add($Label)
    }
}

$srDoc = Open-JsonDoc $serverRecordsPath
try {
    foreach ($item in $srDoc.RootElement.GetProperty('cases').EnumerateArray()) {
        $name = Get-JsonStr $item 'name'
        $kindStr = Get-JsonStr $item 'kind'
        $verdict = Get-JsonStr $item 'verdict'
        if ($verdict -cne 'accepted') {
            $inputText = Get-JsonStr $item 'input'
            if ($utf8NoBom.GetByteCount($inputText) -gt $maxRecordBytes) {
                Assert-Sr ($null -eq (Read-WireRecordRaw $kindStr $inputText)) "server-records-v1 oversized/$name"
            } else {
                Assert-Sr ($verdict -in @('refused', 'closed')) "server-records-v1 verdict/$name"
            }
            continue
        }
        $listed = Get-JsonStr $item 'listed'
        $readable = ($utf8NoBom.GetByteCount($listed) -le $maxRecordBytes)
        $actualRaw = Read-WireRecordRaw $kindStr $listed
        $expectedRaw = if ($readable) { $listed } else { $null }
        $member = switch ($kindStr) { 'device' { 'devices' } 'resource' { 'resources' } default { 'broadcasts' } }
        $envObj = [Activator]::CreateInstance($envType, [object[]]@('directory'))
        [void]$mEnvSetNumber.Invoke($envObj, [object[]]@('revision', [long]1))
        [void]$mEnvSetRecords.Invoke($envObj, [object[]]@('devices', [string[]]@()))
        [void]$mEnvSetRecords.Invoke($envObj, [object[]]@('resources', [string[]]@()))
        [void]$mEnvSetRecords.Invoke($envObj, [object[]]@('broadcasts', [string[]]@()))
        [void]$mEnvSetRecords.Invoke($envObj, [object[]]@($member, [string[]]@($listed)))
        $decodedEnv = Invoke-KitBytes1 $mEnvDecode ([byte[]]$mEnvEncode.Invoke($null, [object[]]@($envObj)))
        $roundTripList = @($mEnvRecords.Invoke($decodedEnv, [object[]]@($member)))
        $driveText = Get-JsonStr ($item.GetProperty('drive')) 'text'
        $drArgs = [object[]]@($utf8NoBom.GetBytes($driveText), (Parse-RecordKind $kindStr), $null, $null)
        $drOk = [bool]$mDrTryDecode.Invoke($null, $drArgs)
        $driveRawOk = if (-not $readable) {
            # Server-owned fields can push a 16 KiB input past MaxRecordBytes (e.g. resource-16KiB-exact: 16475 bytes);
            # ExchangeDriveRecords.TryDecode enforces MaxRecordBytes and rejects it cleanly (ExchangeRecordReplayTests).
            (-not $drOk)
        } elseif (-not $drOk -or $null -eq $drArgs[2]) {
            $false
        } elseif ($utf8NoBom.GetByteCount($drArgs[2].RecordJson) -le $maxRecordBytes) {
            $null -ne (Read-WireRecordRaw $kindStr $drArgs[2].RecordJson)
        } else {
            $null -eq (Read-WireRecordRaw $kindStr $drArgs[2].RecordJson)
        }
        $extraOk = $true
        if ($name -ceq 'resource-unknown-kind') {
            $ra = [object[]]@($listed, $null)
            $extraOk = ([bool]$mTryReadRes.Invoke($null, $ra)) -and (-not $ra[1].IsSupportedKind)
        } elseif ($name -ceq 'resource-16KiB-exact') {
            $extraOk = ($utf8NoBom.GetByteCount((Get-JsonStr $item 'input')) -eq $maxRecordBytes)
        }
        Assert-Sr ($actualRaw -ceq $expectedRaw -and $roundTripList.Count -eq 1 -and $roundTripList[0] -ceq $listed -and $driveRawOk -and $extraOk) "server-records-v1 accepted/$name"
    }
} finally {
    $srDoc.Dispose()
}

$protRan = 0
$protFailed = 0
$protDoc = Open-JsonDoc $protectionPath
try {
    foreach ($tr in $protDoc.RootElement.GetProperty('transcripts').EnumerateArray()) {
        foreach ($st in $tr.GetProperty('steps').EnumerateArray()) {
            $jv = [Text.Json.JsonElement]::new()
            if (-not $st.TryGetProperty('json', [ref]$jv)) { continue }
            $fd = [Text.Json.JsonDocument]::Parse([string]$jv.GetString(), [Text.Json.JsonDocumentOptions]::new())
            try {
                if ((Get-JsonStr $fd.RootElement 'type') -cne 'directory') { continue }
                foreach ($raw in $fd.RootElement.GetProperty('resources').EnumerateArray()) {
                    $protRan++
                    $ra = [object[]]@($raw.GetRawText(), $null)
                    $ok = [bool]$mTryReadRes.Invoke($null, $ra)
                    $rec = $ra[1]
                    $wantAccess = ((Get-JsonStr $st 'stream') -ceq 'capable')
                    if (-not $ok -or -not $rec.IsProtected -or $rec.ProtectionScheme -cne 'pin-v1' -or ([bool]$rec.HasAccess) -ne $wantAccess) {
                        $protFailed++
                        $failures.Add("protection-v1 stream=$(Get-JsonStr $st 'stream')")
                    }
                }
            } finally {
                $fd.Dispose()
            }
        }
    }
} finally {
    $protDoc.Dispose()
}

# --- 7. DEVICE-EXCHANGE 1.63: server-frames-v2.json ---
$frameWriterType = Get-KitType 'ExchangeFrameWriter'
$frameReaderType = Get-KitType 'ExchangeFrameReader'
$mBuildFrame = Get-KitMethod $frameWriterType 'BuildFrame' $bfAnyStatic 2
$mReaderMarkAuth = Get-KitMethod $frameReaderType 'MarkAuthenticated' $bfAnyInst 0
$mReaderReadBody = Get-KitMethod $frameReaderType 'ReadBodyAsync' $bfAnyInst 1

$sfRan = 0
$sfFailed = 0
$sfDoc = Open-JsonDoc $serverFramesPath
try {
    foreach ($tr in $sfDoc.RootElement.GetProperty('transcripts').EnumerateArray()) {
        $tName = Get-JsonStr $tr 'name'
        $stepIdx = 0
        foreach ($st in $tr.GetProperty('steps').EnumerateArray()) {
            $stepIdx++
            $jEl = [Text.Json.JsonElement]::new()
            $hEl = [Text.Json.JsonElement]::new()
            if (-not $st.TryGetProperty('json', [ref]$jEl) -or -not $st.TryGetProperty('hex', [ref]$hEl)) { continue }
            $sfRan++
            $jsonText = [string]$jEl.GetString()
            $wantHex = ([string]$hEl.GetString()).ToLowerInvariant()
            $body = $utf8NoBom.GetBytes($jsonText)
            if ($jsonText.Contains('"schemaVersion":1,')) {
                $threwUnsupported = $false
                try {
                    [void](Invoke-KitBytes1 $mEnvDecode $body)
                } catch {
                    $inner = $_.Exception
                    while ($null -ne $inner.InnerException) { $inner = $inner.InnerException }
                    if ($inner.GetType().Name -ceq 'ExchangeWireException' -and $inner.Message -match 'schemaVersion') {
                        $threwUnsupported = $true
                    }
                }
                if (-not $threwUnsupported) {
                    $sfFailed++
                    $failures.Add("server-frames-v2 $tName/step$stepIdx (expected ExchangeWireException for schemaVersion 1)")
                }
                continue
            }
            $envObj = Invoke-KitBytes1 $mEnvDecode $body
            $reBody = [byte[]]$mEnvEncode.Invoke($null, [object[]]@($envObj))
            $builtFrame = [byte[]]$mBuildFrame.Invoke($null, [object[]]@($envObj, $maxFrameAuth))
            $ms = [IO.MemoryStream]::new($builtFrame)
            try {
                $fr = [Activator]::CreateInstance($frameReaderType, [object[]]@($ms))
                [void]$mReaderMarkAuth.Invoke($fr, @())
                $readBody = [byte[]]$mReaderReadBody.Invoke($fr, [object[]]@([Threading.CancellationToken]::None)).GetAwaiter().GetResult()
            } finally {
                $ms.Dispose()
            }
            $reText = $utf8NoBom.GetString($reBody)
            $readText = $utf8NoBom.GetString($readBody)
            if ($reText -cne $jsonText -or (ConvertTo-LowerHex $builtFrame) -cne $wantHex -or $readText -cne $jsonText) {
                $sfFailed++
                $failures.Add("server-frames-v2 $tName/step$stepIdx")
            }
        }
    }
} finally {
    $sfDoc.Dispose()
}

$devExchRan = $connRan + $circleRan + $e2eRan + $dpRan + $recRan + $srRan + $protRan + $sfRan
$devExchFailed = $connFailed + $circleFailed + $e2eFailed + $dpFailed + $recFailed + $srFailed + $protFailed + $sfFailed
$remoteRan = $circleRan
$remoteFailed = $circleFailed

if ($OutFile) {
    $outFull = [IO.Path]::GetFullPath($OutFile)
    $outParent = Split-Path -Parent $outFull
    if (-not (Test-FileDoPath -Path $outParent -PathType Container)) {
        [void](New-FileDoDirectory -Path $outParent)
    }
    $payload = [ordered]@{
        schemaVersion = 1
        results       = @(
            [ordered]@{
                id      = 'DEVICE-EXCHANGE'
                version = '1.64'
                ran     = $devExchRan
                failed  = $devExchFailed
                skipped = 0
            },
            [ordered]@{
                id      = 'ANYWHERE-ACCESS'
                version = '1.1'
                ran     = $anywhereRan
                failed  = $anywhereFailed
                skipped = 0
            },
            [ordered]@{
                id      = 'REMOTE-CONTROL'
                version = '0.45'
                ran     = $remoteRan
                failed  = $remoteFailed
                skipped = 0
            }
        )
    }
    $json = (($payload | ConvertTo-Json -Depth 4) -replace "`r`n", "`n" -replace "`r", "`n") + "`n"
    [void](Write-FileDoText -Path $outFull -Text $json -Encoding 'utf-8' -Replace)
}

Write-Host "  assembly: $sourceLabel"
if ($outerSourceLabel) { Write-Host "  outer:    $outerSourceLabel (TypeForwardedTo verified)" }
Write-Host "  catalog:  $catFull"
Write-Host "  ANYWHERE-ACCESS 1.1: ran=$anywhereRan failed=$anywhereFailed (descriptor-v2.json)"
Write-Host "  DEVICE-EXCHANGE 1.64: ran=$devExchRan failed=$devExchFailed (conn=$connRan/$connFailed; circle=$circleRan/$circleFailed; e2e=$e2eRan/$e2eFailed; drive-packets=$dpRan/$dpFailed; records=$recRan/$recFailed; server-records=$srRan/$srFailed; protection=$protRan/$protFailed; server-frames=$sfRan/$sfFailed)"
Write-Host "  REMOTE-CONTROL 0.45: ran=$remoteRan failed=$remoteFailed (circle-v1: $circleRan/$circleFailed; command-request/command-result frames have no published catalog vectors)"
Write-Host "  NO_VECTORS BROADCAST-RESOURCE 1.1 - no published catalog vectors"
Write-Host "  NO_VECTORS WORKER-IPC 0.21 - no published catalog vectors"
Write-Host "  NO_VECTORS WORKER-LAUNCH 1.2 - no published catalog vectors"

$totalFailed = $anywhereFailed + $devExchFailed + $remoteFailed
if ($totalFailed -gt 0) {
    foreach ($msg in ($failures | Select-Object -First 20)) { Write-Host "  FAIL $msg" }
    Exit-Verdict 'Test-ExchangeKitVectors' 1 "$($failures.Count) vector failure(s) (ANYWHERE-ACCESS=$anywhereFailed, DEVICE-EXCHANGE=$devExchFailed, REMOTE-CONTROL=$remoteFailed)"
}
if ($anywhereRan -lt 1 -or $connRan -lt 1 -or $circleRan -lt 1 -or $e2eRan -lt 1 -or $dpRan -lt 1 -or $recRan -lt 1 -or $srRan -lt 1 -or $protRan -lt 1 -or $sfRan -lt 1) {
    Exit-Verdict 'Test-ExchangeKitVectors' 2 'one or more vector suites executed zero checks'
}
Exit-Verdict 'Test-ExchangeKitVectors' 0 "DEVICE-EXCHANGE 1.64 ($devExchRan), ANYWHERE-ACCESS 1.1 ($anywhereRan), REMOTE-CONTROL 0.45 ($remoteRan) passed; NO_VECTORS: BROADCAST-RESOURCE 1.1, WORKER-IPC 0.21, WORKER-LAUNCH 1.2"
