# The product's own interface strings, read from the localization tables, for the checks that hold a page's
# quoted names against the program (SITE-REPRESENTATION rule 8, specification 157 T-2).
#
# The tables are Visual Basic source: Add("<ru key>", "<en>", "<uk>", ...) and AddC("<context>", "<ru key>", "<en>",
# "<uk>", ...). The Russian text is the key, so the three columns the site guides are written in are the first three
# string arguments (after the context for AddC). A string literal may be split by `&` and a line continuation; both
# are joined. Read as text - nothing is compiled or run.

if (-not ('FmsUiStringsHelper' -as [type])) {
    Add-Type -ReferencedAssemblies System.Collections, System.Net.Primitives, System.Text.RegularExpressions -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

public static class FmsUiStringsHelper
{
    private static readonly Regex TagRx = new Regex("<[^>]+>", RegexOptions.Compiled);
    private static readonly Regex WsRx = new Regex(@"[\s\u00A0]+", RegexOptions.Compiled);
    private static readonly char[] StripQuotes = new char[] { '\u00AB', '\u00BB', '\u201C', '\u201D', '\u2018', '\u2019', '"', '\'' };
    private static readonly char[] TrimEndChars = new char[] { '.', ':', ',' };

    public static string Normalize(string s)
    {
        if (string.IsNullOrEmpty(s)) return string.Empty;
        string x = WebUtility.HtmlDecode(s);
        x = TagRx.Replace(x, "");
        x = WsRx.Replace(x, " ");
        foreach (char q in StripQuotes)
        {
            if (x.IndexOf(q) >= 0) x = x.Replace(q.ToString(), "");
        }
        x = x.Trim().TrimEnd(TrimEndChars).Trim();
        return x.ToLowerInvariant();
    }

    public static void CollectFile(string path, HashSet<string> ruSet, HashSet<string> enSet, HashSet<string> ukSet)
    {
        string t = System.IO.File.ReadAllText(path, Encoding.UTF8);
        var strs = new List<string>(8);
        var sb = new StringBuilder();
        foreach (string call in new[] { "AddC(", "Add(" })
        {
            int skip = call.Length == 5 ? 1 : 0;
            int i = 0;
            while ((i = t.IndexOf(call, i, StringComparison.Ordinal)) >= 0)
            {
                if (i > 0 && (char.IsLetterOrDigit(t[i - 1]) || t[i - 1] == '_'))
                {
                    i += call.Length;
                    continue;
                }
                int k = i + call.Length;
                strs.Clear();
                sb.Clear();
                bool inStr = false;
                int depth = 1;
                while (k < t.Length)
                {
                    char ch = t[k];
                    if (inStr)
                    {
                        if (ch == '"')
                        {
                            if (k + 1 < t.Length && t[k + 1] == '"')
                            {
                                sb.Append('"');
                                k += 2;
                                continue;
                            }
                            inStr = false;
                            k++;
                            continue;
                        }
                        sb.Append(ch);
                        k++;
                        continue;
                    }
                    if (ch == '"') { inStr = true; k++; continue; }
                    if (ch == '\'')
                    {
                        int nl = t.IndexOf('\n', k);
                        k = nl < 0 ? t.Length : nl + 1;
                        continue;
                    }
                    if (ch == '(') depth++;
                    else if (ch == ')')
                    {
                        depth--;
                        if (depth == 0) { strs.Add(sb.ToString()); break; }
                    }
                    else if (ch == ',' && depth == 1)
                    {
                        strs.Add(sb.ToString());
                        sb.Clear();
                    }
                    k++;
                }
                if (strs.Count >= skip + 3)
                {
                    ruSet.Add(Normalize(strs[skip]));
                    enSet.Add(Normalize(strs[skip + 1]));
                    ukSet.Add(Normalize(strs[skip + 2]));
                }
                i = Math.Max(k, i + call.Length);
            }
        }
    }
}
'@
}

function Normalize-UiName([string]$s) {
    [FmsUiStringsHelper]::Normalize($s)
}

if (-not (Get-Command Get-FileDoFiles -ErrorAction SilentlyContinue) -or -not (Get-Command Test-FileDoPath -ErrorAction SilentlyContinue) -or -not (Get-Command Read-FileDoText -ErrorAction SilentlyContinue)) {
    $fileDoHelper = Join-Path $PSScriptRoot 'FileDoCli.ps1'
    if (Test-Path -LiteralPath $fileDoHelper -PathType Leaf) { . $fileDoHelper } # native: bootstrap guard before loading FileDoCli.ps1
}

