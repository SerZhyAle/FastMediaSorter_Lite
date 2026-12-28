<#
.SYNOPSIS
    Fast static check ensuring every "Theme.*" resource key referenced in kit and UI sources
    names a role defined by KitPalette (ticket FMSWIN-0609).

.DESCRIPTION
    Parses BaseRoles and DerivedRoles from src/UiKit/Host/KitPalette.vb (the single source of
    truth for "Theme.<role>" and "Theme.<role>.Color" resources built by ThemeResources.Build)
    and scans all .vb and .xaml files under src/UiKit, src/UiKitHost, src/Ui, and
    src/FastMediaSorterCompanion/Ui (excluding bin/ and obj/).

    Checks literal Theme.* keys and flags visible prefix composition in VB and XAML outside
    comments. ThemeResources.Key owns the one allowed role-to-key expression. A standalone
    VB "Theme." prefix can still be used with StartsWith. Matching is case-sensitive (Ordinal),
    matching WPF ResourceDictionary lookup.

.NOTES
    Exit codes (CHECK-VERDICT):
      0 - PASS (every Theme.* resource key matches a KitPalette role or <role>.Color);
      1 - FAIL (unknown, wrong-case or composed Theme.* resource keys found);
      2 - COULD NOT VERIFY (missing/unparseable KitPalette.vb, missing scan folders,
          zero files or zero Theme.* references checked, or script error).
    The last line is `Test-KitThemeKeys: <WORD> (..)`.
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [int]$Limit = 60
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'Test-KitThemeKeys' 2 'the check could not complete'
}

$Root = [IO.Path]::GetFullPath($Root)
Write-Subject 'Test-KitThemeKeys' "Theme.* resource keys against KitPalette roles over kit and UI sources; $(Get-TreeLabel $Root)"

# --- Load KitPalette roles --------------------------------------------------------------------
$palettePath = Join-Path $Root 'src\UiKit\Host\KitPalette.vb'
if (-not (Test-FileDoPath -Path $palettePath -PathType Leaf)) {
    Exit-Verdict 'Test-KitThemeKeys' 2 "KitPalette.vb not found: $palettePath"
}

$paletteText = Read-FileDoText -Path $palettePath -MaxBytes '8MB'
$roles = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($blockName in '_baseRoles', '_derivedRoles') {
    $blockMatch = [regex]::Match($paletteText, "$blockName[\s\S]*?New\s+String\(\)\s*\{([\s\S]*?)\}")
    if (-not $blockMatch.Success) {
        Exit-Verdict 'Test-KitThemeKeys' 2 "could not parse $blockName in $palettePath"
    }
    $countBefore = $roles.Count
    foreach ($rm in [regex]::Matches($blockMatch.Groups[1].Value, '"([A-Za-z0-9_]+)"')) {
        [void]$roles.Add($rm.Groups[1].Value)
    }
    if ($roles.Count -eq $countBefore) {
        Exit-Verdict 'Test-KitThemeKeys' 2 "no role names found in $blockName in $palettePath"
    }
}

$validKeys = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($role in $roles) {
    [void]$validKeys.Add("Theme.$role")
    [void]$validKeys.Add("Theme.$role.Color")
}

# --- Enumerate target files -------------------------------------------------------------------
$scanRoots = @('src/UiKit', 'src/UiKitHost', 'src/Ui', 'src/FastMediaSorterCompanion/Ui')
$scanAbs = @($scanRoots | ForEach-Object { Join-Path $Root $_ })
$scanCheck = (Test-FileDoPaths -Path $scanAbs).paths
$existingRoots = @()
for ($i = 0; $i -lt $scanAbs.Count; $i++) {
    if ($scanCheck[$i].exists -and $scanCheck[$i].kind -eq 'folder') { $existingRoots += $scanAbs[$i] }
}
if ($existingRoots.Count -eq 0) {
    Exit-Verdict 'Test-KitThemeKeys' 2 'none of src/UiKit, src/UiKitHost, src/Ui, or src/FastMediaSorterCompanion/Ui exists'
}

