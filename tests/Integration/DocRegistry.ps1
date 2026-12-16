<#
.SYNOPSIS
    Exercise the documentation gate in an isolated miniature workspace.
#>
param()
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../scripts/lib/Verdict.ps1')
. (Join-Path $PSScriptRoot '../../scripts/lib/FileDoCli.ps1')
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('fms-doc-registry-' + [guid]::NewGuid().ToString('N'))
$gate = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../scripts/Test-DocRegistry.ps1'))
$failures = [Collections.Generic.List[string]]::new()
$checks = 0
Write-Subject 'DocRegistry' 'isolated registry, link, anchor, asset, style and source-fact fixtures'
try {
    New-Item -ItemType Directory -Path (Join-Path $fixture 'docs'), (Join-Path $fixture 'src/Modern') -Force | Out-Null
    function Put([string]$path, [string]$text) {
        $full = Join-Path $fixture $path
        [void][IO.Directory]::CreateDirectory((Split-Path $full -Parent))
        [IO.File]::WriteAllText($full, $text)
    }
    Put 'CLAUDE.md' 'The same five Designer pages become a layout of nine pages, plus four that exist only there.'
    Put 'src/Table_Form.Designer.vb' ((1..5 | ForEach-Object { "Me.Tab_Control.Controls.Add(Me.Tab_Page_$_)" }) -join "`n")
    Put 'src/Table_Form.ModernLayout.vb' ((1..4 | ForEach-Object { 'Tab_Control.TabPages.Add(page)' }) -join "`n")
    Put 'src/FastMediaSorter.vbproj' '<WarningsAsErrors>41999</WarningsAsErrors><WarningsAsErrors>41999</WarningsAsErrors>'
    Put 'src/Modern/FastMediaSorter.Modern.vbproj' '<WarningsAsErrors>41999</WarningsAsErrors>'
    Put 'asset.svg' '<svg/>'
    Put '.ignore' "PLAN/`nexcluded-asset.svg`n"
    Put 'docs/document-registry-policy.json' '{"extensions":[".md",".html"],"ignore":[{"prefix":"PLAN/","reason":"local queue"}],"localSpecificationLinks":"forbidden"}'
    $baseline = @'
# Sample `heading`
# Sample `heading`
[duplicate](#sample-heading-1)
[source](../src/Table_Form.Designer.vb#L5)
![asset](../asset.svg)
[reference][guide]
[guide]: ../CLAUDE.md
````
... smart “quotes” and a missing [link](missing.md)
````
Inline `...` is a literal.
'@
    Put 'docs/sample.md' $baseline
    $rows = foreach ($p in 'CLAUDE.md','docs/sample.md') { @{path=$p;topic='Fixture';area='engineering';triggers=@('Fixture changes');role='source'} | ConvertTo-Json -Compress }
    $registry = $rows -join "`n"
    Put 'dev/DOCUMENT_REGISTRY.jsonl' $registry
    function Assert-Gate([string]$name, [int]$expected, [string]$diagnostic = '') {
        $script:checks++
        $output = @(& pwsh -NoProfile -File $gate -Root $fixture 2>&1)
        $actual = $LASTEXITCODE
        if ($actual -ne $expected -or ($diagnostic -and ($output -join "`n") -notmatch [regex]::Escape($diagnostic))) {
            $failures.Add("${name}: expected $expected / '$diagnostic', got $actual; $($output -join ' ')")
        }
    }
    function Assert-Undeclared([string]$name, [int]$expected, [string[]]$paths) {
        $script:checks++
        $output = @(& pwsh -NoProfile -File $gate -Root $fixture 2>&1)
        $actual = $LASTEXITCODE
        $found = @($output | ForEach-Object { if ("$_" -match '^\s*- undeclared document: (.+)$') { $Matches[1] } } | Sort-Object)
        if ($actual -ne $expected -or (($found -join "`n") -cne ((@($paths | Sort-Object)) -join "`n"))) {
            $failures.Add("${name}: expected $expected / [$($paths -join '; ')], got $actual / [$($found -join '; ')]; $($output -join ' ')")
        }
    }
    Assert-Gate 'valid anchors, code exclusions and line bookmark' 0
    $cases = @(
        @('broken link','[bad](missing.md)','missing target'),
        @('broken anchor','[bad](#absent)','missing anchor'),
        @('local queue','[bad](../PLAN/058.md)','owner-local specification'),
        @('style','Prose ...','house style'),
        @('smart quotes','Prose “text”','house style'),
        @('dash','Prose — text','house style'),
        @('http','[bad](http://example.com)','unsafe'),
        @('remote image','![bad](https://example.com/pixel.png)','remote image'),
        @('missing asset','![bad](absent.png)','missing target'),
        @('undefined reference','[bad][absent]','undefined reference'),
        @('bad source line','[bad](../src/Table_Form.Designer.vb#L99)','invalid source line')
    )
    foreach ($case in $cases) { Put 'docs/sample.md' ($baseline + "`n" + $case[1]); Assert-Gate $case[0] 1 $case[2] }
    Put 'docs/sample.md' $baseline
    Put 'docs/new.md' '# Undeclared'
    Assert-Gate 'reverse coverage' 1 'undeclared document'
    Remove-FileDoItem -Path (Join-Path $fixture 'docs/new.md') -Permanent
    Put 'excluded-asset.svg' '<svg/>'
    Put 'docs/sample.md' ($baseline + "`n![new](../excluded-asset.svg)")
    Assert-Gate 'excluded asset' 1 'asset outside maintained inventory'
    Put 'docs/sample.md' $baseline
    $policyPath = Join-Path $PSScriptRoot '../../docs/document-registry-policy.json'
    $policy = Get-Content -LiteralPath $policyPath -Raw | ConvertFrom-Json -AsHashtable
    $excludedRoots = @('dev/', 'temp/scratch/', 'exchange-server/cmd/exchange-vectors/testdata/', 'tests/Companion.Tests/TestData/')
    $artifacts = @(
        'dev/contracts/README.md',
        'temp/scratch/FMSWIN-0389-stop-20261123-171841Z/CHANGELOG.md',
        'temp/scratch/FMSWIN-0389-stop-20261123-171841Z/docs/specifications/FMSWIN-0389_exchange-ticket-channel-server-and-receiver.md',
        'exchange-server/cmd/exchange-vectors/testdata/ticket-packet-v1/ticket-vector-s0045-a/text.md',
        'tests/Companion.Tests/TestData/ticket-packet-v1/ticket-vector-s0045-a/text.md'
    )
    $neighbours = @(
        'exchange-server/cmd/exchange-vectors/README.md', 'tests/Companion.Tests/README.md',
        'dev-notes.md', 'temp-notes.md', 'exchange-server/testdata/README.md',
        'tests/Lite.Tests/TestData/README.md', 'docs/guides/new.html'
    )
    foreach ($path in $artifacts) { Put $path '# Stand-in' }
    $kept = @($policy.ignore | Where-Object { $_.prefix -notin $excludedRoots })
    if (@($policy.ignore).Count - $kept.Count -ne $excludedRoots.Count) { throw 'policy does not contain exactly the four expected exclusion rows' }
    $policy.ignore = $kept
    Put 'docs/document-registry-policy.json' ($policy | ConvertTo-Json -Depth 8)
    Assert-Undeclared 'policy before exclusions' 1 $artifacts
    Copy-FileDoItem -Source $policyPath -Destination (Join-Path $fixture 'docs/document-registry-policy.json') -Replace -Permanent
    Assert-Undeclared 'policy after exclusions' 0 @()
    foreach ($path in $neighbours) { Put $path '# Undeclared' }
    Assert-Undeclared 'policy neighbouring documents' 1 $neighbours
    foreach ($path in $neighbours) { Remove-FileDoItem -Path (Join-Path $fixture $path) -Permanent }
    foreach ($path in $artifacts) { Remove-FileDoItem -Path (Join-Path $fixture $path) -Permanent }
    Put 'docs/document-registry-policy.json' '{"extensions":[".md",".html"],"ignore":[{"prefix":"PLAN/","reason":"local queue"}],"localSpecificationLinks":"forbidden"}'
    Put 'dev/DOCUMENT_REGISTRY.jsonl' ($registry + "`n" + $rows[0])
    Assert-Gate 'duplicate declaration' 1 'duplicate record'
    Put 'dev/DOCUMENT_REGISTRY.jsonl' ($registry.Replace('docs/sample.md','docs/absent.md'))
    Assert-Gate 'forward coverage' 1 'declared file missing'
    Put 'dev/DOCUMENT_REGISTRY.jsonl' $registry
    Put 'CLAUDE.md' 'The same five Designer pages become a layout of eight pages, plus three that exist only there.'
    Assert-Gate 'source facts' 1 'settings page counts drifted'
    Put 'src/Modern/FastMediaSorter.Modern.vbproj' '<WarningsAsErrors>42000</WarningsAsErrors>'
    Assert-Gate 'warning parity' 1 'WarningsAsErrors parity'
    Put 'dev/DOCUMENT_REGISTRY.jsonl' 'invalid json'
    Assert-Gate 'unreadable registry' 2
    Remove-FileDoItem -Path (Join-Path $fixture 'dev/DOCUMENT_REGISTRY.jsonl') -Permanent
    Assert-Gate 'missing registry' 2
} catch { Write-Host $_.Exception.Message; Exit-Verdict 'DocRegistry' 2 'fixture could not run' }
finally {
    $resolved = [IO.Path]::GetFullPath($fixture)
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
    if ($resolved.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -and (Split-Path $resolved -Leaf) -like 'fms-doc-registry-*') { Remove-FileDoItem -Path $resolved -Permanent -IgnoreErrors }
}
if ($failures.Count) { $failures | ForEach-Object { Write-Host "  - $_" }; Exit-Verdict 'DocRegistry' 1 "$($failures.Count) failed fixture(s)" }
Exit-Verdict 'DocRegistry' 0 "$checks behavior fixtures"
