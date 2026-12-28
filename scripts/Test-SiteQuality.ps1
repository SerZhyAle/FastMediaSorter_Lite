<#
.SYNOPSIS
    The published-site gate for DOC-EXTERNAL-QUALITY 0.9 (ticket 059), over every page
    the sitemap announces.

.DESCRIPTION
    The published corpus is the site's pages in the repository root (GitHub Pages deploys
    the subset scripts/site-served.json declares, assembled by scripts/Build-SiteArtifact.ps1): the root
    *.html pages (the hand-authored portal and reference pages), the task guides under
    docs/how-to-*.html, the privacy policy and the
    generated lang/<code>/index.html and lang/<code>/trust.html renders - the exact
    set scripts/Build-SitePages.ps1 lists in sitemap.xml. This check holds that set to:

      rule 1  the subject index (topics.html) links every other root page and guide; the glossary
              (glossary.html) defines every termbase term (both directions);
      rule 2  search-index.json covers the same page set as sitemap.xml, with each
              page's real title and description;
      rule 3  every translated locale carries a fingerprint of the English copy it was
              made from (scripts/translation-fingerprints.json); a locale whose record
              does not match the current English is reported stale BY NAME. The record
              is re-stamped with -Record after a translation fan-out - batching that
              fan-out to the release boundary is allowed by the contract (section 6);
      rule 4  the termbase (scripts/site-termbase.json): a term's approved forms appear
              where the contract looks for them, forbidden variants appear nowhere in
              the pages of their locale, and the product name is on every page;
      rule 5  the full SEO block on every page: title <= 60, description <= 160,
              canonical at the page's real URL, the Open Graph and Twitter sets (with
              title and description agreeing with the page's own), parseable JSON-LD
              whose url is the canonical, the hreflang set where translations exist
              and x-default everywhere, the og:image asset present on disk with its
              declared size (og:image:width/height) and a text alternative
              (og:image:alt, twitter:image:alt) on every page (ticket 207), og:locale the ll_CC
              `ogLocale` of the page's language in scripts/site-copy.json and every og:locale:alternate
              another language's (ticket 207 F49);
      rule 6  a guide that declares data-ui-steps carries >= 1 screenshot from
              assets/guides/ with alt text whose PNG's true size matches its width and
              height attributes; every <img> on any page resolves, is tracked and has
              alt text;
      rule 7  every relative link, same-site absolute link, image, stylesheet and
              script resolves to a file GitHub Pages would serve, anchors resolve to
              id/name targets, and no http:// or protocol-relative reference exists.
      rule 9  keyboard and landmarks (SITE-EXPERIENCE rules 15, 16): a skip link first in the body leading to the one main, a
              labelled nav, lang equal to the page language and updated by the in-page switcher, dir=rtl for ar and ur;
      rule 8  full width: no page, header, footer, heading or paragraph carries a fixed width cap and
              `--wide` is 100% (owner decision 2026-10-06, PAGE-CONTENT layout contract);
      rule 12 the retired button classes: no `btn-gold` (a third colour role) and no `btn-sm` (a second density) in any
              page's markup, and no `.btn-gold` rule in the stylesheets the site owns (BUTTONS 2.0, PAGE-STYLE 4.4);
      rule 13 button geometry and motion in assets/fms-site.css, assets/fms-buttons.css and every inline <style>: no pill
              radius or --radius-pill on a button, no hover transform or hover shadow, no width:100% or stretch;
      rule 14 the external-destination marker: every target="_blank" link has rel noopener and noreferrer, no typed arrow
              in its caption and a localized screen-reader name saying it opens in a new tab (`externalLabel` of
              scripts/site-copy.json); assets/fms-buttons.css draws the vector marker, mirrored for right-to-left;
      rule 15 the theme control and the current locale: `themeToLight`, `themeToDark` and `externalLabel` exist in all 13 columns of
              scripts/site-copy.json (`themeLabel` is removed); the theme button is icon-only (app.theme glyph, zero visible text, no
              aria-pressed), carries localized aria-label and title, updates both in its script, and uses square padding:0 in
              assets/fms-buttons.css; the locale switcher marks the current language with aria-current (PAGE-STYLE 4.3 3.14, BUTTONS 2.0);
      rule 16 the collapsible group (`details.sec`, COLLAPSIBLE-GROUP 1.1): assets/fms-buttons.css draws the leading state
              triangle (a mask in currentColor, down when open, mirrored for right-to-left by [dir="rtl"] and :dir(rtl)), gives
              the header its own background, 4 px corners and the --btn-min target, and switches the kit's trailing chevron off;
              no stylesheet the site owns styles a trailing chevron on `details.sec>summary` or pads `details.sec` itself (the
              summary must span the card); `featuresLabel` exists in all 13 columns of scripts/site-copy.json and every generated
              locale page names its all-features group with it;

    The link walker mirrors scripts/Test-DocRegistry.ps1 (ticket 058) for the HTML half
    of the corpus: that script walks the Markdown sources, this one walks the pages.

.PARAMETER Record
    Re-stamp scripts/translation-fingerprints.json against the current English copy.
    Run it AFTER a translation fan-out, never instead of one.

.NOTES
    Exit codes (CHECK-VERDICT):
      0 - every rule holds over the whole page set;
      1 - a rule is violated (stale locales, a broken link, a missing SEO tag, ...);
      2 - could not verify: a copy source, the sitemap, the index or the termbase is
          missing or unreadable, so the page set itself could not be established.
    The last line is the verdict, `Test-SiteQuality: <WORD> (..)`.
#>
[CmdletBinding()]
param([switch]$Record)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
Add-Type -AssemblyName System.Drawing

trap {
    if ($Record) { break }
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'Test-SiteQuality' 2 'the check could not run'
}

$Root    = Split-Path $PSScriptRoot -Parent
$BaseUrl = 'https://serzhyale.github.io/FastMediaSorter_Lite'
$SiteDir = 'site'
$SiteRoot = Join-Path $Root $SiteDir
$LangDir = 'lang'   # keep in step with Build-SitePages.ps1's $LangDir
function SiteDiskRel([string]$servedRel) {
    $norm = $servedRel.Replace('\', '/').TrimStart('/')
    if ($norm -match '^(docs|assets)(/|$)') { return $norm }
    if (-not $norm -or $norm -eq '.') { return $SiteDir }
    return "$SiteDir/$norm"
}
function SiteDiskPath([string]$servedRel) {
    return Join-Path $Root ((SiteDiskRel $servedRel) -replace '/', [IO.Path]::DirectorySeparatorChar)
}
# The Open Graph image is the 1200x630 rendering of the one social card; its file and size are typed once, in the
# `discoverability` block of scripts/site-facts.json (ticket 207), which Build-SitePages.ps1 reads the same way.
$FactsFile = Join-Path $PSScriptRoot 'site-facts.json'
if (-not (Test-FileDoPath -Path $FactsFile -PathType Leaf)) { Exit-Verdict 'Test-SiteQuality' 2 "missing input: $FactsFile" }
$ogSize    = @((Read-FileDoText -Path $FactsFile -Encoding 'utf-8' -MaxBytes '8MB' | ConvertFrom-Json).discoverability.socialCard.sizes | Where-Object { $_.name -eq 'open-graph' })[0]
$OgImage   = [string]$ogSize.file
$OgWidth   = [int]$ogSize.width
$OgHeight  = [int]$ogSize.height

$CopyFile   = Join-Path $Root 'scripts\site-copy.json'
$TrustFile  = Join-Path $Root 'scripts\trust-copy.json'
$TermFile   = Join-Path $Root 'scripts\site-termbase.json'
$FingerFile = Join-Path $Root 'scripts\translation-fingerprints.json'
$Sitemap    = Join-Path $SiteRoot 'sitemap.xml'
$SearchIdx  = Join-Path $SiteRoot 'search-index.json'

foreach ($f in $CopyFile, $TrustFile) {
    if (-not (Test-FileDoPath -Path $f -PathType Leaf)) { Exit-Verdict 'Test-SiteQuality' 2 "missing copy source: $f" }
}
$copy  = Read-FileDoText -Path $CopyFile -Encoding 'utf-8' -MaxBytes '8MB' | ConvertFrom-Json
$trust = Read-FileDoText -Path $TrustFile -Encoding 'utf-8' -MaxBytes '8MB' | ConvertFrom-Json
$codes = @($copy.PSObject.Properties.Name | Where-Object { -not $_.StartsWith('_') })
if ($codes.Count -eq 0) { Exit-Verdict 'Test-SiteQuality' 2 'site-copy.json declares no language' }

Write-Subject 'Test-SiteQuality' ("the published site: sitemap page set, SEO block, links, freshness, termbase, " +
    "search index, screenshots; $(Get-TreeLabel $Root)")

# --- -Record: re-stamp the freshness record and stop ---------------------------
function Get-CopyFingerprint($obj) {
    # `ogLocale` is page metadata, not translated copy: a change to it leaves every translation fresh (ticket 207 F49)
    if ($obj.PSObject.Properties['ogLocale']) { $obj = $obj | Select-Object -Property * -ExcludeProperty ogLocale }
    $json = $obj | ConvertTo-Json -Depth 20
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($json)))).
            Replace('-', '').ToLowerInvariant().Substring(0, 16)
    } finally { $sha.Dispose() }
}

if ($Record) {
    $locales = [ordered]@{}
    foreach ($c in ($codes | Where-Object { $_ -ne 'en' })) {
        $locales[$c] = [ordered]@{ site = Get-CopyFingerprint $copy.en; trust = Get-CopyFingerprint $trust.en }
    }
    $doc = [ordered]@{
        '_comment' = @(
            'Freshness record for the translated site copy (DOC-EXTERNAL-QUALITY rule 3, ticket 059).',
            'Per locale, the fingerprint of the ENGLISH copy (site-copy.json and trust-copy.json)',
            'that locale''s translation was last made from, stamped by',
            '  pwsh -NoProfile -File scripts\Test-SiteQuality.ps1 -Record',
            'Test-SiteQuality reports a locale whose record no longer matches the current English',
            'as stale, by name. Re-translate the named locales first - batching the fan-out to the',
            'release boundary is allowed - then re-record. Never edit the hashes by hand.'
        )
        'recorded' = (Get-Date -Format 'yyyy-MM-dd')
        'siteFingerprint'     = (Get-CopyFingerprint $copy.en)
        'trustFingerprint'    = (Get-CopyFingerprint $trust.en)
        'locales'             = $locales
    }
    [void](Write-FileDoText -Path $FingerFile -Text ((($doc | ConvertTo-Json -Depth 6) -replace "`r`n", "`n") + "`n") -Replace -Encoding 'utf-8')
    Exit-Verdict 'Test-SiteQuality' 0 "recorded fingerprints for $($locales.Count) locale(s) into scripts/translation-fingerprints.json"
}

