<#
.SYNOPSIS
    Imports the catalog glyphs this product renders, or checks that the vendored copies still match.

.DESCRIPTION
    The iconography catalog (contracts ICON-SET / ICON-RENDER / ICON-EXTERNAL) is the source of truth.
    This repository vendors only the glyph files it renders, into assets/glyphs/ with their SHA-256 in
    assets/glyphs/PROVENANCE.txt, plus the vocabulary its tests read, into
    tests/Lite.Tests/TestData/icon-vocabulary/. Never hand-edit either folder - re-run this script.

    Without -Check the script re-imports both and rewrites both provenance files.
    With -Check it writes nothing and compares the vendored files against the CATALOG, not against the
    local provenance record: a glyph redrawn in the catalog is drift even while every local hash still
    matches PROVENANCE.txt.

    The catalog root: -CatalogRoot, then FMS_CONTRACTS_ROOT in the process, then the same variable at
    user scope. CLAUDE.md names the location; this script never carries a literal path to it.

.NOTES
    Exit codes (CHECK-VERDICT):
      0 - -Check: every vendored file matches the catalog; import: the import completed.
      1 - -Check: drift - a vendored file differs from the catalog, is missing, is not declared, or a
          provenance record disagrees with the files or the catalog.
      2 - could not verify / could not import: no catalog root, or the catalog is unreachable or lacks
          a declared glyph or the vocabulary, or its vocabulary.version carrier is malformed or names
          a MAJOR higher than the one this tool was built against (ICON-SET section 5).
