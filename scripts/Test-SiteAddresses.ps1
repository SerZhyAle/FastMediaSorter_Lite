<#
.SYNOPSIS
    Resolve every address of the product site that something outside the site holds, against the
    page set, offline (ticket 150, SITE-STRUCTURE rule 8).

.DESCRIPTION
    The programs, the installer, the winget manifests, the release body, the Store listing and the
    READMEs all hold addresses of the site. scripts/site-addresses.jsonl is the one list of them:

      {"group": ..}     one record per page group - the form its locale sibling takes
                        ("lang/<code>/trust.html", or null when the group has none) and whether
                        the group is in sitemap.xml. This is the single statement of that form.
      {"address": ..}   one record per (address, holder): the address, the file that holds it,
                        the page group (kind), and how the holder carries it:
                          literal   (default) the address appears verbatim in the holder;
                          built     the holder assembles it at run time - "fragment" is the text
                                    that must appear in the holder instead (a program constant
                                    is compared with this list by the unit tests as well);
                          external  the holder is outside the tree (the Store listing): the
                                    address is resolved, the holder is not read.
      {"released": ..}  one record per page a release has carried (SITE-STRUCTURE 0.4 section 8 D,
                        "from the release that first carries a page, its address and its anchors do not
                        change"): "with" is the first release tag that carried the page and "anchors"
                        maps each section anchor - an id the page's own links or an outside surface name
                        (section 8 F) - to the first release tag that carried it. A page's address and
                        anchors may be added freely until a release carries them; the record is appended
                        in the release that first carries a page or an anchor, and never edited after.

    Judged, over the current files on disk and with no network:

      1  the list parses, every record has its fields, no (address, holder) is listed twice, every
         kind names a declared group;
      2  every address is on the site's base URL and resolves to a page the generated set holds:
         a file on disk (a path ending in "/" is its index.html), in sitemap.xml when the group
         says so, and - when the address carries a "#anchor" - an id or name on that page. A query
         string is not part of the address;
      3  the locale-sibling form of each declared group holds: a group with a
         "locale" form has each page for its declared languages or the full site locale set, on disk and in
         the sitemap;
      4  every holder that is a file exists and carries its address (literal) or its fragment
         (built);
      5  completeness: every address of the site found in the holder files (src, publishing,
         .github, the READMEs, assets/help) is listed for that holder - a new address cannot
         arrive without a line here;
      6  released addresses: every "released" record names an address on the site that still
         resolves to a page file, is listed once, carries a release tag of the form vYY.M.D.HHmm, and
         each of its anchors is still an id or name on that page and no earlier than the page.

    -Live is the separate, hand-run mode: it then requests each distinct address from the published
    site (GET, redirects followed) and fails on any answer that is not 200; for a released page it
    also reads the answer and fails on a recorded anchor the published page no longer has. No answer
    at all (offline, DNS) is COULD NOT VERIFY, never a pass. It is never part of a test run or the
    release preflight: the pages go live from main, so a request before the push would judge the
    previous publication.

    Ends in the shared one-line verdict (CHECK-VERDICT): exit 0 PASS / 1 FAIL / 2 COULD NOT VERIFY.

.PARAMETER Root
    The tree to judge (default: this repository). The fixture self-test points it at a tiny tree.

.PARAMETER List
    The address list (default: scripts/site-addresses.jsonl under -Root).

.PARAMETER Live
    Also request every distinct address from the published site.
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$List = '',
    [switch]$Live
)
$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'Test-SiteAddresses' 2 'the check could not complete' }
$Root = [IO.Path]::GetFullPath($Root)
if (-not $List) { $List = Join-Path $Root 'scripts/site-addresses.jsonl' }
Write-Subject 'Test-SiteAddresses' "the addresses of the site held outside it, resolved against the page set; $(Get-TreeLabel $Root)"

