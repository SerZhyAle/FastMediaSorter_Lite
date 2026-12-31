<#
.SYNOPSIS
    Fixtures for scripts\Build-ContextHelp.ps1 -Check (DOC-INTERNAL-QUALITY 0.12 W): the drift check passes a corpus
    the generator wrote and names each kind of drift.

.DESCRIPTION
    Builds a scratch tree (the generator's small inputs of this repository, an empty stand-in for every capture
    picture, and the corpus the generator writes there), then runs the real `-Check` against it, never against the
    committed docs/help:

      1. the corpus as the generator wrote it              -> exit 0;
      2. one page edited by hand                           -> exit 1, the page named as "differs";
      3. one page deleted                                  -> exit 1, the page named as "missing";
      4. a page the generator does not write added         -> exit 1, the page named as "stale".

    The cases judge the gate itself, so they run only when the help builder or the gate changed since their last pass
    (FMSWIN-1621): the pass is recorded in temp/receipts/ with a hash of those scripts. The committed corpus is judged
    by `-Check` on every run, not by this file. -Force runs the cases anyway.

.NOTES
    Exit codes (CHECK-VERDICT): 0 PASS, 1 FAIL (a fixture disagreed), 2 COULD NOT VERIFY (an input is missing, or
    the check itself threw). The last line is `ContextHelpDriftFixtures: <WORD> (..)`.
#>
[CmdletBinding()]
param([switch]$Force)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repo 'scripts\lib\Verdict.ps1')
. (Join-Path $repo 'scripts\lib\FileDoCli.ps1')
$check = 'ContextHelpDriftFixtures'
trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict $check 2 'the check itself failed'
}

$generator = Join-Path $repo 'scripts\Build-ContextHelp.ps1'
$inputs = @('scripts/settings-help-copy.json', 'scripts/site-addresses.jsonl', 'help-map.json', 'assets/exchange-mark/png/full-256.png',
    'assets/exchange-mark/svg/exchange-mark-small.svg', 'assets/exchange-mark/svg/exchange-mark-mono.svg',
    'src/Localization/Localization.DeviceVocabulary.vb', 'docs/help/context-help-capture-evidence.json',
    'scripts/help-element-glyphs.json', 'src/Icons/IconMap.vb')
# The vendored glyphs a page may inline (the generator's own input list).
$inputs += @(Get-FileDoFiles -Path (Join-Path $repo 'assets/glyphs') -Name '*.svg' -Depth 1 | ForEach-Object { "assets/glyphs/$($_.name)" })
$requiredPaths = @($generator) + @($inputs | ForEach-Object { Join-Path $repo $_ })
$reqCheck = Test-FileDoPaths -Path $requiredPaths
for ($ri = 0; $ri -lt $requiredPaths.Count; $ri++) {
    if (-not $reqCheck.paths[$ri].exists) { Exit-Verdict $check 2 "input not found: $($requiredPaths[$ri])" }
}
Write-Subject $check 'scripts/Build-ContextHelp.ps1 -Check against a scratch tree holding a freshly generated help corpus'

$gateFiles = @($generator, $PSCommandPath) + @('FileDoCli.ps1', 'HelpElementGlyphs.ps1', 'ExchangeMark.ps1', 'Verdict.ps1' | ForEach-Object { Join-Path $repo "scripts\lib\$_" })
$gateText = ($gateFiles | ForEach-Object { [IO.File]::ReadAllText($_) }) -join "`0"
$gateHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($gateText)))
$receipt = Join-Path $repo 'temp\receipts\context-help-drift-fixtures.sha256'
if (-not $Force -and [IO.File]::Exists($receipt) -and [IO.File]::ReadAllText($receipt).Trim() -ceq $gateHash) {
    Exit-Verdict $check 0 'the help builder and the drift gate are unchanged since the cases last passed; not run again (-Force runs them)'
}

