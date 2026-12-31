# CONTEXT-HELP 0.6 section 11 item R, PRODUCT-IDENTITY rule 8 (ticket FMSWIN-0371): which ICON-SET glyph an element entry
# of a help page shows before its name. One reader of scripts/help-element-glyphs.json and of the control rows of
# src/Icons/IconMap.vb, shared by scripts/Build-ContextHelp.ps1 (renders the glyphs) and scripts/Test-ContextHelp.ps1 (judges
# the declaration against the code and the pages against the declaration), so the two cannot read them differently.

# Every control row of IconMap.vb: name -> glyph id and the program that shows it (Viewer or ShareManager).
if (-not (Get-Command Get-FileDoFiles -ErrorAction SilentlyContinue) -or -not (Get-Command Test-FileDoPath -ErrorAction SilentlyContinue)) {
    $fileDoHelper = Join-Path $PSScriptRoot 'FileDoCli.ps1'
    # bootstrap before FileDoCli is loaded
    if (Test-Path -LiteralPath $fileDoHelper -PathType Leaf) { . $fileDoHelper }
}
function Read-IconMapGlyphRows([string]$Root) {
    $rows = @{}
    $text = Read-FileDoText -Path (Join-Path $Root 'src/Icons/IconMap.vb')
    foreach ($m in [regex]::Matches($text, '\{"([^"]+)", New IconMeaning\("\1", "([^"]*)"([^\r\n]*)')) {
        $surface = if ($m.Groups[3].Value -match 'surface:=SM\b|IconSurface\.ShareManager') { 'ShareManager' } else { 'Viewer' }
        $rows[$m.Groups[1].Value] = [pscustomobject]@{ Glyph = $m.Groups[2].Value; Surface = $surface }
    }
    return $rows
}

# The declaration resolved to glyph ids: "<topic>/<section>" -> string[] (in the order the entry names them, each once).
# Throws on what no page could render: an IconMap control that is not a row, or a row without a vocabulary glyph.
function Resolve-HelpElementGlyphs([string]$Root) {
    $declFile = Join-Path $Root 'scripts/help-element-glyphs.json'
    $decl = Read-FileDoText -Path $declFile | ConvertFrom-Json
    if ($decl.schemaVersion -ne 1) { throw "scripts/help-element-glyphs.json: unsupported schemaVersion '$($decl.schemaVersion)'." }
    $iconRows = Read-IconMapGlyphRows $Root
    $entries = @{}
    foreach ($topic in $decl.topics.PSObject.Properties) {
        foreach ($entry in $topic.Value.entries.PSObject.Properties) {
            $ids = [Collections.Generic.List[string]]::new()
            foreach ($item in @($entry.Value)) {
                $glyphId = [string]$item
                if ($glyphId.StartsWith('iconmap:')) {
                    $control = $glyphId.Substring(8)
                    if (-not $iconRows.ContainsKey($control)) { throw "scripts/help-element-glyphs.json: $($topic.Name)/$($entry.Name) names '$control', which is not a row of src/Icons/IconMap.vb." }
                    $glyphId = $iconRows[$control].Glyph
                    if (-not $glyphId) { throw "scripts/help-element-glyphs.json: $($topic.Name)/$($entry.Name) names '$control', whose IconMap row carries no vocabulary glyph." }
                }
                if ($glyphId -notmatch '^[a-z]+\.[a-z0-9-]+$') { throw "scripts/help-element-glyphs.json: '$glyphId' in $($topic.Name)/$($entry.Name) is not a glyph id." }
                if (-not $ids.Contains($glyphId)) { $ids.Add($glyphId) }
            }
            $entries["$($topic.Name)/$($entry.Name)"] = [string[]]$ids
        }
    }
    return [pscustomobject]@{ Declaration = $decl; Entries = $entries; IconRows = $iconRows }
}