$BaseUrl = 'https://serzhyale.github.io/FastMediaSorter_Lite/'   # keep in step with SitePages.SiteRoot and Build-SitePages.ps1
$SiteDir = 'site'
$SiteRoot = Join-Path $Root $SiteDir
$LangDir = 'lang'

$requiredInputs = @($List, (Join-Path $SiteRoot 'sitemap.xml'), (Join-Path $Root 'scripts/site-copy.json'))
$inputCheck = (Test-FileDoPaths -Path $requiredInputs).paths
for ($i = 0; $i -lt $requiredInputs.Count; $i++) {
    if (-not $inputCheck[$i].exists) { Exit-Verdict 'Test-SiteAddresses' 2 "missing input: $($requiredInputs[$i])" }
}

$problems = [Collections.Generic.List[string]]::new()
function Problem([string]$message) { $problems.Add($message) }

$leafCache = [Collections.Generic.Dictionary[string, bool]]::new([StringComparer]::OrdinalIgnoreCase)
function Test-CachedLeaf([string]$path) {
    $fp = [IO.Path]::GetFullPath($path)
    if (-not $leafCache.ContainsKey($fp)) { $leafCache[$fp] = Test-FileDoPath -Path $fp -PathType Leaf }
    return $leafCache[$fp]
}
$holderTextCache = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::OrdinalIgnoreCase)
function Warm-HolderTextCache([string[]]$paths) {
    $missing = [Collections.Generic.List[string]]::new()
    $seenWarm = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($p in $paths) {
        if ([string]::IsNullOrWhiteSpace($p)) { continue }
        $fp = [IO.Path]::GetFullPath($p)
        if (-not $holderTextCache.ContainsKey($fp) -and $seenWarm.Add($fp)) { $missing.Add($fp) }
    }
    if ($missing.Count -eq 0) { return }
    $loaded = Read-FileDoTexts -Path $missing.ToArray() -Encoding 'utf-8' -MaxBytes '16MB' -AllowMissing
    foreach ($kv in $loaded.GetEnumerator()) { $holderTextCache[$kv.Key] = $kv.Value }
}
function Read-CachedText([string]$path) {
    $fp = [IO.Path]::GetFullPath($path)
    if (-not $holderTextCache.ContainsKey($fp)) { $holderTextCache[$fp] = Read-FileDoText -Path $fp -Encoding 'utf-8' -MaxBytes '16MB' }
    return $holderTextCache[$fp]
}