# Returns @{ en = HashSet; ru = HashSet; uk = HashSet } of normalized product strings.
function Get-UiStrings([string]$Root) {
    $sets = @{ en = [System.Collections.Generic.HashSet[string]]::new(); ru = [System.Collections.Generic.HashSet[string]]::new(); uk = [System.Collections.Generic.HashSet[string]]::new() }
    $dirCandidates = @('src\Localization', 'src\FastMediaSorterCompanion\Localization') | ForEach-Object { Join-Path $Root $_ }
    $dirCheck = Test-FileDoPaths -Path $dirCandidates
    $dirs = @(for ($di = 0; $di -lt $dirCandidates.Count; $di++) {
        if ($dirCheck.paths[$di].exists -and $dirCheck.paths[$di].kind -eq 'folder') { $dirCandidates[$di] }
    })
    foreach ($d in @($dirs)) {
        foreach ($f in @(Get-FileDoFiles -Path $d -Name '*.vb' -Depth 1 -ExcludeHidden)) {
            [FmsUiStringsHelper]::CollectFile($f.fullPath, $sets.ru, $sets.en, $sets.uk)
        }
    }
    $sets
}

# The content of every <span data-l="en|ru|ua"> of a page, nesting respected: @( @('en', '<inner html>'), .. ).
function Get-LangSpans([string]$Html) {
    $res = [System.Collections.Generic.List[object]]::new()
    foreach ($m in [regex]::Matches($Html, '(?i)<span data-l="(en|ru|ua)">')) {
        $start = $m.Index + $m.Length; $depth = 1; $j = $start
        while ($depth -gt 0) {
            $o = $Html.IndexOf('<span', $j, [StringComparison]::OrdinalIgnoreCase)
            $c = $Html.IndexOf('</span>', $j, [StringComparison]::OrdinalIgnoreCase)
            if ($c -lt 0) { break }
            if ($o -ge 0 -and $o -lt $c) { $depth++; $j = $o + 5 }
            else {
                $depth--; $j = $c + 7
                if ($depth -eq 0) { $res.Add(@($(if ($m.Groups[1].Value -eq 'ua') { 'uk' } else { $m.Groups[1].Value }), $Html.Substring($start, $c - $start))) }
            }
        }
    }
    , $res
}

# Every bold name in a guide, per language, that is neither a product string of that language nor listed as exempt.
# A bold item may be a path ("Files / Basic settings" or "A -> B"): each part is held on its own. $Exempt is
# @{ any = @(..); en = @(..); ru = @(..); uk = @(..) } of normalized strings. Returns "page|lang|name" lines.
function Get-GuideUiMisses([string]$Root, [string[]]$Pages, $Sets, $Exempt) {
    $script:UiSeen = [System.Collections.Generic.HashSet[string]]::new()
    $seen = [System.Collections.Generic.HashSet[string]]::new()
    $out = [System.Collections.Generic.List[string]]::new()
    foreach ($p in $Pages) {
        $html = Read-FileDoText -Path (Join-Path $Root $p) -Encoding 'utf-8' -MaxBytes '8MB'
        foreach ($span in (Get-LangSpans $html)) {
            $lang = $span[0]
            foreach ($b in [regex]::Matches($span[1], '(?s)<b\b[^>]*>(.*?)</b>')) {
                $whole = Normalize-UiName $b.Groups[1].Value
                if (-not $whole) { continue }
                [void]$script:UiSeen.Add("$lang|$whole")
                $parts = if ($Sets[$lang].Contains($whole)) { @($whole) } else { @($whole) + @($whole -split ' / | -> |\u2192| - ' | ForEach-Object { $_.Trim().TrimEnd('.', ':').Trim() } | Where-Object { $_ }) }
                foreach ($part in $parts) { [void]$script:UiSeen.Add("$lang|$part") }
                $ok = $false
                if ($Sets[$lang].Contains($whole)) { $ok = $true }
                elseif ($Exempt.any -contains $whole -or $Exempt[$lang] -contains $whole) { $ok = $true }
                elseif ($parts.Count -gt 1) {
                    $ok = $true
                    foreach ($part in $parts[1..($parts.Count - 1)]) {
                        if (-not ($Sets[$lang].Contains($part) -or $Exempt.any -contains $part -or $Exempt[$lang] -contains $part)) { $ok = $false }
                    }
                }
                if (-not $ok) { $line = "$p|$lang|$whole"; if ($seen.Add($line)) { $out.Add($line) } }
            }
        }
    }
    , $out
}