$rootPrefixLen = $Root.TrimEnd('\', '/').Length + 1
$vbFiles = [Collections.Generic.List[object]]::new()
$xamlFiles = [Collections.Generic.List[object]]::new()

foreach ($absRoot in $existingRoots) {
    foreach ($entry in (Get-FileDoFiles -Path $absRoot)) {
        $f = $entry.fullPath
        $rel = $f.Substring($rootPrefixLen).Replace('\', '/')
        if ($rel -match '(?i)(^|/)(bin|obj)/') { continue }
        $ext = [IO.Path]::GetExtension($f)
        if ($ext -ieq '.vb') {
            $vbFiles.Add([pscustomobject]@{ Full = $f; Rel = $rel })
        } elseif ($ext -ieq '.xaml') {
            $xamlFiles.Add([pscustomobject]@{ Full = $f; Rel = $rel })
        }
    }
}

if ($vbFiles.Count -eq 0 -and $xamlFiles.Count -eq 0) {
    Exit-Verdict 'Test-KitThemeKeys' 2 'no .vb or .xaml files found under target kit/UI folders'
}

$vbFiles = @($vbFiles | Sort-Object Rel)
$xamlFiles = @($xamlFiles | Sort-Object Rel)

$rxVbToken = [regex]::new('''[^\r\n]*|(?<![^\s:])(?i:REM)(?=\s|$)[^\r\n]*|(?<interpolated>\$)?"(?<literal>(?:""|[^"\r\n])*)"')
$rxVbConcat = [regex]::new('\G(?:[ \t]+_[ \t]*(?:''[^\r\n]*)?\r?\n)?[ \t]*[&+]')
$rxVbArgument = [regex]::new('\G\s*,')
$rxVbStringCall = [regex]::new('(?i)\bString\.(?<method>Concat|Format)\s*\(\s*$')
$rxRoleKeyMethod = [regex]::new('(?m)^[ \t]*Public Shared Function Key\(role As String\) As String\r?\n[ \t]*Return (?<prefix>"Theme\.") & role[ \t]*\r?\n[ \t]*End Function[ \t]*\r?$')
$rxXamlToken = [regex]::new('<!--[\s\S]*?(?:-->|\z)|(?<keyContext>(?:\{(?:Static|Dynamic)Resource\s+|\b(?:ResourceKey|Prefix)\s*=\s*)["'']?)?(?<![A-Za-z0-9_.])(?<key>Theme\.[A-Za-z0-9_.]*)')
$rxXamlComposition = [regex]::new('\G\s*(?:\{|&amp;|\+)')
$problems = [Collections.Generic.List[string]]::new()
$checkedRefs = 0
$dynamicRefs = 0

$scanPaths = @($vbFiles | ForEach-Object { $_.Full }) + @($xamlFiles | ForEach-Object { $_.Full })
$scanTexts = Read-FileDoTexts -Path $scanPaths -MaxBytes '8MB'

# --- Scan VB files ----------------------------------------------------------------------------
foreach ($item in $vbFiles) {
    $text = $scanTexts[[IO.Path]::GetFullPath($item.Full)]
    if ($text.IndexOf('Theme.', [StringComparison]::Ordinal) -lt 0) { continue }

    $rel = $item.Rel
    $rolePrefixIndex = -1
    if ($rel -ceq 'src/UiKit/Theme/ThemeResources.vb') {
        $roleMethod = $rxRoleKeyMethod.Match($text)
        if ($roleMethod.Success) { $rolePrefixIndex = $roleMethod.Groups['prefix'].Index }
    }

    foreach ($token in $rxVbToken.Matches($text)) {
        $literal = $token.Groups['literal'].Value
        if (-not $literal.StartsWith('Theme.', [StringComparison]::Ordinal)) { continue }
        $end = $token.Index + $token.Length
        $interpolation = $token.Groups['interpolated'].Success -and $literal -match '(?<!\{)(?:\{\{)*\{(?!\{)'
        $concat = $rxVbConcat.IsMatch($text, $end)
        $stringCall = $false
        if ($rxVbArgument.IsMatch($text, $end)) {
            $method = $rxVbStringCall.Match($text.Substring(0, $token.Index)).Groups['method'].Value
            $stringCall = $method -ieq 'Concat' -or ($method -ieq 'Format' -and $literal.Contains('{'))
        }
        if ($concat -or $interpolation -or $stringCall) {
            $checkedRefs++
            if ($token.Index -eq $rolePrefixIndex) { continue }
            $dynamicRefs++
            $ln = 1 + [regex]::Matches($text.Substring(0, $token.Index), '\n').Count
            $problems.Add("${rel}:${ln}: dynamic VB theme resource key starting with '$literal' (use a literal palette key)")
        } elseif ($literal -cne 'Theme.') {
            $checkedRefs++
            $key = $literal.Replace('""', '"')
            if (-not $validKeys.Contains($key)) {
                $ln = 1 + [regex]::Matches($text.Substring(0, $token.Index), '\n').Count
                $problems.Add("${rel}:${ln}: unknown theme resource key `"$key`" (not defined by KitPalette)")
            }
        }
    }
}

# --- Scan XAML files --------------------------------------------------------------------------
foreach ($item in $xamlFiles) {
    $text = $scanTexts[[IO.Path]::GetFullPath($item.Full)]
    if ($text.IndexOf('Theme.', [StringComparison]::Ordinal) -lt 0) { continue }

    $rel = $item.Rel
    foreach ($token in $rxXamlToken.Matches($text)) {
        $keyMatch = $token.Groups['key']
        if (-not $keyMatch.Success) { continue }
        $key = $keyMatch.Value
        $composition = $rxXamlComposition.IsMatch($text, $token.Index + $token.Length)
        if ($key -ceq 'Theme.' -and -not ($composition -or $token.Groups['keyContext'].Success)) { continue }
        $checkedRefs++
        if ($key -ceq 'Theme.' -or $composition) {
            $dynamicRefs++
            $ln = 1 + [regex]::Matches($text.Substring(0, $keyMatch.Index), '\n').Count
            $problems.Add("${rel}:${ln}: dynamic XAML theme resource key starting with '$key' (use a literal palette key)")
        } elseif (-not $validKeys.Contains($key)) {
            $ln = 1 + [regex]::Matches($text.Substring(0, $keyMatch.Index), '\n').Count
            $problems.Add("${rel}:${ln}: unknown XAML theme resource key '$key' (not defined by KitPalette)")
        }
    }
}

$totalFiles = $vbFiles.Count + $xamlFiles.Count
$roleCount = $roles.Count

if ($checkedRefs -eq 0) {
    Exit-Verdict 'Test-KitThemeKeys' 2 'no Theme.* resource references found to verify'
}

if ($problems.Count -gt 0) {
    $shown = 0
    foreach ($p in $problems) {
        if ($shown -ge $Limit) {
            Write-Host "  .. $($problems.Count - $shown) more violation(s)"
            break
        }
        Write-Host "  - $p"
        $shown++
    }
    $summary = "$($problems.Count - $dynamicRefs) unknown theme key(s)"
    if ($dynamicRefs -gt 0) { $summary += ", $dynamicRefs dynamic theme key(s)" }
    Exit-Verdict 'Test-KitThemeKeys' 1 "$summary across $totalFiles files ($checkedRefs references checked against $roleCount palette roles)"
}

Exit-Verdict 'Test-KitThemeKeys' 0 "$totalFiles files scanned, $checkedRefs Theme.* references valid against $roleCount palette roles"
