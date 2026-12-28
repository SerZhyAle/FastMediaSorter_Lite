<#
.SYNOPSIS
    List the third-party origins every published page contacts and hold them against the declaration
    and the privacy disclosure, in both directions, offline (ticket 153, SITE-EXPERIENCE rule 14).

.DESCRIPTION
    scripts/site-origins.json declares each origin (host, what loads it, what it receives, which pages
    contact it). Judged over the current files on disk, no network:

      1  the declaration parses and every record has its fields;
      2  every published page (the root *.html, lang/*/*.html, docs/*.html - the pages of scripts/site-served.json;
         assets/help/ is the programs' embedded offline help, not served) is
         scanned for what it CONTACTS: a stylesheet / preconnect / preload / icon link, a script,
         image, frame, source, video, audio, embed or object address, a fetch or XHR address, an
         @import or url() - in the page itself and in the local stylesheets and scripts it loads.
         A navigation link (<a href>), a canonical or alternate link, a schema.org or XML namespace
         is not a contact. Comments are dropped first;
      3  every contacted host that is not this site's own is declared (a new origin cannot arrive
         without a line here), and no contacted host is on the declaration's "forbidden" list
         (an analytics, tag-manager or advertising origin);
      4  every declared host is contacted by at least one page, and the set of pages that contact it
         is exactly the set the declaration names (a stale or too-wide declaration fails);
      5  each language page of the privacy policy (docs/privacy.html, lang/ru/privacy.html, lang/uk/privacy.html)
         names every declared host and loads no outside address itself;
      6  every locale of scripts/trust-copy.json carries an "origins" paragraph that names every host.

    Ends in the shared one-line verdict (CHECK-VERDICT): exit 0 PASS / 1 FAIL / 2 COULD NOT VERIFY.

.PARAMETER Root
    The tree to judge (default: this repository). The fixture self-test points it at a tiny tree.

.PARAMETER Declaration
    The declaration (default: scripts/site-origins.json under -Root).
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$Declaration = ''
)
$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'Test-SiteOrigins' 2 'the check could not complete' }
$Root = [IO.Path]::GetFullPath($Root)
if (-not $Declaration) { $Declaration = Join-Path $Root 'scripts/site-origins.json' }
Write-Subject 'Test-SiteOrigins' "the third-party origins of the published pages against their declaration and disclosure; $(Get-TreeLabel $Root)"

$SiteDir = 'site'
$SiteRoot = Join-Path $Root $SiteDir
$OwnHosts = @('serzhyale.github.io')   # the site itself; keep in step with SitePages.SiteRoot
# one page per core language (ticket L0207 F1/F10/F16), rendered by scripts/Build-SitePages.ps1 from scripts/site-pages/
$PrivacyPages = 'docs/privacy.html', 'lang/ru/privacy.html', 'lang/uk/privacy.html'
$TrustCopy = Join-Path $Root 'scripts/trust-copy.json'

function SiteDiskPath([string]$servedRel) {
    $norm = $servedRel.Replace('\', '/').TrimStart('/')
    if ($norm -match '^(docs|assets)(/|$)') { return Join-Path $Root ($norm -replace '/', [IO.Path]::DirectorySeparatorChar) }
    return Join-Path $SiteRoot ($norm -replace '/', [IO.Path]::DirectorySeparatorChar)
}

$requiredInputs = @($Declaration, $TrustCopy) + @($PrivacyPages | ForEach-Object { SiteDiskPath $_ })
$inputCheck = (Test-FileDoPaths -Path $requiredInputs).paths
for ($i = 0; $i -lt $requiredInputs.Count; $i++) {
    if (-not $inputCheck[$i].exists) { Exit-Verdict 'Test-SiteOrigins' 2 "missing input: $($requiredInputs[$i])" }
}

$problems = [Collections.Generic.List[string]]::new()
function Problem([string]$message) { $problems.Add($message) }

$utf8Cache = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::OrdinalIgnoreCase)
function Warm-Utf8Cache([string[]]$paths) {
    $missing = [Collections.Generic.List[string]]::new()
    $seenWarm = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($p in $paths) {
        if ([string]::IsNullOrWhiteSpace($p)) { continue }
        $fp = [IO.Path]::GetFullPath($p)
        if (-not $utf8Cache.ContainsKey($fp) -and $seenWarm.Add($fp)) { $missing.Add($fp) }
    }
    if ($missing.Count -eq 0) { return }
    $loaded = Read-FileDoTexts -Path $missing.ToArray() -Encoding 'utf-8' -MaxBytes '8MB'
    foreach ($kv in $loaded.GetEnumerator()) { $utf8Cache[$kv.Key] = $kv.Value }
}
function Read-Utf8([string]$path) {
    $fp = [IO.Path]::GetFullPath($path)
    if (-not $utf8Cache.ContainsKey($fp)) { $utf8Cache[$fp] = Read-FileDoText -Path $fp -Encoding 'utf-8' -MaxBytes '8MB' }
    return $utf8Cache[$fp]
}

# --- 1: the declaration ---------------------------------------------------------------------------
$decl = Read-Utf8 $Declaration | ConvertFrom-Json
$declared = [ordered]@{}
foreach ($o in @($decl.origins)) {
    foreach ($field in 'host', 'via', 'purpose', 'receives', 'pages') {
        if (-not $o.$field) { Problem "declaration: an origin record lacks '$field' ($($o.host))" }
    }
    $h = ([string]$o.host).ToLowerInvariant()
    if (-not $h) { continue }
    if ($declared.Contains($h)) { Problem "declaration: $h is declared twice"; continue }
    $declared[$h] = $o
}
$forbidden = @($decl.forbidden | ForEach-Object { ([string]$_).ToLowerInvariant() })

# --- 2: what every published page contacts --------------------------------------------------------
$pages = [Collections.Generic.List[string]]::new()
function Add-Pages([string]$diskBase, [string]$servedPrefix, [switch]$Recurse) {
    if (-not (Test-FileDoPath -Path $diskBase -PathType Container)) { return }
    $depth = if ($Recurse) { 0 } else { 1 }
    $files = @(Get-FileDoFiles -Path $diskBase -Name '*.html' -Depth $depth)
    foreach ($f in $files) {
        $sub = $f.fullPath.Substring($diskBase.Length).TrimStart('\', '/') -replace '\\', '/'
        $rel = if ($servedPrefix) { "$servedPrefix/$sub" } else { $sub }
        $pages.Add($rel)
    }
}
Add-Pages $SiteRoot ''
Add-Pages (Join-Path $SiteRoot 'lang') 'lang' -Recurse
Add-Pages (Join-Path $Root 'docs') 'docs'
$pages = [Collections.Generic.List[string]]@($pages | Sort-Object -Unique)
if ($pages.Count -eq 0) { Exit-Verdict 'Test-SiteOrigins' 2 'no published page found under site/ or docs/' }

function Strip-Comments([string]$text, [bool]$html) {
    $text = [regex]::Replace($text, '(?s)/\*.*?\*/', ' ')
    if ($html) { $text = [regex]::Replace($text, '(?s)<!--.*?-->', ' ') }
    return $text
}

