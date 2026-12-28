<#
.SYNOPSIS
    Prove that every visible text says the product's current name and that no old form survives
    without a written reason (ticket 111, docs/guides/PRODUCT_NAMING.md).
.DESCRIPTION
    Two judgements, both over the current files on disk (never Git history):

      1. FORBIDDEN forms - "FastMediaSorter LITE", "Fast Media Sorter LITE", "Fast Media Sorter Lite",
         the previous full name "Fast Media Sorter for Windows", a bare LITE / Lite word, and the exchange
         server's name cut short to a bare "Exchange Server" (owner rule 133 section 4). A hit is
         accepted only when a record of scripts/product-naming-allow.jsonl covers it: a path glob, a
         regular expression the offending line must match, and a one-sentence reason. A record
         without a reason, a glob or a pattern is itself a failure, and so is a record that covers
         nothing (a stale allowance hides the next regression).
      2. REQUIRED forms - the places where the current name must be spelled out: the main window's
         title bar, both assembly metadata sets, the installer's AppName, the MSIX DisplayName, the
         names module (including the exchange server's constant) and the naming table's exchange anchors.

    Ends in the shared one-line verdict (CHECK-VERDICT): exit 0 PASS / 1 FAIL / 2 COULD NOT VERIFY.
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [switch]$ShowAllowed,
    [int]$Limit = 60,
    # Changed-files mode (FMSWIN-0414): inspect only these repo-relative files; the stale allow-list
    # judgement needs the whole tree and is skipped, the required forms still run.
    [string[]]$Path = @()
)
$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'Test-ProductNaming' 2 'the check could not complete' }
$Root = [IO.Path]::GetFullPath($Root)
Write-Subject 'Test-ProductNaming' "visible product names and the allow-list; $(Get-TreeLabel $Root)"

$allowFile = Join-Path $Root 'scripts/product-naming-allow.jsonl'
if (-not (Test-FileDoPath -Path $allowFile -PathType Leaf)) { Exit-Verdict 'Test-ProductNaming' 2 'scripts/product-naming-allow.jsonl is missing' }

$problems = [Collections.Generic.List[string]]::new()
function Problem([string]$message) { $problems.Add($message) }

# --- the allow-list -------------------------------------------------------------------------------
$allow = [Collections.Generic.List[object]]::new()
$lineNo = 0
foreach ($raw in (Read-FileDoLines -Path $allowFile -Encoding 'utf-8' -MaxBytes '8MB')) {
    $lineNo++
    if (-not $raw.Trim() -or $raw.TrimStart().StartsWith('#')) { continue }
    try { $r = $raw | ConvertFrom-Json } catch { Problem "allow-list line ${lineNo}: not valid JSON"; continue }
    foreach ($field in 'path', 'pattern', 'reason') {
        if (-not $r.$field -or -not "$($r.$field)".Trim()) { Problem "allow-list line ${lineNo}: record lacks '$field'" }
    }
    if (-not $r.path -or -not $r.pattern) { continue }
    try { $rx = [regex]::new([string]$r.pattern, 'IgnoreCase') } catch { Problem "allow-list line ${lineNo}: pattern is not a regex"; continue }
    $allow.Add([pscustomobject]@{ Line = $lineNo; Path = [string]$r.path; Rx = $rx; Reason = [string]$r.reason; Hits = 0 })
}

# --- the files ------------------------------------------------------------------------------------
$textExt = '.vb', '.vbproj', '.props', '.targets', '.config', '.resx', '.sln', '.md', '.html', '.htm', '.json', '.jsonl',
           '.yaml', '.yml', '.iss', '.ps1', '.psm1', '.xml', '.csv', '.txt', '.js', '.css', '.manifest', '.appxmanifest', '.toml', '.go'
# Tracked vendored/payload trees and build-output folders excluded from product-naming scans in both
# modes and in -Path runs; all git-ignored working files and directories come from the ignore files
# themselves when rg is absent.
$skip = '^(packages/|payload/|node_modules/|\.git/)|(^|/)(bin|obj)/'