# --- the page set, the way the sitemap enumerates it ---------------------------
function Expected-Canonical([string]$file) {
    if ($file -eq 'index.html') { return "$BaseUrl/" }
    if ($file -match "^$LangDir/([^/]+)/index\.html$") { return "$BaseUrl/$LangDir/$($Matches[1])/" }
    if ($file -match "^$LangDir/([^/]+)/trust\.html$") { return "$BaseUrl/$LangDir/$($Matches[1])/trust.html" }
    return "$BaseUrl/$file"
}

$pages = @()
# 404.html is the host's not-found page (SITE-STRUCTURE rule 15): noindex, never in the sitemap, so not a page of this set
# - its links are walked on their own below.
# A redirect stub (noindex + meta refresh) keeps a retired address alive for old links: it is not content, so it is not a
# page of this set either; what is held for it is that its refresh target exists (checked below, with the 404 page).
$stubTextCache = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::OrdinalIgnoreCase)
function Warm-SiteTextCache([string[]]$paths) {
    $missing = [Collections.Generic.List[string]]::new()
    $seenWarm = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($p in $paths) {
        if ([string]::IsNullOrWhiteSpace($p)) { continue }
        $fp = [IO.Path]::GetFullPath($p)
        if (-not $stubTextCache.ContainsKey($fp) -and $seenWarm.Add($fp)) { $missing.Add($fp) }
    }
    if ($missing.Count -eq 0) { return }
    $loaded = Read-FileDoTexts -Path $missing.ToArray() -Encoding 'utf-8' -MaxBytes '8MB' -AllowMissing
    foreach ($kv in $loaded.GetEnumerator()) { $stubTextCache[$kv.Key] = $kv.Value }
}
function Read-CachedSiteText([string]$path) {
    $fp = [IO.Path]::GetFullPath($path)
    if (-not $stubTextCache.ContainsKey($fp)) { $stubTextCache[$fp] = Read-FileDoText -Path $fp -Encoding 'utf-8' -MaxBytes '8MB' }
    return $stubTextCache[$fp]
}
function Test-RedirectStub([string]$path) {
    $h = Read-CachedSiteText $path
    return ($h -match '<meta name="robots" content="noindex">') -and ($h -match '(?i)<meta http-equiv="refresh"')
}
$siteHtmlFiles = @(Get-FileDoFiles -Path $SiteRoot -Name '*.html' -Depth 1)
$docsHtmlFiles = @(Get-FileDoFiles -Path (Join-Path $Root 'docs') -Name '*.html' -Depth 1)
Warm-SiteTextCache (@($siteHtmlFiles | ForEach-Object { $_.fullPath }) + @($docsHtmlFiles | ForEach-Object { $_.fullPath }))
$siteHtmlFiles | Where-Object { $_.name -ne '404.html' -and -not (Test-RedirectStub $_.fullPath) } | Sort-Object name | ForEach-Object {
    $kind = if ($_.name -eq 'index.html') { 'landing' } elseif ($_.name -eq 'trust.html') { 'trust' } else { 'root' }
    $pages += @{ File = $_.name; Lang = 'en'; Kind = $kind }
}
# The task guides live under docs/ (docs/how-to-*.html) and are pages of the set; the same address kept at the root is a
# redirect stub (skipped above and checked below).
$docsHtmlFiles |
    Where-Object { $_.name -like 'how-to-*.html' -and -not (Test-RedirectStub $_.fullPath) } | Sort-Object name | ForEach-Object {
    $pages += @{ File = "docs/$($_.name)"; Lang = 'en'; Kind = 'guide' }
}
# The privacy policy is a required page type that lives under docs/ and is listed in the sitemap (specification 151, T-3).
if (Test-FileDoPath -Path (Join-Path $Root 'docs/privacy.html') -PathType Leaf) { $pages += @{ File = 'docs/privacy.html'; Lang = 'en'; Kind = 'privacy' } }
# The privacy, topics and glossary pages have a page per core language (ticket 207 F1, F10, F16): the English page above plus
# a lang/ru/ and a lang/uk/ sibling each, rendered by Build-SitePages.ps1 from scripts/site-pages/ (keep in step with its
# $SitePageDefs). The three pages of a set declare each other and x-default the English one (rule 5 below).
$SiblingSets = [ordered]@{ privacy = 'docs/privacy.html'; topics = 'topics.html'; glossary = 'glossary.html' }
# The task guides too (ticket L0301 P6): their ru and uk siblings are guides, so the termbase's `guides` scope reads them.
foreach ($g in 'archives', 'keys', 'editor', 'ocr', 'resources', 'viewer', 'setup', 'filedo-disks') { $SiblingSets["how-to-$g"] = "docs/how-to-$g.html" }
$SiblingSets['server'] = 'server.html'
$SiblingSets['publish-folders-android'] = 'publish-folders-android.html'
$SiblingSets['support'] = 'support.html'
$SiblingSets['whats-new'] = 'whats-new.html'
$sibRels = @(foreach ($name in $SiblingSets.Keys) { foreach ($c in 'ru', 'uk') { "$LangDir/$c/$name.html" } })
$sibPaths = @($sibRels | ForEach-Object { SiteDiskPath $_ })
$sibCheck = (Test-FileDoPaths -Path $sibPaths).paths
for ($i = 0; $i -lt $sibRels.Count; $i++) {
    $rel = $sibRels[$i]
    if (-not ($sibCheck[$i].exists -and $sibCheck[$i].kind -eq 'file')) {
        Write-Host "  - missing generated page: $rel (run scripts\Build-SitePages.ps1)"
        Exit-Verdict 'Test-SiteQuality' 1 "missing generated page: $rel"
    }
    $name = [IO.Path]::GetFileNameWithoutExtension($rel)
    $c = ($rel -split '/')[1]
    $pages += @{ File = $rel; Lang = $c; Kind = $(if ($name -like 'how-to-*') { 'guide' } else { 'sibling' }) }
}
# The one-source page an English page is rendered from (scripts/site-pages/<name>.src.html), or nothing.
function SiblingSourceOf([string]$file) {
    foreach ($name in $SiblingSets.Keys) {
        if ($file -eq $SiblingSets[$name]) {
            $src = "scripts/site-pages/$name.src.html"
            if (Test-FileDoPath -Path (Join-Path $Root $src) -PathType Leaf) { return $src }
        }
    }
    return $null
}
function SiblingSetOf([string]$file) {
    foreach ($name in $SiblingSets.Keys) {
        if ($file -eq $SiblingSets[$name] -or $file -match "^$LangDir/(ru|uk)/$name\.html$") { return $name }
    }
    return $null
}
$locEntries = @(foreach ($c in ($codes | Where-Object { $_ -ne 'en' })) { foreach ($kind in 'index', 'trust') { @{ Rel = "$LangDir/$c/$kind.html"; Lang = $c; Kind = $kind } } })
if ($locEntries.Count -gt 0) {
    $locCheck = (Test-FileDoPaths -Path @($locEntries | ForEach-Object { SiteDiskPath $_.Rel })).paths
    for ($i = 0; $i -lt $locEntries.Count; $i++) {
        $le = $locEntries[$i]
        if (-not ($locCheck[$i].exists -and $locCheck[$i].kind -eq 'file')) {
            Write-Host "  - missing generated page: $($le.Rel) (run scripts\Build-SitePages.ps1)"
            Exit-Verdict 'Test-SiteQuality' 1 "missing generated page: $($le.Rel)"
        }
        $pages += @{ File = $le.Rel; Lang = $le.Lang; Kind = $le.Kind }
    }
}
Warm-SiteTextCache (@($pages | ForEach-Object { SiteDiskPath $_.File }) + @((SiteDiskPath 'assets/fms-site.css'), (SiteDiskPath 'assets/fms-buttons.css')))

# Any directory under lang/ that is not a declared locale would still be served - the
# same orphan argument Build-SitePages -Check makes about the repository root.
$stray = @(Get-FileDoDirectories -Path (Join-Path $SiteRoot $LangDir) -Depth 1 |
    Where-Object { $_.name -notin $codes } | ForEach-Object { "$LangDir/$($_.name)/" })

$problems = [System.Collections.Generic.List[string]]::new()
function Problem([string]$m) { $problems.Add($m) }

# --- HTML helpers ---------------------------------------------------------------
$htmlCache = @{}
function Page-Html([string]$rel) {
    if ($htmlCache.ContainsKey($rel)) { return $htmlCache[$rel] }
    $text = Read-CachedSiteText (SiteDiskPath $rel)
    $htmlCache[$rel] = $text
    $text
}

# Visible text: head scripts, styles and markup stripped, entities decoded. Titles are
# page content the reader sees, so Page-Text includes the <title> unless told not to.
function Page-Text([string]$html, [switch]$NoTitle) {
    $t = [regex]::Replace($html, '(?is)<script\b.*?</script>', ' ')
    $t = [regex]::Replace($t, '(?is)<style\b.*?</style>', ' ')
    $t = [regex]::Replace($t, '(?s)<!--.*?-->', ' ')
    if ($NoTitle) { $t = [regex]::Replace($t, '(?is)<title\b.*?</title>', ' ') }
    $t = [Net.WebUtility]::HtmlDecode([regex]::Replace($t, '<[^>]+>', ' '))
    [regex]::Replace($t, '\s+', ' ')
}
$pageTextCache = @{}
function Page-FileText([string]$rel) {
    if ($pageTextCache.ContainsKey($rel)) { return $pageTextCache[$rel] }
    $t = Page-Text (Page-Html $rel)
    $pageTextCache[$rel] = $t
    $t
}
function Page-Anchors([string]$html) {
    @([regex]::Matches($html, '(?i)\b(?:id|name)\s*=\s*"([^"]+)"') | ForEach-Object { $_.Groups[1].Value })
}
function Attr([string]$html, [string]$pattern) {
    $m = [regex]::Match($html, $pattern)
    if ($m.Success) { [Net.WebUtility]::HtmlDecode($m.Groups[1].Value) } else { $null }
}
# The length limits count Unicode code points after entity decoding (DOC-EXTERNAL-QUALITY 0.10 section 8 item C): a character
# outside the BMP is one, not the two UTF-16 units that String.Length reports. Counted as units less the low surrogates, which
# also runs under Windows PowerShell.
function CodePoints([string]$s) { $s.Length - [regex]::Matches($s, '[\uDC00-\uDFFF]').Count }

$inventorySet = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($invPath in (Get-WorkspaceFiles $Root)) { [void]$inventorySet.Add($invPath) }

$anchorCache = @{}
function Target-Anchors([string]$rel) {
    if ($anchorCache.ContainsKey($rel)) { return $anchorCache[$rel] }
    $set = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($a in (Page-Anchors (Page-Html $rel))) { [void]$set.Add($a) }
    $anchorCache[$rel] = $set
    $set
}

