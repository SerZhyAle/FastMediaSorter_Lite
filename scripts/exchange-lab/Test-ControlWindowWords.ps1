<#
.SYNOPSIS
    Says whether the External control window speaks with the same words in every program of the exchange lab
    (REMOTE-CONTROL case W4, FMSWIN-0777).

.DESCRIPTION
    Reads the fixed words of REMOTE-CONTROL `WINDOW.md` section 6 from the contract catalog (English, Russian,
    Ukrainian) and looks each one up in the string tables the programs declare in programs.json. A program owes
    the words of its roles only (programs.json, "window": target, controller, drive, storageProducer): a controller that is no
    target owes no word of T1 to T5, and a program without the Google Drive carrier owes no word of it. The captions
    of the standardized commands and the names of their fields (0.20) are the controller's; they are printed with
    `do:` and `arg:` before the name, the outcome words with `out:`.

    Placeholders are compared by place, not by name ({deviceName}, {0}, %1$s and ${x} are the same), and the
    typographic apostrophe equals the plain one. Everything else is compared as written.

    It finds a word that is not in the program at all. It does not see the screen: that the word stands in the
    right place is decided by the live scenarios F7-13 and F7-14.

    -Program <id,..>   only these programs
    -Out <file>        the full result as JSON

.NOTES
    Files only, a few seconds. Exit codes (CHECK-VERDICT): 0 every owed word is there; 1 a word is missing or
    differs; 2 could not verify (no catalog, no repository, no words read). Last line:
    `Test-ControlWindowWords: <WORD> (..)`.
#>
[CmdletBinding()]
param(
    [string]$CatalogRoot = '',
    [string]$LabRoot = '',
    [string[]]$Program = @(),
    [string]$Out = ''
)

$ErrorActionPreference = 'Stop'
$watch = [Diagnostics.Stopwatch]::StartNew()
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $repoRoot 'scripts\lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\Lab.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'Test-ControlWindowWords' 2 'the check itself failed' }

$languages = @('en', 'ru', 'uk')

# Words a role owes. A key in none of the lists is owed by a target and by a controller alike.
$targetKeys = '^(switch|switch-note|state-.*|open-exchange|sign-in|t[1-5]|t[35]-.*|all-devices|new-devices|sum-.*|col-.*|mixed|row-basics|bulk-.*|undo|no-access|ask|ask-lock-screen(-note)?|always|always-.*|save-failed|asks-here|open-log|prompt-.*|allow|decline|power-.*|offered-.*)$'
$offeredKeys = '^offered-.*$'                                         # WINDOW.md 0.29/0.36 section 4b P10a: storage-producing targets only
$askTargetKeys = @('ask-lock-screen', 'ask-lock-screen-note', 't5-asks', 't5-asks-empty') # WINDOW.md 0.24 T1/T5: omitted by targets that do not implement device ask
$controllerKeys = '^(c[1-3]|c[13]-empty|c1-no-account(-channel|-surface)?|open-exchange-surface|connected-to|send|send-.*|waiting|waiting-gd|g-.*|more|not-allowed-there|do:.*|arg:.*|out:timeout)$'
$bothRolesKeys = '^view-'                                             # a program with one role has no views to switch
$driveKeys = @('state-no-channel', 'state-offline-channel', 't3-empty-channel', 'transport-via-gd', 'waiting-gd', 'transport-server', 'c1-no-account-channel')
$serverOnlyKeys = @('state-no-server', 'state-offline', 't3-empty', 'c1-no-account')  # the same lines of a program with no Drive carrier
$exchangeSurfaceKeys = @('c1-no-account-surface', 'open-exchange-surface') # WINDOW.md 0.33 C1: standalone non-Settings Exchange account surface
$settingsOnlyC1Keys = @('c1-no-account', 'open-exchange')             # excluded for non-target programs whose Exchange account is a standalone surface
$retiredKeys = @('allow-device', 'send-title')                        # kept in the contract for older builds
$watchLeavesOut = @('open-exchange', 'sign-in', 'open', 'col-command', 'col-none', 'col-ask', 'col-always', 'switch-note', 'g-terminal',
    'c1-no-account', 'c1-no-account-channel',
    'do:device notify', 'do:device ask', 'do:device ask-cancel', 'do:share add', 'do:schedule add', 'do:device exec',
    'arg:title', 'arg:text', 'arg:question', 'arg:options', 'arg:timeout-seconds', 'arg:folder', 'arg:for', 'arg:command')

function ConvertTo-Compared([string]$Text) {
    $t = [regex]::Replace($Text, '\$\{[^}]*\}|\{[^{}]*\}|%\d+\$[sd]|%[sd]', '{}')
    $t = $t.Replace([char]0x2019, [char]0x27).Replace([char]0x02BC, [char]0x27).Replace([char]0x00A0, [char]0x20)
    return ([regex]::Replace($t, '\s+', ' ')).Trim()
}

