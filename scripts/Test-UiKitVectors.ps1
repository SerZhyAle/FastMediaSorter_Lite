<#
.SYNOPSIS
    Runs the live catalog INPUT-CHORD 0.8 vectors against Sza.UiKit.Model.KeyChord (FMSWIN-1390).

.DESCRIPTION
    Loads the compiled Sza.UiKit assembly (from -PackagePath, -AssemblyPath, or src/UiKit/bin) via
    in-memory bytes so the source file or package extraction directory is never locked, then replays
    every keyboard row of <CatalogRoot>/input-controls/vectors/chord-tokens.jsonl directly through
    Sza.UiKit.Model.KeyChord.TryParseToken and ToCanonicalToken (checking Extended=true for
    NumpadEnter and Extended=false for Enter). Mouse rows are outside the keyboard-only KeyChord
    struct and are skipped per INPUT-CHORD section 6 ("A reader that does not know a kind skips its
    rows"). Optionally writes a schemaVersion 1 JSON report for tools/harness/libraries/pack-gate.ps1
    (-VectorResults).

.NOTES
    Exit codes (CHECK-VERDICT):
      0 - PASS (all keyboard vectors matched and catalog version agreed);
      1 - FAIL (a vector row failed, malformed vector line, or catalog contract version drifted);
      2 - COULD NOT VERIFY (missing catalog/vector file, missing Sza.UiKit assembly, or unexpected error).
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$CatalogRoot = '',
    [string]$VectorFile = '',
    [string]$AssemblyPath = '',
    [string]$PackagePath = '',
    [string]$OutFile = '',
    [string]$ContractVersion = '0.8'
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'Test-UiKitVectors' 2 'the vector runner could not complete'
}

$Root = [IO.Path]::GetFullPath($Root)
Write-Subject 'Test-UiKitVectors' "INPUT-CHORD $ContractVersion vectors against Sza.UiKit.Model.KeyChord; $(Get-TreeLabel $Root)"

$effectiveCatalog = if ($CatalogRoot) { $CatalogRoot } else { [string]$env:SZA_CONTRACTS_ROOT }
$resolvedVectorFile = ''
if ($VectorFile) {
    $resolvedVectorFile = [IO.Path]::GetFullPath($VectorFile)
} elseif ($effectiveCatalog) {
    $resolvedVectorFile = [IO.Path]::GetFullPath((Join-Path $effectiveCatalog 'input-controls\vectors\chord-tokens.jsonl'))
} else {
    Exit-Verdict 'Test-UiKitVectors' 2 'pass -CatalogRoot / SZA_CONTRACTS_ROOT or -VectorFile to locate chord-tokens.jsonl'
}

if (-not (Test-FileDoPath -Path $resolvedVectorFile -PathType Leaf)) {
    Exit-Verdict 'Test-UiKitVectors' 2 "vector file not found: $resolvedVectorFile"
}

if ($effectiveCatalog) {
    $readmePath = Join-Path $effectiveCatalog 'input-controls\README.md'
    if (-not (Test-FileDoPath -Path $readmePath -PathType Leaf)) {
        Exit-Verdict 'Test-UiKitVectors' 2 "catalog contract document not found: $readmePath"
    }
    $readmeText = Read-FileDoText -Path $readmePath -Encoding 'utf-8'
    $catVersion = ''
    foreach ($block in [regex]::Matches($readmeText, '(?ms)^```contract\r?\n(.*?)^```')) {
        $kv = @{}
        foreach ($row in ($block.Groups[1].Value -split "`r?`n")) {
            if ($row -match '^\s*([a-z]+)\s*:\s*(.+?)\s*$') { $kv[$Matches[1]] = $Matches[2] }
        }
        if ($kv.ContainsKey('id') -and $kv['id'] -ceq 'INPUT-CHORD') {
            $catVersion = if ($kv.ContainsKey('version')) { [string]$kv['version'] } else { '' }
            break
        }
    }
    if (-not $catVersion) {
        Exit-Verdict 'Test-UiKitVectors' 2 "INPUT-CHORD header block missing in $readmePath"
    }
    if ($catVersion -cne $ContractVersion) {
        Exit-Verdict 'Test-UiKitVectors' 1 "catalog INPUT-CHORD version is '$catVersion', runner expects '$ContractVersion'"
    }
}