$dirCheckCache = @{}
$fileCheckCache = @{}
$virtualRoot = Join-Path $Root '__served__'
$virtualRootPrefix = $virtualRoot + [IO.Path]::DirectorySeparatorChar
# Resolve one reference the way GitHub Pages would serve it. Returns the served-relative
# path, or $null after reporting the problem.
function Resolve-SiteLink([string]$page, [string]$url, [string]$what) {
    $u = $url.Trim()
    if ($u -match '^(mailto:|tel:|data:)') { return '' }   # not a site reference
    if ($u -match '^http://') { Problem "${page}: $what uses http:// - the site is https-only: $url"; return $null }
    if ($u -match '^//') { Problem "${page}: $what is protocol-relative: $url"; return $null }
    if ($u -match '^[a-zA-Z][\w+.-]*:') {
        if ($u.StartsWith("$BaseUrl/")) { $u = $u.Substring($BaseUrl.Length); if ($u -eq '') { $u = '/' } }
        else { return '' }   # an external https reference is fine as-is
    }
    $u = $u -replace '^/\.$', '/'
    $frag = ''
    if ($u -match '^([^#]*)#(.*)$') { $u = $Matches[1]; $frag = $Matches[2] }
    $path = [Uri]::UnescapeDataString(($u -split '\?', 2)[0])
    $vFull = if (-not $path -and $frag) { Join-Path $virtualRoot $page }   # "#anchor" alone is an anchor of the page itself
            elseif (-not $path -or $path -eq '/') { Join-Path $virtualRoot 'index.html' }
            elseif ($path.StartsWith('/')) { Join-Path $virtualRoot $path.TrimStart('/') }
            else { Join-Path (Split-Path (Join-Path $virtualRoot $page) -Parent) $path }
    $vFull = [IO.Path]::GetFullPath($vFull)
    if ($vFull.TrimEnd('\', '/') -eq $virtualRoot) {
        $servedRel = 'index.html'
    } else {
        if (-not $vFull.StartsWith($virtualRootPrefix, [StringComparison]::OrdinalIgnoreCase)) {
            Problem "${page}: $what points outside the site: $url"; return $null
        }
        $servedRel = [IO.Path]::GetRelativePath($virtualRoot, $vFull).Replace('\', '/')
    }
    # A directory URL ("./", "/lang/ru/") is served as its index page.
    $diskCand = SiteDiskPath $servedRel
    if (-not $dirCheckCache.ContainsKey($diskCand)) { $dirCheckCache[$diskCand] = Test-FileDoPath -Path $diskCand -PathType Container }
    if ($dirCheckCache[$diskCand]) {
        $servedRel = if ($servedRel -eq 'index.html' -or $servedRel -eq '.') { 'index.html' } else { ($servedRel.TrimEnd('/') + '/index.html') }
        $diskCand = SiteDiskPath $servedRel
    }
    $diskRel = SiteDiskRel $servedRel
    if (-not $fileCheckCache.ContainsKey($diskCand)) { $fileCheckCache[$diskCand] = Test-FileDoPath -Path $diskCand }
    if (-not $fileCheckCache[$diskCand]) { Problem "${page}: $what target missing: $url"; return $null }
    if (-not $inventorySet.Contains($diskRel)) { Problem "${page}: $what target is not tracked - a clone would serve a 404: $url"; return $null }
    if ($frag) {
        if (-not (Target-Anchors $servedRel).Contains($frag)) { Problem "${page}: $what anchor missing: $url" }
    }
    return $servedRel
}

# --- per-page gates: rules 5, 6, 7 ---------------------------------------------
# rule 5 - the Open Graph locale of each language: one ll_CC value per column of scripts/site-copy.json, none shared
$ogLocales = @{}
foreach ($c in $codes) {
    $v = [string]$copy.$c.ogLocale
    if ($v -cnotmatch '^[a-z]{2}_[A-Z]{2}$') { Problem "scripts/site-copy.json: '$c' has no ogLocale of the form ll_CC ('$v') (rule 5)"; continue }
    if ($ogLocales.Values -ccontains $v) { Problem "scripts/site-copy.json: '$c' repeats the ogLocale '$v' of another language (rule 5)" }
    $ogLocales[$c] = $v
}
$linkCount = 0
$imgCount = 0
foreach ($p in $pages) {
    $rel = $p.File
    $h = Page-Html $rel
    $can = Expected-Canonical $rel

    # rule 5 - title and description
    $title = Attr $h '<title>([^<]*)</title>'
    if (-not $title) { Problem "${rel}: no <title>" }
    elseif ((CodePoints $title) -gt 60) { Problem "${rel}: title is $(CodePoints $title) chars, over 60: $title" }
    $desc = Attr $h '(?i)<meta\s+name="description"\s+content="([^"]*)"'
    if (-not $desc) { Problem "${rel}: no meta description" }
    elseif ((CodePoints $desc) -gt 160) { Problem "${rel}: description is $(CodePoints $desc) chars, over 160" }

    # rule 5 - canonical at the page's real URL
    $canSeen = Attr $h '(?i)<link\s+rel="canonical"\s+href="([^"]*)"'
    if (-not $canSeen) { Problem "${rel}: no canonical link" }
    elseif ($canSeen -ne $can) { Problem "${rel}: canonical $canSeen is not the page's URL $can" }

    # rule 5 - Open Graph and Twitter, agreeing with the page's own copy
    foreach ($prop in 'og:type', 'og:site_name', 'og:title', 'og:description', 'og:url', 'og:image', 'og:locale') {
        if ($h -notmatch [regex]::Escape("property=`"$prop`"")) { Problem "${rel}: missing og meta: $prop" }
    }
    foreach ($name in 'twitter:card', 'twitter:title', 'twitter:description', 'twitter:image') {
        if ($h -notmatch [regex]::Escape("name=`"$name`"")) { Problem "${rel}: missing twitter meta: $name" }
    }
    $ogLocWant = $ogLocales[$p.Lang]
    $ogLoc = Attr $h '(?i)<meta\s+property="og:locale"\s+content="([^"]*)"'
    if ($ogLoc -and $ogLocWant -and $ogLoc -cne $ogLocWant) { Problem "${rel}: og:locale is '$ogLoc', not '$ogLocWant' (ogLocale of '$($p.Lang)' in scripts/site-copy.json)" }
    foreach ($m in [regex]::Matches($h, '(?i)<meta\s+property="og:locale:alternate"\s+content="([^"]*)"')) {
        $alt = $m.Groups[1].Value
        if ($ogLocales.Values -cnotcontains $alt -or $alt -ceq $ogLocWant) { Problem "${rel}: og:locale:alternate '$alt' is not the ogLocale of another language in scripts/site-copy.json" }
    }
    $ogTitle = Attr $h '(?i)<meta\s+property="og:title"\s+content="([^"]*)"'
    if ($ogTitle -and $title -and $ogTitle -ne $title) { Problem "${rel}: og:title disagrees with the title tag" }
    $ogDesc = Attr $h '(?i)<meta\s+property="og:description"\s+content="([^"]*)"'
    if ($ogDesc -and $desc -and $ogDesc -ne $desc) { Problem "${rel}: og:description disagrees with the meta description" }
    $ogUrl = Attr $h '(?i)<meta\s+property="og:url"\s+content="([^"]*)"'
    if ($ogUrl -and $ogUrl -ne $can) { Problem "${rel}: og:url is not the canonical" }
    $ogImg = Attr $h '(?i)<meta\s+property="og:image"\s+content="([^"]*)"'
    if ($ogImg -and $ogImg -ne "$BaseUrl/$OgImage") { Problem "${rel}: og:image is not $BaseUrl/$OgImage" }
    # The image set of canon PROMOTION section 3: its size, so a crawler need not fetch it to lay the card out, and a text
    # alternative; twitter:image carries the same file and an alternative of its own.
    $ogW = Attr $h '(?i)<meta\s+property="og:image:width"\s+content="([^"]*)"'
    $ogH = Attr $h '(?i)<meta\s+property="og:image:height"\s+content="([^"]*)"'
    $ogA = Attr $h '(?i)<meta\s+property="og:image:alt"\s+content="([^"]*)"'
    if ($ogW -ne "$OgWidth") { Problem "${rel}: og:image:width is '$ogW', not $OgWidth" }
    if ($ogH -ne "$OgHeight") { Problem "${rel}: og:image:height is '$ogH', not $OgHeight" }
    if (-not $ogA -or -not $ogA.Trim()) { Problem "${rel}: og:image:alt is missing or empty" }
    $twImg = Attr $h '(?i)<meta\s+name="twitter:image"\s+content="([^"]*)"'
    if ($twImg -and $twImg -ne "$BaseUrl/$OgImage") { Problem "${rel}: twitter:image is not $BaseUrl/$OgImage" }
    $twA = Attr $h '(?i)<meta\s+name="twitter:image:alt"\s+content="([^"]*)"'
    if (-not $twA -or -not $twA.Trim()) { Problem "${rel}: twitter:image:alt is missing or empty" }
    $twDesc = Attr $h '(?i)<meta\s+name="twitter:description"\s+content="([^"]*)"'
    if ($twDesc -and $desc -and $twDesc -ne $desc) { Problem "${rel}: twitter:description disagrees with the meta description" }

    # rule 5 - structured data
    $ldRaw = Attr $h '(?is)<script\s+type="application/ld\+json">(.*?)</script>'
    if (-not $ldRaw) { Problem "${rel}: no JSON-LD block" }
    else {
        try {
            $ld = $ldRaw | ConvertFrom-Json
            if (-not $ld.'@context' -or $ld.'@context' -ne 'https://schema.org') { Problem "${rel}: JSON-LD has no schema.org context" }
            if (-not ($ld.PSObject.Properties['name'] -or $ld.PSObject.Properties['headline'])) { Problem "${rel}: JSON-LD names nothing" }
            if ($ld.url -and $ld.url -ne $can) { Problem "${rel}: JSON-LD url is not the canonical" }
            if (-not $ld.inLanguage) { Problem "${rel}: JSON-LD declares no inLanguage" }
        } catch { Problem "${rel}: JSON-LD does not parse ($($_.Exception.Message))" }
    }

    # rule 5 - hreflang: the full set where a translation exists, x-default everywhere
    $alts = @([regex]::Matches($h, '(?i)<link\s+rel="alternate"\s+hreflang="([^"]*)"\s+href="([^"]*)"') |
        ForEach-Object { [pscustomobject]@{ Lang = $_.Groups[1].Value; Href = $_.Groups[2].Value } })
    $hasTranslations = $p.Kind -in 'landing', 'index', 'trust'
    $sibSet = SiblingSetOf $rel
    if ($sibSet) {
        # a page of a per-language set: en, ru and uk name the three pages of the set, x-default the English one
        $wantSib = @{ en = "$BaseUrl/$($SiblingSets[$sibSet])"; ru = "$BaseUrl/$LangDir/ru/$sibSet.html"; uk = "$BaseUrl/$LangDir/uk/$sibSet.html" }
        foreach ($c in 'en', 'ru', 'uk') {
            $a = $alts | Where-Object { $_.Lang -eq $c }
            if (-not $a) { Problem "${rel}: hreflang set is missing '$c'" }
            elseif ($a.Href -ne $wantSib[$c]) { Problem "${rel}: hreflang '$c' points at $($a.Href), not $($wantSib[$c])" }
        }
        $xd = $alts | Where-Object { $_.Lang -eq 'x-default' }
        if (-not $xd) { Problem "${rel}: hreflang set is missing x-default" }
        elseif ($xd.Href -ne $wantSib['en']) { Problem "${rel}: x-default points at $($xd.Href), not $($wantSib['en'])" }
        $extra = @($alts | Where-Object { $_.Lang -notin 'en', 'ru', 'uk', 'x-default' })
        if ($extra.Count -gt 0) { Problem "${rel}: declares hreflang alternates ($(@($extra | ForEach-Object Lang) -join ', ')) outside its set of en, ru and uk" }
    } elseif ($hasTranslations) {
        $wantHref = @{}
        foreach ($c in $codes) {
            $wantHref[$c] = if ($p.Kind -eq 'trust') {
                if ($c -eq 'en') { "$BaseUrl/trust.html" } else { "$BaseUrl/$LangDir/$c/trust.html" }
            } else {
                if ($c -eq 'en') { "$BaseUrl/" } else { "$BaseUrl/$LangDir/$c/" }
            }
        }
        foreach ($c in $codes) {
            $a = $alts | Where-Object { $_.Lang -eq $c }
            if (-not $a) { Problem "${rel}: hreflang set is missing '$c'" }
            elseif ($a.Href -ne $wantHref[$c]) { Problem "${rel}: hreflang '$c' points at $($a.Href), not $($wantHref[$c])" }
        }
        $xd = $alts | Where-Object { $_.Lang -eq 'x-default' }
        $wantXd = if ($p.Kind -eq 'trust') { "$BaseUrl/trust.html" } else { "$BaseUrl/" }
        if (-not $xd) { Problem "${rel}: hreflang set is missing x-default" }
        elseif ($xd.Href -ne $wantXd) { Problem "${rel}: x-default points at $($xd.Href), not $wantXd" }
    } else {
        $xd = $alts | Where-Object { $_.Lang -eq 'x-default' }
        if (-not $xd) { Problem "${rel}: no hreflang=x-default (a page without translations still declares its one canonical language)" }
        elseif ($xd.Href -ne $can) { Problem "${rel}: x-default points at $($xd.Href), not the canonical" }
        $extra = @($alts | Where-Object { $_.Lang -ne 'x-default' })
        if ($extra.Count -gt 0) { Problem "${rel}: declares hreflang alternates ($(@($extra | ForEach-Object Lang) -join ', ')) for translations that do not exist" }
    }

    # rule 6 - screenshots: a guide that declares multi-step UI must show the UI
    if ($h -match 'data-ui-steps') {
        $shots = @([regex]::Matches($h, '(?i)<img\b[^>]*\bsrc="((?:\.\./)?(?:assets/guides|assets\\guides)/[^"]+)"[^>]*>'))
        if ($shots.Count -eq 0) { Problem "${rel}: declares data-ui-steps but carries no assets/guides/ screenshot" }
        foreach ($m in $shots) {
            $tag = $m.Groups[0].Value
            $src = $m.Groups[1].Value
            $alt = Attr $tag 'alt="([^"]*)"'
            if (-not $alt) { Problem "${rel}: screenshot without alt text: $src" }
            $w = Attr $tag 'width="(\d+)"'; $ht = Attr $tag 'height="(\d+)"'
            if (-not $w -or -not $ht) { Problem "${rel}: screenshot without width/height attributes: $src"; continue }
            $pngVFull = [IO.Path]::GetFullPath((Join-Path (Split-Path (Join-Path $virtualRoot $rel) -Parent) ($src -replace '/', '\')))
            if (-not $pngVFull.StartsWith($virtualRootPrefix, [StringComparison]::OrdinalIgnoreCase)) { Problem "${rel}: screenshot points outside the site: $src"; continue }
            $pngDiskRel = SiteDiskRel ([IO.Path]::GetRelativePath($virtualRoot, $pngVFull).Replace('\', '/'))
            $png = Join-Path $Root ($pngDiskRel -replace '/', '\')
            if (-not (Test-FileDoPath -Path $png -PathType Leaf)) { Problem "${rel}: screenshot missing on disk: $src"; continue }
            if (-not $inventorySet.Contains($pngDiskRel)) { Problem "${rel}: screenshot not tracked: $src"; continue }
            try {
                $bmp = [System.Drawing.Bitmap]::new($png)
                try {
                    if ($bmp.Width -ne [int]$w -or $bmp.Height -ne [int]$ht) {
                        Problem "${rel}: screenshot $src is really $($bmp.Width)x$($bmp.Height), not the declared ${w}x${ht}"
                    }
                } finally { $bmp.Dispose() }
            } catch { Problem "${rel}: screenshot unreadable: $src" }
        }
    }

    # rule 6/7 - every image resolves, is tracked, and is named
    foreach ($m in [regex]::Matches($h, '(?i)<img\b[^>]*?\bsrc="([^"]+)"[^>]*>')) {
        $imgCount++
        $tag = $m.Groups[0].Value
        if ($tag -notmatch '(?i)\balt="[^"]*"') { Problem "${rel}: image without alt attribute: $($m.Groups[1].Value)" }
        $null = Resolve-SiteLink $rel $m.Groups[1].Value 'image'
    }

    # rule 7 - links: anchors, stylesheets, scripts, and every href
    foreach ($m in [regex]::Matches($h, '(?i)<(?:a|link)\b[^>]*?\bhref="([^"]+)"')) {
        $linkCount++
        $null = Resolve-SiteLink $rel $m.Groups[1].Value 'link'
    }
    foreach ($m in [regex]::Matches($h, '(?i)<script\b[^>]*?\bsrc="([^"]+)"')) {
        $linkCount++
        $null = Resolve-SiteLink $rel $m.Groups[1].Value 'script'
    }
}

# --- the not-found page: rule 7 over its links, and rule 5's noindex ------------
if (Test-FileDoPath -Path (SiteDiskPath '404.html') -PathType Leaf) {
    $nfHtml = Page-Html '404.html'
    if ($nfHtml -notmatch '<meta name="robots" content="noindex">') { Problem '404.html: the not-found page is not marked noindex' }
    foreach ($m in [regex]::Matches($nfHtml, '(?i)<(?:a|link)\b[^>]*?\bhref="([^"]+)"')) { $linkCount++; $null = Resolve-SiteLink '404.html' $m.Groups[1].Value 'link' }
    foreach ($m in [regex]::Matches($nfHtml, '(?i)<img\b[^>]*?\bsrc="([^"]+)"')) { $imgCount++; $null = Resolve-SiteLink '404.html' $m.Groups[1].Value 'image' }
} else { Problem '404.html (the not-found page) does not exist' }

# --- redirect stubs: a retired address must still lead somewhere that exists -------
foreach ($stub in @($siteHtmlFiles | Where-Object { Test-RedirectStub $_.fullPath } | ForEach-Object { @{ Rel = $_.name; Full = $_.fullPath } }) +
                  @($docsHtmlFiles | Where-Object { Test-RedirectStub $_.fullPath } | ForEach-Object { @{ Rel = "docs/$($_.name)"; Full = $_.fullPath } })) {
    $rel = $stub.Rel
    $h = Read-CachedSiteText $stub.Full
    $m = [regex]::Match($h, '(?i)<meta http-equiv="refresh" content="[^"]*url=([^"]+)"')
    if (-not $m.Success) { Problem "${rel}: a redirect stub without a refresh target"; continue }
    $linkCount++
    $null = Resolve-SiteLink $rel $m.Groups[1].Value 'refresh target'
}

# --- sitemap and search index: rule 2 ------------------------------------------
if (-not (Test-FileDoPath -Path $Sitemap -PathType Leaf)) { Exit-Verdict 'Test-SiteQuality' 2 'sitemap.xml not found - run scripts\Build-SitePages.ps1' }
$smText = Read-FileDoText -Path $Sitemap -Encoding 'utf-8' -MaxBytes '8MB'
$locs = @([regex]::Matches($smText, '<loc>([^<]+)</loc>') | ForEach-Object { $_.Groups[1].Value })
$expected = @($pages | ForEach-Object { Expected-Canonical $_.File })
foreach ($e in $expected) { if ($e -notin $locs) { Problem "sitemap.xml does not list $e" } }
foreach ($l in $locs) { if ($l -notin $expected) { Problem "sitemap.xml lists a page this corpus does not have: $l" } }

if (-not (Test-FileDoPath -Path $SearchIdx -PathType Leaf)) { Problem 'search-index.json not found - run scripts\Build-SitePages.ps1' }
else {
    try {
        $idx = @(Read-FileDoText -Path $SearchIdx -Encoding 'utf-8' -MaxBytes '8MB' | ConvertFrom-Json)
        $idxUrls = @($idx | ForEach-Object { $_.url })
        foreach ($e in $expected) { if ($e -notin $idxUrls) { Problem "search-index.json does not cover $e" } }
        foreach ($u in $idxUrls) { if ($u -notin $expected) { Problem "search-index.json lists a page outside the sitemap set: $u" } }
        foreach ($e in $idx) {
            $rel = if ($e.url -eq "$BaseUrl/") { 'index.html' }
                   elseif ($e.url -match '/$') { $e.url.Substring($BaseUrl.Length + 1) + 'index.html' }
                   else { $e.url.Substring($BaseUrl.Length + 1) }
            $h = Page-Html $rel
            $t = Attr $h '<title>([^<]*)</title>'
            $d = Attr $h '(?i)<meta\s+name="description"\s+content="([^"]*)"'
            if (-not $e.title -or -not $e.description) { Problem "search-index.json entry without title or description: $($e.url)" }
            elseif (($e.title -ne $t) -or ($e.description -ne $d)) { Problem "search-index.json title/description do not match the page: $($e.url)" }
            if (-not $e.lang) { Problem "search-index.json entry without a language: $($e.url)" }
        }
    } catch { Problem "search-index.json does not parse ($($_.Exception.Message))" }
}

# --- rule 1: the subject index and the glossary ---------------------------------
if (-not (Test-FileDoPath -Path (SiteDiskPath 'topics.html') -PathType Leaf)) { Problem 'topics.html (the subject index) does not exist' }
else {
    $tp = Page-Html 'topics.html'
    foreach ($p in ($pages | Where-Object { $_.File -ne 'topics.html' -and $_.Lang -eq 'en' -and $_.Kind -in 'landing', 'root', 'guide' })) {
        $want = if ($p.File -eq 'index.html') { './' } else { $p.File }
        $linked = [regex]::Matches($tp, [regex]::Escape("href=`"$want`""))
        if ($linked.Count -eq 0) { Problem "topics.html does not link $($p.File)" }
    }
}
$hasGlossary = Test-FileDoPath -Path (SiteDiskPath 'glossary.html') -PathType Leaf
if (-not $hasGlossary) { Problem 'glossary.html (the terminology glossary) does not exist' }
$glossaryHtml = if ($hasGlossary) { Page-Html 'glossary.html' } else { $null }

# --- rule 3: translation freshness ----------------------------------------------
if (-not (Test-FileDoPath -Path $FingerFile -PathType Leaf)) {
    Problem 'scripts/translation-fingerprints.json does not exist - no locale records the English copy it was translated from'
} else {
    try {
        $fp = Read-FileDoText -Path $FingerFile -Encoding 'utf-8' -MaxBytes '8MB' | ConvertFrom-Json
        $siteFp = Get-CopyFingerprint $copy.en
        $trustFp = Get-CopyFingerprint $trust.en
        foreach ($c in $codes) {
            if ($c -eq 'en') { continue }
            $rec = $fp.locales.PSObject.Properties[$c]
            if (-not $rec) { Problem "locale '$c' has no freshness record - was it translated from the current English?" ; continue }
            if ($rec.Value.site -ne $siteFp) { Problem "site copy stale: '$c' was translated from an older English landing page - re-translate, then re-record" }
            if ($rec.Value.trust -ne $trustFp) { Problem "trust copy stale: '$c' was translated from an older English trust page - re-translate, then re-record" }
        }
        foreach ($prop in $fp.locales.PSObject.Properties) {
            if ($prop.Name -notin $codes) { Problem "freshness record names '$($prop.Name)', which is not a declared locale" }
        }
    } catch { Exit-Verdict 'Test-SiteQuality' 2 "translation-fingerprints.json is unreadable: $($_.Exception.Message)" }
}

# --- rule 4: the termbase --------------------------------------------------------
if (-not (Test-FileDoPath -Path $TermFile -PathType Leaf)) { Problem 'scripts/site-termbase.json does not exist' }
else {
    try {
        $tb = Read-FileDoText -Path $TermFile -Encoding 'utf-8' -MaxBytes '8MB' | ConvertFrom-Json
        foreach ($c in $tb.locales) { if ($c -notin $codes) { Problem "termbase names locale '$c', which the site does not declare" } }
        foreach ($c in $codes) { if ($c -notin $tb.locales) { Problem "termbase does not cover locale '$c'" } }
        $guides = @($pages | Where-Object { $_.Kind -eq 'guide' })
        foreach ($t in $tb.terms) {
            if (-not $t.id) { Problem 'termbase has a term without an id'; continue }
            $forbiddenByLocale = @{}
            foreach ($prop in $t.forbidden.PSObject.Properties) {
                if ($prop.Name -notin $codes) { Problem "termbase term '$($t.id)' forbids variants for unknown locale '$($prop.Name)'" }
                $forbiddenByLocale[$prop.Name] = @($prop.Value)
            }
            if ($t.everyPage) {
                $needle = @($t.everyPage)
                foreach ($p in $pages) {
                    $hay = Page-FileText $p.File
                    foreach ($n in $needle) {
                        if ($hay.IndexOf($n, [StringComparison]::OrdinalIgnoreCase) -lt 0) {
                            Problem "termbase: '$($t.id)' approved form missing on page $($p.File): $n"
                        }
                    }
                }
            }
            if ($t.scope -eq 'lang' -or $t.scope -eq 'guides') {
                $stemLocales = @($t.stems.PSObject.Properties.Name)
                $wantLocales = if ($t.scope -eq 'lang') { $codes } else { @('en', 'ru', 'uk') }
                foreach ($c in $wantLocales) { if ($c -notin $stemLocales) { Problem "termbase term '$($t.id)' has no approved form for '$c'" } }
                foreach ($c in $stemLocales) { if ($c -notin $wantLocales) { Problem "termbase term '$($t.id)' declares form for '$c' outside its scope" } }
                foreach ($prop in $t.stems.PSObject.Properties) {
                    $c = $prop.Name
                    $hayPages = if ($t.scope -eq 'lang') { @($pages | Where-Object { $_.Lang -eq $c }) } else { $guides }
                    if ($hayPages.Count -eq 0) { continue }
                    $hay = ($hayPages | ForEach-Object { Page-FileText $_.File }) -join ' '
                    $hit = @($prop.Value | Where-Object { $hay.IndexOf($_, [StringComparison]::OrdinalIgnoreCase) -ge 0 })
                    if ($hit.Count -eq 0) {
                        Problem "termbase: '$($t.id)' approved form for '$c' appears on no page of its scope: $($prop.Value -join ' / ')"
                    }
                }
                foreach ($c in $forbiddenByLocale.Keys) {
                    $hayPages = if ($t.scope -eq 'lang') { @($pages | Where-Object { $_.Lang -eq $c }) } else { $guides }
                    $hay = ($hayPages | ForEach-Object { Page-FileText $_.File }) -join ' '
                    foreach ($bad in $forbiddenByLocale[$c]) {
                        if ($hay.IndexOf($bad, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                            Problem "termbase: forbidden variant of '$($t.id)' in pages of '$c': $bad"
                        }
                    }
                }
            }
            # rule 1: the glossary defines every term, and only termbase terms
            if ($glossaryHtml -and $glossaryHtml -notmatch "data-term=`"$($t.id)`"") {
                Problem "glossary.html does not define termbase term '$($t.id)'"
            }
        }
        if ($glossaryHtml) {
            foreach ($m in [regex]::Matches($glossaryHtml, 'data-term="([^"]+)"')) {
                $id = $m.Groups[1].Value
                $known = @($tb.terms | Where-Object { $_.id -eq $id })
                if ($known.Count -eq 0) { Problem "glossary.html defines '$id', which is not a termbase term" }
            }
        }
    } catch { Exit-Verdict 'Test-SiteQuality' 2 "site-termbase.json is unreadable: $($_.Exception.Message)" }
}

# --- rule 11: the interface's words in the guides (SITE-REPRESENTATION rule 8, specification 157 T-2) ---------------
# A bold name on a guide page must be the program's own string in that language (src/Localization, the Share Manager's
# tables) or be listed in the termbase's uiNames as not-an-interface-name; an exemption no guide uses any more fails too.
if ($tb -and $tb.uiNames) {
    . (Join-Path $PSScriptRoot 'lib\UiStrings.ps1')
    $uiSets = Get-UiStrings $Root
    $exempt = @{ any = @($tb.uiNames.any); en = @($tb.uiNames.en); ru = @($tb.uiNames.ru); uk = @($tb.uiNames.uk) }
    # A guide rendered from a one-source page is read in its source, where the three languages are still marked.
    $guidePages = @($pages | Where-Object { $_.Lang -eq 'en' -and ($_.Kind -eq 'guide' -or ($_.Kind -eq 'root' -and $_.File -eq 'publish-folders-android.html')) } |
        ForEach-Object { $src = SiblingSourceOf $_.File; if ($src) { $src } else { $_.File } })
    foreach ($miss in (Get-GuideUiMisses $Root $guidePages $uiSets $exempt)) {
        $f = $miss -split '\|', 3
        Problem "$($f[0]) ($($f[1])): bold name '$($f[2])' is not a string of the program in that language and is not listed as an exemption in site-termbase.json uiNames (rule 11)"
    }
    foreach ($lang in 'any', 'en', 'ru', 'uk') {
        foreach ($e in $exempt[$lang]) {
            $used = if ($lang -eq 'any') { ($script:UiSeen.Contains("en|$e")) -or ($script:UiSeen.Contains("ru|$e")) -or ($script:UiSeen.Contains("uk|$e")) } else { $script:UiSeen.Contains("$lang|$e") }
            if (-not $used) { Problem "site-termbase.json uiNames.${lang}: '$e' is not bold on any guide page any more - remove the exemption (rule 11)" }
        }
    }
}
# --- rule 8: full width (owner decision 2026-10-06, restating PAGE-CONTENT "Layout contract") --
# Every page uses the whole width of the screen. A page, its header, its footer, its headings and its
# text carry no fixed measure (px/ch/rem cap) and no `--wide` other than 100%: narrow measures belong
# inside a card or a callout, never to the page. This is the check that stops the centred column
# from coming back through a new page, a new template or a copied rule.
$widthCorpus = [System.Collections.Generic.List[string]]::new()
foreach ($p in $pages) { $widthCorpus.Add($p.File) }
$widthCorpus.Add('404.html')
$docsHtmlFiles | ForEach-Object { $widthCorpus.Add("docs/$($_.name)") }
$widthCorpus.Add('assets/fms-site.css')
$widthCorpus.Add('assets/fms-buttons.css')
$pageLevelSelector = '(?i)(^|[\s>+~,])(html|body|main|header|footer|h1|h2|\.container|\.wrap|\.site-header|\.site-footer|\.hero|\.hero-copy|\.lead|\.lead-narrow|\.sec-head|\.section|\.section-desc|\.get|\.gloss|\.tech-links|\.download-section)(?![\w-])'
foreach ($rel in $widthCorpus) {
    $fullPath = SiteDiskPath $rel
    $fpFull = [IO.Path]::GetFullPath($fullPath)
    if (-not $stubTextCache.ContainsKey($fpFull) -and -not (Test-FileDoPath -Path $fullPath -PathType Leaf)) { continue }
    $raw = Read-CachedSiteText $fullPath
    $css = if ($rel -like '*.css') { $raw } else {
        (@([regex]::Matches($raw, '(?is)<style\b[^>]*>(.*?)</style>') | ForEach-Object { $_.Groups[1].Value })) -join "`n"
    }
    $css = [regex]::Replace($css, '(?s)/\*.*?\*/', ' ')
    foreach ($m in [regex]::Matches($css, '(?i)(?<![\w-])--wide\s*:\s*([^;}]+)')) {
        if ($m.Groups[1].Value.Trim() -notmatch '^(100%|none)$') {
            Problem "${rel}: --wide is '$($m.Groups[1].Value.Trim())' - the page uses the full screen width (rule 8)"
        }
    }
    foreach ($rule in [regex]::Matches($css, '([^{}]+)\{([^{}]*)\}')) {
        $sel = $rule.Groups[1].Value.Trim()
        if ($sel -notmatch $pageLevelSelector) { continue }
        foreach ($d in [regex]::Matches($rule.Groups[2].Value, '(?i)(?<![\w-])max-width\s*:\s*([^;]+)')) {
            $v = $d.Groups[1].Value.Trim()
            if ($v -notmatch '^(none|100%|100vw|var\(--wide\)|calc\(\s*100%.*)$') {
                Problem "${rel}: '$sel' caps its width at '$v' - page-level text, header and footer use the full screen width (rule 8)"
            }
        }
    }
    foreach ($m in [regex]::Matches($raw, '(?i)\bstyle\s*=\s*"[^"]*max-width\s*:\s*([^";]+)')) {
        $v = $m.Groups[1].Value.Trim()
        if ($v -notmatch '^(none|100%|100vw|var\(--wide\)|calc\(\s*100%.*)$') { Problem "${rel}: an inline style caps a width at '$v' (rule 8)" }
    }
}

# --- rule 10 / rule 9: the in-page locale floor (specification 151) ---------------
# A page that switches language in-page (data-l spans or blocks) carries the core three, in the same number, and its
# language control offers exactly the languages the page has. The landing and the trust page are generated per
# locale and are held by Build-SitePages -Check, so only the guides, the reference pages, the edition page and
# the privacy page are read here.
foreach ($p in ($pages | Where-Object { $_.Lang -eq 'en' -and $_.Kind -in 'root', 'guide', 'privacy' })) {
    $h = Page-Html $p.File
    $n = @{}
    foreach ($code in 'en', 'ru', 'ua') { $n[$code] = ([regex]::Matches($h, "\sdata-l=`"$code`"")).Count }
    if (($n['en'] + $n['ru'] + $n['ua']) -eq 0) { continue }
    foreach ($code in 'ru', 'ua') {
        if ($n[$code] -ne $n['en']) { Problem "$($p.File): $($n[$code]) '$code' in-page blocks against $($n['en']) in English - the core three (en, ru, uk) must all be complete (rule 10)" }
    }
    $buttons = @([regex]::Matches($h, 'data-setlang="([a-z]+)"') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
    $have = @('en', 'ru', 'ua' | Where-Object { $n[$_] -gt 0 })
    if (($buttons -join ',') -ne (($have | Sort-Object) -join ',')) { Problem "$($p.File): the language control offers [$($buttons -join ', ')] but the page carries [$($have -join ', ')] (rule 9)" }
}

# --- rule 9: keyboard and landmarks (SITE-EXPERIENCE rules 15 and 16, specification 152) ---------
# Every page: a skip link as the first link of the body that leads to the one main; a labelled nav; a lang attribute equal
# to the page's language (a page that switches language in-page must set it when it switches); dir=rtl for ar and ur.
foreach ($p in $pages) {
    $h = Page-Html $p.File
    $b = $h.IndexOf('<body')
    if ($b -lt 0) { Problem "$($p.File): no <body> (rule 9)"; continue }
    $body = $h.Substring($b)
    $first = [regex]::Match($body, '<a\b[^>]*>')
    if (-not $first.Success -or $first.Value -notmatch 'class="skip-link"') { Problem "$($p.File): the skip link is not the first link of the page (rule 9)" }
    else {
        $target = [regex]::Match($first.Value, 'href="#([^"]+)"').Groups[1].Value
        $mains = [regex]::Matches($h, '<main\b[^>]*>')
        if ($mains.Count -ne 1) { Problem "$($p.File): $($mains.Count) <main> elements, expected exactly one (rule 9)" }
        elseif ($mains[0].Value -notmatch "\sid=`"$([regex]::Escape($target))`"") { Problem "$($p.File): the skip link leads to #$target but <main> does not carry that id (rule 9)" }
    }
    if ($h -notmatch '<nav\b[^>]*\saria-label(ledby)?="[^"]+"') { Problem "$($p.File): no labelled <nav> (rule 9)" }
    $htmlTag = [regex]::Match($h, '<html\b[^>]*>').Value
    $want = $p.Lang
    $have = [regex]::Match($htmlTag, '\slang="([^"]*)"').Groups[1].Value
    if ($have -ne $want) { Problem "$($p.File): <html lang=`"$have`"> but the page is in '$want' (rule 9)" }
    if (($h -match '\sdata-setlang=') -and ($h -notmatch "\.lang\s*=\s*v\s*===\s*'ua'|setAttribute\('lang'")) { Problem "$($p.File): the language control does not update <html lang> when it switches (rule 9)" }
    $rtl = $p.Lang -in 'ar', 'ur'
    if ($rtl -and $htmlTag -notmatch '\sdir="rtl"') { Problem "$($p.File): a right-to-left page without dir=`"rtl`" (rule 9)" }
}

# --- rules 12-15: the buttons and the site's controls (BUTTONS 2.0 sections 2-4, PAGE-STYLE 4.3 and 4.4) -----------------
# One corpus for the four: every HTML page the site serves from its own tree - the root pages (the redirect stubs and the
# host's 404 included), docs/*.html and the generated lang/<code> renders. assets/help/*.html is a separate help surface and
# is not read here. The vendored assets/sza-kit.css is byte-identical to the kit and is never read: it still defines the
# retired classes, which is why the rules look at what the PAGES and the site's own stylesheets use.
$ctlHtml = [ordered]@{}
$ctlRels = [System.Collections.Generic.List[string]]::new()
$siteHtmlFiles | Sort-Object name | ForEach-Object { $ctlRels.Add($_.name) }
$docsHtmlFiles | Sort-Object name | ForEach-Object { $ctlRels.Add("docs/$($_.name)") }
foreach ($c in ($codes | Where-Object { $_ -ne 'en' })) { foreach ($k in 'index', 'trust') { $ctlRels.Add("$LangDir/$c/$k.html") } }
foreach ($rel in $ctlRels) {
    $fp = SiteDiskPath $rel
    if ($htmlCache.ContainsKey($rel) -or (Test-FileDoPath -Path $fp -PathType Leaf)) { $ctlHtml[$rel] = Page-Html $rel }
}
# The stylesheets the site owns plus every page's inline <style>, comments removed: label -> css text.
$ctlCss = [ordered]@{}
foreach ($rel in 'assets/fms-site.css', 'assets/fms-buttons.css') {
    $fp = Join-Path $Root $rel
    if ($stubTextCache.ContainsKey([IO.Path]::GetFullPath($fp)) -or (Test-FileDoPath -Path $fp -PathType Leaf)) {
        $ctlCss[$rel] = [regex]::Replace((Read-CachedSiteText $fp), '(?s)/\*.*?\*/', ' ')
    }
}
foreach ($rel in $ctlHtml.Keys) {
    $styles = (@([regex]::Matches($ctlHtml[$rel], '(?is)<style\b[^>]*>(.*?)</style>') | ForEach-Object { $_.Groups[1].Value })) -join "`n"
    if ($styles) { $ctlCss["$rel <style>"] = [regex]::Replace($styles, '(?s)/\*.*?\*/', ' ') }
}
function Get-PlainText([string]$html) { [Net.WebUtility]::HtmlDecode(([regex]::Replace(([regex]::Replace($html, '(?is)<svg\b.*?</svg>', ' ')), '<[^>]+>', ' '))).Trim() }
$typedArrows = '[' + [string][char]0x2192 + [char]0x2197 + [char]0x279A + [char]0x21D7 + [char]0x2198 + [char]0x2B08 + ']'

# --- rule 12: the retired button classes ----------------------------------------------------------------------
# `btn-gold` was a third colour role and is retired (PAGE-STYLE 4.4, Q-5 of docs/guides/UNIFIED_UI_CONTRACTS.md); `btn-sm`
# was a second density in the same panel. A page names `btn` plus at most one of `btn-primary` / `btn-ghost`.
foreach ($rel in $ctlHtml.Keys) {
    foreach ($m in [regex]::Matches($ctlHtml[$rel], '(?i)\bclass\s*=\s*"[^"]*(?<![\w-])(btn-gold|btn-sm)(?![\w-])[^"]*"')) {
        Problem "${rel}: class '$($m.Groups[1].Value)' is retired - one accent button per view and one density per panel (BUTTONS 2.0 section 2, PAGE-STYLE 4.4) (rule 12)"
    }
}
foreach ($src in $ctlCss.Keys) {
    if ($ctlCss[$src] -match '(?<![\w-])\.btn-gold(?![\w-])') { Problem "${src}: a .btn-gold rule - the class is retired (rule 12)" }
}

# --- rule 13: button geometry and motion in the stylesheets the site owns ---------------------------------------
# Radius is the contract's 4 (never a pill, never --radius-pill), a button never lifts or glows on hover, and a button is as
# wide as its caption (BUTTONS 2.0 section 2 rules 1 and 2): no width:100%, no flex growth, no stretch.
function Test-PillRadius([string]$v) {
    if ($v -match 'radius-pill') { return $true }
    foreach ($t in [regex]::Matches($v, '(?<n>\d+(?:\.\d+)?)\s*(?<u>px|rem|em|%)')) {
        $n = [double]::Parse($t.Groups['n'].Value, [Globalization.CultureInfo]::InvariantCulture)
        switch ($t.Groups['u'].Value) {
            'px' { if ($n -gt 12) { return $true } }
            '%' { if ($n -ge 25) { return $true } }
            default { if ($n -gt 0.75) { return $true } }
        }
    }
    return $false
}
$buttonSelector = '(?<![\w-])\.(btn(-primary|-ghost|-sm|-gold)?|theme-btn)(?![\w-])'
foreach ($src in $ctlCss.Keys) {
    foreach ($rule in [regex]::Matches($ctlCss[$src], '([^{}]+)\{([^{}]*)\}')) {
        $sel = ($rule.Groups[1].Value -replace '\s+', ' ').Trim()
        $body = $rule.Groups[2].Value
        if ($sel -match $buttonSelector) {
            foreach ($d in [regex]::Matches($body, '(?i)(?<![\w-])border-radius\s*:\s*([^;]+)')) {
                if (Test-PillRadius $d.Groups[1].Value) { Problem "${src}: '$sel' has a pill radius '$($d.Groups[1].Value.Trim())' - the button radius is the contract's 4 (rule 13)" }
            }
            if ($body -match '(?i)--radius-pill') { Problem "${src}: '$sel' uses --radius-pill (rule 13)" }
            foreach ($d in [regex]::Matches($body, '(?i)(?<![\w-])(?:min-)?width\s*:\s*(?:100%|100vw|100vi)|(?<![\w-])flex\s*:\s*[1-9]\b|(?<![\w-])flex-grow\s*:\s*[1-9]|(?<![\w-])(?:align|justify)-self\s*:\s*stretch')) {
                Problem "${src}: '$sel' stretches ('$($d.Value.Trim())') - a button is as wide as its caption (rule 13)"
            }
        }
        if ($sel -match ':hover') {
            foreach ($d in [regex]::Matches($body, '(?i)(?<![\w-])transform\s*:\s*([^;]+)')) {
                $v = ($d.Groups[1].Value -replace '!important', '').Trim()
                if ($v -ne 'none') { Problem "${src}: '$sel' moves on hover ('$v') - no hover lift (rule 13)" }
            }
            if ($body -match '(?i)(?<![\w-])translate\s*:') { Problem "${src}: '$sel' translates on hover (rule 13)" }
            foreach ($d in [regex]::Matches($body, '(?i)(?<![\w-])box-shadow\s*:\s*([^;]+)')) {
                $v = ($d.Groups[1].Value -replace '!important', '').Trim()
                if ($v -ne 'none') { Problem "${src}: '$sel' adds a shadow on hover ('$v') - no hover glow (rule 13)" }
            }
        }
    }
}
foreach ($rel in $ctlHtml.Keys) {
    foreach ($m in [regex]::Matches($ctlHtml[$rel], '(?i)<(?:a|button)\b[^>]*\bclass\s*=\s*"[^"]*(?<![\w-])btn(?![\w-])[^"]*"[^>]*\bstyle\s*=\s*"[^"]*(?<![\w-])width\s*:\s*100%')) {
        Problem "${rel}: a button stretched by an inline width:100% (rule 13)"
    }
}

# --- rule 14: the external-destination marker (BUTTONS 2.0 section 2 rule 3) ------------------------------------
# Every target="_blank" link: rel carries noopener and noreferrer; its caption has no typed arrow; its accessible name says
# that it opens in a new tab (a screen-reader span holding `externalLabel` of scripts/site-copy.json in the page's language,
# or in the language of the link when the link is one language of an in-page trio); and assets/fms-buttons.css draws the
# vector marker for every such link, mirrored for right-to-left.
$extRx = [regex]::new('<a\b(?<attrs>[^>]*\btarget="_blank"[^>]*)>(?<inner>.*?)</a>', [System.Text.RegularExpressions.RegexOptions]::Singleline -bor [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
$extCount = 0
foreach ($rel in $ctlHtml.Keys) {
    $pageCode = if ($rel -match "^$LangDir/([^/]+)/") { $Matches[1] } else { 'en' }
    $isTri = $ctlHtml[$rel] -match '\sdata-l="ru"'   # an English page that also carries ru and uk in-page
    foreach ($m in $extRx.Matches($ctlHtml[$rel])) {
        $extCount++
        $attrs = $m.Groups['attrs'].Value
        $inner = $m.Groups['inner'].Value
        $href = [regex]::Match($attrs, 'href="([^"]*)"').Groups[1].Value
        $relAttr = [regex]::Match($attrs, '\brel="([^"]*)"').Groups[1].Value
        if ($relAttr -notmatch '(^|\s)noopener(\s|$)' -or $relAttr -notmatch '(^|\s)noreferrer(\s|$)') { Problem "${rel}: the external link $href lacks rel=`"noopener noreferrer`" (rule 14)" }
        $at = $inner.IndexOf('<span class="sr-only">', [StringComparison]::Ordinal)
        if ($at -lt 0) { Problem "${rel}: the external link $href has no screen-reader text saying it opens in a new tab (rule 14)"; continue }
        $spoken = Get-PlainText $inner.Substring($at)
        $caption = Get-PlainText $inner.Substring(0, $at)
        if ($caption -match $typedArrows) { Problem "${rel}: the external link $href carries a typed arrow in its caption - the marker is drawn by assets/fms-buttons.css (rule 14)" }
        $want = if ($pageCode -ne 'en') { @($pageCode) }
                elseif ($attrs -match '\bdata-l="en"') { @('en') } elseif ($attrs -match '\bdata-l="ru"') { @('ru') } elseif ($attrs -match '\bdata-l="ua"') { @('uk') }
                elseif ($isTri) { @('en', 'ru', 'uk') } else { @('en') }
        foreach ($w in $want) {
            $label = [string]$copy.$w.externalLabel
            if (-not $label -or -not $spoken.Contains($label)) { Problem "${rel}: the external link $href does not say '$label' ($w) in its screen-reader text (rule 14)" }
        }
    }
}
$btnCssText = if ($ctlCss.Contains('assets/fms-buttons.css')) { $ctlCss['assets/fms-buttons.css'] } else { '' }
if ($btnCssText -notmatch '(?s)a\[target="_blank"\]::after\s*\{[^}]*mask[^}]*\}' -or $btnCssText -notmatch '(?s)a\[target="_blank"\]::after\s*\{[^}]*currentColor') {
    Problem 'assets/fms-buttons.css does not draw the external-destination marker (a[target="_blank"]::after with a mask in currentColor) (rule 14)'
}
if ($btnCssText -notmatch '\[dir="rtl"\]\s*a\[target="_blank"\]::after') { Problem 'assets/fms-buttons.css does not mirror the external-destination marker for right-to-left (rule 14)' }

# --- rule 15: the theme control and the current locale -------------------------------------------------------------
# PAGE-STYLE 4.3 (3.14) / BUTTONS 2.0 section 2 rule 4: the theme control is icon-only (app.theme glyph, no visible caption,
# no aria-pressed), carries localized aria-label and title (`themeToLight` / `themeToDark` of scripts/site-copy.json in all
# 13 columns), updates both in its script, and uses square padding:0 in assets/fms-buttons.css. The locale switcher marks the
# current language with aria-current.
$expectedColumns = 'ru', 'en', 'uk', 'de', 'it', 'es', 'fr', 'pt', 'ar', 'hi', 'bn', 'ur', 'zh'
foreach ($col in $expectedColumns) {
    if ($col -notin $codes) { Problem "scripts/site-copy.json has no '$col' column - all 13 languages are kept (rule 15)"; continue }
    foreach ($key in 'themeToLight', 'themeToDark', 'externalLabel') {
        if (-not [string]$copy.$col.$key) { Problem "scripts/site-copy.json: '$col' has no '$key' - the theme and external-link names are a key in every column (rule 15)" }
    }
    if ($copy.$col.PSObject.Properties['themeLabel']) { Problem "scripts/site-copy.json: '$col' still carries deprecated 'themeLabel' (rule 15)" }
}
if ($btnCssText -notmatch '(?s)(?<![\w,\.-])\.theme-btn\s*\{[^}]*\bpadding\s*:\s*0\b') {
    Problem 'assets/fms-buttons.css does not set padding:0 on .theme-btn for square icon-only sizing (rule 15)'
}
foreach ($rel in $ctlHtml.Keys) {
    $h = $ctlHtml[$rel]
    $pageCode = if ($rel -match "^$LangDir/([^/]+)/") { $Matches[1] } else { 'en' }
    $isTri = $h -match '\sdata-l="ru"'
    $btn = [regex]::Match($h, '(?is)<button\b(?<attrs>[^>]*\bid="themeBtn"[^>]*)>(?<inner>.*?)</button>')
    if ($btn.Success) {
        $a = $btn.Groups['attrs'].Value
        $inner = $btn.Groups['inner'].Value
        $shown = Get-PlainText $inner
        if ($shown) { Problem "${rel}: the theme control must be icon-only with no visible text, found '$shown' (rule 15)" }
        if ($inner -notmatch 'data-glyph="app\.theme"' -and $inner -notmatch '\bgi-theme\b') { Problem "${rel}: the theme control lacks the app.theme glyph (rule 15)" }
        if ($inner.Contains([string][char]0x25D0)) { Problem "${rel}: the theme control uses the forbidden Unicode substitute (rule 15)" }
        if ($a -match '\baria-pressed=') { Problem "${rel}: the icon-only action-naming theme control must not carry aria-pressed (rule 15)" }
        $wantToLight = [string]$copy.$pageCode.themeToLight
        $ariaM = [regex]::Match($a, '\baria-label="([^"]*)"')
        $titleM = [regex]::Match($a, '\btitle="([^"]*)"')
        $ariaVal = if ($ariaM.Success) { [Net.WebUtility]::HtmlDecode($ariaM.Groups[1].Value) } else { '' }
        $titleVal = if ($titleM.Success) { [Net.WebUtility]::HtmlDecode($titleM.Groups[1].Value) } else { '' }
        if (-not $ariaVal) { Problem "${rel}: the theme control has no aria-label (rule 15)" }
        elseif ($wantToLight -and $ariaVal -ne $wantToLight) { Problem "${rel}: the theme control aria-label '$ariaVal' does not match '$wantToLight' ($pageCode) (rule 15)" }
        if (-not $titleVal) { Problem "${rel}: the theme control has no title (rule 15)" }
        elseif ($wantToLight -and $titleVal -ne $wantToLight) { Problem "${rel}: the theme control title '$titleVal' does not match '$wantToLight' ($pageCode) (rule 15)" }
        if ($h -notmatch "(?s)getElementById\('themeBtn'\).{0,900}?setAttribute\('aria-label'") { Problem "${rel}: the page's script does not keep the theme control's aria-label in step (rule 15)" }
        if ($h -notmatch "(?s)getElementById\('themeBtn'\).{0,900}?setAttribute\('title'") { Problem "${rel}: the page's script does not keep the theme control's title in step (rule 15)" }
        $want = if ($pageCode -ne 'en') { @($pageCode) } elseif ($isTri) { @('en', 'ru', 'uk') } else { @('en') }
        foreach ($w in $want) {
            foreach ($k in 'themeToLight', 'themeToDark') {
                $v = [string]$copy.$w.$k
                if ($v -and -not $h.Contains($v)) { Problem "${rel}: the page script does not carry '$v' ($w.$k) for theme toggle updates (rule 15)" }
            }
        }
    }
    # Every landing is one language on its own address (the English root since ticket 207 F9), so its locale links are plain
    # links and the current one carries aria-current. The other English root pages still switch in-page with buttons.
    if ($pageCode -ne 'en' -or $rel -eq 'index.html') {
        foreach ($anchor in [regex]::Matches($h, '<a\b[^>]*\bclass="on"[^>]*>')) {
            if ($anchor.Value -notmatch '\baria-current=') { Problem "${rel}: the current-locale link $($anchor.Value) has no aria-current (rule 15)" }
        }
        if ($h -notmatch ('<a\b(?=[^>]*\bhreflang="' + [regex]::Escape($pageCode) + '")(?=[^>]*\baria-current=)[^>]*>')) { Problem "${rel}: no locale link for '$pageCode' carries aria-current (rule 15)" }
    }
}

# --- rule 16: the collapsible group (COLLAPSIBLE-GROUP 1.1 sections 3 and 4) ----------------------------------------
# `details.sec` is the site's group. The kit (byte-identical, never edited) gives it a trailing action chevron, side padding on
# the card and no header colour, so assets/fms-buttons.css answers it: a LEADING filled state triangle (mask, currentColor, open =
# down, right-to-left mirrored by [dir="rtl"] and by :dir(rtl)), a header background, 4 px corners, the --btn-min target, a visible
# focus ring, and the kit's chevron switched off. The side inset lives on the body children and not on `details.sec`, because
# padding on the card narrows the summary and the whole header is the hit area. The caption of a generated locale's all-features
# group is "<name> - <featuresLabel>" in the page's own language (`featuresLabel` of scripts/site-copy.json).
$groupCss = $btnCssText
function Get-CssRules([string]$css) {
    foreach ($r in [regex]::Matches($css, '([^{}]+)\{([^{}]*)\}')) {
        [pscustomobject]@{ Selectors = @(($r.Groups[1].Value -replace '\s+', ' ').Trim() -split '\s*,\s*' | Where-Object { $_ }); Body = $r.Groups[2].Value }
    }
}
$adapterRules = @(Get-CssRules $groupCss)
function Find-GroupRule([string]$selectorPattern, [string]$bodyPattern) {
    foreach ($r in $adapterRules) {
        foreach ($s in $r.Selectors) { if ($s -match $selectorPattern -and $r.Body -match $bodyPattern) { return $true } }
    }
    return $false
}
if (-not (Find-GroupRule '^details\.sec>summary::before$' '(?is)mask\s*:[^;]*url\(') -or -not (Find-GroupRule '^details\.sec>summary::before$' '(?i)background-color\s*:\s*currentColor')) {
    Problem 'assets/fms-buttons.css does not draw the leading state triangle of details.sec>summary (::before with a mask in currentColor) (rule 16)'
}
if (-not (Find-GroupRule '^details\.sec\[open\]>summary::before$' '(?i)transform\s*:\s*rotate\(90deg\)')) {
    Problem 'assets/fms-buttons.css does not turn the group marker down when the group is open (details.sec[open]>summary::before, rotate(90deg)) (rule 16)'
}
foreach ($rtl in '\[dir="rtl"\]', ':dir\(rtl\)') {
    if (-not (Find-GroupRule ('^' + $rtl + ' details\.sec>summary::before$') '(?i)transform\s*:\s*scaleX\(-1\)')) {
        Problem "assets/fms-buttons.css does not mirror the closed group marker for right-to-left ($($rtl -replace '\\', '') details.sec>summary::before, scaleX(-1)) (rule 16)"
    }
    if (-not (Find-GroupRule ('^' + $rtl + ' details\.sec\[open\]>summary::before$') '(?i)transform\s*:\s*rotate\(90deg\)')) {
        Problem "assets/fms-buttons.css lets the right-to-left mirror override the open group marker ($($rtl -replace '\\', '') details.sec[open]>summary::before must stay rotate(90deg)) (rule 16)"
    }
}
if (-not (Find-GroupRule '^details\.sec>summary$' '(?i)background\s*:\s*var\(--group-head-bg\)')) { Problem 'assets/fms-buttons.css gives the group header no background of its own (details.sec>summary, background: var(--group-head-bg)) (rule 16)' }
if (-not (Find-GroupRule '^details\.sec>summary$' '(?i)min-height\s*:\s*var\(--btn-min\)')) { Problem 'assets/fms-buttons.css does not size the group header from --btn-min (32 pointer, 48 coarse) (rule 16)' }
if (-not (Find-GroupRule '^details\.sec>summary$' '(?i)border-radius\s*:\s*var\(--group-radius\)') -or $groupCss -notmatch '--group-radius\s*:\s*4px') { Problem 'assets/fms-buttons.css does not give the group header 4 px corners (--group-radius) (rule 16)' }
if (-not (Find-GroupRule '^details\.sec>summary:focus-visible$' '(?i)outline\s*:')) { Problem 'assets/fms-buttons.css has no visible keyboard focus for the group header (details.sec>summary:focus-visible) (rule 16)' }
if (-not (Find-GroupRule '^details\.sec>summary::after$' '(?i)content\s*:\s*none')) { Problem 'assets/fms-buttons.css does not switch the kit''s trailing chevron off (details.sec>summary::after, content: none) (rule 16)' }
if (-not (Find-GroupRule '^details\.sec$' '(?i)(?<![\w-])padding\s*:\s*0\s*(;|$)')) { Problem 'assets/fms-buttons.css does not clear the kit''s side padding on details.sec - the summary must span the card (rule 16)' }

# No stylesheet the site owns (the page layer, the adapter, the inline <style> of a page) styles a trailing chevron on the group
# header, and none pads the card itself.
foreach ($src in $ctlCss.Keys) {
    foreach ($r in (Get-CssRules $ctlCss[$src])) {
        foreach ($s in $r.Selectors) {
            if ($s -match 'details\.sec(\[open\])?\s*>\s*summary\s*::?after') {
                if (($r.Body -replace '\s', '') -notmatch '^((content:none|display:none);?)+$') {
                    Problem "${src}: '$s' styles a trailing chevron on the group header - the marker is the leading triangle, and the only rule allowed here switches the kit's chevron off (rule 16)"
                }
            }
            if ($s -match '(^|[\s>+~])details\.sec(\.[\w-]+|\[[^\]]*\]|:[\w-]+)*$') {
                foreach ($d in [regex]::Matches($r.Body, '(?i)(?<![\w-])(padding(?:-left|-right|-inline(?:-start|-end)?)?)\s*:\s*([^;}]+)')) {
                    $v = ($d.Groups[2].Value -replace '!important', '').Trim()
                    if ($v -notmatch '^0(px|rem|em)?(\s+0(px|rem|em)?)*$') { Problem "${src}: '$s' sets $($d.Groups[1].Value): $v on the group card - the summary would no longer span it; inset the body children instead (rule 16)" }
                }
            }
        }
    }
}

# The localized caption word, in every column and on every generated locale page.
foreach ($col in $expectedColumns) {
    if ($col -in $codes -and -not [string]$copy.$col.featuresLabel) { Problem "scripts/site-copy.json: '$col' has no 'featuresLabel' - the all-features group names itself in the page's language (rule 16)" }
}
foreach ($c in ($codes | Where-Object { $_ -ne 'en' })) {
    $rel = "$LangDir/$c/index.html"
    if (-not $ctlHtml.Contains($rel)) { continue }
    $label = [string]$copy.$c.featuresLabel
    $sm = [regex]::Match($ctlHtml[$rel], '(?is)<details\b[^>]*\bid="all-features"[^>]*>\s*<summary\b[^>]*>(?<inner>.*?)</summary>')
    if (-not $sm.Success) { Problem "${rel}: no all-features group (rule 16)"; continue }
    $caption = Get-PlainText $sm.Groups['inner'].Value
    if (-not $label -or -not $caption.EndsWith(" - $label", [StringComparison]::Ordinal)) { Problem "${rel}: the all-features group caption '$caption' does not end with ' - $label' ($c) (rule 16)" }
    if ($label -ne [string]$copy.en.featuresLabel -and $caption -match ' - Features$') { Problem "${rel}: the all-features group caption still carries the English word (rule 16)" }
}

# --- verdict ---------------------------------------------------------------------
# Ticket 183, PAGE-STYLE 4.1b/4.2: every landing keeps the unlocalized brand,
# the primary RU/EN/UA switch and a separate code row for the other locales.
$productSource = Read-FileDoText -Path (Join-Path $Root 'src/ProductNames.vb') -MaxBytes '4MB'
$fullProductName = [regex]::Match($productSource, 'Public Const Full As String = "([^"]+)"').Groups[1].Value
if (-not $fullProductName) { Problem 'ProductNames.Full could not be read (landing identity)' }
foreach ($p in @($pages | Where-Object { $_.Kind -eq 'landing' })) {
    $h = Page-Html $p.File
    $identity = [regex]::Match($h, '<p class="product-name"[^>]*>(.*?)</p>').Groups[1].Value
    if ([Net.WebUtility]::HtmlDecode($identity) -cne $fullProductName) { Problem "$($p.File): the landing identity does not use ProductNames.Full" }
    $header = [regex]::Match($h, '(?s)<header\b.*?</header>').Value
    $segment = [regex]::Match($header, '(?s)<div class="seg"[^>]*>(.*?)</div>').Groups[1].Value
    $primary = @([regex]::Matches($segment, '>(RU|EN|UA)</(?:button|a)>') | ForEach-Object { $_.Groups[1].Value })
    if (($primary -join ',') -cne 'RU,EN,UA') { Problem "$($p.File): the primary language switch must be RU,EN,UA" }
    if ($header -match 'class="lang-menu"') { Problem "$($p.File): a landing must use the segmented switch, not the documentation picker" }
    $languageRow = [regex]::Match($h, '(?s)<nav class="container language-row"[^>]*>(.*?)</nav>')
    if (-not $languageRow.Success -or $languageRow.Index -gt $h.IndexOf('<h1')) { Problem "$($p.File): language codes must stand below the header and before the outcome"; continue }
    $listed = @([regex]::Matches($languageRow.Value, '<a\b[^>]*hreflang="([a-z]+)"[^>]*>([A-Z]{2})</a>'))
    $want = if ($p.Lang -eq 'en') { @($codes | Where-Object { $_ -notin 'ru','en','uk' }) } else { @('ru','en','uk') + @($codes | Where-Object { $_ -notin 'ru','en','uk' }) }
    $have = @($listed | ForEach-Object { $_.Groups[1].Value })
    if (($have -join ',') -cne ($want -join ',')) { Problem "$($p.File): the landing language row has missing, reordered or duplicate locales" }
    foreach ($entry in $listed) {
        $iso = $entry.Groups[1].Value
        $label = if ($iso -eq 'uk') { 'UA' } else { $iso.ToUpperInvariant() }
        if ($entry.Groups[2].Value -cne $label) { Problem "$($p.File): language $iso must read $label" }
        if ($iso -notin 'ru','en','uk' -and $entry.Value -match 'localStorage') { Problem "$($p.File): an extra locale must not overwrite sza-lang" }
    }
}

if ($stray.Count -gt 0) { $problems.Add("undeclared folders under ${LangDir}/: $($stray -join ', ')") }
if ($problems.Count -gt 0) {
    $problems | ForEach-Object { Write-Host "  - $_" }
    Exit-Verdict 'Test-SiteQuality' 1 "$($problems.Count) defect(s): $($pages.Count) pages, $linkCount links, $imgCount images"
}
Exit-Verdict 'Test-SiteQuality' 0 "$($pages.Count) pages, $linkCount links, $imgCount images, $($codes.Count) locales, rules 1-7, the guides' interface words, the full-width rule, the keyboard-and-landmarks rule and the button rules 12-15 (retired classes, geometry and motion, external marker, icon-only theme control and current locale) and the collapsible-group rule 16 (leading marker with right-to-left mirror, no trailing chevron, no card padding, localized caption) held"