# --- the list -------------------------------------------------------------------------------------
$groups = @{}
$entries = [Collections.Generic.List[object]]::new()
$releasedRecords = [Collections.Generic.List[object]]::new()
$seenPair = @{}
$lineNo = 0
foreach ($raw in (Read-FileDoLines -Path $List -Encoding 'utf-8' -MaxBytes '8MB')) {
    $lineNo++
    if (-not $raw.Trim() -or $raw.TrimStart().StartsWith('#')) { continue }
    try { $r = $raw | ConvertFrom-Json } catch { Problem "line ${lineNo}: not valid JSON"; continue }
    if ($r.PSObject.Properties['group']) {
        if (-not "$($r.group)".Trim()) { Problem "line ${lineNo}: group record without a name"; continue }
        if ($groups.ContainsKey([string]$r.group)) { Problem "line ${lineNo}: group '$($r.group)' declared twice"; continue }
        if (-not $r.PSObject.Properties['locale'] -or -not $r.PSObject.Properties['sitemap']) { Problem "line ${lineNo}: group '$($r.group)' lacks 'locale' or 'sitemap'"; continue }
        if ($r.locale -and "$($r.locale)" -notmatch '<code>') { Problem "line ${lineNo}: group '$($r.group)' locale form has no <code>" }
        $groups[[string]$r.group] = $r
        continue
    }
    if ($r.PSObject.Properties['released']) {
        $rel = [pscustomobject]@{ Line = $lineNo; Address = [string]$r.released; With = [string]$r.with; Anchors = [ordered]@{} }
        if ($r.PSObject.Properties['anchors'] -and $r.anchors) {
            foreach ($p in $r.anchors.PSObject.Properties) { $rel.Anchors[[string]$p.Name] = [string]$p.Value }
        }
        $releasedRecords.Add($rel)
        continue
    }
    $bad = $false
    foreach ($field in 'address', 'holder', 'kind') {
        if (-not $r.$field -or -not "$($r.$field)".Trim()) { Problem "line ${lineNo}: record lacks '$field'"; $bad = $true }
    }
    if ($bad) { continue }
    $carried = if ($r.PSObject.Properties['carried']) { [string]$r.carried } else { 'literal' }
    if ($carried -notin 'literal', 'built', 'external') { Problem "line ${lineNo}: carried '$carried' is not literal, built or external"; continue }
    if ($carried -eq 'built' -and -not $r.fragment) { Problem "line ${lineNo}: a built address needs the fragment its holder must carry"; continue }
    $pair = "$($r.address)|$($r.holder)"
    if ($seenPair.ContainsKey($pair)) { Problem "line ${lineNo}: $($r.address) is listed twice for $($r.holder)"; continue }
    $seenPair[$pair] = $true
    $entries.Add([pscustomobject]@{ Line = $lineNo; Address = [string]$r.address; Holder = [string]$r.holder; Kind = [string]$r.kind; Carried = $carried; Fragment = [string]$r.fragment })
}
foreach ($e in $entries) {
    if (-not $groups.ContainsKey($e.Kind)) { Problem "line $($e.Line): kind '$($e.Kind)' is not a declared group" }
}

# --- the page set ---------------------------------------------------------------------------------
$sitemap = @{}
[xml]$smDoc = Read-FileDoText -Path (Join-Path $SiteRoot 'sitemap.xml') -Encoding 'utf-8' -MaxBytes '8MB'
foreach ($u in $smDoc.GetElementsByTagName('loc')) { $sitemap[$u.InnerText.Trim()] = $true }
if ($sitemap.Count -eq 0) { Exit-Verdict 'Test-SiteAddresses' 2 'sitemap.xml lists no page' }
$copy = Read-FileDoText -Path (Join-Path $Root 'scripts/site-copy.json') -Encoding 'utf-8' -MaxBytes '8MB' | ConvertFrom-Json
$codes = @($copy.PSObject.Properties.Name | Where-Object { -not $_.StartsWith('_') -and $_ -ne 'en' })
if ($codes.Count -eq 0) { Exit-Verdict 'Test-SiteAddresses' 2 'scripts/site-copy.json names no language' }

function Get-PageFile([string]$relative) {
    if ($relative -eq '' -or $relative.EndsWith('/')) { $relative += 'index.html' }
    if ($relative -match '^(docs|assets)(/|$)') {
        return Join-Path $Root ($relative.Replace('/', [IO.Path]::DirectorySeparatorChar))
    }
    return Join-Path $SiteRoot ($relative.Replace('/', [IO.Path]::DirectorySeparatorChar))
}

# The sitemap names a directory page by its directory ("lang/ru/"), never by its index.html.
function Get-MapUrl([string]$relative) {
    if ($relative -eq 'index.html' -or $relative.EndsWith('/index.html')) { $relative = $relative.Substring(0, $relative.Length - 'index.html'.Length) }
    return $BaseUrl + $relative
}

# a page's anchors, read once
$anchorCache = @{}
function Get-Anchors([string]$file) {
    if (-not $anchorCache.ContainsKey($file)) {
        $t = Read-CachedText $file
        $set = [Collections.Generic.HashSet[string]]::new()
        foreach ($m in [regex]::Matches($t, '(?:\bid|\bname)\s*=\s*["'']([^"'']+)["'']')) { [void]$set.Add($m.Groups[1].Value) }
        $anchorCache[$file] = $set
    }
    return $anchorCache[$file]
}