# The declaration against the code: each window is a help-map type of its topic; a plain glyph id is a literal the
# window's own source assigns (the files that declare its class, in that program's folder); an `iconmap:` control is a
# row of the same program; every glyph has its vendored file. Returns the problems found (none = an empty list).
function Test-HelpElementGlyphDeclaration([string]$Root, $Map, $Resolved) {
    $problems = [Collections.Generic.List[string]]::new()
    # Every finding below belongs to a declared topic: with none there is no source to read (FMSWIN-1625).
    if (@($Resolved.Declaration.topics.PSObject.Properties).Count -eq 0) { return , $problems }
    $companionDir = [IO.Path]::GetFullPath((Join-Path $Root 'src/FastMediaSorterCompanion')) + [IO.Path]::DirectorySeparatorChar
    $classFiles = @{}
    $vbPaths = @(Get-FileDoFiles -Path (Join-Path $Root 'src') -Name '*.vb' -ExcludeHidden | ForEach-Object fullPath |
        Where-Object { $_ -notlike '*\bin\*' -and $_ -notlike '*\obj\*' })
    $vbTexts = Read-FileDoTexts -Path $vbPaths   # one batch, not one filedo process per source file (FMSWIN-1621)
    foreach ($path in $vbPaths) {
        $ns = if ($path.StartsWith($companionDir, [StringComparison]::OrdinalIgnoreCase)) { 'FastMediaSorterCompanion' } else { 'fmsl' }
        $text = $vbTexts[[IO.Path]::GetFullPath($path)]
        if ($null -eq $text) { throw "source file was not read: $path" }
        foreach ($m in [regex]::Matches($text, '(?im)^\s*(?:(?:Partial|Public|Friend|NotInheritable|Private)\s+)*Class\s+([A-Za-z_][A-Za-z0-9_]*)')) {
            $key = "$ns.$($m.Groups[1].Value)"
            if (-not $classFiles.ContainsKey($key)) { $classFiles[$key] = [Collections.Generic.List[string]]::new() }
            $classFiles[$key].Add($text)
        }
    }
    $helpTypes = @{}
    foreach ($s in $Map.surfaces) {
        if (-not $s.help) { continue }
        if (-not $helpTypes.ContainsKey($s.help)) { $helpTypes[$s.help] = [Collections.Generic.List[string]]::new() }
        if ($s.type) { $helpTypes[$s.help].Add([string]$s.type) }
    }
    $allTypes = @($Map.surfaces | Where-Object { $_.type } | ForEach-Object { [string]$_.type })
    $glyphExistsCache = @{}
    foreach ($topic in $Resolved.Declaration.topics.PSObject.Properties) {
        $window = [string]$topic.Value.window
        if (-not $helpTypes.ContainsKey($topic.Name)) { $problems.Add("help-element-glyphs.json: topic '$($topic.Name)' is no help topic of help-map.json"); continue }
        $typed = $helpTypes[$topic.Name]
        if (($typed.Count -gt 0 -and $window -notin $typed) -or ($typed.Count -eq 0 -and $window -notin $allTypes)) {
            $problems.Add("help-element-glyphs.json: topic '$($topic.Name)' names window '$window', which is not the window help-map.json gives it")
            continue
        }
        $program = if ($window.StartsWith('FastMediaSorterCompanion.')) { 'ShareManager' } else { 'Viewer' }
        $sources = if ($classFiles.ContainsKey($window)) { $classFiles[$window] } else { $null }
        if (-not $sources) { $problems.Add("help-element-glyphs.json: no source declares the class of '$window'"); continue }
        foreach ($entry in $topic.Value.entries.PSObject.Properties) {
            foreach ($item in @($entry.Value)) {
                $id = [string]$item
                if ($id.StartsWith('iconmap:')) {
                    $row = $Resolved.IconRows[$id.Substring(8)]
                    if ($row -and $row.Surface -ne $program) { $problems.Add("help-element-glyphs.json: $($topic.Name)/$($entry.Name) names IconMap row '$($id.Substring(8))' of the $($row.Surface), not of the window's program") }
                    if ($row) { $id = $row.Glyph }
                } else {
                    $needle = '"' + $id + '"'
                    if (-not @($sources | Where-Object { $_.Contains($needle) }).Count) {
                        $problems.Add("help-element-glyphs.json: $($topic.Name)/$($entry.Name) shows '$id', which the code of '$window' does not assign (a stand-in, CONTEXT-HELP item R)")
                    }
                }
                $glyphPath = Join-Path $Root "assets/glyphs/$id.svg"
                if (-not $glyphExistsCache.ContainsKey($glyphPath)) {
                    $glyphExistsCache[$glyphPath] = [bool](Test-FileDoPath -Path $glyphPath -PathType Leaf)
                }
                if (-not $glyphExistsCache[$glyphPath]) { $problems.Add("help-element-glyphs.json: $($topic.Name)/$($entry.Name) shows '$id', which has no vendored assets/glyphs/$id.svg") }
            }
        }
    }
    return , $problems
}

# The glyph ids a generated page shows per entry: section id -> string[] in page order; also the glyphs found outside an
# entry's name or without the hidden-from-assistive-technology marker.
function Read-PageElementGlyphs([string]$Html) {
    $perEntry = @{}
    $misplaced = [Collections.Generic.List[string]]::new()
    $inSummaries = 0
    foreach ($d in [regex]::Matches($Html, '<details id="([^"]+)"[^>]*><summary>(.*?)</summary>', 'Singleline')) {
        $summary = $d.Groups[2].Value
        $glyphs = @([regex]::Matches($summary, '<svg class="element-glyph"[^>]*>'))
        $inSummaries += $glyphs.Count
        $perEntry[$d.Groups[1].Value] = [string[]]@($glyphs | ForEach-Object { [regex]::Match($_.Value, 'data-glyph="([^"]+)"').Groups[1].Value })
        if ($glyphs.Count -gt 0) {
            if ($summary -notmatch '^(?:<svg class="element-glyph"[^>]*>.*?</svg>)+[^<\s]') { $misplaced.Add("$($d.Groups[1].Value): the glyph does not stand before the name") }
            foreach ($g in $glyphs) { if ($g.Value -notmatch 'aria-hidden="true"') { $misplaced.Add("$($d.Groups[1].Value): a glyph is not hidden from assistive technology") } }
        }
    }
    $total = [regex]::Matches($Html, 'class="element-glyph"').Count
    if ($total -ne $inSummaries) { $misplaced.Add("$($total - $inSummaries) glyph(s) outside an entry's name") }
    return [pscustomobject]@{ PerEntry = $perEntry; Misplaced = $misplaced }
}
