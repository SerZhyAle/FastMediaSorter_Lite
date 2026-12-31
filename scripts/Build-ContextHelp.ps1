<#
.SYNOPSIS
    Generates offline HTML context help pages from authored copy and existing real captures for all 13 locales.

.DESCRIPTION
    The corpus under docs/help (the helpRoot of help-map.json) is a render target: every page is written here from
    scripts/settings-help-copy.json, help-map.json and the capture list, never by hand (DOC-INTERNAL-QUALITY 0.12 W).

    -Check writes nothing under -Root. It copies the small inputs of -Root (the copy, the map, the exchange mark, the
    device vocabulary, the capture evidence) into a scratch folder, creates an empty stand-in for every capture
    picture the committed corpus holds (the generator only needs a picture to exist), runs this generator there, and
    compares the result with the committed pages byte for byte: a page that differs, a page the generator would write
    that is missing, a page the generator no longer writes that is still committed, and the three exchange-mark files.
    The pictures themselves are evidence, judged by scripts/Test-ContextHelp.ps1, not here.

.PARAMETER Root
    The tree to generate into (or, with -Check, to judge). Defaults to this repository.

.PARAMETER Topics
    Generate only these topics. Not allowed with -Check, which judges the whole corpus.

.PARAMETER Check
    Report through scripts\lib\Verdict.ps1: a subject banner and one closing line
    "Build-ContextHelp: PASS|FAIL|COULD NOT VERIFY"; exit 0 the corpus equals a fresh generation, 1 it does not,
    2 the check could not run (an input missing, or the generator refused the copy).

.EXAMPLE
    pwsh -NoProfile -File .\scripts\Build-ContextHelp.ps1
    pwsh -NoProfile -File .\scripts\Build-ContextHelp.ps1 -Check
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [string[]]$Topics = @(),
    [switch]$Check
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib/Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib/FileDoCli.ps1')
# Only -Check carries a verdict; a generation run keeps its own terminating errors.
trap {
    if (-not $Check) { break }
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'Build-ContextHelp' 2 'the check could not run'
}
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
$Root = [IO.Path]::GetFullPath($Root)