function ConvertTo-IgnoreRegexBody([string]$Pattern) {
    $sb = [Text.StringBuilder]::new()
    $i = 0
    while ($i -lt $Pattern.Length) {
        $c = $Pattern[$i]
        if ($c -eq '\' -and ($i + 1) -lt $Pattern.Length) {
            [void]$sb.Append([regex]::Escape([string]$Pattern[$i + 1]))
            $i += 2
            continue
        }
        if ($c -eq '*' -and ($i + 1) -lt $Pattern.Length -and $Pattern[$i + 1] -eq '*') {
            $prevSlash = ($i -eq 0) -or ($Pattern[$i - 1] -eq '/')
            $nextSlash = (($i + 2) -lt $Pattern.Length) -and ($Pattern[$i + 2] -eq '/')
            $atEnd = ($i + 2) -eq $Pattern.Length
            if ($prevSlash -and $nextSlash) {
                [void]$sb.Append('(?:.+/)?')
                $i += 3
                continue
            }
            if ($prevSlash -and $atEnd) {
                [void]$sb.Append('.*')
                $i += 2
                continue
            }
            [void]$sb.Append('[^/]*')
            $i += 2
            continue
        }
        if ($c -eq '*') { [void]$sb.Append('[^/]*'); $i++; continue }
        if ($c -eq '?') { [void]$sb.Append('[^/]'); $i++; continue }
        if ($c -eq '[') {
            $j = $i + 1
            if ($j -lt $Pattern.Length -and ($Pattern[$j] -eq '!' -or $Pattern[$j] -eq '^')) { $j++ }
            if ($j -lt $Pattern.Length -and $Pattern[$j] -eq ']') { $j++ }
            while ($j -lt $Pattern.Length) {
                if ($Pattern[$j] -eq '\' -and ($j + 1) -lt $Pattern.Length) { $j += 2; continue }
                if ($Pattern[$j] -eq ']') { break }
                $j++
            }
            if ($j -lt $Pattern.Length -and $Pattern[$j] -eq ']') {
                $inner = $Pattern.Substring($i + 1, $j - $i - 1)
                if ($inner.StartsWith('!')) { $inner = '^' + $inner.Substring(1) }
                [void]$sb.Append('(?!/)[').Append($inner).Append(']')
                $i = $j + 1
                continue
            }
        }
        [void]$sb.Append([regex]::Escape([string]$c))
        $i++
    }
    return $sb.ToString()
}

function Add-IgnoreRulesFromFile([Collections.Generic.List[object]]$Target, [string]$FilePath, [string]$BaseRel) {
    if (-not (Test-FileDoPath -Path $FilePath -PathType Leaf)) { return }
    try {
        $lines = Read-FileDoLines -Path $FilePath -Encoding 'utf-8' -MaxBytes '8MB'
    } catch {
        if ($_.Exception -is [IO.FileNotFoundException] -or $_.Exception -is [IO.DirectoryNotFoundException] -or $_.Exception.Message -match 'exit 11|File not found') { return }
        throw
    }
    $parsed = [Collections.Generic.List[object]]::new()
    foreach ($raw in $lines) {
        if (-not $raw) { continue }
        $end = $raw.Length
        while ($end -gt 0 -and $raw[$end - 1] -eq ' ') {
            $bs = 0; $k = $end - 2
            while ($k -ge 0 -and $raw[$k] -eq '\') { $bs++; $k-- }
            if (($bs % 2) -eq 1) { break }
            $end--
        }
        if ($end -le 0) { continue }
        $line = $raw.Substring(0, $end)
        if ($line[0] -eq '#') { continue }
        $negated = $false
        if ($line[0] -eq '!') {
            $negated = $true
            $line = $line.Substring(1)
            if (-not $line) { continue }
        }
        $dirOnly = $false
        if ($line.EndsWith('/')) {
            $bs = 0; $k = $line.Length - 2
            while ($k -ge 0 -and $line[$k] -eq '\') { $bs++; $k-- }
            if (($bs % 2) -eq 0) {
                $dirOnly = $true
                $line = $line.TrimEnd('/')
                if (-not $line) { continue }
            }
        }
        $anchored = $line.Contains('/')
        if ($anchored -and $line[0] -eq '/') {
            $line = $line.Substring(1)
            if (-not $line) { continue }
        }
        try {
            $body = ConvertTo-IgnoreRegexBody $line
            $null = [regex]::new("^$body$", 'CultureInvariant')
            $parsed.Add([pscustomobject]@{
                BaseRel  = $BaseRel
                Negated  = $negated
                DirOnly  = $dirOnly
                Anchored = $anchored
                Body     = $body
            })
        } catch {
            # Skip unparseable ignore lines rather than aborting the walk.
        }
    }
    # Coalesce consecutive matching-kind rules into one compiled alternation for walk speed.
    $i = 0
    while ($i -lt $parsed.Count) {
        $first = $parsed[$i]
        $bodies = [Collections.Generic.List[string]]::new()
        $bodies.Add($first.Body)
        $j = $i + 1
        while ($j -lt $parsed.Count) {
            $next = $parsed[$j]
            if ($next.Negated -eq $first.Negated -and $next.DirOnly -eq $first.DirOnly -and $next.Anchored -eq $first.Anchored -and $next.BaseRel -eq $first.BaseRel) {
                $bodies.Add($next.Body)
                $j++
            } else {
                break
            }
        }
        $pattern = if ($bodies.Count -eq 1) { "^$($bodies[0])$" } else { '^(?:' + ($bodies -join '|') + ')$' }
        $Target.Add([pscustomobject]@{
            BaseRel  = $first.BaseRel
            Negated  = $first.Negated
            DirOnly  = $first.DirOnly
            Anchored = $first.Anchored
            Rx       = [regex]::new($pattern, 'CultureInvariant, Compiled')
        })
        $i = $j
    }
}

# rg applies the workspace ignore rules; a machine without it reads .git/info/exclude and per-directory
# .gitignore / .ignore / .rgignore files in the same order and case sensitivity, skipping vanished dirs.
function Get-FallbackWorkspaceFiles([string]$RepoRoot) {
    $found = [Collections.Generic.List[string]]::new()
    $rootRules = [Collections.Generic.List[object]]::new()
    Add-IgnoreRulesFromFile $rootRules (Join-Path $RepoRoot '.git\info\exclude') ''

    $stack = [Collections.Generic.Stack[object]]::new()
    $stack.Push([pscustomobject]@{ Full = $RepoRoot; Rel = ''; Rules = $rootRules })

    while ($stack.Count) {
        $frame = $stack.Pop()
        $dir = $frame.Full
        $dirRel = $frame.Rel
        $rules = $frame.Rules
        $cloned = $false
        foreach ($igName in '.gitignore', '.ignore', '.rgignore') {
            $igPath = Join-Path $dir $igName
            if (Test-FileDoPath -Path $igPath -PathType Leaf) {
                if (-not $cloned) {
                    $rules = [Collections.Generic.List[object]]::new($frame.Rules)
                    $cloned = $true
                }
                Add-IgnoreRulesFromFile $rules $igPath $dirRel
            }
        }
        $ruleArr = $rules.ToArray()
        try {
            # Native directory walk: rg-absent fallback requires per-folder .gitignore/.rgignore evaluation and reparse-point skip.
            $di = [IO.DirectoryInfo]::new($dir)
            foreach ($entry in $di.EnumerateFileSystemInfos()) {
                $name = $entry.Name
                $attrs = $entry.Attributes
                $isDir = ($attrs -band [IO.FileAttributes]::Directory) -ne 0
                if ($isDir -and $name -eq '.git') { continue }
                $entryRel = if ($dirRel) { "$dirRel/$name" } else { $name }
                $ignored = $false
                foreach ($rule in $ruleArr) {
                    if ($rule.DirOnly -and -not $isDir) { continue }
                    $target = if (-not $rule.Anchored) {
                        $name
                    } elseif ($rule.BaseRel) {
                        $entryRel.Substring($rule.BaseRel.Length + 1)
                    } else {
                        $entryRel
                    }
                    if ($rule.Rx.IsMatch($target)) {
                        $ignored = -not $rule.Negated
                    }
                }
                if ($ignored) { continue }
                if ($isDir) {
                    if (($attrs -band [IO.FileAttributes]::ReparsePoint) -ne 0) { continue }
                    $stack.Push([pscustomobject]@{ Full = $entry.FullName; Rel = $entryRel; Rules = $rules })
                } else {
                    $found.Add($entryRel)
                }
            }
        } catch [IO.DirectoryNotFoundException], [IO.FileNotFoundException] {
            if ($dir -eq $RepoRoot) { throw }
            continue
        }
    }
    return $found.ToArray()
}

function Get-InspectableFiles {
    if (Get-Command rg -ErrorAction SilentlyContinue) { return @(Get-WorkspaceFiles $Root) }
    return @(Get-FallbackWorkspaceFiles $Root)
}
$candidates = if ($Path.Count) {
    # pwsh -File hands a comma list over as one string: split it here.
    $rels = @($Path -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ } | ForEach-Object { ($_.Replace('\', '/') -replace '^\./', '').TrimStart('/') })
    if ($rels.Count -gt 0) {
        $check = (Test-FileDoPaths -Path @($rels | ForEach-Object { Join-Path $Root $_ })).paths
        for ($i = 0; $i -lt $rels.Count; $i++) { if ($check[$i].exists -and $check[$i].kind -eq 'file') { $rels[$i] } }
    }
} else { Get-InspectableFiles }
$files = @($candidates | Where-Object {
        $_ -notmatch $skip -and ([IO.Path]::GetExtension($_).ToLowerInvariant() -in $textExt)
    })
if ($files.Count -eq 0) { Exit-Verdict 'Test-ProductNaming' 2 'no files to inspect' }

$forbidden = @(
    # Reject is the case-insensitive literal core of the pattern, a substring of every line the pattern
    # can match. The alternation of all Reject literals (built below) is the quick-reject scan: a line
    # that contains none of them cannot match any form, so it never reaches the exact regexes. Keep
    # Reject and the pattern in step when a form is added - a form without Reject fails the gate.
    @{ Name = 'FastMediaSorter LITE'; Rx = [regex]::new('FastMediaSorter LITE', 'IgnoreCase'); Reject = 'lite' },
    @{ Name = 'Fast Media Sorter LITE/Lite'; Rx = [regex]::new('Fast Media Sorter Lite', 'IgnoreCase'); Reject = 'fast media sorter' },
    @{ Name = 'previous full name'; Rx = [regex]::new('Fast Media Sorter for Windows'); Reject = 'fast media sorter' },
    @{ Name = 'bare LITE/Lite word'; Rx = [regex]::new('\bLITE\b|\bLite\b'); Reject = 'lite' },
    # Owner rule, specification 133 section 4: the exchange server is never named by its last two words
    # alone, which reads as Microsoft's product. Only a sentence that genuinely means Microsoft's product
    # may carry it, through an allow-list record that says so.
    @{ Name = 'bare Exchange Server (not preceded by Media)'; Rx = [regex]::new('(?<!Media )Exchange Server'); Reject = 'exchange server' },
    # Specification 206 section 3, the exchange and live-broadcast vocabulary (PRODUCT_NAMING section 6).
    # The forms below are the mechanically separable ones; the contextual rule (never "broadcast" for a
    # live one without "live") is held per surface by the ticket's own parity tests. The sanctioned role
    # description "Fast Media Sorter exchange relay server" (PRODUCT_NAMING section 1) carries its
    # allowance in the lookbehind, and the vocabulary section that quotes the forbidden forms to define
    # them is allow-listed.
    @{ Name = 'relay server (not preceded by exchange)'; Rx = [regex]::new('(?<!exchange )relay servers?\b', 'IgnoreCase'); Reject = 'relay server' },
    @{ Name = 'FMS server'; Rx = [regex]::new('\bFMS servers?\b', 'IgnoreCase'); Reject = 'fms server' },
    @{ Name = 'the cloud (not the cloud clipboard)'; Rx = [regex]::new('\bthe cloud\b(?!\s+clipboard)', 'IgnoreCase'); Reject = 'the cloud' },
    @{ Name = 'cloud account'; Rx = [regex]::new('\bcloud accounts?\b', 'IgnoreCase'); Reject = 'cloud account' },
    @{ Name = 'login to Fast Media Sorter'; Rx = [regex]::new('log ?in to Fast Media Sorter', 'IgnoreCase'); Reject = 'fast media sorter' },
    @{ Name = 'upload my folders'; Rx = [regex]::new('upload my folders'); Reject = 'upload my folders' },
    @{ Name = 'transmission'; Rx = [regex]::new('\btransmissions?\b', 'IgnoreCase'); Reject = 'transmission' },
    @{ Name = 'start/stop broadcast (not a live one)'; Rx = [regex]::new('(?<!live )(start|stop) broadcast(s|ing)?\b', 'IgnoreCase'); Reject = 'broadcast' }
)
# FMSWIN-0497: one compiled case-insensitive scan per line instead of thirteen exact scans. A line
# matching none of the literals below is rejected outright (measured 172 us per line before, 8 us after).
$reject = [regex]::new((@($forbidden | ForEach-Object { [regex]::Escape($_.Reject) } | Select-Object -Unique) -join '|'), 'IgnoreCase, CultureInvariant, Compiled')
foreach ($form in $forbidden) {
    if (-not $form.Reject) { Problem "forbidden form '$($form.Name)' carries no Reject literal - the quick-reject scan cannot cover it" }
}

$hits = 0; $allowedHits = 0
$visibleVocabulary = @((Read-FileDoText -Path (Join-Path $PSScriptRoot 'product-vocabulary.json') -MaxBytes '8MB') | ConvertFrom-Json)
# Outer-batch reads in groups of 1000 files to bound peak UTF-16 string memory on large trees.
for ($batchStart = 0; $batchStart -lt $files.Count; $batchStart += 1000) {
    $batchEnd = [Math]::Min($files.Count - 1, $batchStart + 999)
    $batchFiles = $files[$batchStart..$batchEnd]
    $batchFulls = @($batchFiles | ForEach-Object { [IO.Path]::GetFullPath((Join-Path $Root $_)) })
    $fileTexts = Read-FileDoTexts -Path $batchFulls -Encoding 'utf-8' -MaxBytes '16MB' -AllowMissing
    foreach ($f in $batchFiles) {
        $full = [IO.Path]::GetFullPath((Join-Path $Root $f))
        # A file another session deleted between the walk and this read is skipped, not fatal (FMSWIN-0497).
        if (-not $fileTexts.ContainsKey($full)) { continue }
        $rawText = $fileTexts[$full]
        if ($rawText.Length -eq 0) { continue }
        $lines = $rawText -split "`r`n|`n|`r"
        if ($lines.Length -gt 0 -and $lines[$lines.Length - 1].Length -eq 0 -and ($rawText[$rawText.Length - 1] -eq "`n" -or $rawText[$rawText.Length - 1] -eq "`r")) {
            [Array]::Resize([ref]$lines, $lines.Length - 1)
        }
    # Per-file facts, decided once: whether the file is a viewer source, whether its path alone makes it
    # customer-visible, whether it sits in the localization folder (FMSWIN-0497: these were recomputed
    # for every line). Specification 233: vocabulary rules judge authored customer copy and VB literals,
    # never identifiers, wire enums, comments, logs or internal engineering documents.
    $isVb = $f -match '^src/.*\.vb$'
    $locPath = $isVb -and $f -match '/Localization/'
    $visibleByPath = $f -match '^(README[^/]*\.md|scripts/site-copy\.json|publishing/store/|publishing/winget/|docs/guides/STORE_PUBLISHING\.md)' -or $f -match '\.html?$'
    for ($i = 0; $i -lt $lines.Length; $i++) {
        $text = $lines[$i]
        if ($text.Length -lt 4) { continue }
        if ($isVb) {
            if ((($text -match 'Localization\.T[FC]?\(|\.Text\s*=') -or $locPath) -and ($text -notmatch "^\s*'")) {
                $candidate = ([regex]::Matches($text, '"(?:[^"\r\n]|"")*"') | ForEach-Object { $_.Value }) -join ' '
                foreach ($rule in $visibleVocabulary) {
                    if ($candidate -match $rule.pattern) {
                        Problem ("forbidden visible '{0}': {1}:{2}" -f $rule.name, $f, ($i + 1))
                    }
                }
            }
        } elseif ($visibleByPath) {
            foreach ($rule in $visibleVocabulary) {
                if ($text -match $rule.pattern) {
                    Problem ("forbidden visible '{0}': {1}:{2}" -f $rule.name, $f, ($i + 1))
                }
            }
        }
        if (-not $reject.IsMatch($text)) { continue }
        foreach ($form in $forbidden) {
            if (-not $form.Rx.IsMatch($text)) { continue }
            $hits++
            $covering = $null
            foreach ($a in $allow) {
                if ($f -like $a.Path -and $a.Rx.IsMatch($text)) { $covering = $a; break }
            }
            if ($covering) {
                $covering.Hits++; $allowedHits++
                if ($ShowAllowed) { Write-Host ("  allowed  {0}:{1} [{2}] {3}" -f $f, ($i + 1), $form.Name, $covering.Reason) -ForegroundColor DarkGray }
            } else {
                $shown = $text.Trim(); if ($shown.Length -gt 140) { $shown = $shown.Substring(0, 140) + '..' }
                Problem ("forbidden '{0}': {1}:{2}: {3}" -f $form.Name, $f, ($i + 1), $shown)
            }
            break   # one report per line, whichever form matched first
        }
    }
    }
}
foreach ($a in $allow) {
    if ($Path.Count) { break }
    if ($a.Hits -eq 0) { Problem "allow-list line $($a.Line) covers nothing (path '$($a.Path)'): remove it, a stale allowance hides the next regression" }
}

# --- required forms -------------------------------------------------------------------------------
$required = @(
    @{ Path = 'src/ProductNames.vb';                         Text = 'Full As String = "Fast Media Sorter & Sharing for Windows"' },
    @{ Path = 'src/ProductNames.vb';                         Text = 'Compact As String = "Fast Media Sorter & Sharing"' },
    @{ Path = 'src/ProductNames.vb';                         Text = 'ExchangeServer As String = "Media Exchange Server"' },
    @{ Path = 'docs/guides/PRODUCT_NAMING.md';               Text = '`Media Exchange Server`' },
    @{ Path = 'docs/guides/PRODUCT_NAMING.md';               Text = 'FastMediaSorterExchangeServer' },
    @{ Path = 'src/Main_Form.Designer.vb';                   Text = '"Fast Media Sorter by SZA"' },
    @{ Path = 'src/My Project/AssemblyInfo.vb';              Text = 'AssemblyTitle("Fast Media Sorter & Sharing for Windows")' },
    @{ Path = 'src/My Project/AssemblyInfo.vb';              Text = 'AssemblyProduct("Fast Media Sorter & Sharing for Windows")' },
    @{ Path = 'src/Modern/FastMediaSorter.Modern.vbproj';    Text = '<Product>Fast Media Sorter &amp; Sharing for Windows</Product>' },
    @{ Path = 'src/Modern/FastMediaSorter.Modern.vbproj';    Text = '<AssemblyTitle>Fast Media Sorter &amp; Sharing for Windows</AssemblyTitle>' },
    @{ Path = 'publishing/installer/FastMediaSorter.iss';    Rx = '#define\s+AppName\s+"Fast Media Sorter &{1,2} Sharing for Windows"' },
    @{ Path = 'publishing/msix/AppxManifest.xml';            Text = '<DisplayName>FastMediaSorter LITE</DisplayName>' },
    @{ Path = 'publishing/msix/AppxManifest.xml';            Rx = '(?s)VisualElements[^>]*DisplayName="FastMediaSorter LITE"' },
    @{ Path = 'publishing/store/listingData.csv';            Rx = '(?m)^Title,\d+,Text,,FastMediaSorter LITE,' },
    @{ Path = 'docs/guides/PRODUCT_NAMING.md';              Text = 'Fast Media Sorter & Sharing for Windows' },
    # The vocabulary section of 206 section 3 must stay: the table is the one place the exchange and
    # live-broadcast words are defined, and the gate's own forbidden forms cite it.
    @{ Path = 'docs/guides/PRODUCT_NAMING.md';              Text = '## 6. The exchange and live-broadcast vocabulary' },
    @{ Path = 'docs/guides/PRODUCT_NAMING.md';              Text = '**Live broadcast**' },
    @{ Path = 'docs/guides/PRODUCT_NAMING.md';              Text = '**Exchange account**' },
    @{ Path = 'docs/guides/PRODUCT_NAMING.md';              Text = '**Connection string**' }
)
$reqUniquePaths = @($required | ForEach-Object { [IO.Path]::GetFullPath((Join-Path $Root $_.Path)) } | Sort-Object -Unique)
$reqExists = [Collections.Generic.Dictionary[string, bool]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($row in (Test-FileDoPaths -Path $reqUniquePaths).paths) {
    $reqExists[[IO.Path]::GetFullPath($row.path)] = ($row.exists -and $row.kind -eq 'file')
}
$reqExistingPaths = @($reqUniquePaths | Where-Object { $reqExists[$_] })
$reqContent = if ($reqExistingPaths.Count -gt 0) {
    Read-FileDoTexts -Path $reqExistingPaths -Encoding 'utf-8' -MaxBytes '16MB' -AllowMissing
} else {
    [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::OrdinalIgnoreCase)
}
foreach ($req in $required) {
    $p = [IO.Path]::GetFullPath((Join-Path $Root $req.Path))
    if (-not $reqExists[$p] -or -not $reqContent.ContainsKey($p)) { Problem "required file missing: $($req.Path)"; continue }
    $content = $reqContent[$p]
    $ok = if ($req.Rx) { [regex]::IsMatch($content, $req.Rx) } else { $content.Contains($req.Text) }
    if (-not $ok) {
        $want = if ($req.Rx) { $req.Rx } else { $req.Text }
        Problem "required form missing in $($req.Path): $want"
    }
}

# --- verdict --------------------------------------------------------------------------------------
if ($problems.Count -gt 0) {
    $shownCount = [Math]::Min($Limit, $problems.Count)
    $problems | Select-Object -First $shownCount | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
    if ($problems.Count -gt $shownCount) { Write-Host "  .. and $($problems.Count - $shownCount) more" -ForegroundColor Red }
    Exit-Verdict 'Test-ProductNaming' 1 "$($problems.Count) problem(s); $hits forbidden-form line(s), $allowedHits allowed"
}
Exit-Verdict 'Test-ProductNaming' 0 "$($files.Count) files, $allowedHits allowed survivors on $($allow.Count) records, $($required.Count) required forms present"