# --- the contract's words ---
$CatalogRoot = Resolve-LabCatalogRoot $CatalogRoot
if (-not $CatalogRoot) { Exit-Verdict 'Test-ControlWindowWords' 2 'no contract catalog: pass -CatalogRoot or set FMS_CONTRACTS_ROOT' }
$windowPath = Join-Path $CatalogRoot 'remote-control\WINDOW.md'
$words = [Collections.Generic.List[object]]::new()
$inWords = $false
$prefix = ''
$version = ''
foreach ($line in @(Read-FileDoLines -Path $windowPath -Encoding 'utf-8')) {
    if (-not $version -and $line -match '`REMOTE-CONTROL` (\d+\.\d+)') { $version = $Matches[1] }
    if ($line -match '^## ') { $inWords = $line -match '^## 6\.' }
    if ($line -match '^\| (Key|Verb|Field|Outcome) \|') { $prefix = @{ Key = ''; Verb = 'do:'; Field = 'arg:'; Outcome = 'out:' }[$Matches[1]] }
    if (-not $inWords -or $line -notmatch '^\| `([a-z0-9 -]+)`[^|]*\|') { continue }
    $key = $prefix + $Matches[1]
    $cells = @($line.Trim().Trim('|') -split '\|' | ForEach-Object { $_.Trim() })
    if ($cells.Count -lt 4) { continue }
    $n = $cells.Count
    # one command with several buttons has one caption per button ("Previous, Pause, Next, Stop")
    $parts = @($cells[($n - 3)..($n - 1)] | ForEach-Object { , @(if ($prefix -eq 'do:') { $_ -split ', ' } else { $_ }) })
    for ($i = 0; $i -lt $parts[0].Count; $i++) {
        $words.Add([pscustomobject]@{ Key = $key + $(if ($parts[0].Count -gt 1) { "/$($i + 1)" }); en = $parts[0][$i]; ru = $parts[1][$i]; uk = $parts[2][$i] })
    }
}
if ($words.Count -lt 50) { Exit-Verdict 'Test-ControlWindowWords' 2 "only $($words.Count) words read from WINDOW.md section 6: its table changed shape" }
Write-Subject 'Test-ControlWindowWords' "REMOTE-CONTROL WINDOW.md $version section 6 ($($words.Count) words) against the string tables on disk of each program's repository"

# --- the programs' words ---
$map = Get-LabNodeMap (Resolve-LabRoot $LabRoot)
$repos = @{ 'fms-lite' = $repoRoot }
if ($map -and $map.repos) { foreach ($p in $map.repos.PSObject.Properties) { if ($p.Value -notmatch '<') { $repos[$p.Name] = $p.Value } } }

