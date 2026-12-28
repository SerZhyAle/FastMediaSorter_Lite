<#
.SYNOPSIS
    Local-file smoke check of the Sza.UiKit.Web drop-in assets and interactions (FMSWIN-0578, stage C-3).

.DESCRIPTION
    Exercises the actual deliverable of src/UiKitWeb the way a consumer with no build step, no Node
    and no network uses it, and proves the library's own done criteria:

      1. the drop-in assets exist (three stylesheets, two entry points, gallery, coverage, stamps);
      2. zero external URLs in the drop-in assets (svg XML namespaces inside data URIs are not
         network requests and are excluded), zero module-only constructs in the classic entry -
         the file:// path needs no module loading and no fetch;
      3. zero hand-typed colour or metric values in the component layer: no hex colour and no
         literal px outside the generated files - every value comes from tokens.css;
      4. the coverage table lists all 54 inventory rows exactly once, and the gallery shows all 54;
      5. the generated files match a fresh regeneration (no drift: the generator is the only writer);
      6. the real gallery runs from a file:// path in headless Edge with external name resolution
         neutralized (--host-resolver-rules mapping every host to this machine, nothing listening),
         and the in-page self-test passes: theme hook, locale hook with RTL, string table, the
         disclosure, and the clipboard fallback chain down to the worded manual selection.

.PARAMETER Root
    Repository root. Default: the folder holding this script's parent.

.PARAMETER SkipBrowser
    Skip the headless-Edge run (static checks only). Reported as skipped on the verdict line, never
    counted as a pass of the browser step.