$scratchDir = ''
$dllBytes = $null
$sourceLabel = ''
try {
    if ($PackagePath) {
        $pkgFull = [IO.Path]::GetFullPath($PackagePath)
        if (-not (Test-FileDoPath -Path $pkgFull -PathType Leaf)) {
            Exit-Verdict 'Test-UiKitVectors' 2 "package file not found: $pkgFull"
        }
        $entries = @(Get-FileDoArchiveEntries -Path $pkgFull)
        $dllEntry = @($entries | Where-Object {
            -not $_.isDir -and (([string]$_.path).Replace('\', '/')) -match '^lib/net10\.0-windows[^/]*/Sza\.UiKit\.dll$'
        } | Select-Object -First 1)
        if ($dllEntry.Count -eq 0) {
            Exit-Verdict 'Test-UiKitVectors' 2 "no lib/net10.0-windows*/Sza.UiKit.dll found in $pkgFull"
        }
        $scratchDir = Join-Path $Root ("temp\uikit-vectors-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
        [void](New-FileDoDirectory -Path $scratchDir)
        $extracted = Join-Path $scratchDir 'Sza.UiKit.dll'
        Expand-FileDoArchiveEntry -ArchivePath $pkgFull -EntryPath ([string]$dllEntry[0].path) -Destination $extracted -Replace
        $dllBytes = [IO.File]::ReadAllBytes($extracted)
        $sourceLabel = "$pkgFull!$([string]$dllEntry[0].path)"
    } else {
        $dllPath = ''
        if ($AssemblyPath) {
            $dllPath = [IO.Path]::GetFullPath($AssemblyPath)
        } else {
            foreach ($cand in @(
                (Join-Path $Root 'src\UiKit\bin\Release\net10.0-windows\Sza.UiKit.dll'),
                (Join-Path $Root 'src\UiKit\bin\Debug\net10.0-windows\Sza.UiKit.dll')
            )) {
                if (Test-FileDoPath -Path $cand -PathType Leaf) {
                    $dllPath = $cand
                    break
                }
            }
        }
        if (-not $dllPath -or -not (Test-FileDoPath -Path $dllPath -PathType Leaf)) {
            Exit-Verdict 'Test-UiKitVectors' 2 'built Sza.UiKit.dll not found (pass -PackagePath or -AssemblyPath, or build src/UiKit)'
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
$keyChordType = $asm.GetType('Sza.UiKit.Model.KeyChord', $false)
if ($null -eq $keyChordType) {
    Exit-Verdict 'Test-UiKitVectors' 2 "type Sza.UiKit.Model.KeyChord not found in $sourceLabel"
}
$tryParseMethod = $keyChordType.GetMethod('TryParseToken', [Reflection.BindingFlags]::NonPublic -bor [Reflection.BindingFlags]::Static)
$toCanonicalMethod = $keyChordType.GetMethod('ToCanonicalToken', [Reflection.BindingFlags]::NonPublic -bor [Reflection.BindingFlags]::Instance)
$extendedField = $keyChordType.GetField('Extended', [Reflection.BindingFlags]::Public -bor [Reflection.BindingFlags]::Instance)
if ($null -eq $tryParseMethod -or $null -eq $toCanonicalMethod -or $null -eq $extendedField) {
    Exit-Verdict 'Test-UiKitVectors' 2 "KeyChord token helpers (TryParseToken/ToCanonicalToken/Extended) missing in $sourceLabel"
}

$lines = @(Read-FileDoLines -Path $resolvedVectorFile)
$keyboardRan = 0
$keyboardFailed = 0
$mouseRows = 0
$failures = [Collections.Generic.List[string]]::new()
$lineNo = 0

foreach ($line in $lines) {
    $lineNo++
    if ([string]::IsNullOrWhiteSpace($line)) { continue }
    $row = $null
    try {
        $row = $line | ConvertFrom-Json
    } catch {
        $keyboardFailed++
        $failures.Add("line ${lineNo}: invalid JSON: $($_.Exception.Message)")
        continue
    }
    $kind = [string]$row.kind
    if ($kind -ceq 'mouse') {
        $mouseRows++
        $hasCanon = ($row.PSObject.Properties.Name -contains 'canonical') -and ($row.canonical -is [string])
        $hasInert = ($row.PSObject.Properties.Name -contains 'inert') -and ([bool]$row.inert)
        if (-not ($hasCanon -or $hasInert)) {
            $keyboardFailed++
            $failures.Add("line ${lineNo}: malformed mouse vector row")
        }
        continue
    }
    if ($kind -cne 'keyboard') {
        $keyboardFailed++
        $failures.Add("line ${lineNo}: unexpected kind '$kind'")
        continue
    }

    $keyboardRan++
    $written = [string]$row.in
    $isInert = ($row.PSObject.Properties.Name -contains 'inert') -and ([bool]$row.inert)
    $parsedOut = [Activator]::CreateInstance($keyChordType)
    $invokeArgs = [object[]]@($written, $parsedOut)
    $ok = [bool]$tryParseMethod.Invoke($null, $invokeArgs)
    $chord = $invokeArgs[1]

    if ($isInert) {
        if ($ok) {
            $actual = [string]$toCanonicalMethod.Invoke($chord, @())
            $keyboardFailed++
            $failures.Add("line ${lineNo}: inert '$written' parsed as '$actual'")
        }
        continue
    }

    $expected = [string]$row.canonical
    if (-not $ok) {
        $keyboardFailed++
        $failures.Add("line ${lineNo}: '$written' failed to parse (expected '$expected')")
        continue
    }
    $actual = [string]$toCanonicalMethod.Invoke($chord, @())
    if ($actual -cne $expected) {
        $keyboardFailed++
        $failures.Add("line ${lineNo}: '$written' normalized to '$actual', expected '$expected'")
        continue
    }
    $ext = [bool]$extendedField.GetValue($chord)
    if ($expected -match '(?:^|\+)NumpadEnter$' -and -not $ext) {
        $keyboardFailed++
        $failures.Add("line ${lineNo}: '$written' did not set Extended=True for NumpadEnter")
    } elseif ($expected -match '(?:^|\+)Enter$' -and $ext) {
        $keyboardFailed++
        $failures.Add("line ${lineNo}: '$written' unexpectedly set Extended=True for Enter")
    }
}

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
                id      = 'INPUT-CHORD'
                version = $ContractVersion
                ran     = $keyboardRan
                failed  = $keyboardFailed
                skipped = 0
            }
        )
    }
    $json = (($payload | ConvertTo-Json -Depth 4) -replace "`r`n", "`n" -replace "`r", "`n") + "`n"
    [void](Write-FileDoText -Path $outFull -Text $json -Encoding 'utf-8' -Replace)
}

Write-Host "  assembly: $sourceLabel"
Write-Host "  vectors:  $resolvedVectorFile (keyboard ran=$keyboardRan failed=$keyboardFailed, mouse=$mouseRows outside keyboard-only KeyChord scope)"

if ($keyboardFailed -gt 0) {
    foreach ($f in ($failures | Select-Object -First 20)) { Write-Host "  FAIL $f" }
    Exit-Verdict 'Test-UiKitVectors' 1 "$keyboardFailed of $keyboardRan keyboard vector(s) failed"
}
if ($keyboardRan -lt 1) {
    Exit-Verdict 'Test-UiKitVectors' 2 'zero keyboard vectors executed'
}
Exit-Verdict 'Test-UiKitVectors' 0 "INPUT-CHORD $ContractVersion keyboard vectors passed ($keyboardRan ran, 0 failed; $mouseRows mouse rows outside KeyChord scope)"
