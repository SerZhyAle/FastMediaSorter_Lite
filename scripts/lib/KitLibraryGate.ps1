<#
.SYNOPSIS
    Shared canon library gate, sza-library.json manifest writer, baseline resolver, and consumer binary-swap
    helper for Pack-*Kit.ps1 (FMSWIN-1388).

.DESCRIPTION
    Dot-sourced alongside scripts/lib/FileDoCli.ps1 (and optionally scripts/lib/KitPackImmutability.ps1) by
    scripts/Pack-FileEngineKit.ps1, scripts/Pack-UiKit.ps1, scripts/Pack-ExchangeKit.ps1, and
    scripts/Pack-ScheduledKit.ps1 to implement the canon shared-library operating model
    (rules/SHARED_LIBRARIES.md, LIBRARY-PACKAGE 0.1). Compatible with both PowerShell 7 and Windows
    PowerShell 5.1.

    Functions:
      - Test-KitDateTimeVersion               Strict YY.MMDD.HHmm calendar-valid version check.
      - Get-KitVersionKey / Test-KitSameVersion / Compare-KitVersion
                                              Numeric segment comparison matching NuGet and pack-gate.ps1.
      - Get-KitSourceCommit                   Validates explicit commit SHA or reads 40-char git HEAD.
      - Write-KitLibraryManifest              Writes dist/nuget/<kit-slug>/sza-library.json (LF, UTF-8 no BOM).
      - Test-KitLocalPackageManifestAndNuspec Offline validation of root sza-library.json + *.nuspec parity.
      - Invoke-KitLibraryPackGate             Invokes tools/harness/libraries/pack-gate.ps1 in strict mode, or
                                              validates locally with an explicit notice in CI-safe fallback mode
                                              (-AllowMissingExternalGate when SZA_HARNESS_ROOT and -RequireGate
                                              are absent).
      - Resolve-KitBaselinePackage            Resolves the highest prior <id>.<ver>.nupkg in dist/nuget/ for
                                              .NET SDK EnablePackageValidation (clean-checkout safe unless
                                              -RequireBaseline is specified).
      - New-KitBaselineOverrideTargets        Emits a temporary MSBuild targets snippet overriding a single
                                              PackageReference version without editing repo files.
      - New-KitBaselineNuGetConfig            Emits an isolated nuget.config pointing PackageId to the baseline
                                              feed while preserving non-Sza sources from an optional repo config.
      - Resolve-KitNewBinaries                Returns validated DLL paths from -NewBinaryPaths or extracts
                                              lib/<tfm>/*.dll from a newly built .nupkg.
      - Swap-KitConsumerBinaries              Replaces matching kit DLL(s) in a consumer output directory and
                                              verifies swapped SHA-256 hashes.
      - Invoke-KitConsumerBinarySwap          Compiles a sample consumer against a previous baseline .nupkg in an
                                              isolated package cache, swaps in newly built kit DLL(s), executes
                                              the consumer with a timeout, and verifies exit 0.
#>

if ($null -eq (Get-Command -Name 'Test-FileDoPath' -CommandType Function -ErrorAction SilentlyContinue)) {
    $fileDoLib = Join-Path $PSScriptRoot 'FileDoCli.ps1'
    if ([IO.File]::Exists($fileDoLib)) {
        . $fileDoLib
    }
}

function Test-KitDateTimeVersion([string]$Version) {
    if ([string]::IsNullOrEmpty($Version)) { return $false }
    if ($Version -cnotmatch '^(\d{2})\.(\d{2})(\d{2})\.(\d{2})(\d{2})$') { return $false }
    $stamp = "20$($Matches[1])$($Matches[2])$($Matches[3])$($Matches[4])$($Matches[5])"
    $parsed = [datetime]::MinValue
    return [datetime]::TryParseExact(
        $stamp,
        'yyyyMMddHHmm',
        [Globalization.CultureInfo]::InvariantCulture,
        [Globalization.DateTimeStyles]::None,
        [ref]$parsed
    )
}

function Get-KitVersionKey([string]$Version) {
    if ([string]::IsNullOrEmpty($Version)) { return '' }
    if ($Version -cnotmatch '^[0-9]+(?:\.[0-9]+)*$') { return $Version }
    $parts = @($Version.Split('.') | ForEach-Object {
        $n = $_.TrimStart('0')
        if ($n) { $n } else { '0' }
    })
    return ($parts -join '.')
}

function Test-KitSameVersion([string]$Left, [string]$Right) {
    return (Get-KitVersionKey $Left) -ceq (Get-KitVersionKey $Right)
}

function Compare-KitVersion([string]$Left, [string]$Right) {
    $lKey = Get-KitVersionKey $Left
    $rKey = Get-KitVersionKey $Right
    if ($lKey -cnotmatch '^[0-9]+(?:\.[0-9]+)*$' -or $rKey -cnotmatch '^[0-9]+(?:\.[0-9]+)*$') {
        return [string]::Compare($Left, $Right, [StringComparison]::Ordinal)
    }
    $lParts = $lKey.Split('.')
    $rParts = $rKey.Split('.')
    $maxLen = [Math]::Max($lParts.Length, $rParts.Length)
    for ($i = 0; $i -lt $maxLen; $i++) {
        $lv = if ($i -lt $lParts.Length) { [long]$lParts[$i] } else { 0L }
        $rv = if ($i -lt $rParts.Length) { [long]$rParts[$i] } else { 0L }
        if ($lv -lt $rv) { return -1 }
        if ($lv -gt $rv) { return 1 }
    }
    return 0
}

function Test-KitSafePathToken([string]$Token) {
    if ([string]::IsNullOrWhiteSpace($Token)) { return $false }
    if ($Token -cnotmatch '^[A-Za-z0-9._-]+$') { return $false }
    if ($Token.Contains('..')) { return $false }
    return $true
}

function Test-KitJsonInt($Value) {
    return ($Value -is [int]) -or ($Value -is [long])
}

function Test-KitJsonArray($Value) {
    if ($null -eq $Value) { return $false }
    if ($Value -is [string] -or $Value -is [Collections.IDictionary]) { return $false }
    $base = $Value.PSObject.BaseObject
    if ($base -is [System.Array]) { return $true }
    return ($base -is [Collections.IEnumerable]) -and ($base -isnot [Management.Automation.PSCustomObject])
}

function Test-KitObjectHasProperty($Obj, [string]$Name) {
    return ($null -ne $Obj) -and ($Obj -is [pscustomobject]) -and ($Obj.PSObject.Properties.Name -contains $Name)
}

function Get-KitNormalizedRelativePath([string]$Path) {
    return ([string]$Path).Replace('\', '/')
}

function Get-KitSourceCommit {
    param(
        [string]$Root = '',
        [string]$SourceCommit = ''
    )
    if ($SourceCommit) {
        $trimmed = $SourceCommit.Trim()
        if ($trimmed -notmatch '^[0-9a-fA-F]{40}$') {
            return [pscustomobject]@{
                Ok     = $false
                Commit = ''
                Error  = "sourceCommit '$trimmed' must be a 40-character hexadecimal SHA"
            }
        }
        return [pscustomobject]@{
            Ok     = $true
            Commit = $trimmed.ToLowerInvariant()
            Error  = ''
        }
    }

    if (-not $Root) {
        return [pscustomobject]@{
            Ok     = $false
            Commit = ''
            Error  = 'neither -SourceCommit nor -Root was provided to resolve sourceCommit'
        }
    }
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
        return [pscustomobject]@{
            Ok     = $false
            Commit = ''
            Error  = 'git is not on PATH and no -SourceCommit was provided'
        }
    }
    $prevEap = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $sha = "$(& git -C $Root rev-parse HEAD 2>$null)".Trim()
        $exitCode = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prevEap
    }
    if ($exitCode -ne 0 -or $sha -notmatch '^[0-9a-fA-F]{40}$') {
        return [pscustomobject]@{
            Ok     = $false
            Commit = ''
            Error  = "git rev-parse HEAD failed or returned a non-40-char SHA for '$Root'"
        }
    }
    return [pscustomobject]@{
        Ok     = $true
        Commit = $sha.ToLowerInvariant()
        Error  = ''
    }
}

function ConvertTo-KitNormalizedContracts {
    param(
        [object[]]$Contracts = @()
    )
    $list = [Collections.Generic.List[object]]::new()
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $idx = 0
    foreach ($entry in @($Contracts)) {
        if ($null -eq $entry) {
            throw "contracts[$idx] must be an object/hashtable with id and version"
        }
        $cid = ''
        $cver = ''
        if ($entry -is [Collections.IDictionary]) {
            if ($entry.Contains('id') -and $null -ne $entry['id']) { $cid = [string]$entry['id'] }
            if ($entry.Contains('version') -and $null -ne $entry['version']) { $cver = [string]$entry['version'] }
        } elseif ($entry -is [pscustomobject]) {
            if (Test-KitObjectHasProperty $entry 'id') { $cid = [string]$entry.id }
            if (Test-KitObjectHasProperty $entry 'version') { $cver = [string]$entry.version }
        } else {
            throw "contracts[$idx] must be an object/hashtable with id and version"
        }
        if ($cid -cnotmatch '^[A-Z][A-Z0-9-]*$') {
            throw "contracts[$idx].id '$cid' must match ^[A-Z][A-Z0-9-]*$"
        }
        if (-not $seen.Add($cid)) {
            throw "duplicate contract id '$cid' in contracts"
        }
        if ($cver -cnotmatch '^\d+\.\d+$') {
            throw "contracts[$idx].version '$cver' must match MAJOR.MINOR"
        }
        $list.Add([ordered]@{ id = $cid; version = $cver })
        $idx++
    }
    return , $list.ToArray()
}

function Write-KitLibraryManifest {
    param(
        [Parameter(Mandatory)][string]$FeedDir,
        [Parameter(Mandatory)][string]$KitSlug,
        [Parameter(Mandatory)][string]$LibraryId,
        [Parameter(Mandatory)][string]$Version,
        [string]$SourceCommit = '',
        [string]$Root = '',
        [object[]]$Contracts = @(),
        [string]$ScriptLabel = 'Pack-Kit'
    )
    if (-not (Test-KitSafePathToken $KitSlug)) {
        return [pscustomobject]@{
            Ok           = $false
            Path         = ''
            Manifest     = $null
            SourceCommit = ''
            Error        = "unsafe kit slug '$KitSlug'"
        }
    }
    if ([string]::IsNullOrWhiteSpace($LibraryId) -or $LibraryId -cnotmatch '^\S+$') {
        return [pscustomobject]@{
            Ok           = $false
            Path         = ''
            Manifest     = $null
            SourceCommit = ''
            Error        = "libraryId '$LibraryId' must be a non-empty string with no whitespace"
        }
    }
    if (-not (Test-KitDateTimeVersion $Version)) {
        return [pscustomobject]@{
            Ok           = $false
            Path         = ''
            Manifest     = $null
            SourceCommit = ''
            Error        = "version '$Version' must be a valid YY.MMDD.HHmm date-time string"
        }
    }

    $commitRes = Get-KitSourceCommit -Root $Root -SourceCommit $SourceCommit
    if (-not $commitRes.Ok) {
        return [pscustomobject]@{
            Ok           = $false
            Path         = ''
            Manifest     = $null
            SourceCommit = ''
            Error        = $commitRes.Error
        }
    }

    try {
        $normContracts = ConvertTo-KitNormalizedContracts -Contracts $Contracts
    } catch {
        return [pscustomobject]@{
            Ok           = $false
            Path         = ''
            Manifest     = $null
            SourceCommit = $commitRes.Commit
            Error        = $_.Exception.Message
        }
    }

    $feedFull = [IO.Path]::GetFullPath($FeedDir).TrimEnd('\', '/')
    $manifestDir = [IO.Path]::GetFullPath((Join-Path $feedFull $KitSlug))
    $prefix = $feedFull + [IO.Path]::DirectorySeparatorChar
    if (-not $manifestDir.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        return [pscustomobject]@{
            Ok           = $false
            Path         = ''
            Manifest     = $null
            SourceCommit = $commitRes.Commit
            Error        = "manifest folder escapes feed directory: $manifestDir"
        }
    }

    if (-not (Test-FileDoPath -Path $manifestDir -PathType Container)) {
        [void](New-FileDoDirectory -Path $manifestDir)
    }

    $manifest = [ordered]@{
        schemaVersion = 1
        libraryId     = $LibraryId
        version       = $Version
        sourceCommit  = $commitRes.Commit
        contracts     = @($normContracts)
    }
    $jsonText = (($manifest | ConvertTo-Json -Depth 4) -replace "`r`n", "`n" -replace "`r", "`n") + "`n"
    $manifestPath = Join-Path $manifestDir 'sza-library.json'
    [void](Write-FileDoText -Path $manifestPath -Text $jsonText -Encoding 'utf-8' -Replace)

    return [pscustomobject]@{
        Ok           = $true
        Path         = $manifestPath
        Manifest     = $manifest
        SourceCommit = $commitRes.Commit
        Error        = ''
    }
}

function Test-KitLocalPackageManifestAndNuspec {
    param(
        [Parameter(Mandatory)][string]$PackagePath,
        [string]$ExpectedLibraryId = '',
        [string]$ExpectedVersion = '',
        [string]$ExpectedSourceCommit = '',
        [string]$ScratchRoot = ''
    )
    $problems = [Collections.Generic.List[string]]::new()
    if (-not (Test-FileDoPath -Path $PackagePath -PathType Leaf)) {
        $problems.Add("PACKAGE: file not found '$PackagePath'")
        return [pscustomobject]@{
            Ok            = $false
            Problems      = @($problems)
            LibraryId     = ''
            Version       = ''
            SourceCommit  = ''
            ContractCount = 0
        }
    }

    $pkgFull = [IO.Path]::GetFullPath($PackagePath)
    if (-not $ScratchRoot) {
        $ScratchRoot = Split-Path -Parent $pkgFull
    }
    $inspectDir = Join-Path $ScratchRoot ("kit-libgate-inspect-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
    $libId = ''
    $ver = ''
    $commit = ''
    $contractCount = 0

    try {
        try {
            $entries = @(Get-FileDoArchiveEntries -Path $pkgFull)
        } catch {
            $problems.Add("PACKAGE: cannot read archive '$pkgFull': $($_.Exception.Message)")
            return [pscustomobject]@{
                Ok            = $false
                Problems      = @($problems)
                LibraryId     = ''
                Version       = ''
                SourceCommit  = ''
                ContractCount = 0
            }
        }

        $fileEntries = @($entries | Where-Object { -not $_.isDir } | ForEach-Object {
            [pscustomobject]@{
                rawPath = [string]$_.path
                path    = Get-KitNormalizedRelativePath ([string]$_.path)
            }
        })

        # 1. Root sza-library.json
        $manifestHits = @($fileEntries | Where-Object { $_.path -ieq 'sza-library.json' })
        if ($manifestHits.Count -eq 0) {
            $problems.Add("MANIFEST: missing required manifest 'sza-library.json'")
        } elseif ($manifestHits.Count -gt 1) {
            $problems.Add("MANIFEST: duplicate manifest entries for 'sza-library.json' ($($manifestHits.Count) found)")
        } elseif ($manifestHits[0].path -cne 'sza-library.json') {
            $problems.Add("MANIFEST: manifest entry '$($manifestHits[0].path)' must be cased 'sza-library.json'")
        } else {
            $mfOut = Join-Path $inspectDir 'sza-library.json'
            Expand-FileDoArchiveEntry -ArchivePath $pkgFull -EntryPath $manifestHits[0].rawPath -Destination $mfOut -Replace
            $rawMf = Read-FileDoText -Path $mfOut
            $obj = $null
            try {
                $obj = $rawMf | ConvertFrom-Json
            } catch {
                $problems.Add("MANIFEST: invalid JSON in 'sza-library.json': $($_.Exception.Message)")
            }
            if ($null -ne $obj) {
                if ($obj -isnot [pscustomobject]) {
                    $problems.Add('MANIFEST: top-level JSON value must be an object')
                } else {
                    foreach ($req in 'schemaVersion', 'libraryId', 'version', 'sourceCommit', 'contracts') {
                        if (-not (Test-KitObjectHasProperty $obj $req)) {
                            $problems.Add("MANIFEST: missing required member '$req'")
                        }
                    }
                    if (Test-KitObjectHasProperty $obj 'schemaVersion') {
                        $sv = $obj.schemaVersion
                        if (-not ((Test-KitJsonInt $sv) -and ([long]$sv -eq 1L))) {
                            $problems.Add("MANIFEST: 'schemaVersion' must be integer 1 (got '$sv')")
                        }
                    }
                    if (Test-KitObjectHasProperty $obj 'libraryId') {
                        if ($obj.libraryId -is [string] -and $obj.libraryId -cmatch '^\S+$') {
                            $libId = [string]$obj.libraryId
                        } else {
                            $problems.Add("MANIFEST: 'libraryId' must be a non-empty string with no whitespace")
                        }
                    }
                    if (Test-KitObjectHasProperty $obj 'version') {
                        if ($obj.version -is [string] -and (Test-KitDateTimeVersion ([string]$obj.version))) {
                            $ver = [string]$obj.version
                        } else {
                            $problems.Add("MANIFEST: 'version' must be a valid YY.MMDD.HHmm date-time string (got '$($obj.version)')")
                        }
                    }
                    if (Test-KitObjectHasProperty $obj 'sourceCommit') {
                        if ($obj.sourceCommit -is [string] -and ([string]$obj.sourceCommit) -cmatch '^[0-9a-fA-F]{40}(?:[0-9a-fA-F]{24})?$') {
                            $commit = ([string]$obj.sourceCommit).ToLowerInvariant()
                        } else {
                            $problems.Add("MANIFEST: 'sourceCommit' must be a full 40- or 64-character hex commit SHA")
                        }
                    }
                    if (Test-KitObjectHasProperty $obj 'contracts') {
                        if (-not (Test-KitJsonArray $obj.contracts)) {
                            $problems.Add("MANIFEST: 'contracts' must be a JSON array")
                        } else {
                            $seenIds = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
                            $idx = 0
                            foreach ($entry in $obj.contracts) {
                                if ($entry -isnot [pscustomobject]) {
                                    $problems.Add("MANIFEST: contracts[$idx] must be an object")
                                    $idx++
                                    continue
                                }
                                $cid = if ((Test-KitObjectHasProperty $entry 'id') -and $entry.id -is [string]) { [string]$entry.id } else { '' }
                                $cver = if ((Test-KitObjectHasProperty $entry 'version') -and $entry.version -is [string]) { [string]$entry.version } else { '' }
                                if ($cid -cnotmatch '^[A-Z][A-Z0-9-]*$') {
                                    $problems.Add("MANIFEST: contracts[$idx].id '$cid' must match ^[A-Z][A-Z0-9-]*$")
                                } elseif (-not $seenIds.Add($cid)) {
                                    $problems.Add("MANIFEST: duplicate contract id '$cid' in contracts")
                                }
                                if ($cver -cnotmatch '^\d+\.\d+$') {
                                    $problems.Add("MANIFEST: contracts[$idx].version '$cver' must match MAJOR.MINOR")
                                }
                                if ($cid -and $cver) { $contractCount++ }
                                $idx++
                            }
                        }
                    }

                    if ($ExpectedLibraryId -and $libId -and ($libId -ine $ExpectedLibraryId)) {
                        $problems.Add("MANIFEST: libraryId '$libId' does not match expected '$ExpectedLibraryId'")
                    }
                    if ($ExpectedVersion -and $ver -and (-not (Test-KitSameVersion $ver $ExpectedVersion))) {
                        $problems.Add("MANIFEST: version '$ver' does not match expected '$ExpectedVersion'")
                    }
                    if ($ExpectedSourceCommit -and $commit -and ($commit -ine $ExpectedSourceCommit)) {
                        $problems.Add("MANIFEST: sourceCommit '$commit' does not match expected '$ExpectedSourceCommit'")
                    }
                }
            }
        }

        # 2. Root *.nuspec parity
        $nuspecs = @($fileEntries | Where-Object { $_.path -match '^[^/]+\.nuspec$' })
        if ($nuspecs.Count -eq 0) {
            $problems.Add('NUSPEC: missing root .nuspec entry inside the package')
        } elseif ($nuspecs.Count -gt 1) {
            $problems.Add("NUSPEC: multiple root .nuspec entries found ($($nuspecs.Count))")
        } else {
            $nsOut = Join-Path $inspectDir 'package.nuspec'
            Expand-FileDoArchiveEntry -ArchivePath $pkgFull -EntryPath $nuspecs[0].rawPath -Destination $nsOut -Replace
            $xmlText = Read-FileDoText -Path $nsOut
            $doc = $null
            try {
                $doc = [xml]$xmlText
            } catch {
                $problems.Add("NUSPEC: invalid XML in '$($nuspecs[0].path)': $($_.Exception.Message)")
            }
            if ($null -ne $doc) {
                $idNode = $doc.SelectSingleNode("/*[local-name()='package']/*[local-name()='metadata']/*[local-name()='id']")
                $verNode = $doc.SelectSingleNode("/*[local-name()='package']/*[local-name()='metadata']/*[local-name()='version']")
                $nsId = if ($idNode) { $idNode.InnerText.Trim() } else { '' }
                $nsVer = if ($verNode) { $verNode.InnerText.Trim() } else { '' }
                if ($libId -and $nsId -ine $libId) {
                    $problems.Add("NUSPEC: id '$nsId' does not match manifest libraryId '$libId'")
                }
                if ($ExpectedLibraryId -and $nsId -ine $ExpectedLibraryId) {
                    $problems.Add("NUSPEC: id '$nsId' does not match expected '$ExpectedLibraryId'")
                }
                if ($ver -and -not (Test-KitSameVersion $nsVer $ver)) {
                    $problems.Add("NUSPEC: version '$nsVer' does not match manifest version '$ver'")
                }
                if ($ExpectedVersion -and -not (Test-KitSameVersion $nsVer $ExpectedVersion)) {
                    $problems.Add("NUSPEC: version '$nsVer' does not match expected '$ExpectedVersion'")
                }
            }
        }
    } finally {
        if (Test-FileDoPath -Path $inspectDir) {
            Remove-FileDoItem -Path $inspectDir -Permanent -IgnoreErrors
        }
    }

    return [pscustomobject]@{
        Ok            = ($problems.Count -eq 0)
        Problems      = @($problems)
        LibraryId     = $libId
        Version       = $ver
        SourceCommit  = $commit
        ContractCount = $contractCount
    }
}

function Invoke-KitLibraryPackGate {
    param(
        [Parameter(Mandatory)][string]$PackagePath,
        [Parameter(Mandatory)][string]$PublishedDir,
        [Parameter(Mandatory)][string]$ExpectedLibraryId,
        [Parameter(Mandatory)][string]$ExpectedVersion,
        [string]$ExpectedSourceCommit = '',
        [string]$VectorResults = '',
        [string]$HarnessRoot = '',
        [string]$CatalogRoot = '',
        [string]$ScratchRoot = '',
        [switch]$RequireGate,
        [switch]$AllowMissingExternalGate,
        [string]$ScriptLabel = 'Pack-Kit'
    )
    if (-not (Test-FileDoPath -Path $PackagePath -PathType Leaf)) {
        return [pscustomobject]@{
            Ok       = $false
            ExitCode = 2
            Mode     = 'strict'
            Problems = @("package file not found: $PackagePath")
            Notice   = ''
            Error    = "package file not found: $PackagePath"
        }
    }
    if (-not (Test-FileDoPath -Path $PublishedDir -PathType Container)) {
        return [pscustomobject]@{
            Ok       = $false
            ExitCode = 2
            Mode     = 'strict'
            Problems = @("published directory not found: $PublishedDir")
            Notice   = ''
            Error    = "published directory not found: $PublishedDir"
        }
    }
    if ($VectorResults -and -not (Test-FileDoPath -Path $VectorResults -PathType Leaf)) {
        return [pscustomobject]@{
            Ok       = $false
            ExitCode = 2
            Mode     = 'strict'
            Problems = @("vector results file not found: $VectorResults")
            Notice   = ''
            Error    = "vector results file not found: $VectorResults"
        }
    }

    $effectiveHarness = if ($HarnessRoot) { $HarnessRoot } else { [string]$env:SZA_HARNESS_ROOT }
    $effectiveCatalog = if ($CatalogRoot) { $CatalogRoot } else { [string]$env:SZA_CONTRACTS_ROOT }
    $strictMode = [bool]($RequireGate -or $effectiveHarness -or (-not $AllowMissingExternalGate))

    if (-not $strictMode) {
        $local = Test-KitLocalPackageManifestAndNuspec -PackagePath $PackagePath `
            -ExpectedLibraryId $ExpectedLibraryId -ExpectedVersion $ExpectedVersion `
            -ExpectedSourceCommit $ExpectedSourceCommit -ScratchRoot $ScratchRoot
        if (-not $local.Ok) {
            foreach ($p in $local.Problems) { Write-Host "  $p" }
            Write-Host "${ScriptLabel}: FAIL (local sza-library.json / nuspec parity check failed in CI-safe fallback mode)"
            return [pscustomobject]@{
                Ok       = $false
                ExitCode = 1
                Mode     = 'ci-fallback'
                Problems = @($local.Problems)
                Notice   = ''
                Error    = 'local manifest/nuspec validation failed'
            }
        }
        $notice = "canon library gate skipped (CI-safe fallback: external harness/catalog absent); local sza-library.json and nuspec parity validated"
        Write-Host "${ScriptLabel}: NOTICE $notice"
        return [pscustomobject]@{
            Ok       = $true
            ExitCode = 0
            Mode     = 'ci-fallback'
            Problems = @()
            Notice   = $notice
            Error    = ''
        }
    }

    if (-not $effectiveHarness) {
        $msg = 'the library gate requires SZA_HARNESS_ROOT (or -HarnessRoot) pointing to the canon harness'
        Write-Host "${ScriptLabel}: COULD NOT VERIFY ($msg)"
        return [pscustomobject]@{
            Ok       = $false
            ExitCode = 2
            Mode     = 'strict'
            Problems = @($msg)
            Notice   = ''
            Error    = $msg
        }
    }

    $gateScript = Join-Path $effectiveHarness 'libraries\pack-gate.ps1'
    if (-not (Test-FileDoPath -Path $gateScript -PathType Leaf)) {
        $msg = "canon pack-gate.ps1 not found at $gateScript"
        Write-Host "${ScriptLabel}: COULD NOT VERIFY ($msg)"
        return [pscustomobject]@{
            Ok       = $false
            ExitCode = 2
            Mode     = 'strict'
            Problems = @($msg)
            Notice   = ''
            Error    = $msg
        }
    }

    $pwshCmd = Get-Command pwsh -ErrorAction SilentlyContinue
    if (-not $pwshCmd) {
        $msg = 'pwsh (PowerShell 7+) is required to execute canon pack-gate.ps1'
        Write-Host "${ScriptLabel}: COULD NOT VERIFY ($msg)"
        return [pscustomobject]@{
            Ok       = $false
            ExitCode = 2
            Mode     = 'strict'
            Problems = @($msg)
            Notice   = ''
            Error    = $msg
        }
    }

    $gateArgs = @(
        '-NoProfile', '-File', $gateScript,
        '-PackagePath', [IO.Path]::GetFullPath($PackagePath),
        '-PublishedDir', [IO.Path]::GetFullPath($PublishedDir),
        '-ExpectedLibraryId', $ExpectedLibraryId,
        '-ExpectedVersion', $ExpectedVersion
    )
    if ($ExpectedSourceCommit) {
        $gateArgs += @('-ExpectedSourceCommit', $ExpectedSourceCommit)
    }
    if ($VectorResults) {
        $gateArgs += @('-VectorResults', [IO.Path]::GetFullPath($VectorResults))
    }
    if ($effectiveCatalog) {
        $gateArgs += @('-CatalogRoot', [IO.Path]::GetFullPath($effectiveCatalog))
    }

    $prevEap = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        & $pwshCmd.Source @gateArgs
        $gateExit = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prevEap
    }

    if ($gateExit -ne 0) {
        $normExit = if ($gateExit -eq 2) { 2 } else { 1 }
        return [pscustomobject]@{
            Ok       = $false
            ExitCode = $normExit
            Mode     = 'strict'
            Problems = @("pack-gate.ps1 exited with $gateExit")
            Notice   = ''
            Error    = "pack-gate.ps1 exited with $gateExit"
        }
    }

    return [pscustomobject]@{
        Ok       = $true
        ExitCode = 0
        Mode     = 'strict'
        Problems = @()
        Notice   = ''
        Error    = ''
    }
}

function Resolve-KitBaselinePackage {
    param(
        [Parameter(Mandatory)][string]$FeedDir,
        [Parameter(Mandatory)][string]$PackageId,
        [string]$CurrentVersion = '',
        [string]$PreferredVersion = '',
        [switch]$RequireBaseline,
        [string]$ScriptLabel = 'Pack-Kit'
    )
    if (-not (Test-KitSafePathToken $PackageId)) {
        return [pscustomobject]@{
            Ok          = $false
            Found       = $false
            PackageId   = $PackageId
            Version     = ''
            Path        = ''
            Candidates  = @()
            MsBuildArgs = @()
            Notice      = ''
            Error       = "unsafe package id '$PackageId'"
        }
    }

    $candidates = [Collections.Generic.List[object]]::new()
    if (Test-FileDoPath -Path $FeedDir -PathType Container) {
        $escId = [regex]::Escape($PackageId)
        $pattern = "^$escId\.([0-9]+(?:\.[0-9]+)*)\.nupkg$"
        $files = @(Get-FileDoFiles -Path $FeedDir -Depth 1 -Name '*.nupkg')
        foreach ($f in $files) {
            $leaf = [string]$f.name
            $m = [regex]::Match($leaf, $pattern, [Text.RegularExpressions.RegexOptions]::IgnoreCase)
            if (-not $m.Success) { continue }
            $ver = $m.Groups[1].Value
            if ($CurrentVersion -and (Compare-KitVersion $ver $CurrentVersion) -ge 0) {
                continue
            }
            $candidates.Add([pscustomobject]@{
                Version  = $ver
                FullPath = [IO.Path]::GetFullPath([string]$f.fullPath)
                Name     = $leaf
            })
        }
    }

    # Sort descending by numeric version (compatible with PS 5.1 and PS 7)
    $sorted = @($candidates.ToArray())
    if ($sorted.Count -gt 1) {
        for ($i = 0; $i -lt $sorted.Count - 1; $i++) {
            for ($j = $i + 1; $j -lt $sorted.Count; $j++) {
                if ((Compare-KitVersion $sorted[$j].Version $sorted[$i].Version) -gt 0) {
                    $tmp = $sorted[$i]
                    $sorted[$i] = $sorted[$j]
                    $sorted[$j] = $tmp
                }
            }
        }
    }

    $selected = $null
    if ($PreferredVersion) {
        foreach ($c in $sorted) {
            if (Test-KitSameVersion $c.Version $PreferredVersion) {
                $selected = $c
                break
            }
        }
        if ($null -eq $selected) {
            $msg = "preferred baseline $PackageId $PreferredVersion not found in '$FeedDir'"
            if ($RequireBaseline) {
                Write-Host "${ScriptLabel}: FAIL ($msg)"
                return [pscustomobject]@{
                    Ok          = $false
                    Found       = $false
                    PackageId   = $PackageId
                    Version     = ''
                    Path        = ''
                    Candidates  = @($sorted)
                    MsBuildArgs = @()
                    Notice      = ''
                    Error       = $msg
                }
            }
            Write-Host "${ScriptLabel}: NOTICE $msg (clean-checkout safe: package validation baseline skipped)"
            return [pscustomobject]@{
                Ok          = $true
                Found       = $false
                PackageId   = $PackageId
                Version     = ''
                Path        = ''
                Candidates  = @($sorted)
                MsBuildArgs = @()
                Notice      = $msg
                Error       = ''
            }
        }
    } elseif ($sorted.Count -gt 0) {
        $selected = $sorted[0]
    }

    if ($null -eq $selected) {
        $qualifier = if ($CurrentVersion) { " strictly older than $CurrentVersion" } else { '' }
        $msg = "no baseline package for $PackageId$qualifier in '$FeedDir'"
        if ($RequireBaseline) {
            Write-Host "${ScriptLabel}: FAIL ($msg)"
            return [pscustomobject]@{
                Ok          = $false
                Found       = $false
                PackageId   = $PackageId
                Version     = ''
                Path        = ''
                Candidates  = @()
                MsBuildArgs = @()
                Notice      = ''
                Error       = $msg
            }
        }
        Write-Host "${ScriptLabel}: NOTICE $msg (clean-checkout safe: package validation baseline skipped)"
        return [pscustomobject]@{
            Ok          = $true
            Found       = $false
            PackageId   = $PackageId
            Version     = ''
            Path        = ''
            Candidates  = @()
            MsBuildArgs = @()
            Notice      = $msg
            Error       = ''
        }
    }

    $msBuildArgs = @(
        "-p:PackageValidationBaselineVersion=$($selected.Version)",
        "-p:PackageValidationBaselinePath=$($selected.FullPath)"
    )
    return [pscustomobject]@{
        Ok          = $true
        Found       = $true
        PackageId   = $PackageId
        Version     = $selected.Version
        Path        = $selected.FullPath
        Candidates  = @($sorted)
        MsBuildArgs = $msBuildArgs
        Notice      = ''
        Error       = ''
    }
}

function New-KitBaselineOverrideTargets {
    param(
        [Parameter(Mandatory)][string]$OutputPath,
        [Parameter(Mandatory)][string]$PackageId,
        [Parameter(Mandatory)][string]$BaselineVersion
    )
    $escId = [Security.SecurityElement]::Escape($PackageId)
    $escVer = [Security.SecurityElement]::Escape($BaselineVersion)
    $xml = @"
<Project>
  <ItemGroup>
    <PackageReference Update="$escId" Version="$escVer" />
  </ItemGroup>
</Project>
"@
    $xml = ($xml -replace "`r`n", "`n" -replace "`r", "`n").TrimEnd("`n") + "`n"
    [void](Write-FileDoText -Path $OutputPath -Text $xml -Encoding 'utf-8' -Replace)
    return [IO.Path]::GetFullPath($OutputPath)
}

function New-KitBaselineNuGetConfig {
    param(
        [Parameter(Mandatory)][string]$OutputPath,
        [Parameter(Mandatory)][string]$BaselineFeedDir,
        [Parameter(Mandatory)][string]$PackageId,
        [string]$RepoNuGetConfigPath = '',
        [switch]$IsolatedFeedOnly
    )
    $escFeed = [Security.SecurityElement]::Escape([IO.Path]::GetFullPath($BaselineFeedDir))
    $escPkg = [Security.SecurityElement]::Escape($PackageId)
    $otherSources = [Collections.Generic.List[string]]::new()
    $otherMappings = [Collections.Generic.List[string]]::new()

    if (-not $IsolatedFeedOnly) {
        if ($RepoNuGetConfigPath -and (Test-FileDoPath -Path $RepoNuGetConfigPath -PathType Leaf)) {
            try {
                $doc = [xml](Read-FileDoText -Path $RepoNuGetConfigPath)
                $srcNodes = $doc.SelectNodes('/configuration/packageSources/add')
                if ($srcNodes) {
                    $cfgDir = Split-Path -Parent ([IO.Path]::GetFullPath($RepoNuGetConfigPath))
                    foreach ($node in $srcNodes) {
                        $k = $node.GetAttribute('key')
                        $v = $node.GetAttribute('value')
                        if (-not $k -or -not $v -or $k -ieq 'kit-baseline') { continue }
                        $resolvedVal = $v
                        if ($v -notmatch '^[A-Za-z][A-Za-z0-9+.-]*://' -and -not [IO.Path]::IsPathRooted($v)) {
                            $resolvedVal = [IO.Path]::GetFullPath((Join-Path $cfgDir $v))
                        }
                        $otherSources.Add("    <add key=`"$([Security.SecurityElement]::Escape($k))`" value=`"$([Security.SecurityElement]::Escape($resolvedVal))`" />")
                    }
                }
                $mapNodes = $doc.SelectNodes('/configuration/packageSourceMapping/packageSource')
                if ($mapNodes) {
                    foreach ($mn in $mapNodes) {
                        $sk = $mn.GetAttribute('key')
                        if (-not $sk -or $sk -ieq 'kit-baseline') { continue }
                        $pats = [Collections.Generic.List[string]]::new()
                        foreach ($pn in $mn.SelectNodes('package')) {
                            $pat = $pn.GetAttribute('pattern')
                            if ($pat) {
                                $pats.Add("      <package pattern=`"$([Security.SecurityElement]::Escape($pat))`" />")
                            }
                        }
                        if ($pats.Count -gt 0) {
                            $otherMappings.Add("    <packageSource key=`"$([Security.SecurityElement]::Escape($sk))`">`n$($pats -join "`n")`n    </packageSource>")
                        }
                    }
                }
            } catch {
                # Fall back to nuget.org if repo nuget.config cannot be parsed.
            }
        }
        if ($otherSources.Count -eq 0) {
            $otherSources.Add('    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />')
        }
    }

    $lines = [Collections.Generic.List[string]]::new()
    $lines.Add('<?xml version="1.0" encoding="utf-8"?>')
    $lines.Add('<configuration>')
    $lines.Add('  <packageSources>')
    $lines.Add('    <clear />')
    $lines.Add("    <add key=`"kit-baseline`" value=`"$escFeed`" />")
    foreach ($s in $otherSources) { $lines.Add($s) }
    $lines.Add('  </packageSources>')
    if ($otherMappings.Count -gt 0 -or $IsolatedFeedOnly) {
        $lines.Add('  <packageSourceMapping>')
        $lines.Add('    <packageSource key="kit-baseline">')
        $lines.Add("      <package pattern=`"$escPkg`" />")
        $lines.Add('    </packageSource>')
        foreach ($m in $otherMappings) { $lines.Add($m) }
        $lines.Add('  </packageSourceMapping>')
    }
    $lines.Add('</configuration>')
    $text = ($lines -join "`n") + "`n"
    [void](Write-FileDoText -Path $OutputPath -Text $text -Encoding 'utf-8' -Replace)
    return [IO.Path]::GetFullPath($OutputPath)
}

function Resolve-KitNewBinaries {
    param(
        [string[]]$NewBinaryPaths = @(),
        [string]$NewPackageNupkg = '',
        [string]$TargetFramework = '',
        [Parameter(Mandatory)][string]$ScratchDir
    )
    $resolved = [Collections.Generic.List[string]]::new()
    if ($NewBinaryPaths -and $NewBinaryPaths.Count -gt 0) {
        foreach ($p in $NewBinaryPaths) {
            if (-not $p -or -not (Test-FileDoPath -Path $p -PathType Leaf)) {
                return [pscustomobject]@{
                    Ok       = $false
                    Binaries = @()
                    Error    = "new kit binary not found: $p"
                }
            }
            $resolved.Add([IO.Path]::GetFullPath($p))
        }
        return [pscustomobject]@{
            Ok       = $true
            Binaries = @($resolved)
            Error    = ''
        }
    }

    if (-not $NewPackageNupkg) {
        return [pscustomobject]@{
            Ok       = $false
            Binaries = @()
            Error    = 'provide either -NewBinaryPaths or -NewPackageNupkg'
        }
    }
    if (-not (Test-FileDoPath -Path $NewPackageNupkg -PathType Leaf)) {
        return [pscustomobject]@{
            Ok       = $false
            Binaries = @()
            Error    = "new kit package not found: $NewPackageNupkg"
        }
    }

    $pkgFull = [IO.Path]::GetFullPath($NewPackageNupkg)
    $entries = @(Get-FileDoArchiveEntries -Path $pkgFull | Where-Object { -not $_.isDir })
    $dllEntries = [Collections.Generic.List[object]]::new()
    foreach ($e in $entries) {
        $norm = Get-KitNormalizedRelativePath ([string]$e.path)
        if ($norm -notmatch '^lib/([^/]+)/([^/]+\.dll)$') { continue }
        $entryTfm = $Matches[1]
        $entryName = $Matches[2]
        if ($TargetFramework) {
            $tfmEsc = [regex]::Escape($TargetFramework)
            if ($entryTfm -notmatch "^$tfmEsc(?:$|[\d.])") { continue }
        }
        $dllEntries.Add([pscustomobject]@{
            RawPath = [string]$e.path
            Tfm     = $entryTfm
            Name    = $entryName
        })
    }

    if ($dllEntries.Count -eq 0) {
        $hint = if ($TargetFramework) { " matching TFM '$TargetFramework'" } else { '' }
        return [pscustomobject]@{
            Ok       = $false
            Binaries = @()
            Error    = "no lib/<tfm>/*.dll entries found in '$pkgFull'$hint"
        }
    }

    $uniqueTfms = @($dllEntries | ForEach-Object { $_.Tfm } | Sort-Object -Unique)
    if ($uniqueTfms.Count -gt 1) {
        return [pscustomobject]@{
            Ok       = $false
            Binaries = @()
            Error    = "multiple lib/<tfm> folders found ($($uniqueTfms -join ', ')); specify -TargetFramework"
        }
    }

    $extractDir = Join-Path $ScratchDir 'new-bins'
    if (-not (Test-FileDoPath -Path $extractDir -PathType Container)) {
        [void](New-FileDoDirectory -Path $extractDir)
    }
    foreach ($d in $dllEntries) {
        $dst = Join-Path $extractDir $d.Name
        Expand-FileDoArchiveEntry -ArchivePath $pkgFull -EntryPath $d.RawPath -Destination $dst -Replace
        $resolved.Add([IO.Path]::GetFullPath($dst))
    }

    return [pscustomobject]@{
        Ok       = $true
        Binaries = @($resolved)
        Error    = ''
    }
}

function Swap-KitConsumerBinaries {
    param(
        [Parameter(Mandatory)][string]$OutputDir,
        [Parameter(Mandatory)][string[]]$NewBinaryPaths,
        [switch]$AllowAddMissing
    )
    if (-not (Test-FileDoPath -Path $OutputDir -PathType Container)) {
        return [pscustomobject]@{
            Ok      = $false
            Swapped = @()
            Errors  = @("consumer output directory not found: $OutputDir")
        }
    }
    if (-not $NewBinaryPaths -or $NewBinaryPaths.Count -eq 0) {
        return [pscustomobject]@{
            Ok      = $false
            Swapped = @()
            Errors  = @('no new binary paths provided for swap')
        }
    }

    $errors = [Collections.Generic.List[string]]::new()
    $swapped = [Collections.Generic.List[object]]::new()
    $allOutFiles = @(Get-FileDoFiles -Path $OutputDir)

    foreach ($src in $NewBinaryPaths) {
        if (-not $src -or -not (Test-FileDoPath -Path $src -PathType Leaf)) {
            $errors.Add("new binary not found: $src")
            continue
        }
        $srcFull = [IO.Path]::GetFullPath($src)
        $leaf = [IO.Path]::GetFileName($srcFull)
        $expectedHash = Get-FileDoSha256 -Path $srcFull

        $directTarget = Join-Path ([IO.Path]::GetFullPath($OutputDir)) $leaf
        $targets = @()
        if (Test-FileDoPath -Path $directTarget -PathType Leaf) {
            $targets = @([IO.Path]::GetFullPath($directTarget))
        } else {
            $targets = @($allOutFiles | Where-Object { [string]$_.name -ieq $leaf } | ForEach-Object { [IO.Path]::GetFullPath([string]$_.fullPath) })
        }

        if ($targets.Count -eq 0) {
            if ($AllowAddMissing) {
                $targets = @([IO.Path]::GetFullPath($directTarget))
            } else {
                $errors.Add("no matching '$leaf' found in consumer output '$OutputDir'")
                continue
            }
        }

        foreach ($dst in $targets) {
            Copy-FileDoItem -Source $srcFull -Destination $dst -Replace -Permanent
            $actualHash = Get-FileDoSha256 -Path $dst
            if ($actualHash -cne $expectedHash) {
                $errors.Add("swapped binary hash mismatch at '$dst' (expected $expectedHash, got $actualHash)")
                continue
            }
            $swapped.Add([pscustomobject]@{
                Name   = $leaf
                Source = $srcFull
                Target = $dst
                Sha256 = $actualHash
            })
        }
    }

    return [pscustomobject]@{
        Ok      = ($errors.Count -eq 0 -and $swapped.Count -gt 0)
        Swapped = @($swapped)
        Errors  = @($errors)
    }
}

function Invoke-KitConsumerBinarySwap {
    param(
        [Parameter(Mandatory)][string]$ConsumerProject,
        [Parameter(Mandatory)][string]$BaselineNupkg,
        [Parameter(Mandatory)][string]$PackageId,
        [string]$BaselineVersion = '',
        [string[]]$NewBinaryPaths = @(),
        [string]$NewPackageNupkg = '',
        [string]$TargetFramework = '',
        [string]$Configuration = 'Release',
        [string[]]$ConsumerArgs = @(),
        [string]$PinPropertyName = '',
        [string]$RepoNuGetConfigPath = '',
        [string]$WorkDir = '',
        [int]$TimeoutSeconds = 60,
        [switch]$IsolatedFeedOnly,
        [switch]$AllowAddMissing,
        [switch]$KeepWorkDir,
        [string]$ScriptLabel = 'Pack-Kit'
    )
    if (-not (Test-FileDoPath -Path $ConsumerProject -PathType Leaf)) {
        return [pscustomobject]@{
            Ok       = $false
            ExitCode = 2
            Swapped  = @()
            Output   = ''
            Error    = "consumer project not found: $ConsumerProject"
        }
    }
    if (-not (Test-FileDoPath -Path $BaselineNupkg -PathType Leaf)) {
        return [pscustomobject]@{
            Ok       = $false
            ExitCode = 2
            Swapped  = @()
            Output   = ''
            Error    = "baseline package not found: $BaselineNupkg"
        }
    }
    if (-not (Test-KitSafePathToken $PackageId)) {
        return [pscustomobject]@{
            Ok       = $false
            ExitCode = 2
            Swapped  = @()
            Output   = ''
            Error    = "unsafe package id '$PackageId'"
        }
    }

    $baselineFull = [IO.Path]::GetFullPath($BaselineNupkg)
    if (-not $BaselineVersion) {
        $baseLeaf = [IO.Path]::GetFileName($baselineFull)
        $escId = [regex]::Escape($PackageId)
        $m = [regex]::Match($baseLeaf, "^$escId\.([0-9]+(?:\.[0-9]+)*)\.nupkg$", [Text.RegularExpressions.RegexOptions]::IgnoreCase)
        if (-not $m.Success) {
            return [pscustomobject]@{
                Ok       = $false
                ExitCode = 2
                Swapped  = @()
                Output   = ''
                Error    = "could not infer baseline version from '$baseLeaf'; pass -BaselineVersion"
            }
        }
        $BaselineVersion = $m.Groups[1].Value
    }

    $dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $dotnetCmd) {
        return [pscustomobject]@{
            Ok       = $false
            ExitCode = 2
            Swapped  = @()
            Output   = ''
            Error    = 'dotnet is not on PATH'
        }
    }

    $createdWork = $false
    if (-not $WorkDir) {
        $WorkDir = Join-Path ([IO.Path]::GetTempPath()) ("kit-swap-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
        $createdWork = $true
    }
    $workFull = [IO.Path]::GetFullPath($WorkDir)
    $baselineFeed = Join-Path $workFull 'baseline-feed'
    $packagesDir = Join-Path $workFull 'packages'
    $outDir = Join-Path $workFull 'out'
    [void](New-FileDoDirectory -Path @($workFull, $baselineFeed, $packagesDir, $outDir))

    try {
        # 1. Validate / extract new binaries up front before compiling
        $newBins = Resolve-KitNewBinaries -NewBinaryPaths $NewBinaryPaths -NewPackageNupkg $NewPackageNupkg `
            -TargetFramework $TargetFramework -ScratchDir $workFull
        if (-not $newBins.Ok) {
            return [pscustomobject]@{
                Ok       = $false
                ExitCode = 2
                Swapped  = @()
                Output   = ''
                Error    = $newBins.Error
            }
        }

        # 2. Stage baseline package in isolated feed and generate override targets + nuget.config
        Copy-FileDoItem -Source $baselineFull -Destination (Join-Path $baselineFeed ([IO.Path]::GetFileName($baselineFull))) -Replace -Permanent
        $overrideTargets = New-KitBaselineOverrideTargets -OutputPath (Join-Path $workFull 'baseline-override.targets') `
            -PackageId $PackageId -BaselineVersion $BaselineVersion
        $nugetCfg = New-KitBaselineNuGetConfig -OutputPath (Join-Path $workFull 'nuget.config') `
            -BaselineFeedDir $baselineFeed -PackageId $PackageId -RepoNuGetConfigPath $RepoNuGetConfigPath `
            -IsolatedFeedOnly:$IsolatedFeedOnly

        # 3. Compile sample consumer strictly against the baseline package in isolated cache
        $buildArgs = @(
            'build', [IO.Path]::GetFullPath($ConsumerProject),
            '-c', $Configuration,
            '-o', $outDir,
            '--configfile', $nugetCfg,
            "-p:RestorePackagesPath=$packagesDir",
            "-p:CustomBeforeMicrosoftCommonTargets=$overrideTargets",
            '--nologo', '-v', 'q'
        )
        if ($TargetFramework) {
            $buildArgs += @('-f', $TargetFramework)
        }
        if ($PinPropertyName) {
            $buildArgs += @("-p:$PinPropertyName=$BaselineVersion")
        }

        $prevEap = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            $buildOut = & $dotnetCmd.Source @buildArgs 2>&1
            $buildExit = $LASTEXITCODE
        } finally {
            $ErrorActionPreference = $prevEap
        }
        if ($buildExit -ne 0) {
            $text = (@($buildOut | ForEach-Object { "$_" }) -join "`n")
            return [pscustomobject]@{
                Ok       = $false
                ExitCode = 1
                Swapped  = @()
                Output   = $text
                Error    = "consumer build against baseline $PackageId $BaselineVersion failed (exit $buildExit)"
            }
        }

        # 4. Swap kit DLL(s) in consumer output dir with newly built binaries
        $swapRes = Swap-KitConsumerBinaries -OutputDir $outDir -NewBinaryPaths $newBins.Binaries -AllowAddMissing:$AllowAddMissing
        if (-not $swapRes.Ok) {
            return [pscustomobject]@{
                Ok       = $false
                ExitCode = 1
                Swapped  = @($swapRes.Swapped)
                Output   = ''
                Error    = ($swapRes.Errors -join '; ')
            }
        }

        # 5. Locate and run the consumer executable with a timeout
        $projName = [IO.Path]::GetFileNameWithoutExtension($ConsumerProject)
        $consumerExe = Join-Path $outDir "$projName.exe"
        $runFile = ''
        $runArgs = ''
        if (Test-FileDoPath -Path $consumerExe -PathType Leaf) {
            $runFile = $consumerExe
            $runArgs = ($ConsumerArgs | ForEach-Object {
                if ($_ -match '[\s"]') { '"' + ($_.Replace('"', '\"')) + '"' } else { $_ }
            }) -join ' '
        } else {
            $consumerDll = Join-Path $outDir "$projName.dll"
            if (-not (Test-FileDoPath -Path $consumerDll -PathType Leaf)) {
                return [pscustomobject]@{
                    Ok       = $false
                    ExitCode = 1
                    Swapped  = @($swapRes.Swapped)
                    Output   = ''
                    Error    = "consumer executable not found in '$outDir' (looked for $projName.exe / $projName.dll)"
                }
            }
            $runFile = $dotnetCmd.Source
            $allArgs = @($consumerDll) + @($ConsumerArgs)
            $runArgs = ($allArgs | ForEach-Object {
                if ($_ -match '[\s"]') { '"' + ($_.Replace('"', '\"')) + '"' } else { $_ }
            }) -join ' '
        }

        $psi = New-Object Diagnostics.ProcessStartInfo
        $psi.FileName = $runFile
        $psi.Arguments = $runArgs
        $psi.WorkingDirectory = $outDir
        $psi.UseShellExecute = $false
        $psi.RedirectStandardOutput = $true
        $psi.RedirectStandardError = $true

        $proc = [Diagnostics.Process]::Start($psi)
        $stdoutTask = $proc.StandardOutput.ReadToEndAsync()
        $stderrTask = $proc.StandardError.ReadToEndAsync()
        if (-not $proc.WaitForExit($TimeoutSeconds * 1000)) {
            try { $proc.Kill() } catch { }
            return [pscustomobject]@{
                Ok       = $false
                ExitCode = 1
                Swapped  = @($swapRes.Swapped)
                Output   = ''
                Error    = "consumer timed out after ${TimeoutSeconds}s"
            }
        }
        $proc.WaitForExit()
        $combined = ($stdoutTask.Result + "`n" + $stderrTask.Result).Trim()
        if ($proc.ExitCode -ne 0) {
            return [pscustomobject]@{
                Ok       = $false
                ExitCode = 1
                Swapped  = @($swapRes.Swapped)
                Output   = $combined
                Error    = "consumer exited with $($proc.ExitCode) after binary swap"
            }
        }

        Write-Host "${ScriptLabel}: binary-swap consumer PASS ($projName compiled against $PackageId $BaselineVersion, swapped $($swapRes.Swapped.Count) DLL(s), exit 0)"
        return [pscustomobject]@{
            Ok       = $true
            ExitCode = 0
            Swapped  = @($swapRes.Swapped)
            Output   = $combined
            Error    = ''
        }
    } finally {
        if ($createdWork -and -not $KeepWorkDir) {
            Remove-FileDoItem -Path $workFull -Permanent -IgnoreErrors
        }
    }
}