if ($Check) {
    $checkName = 'Build-ContextHelp'
    Write-Subject $checkName "the committed help pages and exchange-mark files of $Root against a fresh generation from its scripts/settings-help-copy.json, help-map.json and capture list"
    if (@($Topics | Where-Object { $_ }).Count -gt 0) { Exit-Verdict $checkName 2 '-Topics is a partial generation; -Check judges the whole corpus' }
    $inputs = @('scripts/settings-help-copy.json', 'scripts/site-addresses.jsonl', 'help-map.json', 'assets/exchange-mark/png/full-256.png',
        'assets/exchange-mark/svg/exchange-mark-small.svg', 'assets/exchange-mark/svg/exchange-mark-mono.svg',
        'src/Localization/Localization.DeviceVocabulary.vb', 'scripts/help-element-glyphs.json', 'src/Icons/IconMap.vb')
    # Item R: every vendored glyph a page may inline (small files; the declaration picks the ones it shows).
    $inputs += @(Get-FileDoFiles -Path (Join-Path $Root 'assets/glyphs') -Name '*.svg' -Depth 1 -ExcludeHidden | ForEach-Object { "assets/glyphs/$($_.name)" })
    $inputPaths = @($inputs | ForEach-Object { Join-Path $Root $_ })
    $inputProbe = Test-FileDoPaths -Path $inputPaths
    for ($i = 0; $i -lt $inputs.Count; $i++) {
        if (-not $inputProbe.paths[$i].exists) { Exit-Verdict $checkName 2 "input not found: $($inputs[$i])" }
    }
    $helpRel = [string](Read-FileDoText -Path (Join-Path $Root 'help-map.json') | ConvertFrom-Json).helpRoot
    $committed = Join-Path $Root $helpRel
    if (-not (Test-FileDoPath -Path $committed -PathType Container)) { Exit-Verdict $checkName 2 "the committed corpus folder was not found: $helpRel" }

    # A fresh Windows checkout is CRLF (core.autocrlf) while the generator writes LF: line endings carry no content, so a
    # page is judged with CRLF read as LF. Anything that is not a page (the exchange-mark files) stays a byte comparison.
    function Get-ComparablePageBytes([string]$Path) {
        # Native binary read: compares exact UTF-8 BOM + normalized bytes across 1,400+ pages (filedo read-text strips BOM).
        $raw = [IO.File]::ReadAllBytes($Path)
        if ([IO.Path]::GetExtension($Path) -ne '.html') { return $raw }
        # A page is UTF-8 text; a vectorised replace is two orders of magnitude faster than a byte loop in PowerShell.
        $utf8 = [Text.UTF8Encoding]::new($false)
        return $utf8.GetBytes($utf8.GetString($raw).Replace("`r`n", "`n"))
    }

    $scratch = Join-Path ([IO.Path]::GetTempPath()) ('fms-help-drift-' + [Guid]::NewGuid().ToString('N'))
    $problems = [Collections.Generic.List[string]]::new()
    $pages = 0
    try {
        $glyphDirSrc = Join-Path $Root 'assets/glyphs'
        $glyphDirDst = Join-Path $scratch 'assets/glyphs'
        Copy-FileDoItem -Source $glyphDirSrc -Destination $glyphDirDst -Replace
        $inputDirs = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($rel in $inputs) {
            if ($rel -like 'assets/glyphs/*') { continue }
            $parent = Split-Path (Join-Path $scratch $rel) -Parent
            if ($parent) { [void]$inputDirs.Add($parent) }
        }
        if ($inputDirs.Count -gt 0) { New-FileDoDirectory -Path @($inputDirs) | Out-Null }
        foreach ($rel in $inputs) {
            if ($rel -like 'assets/glyphs/*') { continue }
            $dest = Join-Path $scratch $rel
            Copy-FileDoItem -Source (Join-Path $Root $rel) -Destination $dest -Replace
        }
        $scratchHelp = Join-Path $scratch $helpRel
        New-FileDoDirectory -Path $scratchHelp | Out-Null
        $evidence = Join-Path $committed 'context-help-capture-evidence.json'
        if (Test-FileDoPath -Path $evidence) { Copy-FileDoItem -Source $evidence -Destination (Join-Path $scratchHelp 'context-help-capture-evidence.json') -Replace }
        # The generator checks that each capture picture exists and never reads it: an empty stand-in is enough.
        $committedFull = (Resolve-FileDoPath -Path $committed).TrimEnd('\')
        $pngEntries = @(Get-FileDoFiles -Path $committedFull -Name '*.png' -ExcludeHidden | Where-Object { ($_.path -replace '/', '\') -notlike 'exchange-mark\*' })
        $pngDirs = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($png in $pngEntries) {
            $rel = $png.path -replace '/', '\'
            $parent = Split-Path (Join-Path $scratchHelp $rel) -Parent
            if ($parent) { [void]$pngDirs.Add($parent) }
        }
        if ($pngDirs.Count -gt 0) { New-FileDoDirectory -Path @($pngDirs) | Out-Null }
        foreach ($png in $pngEntries) {
            $rel = $png.path -replace '/', '\'
            $dest = Join-Path $scratchHelp $rel
            # Native 0-byte binary stand-ins: creates ~1,300 empty .png placeholders in scratch (no batch touch verb in FileDO).
            [IO.File]::WriteAllBytes($dest, [byte[]]@())
        }

        $log = & pwsh -NoProfile -File $PSCommandPath -Root $scratch 2>&1 | Out-String
        if ($LASTEXITCODE -ne 0) {
            Write-Host (($log -split "`r?`n" | Where-Object { $_ } | Select-Object -Last 6) -join "`n")
            Exit-Verdict $checkName 2 'the generator refused the inputs (see above)'
        }

        $fresh = @{}
        $scratchFull = (Resolve-FileDoPath -Path $scratchHelp).TrimEnd('\')
        foreach ($f in @(Get-FileDoFiles -Path $scratchFull -ExcludeHidden)) {
            $rel = $f.path -replace '/', '\'
            if ([IO.Path]::GetExtension($f.name) -eq '.html' -or $rel -like 'exchange-mark\*') { $fresh[$rel] = $f.fullPath }
        }
        $have = @{}
        foreach ($f in @(Get-FileDoFiles -Path $committedFull -ExcludeHidden)) {
            $rel = $f.path -replace '/', '\'
            if ([IO.Path]::GetExtension($f.name) -eq '.html' -or $rel -like 'exchange-mark\*') { $have[$rel] = $f.fullPath }
        }
        foreach ($rel in ($fresh.Keys | Sort-Object)) {
            if ($rel -like 'exchange-mark\*') { continue }
            if (-not $have.ContainsKey($rel)) { $problems.Add("missing: $rel (the generator writes it)"); continue }
            $pages++
            # Kept in-memory native: .html pages are compared after CRLF->LF normalization (raw filedo hash differs on CRLF checkouts).
            $a = Get-ComparablePageBytes $fresh[$rel]; $b = Get-ComparablePageBytes $have[$rel]
            if ($a.Length -ne $b.Length -or [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($a)) -ne [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($b))) { $problems.Add("differs: $rel") }
        }
        foreach ($rel in ($have.Keys | Sort-Object)) {
            if ($rel -like 'exchange-mark\*') { continue }
            if (-not $fresh.ContainsKey($rel)) { $problems.Add("stale: $rel (the generator no longer writes it)") }
        }
        $scratchMarkDir = Join-Path $scratchFull 'exchange-mark'
        $committedMarkDir = Join-Path $committedFull 'exchange-mark'
        if (-not (Test-FileDoPath -Path $committedMarkDir -PathType Container)) {
            foreach ($rel in ($fresh.Keys | Where-Object { $_ -like 'exchange-mark\*' } | Sort-Object)) {
                $problems.Add("missing: $rel (the generator writes it)")
            }
        } else {
            $markCmp = Compare-FileDoFolders -Source $scratchMarkDir -Destination $committedMarkDir -ByHash
            $pages += $markCmp.SameFiles + $markCmp.DifferentFiles
            foreach ($item in @($markCmp.Items)) {
                $relMark = 'exchange-mark\' + ($item.path -replace '/', '\')
                switch ($item.kind) {
                    'only-in-source' { $problems.Add("missing: $relMark (the generator writes it)") }
                    'only-in-target' { $problems.Add("stale: $relMark (the generator no longer writes it)") }
                    default          { $problems.Add("differs: $relMark") }
                }
            }
        }
    }
    finally {
        if (Test-FileDoPath -Path $scratch) { Remove-FileDoItem -Path $scratch -Permanent }
    }
    if ($problems.Count -gt 0) {
        $problems | Select-Object -First 25 | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
        if ($problems.Count -gt 25) { Write-Host "  .. and $($problems.Count - 25) more" -ForegroundColor Red }
        Exit-Verdict $checkName 1 "$($problems.Count) file(s) differ from a fresh generation; run Build-ContextHelp.ps1 without -Check, never edit a page by hand"
    }
    Exit-Verdict $checkName 0 "$pages generated file(s) equal the committed corpus"
}

$Topics = @($Topics | ForEach-Object { $_ -split ',' })
$settingsHelp = Read-FileDoText -Path (Join-Path $Root 'scripts/settings-help-copy.json') -MaxBytes '16MB' | ConvertFrom-Json

. (Join-Path $PSScriptRoot 'lib/ExchangeMark.ps1')
$exchangeTerms = Get-ExchangeMarkTerms $Root
Add-Type -AssemblyName System.Drawing

$mapFile = Join-Path $Root 'help-map.json'
if (-not (Test-FileDoPath -Path $mapFile)) { throw 'help-map.json not found' }
$map = Read-FileDoText -Path $mapFile | ConvertFrom-Json
$siteAddresses = @(Read-FileDoLines -Path (Join-Path $Root 'scripts/site-addresses.jsonl') |
    Where-Object { $_.TrimStart().StartsWith('{') } | ForEach-Object { $_ | ConvertFrom-Json })
$onlineGuides = @($siteAddresses | Where-Object { $_.helpTopics })
foreach ($guide in $onlineGuides) {
    foreach ($code in 'en', 'ru', 'uk') {
        $destination = $guide.localeAddresses.$code
        if (-not $guide.guideLabels.$code -or -not ($siteAddresses | Where-Object {
            $_.address -ceq $destination -and $_.holder -ceq $guide.holder -and $_.fragment -ceq $guide.fragment
        })) { throw "Online guide has no label or matching held address: $($guide.address) ($code)" }
    }
}

$helpRoot = Join-Path $Root $map.helpRoot
$markRoot = Join-Path $helpRoot 'exchange-mark'
New-FileDoDirectory -Path @($helpRoot, $markRoot) | Out-Null
foreach ($asset in @('png/full-256.png', 'svg/exchange-mark-small.svg', 'svg/exchange-mark-mono.svg')) {
    Copy-FileDoItem -Source (Join-Path $Root "assets/exchange-mark/$asset") -Destination (Join-Path $markRoot (Split-Path $asset -Leaf)) -Replace
}

$locales = @('en', 'ru', 'uk', 'de', 'it', 'es', 'fr', 'pt', 'ar', 'hi', 'bn', 'ur', 'zh')

# CONTEXT-HELP 0.6 section 11 item Q, PRODUCT-IDENTITY rule 8 (ticket FMSWIN-0371): every page carries the product's
# picture beside its title - the help.head rendition docs/help/product-icon.svg - and the web.favicon-ico rendition
# docs/help/favicon.ico as its icon, both written with every other rendition by scripts/Build-ProductIdentity.ps1, never
# here. CONTEXT-HELP 0.7 section 12, PRODUCT-IDENTITY 0.8 rule 11 (ticket FMSWIN-0421): its alt is empty only under a
# heading that shows the full product name; a heading naming the surface alone gets that name as the alt. help.css
# sizes the picture to the title's text (between the cap height and twice it).
$productIcon = '<link rel="icon" href="../favicon.ico" sizes="any">'
$productName = 'Fast Media Sorter & Sharing for Windows'

# The picture that opens a page title; $HeadingHtml is the rest of that heading, already HTML-encoded.
function Get-ProductHeadHtml([string]$HeadingHtml) {
    $shown = [Net.WebUtility]::HtmlDecode($HeadingHtml).Contains($productName)
    $alt = if ($shown) { '' } else { [Net.WebUtility]::HtmlEncode($productName) }
    return '<img class="product-head" src="../product-icon.svg" width="32" height="32" alt="' + $alt + '">'
}

# CONTEXT-HELP 0.6 section 11 item R, PRODUCT-IDENTITY rule 8 (ticket FMSWIN-0371): an element entry that names a control
# carrying an ICON-SET glyph shows that glyph before its name. Which entry names which glyph is declared once in
# scripts/help-element-glyphs.json - a glyph id the window's code assigns, or `iconmap:<control>` read from IconMap.vb, the
# product's one control-to-glyph table. The glyph is the vendored assets/glyphs/<id>.svg (the file the program ships),
# inlined so its currentColor is the summary's text colour in light, dark and forced colours; it stands beside the name,
# so it is hidden from assistive technology - the inline form of an empty alt. An entry without a row shows none.
# scripts/Test-ContextHelp.ps1 holds the declaration to the code (no glyph the window does not draw).
. (Join-Path $PSScriptRoot 'lib/HelpElementGlyphs.ps1')
$elementGlyphs = Resolve-HelpElementGlyphs $Root
$glyphDecl = $elementGlyphs.Declaration
$inlineGlyphs = @{}
# One batch read of every declared glyph instead of two filedo processes per glyph (FMSWIN-1625). A missing file is left
# out of the result and refused by Get-InlineGlyph when a page first asks for it.
$glyphPaths = [string[]]@($elementGlyphs.Entries.Values | ForEach-Object { $_ } | Sort-Object -Unique |
    ForEach-Object { [IO.Path]::GetFullPath((Join-Path $Root "assets/glyphs/$_.svg")) })
$glyphTexts = Read-FileDoTexts -Path $glyphPaths -AllowMissing
function Get-InlineGlyph([string]$glyphId) {
    if (-not $inlineGlyphs.ContainsKey($glyphId)) {
        $svg = $glyphTexts[[IO.Path]::GetFullPath((Join-Path $Root "assets/glyphs/$glyphId.svg"))]
        if ($null -eq $svg) { throw "help-element-glyphs.json: no vendored glyph assets/glyphs/$glyphId.svg." }
        $m = [regex]::Match($svg, '(?s)^\s*<svg\b[^>]*\bviewBox="([^"]+)"[^>]*>(.*)</svg>\s*$')
        if (-not $m.Success) { throw "assets/glyphs/$glyphId.svg is not one <svg> element with a viewBox." }
        $body = (($m.Groups[2].Value -split "`r?`n") | ForEach-Object { $_.Trim() }) -join ''
        $inlineGlyphs[$glyphId] = "<svg class=`"element-glyph`" data-glyph=`"$glyphId`" viewBox=`"$($m.Groups[1].Value)`" aria-hidden=`"true`" focusable=`"false`">$body</svg>"
    }
    return $inlineGlyphs[$glyphId]
}
function Get-ElementGlyphHtml([string]$topic, [string]$sectionId) {
    $ids = $elementGlyphs.Entries["$topic/$sectionId"]
    if (-not $ids) { return '' }
    return (($ids | ForEach-Object { Get-InlineGlyph $_ }) -join '')
}

# Help word across 13 locales
$helpWords = @{
    'en' = 'Help'; 'ru' = 'Справка'; 'uk' = 'Довідка'; 'de' = 'Hilfe'; 'it' = 'Guida'; 'es' = 'Ayuda';
    'fr' = 'Aide'; 'pt' = 'Ajuda'; 'ar' = 'المساعدة'; 'hi' = 'सहायता'; 'bn' = 'সহায়তা'; 'ur' = 'مدد'; 'zh' = '帮助'
}

$purposeHeadings = @{
    'en' = 'What this is for'; 'ru' = 'Назначение'; 'uk' = 'Призначення'; 'de' = 'Verwendungszweck'; 'it' = 'Scopo'; 'es' = 'Para qué sirve';
    'fr' = 'Objectif'; 'pt' = 'Finalidade'; 'ar' = 'الغرض من هذه النافذة'; 'hi' = 'यह किस लिए है'; 'bn' = 'এটি কীসের জন্য'; 'ur' = 'یہ کس مقصد کے لیے ہے'; 'zh' = '用途说明'
}

$orderHeadings = @{
    'en' = 'In this order'; 'ru' = 'Порядок действий'; 'uk' = 'Порядок дій'; 'de' = 'In dieser Reihenfolge'; 'it' = 'In questo ordine'; 'es' = 'En este orden';
    'fr' = 'Dans cet ordre'; 'pt' = 'Nesta ordem'; 'ar' = 'بهذا الترتيب'; 'hi' = 'इस क्रम में'; 'bn' = 'এই ক্রমে'; 'ur' = 'اس ترتیب میں'; 'zh' = '操作顺序'
}

$elementsHeadings = @{
    'en' = 'The elements'; 'ru' = 'Элементы окна'; 'uk' = 'Елементи вікна'; 'de' = 'Die Elemente'; 'it' = 'Gli elementi'; 'es' = 'Los elementos';
    'fr' = 'Les éléments'; 'pt' = 'Os elementos'; 'ar' = 'عناصر النافذة'; 'hi' = 'तत्व'; 'bn' = 'উপাদানসমূহ'; 'ur' = 'عناصر'; 'zh' = '界面元素'
}

$relatedHeadings = @{
    'en' = 'Related'; 'ru' = 'Связанные разделы'; 'uk' = 'Пов''язані розділи'; 'de' = 'Verwandte Themen'; 'it' = 'Argomenti correlati'; 'es' = 'Temas relacionados';
    'fr' = 'Sujets associés'; 'pt' = 'Tópicos relacionados'; 'ar' = 'موضوعات ذات صلة'; 'hi' = 'संबंधित'; 'bn' = 'সম্পর্কিত'; 'ur' = 'متعلقہ'; 'zh' = '相关主题'
}

$indexIntros = @{
    'en' = 'Offline help for the windows of Fast Media Sorter &amp; Sharing for Windows: the media and file manager, the local sharing service, scheduled file operations and the Media Exchange Server.'
    'ru' = 'Встроенная справка по окнам Fast Media Sorter &amp; Sharing for Windows. Четыре части: медиа- и файловый менеджер, локальная служба раздачи, файловые операции по расписанию и Media Exchange Server.'
    'uk' = 'Вбудована довідка з вікон Fast Media Sorter &amp; Sharing for Windows. Чотири частини: медіа- та файловий менеджер, локальна служба роздачі, файлові операції за розкладом і Media Exchange Server.'
    'de' = 'Offline-Hilfe zu den Fenstern von Fast Media Sorter &amp; Sharing for Windows: Medien- und Dateimanager, ein lokaler Freigabedienst, geplante Dateivorgänge und Media Exchange Server.'
    'it' = 'Guida offline per le finestre di Fast Media Sorter &amp; Sharing for Windows: il gestore di media e file, il servizio locale di condivisione, le operazioni pianificate sui file e Media Exchange Server.'
    'es' = 'Ayuda sin conexión para las ventanas de Fast Media Sorter &amp; Sharing for Windows: el gestor de medios y archivos, el servicio local de uso compartido, las operaciones de archivos programadas y Media Exchange Server.'
    'fr' = 'Aide hors ligne pour les fenêtres de Fast Media Sorter &amp; Sharing for Windows : le gestionnaire de médias et fichiers, le service local de partage, les opérations planifiées sur les fichiers et Media Exchange Server.'
    'pt' = 'Ajuda offline para as janelas do Fast Media Sorter &amp; Sharing for Windows: o gerenciador de mídia e arquivos, o serviço local de compartilhamento, as operações de arquivo agendadas e o Media Exchange Server.'
    'ar' = 'مساعدة دون اتصال لنوافذ Fast Media Sorter &amp; Sharing for Windows: مدير الوسائط والملفات، خدمة محلية للمشاركة، عمليات الملفات المجدولة، Media Exchange Server.'
    'hi' = 'Fast Media Sorter &amp; Sharing for Windows की विंडो के लिए ऑफ़लाइन सहायता: मीडिया और फ़ाइल मैनेजर, स्थानीय साझाकरण सेवा, शेड्यूल किए गए फ़ाइल ऑपरेशन तथा Media Exchange Server।'
    'bn' = 'Fast Media Sorter &amp; Sharing for Windows-এর উইন্ডোগুলোর অফলাইন সহায়তা: মিডিয়া ও ফাইল ম্যানেজার, স্থানীয় শেয়ারিং সেবা, নির্ধারিত ফাইল অপারেশন এবং Media Exchange Server।'
    'ur' = 'Fast Media Sorter &amp; Sharing for Windows کی ونڈوز کے لیے آف لائن مدد: میڈیا اور فائل مینیجر، مقامی شیئرنگ سروس، شیڈولڈ فائل آپریشنز اور Media Exchange Server۔'
    'zh' = 'Fast Media Sorter &amp; Sharing for Windows 各窗口的离线帮助：媒体与文件管理器、本地共享服务、计划文件操作以及 Media Exchange Server。'
}

# "1. .. 2. .." becomes the numbered order list; a number that does not continue the sequence stays text.
function ConvertTo-OrderHtml([string]$text) {
    $markers = [regex]::Matches($text, '(?<=^|\s)(\d{1,2})[.)]\s+')
    $steps = [Collections.Generic.List[string]]::new()
    $expected = 1; $start = -1; $bodyStart = 0
    foreach ($m in $markers) {
        # \d also matches Arabic-Indic, Devanagari and Bengali digits; read the value of any of them.
        $value = 0
        foreach ($c in $m.Groups[1].Value.ToCharArray()) { $value = $value * 10 + [int][char]::GetNumericValue($c) }
        if ($value -ne $expected) { continue }
        if ($start -ge 0) { $steps.Add($text.Substring($bodyStart, $m.Index - $bodyStart).Trim()) }
        elseif ($m.Index -ne 0) { break }
        $start = $m.Index; $bodyStart = $m.Index + $m.Length; $expected++
    }
    if ($steps.Count -lt 1) { return '<p>' + [Net.WebUtility]::HtmlEncode($text) + '</p>' }
    $steps.Add($text.Substring($bodyStart).Trim())
    '<ol class="order">' + (($steps | ForEach-Object { '<li>' + [Net.WebUtility]::HtmlEncode($_) + '</li>' }) -join '') + '</ol>'
}

# Screenshots are inputs captured from real windows, never drawings manufactured by this renderer.
# Specification 267: a window that cannot be captured without a side effect is declared in the capture evidence
# (capture 'none', with its reason) and its page says so in place of the picture - missing stays visibly missing.
$noShotNotes = @{
    'en' = 'There is no screenshot of this window: opening it starts a device, a network listener or the whole viewer, so it is not captured.'
    'ru' = 'Снимка этого окна нет: при открытии оно запускает устройство, сетевое подключение или весь просмотрщик, поэтому его не снимают.'
    'uk' = 'Знімка цього вікна немає: під час відкриття воно запускає пристрій, мережеве підключення або весь переглядач, тому його не знімають.'
    'de' = 'Für dieses Fenster gibt es keinen Screenshot: Beim Öffnen startet es ein Gerät, einen Netzwerkempfang oder den ganzen Betrachter, daher wird es nicht aufgenommen.'
    'it' = 'Non c''è uno screenshot di questa finestra: all''apertura avvia un dispositivo, un ascolto di rete o l''intero visualizzatore, quindi non viene acquisita.'
    'es' = 'No hay captura de esta ventana: al abrirse pone en marcha un dispositivo, una escucha de red o todo el visor, por eso no se captura.'
    'fr' = 'Cette fenêtre n''a pas de capture : à l''ouverture, elle démarre un appareil, une écoute réseau ou toute la visionneuse, elle n''est donc pas capturée.'
    'pt' = 'Não há captura desta janela: ao abrir, ela inicia um dispositivo, uma escuta de rede ou todo o visualizador, por isso não é capturada.'
    'ar' = 'لا توجد لقطة شاشة لهذه النافذة: عند فتحها تشغّل جهازًا أو استماعًا على الشبكة أو العارض كله، لذلك لا تُلتقط.'
    'hi' = 'इस विंडो का स्क्रीनशॉट नहीं है: खुलते ही यह कोई डिवाइस, नेटवर्क लिसनर या पूरा व्यूअर शुरू कर देती है, इसलिए इसे कैप्चर नहीं किया जाता।'
    'bn' = 'এই উইন্ডোর কোনো স্ক্রিনশট নেই: খোলার সময় এটি একটি ডিভাইস, নেটওয়ার্ক লিসেনার বা পুরো ভিউয়ার চালু করে, তাই এটি ক্যাপচার করা হয় না।'
    'ur' = 'اس ونڈو کا کوئی اسکرین شاٹ نہیں: کھلتے ہی یہ کوئی ڈیوائس، نیٹ ورک لسنر یا پورا ویور شروع کر دیتی ہے، اس لیے اسے کیپچر نہیں کیا جاتا۔'
    'zh' = '此窗口没有截图：它一打开就会启动设备、网络监听或整个查看器，因此不截取。'
}
$evidenceFile = Join-Path $helpRoot 'context-help-capture-evidence.json'
$uncaptured = @()
if (Test-FileDoPath -Path $evidenceFile) {
    $uncaptured = @((Read-FileDoText -Path $evidenceFile -MaxBytes '16MB' | ConvertFrom-Json).declared |
        Where-Object { $_.capture -eq 'none' } | ForEach-Object { $_.topic })
}

# Collect surfaces with form in ('page', 'both')
$helpPages = [Collections.Generic.Dictionary[string, object]]::new()
foreach ($surface in $map.surfaces) {
    if ($surface.form -in @('page', 'both') -and $surface.help) {
        if (-not $helpPages.ContainsKey($surface.help)) {
            $helpPages[$surface.help] = $surface
        }
    }
}
foreach ($guide in $onlineGuides) {
    foreach ($topic in $guide.helpTopics) {
        if (-not $helpPages.ContainsKey($topic)) { throw "Unknown help topic for $($guide.address): $topic" }
    }
}

Write-Host "Generating help pages for $($locales.Count) locales across $($helpPages.Count) distinct help topics..."

$expectedCapPaths = [Collections.Generic.List[string]]::new()
foreach ($capLocale in $locales) {
    $capLocaleDir = Join-Path $helpRoot $capLocale
    foreach ($capKey in $helpPages.Keys) {
        if ($Topics.Count -gt 0 -and $capKey -notin $Topics) { continue }
        if ($capKey -eq 'index' -or $capKey -in $uncaptured) { continue }
        $expectedCapPaths.Add((Join-Path $capLocaleDir "$capKey-light.png"))
        $expectedCapPaths.Add((Join-Path $capLocaleDir "$capKey-dark.png"))
    }
}
$existingCaps = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
if ($expectedCapPaths.Count -gt 0) {
    $capProbe = Test-FileDoPaths -Path $expectedCapPaths.ToArray()
    foreach ($cp in @($capProbe.paths)) {
        if ($cp.exists) { [void]$existingCaps.Add([string]$cp.path) }
    }
}

foreach ($locale in $locales) {
    $dir = if ($locale -in @('ar', 'ur')) { 'rtl' } else { 'ltr' }
    $localeDir = Join-Path $helpRoot $locale
    New-FileDoDirectory -Path $localeDir | Out-Null
    # One batch write per locale instead of one filedo process per page (FMSWIN-1621).
    $localePages = [ordered]@{}

    $helpWord = $helpWords[$locale]
    $purposeHead = $purposeHeadings[$locale]
    $orderHead = $orderHeadings[$locale]
    $elementsHead = $elementsHeadings[$locale]
    $relatedHead = $relatedHeadings[$locale]
    $siteLanguage = if ($locale -in 'ru', 'uk') { $locale } else { 'en' }

    # Generate each topic page
    foreach ($entry in $helpPages.GetEnumerator()) {
        $pageKey = $entry.Key
        if ($Topics.Count -gt 0 -and $pageKey -notin $Topics) { continue }
        if ($pageKey -eq 'index') { continue }   # written below as the list of topics; it has no window to capture
        $surface = $entry.Value
        $settingsContent = $settingsHelp.$pageKey.$locale
        # Specification 267: no generic page. A topic without authored copy in this language stops the build.
        if (-not $settingsContent) { throw "Authored help copy is required: $locale/$pageKey in scripts/settings-help-copy.json." }
        $title = [System.Net.WebUtility]::HtmlEncode($settingsContent.title)
        $pageTitle = if ($surface.exchangeServerTitle) { "Media Exchange Server - $title" } else { $title }
        $relatedSettings = ''
        if ($settingsContent) {
            $purposeText = [System.Net.WebUtility]::HtmlEncode($settingsContent.purpose)
            $orderHtml = ConvertTo-OrderHtml $settingsContent.order
            # Item R: a declared entry must exist in every language, or its glyph would silently vanish from one.
            $glyphTopic = $glyphDecl.topics.$pageKey
            if ($glyphTopic) {
                $sectionIds = @($settingsContent.sections | ForEach-Object { $_.id })
                foreach ($declared in $glyphTopic.entries.PSObject.Properties.Name) {
                    if ($declared -notin $sectionIds) { throw "help-element-glyphs.json: $pageKey/$declared is not a section of $locale/$pageKey in scripts/settings-help-copy.json." }
                }
            }
            $elementDetails = ($settingsContent.sections | ForEach-Object {
                # Specification L0308 section 3.2: a section with a numbered guide shows it opened, the steps before the text, so the
                # link that lands on its anchor lands on the steps.
                $sectionSteps = @($_.steps | Where-Object { $_ })
                $openAttr = if ($sectionSteps.Count -gt 0) { ' open' } else { '' }
                $stepsHtml = if ($sectionSteps.Count -gt 0) {
                    '<ol class="order">' + (($sectionSteps | ForEach-Object { '<li>' + [System.Net.WebUtility]::HtmlEncode($_) + '</li>' }) -join '') + '</ol>'
                } else { '' }
                $detail = '<details id="{0}"{3}><summary>{5}{1}</summary>{4}<p>{2}</p>' -f $_.id,
                    [System.Net.WebUtility]::HtmlEncode($_.title), [System.Net.WebUtility]::HtmlEncode($_.text), $openAttr, $stepsHtml,
                    (Get-ElementGlyphHtml $pageKey $_.id)
                if ($pageKey -eq 'share-settings' -and $_.id -eq 'drive') {
                    $detail += '<figure><img class="shot light" src="share-settings-drive-light.png" alt="Google Drive"><img class="shot dark" src="share-settings-drive-dark.png" alt="Google Drive"></figure>'
                }
                $detail + '</details>'
            }) -join "`n"
            # A Manager window points at the Manager's settings; a viewer window at the viewer's own Settings.
            $shareManagerWindows = @('share-main', 'scheduled-manager', 'scheduled-history', 'exchange-server')
            if ($surface.type -like 'FastMediaSorterCompanion.*' -or $surface.window -in $shareManagerWindows -or $pageKey -eq 'live-broadcast') {
                $relatedSettings = '<p><a href="share-settings.html">{0}</a> · <a href="sftp-settings.html">{1}</a> · <a href="exchange-server-settings.html">{2}</a></p>' -f
                    [System.Net.WebUtility]::HtmlEncode($settingsHelp.'share-settings'.$locale.title),
                    [System.Net.WebUtility]::HtmlEncode($settingsHelp.'sftp-settings'.$locale.title),
                    [System.Net.WebUtility]::HtmlEncode($settingsHelp.'exchange-server-settings'.$locale.title)
            } elseif ($pageKey -ne 'settings') {
                $viewerSettings = if ($settingsHelp.'settings'.$locale) { $settingsHelp.'settings'.$locale.title } else { 'Settings' }
                $relatedSettings = '<p><a href="settings.html">{0}</a></p>' -f [System.Net.WebUtility]::HtmlEncode($viewerSettings)
            }
            if ($pageKey -eq 'share-settings') {
                $elementDetails += '<p id="network"><a href="sftp-settings.html#network">SFTP</a></p><p id="hosting"><a href="sftp-settings.html#hosting">SFTP</a></p><p id="exchange"><a href="exchange-server-settings.html#exchange">{0}</a></p>' -f [System.Net.WebUtility]::HtmlEncode($settingsHelp.'exchange-server-settings'.$locale.title)
            }
        }

        $figureHtml = if ($pageKey -in $uncaptured) {
            '<figure id="capture" class="no-shot"><figcaption>' + [Net.WebUtility]::HtmlEncode($noShotNotes[$locale]) + '</figcaption></figure>'
        } else {
            "<figure id=`"capture`">`n    <img class=`"shot light`" src=`"$pageKey-light.png`" alt=`"$title`">`n    <img class=`"shot dark`" src=`"$pageKey-dark.png`" alt=`"$title`">`n  </figure>"
        }

        $markHtml = ''
        if ($surface.exchangeMark -eq 'full') {
            $markHtml = '<img class="exchange-head" src="../exchange-mark/full-256.png" width="128" height="128" alt="Media Exchange Server">'
        } elseif ($surface.exchangeMark -eq 'inline') {
            $term = [System.Net.WebUtility]::HtmlEncode($exchangeTerms[$locale])
            $markHtml = "<img class=`"exchange-inline`" src=`"../exchange-mark/exchange-mark-small.svg`" width=`"24`" height=`"24`" alt=`"$term`">"
        }
        # CONTEXT-HELP rule 11, SITE-FAMILY-MAP rule 4 pair (1.16): the help of the shared exchange
        # function names the browser sibling in Related. The anchor is the product's landing - its
        # map help cell is a dash, so no web help address is ever linked (L0349). An empty string
        # leaves the other topics' pages byte-identical.
        $webSiblingLink = ''
        if ($pageKey -like 'exchange-*') {
            $webSiblingLink = "`n    <a href=`"https://serzhyale.github.io/FastMediaSorter_WEB/`">FastMediaSorter for Web</a>"
        }
        $guideLinks = foreach ($guide in $onlineGuides) {
            if ($pageKey -notin $guide.helpTopics) { continue }
            $url = $guide.localeAddresses.$siteLanguage
            $label = $guide.guideLabels.$siteLanguage
            $web = [Net.WebUtility]::HtmlEncode($url)
            $caption = [Net.WebUtility]::HtmlEncode($label)
            "<li><a href=`"$web`" hreflang=`"$siteLanguage`"><span lang=`"$siteLanguage`">$caption</span></a></li>"
        }
        $guideNavigation = if ($guideLinks) { '<ul>' + ($guideLinks -join '') + '</ul>' } else { '' }
        $pageHtml = @"
<!doctype html>
<html lang="$locale" dir="$dir">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width,initial-scale=1">
  <meta name="referrer" content="no-referrer">
  <meta name="robots" content="noindex">
  <meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src 'self' data:; style-src 'self'; base-uri 'none'; form-action 'none'">
  <title>$pageTitle - Fast Media Sorter</title>
  $productIcon
  <link rel="stylesheet" href="../help.css">
</head>
<body>
<main>
  $(if ($surface.exchangeMark -eq 'full') { '<span class="exchange-picture">' + $markHtml + '</span>' })
  <h1 id="title">$(Get-ProductHeadHtml $pageTitle) $(if ($surface.exchangeMark -eq 'inline') { '<span class="exchange-picture">' + $markHtml + '</span> ' })$pageTitle</h1>
  <section id="purpose">
    <h2>$purposeHead</h2>
    <p>$purposeText</p>
  </section>
  $figureHtml
  <section id="order">
    <h2>$orderHead</h2>
    $orderHtml
  </section>
  <section id="elements">
    <h2>$elementsHead</h2>
$elementDetails
    $relatedSettings
  </section>
  <nav id="related">
    <h2>$relatedHead</h2>
    <a href="index.html">$helpWord</a>$webSiblingLink$guideNavigation
  </nav>
  <footer id="footer">
    Fast Media Sorter &amp; Sharing for Windows · <a href="index.html">$helpWord</a> · <a href="mailto:sza@ukr.net">Support</a>
  </footer>
</main>
</body>
</html>
"@

        $htmlPath = Join-Path $localeDir "$pageKey.html"
        $localePages[$htmlPath] = $pageHtml

        # Captures
        $lightCap = Join-Path $localeDir "$pageKey-light.png"
        $darkCap = Join-Path $localeDir "$pageKey-dark.png"
        if ($pageKey -notin $uncaptured -and (-not $existingCaps.Contains($lightCap) -or -not $existingCaps.Contains($darkCap))) {
            throw "Real captures are required: $locale/$pageKey. Run the applicable opt-in capture harness."
        }
    }

    # Generate index.html
    $indexList = [System.Text.StringBuilder]::new()
    $culture = [Globalization.CultureInfo]::GetCultureInfo($locale)
    $indexEntries = foreach ($entry in $helpPages.GetEnumerator()) {
        if ($entry.Key -eq 'index') { continue }
        $localized = $settingsHelp.($entry.Key).$locale
        [pscustomobject]@{ Key = $entry.Key; Name = $(if ($localized) { $localized.title } else { $entry.Value.name }) }
    }
    foreach ($entry in ($indexEntries | Sort-Object Name -Culture $culture.Name)) {
        $name = [System.Net.WebUtility]::HtmlEncode($entry.Name)
        $indexList.AppendLine("    <li><a href=`"$($entry.Key).html`">$name</a></li>") | Out-Null
    }

    $indexHtml = @"
<!doctype html>
<html lang="$locale" dir="$dir">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width,initial-scale=1">
  <meta name="referrer" content="no-referrer">
  <meta name="robots" content="noindex">
  <meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src 'self' data:; style-src 'self'; base-uri 'none'; form-action 'none'">
  <title>$helpWord - Fast Media Sorter</title>
  $productIcon
  <link rel="stylesheet" href="../help.css">
</head>
<body>
<main>
  <h1 id="title">$(Get-ProductHeadHtml $helpWord) $helpWord</h1>
  <p>$($indexIntros[$locale])</p>
  <ul>
$($indexList.ToString().TrimEnd())
  </ul>
</main>
</body>
</html>
"@

    $indexPath = Join-Path $localeDir 'index.html'
    $localePages[$indexPath] = $indexHtml
    Write-FileDoTexts -Items $localePages -Bom
}

Write-Host "Done. Generated help corpus in $helpRoot"
