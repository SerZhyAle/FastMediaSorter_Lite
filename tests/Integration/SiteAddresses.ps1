<#
.SYNOPSIS
    Fixture self-test of scripts/Test-SiteAddresses.ps1 (ticket 150): the gate passes a clean tiny tree
    and fails, for the right reason, each way an address can go wrong.

.DESCRIPTION
    Builds a throw-away site under %TEMP% (a landing and a trust page in English and Russian, the
    privacy page, a sitemap, a README as the one holder), runs the gate against it with -Root and
    expects an exit code and a message per case. Nothing in the repository is read or written.
    About 10 child processes; run it after a change to the gate, not at every closure.

    Ends in the shared one-line verdict (CHECK-VERDICT).
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $RepoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $RepoRoot 'scripts\lib\FileDoCli.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'SiteAddresses' 2 'the self-test could not run' }
Write-Subject 'SiteAddresses' 'scripts/Test-SiteAddresses.ps1 against a throw-away tree and thirteen broken variants of it'

$Gate = Join-Path $RepoRoot 'scripts\Test-SiteAddresses.ps1'
$selfRes = if (Test-FileDoCliOption -Name 'query processes' -Option '--pid') { Invoke-FileDoJson -Operation 'query processes' -Arguments @('query', 'processes', '--pid', [string]$PID) -AllowExitCodes @(0) } else { $null }
$pwsh = if ($selfRes -and $selfRes.Ok -and $selfRes.Json.data -and $selfRes.Json.data.PSObject.Properties['processes'] -and @($selfRes.Json.data.processes).Count -gt 0 -and @($selfRes.Json.data.processes)[0].path) { [string](@($selfRes.Json.data.processes)[0].path) } else { (Get-Process -Id $PID).Path }
$B = 'https://serzhyale.github.io/FastMediaSorter_Lite/'
$work = Join-Path ([IO.Path]::GetTempPath()) ("fms-site-addresses-" + [guid]::NewGuid().ToString('N'))

function Write-Text([string]$rel, [string]$text) {
    $p = Join-Path $work $rel
    [void](Write-FileDoText -Path $p -Text $text -Replace)
}

function New-Fixture {
    if (Test-FileDoPath -Path $work) { Remove-FileDoItem -Path $work -Permanent }
    Write-Text 'site/index.html' '<html><body><section id="get"></section></body></html>'
    Write-Text 'site/trust.html' '<html></html>'
    Write-Text 'docs/privacy.html' '<html></html>'
    Write-Text 'site/lang/ru/index.html' '<html></html>'
    Write-Text 'site/lang/ru/trust.html' '<html></html>'
    Write-Text 'scripts/site-copy.json' '{"_comment":"x","en":{},"ru":{}}'
    Write-Text 'site/sitemap.xml' ('<?xml version="1.0"?><urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">' +
        "<url><loc>$B</loc></url><url><loc>${B}trust.html</loc></url><url><loc>${B}lang/ru/</loc></url><url><loc>${B}lang/ru/trust.html</loc></url></urlset>")
    Write-Text 'README.md' ("See $B and [trust]($($B)trust.html)." + "`n")
    Write-List @(
        '{"group":"landing","locale":"lang/<code>/index.html","sitemap":true}',
        '{"group":"trust","locale":"lang/<code>/trust.html","sitemap":true}',
        '{"group":"privacy","locale":null,"sitemap":false}',
        ('{"address":"' + $B + '","holder":"README.md","kind":"landing"}'),
        ('{"address":"' + $B + 'trust.html","holder":"README.md","kind":"trust"}'),
        ('{"address":"' + $B + 'docs/privacy.html","holder":"Partner Center","kind":"privacy","carried":"external"}'),
        ('{"released":"' + $B + '","with":"v26.7.11.1610","anchors":{"get":"v26.7.11.1610"}}'),
        ('{"released":"' + $B + 'trust.html","with":"v26.10.25.1830"}'))
}
function Write-List([string[]]$lines) { Write-Text 'scripts/site-addresses.jsonl' (($lines -join "`n") + "`n") }
function Get-ListLines { @(Read-FileDoLines -Path (Join-Path $work 'scripts/site-addresses.jsonl') -MaxBytes '8MB') }

