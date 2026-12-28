<#
.SYNOPSIS
    Generates the web library's CSS custom properties from the UI kit token file (FMSWIN-0578, stage C-3).

.DESCRIPTION
    The web component library (src/UiKitWeb) draws every colour role, size and spacing value from the
    machine-readable token file the Sza.UiKit package exports (scripts/Export-UiKitTokens.ps1, FMSWIN-0576):
    no value is typed twice, and a token revision regenerates the layer. This script writes:

      src/UiKitWeb/tokens.css  - the --uk-* custom properties: 38 colour roles per theme (dark default,
                                 html[data-theme="light"] and html[data-theme="contrast"] overrides, the
                                 same attribute the catalog kit stylesheet already reads) and every metric
                                 key of both size profiles (compact default, html[data-uk-profile="ordinary"]),
                                 scaled by --uk-scale (default 1).
      src/UiKitWeb/glyphs.css  - the vendored glyph set as CSS masks (.gi-<id>, one single-colour
                                 silhouette each, currentColor), with the right-to-left mirror rule built
                                 from IconMap.RtlMirroredGlyphIds of src/Icons/IconMap.vb.

    The kit version stamp is read from the package file name in the feed folder (Sza.UiKit.<version>.nupkg)
    and written into both headers.

    Usage:
      pwsh -NoProfile -File scripts/Build-UiKitWebTokens.ps1 [-Root <repo>] [-OutDir <folder>]

.PARAMETER Root
    Repository root. Default: the folder holding this script's parent.

.PARAMETER OutDir
    Where the two generated files go. Default: <Root>/src/UiKitWeb. For a drift comparison, point this at
    a scratch folder and compare with the committed copy.