# Pre-batch all page/holder leaf existence checks for steps 2, 3, 4, and 6.
$batchLeaf = [Collections.Generic.List[string]]::new()
foreach ($e in $entries) {
    if ($e.Address.StartsWith($BaseUrl, [StringComparison]::Ordinal)) {
        $restTmp = ($e.Address.Substring($BaseUrl.Length) -replace '[?#].*$', '')
        if ($restTmp -notmatch '(^|/)\.\.(/|$)|\\') { $batchLeaf.Add([IO.Path]::GetFullPath((Get-PageFile $restTmp))) }
    }
    if ($e.Carried -ne 'external') { $batchLeaf.Add([IO.Path]::GetFullPath((Join-Path $Root $e.Holder))) }
}
foreach ($kind in @($groups.Keys)) {
    $g = $groups[$kind]
    if (-not $g.locale) { continue }
    $sc = if ($g.PSObject.Properties['localeCodes']) { @($g.localeCodes) } else { $codes }
    $fm = if ($g.locale.Contains('<page>') -and $g.PSObject.Properties['pages']) { @($g.pages | ForEach-Object { ([string]$g.locale).Replace('<page>', $_) }) } else { @([string]$g.locale) }
    foreach ($form in $fm) { foreach ($code in $sc) { $batchLeaf.Add([IO.Path]::GetFullPath((Get-PageFile ($form.Replace('<code>', $code))))) } }
}
foreach ($rr in $releasedRecords) {
    if ($rr.Address.StartsWith($BaseUrl, [StringComparison]::Ordinal) -and $rr.Address.IndexOfAny([char[]]'?#') -lt 0) {
        $rt = $rr.Address.Substring($BaseUrl.Length)
        if ($rt -notmatch '(^|/)\.\.(/|$)|\\') { $batchLeaf.Add([IO.Path]::GetFullPath((Get-PageFile $rt))) }
    }
}
$uniqueBatchLeaf = @($batchLeaf | Sort-Object -Unique)
if ($uniqueBatchLeaf.Count -gt 0) {
    foreach ($row in (Test-FileDoPaths -Path $uniqueBatchLeaf).paths) {
        $leafCache[[IO.Path]::GetFullPath($row.path)] = ($row.exists -and $row.kind -eq 'file')
    }
}
$warmStep24 = [Collections.Generic.List[string]]::new()
foreach ($e in $entries) {
    if ($e.Address.StartsWith($BaseUrl, [StringComparison]::Ordinal) -and $e.Address.IndexOf('#') -ge 0) {
        $restTmp = ($e.Address.Substring($BaseUrl.Length) -replace '[?#].*$', '')
        if ($restTmp -notmatch '(^|/)\.\.(/|$)|\\') {
            $pf = [IO.Path]::GetFullPath((Get-PageFile $restTmp))
            if ($leafCache.ContainsKey($pf) -and $leafCache[$pf]) { $warmStep24.Add($pf) }
        }
    }
    if ($e.Carried -ne 'external') {
        $hf = [IO.Path]::GetFullPath((Join-Path $Root $e.Holder))
        if ($leafCache.ContainsKey($hf) -and $leafCache[$hf]) { $warmStep24.Add($hf) }
    }
}
if ($warmStep24.Count -gt 0) { Warm-HolderTextCache $warmStep24.ToArray() }