$failures = [Collections.Generic.List[string]]::new()
function Expect([string]$name, [int]$code, [string]$message) {
    $out = @(& $pwsh -NoProfile -File $Gate -Root $work 2>&1 | ForEach-Object { "$_" })
    $got = $LASTEXITCODE
    $text = $out -join "`n"
    $ok = ($got -eq $code) -and (-not $message -or $text.Contains($message))
    if ($ok) { Write-Host "  ok    $name" -ForegroundColor Green }
    else { Write-Host "  WRONG $name (wanted exit $code '$message', got exit $got)" -ForegroundColor Red; $text -split "`n" | ForEach-Object { Write-Host "        $_" }; $failures.Add($name) }
}

try {
    New-Fixture;  Expect 'a clean tree passes' 0 'PASS'

    New-Fixture;  Write-List ((Get-ListLines) + ('{"address":"' + $B + 'missing.html","holder":"README.md","kind":"landing"}'))
    [void](Add-FileDoText -Path (Join-Path $work 'README.md') -Text "${B}missing.html`n")
    Expect 'an address that points at no page fails' 1 'points at no page'

    New-Fixture;  Write-List ((Get-ListLines) + ('{"address":"' + $B + '#nowhere","holder":"README.md","kind":"landing"}'))
    [void](Add-FileDoText -Path (Join-Path $work 'README.md') -Text "${B}#nowhere`n")
    Expect 'an anchor the page lacks fails' 1 'anchor the page does not have'

    New-Fixture;  Write-List ((Get-ListLines) + '{"address":"https://example.org/x.html","holder":"README.md","kind":"landing"}')
    Expect 'an address off the site fails' 1 'is not on the site'

    New-Fixture;  Write-Text 'README.md' "nothing here`n"
    Expect 'a holder that lost its address fails' 1 'does not carry'

    New-Fixture;  [void](Add-FileDoText -Path (Join-Path $work 'README.md') -Text "and ${B}docs/privacy.html too`n")
    Expect 'an address held but not listed fails' 1 'does not list for it'

    New-Fixture;  Remove-FileDoItem -Path (Join-Path $work 'site/lang/ru/trust.html') -Permanent
    Expect 'a missing locale sibling fails' 1 'the ru sibling has no page'

    New-Fixture;  $sm = Join-Path $work 'site/sitemap.xml'; [void](Write-FileDoText -Path $sm -Text ((Read-FileDoText -Path $sm -MaxBytes '8MB').Replace("<url><loc>${B}trust.html</loc></url>", '')) -Replace)
    Expect 'a page the sitemap does not list fails' 1 'sitemap.xml does not list it'

    New-Fixture;  Remove-FileDoItem -Path (Join-Path $work 'scripts/site-addresses.jsonl') -Permanent
    Expect 'a missing list is could-not-verify, not a pass' 2 'COULD NOT VERIFY'

    # section 8 D: what a release carried stays
    New-Fixture;  Write-Text 'site/index.html' '<html><body><section id="top"></section></body></html>'
    Expect 'a released anchor that was renamed fails' 1 'lost the anchor #get'

    New-Fixture
    Write-List ((Get-ListLines | Where-Object { $_ -notmatch '"holder":"Partner Center"' }) + ('{"released":"' + $B + 'docs/privacy.html","with":"v26.7.11.1610"}'))
    Remove-FileDoItem -Path (Join-Path $work 'docs/privacy.html') -Permanent
    Expect 'a released page that was removed fails' 1 'no longer answers with a page'

    New-Fixture;  Write-List ((Get-ListLines | Where-Object { $_ -notmatch '"released":"[^"]*","with":"v26.10' }) + ('{"released":"' + $B + 'trust.html","with":"v26.10"}'))
    Expect 'a release that is not a tag fails' 1 'is not a release tag'

    New-Fixture;  Write-List ((Get-ListLines | Where-Object { $_ -notmatch '"anchors"' }) + ('{"released":"' + $B + '","with":"v26.8.8.2305","anchors":{"get":"v26.7.11.1610"}}'))
    Expect 'an anchor dated before its page fails' 1 'is dated before its page'

    New-Fixture;  Write-List ((Get-ListLines) + ('{"released":"' + $B + 'trust.html","with":"v26.10.25.1830"}'))
    Expect 'a page recorded twice fails' 1 'is recorded twice'
} finally {
    if (Test-FileDoPath -Path $work) { Remove-FileDoItem -Path $work -Permanent }
}

if ($failures.Count) { Exit-Verdict 'SiteAddresses' 1 ("$($failures.Count) case(s) wrong: " + ($failures -join '; ')) }
Exit-Verdict 'SiteAddresses' 0 'the gate passes a clean tree and fails the thirteen broken ones, each for its own reason'