.NOTES
    Exit codes (CHECK-VERDICT): 0 PASS (both files regenerated and shape-valid); 1 FAIL (the token file,
    a glyph or the mirror list is wrong); 2 COULD NOT VERIFY (the token file, the glyph folder, the icon
    map or the package file is missing - a fresh clone holds no feed). The last line is the verdict,
    `Build-UiKitWebTokens: <WORD> (..)`.
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$OutDir = ''
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
$Root = [IO.Path]::GetFullPath($Root).TrimEnd('\', '/')
if (-not $OutDir) { $OutDir = Join-Path $Root 'src/UiKitWeb' }
$OutDir = [IO.Path]::GetFullPath($OutDir)

$tokenFile = Join-Path $Root 'dist/nuget/uikit-tokens.json'
$glyphDir  = Join-Path $Root 'assets/glyphs'
$iconMap   = Join-Path $Root 'src/Icons/IconMap.vb'
$feedDir   = Join-Path $Root 'dist/nuget'

function Fail([int]$code, [string]$why) {
    Write-Host "  $why"
    Write-Host "Build-UiKitWebTokens: $(if ($code -eq 1) {'FAIL'} else {'COULD NOT VERIFY'}) ($why)"
    exit $code
}

$inputPaths = @($tokenFile, $glyphDir, $iconMap)
$inputCheck = Test-FileDoPaths -Path $inputPaths
for ($i = 0; $i -lt $inputPaths.Count; $i++) {
    if (-not $inputCheck.paths[$i].exists) { Fail 2 "missing input: $($inputPaths[$i])" }
}
$nupkg = Get-FileDoFiles -Path $feedDir -Name 'Sza.UiKit.*.nupkg' -Depth 1 -ExcludeHidden |
    Sort-Object { [version]([IO.Path]::GetFileNameWithoutExtension($_.name) -replace '^Sza\.UiKit\.', '') } -Descending | Select-Object -First 1
if (!$nupkg) { Fail 2 "no Sza.UiKit.*.nupkg in $feedDir - cannot stamp the token source version" }
$kitVersion = [IO.Path]::GetFileNameWithoutExtension($nupkg.name) -replace '^Sza\.UiKit\.', ''

# ---------- tokens ----------
$tokens = Read-FileDoText -Path $tokenFile -Encoding 'utf-8' -MaxBytes '8MB' | ConvertFrom-Json
$themeNames = @('light', 'dark', 'contrast')
$profileNames = @('compact', 'ordinary')
foreach ($t in $themeNames) { if (!$tokens.themes.$t) { Fail 1 "token file has no '$t' theme" } }
foreach ($p in $profileNames) { if (!$tokens.profiles.$p) { Fail 1 "token file has no '$p' profile" } }

function Kebab([string]$s) {
    # '.' is not a valid ident code point in a CSS custom property name, so a dotted
    # sub-key (Metric.BorderThickness.Bottom) becomes a dash: --uk-m-border-thickness-bottom.
    ((($s -replace '\.', '-') -creplace '(?<!^)([A-Z])', '-$1') -replace '-{2,}', '-').ToLowerInvariant()
}
function Px([double]$v) { "calc($($v.ToString('G15', [Globalization.CultureInfo]::InvariantCulture))px * var(--uk-scale, 1))" }

$roleSets = @{}
foreach ($t in $themeNames) {
    $roles = $tokens.themes.$t.roles.PSObject.Properties.Name
    if ($roles.Count -lt 1) { Fail 1 "theme '$t' has no roles" }
    $roleSets[$t] = $roles
}
$ref = $roleSets['dark']
foreach ($t in @('light', 'contrast')) {
    $diff = Compare-Object $ref ($roleSets[$t])
    if ($diff) { Fail 1 "theme '$t' role set differs from 'dark': $($diff -join ', ')" }
}

$metricSets = @{}
foreach ($p in $profileNames) {
    $metricSets[$p] = $tokens.profiles.$p.metrics.PSObject.Properties.Name
    if ($metricSets[$p].Count -lt 1) { Fail 1 "profile '$p' has no metrics" }
}
$mdiff = Compare-Object $metricSets['compact'] ($metricSets['ordinary'])
if ($mdiff) { Fail 1 "metric keys differ between the two profiles: $($mdiff -join ', ')" }

$sb = [System.Text.StringBuilder]::new()
[void]$sb.AppendLine('/* GENERATED by scripts/Build-UiKitWebTokens.ps1 - DO NOT EDIT BY HAND (FMSWIN-0578).')
[void]$sb.AppendLine('   Source: dist/nuget/uikit-tokens.json, exported from the Sza.UiKit ' + $kitVersion + ' package')
[void]$sb.AppendLine('   (scripts/Export-UiKitTokens.ps1, FMSWIN-0576). One colour role and one metric custom property')
[void]$sb.AppendLine('   per key; no value is typed twice. Themes ride the hook the catalog kit stylesheet already')
[void]$sb.AppendLine('   reads: dark default, html[data-theme="light"], html[data-theme="contrast"]. Profiles:')
[void]$sb.AppendLine('   compact default, html[data-uk-profile="ordinary"]. --uk-scale multiplies the metrics. */')
[void]$sb.AppendLine()
[void]$sb.AppendLine(':root {')
[void]$sb.AppendLine('  /* dark theme colour roles */')
foreach ($r in $ref) {
    $v = $tokens.themes.dark.roles.$r
    [void]$sb.AppendLine('  --uk-' + (Kebab $r) + ': ' + $v + ';')
}
[void]$sb.AppendLine('  /* compact profile metrics (WPF Thickness arrays keep their source order: left, top, right, bottom) */')
foreach ($m in $metricSets['compact']) {
    $name = ($m -replace '^Metric\.', '')
    $val = $tokens.profiles.compact.metrics.$m
    if ($val -is [System.Array]) {
        $parts = @(); foreach ($e in $val) { $parts += (Px $e) }
        [void]$sb.AppendLine('  --uk-m-' + (Kebab $name) + ': ' + ($parts -join ' ') + ';')
    } else {
        [void]$sb.AppendLine('  --uk-m-' + (Kebab $name) + ': ' + (Px $val) + ';')
    }
}
[void]$sb.AppendLine('}')
[void]$sb.AppendLine()
[void]$sb.AppendLine('html[data-theme="light"] {')
[void]$sb.AppendLine('  /* light theme colour roles */')
foreach ($r in $ref) { [void]$sb.AppendLine('  --uk-' + (Kebab $r) + ': ' + $tokens.themes.light.roles.$r + ';') }
[void]$sb.AppendLine('}')
[void]$sb.AppendLine()
[void]$sb.AppendLine('html[data-theme="contrast"] {')
[void]$sb.AppendLine('  /* high-contrast theme colour roles (optional third value under PAGE-STYLE 3.15; never written to sza-theme) */')
foreach ($r in $ref) { [void]$sb.AppendLine('  --uk-' + (Kebab $r) + ': ' + $tokens.themes.contrast.roles.$r + ';') }
[void]$sb.AppendLine('}')
[void]$sb.AppendLine()
[void]$sb.AppendLine('html[data-uk-profile="ordinary"] {')
[void]$sb.AppendLine('  /* ordinary profile metrics */')
foreach ($m in $metricSets['ordinary']) {
    $name = ($m -replace '^Metric\.', '')
    $val = $tokens.profiles.ordinary.metrics.$m
    if ($val -is [System.Array]) {
        $parts = @(); foreach ($e in $val) { $parts += (Px $e) }
        [void]$sb.AppendLine('  --uk-m-' + (Kebab $name) + ': ' + ($parts -join ' ') + ';')
    } else {
        [void]$sb.AppendLine('  --uk-m-' + (Kebab $name) + ': ' + (Px $val) + ';')
    }
}
[void]$sb.AppendLine('}')
$tokensCss = $sb.ToString()

# ---------- glyphs ----------
$svgFiles = @(Get-FileDoFiles -Path $glyphDir -Name '*.svg' -Depth 1 -ExcludeHidden | Sort-Object name)
if ($svgFiles.Count -lt 1) { Fail 2 "no svg glyphs in $glyphDir" }

$mapText = Read-FileDoText -Path $iconMap -Encoding 'utf-8' -MaxBytes '8MB'
$mapMatch = [regex]::Match($mapText, '(?s)RtlMirroredGlyphIds[^\{]*\{(?<ids>.*?)\}')
if (!$mapMatch.Success) { Fail 1 'cannot read RtlMirroredGlyphIds from IconMap.vb' }
$mirrorAll = [regex]::Matches($mapMatch.Groups['ids'].Value, '"(?<id>[a-z0-9.-]+)"') |
    ForEach-Object { $_.Groups['id'].Value }
if ($mirrorAll.Count -lt 1) { Fail 1 'the RtlMirroredGlyphIds set in IconMap.vb is empty' }
# only the ids the vendored set holds can mirror here; the rest are provisional ICON-SET meanings with no svg
$svgNameSet = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
foreach ($sf in $svgFiles) { [void]$svgNameSet.Add([string]$sf.name) }
$mirrorIds = @($mirrorAll | Where-Object { $svgNameSet.Contains($_ + '.svg') })
$mirrorMissing = @($mirrorAll | Where-Object { $mirrorIds -notcontains $_ })

$gb = [System.Text.StringBuilder]::new()
[void]$gb.AppendLine('/* GENERATED by scripts/Build-UiKitWebTokens.ps1 - DO NOT EDIT BY HAND (FMSWIN-0578).')
[void]$gb.AppendLine('   Source: the vendored glyph set assets/glyphs/*.svg (single-colour 24 x 24 silhouettes,')
[void]$gb.AppendLine('   currentColor via mask), token source Sza.UiKit ' + $kitVersion + '. The right-to-left mirror rule is')
[void]$gb.AppendLine('   read from IconMap.RtlMirroredGlyphIds (src/Icons/IconMap.vb), never typed here. */')
[void]$gb.AppendLine()
[void]$gb.AppendLine('.gi {')
[void]$gb.AppendLine('  display: inline-block;')
[void]$gb.AppendLine('  width: var(--ui-glyph, var(--uk-m-glyph)); height: var(--ui-glyph, var(--uk-m-glyph));')
[void]$gb.AppendLine('  flex: none;')
[void]$gb.AppendLine('  vertical-align: -0.15em;')
[void]$gb.AppendLine('  background-color: currentColor;')
[void]$gb.AppendLine('  -webkit-mask: var(--uk-gi-src, var(--gi)) center / contain no-repeat;')
[void]$gb.AppendLine('  mask: var(--uk-gi-src, var(--gi)) center / contain no-repeat;')
[void]$gb.AppendLine('  forced-color-adjust: none;')
[void]$gb.AppendLine('}')
[void]$gb.AppendLine('.gi-lg { width: var(--uk-m-header-glyph); height: var(--uk-m-header-glyph); }')
[void]$gb.AppendLine()
foreach ($f in $svgFiles) {
    $svg = Read-FileDoText -Path $f.fullPath -Encoding 'utf-8'
    if ($svg -notmatch '<svg') { Fail 1 "not an svg: $($f.fullPath)" }
    $id = [IO.Path]::GetFileNameWithoutExtension($f.name) -replace '\.', '-'
    $enc = [uri]::EscapeDataString($svg.Trim())
    [void]$gb.AppendLine('.gi-' + $id + ' { --uk-gi-src: url("data:image/svg+xml,' + $enc + '"); }')
}
[void]$gb.AppendLine()
$mirrorNote = ($mirrorIds -join ', ')
if ($mirrorMissing.Count) { $mirrorNote += '; no svg in the set, not mirrored here: ' + ($mirrorMissing -join ', ') }
[void]$gb.AppendLine('/* mirrors in right-to-left (IconMap.RtlMirroredGlyphIds): ' + $mirrorNote + ' */')
$mirrorCss = @($mirrorIds | ForEach-Object { '[dir="rtl"] .gi-' + ($_ -replace '\.', '-') })
[void]$gb.AppendLine(($mirrorCss -join ', ') + ' { transform: scaleX(-1); }')
$glyphsCss = $gb.ToString()

New-FileDoDirectory -Path $OutDir | Out-Null
[void](Write-FileDoText -Path (Join-Path $OutDir 'tokens.css') -Text $tokensCss -Replace -Encoding 'utf-8')
[void](Write-FileDoText -Path (Join-Path $OutDir 'glyphs.css') -Text $glyphsCss -Replace -Encoding 'utf-8')

$roleCount = $ref.Count
$metricCount = $metricSets['compact'].Count
Write-Host "  tokens.css: $roleCount roles x $($themeNames.Count) themes, $metricCount metrics x $($profileNames.Count) profiles"
Write-Host "  glyphs.css: $($svgFiles.Count) glyph masks, $($mirrorIds.Count) rtl-mirrored"
Write-Host "Build-UiKitWebTokens: PASS ($roleCount roles x $($themeNames.Count) themes, $metricCount metrics x $($profileNames.Count) profiles, $($svgFiles.Count) glyphs, source Sza.UiKit $kitVersion)"
exit 0