# --- 2: every address resolves --------------------------------------------------------------------
$resolved = 0
foreach ($e in $entries) {
    if (-not $e.Address.StartsWith($BaseUrl, [StringComparison]::Ordinal)) { Problem "line $($e.Line): $($e.Address) is not on the site ($BaseUrl)"; continue }
    $rest = $e.Address.Substring($BaseUrl.Length)
    $anchor = ''
    $h = $rest.IndexOf('#'); if ($h -ge 0) { $anchor = $rest.Substring($h + 1); $rest = $rest.Substring(0, $h) }
    $q = $rest.IndexOf('?'); if ($q -ge 0) { $rest = $rest.Substring(0, $q) }
    if ($rest -match '(^|/)\.\.(/|$)|\\') { Problem "line $($e.Line): $($e.Address) is not a plain site path"; continue }
    $file = Get-PageFile $rest
    if (-not (Test-CachedLeaf $file)) { Problem "line $($e.Line): $($e.Address) points at no page (no file $($file.Substring($Root.Length + 1).Replace('\', '/')))"; continue }
    $g = $groups[$e.Kind]
    if ($g -and $g.sitemap) {
        $mapUrl = Get-MapUrl $rest
        if (-not $sitemap.ContainsKey($mapUrl)) { Problem "line $($e.Line): $($e.Address) is a $($e.Kind) page but sitemap.xml does not list it" }
    }
    if ($anchor) {
        if (-not (Get-Anchors $file).Contains($anchor)) { Problem "line $($e.Line): $($e.Address) names an anchor the page does not have (#$anchor)" }
    }
    $resolved++
}

# --- 3: the locale sibling of each group in use ---------------------------------------------------
foreach ($kind in @($groups.Keys | Sort-Object)) {
    $g = $groups[$kind]
    if (-not $g.locale) { continue }
    $siblingCodes = $codes
    if ($g.PSObject.Properties['localeCodes']) { $siblingCodes = @($g.localeCodes) }
    if (-not $siblingCodes.Count -or @($siblingCodes | Where-Object { $_ -cnotin $codes }).Count) {
        Problem "group '$kind': localeCodes must name published non-English locales"
        continue
    }
    $forms = @([string]$g.locale)
    if ($g.locale.Contains('<page>')) {
        if (-not $g.PSObject.Properties['pages'] -or -not @($g.pages).Count) { Problem "group '$kind': no pages for <page>"; continue }
        $forms = @($g.pages | ForEach-Object { ([string]$g.locale).Replace('<page>', $_) })
    }
    foreach ($form in $forms) {
        foreach ($code in $siblingCodes) {
            $rel = $form.Replace('<code>', $code)
            if (-not (Test-CachedLeaf (Get-PageFile $rel))) { Problem "group '$kind': the $code sibling has no page ($rel)"; continue }
            if ($g.sitemap -and -not $sitemap.ContainsKey((Get-MapUrl $rel))) { Problem "group '$kind': the $code sibling $rel is not in sitemap.xml" }
        }
    }
}

# --- 4: each holder carries its address -----------------------------------------------------------
$externalCount = 0
foreach ($e in $entries) {
    if ($e.Carried -eq 'external') { $externalCount++; continue }
    $hf = Join-Path $Root $e.Holder
    if (-not (Test-CachedLeaf $hf)) { Problem "line $($e.Line): the holder $($e.Holder) is not a file"; continue }
    $text = Read-CachedText $hf
    $needle = if ($e.Carried -eq 'literal') { $e.Address } else { $e.Fragment }
    if (-not $text.Contains($needle)) { Problem "line $($e.Line): $($e.Holder) does not carry $(if ($e.Carried -eq 'literal') { $e.Address } else { "the fragment [$needle]" })" }
}