.NOTES
    Exit codes (CHECK-VERDICT): 0 PASS; 1 FAIL (a defect in the library or a drift); 2 COULD NOT
    VERIFY (the library folder, the token file or Edge is missing). The last line is the verdict,
    `Test-UiKitWeb: <WORD> (..)`.
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [switch]$SkipBrowser
)
$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
$Root = [IO.Path]::GetFullPath($Root).TrimEnd('\', '/')
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

$lib = Join-Path $Root 'src/UiKitWeb'
$sw = [Diagnostics.Stopwatch]::StartNew()
Write-Subject 'Test-UiKitWeb' "the web library in src/UiKitWeb; $(Get-TreeLabel $Root)"

function Fail([string]$why) { Exit-Verdict 'Test-UiKitWeb' 1 $why }
function Cannot([string]$why) { Exit-Verdict 'Test-UiKitWeb' 2 $why }

# ---------- 1. the drop-in assets exist ----------
$assets = @('tokens.css', 'glyphs.css', 'sza-uikit.css', 'sza-uikit.js', 'sza-uikit.mjs',
            'gallery.html', 'COVERAGE.md', 'README.md', 'VERSION.json', 'LICENSE.txt')
$assetPaths = @($assets | ForEach-Object { Join-Path $lib $_ })
$assetCheck = (Test-FileDoPaths -Path $assetPaths).paths
for ($i = 0; $i -lt $assets.Count; $i++) {
    if (-not ($assetCheck[$i].exists -and $assetCheck[$i].kind -eq 'file')) { Cannot "missing asset: $($assets[$i])" }
}

# ---------- 2. offline purity: no external URL, no module-only construct on the classic path ----------
$bodyCache = @{}
function Get-Body([string]$name) {
    if (-not $bodyCache.ContainsKey($name)) { $bodyCache[$name] = Read-FileDoText -Path (Join-Path $lib $name) -MaxBytes '8MB' }
    return $bodyCache[$name]
}
function Strip-DataUris([string]$text) { return ($text -replace 'data:image/svg\+xml,[^")]+', '') }
$offlineTargets = @('tokens.css', 'glyphs.css', 'sza-uikit.css', 'sza-uikit.js', 'sza-uikit.mjs')
foreach ($a in $offlineTargets) {
    $body = Strip-DataUris (Get-Body $a)
    if ($body -match 'https?://') { Fail "external URL in $a" }
    # the classic path is sza-uikit.js; the .mjs is the module entry and may import/export
    if ($a -ne 'sza-uikit.mjs' -and $body -match '(?m)^\s*(import|export)\s') { Fail "module-only construct in $a (the file:// path must stay classic)" }
}

# ---------- 2b. PAGE-STYLE 3.15 item 2 & 5 checks (additive CSS, no sza-theme/localStorage write) ----------
$glyphsCss = Get-Body 'glyphs.css'
if ($glyphsCss -notmatch 'var\(--uk-gi-src,\s*var\(--gi\)\)') { Fail 'glyphs.css .gi lacks var(--gi) fallback for sza-kit.css (PAGE-STYLE 3.15 item 2)' }
$layerCss = Get-Body 'sza-uikit.css'
if ($layerCss -match '(?m)^:focus-visible\b') { Fail 'sza-uikit.css has unscoped :focus-visible overriding sza-kit.css (PAGE-STYLE 3.15 item 2)' }
$versionObj = (Get-Body 'VERSION.json') | ConvertFrom-Json
if ($versionObj.governingContract -ne 'PAGE-STYLE 3.15' -or $null -ne $versionObj.PSObject.Properties['proposal']) {
    Fail 'VERSION.json must name governingContract "PAGE-STYLE 3.15" without a proposal field'
}
foreach ($jsName in @('sza-uikit.js', 'sza-uikit.mjs', 'gallery.html')) {
    $jsText = Get-Body $jsName
    $jsNoComments = ($jsText -replace '(?s)/\*.*?\*/', '') -replace '//[^\r\n]*', ''
    if ($jsNoComments -match '\blocalStorage\b|sza-theme') { Fail "$jsName references localStorage or sza-theme outside comments (PAGE-STYLE 3.15 item 5)" }
}

# ---------- 3. no hand-typed colour or metric value in the component layer ----------
$layer = Get-Body 'sza-uikit.css'
if ($layer -match '#[0-9a-fA-F]{3,8}\b') { Fail 'hand-typed colour literal in sza-uikit.css (criterion 2: roles come from tokens.css)' }
if ($layer -match '[0-9]px') { Fail 'hand-typed px value in sza-uikit.css (criterion 2: metrics come from tokens.css)' }

# ---------- 4. all 54 inventory rows covered once, and shown in the gallery ----------
$coverage = Get-Body 'COVERAGE.md'
$gallery = Get-Body 'gallery.html'
for ($i = 1; $i -le 54; $i++) {
    $id = 'UI-{0:D2}' -f $i
    $n = [regex]::Matches($coverage, "\| $id \|").Count
    if ($n -ne 1) { Fail "$id appears $n times in COVERAGE.md (expected exactly 1)" }
    if ($gallery -notmatch ('id="' + $id + '"')) { Fail "$id has no gallery section" }
}
if ($gallery -notmatch 'sza-uikit\.js') { Fail 'the gallery does not use the classic entry' }
# Full device width (canon site rule, PAGE-STYLE 1.3): a numeric length cap on the page is a defect;
# max-width:100% on an img is overflow containment (the reference kit ships img{max-width:100%} itself),
# and a var() reference is a component metric from tokens.css - neither caps the page column.
if ($gallery -match 'max-width:\s*(?!100%)[0-9]') { Fail 'the gallery caps its own max-width (canon site rule: full device width)' }

# ---------- 5. the generated files match a fresh regeneration ----------
$tokenFile = Join-Path $Root 'dist/nuget/uikit-tokens.json'
if (!(Test-FileDoPath -Path $tokenFile -PathType Leaf)) { Cannot 'no token file in dist/nuget (a fresh clone holds no feed)' }
$genDir = Join-Path $Root 'temp/FMSWIN-0578/token-check'
& (Join-Path $PSScriptRoot 'Build-UiKitWebTokens.ps1') -Root $Root -OutDir $genDir | Out-Null
if ($LASTEXITCODE -ne 0) { Fail 'the token generator failed (see its own verdict line)' }
foreach ($f in @('tokens.css', 'glyphs.css')) {
    $freshHash = Get-FileDoSha256 -Path (Join-Path $genDir $f)
    $keptHash = Get-FileDoSha256 -Path (Join-Path $lib $f)
    if ($freshHash -ne $keptHash) { Fail "$f drifted from a fresh regeneration" }
}

# ---------- 6. the local-file smoke run in headless Edge, network neutralized ----------
if ($SkipBrowser) {
    $sw.Stop()
    Exit-Verdict 'Test-UiKitWeb' 0 "static checks PASS in $([int]$sw.Elapsed.TotalMilliseconds) ms; browser run SKIPPED by the caller"
}
$edges = @(
    "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe",
    "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
    "$env:LOCALAPPDATA\Microsoft\Edge\Application\msedge.exe"
) | Where-Object { $_ -and (Test-FileDoPath -Path $_ -PathType Leaf) } | Select-Object -First 1
if (!$edges) { Cannot 'no Edge found for the headless local-file run' }

$url = 'file:///' + ($lib -replace '\\', '/').TrimStart('/') + '/gallery.html?smoke=1'
$profile = Join-Path $Root 'temp/FMSWIN-0578/edge-profile'
$outDom = Join-Path $Root 'temp/FMSWIN-0578/gallery-dom.html'
$args = @(
    '--headless', '--disable-gpu', '--no-first-run', '--no-default-browser-check',
    "--user-data-dir=$profile",
    '--host-resolver-rules=MAP * 127.0.0.1',
    '--virtual-time-budget=8000',
    "--dump-dom", $url
)
$dom = & $edges @args 2>$null | Out-String
[void](Write-FileDoText -Path $outDom -Text $dom -Replace -Encoding 'utf-8')
$sw.Stop()
if ($dom -notmatch 'UiKitWebSmoke: PASS \(\d+/\d+\)') {
    $line = ''
    $m = [regex]::Match($dom, 'UiKitWebSmoke: [^<\n]+')
    if ($m.Success) { $line = $m.Value }
    Fail ("the local-file smoke run did not pass ($line); DOM kept at temp/FMSWIN-0578/gallery-dom.html")
}
Exit-Verdict 'Test-UiKitWeb' 0 "offline drop-in clean, 54/54 rows covered and shown, tokens regenerated byte-equal, local-file smoke PASS in $([int]$sw.Elapsed.TotalMilliseconds) ms"