function Get-ProgramStrings([string]$Repo, $Sources) {
    $set = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $files = 0
    foreach ($s in $Sources) {
        $glob = $s.glob -replace '\\', '/'
        $fixed = ($glob -split '[*?]')[0]
        $base = Join-Path $Repo ($fixed.Substring(0, $fixed.LastIndexOf('/')))
        if (-not (Test-FileDoPath -Path $base -PathType Container)) { continue }
        $rx = '^' + [regex]::Escape($glob).Replace('\*', '[^/]*').Replace('\?', '[^/]') + '$'
        foreach ($fi in @(Get-FileDoFiles -Path $base)) {
            $f = $fi.fullPath
            $rel = $f.Substring($Repo.Length).TrimStart('\', '/') -replace '\\', '/'
            if ($rel -notmatch $rx) { continue }
            if ($s.format -eq 'android-xml' -and $rel -notmatch '/values(-ru|-uk)?/[^/]+$') { continue }
            $raw = Read-FileDoText -Path $f -Encoding 'utf-8'
            $files++
            if ($s.format -in @('android-xml', 'xaml-strings')) {
                foreach ($m in [regex]::Matches($raw, '<(?:\w+:)?(string|item|String)\b[^>]*>(.*?)</(?:\w+:)?\1>', 'Singleline')) {
                    $t = [Net.WebUtility]::HtmlDecode(($m.Groups[2].Value -replace '<[^>]+>', '')) -replace "\\'", "'" -replace '\\"', '"' -replace '%%', '%'
                    [void]$set.Add((ConvertTo-Compared $t.Trim('"')))
                }
            } elseif ($rel -like '*.vb') {
                # a doubled quote is one quote; a literal split with & is one text
                $raw = [regex]::Replace($raw, '"\s*&\s*_?\s*"', '')
                foreach ($m in [regex]::Matches($raw, '"((?:[^"\r\n]|"")*)"')) { [void]$set.Add((ConvertTo-Compared $m.Groups[1].Value.Replace('""', '"'))) }
            } else {
                $raw = [regex]::Replace($raw, '"\s*\+\s*"|''\s*\+\s*''', '')
                foreach ($m in [regex]::Matches($raw, '"((?:[^"\\\r\n]|\\.)*)"|''((?:[^''\\\r\n]|\\.)*)''|`((?:[^`\\]|\\.)*)`')) {
                    $t = $m.Groups[1].Value + $m.Groups[2].Value + $m.Groups[3].Value
                    if ($t.Contains('\u')) { $t = [regex]::Replace($t, '\\u([0-9a-fA-F]{4})', { param($u) [string][char][Convert]::ToInt32($u.Groups[1].Value, 16) }) }
                    [void]$set.Add((ConvertTo-Compared ($t -replace '\\(["''`])', '$1')))
                }
            }
        }
    }
    return @{ Set = $set; Files = $files }
}

$Program = @($Program | ForEach-Object { $_ -split ',' } | Where-Object { $_ })   # -File hands a list over as one text
$programs = @((Read-LabJson (Join-Path $PSScriptRoot 'programs.json')).Data.programs | Where-Object { $_.window })
if ($Program.Count) { $programs = @($programs | Where-Object { $_.id -in $Program }) }
$result = [Collections.Generic.List[object]]::new()
$notRead = [Collections.Generic.List[string]]::new()
foreach ($p in $programs) {
    $repo = $repos[$p.project]
    if (-not $repo -or -not (Test-FileDoPath -Path $repo -PathType Container)) { $notRead.Add($p.id); continue }
    $strings = Get-ProgramStrings $repo @(@($p.strings) + @($p.window.strings) | Where-Object { $_ })
    if (-not $strings.Files) { $notRead.Add($p.id); continue }
    $implementsAskTarget = ($p.window.PSObject.Properties['deviceAsk'] -and [bool]$p.window.deviceAsk)
    if (-not $implementsAskTarget -and $p.window.target) {
        foreach ($aw in @($words | Where-Object { $_.Key -in $askTargetKeys })) {
            if (@($languages | Where-Object { $strings.Set.Contains((ConvertTo-Compared $aw.$_)) }).Count -gt 0) {
                $implementsAskTarget = $true
                break
            }
        }
    }
    $usesExchangeSurface = ($p.window.PSObject.Properties['exchangeSurface'] -and [bool]$p.window.exchangeSurface)
    $isStorageProducer = ($p.window.PSObject.Properties['storageProducer'] -and [bool]$p.window.storageProducer)
    $owed = @($words | Where-Object {
        $k = $_.Key
        if ($k -in $retiredKeys) { return $false }
        if ($k -in $askTargetKeys -and -not $implementsAskTarget) { return $false }
        if ($k -match $offeredKeys -and -not ($p.window.target -and $isStorageProducer)) { return $false }
        if ($k -in $driveKeys -and -not $p.window.drive) { return $false }
        if ($k -in $serverOnlyKeys -and $p.window.drive) { return $false }
        if ($k -in $exchangeSurfaceKeys -and -not $usesExchangeSurface) { return $false }
        if ($k -in $settingsOnlyC1Keys -and $usesExchangeSurface -and -not $p.window.target) { return $false }
        if ($p.platform -eq 'wear-os' -and $k -in $watchLeavesOut) { return $false }
        if ($k -match $bothRolesKeys -and -not ($p.window.target -and $p.window.controller)) { return $false }
        if ($k -match $targetKeys -and -not $p.window.target) { return $false }
        if ($k -match $controllerKeys -and -not $p.window.controller) { return $false }
        return $true
    })
    $absent = [Collections.Generic.List[string]]::new()
    $differs = [Collections.Generic.List[string]]::new()
    foreach ($w in $owed) {
        $miss = @($languages | Where-Object { -not $strings.Set.Contains((ConvertTo-Compared $w.$_)) })
        if ($miss.Count -eq $languages.Count) { $absent.Add($w.Key) }
        elseif ($miss.Count) { $differs.Add("$($w.Key) ($($miss -join ', '))") }
    }
    $result.Add([ordered]@{ program = $p.id; project = $p.project; owed = $owed.Count; same = $owed.Count - $absent.Count - $differs.Count; absent = @($absent); differs = @($differs) })
    Write-Host ("  {0,-24} {1,3} of {2,3} words the same" -f $p.id, ($owed.Count - $absent.Count - $differs.Count), $owed.Count)
    if ($absent.Count) { Write-Host "      not there:          $($absent -join ' ')" }
    if ($differs.Count) { Write-Host "      other text in:      $($differs -join '; ')" }
}
if ($notRead.Count) { Write-Host "  not read: $($notRead -join ', ') (no repository in the node map, or no string file)" }
if ($Out) { [void](Write-FileDoText -Path $Out -Text (([ordered]@{ contract = $version; generated = (Get-Date).ToString('s'); programs = $result; notRead = $notRead } | ConvertTo-Json -Depth 8) + "`n") -Replace -Encoding 'utf-8') }

$bad = @($result | Where-Object { $_.same -ne $_.owed }).Count
$detail = "WINDOW.md $version, $($result.Count) programs, $bad with other or missing words$(if ($notRead.Count) { ", $($notRead.Count) not read" }); $([int]$watch.Elapsed.TotalMilliseconds) ms"
if ($bad) { Exit-Verdict 'Test-ControlWindowWords' 1 $detail }
if ($notRead.Count -or -not $result.Count) { Exit-Verdict 'Test-ControlWindowWords' 2 $detail }
Exit-Verdict 'Test-ControlWindowWords' 0 $detail