$HostPattern = '(?i)(?:https?:)?//([a-z0-9][a-z0-9.-]*[a-z0-9])(?::\d+)?(?=[/"''\s)?#]|$)'
function Get-Hosts([string]$fragment) {
    foreach ($m in [regex]::Matches($fragment, $HostPattern)) { $m.Groups[1].Value.ToLowerInvariant() }
}

# The contact sites of a text. $html: also read the element attributes. Returns host names.
function Get-Contacts([string]$text, [bool]$html) {
    $text = Strip-Comments $text $html
    $found = [Collections.Generic.List[string]]::new()
    if ($html) {
        foreach ($tag in [regex]::Matches($text, '(?is)<(link|script|img|iframe|source|video|audio|embed|object|track|input)\b[^>]*>')) {
            $name = $tag.Groups[1].Value.ToLowerInvariant()
            $markup = $tag.Value
            if ($name -eq 'link') {
                $rel = [regex]::Match($markup, '(?i)\brel\s*=\s*["'']?([^"''>]+)')
                if ($rel.Success -and $rel.Groups[1].Value -notmatch '(?i)stylesheet|preconnect|dns-prefetch|preload|prefetch|modulepreload|icon|manifest') { continue }
                foreach ($a in [regex]::Matches($markup, '(?i)\b(?:href|imagesrcset)\s*=\s*["'']([^"'']*)["'']')) { foreach ($h in Get-Hosts $a.Groups[1].Value) { $found.Add($h) } }
            } else {
                foreach ($a in [regex]::Matches($markup, '(?i)\b(?:src|srcset|data|poster)\s*=\s*["'']([^"'']*)["'']')) { foreach ($h in Get-Hosts $a.Groups[1].Value) { $found.Add($h) } }
            }
        }
    }
    # script and style code, whether inline or in a file: fetch / XHR / import / url() with an address
    foreach ($m in [regex]::Matches($text, '(?is)\bfetch\s*\(\s*[''"`]([^''"`]+)')) { foreach ($h in Get-Hosts $m.Groups[1].Value) { $found.Add($h) } }
    foreach ($m in [regex]::Matches($text, '(?is)\.open\s*\(\s*[''"][A-Za-z]+[''"]\s*,\s*[''"`]([^''"`]+)')) { foreach ($h in Get-Hosts $m.Groups[1].Value) { $found.Add($h) } }
    foreach ($m in [regex]::Matches($text, '(?is)\bnew\s+(?:WebSocket|EventSource)\s*\(\s*[''"`]([^''"`]+)')) { foreach ($h in Get-Hosts $m.Groups[1].Value) { $found.Add($h) } }
    foreach ($m in [regex]::Matches($text, '(?is)@import\s+(?:url\()?\s*[''"]?([^''")\s;]+)')) { foreach ($h in Get-Hosts $m.Groups[1].Value) { $found.Add($h) } }
    foreach ($m in [regex]::Matches($text, '(?is)\burl\(\s*[''"]?([^''")\s]+)')) { foreach ($h in Get-Hosts $m.Groups[1].Value) { $found.Add($h) } }
    foreach ($m in [regex]::Matches($text, '(?is)\bimport\s*\(\s*[''"]([^''"]+)')) { foreach ($h in Get-Hosts $m.Groups[1].Value) { $found.Add($h) } }
    return $found
}