$scratch = Join-Path ([IO.Path]::GetTempPath()) ('fms-help-fixtures-' + [Guid]::NewGuid().ToString('N'))
$findings = [Collections.Generic.List[string]]::new()
try {
    $inputDirs = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($rel in $inputs) {
        [void]$inputDirs.Add((Split-Path (Join-Path $scratch $rel) -Parent))
    }
    if ($inputDirs.Count -gt 0) { [void](New-FileDoDirectory -Path ([string[]]@($inputDirs))) }
    foreach ($rel in $inputs) {
        $dest = Join-Path $scratch $rel
        Copy-FileDoItem -Source (Join-Path $repo $rel) -Destination $dest -Replace -Permanent
    }
    $committed = (Resolve-FileDoPath -Path (Join-Path $repo 'docs\help')).TrimEnd('\')
    $pngFiles = @(Get-FileDoFiles -Path $committed -Name '*.png' | Where-Object { ($_.path -replace '/', '\') -notlike 'exchange-mark\*' })
    $pngDirs = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($png in $pngFiles) {
        $rel = $png.path -replace '/', '\'
        [void]$pngDirs.Add((Split-Path (Join-Path $scratch (Join-Path 'docs\help' $rel)) -Parent))
    }
    if ($pngDirs.Count -gt 0) { [void](New-FileDoDirectory -Path ([string[]]@($pngDirs))) }
    foreach ($png in $pngFiles) {
        $rel = $png.path -replace '/', '\'
        $dest = Join-Path $scratch (Join-Path 'docs\help' $rel)
        # Empty 0-byte binary PNG stand-in; avoids per-PNG text process spawns.
        [IO.File]::WriteAllBytes($dest, [byte[]]@())
    }
    $log = & pwsh -NoProfile -File $generator -Root $scratch 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { Write-Host $log; Exit-Verdict $check 2 'the generator could not write the scratch corpus' }

    function Invoke-Drift {
        $out = & pwsh -NoProfile -File $generator -Root $scratch -Check 2>&1 | Out-String
        return [pscustomobject]@{ Code = $LASTEXITCODE; Output = $out }
    }
    $pageEn = Join-Path $scratch 'docs\help\en\index.html'
    $pageRu = Join-Path $scratch 'docs\help\ru\index.html'
    $stray  = Join-Path $scratch 'docs\help\en\hand-written.html'

    # 1. as generated
    $r = Invoke-Drift
    if ($r.Code -ne 0) { $findings.Add("case 1: a corpus the generator wrote was not accepted (exit $($r.Code)): $($r.Output.Trim())") }

    # 2. a hand edit
    $bakEn = Join-Path $scratch 'backup-en.html'
    Copy-FileDoItem -Source $pageEn -Destination $bakEn -Replace -Permanent
    [void](Add-FileDoText -Path $pageEn -Text '<!-- hand edit -->')
    $r = Invoke-Drift
    if ($r.Code -ne 1) { $findings.Add("case 2: a hand-edited page ended with exit $($r.Code), wanted 1") }
    if ($r.Output -notmatch 'differs: en\\index\.html') { $findings.Add("case 2: the edited page is not named as differing: $($r.Output.Trim())") }
    Move-FileDoItem -Source $bakEn -Destination $pageEn -Replace -Permanent

    # 3. a missing page
    $bakRu = Join-Path $scratch 'backup-ru.html'
    Move-FileDoItem -Source $pageRu -Destination $bakRu -Replace -Permanent
    $r = Invoke-Drift
    if ($r.Code -ne 1) { $findings.Add("case 3: a missing page ended with exit $($r.Code), wanted 1") }
    if ($r.Output -notmatch 'missing: ru\\index\.html') { $findings.Add("case 3: the missing page is not named: $($r.Output.Trim())") }
    Move-FileDoItem -Source $bakRu -Destination $pageRu -Replace -Permanent

    # 4. a stale page
    [void](Write-FileDoText -Path $stray -Text '<!doctype html><title>x</title>' -Replace)
    $r = Invoke-Drift
    if ($r.Code -ne 1) { $findings.Add("case 4: a page the generator does not write ended with exit $($r.Code), wanted 1") }
    if ($r.Output -notmatch 'stale: en\\hand-written\.html') { $findings.Add("case 4: the stale page is not named: $($r.Output.Trim())") }
    Remove-FileDoItem -Path $stray -Permanent
}
finally {
    if (Test-FileDoPath -Path $scratch) { Remove-FileDoItem -Path $scratch -Permanent -IgnoreErrors }
}

if ($findings.Count -gt 0) {
    foreach ($f in $findings) { Write-Host "  $f" -ForegroundColor Red }
    Exit-Verdict $check 1 "$($findings.Count) fixture(s) disagreed"
}
[void][IO.Directory]::CreateDirectory((Split-Path $receipt -Parent))
[IO.File]::WriteAllText($receipt, $gateHash)
Exit-Verdict $check 0 '4 cases: a generated corpus passes; a hand edit, a missing page and a stale page are each named'