#>
[CmdletBinding()]
param(
    [string]$CatalogRoot = '',
    [switch]$Check
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

# An unexpected terminating error must not surface as exit 1, which reads as drift.
trap {
    Write-Host "  $($_.Exception.Message)"
    Write-Host 'Sync-IconGlyphs: COULD NOT VERIFY (the script failed)'
    exit 2
}

# This is deliberately a small, declared product subset.  The catalog remains the
# source of truth; adding a mapped meaning means adding it here as well.
$glyphIds = @(
    # Dialog answers and command verbs (WINDOWS-UI 0.4 section 11: a glyph on every command button).
    'action.confirm', 'action.cancel', 'nav.close', 'nav.minimize', 'action.save', 'action.remove', 'action.reset', 'action.clear-all', 'action.clear-input',
    'action.import', 'action.export', 'action.swap', 'action.revert', 'action.test-connection', 'action.install',
    'action.reconnect', 'action.verify', 'action.show-code', 'action.paste', 'action.move', 'action.run', 'action.undo',
    'action.redo', 'action.adjust', 'action.filter', 'action.email', 'action.change-password', 'action.mount-disk',
    'action.unmount-disk', 'action.auto-mount', 'action.convert', 'action.upload', 'action.secure',
    'nav.back', 'nav.forward', 'nav.open-external', 'nav.exit', 'media.stop', 'media.cast', 'media.audio-track', 'app.help',
    # ICON-SET 0.35: the replayable welcome tour, distinct from app.help (explain this window) and app.info (details).
    # Status "proposed" in the catalog: the first product to ship it says so in a proposal (ICON-SET rule 6).
    'app.tour',
    'system.network-off', 'system.power',
    'action.add', 'action.choose-file', 'action.choose-folder', 'action.convert-to-video', 'action.copy', 'action.crop', 'action.delete', 'action.download', 'action.edit',
    'action.extract-text', 'action.refresh', 'action.rename', 'action.search', 'action.send-to',
    'action.share', 'action.translate', 'action.replace', 'action.skip', 'action.create-shortcut',
    'action.unarchive', 'action.rotate', 'action.flip',
    # ICON-SET 0.32 section 17: exchange meanings; Drive is a brand, so single-tone controls use words.
    'source.exchange-server', 'feature.server-relay', 'action.connect-device', 'action.send-clipboard', 'action.receive-clipboard', 'content.invitation', 'content.guest',
    # Specification 203 T-UI-1: the rail glyph of the Share Manager's Google Drive settings page (Drive itself is a brand, so the
    # single-tone rail uses the catalog's plain cloud, never the logo).
    'source.cloud',
    # The recipients table's and the chrome panels' pin button: the catalog's push-pin, filled while pinned and
    # its outlined state variant while free (a line-drawn tilted pin read as a second pencil next to action.edit).
    'action.pin', 'action.pin--off',
    # The move handle of a movable floating panel (specification L0281 T-3): the catalog's drag handle, in the pin's rest ink.
    'action.reorder',
    'app.info', 'app.settings', 'content.apps', 'content.audio', 'content.disk-container', 'content.folder', 'content.image',
    # FMSWIN-1093: local drive types in the Files window Places tree (content.disk-container means .fdd containers).
    'system.storage', 'source.removable',
    'content.video', 'content.document', 'device.phone', 'view.screen',
    'media.exit-fullscreen', 'media.fullscreen', 'media.mute', 'media.next', 'media.pause',
    'media.play', 'media.previous', 'media.random', 'media.slideshow', 'media.volume',
    'nav.collapse', 'nav.expand', 'nav.more', 'nav.scroll-top', 'source.recent', 'source.resource',
    # BUTTONS 2.0 section 2 rule 3: a menu carries a trailing downward marker and child navigation a trailing
    # reading-direction chevron, both from ICON-SET (specification 279 T-3): the chrome's menu button and path list
    # draw nav.dropdown, a submenu row draws nav.go-to (rtl "mirror" in the vocabulary).
    'nav.dropdown', 'nav.go-to', 'nav.maximize', 'nav.restore', 'view.always-on-top', 'view.always-on-top--off',
    # The site header's theme switch (BUTTONS 2.0: a header command carries its glyph; PAGE-STYLE 3.1).
    'app.theme',
    # L0351: the catalog reuses ruled by ICON-SET 0.39 section 24 item C.1 - the accounts and Drive sign-in
    # blocks and the scheduled operations block of the Share Manager's settings rail draw these records.
    'content.person', 'app.schedule',
    # L0358: the rail's live-broadcast child row (managerSettingsNav_live, L0351) draws the catalog record.
    'feature.live-broadcast',
    # ICON-SET 0.42 / 0.45: the twelve meanings the settings destinations of the Share Manager draw plus the two
    # cogs (`system.service`, `feature.remote-admin` absorbed into the catalog) and `action.rename` (redrawn in
    # ICON-SET 0.45 as text field with I-beam caret); `device.computer` is a record with a declared share (item K).
    'action.autostart', 'system.local-network', 'system.network-policy', 'system.address-ports', 'feature.hosting-status',
    'content.devices', 'feature.publishing', 'content.server-clipboard', 'device.computer', 'feature.transfer-queue',
    'feature.remote-admin', 'system.service',
    'status.error', 'status.locked', 'status.ok', 'status.unknown', 'status.warning',
    'system.internet', 'system.wifi', 'tool.brush', 'tool.eraser', 'tool.oval', 'tool.rectangle', 'tool.text', 'view.grid'
)

# ICON-SET section 15 (0.30): a meaning the catalog has no record for is drawn by the product, shipped under the
# id it proposes, and proposed in the same change. These files are NOT compared with the catalog - they are the
# product's own drawings, held by a provenance line - and the script fails the day the catalog holds the id, so the
# product converges on the catalog's drawing (section 15, "What the owner does").
# Empty since ICON-SET 0.42: the twelve provisional drawings of L0351 became catalog records (FMSWIN-0370 moved ten of
# them to $glyphIds, device.computer too, and the two cogs to $redrawnGlyphs). The mechanism stays for the next section 15 case.
$productGlyphs = @()

# ICON-SET section 15 step 4: none at present (`system.service` and `feature.remote-admin` were absorbed into
# the catalog; kept empty so any future filed redraw drops cleanly into place).
$redrawnGlyphs = [ordered]@{}
$redrawnIds = @($redrawnGlyphs.Keys)

$subject = 'Sync-IconGlyphs'

function Stop-Verdict([int]$Code, [string]$Word, [string[]]$Lines = @()) {
    foreach ($l in $Lines) { Write-Host "  $l" }
    Write-Host "${subject}: $Word"
    exit $Code
}

function Get-Sha256([string]$Path) {
    Get-FileDoSha256 -Path $Path
}

if (-not $CatalogRoot) { $CatalogRoot = $env:FMS_CONTRACTS_ROOT }
if (-not $CatalogRoot) { $CatalogRoot = [Environment]::GetEnvironmentVariable('FMS_CONTRACTS_ROOT', 'User') }

# BUILD-EVIDENCE rule 1: say what this run judges before it judges anything.
Write-Subject $subject "$(if ($Check) { '-Check: the vendored glyphs and the test vocabulary against' } else { 'import: the glyphs and the vocabulary from' }) the catalog at '$(if ($CatalogRoot) { $CatalogRoot } else { 'no root given' })'"

if (-not $CatalogRoot) {
    Stop-Verdict 2 'COULD NOT VERIFY' @('no catalog root: pass -CatalogRoot or set FMS_CONTRACTS_ROOT (CLAUDE.md names the location)')
}

$iconography = Join-Path $CatalogRoot 'iconography'
$sourceGlyphs = Join-Path $iconography 'glyphs'
$sourceVocabulary = Join-Path $iconography 'vocabulary.jsonl'
$sourceVersion = Join-Path $iconography 'vocabulary.version'
$sourceReadme = Join-Path $iconography 'README.md'
$requiredPaths = @($sourceGlyphs, $sourceVocabulary, $sourceVersion, $sourceReadme)
$requiredFulls = @($requiredPaths | ForEach-Object { [IO.Path]::GetFullPath($_) })
$requiredByPath = @{}
foreach ($row in @((Test-FileDoPaths -Path $requiredFulls).paths)) {
    $requiredByPath[[IO.Path]::GetFullPath($row.path)] = $row
}
for ($i = 0; $i -lt $requiredPaths.Count; $i++) {
    $row = $requiredByPath[$requiredFulls[$i]]
    if (-not $row -or -not $row.exists) {
        Stop-Verdict 2 'COULD NOT VERIFY' @("the iconography catalog is unreachable: '$($requiredPaths[$i])' was not found")
    }
}

# ICON-SET section 5: the carrier is one line, "ICON-SET <MAJOR>.<MINOR>". A build-time reader refuses a
# MAJOR higher than the one it was built against (a MAJOR re-learns meanings: a glyph changing shape, a
# meaning split or merged, a canonical name replaced) and accepts a higher MINOR. This tool and the code
# that reads what it vendors were last read against MAJOR 0.
$builtAgainstMajor = 0
$carrier = ([string](@(Read-FileDoLines -Path $sourceVersion -Head 1) | Select-Object -First 1)).Trim()
if ($carrier -notmatch '^ICON-SET (\d+)\.(\d+)$') {
    Stop-Verdict 2 'COULD NOT VERIFY' @("vocabulary.version holds '$carrier', not 'ICON-SET <MAJOR>.<MINOR>' (ICON-SET section 5)")
}
if ([int]$Matches[1] -gt $builtAgainstMajor) {
    Stop-Verdict 2 'COULD NOT VERIFY' @("the catalog is at $carrier, a higher MAJOR than this tool was built against (ICON-SET $builtAgainstMajor.x): a MAJOR amendment re-learns meanings, so read the amendment and the code that uses the vendored glyphs and vocabulary against it, then raise `$builtAgainstMajor here (ICON-SET section 5)")
}
$allCatalogIds = @($productGlyphs) + @($glyphIds) + @($redrawnIds)
$catalogExists = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
if ($allCatalogIds.Count -gt 0) {
    $catalogPaths = @($allCatalogIds | ForEach-Object { [IO.Path]::GetFullPath((Join-Path $sourceGlyphs ($_ + '.svg'))) })
    foreach ($row in @((Test-FileDoPaths -Path $catalogPaths).paths)) {
        if ($row -and $row.exists) { [void]$catalogExists.Add([IO.Path]::GetFullPath($row.path)) }
    }
}
$nowInCatalog = @($productGlyphs | Where-Object { $catalogExists.Contains([IO.Path]::GetFullPath((Join-Path $sourceGlyphs ($_ + '.svg')))) })
if ($nowInCatalog.Count -gt 0) {
    Stop-Verdict 1 'FAIL (a product-drawn glyph is now in the catalog)' @($nowInCatalog | ForEach-Object { "'$_' is in the catalog now: move it from `$productGlyphs to `$glyphIds and take the catalog drawing (ICON-SET section 15)" })
}
$missingInCatalog = @(($glyphIds + $redrawnIds) | Where-Object { -not $catalogExists.Contains([IO.Path]::GetFullPath((Join-Path $sourceGlyphs ($_ + '.svg')))) })
if ($missingInCatalog.Count -gt 0) {
    Stop-Verdict 2 'COULD NOT VERIFY' @($missingInCatalog | ForEach-Object { "declared glyph '$_' is missing from the catalog" })
}

# "ICON-SET 0.13; ICON-RENDER 0.11; ICON-EXTERNAL 0.9", read from the contract blocks.
$contractVersions = [System.Collections.Generic.List[string]]::new()
$pendingId = $null
foreach ($line in @(Read-FileDoLines -Path $sourceReadme)) {
    if ($line -match '^id:\s*(\S+)') { $pendingId = $Matches[1] }
    elseif ($line -match '^version:\s*(\S+)' -and $pendingId) { $contractVersions.Add("$pendingId $($Matches[1])"); $pendingId = $null }
}
$versionsText = $contractVersions -join '; '
$iconSetVersion = ($contractVersions | Where-Object { $_ -like 'ICON-SET *' } | Select-Object -First 1) -replace '^ICON-SET ', ''
$vocabularyHash = Get-Sha256 $sourceVocabulary

$repoRoot = Split-Path -Parent $PSScriptRoot
$destination = Join-Path $repoRoot 'assets\glyphs'
$glyphProvenance = Join-Path $destination 'PROVENANCE.txt'
$vocabularyDir = Join-Path $repoRoot 'tests\Lite.Tests\TestData\icon-vocabulary'
$vendoredVocabulary = Join-Path $vocabularyDir 'vocabulary.jsonl'
$vocabularyProvenance = Join-Path $vocabularyDir 'PROVENANCE.txt'

if ($Check) {
    $drift = [System.Collections.Generic.List[string]]::new()

    $recorded = @{}
    if (Test-FileDoPath -Path $glyphProvenance) {
        $provText = Read-FileDoText -Path $glyphProvenance
        foreach ($line in @($provText -split "`r?`n")) {
            $parts = @($line -split '\s+' | Where-Object { $_ })
            if ($parts.Count -eq 2 -and $parts[0].EndsWith('.svg')) { $recorded[$parts[0]] = $parts[1] }
        }
        if ($provText.IndexOf("Catalog versions: $versionsText", [StringComparison]::OrdinalIgnoreCase) -lt 0) {
            $drift.Add("assets/glyphs/PROVENANCE.txt does not record the catalog versions '$versionsText'")
        }
        if ($provText.IndexOf("Vocabulary SHA-256: $vocabularyHash", [StringComparison]::OrdinalIgnoreCase) -lt 0) {
            $drift.Add('assets/glyphs/PROVENANCE.txt records a different vocabulary SHA-256 than the catalog')
        }
    } else {
        $drift.Add('assets/glyphs/PROVENANCE.txt is missing')
    }

    $srcGlyphHashes = Get-FileDoDirSha256Map -Path $sourceGlyphs
    $dstGlyphHashes = if (Test-FileDoPath -Path $destination -PathType Container) { Get-FileDoDirSha256Map -Path $destination } else { @{} }
    $dstExists = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    if ($allCatalogIds.Count -gt 0) {
        $dstPaths = @($allCatalogIds | ForEach-Object { [IO.Path]::GetFullPath((Join-Path $destination ($_ + '.svg'))) })
        foreach ($row in @((Test-FileDoPaths -Path $dstPaths).paths)) {
            if ($row -and $row.exists) { [void]$dstExists.Add([IO.Path]::GetFullPath($row.path)) }
        }
    }

    foreach ($id in $productGlyphs) {
        $name = $id + '.svg'
        $target = Join-Path $destination $name
        if (-not $dstExists.Contains([IO.Path]::GetFullPath($target))) { $drift.Add("$name is declared as product-drawn but the file is missing"); continue }
        $vendored = if ($dstGlyphHashes.ContainsKey($name)) { $dstGlyphHashes[$name] } else { Get-Sha256 $target }
        if (-not $recorded.ContainsKey($name)) { $drift.Add("$name has no line in PROVENANCE.txt") }
        elseif ($recorded[$name] -ne $vendored) { $drift.Add("$name does not match its PROVENANCE.txt line") }
    }

    foreach ($id in $glyphIds) {
        $name = $id + '.svg'
        $target = Join-Path $destination $name
        if (-not $dstExists.Contains([IO.Path]::GetFullPath($target))) { $drift.Add("$name is declared but not vendored"); continue }
        $vendored = if ($dstGlyphHashes.ContainsKey($name)) { $dstGlyphHashes[$name] } else { Get-Sha256 $target }
        $catalogSha = if ($srcGlyphHashes.ContainsKey($name)) { $srcGlyphHashes[$name] } else { Get-Sha256 (Join-Path $sourceGlyphs $name) }
        if ($vendored -ne $catalogSha) { $drift.Add("$name differs from the catalog") }
        if (-not $recorded.ContainsKey($name)) { $drift.Add("$name has no line in PROVENANCE.txt") }
        elseif ($recorded[$name] -ne $vendored) { $drift.Add("$name does not match its PROVENANCE.txt line") }
    }
    foreach ($id in $redrawnIds) {
        $name = $id + '.svg'
        $target = Join-Path $destination $name
        if (-not $dstExists.Contains([IO.Path]::GetFullPath($target))) { $drift.Add("$name is declared as redrawn but the file is missing"); continue }
        $vendored = if ($dstGlyphHashes.ContainsKey($name)) { $dstGlyphHashes[$name] } else { Get-Sha256 $target }
        $catalogSha = if ($srcGlyphHashes.ContainsKey($name)) { $srcGlyphHashes[$name] } else { Get-Sha256 (Join-Path $sourceGlyphs $name) }
        if (-not $recorded.ContainsKey($name)) { $drift.Add("$name has no line in PROVENANCE.txt") }
        elseif ($recorded[$name] -ne $vendored) { $drift.Add("$name does not match its PROVENANCE.txt line") }
        if ($vendored -eq $catalogSha) {
            $drift.Add("$name equals the catalog file now - the catalog took the redraw: move '$id' from `$redrawnGlyphs to `$glyphIds")
        }
        # The divergence stays honest: the path this file draws is the one the filed revision carries, byte for byte.
        $revision = $redrawnGlyphs[$id]
        $revisionPath = Join-Path $iconography $revision
        if (-not (Test-FileDoPath -Path $revisionPath)) {
            $drift.Add("$name names the revision '$revision', which the catalog does not hold")
        } else {
            $pathData = [regex]::Match((Read-FileDoText -Path $target), '\bd="([^"]+)"').Groups[1].Value
            if ($pathData.Length -eq 0 -or (Read-FileDoText -Path $revisionPath).IndexOf($pathData, [StringComparison]::OrdinalIgnoreCase) -lt 0) {
                $drift.Add("$name draws a path that '$revision' does not carry")
            }
        }
    }
    if (Test-FileDoPath -Path $destination) {
        foreach ($file in Get-FileDoFiles -Path $destination -Depth 1 -Name '*.svg' -ExcludeHidden) {
            $baseName = [IO.Path]::GetFileNameWithoutExtension($file.name)
            if (($glyphIds -notcontains $baseName) -and ($productGlyphs -notcontains $baseName) -and ($redrawnIds -notcontains $baseName)) { $drift.Add("$($file.name) is vendored but not declared in this script") }
        }
    }

    if (-not (Test-FileDoPath -Path $vendoredVocabulary)) {
        $drift.Add('the test vocabulary copy is missing')
    } elseif ((Get-Sha256 $vendoredVocabulary) -ne $vocabularyHash) {
        $drift.Add('the test vocabulary copy differs from the catalog')
    }
    if (-not (Test-FileDoPath -Path $vocabularyProvenance) -or
        (Read-FileDoText -Path $vocabularyProvenance).IndexOf("Source SHA-256: $vocabularyHash", [StringComparison]::OrdinalIgnoreCase) -lt 0) {
        $drift.Add('the test vocabulary PROVENANCE.txt does not record the catalog SHA-256')
    }

    if ($drift.Count -gt 0) {
        Stop-Verdict 1 "FAIL ($($drift.Count) drift, catalog $versionsText)" $drift
    }
    Stop-Verdict 0 "PASS ($($glyphIds.Count) glyphs and the vocabulary match the catalog, $($redrawnIds.Count) redrawn under a filed revision, $versionsText)"
}

[void](New-FileDoDirectory -Path @($destination, $vocabularyDir))

# A vendored glyph the list no longer declares would otherwise linger with no provenance line.
foreach ($file in Get-FileDoFiles -Path $destination -Depth 1 -Name '*.svg' -ExcludeHidden) {
    $baseName = [IO.Path]::GetFileNameWithoutExtension($file.name)
    if (($glyphIds -notcontains $baseName) -and ($productGlyphs -notcontains $baseName) -and ($redrawnIds -notcontains $baseName)) { Remove-FileDoItem -Path $file.fullPath -Permanent }
}

$provenance = [System.Collections.Generic.List[string]]::new()
$provenance.Add('ICONOGRAPHY VENDORED ARTIFACT')
$provenance.Add('Do not hand-edit SVG files in this folder. Regenerate with scripts/Sync-IconGlyphs.ps1.')
$provenance.Add("Catalog versions: $versionsText")
$provenance.Add("Vocabulary SHA-256: $vocabularyHash")
$provenance.Add('')

foreach ($id in $glyphIds) {
    $target = Join-Path $destination ($id + '.svg')
    Copy-FileDoItem -Source (Join-Path $sourceGlyphs ($id + '.svg')) -Destination $target -Replace -Permanent
    # Catalog timestamps can predate the last build output: stamp the imported copy so an incremental build of
    # the embedded-resource projects (the Share Manager and the viewer) notices the file (a glyph whose catalog
    # file is older than the last build was silently left out of the assembly).
    # Updating LastWriteTimeUtc for MSBuild PreserveNewest; keep native.
    (Get-Item -LiteralPath $target).LastWriteTimeUtc = [DateTime]::UtcNow
}
$dstGlyphHashes = Get-FileDoDirSha256Map -Path $destination
foreach ($id in $glyphIds) {
    $name = $id + '.svg'
    $sha = if ($dstGlyphHashes.ContainsKey($name)) { $dstGlyphHashes[$name] } else { Get-Sha256 (Join-Path $destination $name) }
    $provenance.Add("$name  $sha")
}

if ($redrawnIds.Count -gt 0) {
    $provenance.Add('')
    $provenance.Add('Redrawn (the catalog holds an older drawing of the id; the product draws the path its filed revision carries and is held to that revision, not to the catalog file):')
    foreach ($id in $redrawnIds) {
        $name = $id + '.svg'
        $target = Join-Path $destination $name
        if (-not (Test-FileDoPath -Path $target)) { Stop-Verdict 2 'COULD NOT IMPORT' @("the redrawn glyph '$id' has no file in assets/glyphs") }
        $sha = if ($dstGlyphHashes.ContainsKey($name)) { $dstGlyphHashes[$name] } else { Get-Sha256 $target }
        $provenance.Add("$name  $sha")
    }
}
if ($productGlyphs.Count -gt 0) {
    $provenance.Add('')
    $provenance.Add('Product-drawn (not from the catalog; compared with the catalog only to notice that it now holds the id):')
    foreach ($id in $productGlyphs) {
        $name = $id + '.svg'
        $target = Join-Path $destination $name
        if (-not (Test-FileDoPath -Path $target)) { Stop-Verdict 2 'COULD NOT IMPORT' @("the product-drawn glyph '$id' has no file in assets/glyphs") }
        $sha = if ($dstGlyphHashes.ContainsKey($name)) { $dstGlyphHashes[$name] } else { Get-Sha256 $target }
        $provenance.Add("$name  $sha")
    }
}

[void](Write-FileDoText -Path $glyphProvenance -Text (($provenance -join "`r`n") + "`r`n") -Encoding 'utf-8' -Replace)

Copy-FileDoItem -Source $sourceVocabulary -Destination $vendoredVocabulary -Replace -Permanent
# MSBuild uses PreserveNewest for this test fixture. Catalog timestamps can predate
# an older build output, so stamp the imported copy rather than retaining the source time.
# Updating LastWriteTimeUtc for MSBuild PreserveNewest; keep native.
(Get-Item -LiteralPath $vendoredVocabulary).LastWriteTimeUtc = [DateTime]::UtcNow
$vocabLines = @(
    'ICONOGRAPHY VOCABULARY ARTIFACT',
    "Catalog version: $iconSetVersion",
    "Source SHA-256: $vocabularyHash",
    'Source: iconography/vocabulary.jsonl',
    "Taken: $(Get-Date -Format 'yyyy-MM-dd')"
)
[void](Write-FileDoText -Path $vocabularyProvenance -Text (($vocabLines -join "`r`n") + "`r`n") -Encoding 'utf-8' -Replace)

Stop-Verdict 0 "SYNCED ($($glyphIds.Count) glyphs and the vocabulary, $($redrawnIds.Count) redrawn under a filed revision kept, $versionsText)"