# page -> set of contacted hosts (own site excluded); the page's local stylesheets and scripts count
$virtualRoot = Join-Path $Root '__served__'
$virtualRootPrefix = $virtualRoot + [IO.Path]::DirectorySeparatorChar
$assetExistsCache = [Collections.Generic.Dictionary[string, bool]]::new([StringComparer]::OrdinalIgnoreCase)
$contacts = [ordered]@{}
Warm-Utf8Cache @($pages | ForEach-Object { SiteDiskPath $_ })
foreach ($rel in $pages) {
    $full = SiteDiskPath $rel
    $raw = Read-Utf8 $full
    $hosts = [Collections.Generic.HashSet[string]]::new()
    foreach ($h in Get-Contacts $raw $true) { [void]$hosts.Add($h) }
    $vDir = Split-Path (Join-Path $virtualRoot $rel) -Parent
    foreach ($m in [regex]::Matches((Strip-Comments $raw $true), '(?is)<(?:link[^>]*\bhref|script[^>]*\bsrc)\s*=\s*["'']([^"'':?#]+\.(?:css|js))(?:[?#][^"'']*)?["'']')) {
        $target = $m.Groups[1].Value
        if ($target -match '^(?:[a-z][a-z0-9+.-]*:)?//') { continue }
        $vCand = if ($target.StartsWith('/')) { Join-Path $virtualRoot $target.TrimStart('/') } else { Join-Path $vDir $target }
        $vCand = [IO.Path]::GetFullPath($vCand)
        if (-not $vCand.StartsWith($virtualRootPrefix, [StringComparison]::OrdinalIgnoreCase)) { continue }
        $servedTarget = [IO.Path]::GetRelativePath($virtualRoot, $vCand).Replace('\', '/')
        $path = SiteDiskPath $servedTarget
        $fpAsset = [IO.Path]::GetFullPath($path)
        if (-not $assetExistsCache.ContainsKey($fpAsset)) {
            $assetExistsCache[$fpAsset] = Test-FileDoPath -Path $fpAsset -PathType Leaf
        }
        if ($assetExistsCache[$fpAsset]) {
            foreach ($h in Get-Contacts (Read-Utf8 $path) $false) { [void]$hosts.Add($h) }
        }
    }
    foreach ($own in $OwnHosts) { [void]$hosts.Remove($own) }
    $contacts[$rel] = $hosts
}

# --- 3 and 4: both directions ---------------------------------------------------------------------
$byHost = @{}
foreach ($rel in $contacts.Keys) {
    foreach ($h in $contacts[$rel]) {
        if (-not $byHost.ContainsKey($h)) { $byHost[$h] = [Collections.Generic.List[string]]::new() }
        $byHost[$h].Add($rel)
    }
}
foreach ($h in ($byHost.Keys | Sort-Object)) {
    if (-not $declared.Contains($h)) {
        Problem "$h is contacted by $($byHost[$h].Count) page(s) ($($byHost[$h][0])$(if ($byHost[$h].Count -gt 1) { ', ..' })) and is not declared in scripts/site-origins.json"
    }
    foreach ($bad in $forbidden) {
        if ($h.Contains($bad)) { Problem "$h is an analytics, tag-manager or advertising origin ('$bad') and is contacted by $($byHost[$h][0])" }
    }
}
foreach ($h in $declared.Keys) {
    $o = $declared[$h]
    $expected = [Collections.Generic.List[string]]::new()
    foreach ($rel in $pages) {
        $in = $false
        foreach ($pat in @($o.pages)) { if ($rel -like $pat) { $in = $true; break } }
        if ($in) { foreach ($pat in @($o.except)) { if ($pat -and $rel -like $pat) { $in = $false; break } } }
        if ($in) { $expected.Add($rel) }
    }
    $actual = if ($byHost.ContainsKey($h)) { @($byHost[$h]) } else { @() }
    if ($actual.Count -eq 0) { Problem "$h is declared and no published page contacts it (a stale declaration)"; continue }
    $missing = @($expected | Where-Object { $actual -notcontains $_ })
    $extra = @($actual | Where-Object { $expected -notcontains $_ })
    if ($missing.Count) { Problem "$h is declared for $($missing.Count) page(s) that do not contact it: $((($missing | Select-Object -First 3) -join ', '))$(if ($missing.Count -gt 3) { ', ..' })" }
    if ($extra.Count) { Problem "$h is contacted by $($extra.Count) page(s) the declaration does not cover: $((($extra | Select-Object -First 3) -join ', '))$(if ($extra.Count -gt 3) { ', ..' })" }
}

# --- 5: each language page of the privacy policy names each host ---------------------------------
foreach ($page in $PrivacyPages) {
    $privacy = Read-Utf8 (SiteDiskPath $page)
    $m = [regex]::Match($privacy, '(?s)<main\b.*?</main>')
    if (-not $m.Success) { Problem "$page has no <main>"; continue }
    foreach ($h in $declared.Keys) {
        if (-not $m.Value.ToLowerInvariant().Contains($h)) { Problem "$page does not name $h" }
    }
    foreach ($load in [regex]::Matches($privacy, '(?i)<(?:link|script|img|iframe)\b[^>]*(?:href|src)\s*=\s*["'']https?://(?!serzhyale\.github\.io)[^"'']+')) {
        Problem "$page itself loads an outside address: $($load.Value)"
    }
}

# --- 6: every locale of the trust copy names each host --------------------------------------------
$trust = Read-Utf8 $TrustCopy | ConvertFrom-Json
$localeCount = 0
foreach ($p in $trust.PSObject.Properties) {
    if ($p.Name.StartsWith('_')) { continue }
    $localeCount++
    $text = [string]$p.Value.origins
    if ([string]::IsNullOrWhiteSpace($text)) { Problem "trust-copy.json: locale '$($p.Name)' has no 'origins' paragraph"; continue }
    foreach ($h in $declared.Keys) {
        if (-not $text.ToLowerInvariant().Contains($h)) { Problem "trust-copy.json: locale '$($p.Name)' origins does not name $h" }
    }
}
if ($localeCount -eq 0) { Problem 'trust-copy.json carries no locale' }

# --- verdict --------------------------------------------------------------------------------------
$summary = "$($pages.Count) pages, $($declared.Count) declared origins ($((@($declared.Keys) -join ', '))), $localeCount trust locales"
if ($problems.Count) {
    foreach ($p in $problems) { Write-Host "  $p" -ForegroundColor Red }
    Exit-Verdict 'Test-SiteOrigins' 1 "$($problems.Count) problem(s); $summary"
}
Exit-Verdict 'Test-SiteOrigins' 0 $summary