# --- 5: nothing is held that the list does not name -----------------------------------------------
$skip = '^(packages/|bin/|obj/|dist/|payload/|temp/|stage/|scripts/ocr-cache/|node_modules/|PLAN/|\.git/)|(^|/)(bin|obj)/'
function Get-InspectableFiles {
    if (Get-Command rg -ErrorAction SilentlyContinue) { return @(Get-WorkspaceFiles $Root) }
    $pruneDirs = @('.git', 'bin', 'obj', 'dist', 'packages', 'payload', 'temp', 'stage', 'node_modules', 'ocr-cache')
    return @(Get-FileDoFiles -Path $Root -ExcludeDir $pruneDirs | ForEach-Object { $_.path.Replace('\', '/') })
}
# The holders: what ships or is published from outside the site's own pages. The site's pages link each
# other (Test-SiteQuality walks them), a ticket or the changelog is history, a test pins a constant.
$holderScope = '^(src/.+\.(vb|html|js|ps1)|publishing/.+|\.github/.+|README[^/]*\.md|assets/help/.+)$'
$holderSkip  = '^publishing/(msix/(dist|stage)|store/screenshots)/|^publishing/store/listingData\.csv$'
$listed = @{}
foreach ($e in $entries) { $listed["$($e.Holder)|$($e.Address)"] = $true }
$holderFiles = @(Get-InspectableFiles | Where-Object {
        $_ -notmatch $skip -and $_ -match $holderScope -and $_ -notmatch $holderSkip -and
        ([IO.Path]::GetExtension($_).ToLowerInvariant() -in '.vb', '.html', '.js', '.ps1', '.iss', '.yaml', '.yml', '.md', '.xml', '.txt', '.csv')
    })
Warm-HolderTextCache @($holderFiles | ForEach-Object { Join-Path $Root $_ })
$rxUrl = [regex]('(?<![A-Za-z0-9])' + [regex]::Escape($BaseUrl.TrimEnd('/')) + '(?:/[^\s"''<>)\]`,;|]*)?')
$foundCount = 0
foreach ($rel in $holderFiles) {
    $text = Read-CachedText (Join-Path $Root $rel)
    $seen = [Collections.Generic.HashSet[string]]::new()
    foreach ($m in $rxUrl.Matches($text)) {
        $url = $m.Value.TrimEnd('.')
        if ($url -eq $BaseUrl.TrimEnd('/')) { $url = $BaseUrl }
        $q = $url.IndexOf('?'); if ($q -ge 0) { $url = $url.Substring(0, $q) }   # the page reads the query; the address is the page
        if (-not $seen.Add($url)) { continue }
        $foundCount++
        if (-not $listed.ContainsKey("$rel|$url")) { Problem "$rel holds $url, which scripts/site-addresses.jsonl does not list for it" }
    }
}

# --- 6: what a release carried stays (SITE-STRUCTURE section 8 D) ---------------------------------
# A release tag is vYY.M.D.HHmm; the key orders two tags without a git call (the check stays offline).
function Get-TagKey([string]$tag) {
    $m = [regex]::Match($tag, '^v(\d{2})\.(\d{1,2})\.(\d{1,2})\.(\d{4})$')
    if (-not $m.Success) { return $null }
    return ((([int64]$m.Groups[1].Value * 13 + [int64]$m.Groups[2].Value) * 32 + [int64]$m.Groups[3].Value) * 10000 + [int64]$m.Groups[4].Value)
}
$releasedByUrl = @{}
$anchorCount = 0
foreach ($rr in $releasedRecords) {
    if (-not $rr.Address.StartsWith($BaseUrl, [StringComparison]::Ordinal)) { Problem "line $($rr.Line): released $($rr.Address) is not on the site ($BaseUrl)"; continue }
    if ($rr.Address.IndexOfAny([char[]]'?#') -ge 0) { Problem "line $($rr.Line): released $($rr.Address) is a page address - its anchors belong in 'anchors'"; continue }
    if ($releasedByUrl.ContainsKey($rr.Address)) { Problem "line $($rr.Line): released $($rr.Address) is recorded twice"; continue }
    $releasedByUrl[$rr.Address] = $rr
    $pageKey = Get-TagKey $rr.With
    if ($null -eq $pageKey) { Problem "line $($rr.Line): released $($rr.Address): '$($rr.With)' is not a release tag (vYY.M.D.HHmm)"; continue }
    $relRest = $rr.Address.Substring($BaseUrl.Length)
    if ($relRest -match '(^|/)\.\.(/|$)|\\') { Problem "line $($rr.Line): released $($rr.Address) is not a plain site path"; continue }
    $relFile = Get-PageFile $relRest
    if (-not (Test-CachedLeaf $relFile)) { Problem "line $($rr.Line): released $($rr.Address) no longer answers with a page (no file $($relFile.Substring($Root.Length + 1).Replace('\', '/')))"; continue }
    foreach ($a in $rr.Anchors.Keys) {
        $anchorCount++
        $anchorKey = Get-TagKey $rr.Anchors[$a]
        if ($null -eq $anchorKey) { Problem "line $($rr.Line): released $($rr.Address)#${a}: '$($rr.Anchors[$a])' is not a release tag (vYY.M.D.HHmm)"; continue }
        if ($anchorKey -lt $pageKey) { Problem "line $($rr.Line): released $($rr.Address)#${a} is dated before its page ($($rr.Anchors[$a]) < $($rr.With))" }
        if (-not (Get-Anchors $relFile).Contains($a)) { Problem "line $($rr.Line): released $($rr.Address) lost the anchor #$a that release $($rr.Anchors[$a]) carried" }
    }
}

# --- the live mode --------------------------------------------------------------------------------
$liveNote = ''
$liveUnreachable = 0
if ($Live) {
    $distinct = @(@($entries | ForEach-Object { ($_.Address -replace '[?#].*$', '') }) + @($releasedByUrl.Keys) | Sort-Object -Unique)
    $ok = 0
    foreach ($url in $distinct) {
        $check = Test-FileDoUrl -Url $url -Method GET -Timeout '30s' -MaxRedirects 5
        if ($check.exitCode -eq 15) {
            $liveUnreachable++
            Write-Host "  live: no answer for $url ($($check.status))"
            continue
        }
        if ($check.statusCode -eq 200) {
            $ok++
            if ($releasedByUrl.ContainsKey($url)) {
                $tmpBody = Join-Path ([IO.Path]::GetTempPath()) ("fms-site-live-{0}.html" -f ([guid]::NewGuid().ToString('N')))
                try {
                    [void](Invoke-FileDoFetch -Url $url -Destination $tmpBody -Replace -Timeout '30s' -MaxRedirects 5)
                    $body = Read-FileDoText -Path $tmpBody -Encoding 'utf-8' -MaxBytes '8MB'
                    foreach ($a in $releasedByUrl[$url].Anchors.Keys) {
                        if ($body -notmatch ('(?:\bid|\bname)\s*=\s*["'']' + [regex]::Escape($a) + '["'']')) { Problem "live: $url no longer has the anchor #$a that release $($releasedByUrl[$url].Anchors[$a]) carried" }
                    }
                } catch {
                    $liveUnreachable++
                    Write-Host "  live: could not read body for $url ($($_.Exception.Message))"
                } finally {
                    Remove-FileDoItem -Path $tmpBody -Permanent -IgnoreErrors
                }
            }
        } else {
            Problem "live: $url answered $($check.statusCode)"
        }
    }
    $liveNote = "; live $ok/$($distinct.Count)"
}

# --- verdict --------------------------------------------------------------------------------------
if ($entries.Count -eq 0) { Exit-Verdict 'Test-SiteAddresses' 2 'the list holds no address' }
if ($problems.Count) {
    foreach ($p in $problems) { Write-Host "  $p" -ForegroundColor Red }
    Exit-Verdict 'Test-SiteAddresses' 1 "$($problems.Count) problem(s) over $($entries.Count) entries"
}
if ($Live -and $liveUnreachable) { Exit-Verdict 'Test-SiteAddresses' 2 "offline part clean, but $liveUnreachable address(es) got no answer from the site" }
Exit-Verdict 'Test-SiteAddresses' 0 "$($entries.Count) entries, $resolved resolved, $foundCount held in $($holderFiles.Count) files, $externalCount outside the tree, $($groups.Count) groups, $($codes.Count + 1) languages, $($releasedByUrl.Count) released pages with $anchorCount anchors$liveNote"
