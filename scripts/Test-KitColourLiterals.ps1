<#
.SYNOPSIS
    Fast static check ensuring no colour literal reaches the kit sources outside the reviewed
    allow-list (ticket FMSWIN-0628, finding F6).

.DESCRIPTION
    Scans every .vb and .xaml file under src/UiKit and src/UiKitHost (excluding bin/ and obj/)
    for colour literals:

      - Color.FromArgb( / Color.FromRgb( / Color.FromScRgb( / Color.FromName( constructors,
        the named System.Drawing.Color members, SystemColors.*, the WPF Colors.* and Brushes.*
        accessors (Brushes.Transparent is excluded - a transparent background is hit-test
        scaffolding, not a colour choice), and hex colour values in XAML attributes.

    The palette tables and the reviewed declared exceptions live in scripts/kit-colour-allow.jsonl,
    one JSON object per line with the exact repo-relative path (forward slashes), the ticket that
    reviewed it and the reason. A malformed, duplicated, out-of-scope or stale entry (a file that
    no longer exists or no longer holds a literal) fails the check, so the list only shrinks.

    -SelfTest proves the scanner can fail: planted literals (a code constructor, a named brush, a
    XAML hex) are reported and the allow-listed clean forms are not, without touching the repository.

.NOTES
    Exit codes (CHECK-VERDICT):
      0 - PASS (no colour literal outside the allow-list, every allow-list record is active);
      1 - FAIL (an unapproved literal, or a defective allow-list record, or a failed self-test);
      2 - COULD NOT VERIFY (missing allow-list, missing kit folders, no files scanned, or script error).
    The last line is `Test-KitColourLiterals: <WORD> (..)`.
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [switch]$SelfTest
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'Test-KitColourLiterals' 2 'the check could not complete'
}

# --- The scanner -------------------------------------------------------------------------------

$rxStripStr = [regex]::new('"(?:""|[^"])*"')
$rxStripCmt = [regex]::new("'.*$|(?<![A-Za-z0-9_])REM(?:\s.*)?$", 'IgnoreCase')
$rxVbLiteral = [regex]::new(
    'Color\.From(?:Argb|Rgb|ScRgb|Name)\s*\(|\bColor\.(?:Black|White|Gray|Gainsboro|Red|Green|Blue|Yellow|Orange|Silver|Transparent|Empty)\b|SystemColors\.|(?<![A-Za-z0-9_.])Colors\.[A-Za-z][A-Za-z0-9]*|Brushes\.(?!Transparent\b)[A-Za-z][A-Za-z0-9]*'
)
$rxXamlLiteral = [regex]::new(
    '#[0-9A-Fa-f]{3}(?![0-9A-Fa-f])|#[0-9A-Fa-f]{4}(?![0-9A-Fa-f])|#[0-9A-Fa-f]{6}(?![0-9A-Fa-f])|#[0-9A-Fa-f]{8}(?![0-9A-Fa-f])|(?:Fill|Background|Foreground|BorderBrush|Stroke|Color|Ink)\s*=\s*"(?:White|Black|Red|Green|Blue|Yellow|Orange|Gray|Silver)"'
)
$rxXamlCmt = [regex]::new('<!--[\s\S]*?(?:-->|\z)')

function Find-VbLiterals {
    param([string]$Text)
    $findings = [Collections.Generic.List[object]]::new()
    $lines = $Text -split "`r?`n"
    for ($idx = 0; $idx -lt $lines.Length; $idx++) {
        $raw = $lines[$idx]
        if ([string]::IsNullOrWhiteSpace($raw)) { continue }
        if ($raw.TrimStart()[0] -eq "'") { continue }
        $code = if ($raw.IndexOf('"') -ge 0) { $rxStripStr.Replace($raw, '""') } else { $raw }
        if ($code.IndexOf("'") -ge 0 -or $code.IndexOf('REM', [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            $code = $rxStripCmt.Replace($code, '')
        }
        foreach ($m in $rxVbLiteral.Matches($code)) {
            $findings.Add([pscustomobject]@{ Line = $idx + 1; Match = $m.Value })
        }
    }
    return $findings
}

function Find-XamlLiterals {
    param([string]$Text)
    $findings = [Collections.Generic.List[object]]::new()
    $code = $rxXamlCmt.Replace($Text, '')
    foreach ($m in $rxXamlLiteral.Matches($code)) {
        $ln = 1 + [regex]::Matches($code.Substring(0, $m.Index), "`n").Count
        $findings.Add([pscustomobject]@{ Line = $ln; Match = $m.Value })
    }
    return $findings
}

# --- Self-test ---------------------------------------------------------------------------------

if ($SelfTest) {
    Write-Subject 'Test-KitColourLiterals' 'self-test of the scanner over planted sources'
    $plantedVb = @(
        'Private Sub PaintSomething()',
        "    control.BackColor = Color.FromArgb(3, 3, 3)",
        "    Dim pen As New Pen(Brushes.SteelBlue, 1.0)",
        "    host.Background = Brushes.Transparent ' hit-test scaffolding, not a colour",
        'End Sub'
    ) -join "`r`n"
    $plantedXaml = '<Border Background="#FF0000" />'
    $cleanVb = @(
        'Private Sub PaintSomething()',
        "    frame.SetResourceReference(Border.BackgroundProperty, ""Theme.SurfaceSunken"")",
        "    ' a comment naming Brushes.Black paints nothing",
        'End Sub'
    ) -join "`r`n"
    $cleanXaml = '<Border Background="{DynamicResource Theme.SurfaceRaised}" />'

    $vbFindings = @(Find-VbLiterals $plantedVb)
    $xamlFindings = @(Find-XamlLiterals $plantedXaml)
    $cleanVbFindings = @(Find-VbLiterals $cleanVb)
    $cleanXamlFindings = @(Find-XamlLiterals $cleanXaml)
    $problems = [Collections.Generic.List[string]]::new()
    if ($vbFindings.Count -ne 2) { $problems.Add("expected 2 planted VB literals, found $($vbFindings.Count)") }
    if ($xamlFindings.Count -ne 1) { $problems.Add("expected 1 planted XAML literal, found $($xamlFindings.Count)") }
    if ($cleanVbFindings.Count -ne 0) { $problems.Add("expected 0 findings in the clean VB body, found $($cleanVbFindings.Count)") }
    if ($cleanXamlFindings.Count -ne 0) { $problems.Add("expected 0 findings in the clean XAML body, found $($cleanXamlFindings.Count)") }
    if ($problems.Count -gt 0) {
        Exit-Verdict 'Test-KitColourLiterals' 1 ($problems -join '; ')
    }
    Exit-Verdict 'Test-KitColourLiterals' 0 'self-test: the planted literals are reported and the clean bodies are not'
}

# --- The allow-list ----------------------------------------------------------------------------

$Root = [IO.Path]::GetFullPath($Root)
Write-Subject 'Test-KitColourLiterals' "colour literals in the kit sources against the reviewed allow-list; $(Get-TreeLabel $Root)"

$allowPath = Join-Path $PSScriptRoot 'kit-colour-allow.jsonl'
if (-not (Test-FileDoPath -Path $allowPath -PathType Leaf)) {
    Exit-Verdict 'Test-KitColourLiterals' 2 "allow-list not found: $allowPath"
}

$allowed = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$allowEntries = @()
$lineNo = 0
foreach ($line in (Read-FileDoLines -Path $allowPath)) {
    $lineNo++
    if ([string]::IsNullOrWhiteSpace($line)) { continue }
    try {
        $entry = $line | ConvertFrom-Json
    } catch {
        Exit-Verdict 'Test-KitColourLiterals' 1 "allow-list line ${lineNo} is not JSON: $($_.Exception.Message)"
    }
    if (-not $entry.path -or -not $entry.ticket -or -not $entry.reason) {
        Exit-Verdict 'Test-KitColourLiterals' 1 "allow-list line ${lineNo} needs path, ticket and reason"
    }
    if ($entry.path -notmatch '^src/(UiKit|UiKitHost)/') {
        Exit-Verdict 'Test-KitColourLiterals' 1 "allow-list line ${lineNo} is outside the scanned folders: $($entry.path)"
    }
    if (-not $allowed.Add($entry.path)) {
        Exit-Verdict 'Test-KitColourLiterals' 1 "allow-list holds a duplicate entry for $($entry.path)"
    }
    $allowEntries += $entry
}

# --- Enumerate the kit sources -----------------------------------------------------------------

$scanRoots = @('src/UiKit', 'src/UiKitHost')
$existingRoots = @()
foreach ($sr in $scanRoots) {
    $abs = Join-Path $Root $sr
    if (Test-FileDoPath -Path $abs -PathType Container) { $existingRoots += $abs }
}
if ($existingRoots.Count -eq 0) {
    Exit-Verdict 'Test-KitColourLiterals' 2 'neither src/UiKit nor src/UiKitHost exists'
}

$rootPrefixLen = $Root.TrimEnd('\', '/').Length + 1
$kitFiles = [Collections.Generic.List[object]]::new()
foreach ($absRoot in $existingRoots) {
    foreach ($entry in (Get-FileDoFiles -Path $absRoot)) {
        $f = $entry.fullPath
        $rel = $f.Substring($rootPrefixLen).Replace('\', '/')
        if ($rel -match '(?i)(^|/)(bin|obj)/') { continue }
        $ext = [IO.Path]::GetExtension($f)
        if ($ext -ieq '.vb' -or $ext -ieq '.xaml') {
            $kitFiles.Add([pscustomobject]@{ Full = $f; Rel = $rel })
        }
    }
}
if ($kitFiles.Count -eq 0) {
    Exit-Verdict 'Test-KitColourLiterals' 2 'no .vb or .xaml files found under the kit folders'
}

# --- Scan and report ---------------------------------------------------------------------------

$problems = [Collections.Generic.List[string]]::new()
$findingsTotal = 0
$allowedHits = 0

$scannedHoldsLiteral = @{}
$colourPaths = @($kitFiles | ForEach-Object { $_.Full }) + @($allowEntries | ForEach-Object { Join-Path $Root ($_.path.Replace('/', '\')) })
$colourTexts = Read-FileDoTexts -Path $colourPaths -MaxBytes '8MB' -AllowMissing
foreach ($item in ($kitFiles | Sort-Object Rel)) {
    $text = $colourTexts[[IO.Path]::GetFullPath($item.Full)]
    $isXaml = [IO.Path]::GetExtension($item.Full) -ieq '.xaml'
    $findings = if ($isXaml) { @(Find-XamlLiterals $text) } else { @(Find-VbLiterals $text) }
    $scannedHoldsLiteral[$item.Rel] = ($findings.Count -gt 0)
    if ($findings.Count -eq 0) { continue }
    if ($allowed.Contains($item.Rel)) {
        $allowedHits++
        continue
    }
    foreach ($f in $findings) {
        $problems.Add("$($item.Rel):$($f.Line)  $($f.Match)")
    }
    $findingsTotal += $findings.Count
}

# A stale allow-list entry (its file is gone or no longer holds a literal) fails, so the list only shrinks.
foreach ($entry in $allowEntries) {
    if ($scannedHoldsLiteral.ContainsKey($entry.path)) {
        if (-not $scannedHoldsLiteral[$entry.path]) {
            $problems.Add("stale allow-list entry: $($entry.path) holds no colour literal any more")
        }
        continue
    }
    $abs = [IO.Path]::GetFullPath((Join-Path $Root ($entry.path.Replace('/', '\'))))
    if (-not $colourTexts.ContainsKey($abs)) {
        $problems.Add("stale allow-list entry: $($entry.path) does not exist")
        continue
    }
    $text = $colourTexts[$abs]
    $holds = if ([IO.Path]::GetExtension($abs) -ieq '.xaml') { @(Find-XamlLiterals $text).Count -gt 0 } else { @(Find-VbLiterals $text).Count -gt 0 }
    if (-not $holds) {
        $problems.Add("stale allow-list entry: $($entry.path) holds no colour literal any more")
    }
}

if ($problems.Count -gt 0) {
    $shown = ($problems | Select-Object -First 40) -join "`n  "
    Exit-Verdict 'Test-KitColourLiterals' 1 "colour literals outside the allow-list ($($problems.Count)):`n  $shown"
}

Exit-Verdict 'Test-KitColourLiterals' 0 "$($kitFiles.Count) kit sources scanned, $allowedHits allow-listed files hold literals, no unapproved colour literal"
