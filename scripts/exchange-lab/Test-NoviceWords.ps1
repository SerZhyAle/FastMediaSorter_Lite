<#
.SYNOPSIS
    Finds the words the novice does not know (lexicon\novice-words.json) in the programs of the exchange
    lab: statically in their string tables, or live in the text captured from a screen (FMSWIN-0724 D4).

.DESCRIPTION
    -SelfTest  the engine on built-in samples: a planted word in each script family is found, a plain
               sentence is clean. Under a second; run it after a change to the lexicon.
    -Static    reads the string sources each program declares in programs.json (formats vb-add13,
               android-xml, xaml-strings, literals) in the repositories named by -Repos "key=path;.." or
               by the "repos" of the local node map, and writes a census: per program, per term and
               language, the strings that carry the word, with examples. A census counts every string the
               program has; only a live scan of a scenario's own screens judges its happy path.
    -Live      reads captured screen text - an Android UI dump (uiautomator XML: text and content-desc),
               a JSON dump (every string value) or plain text - and lists every word found.

    Reports go to -Out (Markdown and JSON). They may quote product strings; they never quote owner data
    unless a live capture showed some, which is why -Live output stays in the local lab folder.

.NOTES
    Exit codes (CHECK-VERDICT): 0 nothing of the hard tier found (self-test: every sample behaved);
    1 a hard word found, or a sample misbehaved; 2 could not verify (no source, no repository, unreadable
    input). Last line: `Test-NoviceWords: <WORD> (..)`.
#>
[CmdletBinding(DefaultParameterSetName = 'self')]
param(
    [Parameter(ParameterSetName = 'self')][switch]$SelfTest,
    [Parameter(ParameterSetName = 'static', Mandatory)][switch]$Static,
    [Parameter(ParameterSetName = 'static')][string[]]$Programs = @(),
    [Parameter(ParameterSetName = 'static')][string]$Repos = '',
    [Parameter(ParameterSetName = 'live', Mandatory)][string[]]$Live,
    [Parameter(ParameterSetName = 'live')][string]$Language = '*',
    [string]$LabRoot = '',
    [string]$Out = '',
    [int]$Examples = 4
)

$ErrorActionPreference = 'Stop'
$watch = [Diagnostics.Stopwatch]::StartNew()
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $repoRoot 'scripts\lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\Lab.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'Test-NoviceWords' 2 'the check itself failed' }

$languages = Get-LabLanguages

# --- the lexicon, compiled ---
$lexicon = (Read-LabJson (Join-Path $PSScriptRoot 'lexicon\novice-words.json')).Data
# One alternation per term and language, compiled once: a string of language L is judged by L's own
# patterns and '*'; a string of unknown language ('*') by every pattern of the term.
$terms = foreach ($t in $lexicon.terms) {
    $opts = [Text.RegularExpressions.RegexOptions]::CultureInvariant -bor [Text.RegularExpressions.RegexOptions]::Compiled
    if (-not $t.caseSensitive) { $opts = $opts -bor [Text.RegularExpressions.RegexOptions]::IgnoreCase }
    $byLang = @{}
    foreach ($p in $t.patterns.PSObject.Properties) { $byLang[$p.Name] = @($p.Value) }
    $combined = @{}
    foreach ($lang in $languages) {
        $list = @(@($byLang[$lang]) + @($byLang['*']) | Where-Object { $_ })
        if ($list.Count) { $combined[$lang] = [regex]::new((($list | ForEach-Object { "(?:$_)" }) -join '|'), $opts) }
    }
    $all = @($byLang.Values | ForEach-Object { $_ } | Where-Object { $_ })
    $combined['*'] = [regex]::new((($all | ForEach-Object { "(?:$_)" }) -join '|'), $opts)
    [pscustomobject]@{ Id = $t.id; Tier = $t.tier; Combined = $combined }
}

# Allowed units: text the contract prescribes verbatim (lexicon allowedUnits). A unit is matched first,
# removed from the string and counted once per contract item; the words around it are still judged.
function ConvertTo-UnitRegex([string]$Text) {
    $tokens = @($Text.Trim() -split '\s+' | ForEach-Object { [regex]::Escape($_) -replace "'", "['\u2019]" })
    return ($tokens -join '\s+')
}
$unitOpts = [Text.RegularExpressions.RegexOptions]::CultureInvariant -bor [Text.RegularExpressions.RegexOptions]::IgnoreCase
$units = foreach ($u in @($lexicon.allowedUnits)) {
    if (-not $u) { continue }
    $byLang = @{}
    foreach ($p in @($u.patterns.PSObject.Properties | Where-Object { $_ })) { $byLang[$p.Name] = @($p.Value) }
    foreach ($p in @($u.texts.PSObject.Properties | Where-Object { $_ })) { $byLang[$p.Name] = @($byLang[$p.Name]) + @($p.Value | ForEach-Object { ConvertTo-UnitRegex $_ }) | Where-Object { $_ } }
    $combined = @{}
    foreach ($lang in $languages) {
        $list = @(@($byLang[$lang]) + @($byLang['*']) | Where-Object { $_ })
        if ($list.Count) { $combined[$lang] = [regex]::new((($list | ForEach-Object { "(?:$_)" }) -join '|'), $unitOpts) }
    }
    $all = @($byLang.Values | ForEach-Object { $_ } | Where-Object { $_ })
    $combined['*'] = [regex]::new((($all | ForEach-Object { "(?:$_)" }) -join '|'), $unitOpts)
    [pscustomobject]@{ Id = $u.id; Items = @($u.items); Combined = $combined }
}

function Find-AllowedUnits([string]$Text, [string]$Lang) {
    $key = if ($Lang -in $languages) { $Lang } else { '*' }
    $found = [Collections.Generic.List[object]]::new()
    foreach ($u in $units) {
        $rx = $u.Combined[$key]
        if (-not $rx) { continue }
        $n = $rx.Matches($Text).Count
        if ($n) { $Text = $rx.Replace($Text, ' '); $found.Add([pscustomobject]@{ Unit = $u.Id; Items = $u.Items; Count = $n }) }
    }
    return [pscustomobject]@{ Rest = $Text; Units = $found.ToArray() }
}

function Find-NoviceWords([string]$Text, [string]$Lang) {
    $key = if ($Lang -in $languages) { $Lang } else { '*' }
    foreach ($t in $terms) {
        $rx = $t.Combined[$key]
        if (-not $rx) { continue }
        $m = $rx.Match($Text)
        if ($m.Success) { [pscustomobject]@{ Term = $t.Id; Tier = $t.Tier; Match = $m.Value } }
    }
}

# --- extraction ---
# Line numbers through an index of line starts, built once per file (a count per match is quadratic).
function New-LineIndex([string]$Raw) {
    $starts = [Collections.Generic.List[int]]::new(); $starts.Add(0)
    $i = $Raw.IndexOf("`n")
    while ($i -ge 0) { $starts.Add($i + 1); $i = $Raw.IndexOf("`n", $i + 1) }
    return , $starts.ToArray()
}
function Get-LineAt([int[]]$Starts, [int]$Index) {
    $r = [Array]::BinarySearch($Starts, $Index)
    if ($r -ge 0) { return $r + 1 }
    return (-bnot $r)
}

function ConvertFrom-XmlText([string]$s) {
    $s = $s -replace '<!\[CDATA\[(.*?)\]\]>', '$1' -replace '<[^>]+>', ''
    $s = [Net.WebUtility]::HtmlDecode($s)
    return ($s -replace "\\'", "'" -replace '\\"', '"' -replace '\\n', ' ' -replace '\\t', ' ').Trim()
}

function Get-StringsFromFile([string]$Path, [string]$Format, [string]$Rel) {
    $raw = Read-FileDoText -Path $Path -Encoding 'utf-8'
    $lineIx = New-LineIndex $raw
    switch ($Format) {
        'vb-add13' {
            $lines = $raw -split "`n"
            $i = 0
            while ($i -lt $lines.Count) {
                if ($lines[$i] -notmatch '^\s*Add\(') { $i++; continue }
                # one Add(...) call may span several lines: scan to the closing paren, outside string literals
                $start = $i
                $lits = [Collections.Generic.List[string]]::new()
                $sb = $null
                $depth = 0
                $done = $false
                while ($i -lt $lines.Count -and -not $done) {
                    $ln = $lines[$i]
                    $c = 0
                    while ($c -lt $ln.Length) {
                        $ch = $ln[$c]
                        if ($null -ne $sb) {
                            if ($ch -eq '"') {
                                if ($c + 1 -lt $ln.Length -and $ln[$c + 1] -eq '"') { [void]$sb.Append('"'); $c += 2; continue }
                                $lits.Add($sb.ToString()); $sb = $null
                            } else { [void]$sb.Append($ch) }
                        }
                        elseif ($ch -eq '"') { $sb = [Text.StringBuilder]::new() }
                        elseif ($ch -eq "'") { break }
                        elseif ($ch -eq '(') { $depth++ }
                        elseif ($ch -eq ')') { $depth--; if ($depth -le 0) { $done = $true; break } }
                        $c++
                    }
                    $i++
                }
                for ($k = 0; $k -lt $lits.Count; $k++) {
                    $lang = if ($lits.Count -eq $languages.Count) { $languages[$k] } else { '*' }
                    [pscustomobject]@{ Lang = $lang; Text = $lits[$k]; Where = "${Rel}:$($start + 1)" }
                }
            }
        }
        'android-xml' {
            $folder = Split-Path (Split-Path $Path -Parent) -Leaf
            $lang = '*'
            if ($folder -match '^values-b\+([a-z]{2})') { $lang = $Matches[1] }
            elseif ($folder -match '^values-([a-z]{2})(-r[A-Z]{2})?$') { $lang = $Matches[1] }
            elseif ($folder -ne 'values') { return }
            foreach ($m in [regex]::Matches($raw, '<(string|item)\b[^>]*>(.*?)</\1>', 'Singleline')) {
                $text = ConvertFrom-XmlText $m.Groups[2].Value
                if ($text) { [pscustomobject]@{ Lang = $lang; Text = $text; Where = "${Rel}:$(Get-LineAt $lineIx $m.Index)" } }
            }
        }
        'xaml-strings' {
            $lang = '*'
            if ([IO.Path]::GetFileName($Path) -match '\.([a-z]{2})(-[A-Za-z]+)?\.xaml$') { $lang = $Matches[1] }
            foreach ($m in [regex]::Matches($raw, '<(?:\w+:)?String\b[^>]*>(.*?)</(?:\w+:)?String>', 'Singleline')) {
                $text = ConvertFrom-XmlText $m.Groups[1].Value
                if ($text) { [pscustomobject]@{ Lang = $lang; Text = $text; Where = "${Rel}:$(Get-LineAt $lineIx $m.Index)" } }
            }
        }
        'literals' {
            foreach ($m in [regex]::Matches($raw, '"((?:[^"\\\r\n]|\\.)*)"|''((?:[^''\\\r\n]|\\.)*)''|`((?:[^`\\]|\\.)*)`')) {
                $text = $m.Groups[1].Value + $m.Groups[2].Value + $m.Groups[3].Value
                # keys, paths and identifiers are not visible text
                if ($text -match '^[a-z0-9_]+([.\-/:][a-z0-9_]+)+$' -or $text -match '^[a-z]+([A-Z][a-z0-9]*)+$' -or $text -notmatch '\p{L}') { continue }
                [pscustomobject]@{ Lang = '*'; Text = ($text -replace '\\n', ' ' -replace '\\(.)', '$1'); Where = "${Rel}:$(Get-LineAt $lineIx $m.Index)" }
            }
        }
    }
}

function Write-Report([string]$Name, $Object, [string]$Markdown) {
    if (-not $Out) { return }
    New-FileDoDirectory -Path $Out | Out-Null
    [void](Write-FileDoText -Path (Join-Path $Out "$Name.json") -Text (($Object | ConvertTo-Json -Depth 12) + "`n") -Replace -Encoding 'utf-8')
    [void](Write-FileDoText -Path (Join-Path $Out "$Name.md") -Text $Markdown -Replace -Encoding 'utf-8')
    Write-Host "  report: $(Join-Path $Out "$Name.md")"
}

function Measure-Strings($Strings) {
    $seen = @{}
    $hits = [Collections.Generic.List[object]]::new()
    $unitCounts = [ordered]@{}
    $count = 0
    foreach ($s in $Strings) {
        $key = "$($s.Lang)|$($s.Text)"
        if ($seen.ContainsKey($key)) { continue }
        $seen[$key] = $true
        $count++
        $au = Find-AllowedUnits $s.Text $s.Lang
        foreach ($u in $au.Units) { foreach ($item in $u.Items) { $k = "DEVICE-EXCHANGE:$item"; $unitCounts[$k] = [int]$unitCounts[$k] + $u.Count } }
        foreach ($h in (Find-NoviceWords $au.Rest $s.Lang)) {
            $hits.Add([pscustomobject]@{ Term = $h.Term; Tier = $h.Tier; Match = $h.Match; Lang = $s.Lang; Text = $s.Text; Where = $s.Where })
        }
    }
    return @{ Strings = $count; Hits = $hits; AllowedUnits = $unitCounts }
}

function Format-Census([string]$Title, $Measured) {
    $sb = [Text.StringBuilder]::new()
    $hard = @($Measured.Hits | Where-Object Tier -eq 'hard')
    $soft = @($Measured.Hits | Where-Object Tier -eq 'soft')
    [void]$sb.AppendLine("## $Title").AppendLine()
    [void]$sb.AppendLine("$($Measured.Strings) unique strings; $($hard.Count) carry a hard word, $($soft.Count) a soft word.").AppendLine()
    if (-not $Measured.Hits.Count) { return $sb.ToString() }
    [void]$sb.AppendLine('| Term | Tier | Strings | By language | Examples |').AppendLine('| --- | --- | --- | --- | --- |')
    foreach ($g in ($Measured.Hits | Group-Object Term | Sort-Object @{ Expression = { $_.Group[0].Tier } }, @{ Expression = 'Count'; Descending = $true })) {
        $byLang = ($g.Group | Group-Object Lang | Sort-Object Count -Descending | ForEach-Object { "$($_.Name) $($_.Count)" }) -join ', '
        $ex = ($g.Group | Where-Object { $_.Lang -in @('en', '*') } | Select-Object -First $Examples)
        if (-not $ex) { $ex = $g.Group | Select-Object -First $Examples }
        $exText = ($ex | ForEach-Object {
            $t = $_.Text; if ($t.Length -gt 90) { $t = $t.Substring(0, 87) + '..' }
            '`' + ($t -replace '\|', '/' -replace '`', "'") + '` (' + $_.Where + ')'
        }) -join '<br>'
        [void]$sb.AppendLine("| $($g.Name) | $($g.Group[0].Tier) | $($g.Count) | $byLang | $exText |")
    }
    [void]$sb.AppendLine()
    return $sb.ToString()
}

# --- self-test ---
if ($PSCmdlet.ParameterSetName -eq 'self') {
    Write-Subject 'Test-NoviceWords' 'the lexicon against built-in samples'
    $samples = @(
        @{ Lang = 'en'; Text = 'Open port 8443 in the firewall'; Want = @('port', 'firewall') }
        @{ Lang = 'ru'; Text = 'Откройте порт в брандмауэре'; Want = @('port', 'firewall') }
        @{ Lang = 'uk'; Text = 'Відкрийте порт у брандмауері'; Want = @('port', 'firewall') }
        @{ Lang = 'de'; Text = 'Der Tunnel über das Relay ist offen'; Want = @('tunnel', 'relay') }
        @{ Lang = 'ar'; Text = 'افتح المنفذ في جدار الحماية'; Want = @('port', 'firewall') }
        @{ Lang = 'zh'; Text = '请在防火墙中打开端口'; Want = @('port', 'firewall') }
        @{ Lang = 'en'; Text = 'Connect to 192.168.1.20 over SFTP'; Want = @('ip-address', 'protocol-names') }
        @{ Lang = 'en'; Text = 'fms-web, Offline; Ab3dEf6hIj9kLm2nOp5qRs - not allowed'; Want = @('ids') }
        @{ Lang = 'en'; Text = 'Show the photos of my home computer on my phone'; Want = @() }
        @{ Lang = 'en'; Text = 'Synchronization_settings and the photos-of-the-summer-trip'; Want = @() }
        @{ Lang = 'ru'; Text = 'Портрет и спорт: импорт и экспорт фото'; Want = @() }
        @{ Lang = 'en'; Text = 'Export the report to a portable drive and import it'; Want = @() }
        @{ Lang = 'hi'; Text = 'रिपोर्ट भेजें'; Want = @() }
        @{ Lang = 'ur'; Text = 'رپورٹ بھیجیں'; Want = @() }
        @{ Lang = 'ar'; Text = 'المرحلة 1'; Want = @() }
    )
    # allowed units: each prescribed text is one measured unit and no word hit; extra words around it are caught
    $honestEn = 'The exchange server connects your devices, so it knows the names of your account, devices, folders and broadcasts, sees which devices are online, and how much is sent and when. It cannot open what goes through it: folders and their files, broadcasts and the clipboard are encrypted on your device and opened only on your other devices or by the people you gave access to. To look inside, whoever runs the server would have to add a device of their own to your account, and it would appear in your list of devices.'
    $honestRu = 'Сервер обмена соединяет ваши устройства, поэтому знает имена вашего аккаунта, устройств, папок и трансляций, видит, какие устройства в сети, и сколько и когда передаётся. Открыть то, что идёт через него, он не может: папки и их файлы, трансляции и буфер шифруются на вашем устройстве и открываются только на других ваших устройствах или у тех, кому вы дали доступ. Чтобы заглянуть внутрь, тому, кто управляет сервером, пришлось бы добавить в ваш аккаунт своё устройство, и оно появилось бы в списке ваших устройств.'
    $honestUk = 'Сервер обміну з''єднує ваші пристрої, тому знає імена вашого акаунта, пристроїв, папок і трансляцій, бачить, які пристрої в мережі, і скільки й коли передається. Відкрити те, що йде через нього, він не може: папки та їхні файли, трансляції й буфер шифруються на вашому пристрої та відкриваються лише на інших ваших пристроях або в тих, кому ви дали доступ. Щоб зазирнути всередину, тому, хто керує сервером, довелося б додати до вашого акаунта свій пристрій, і він з''явився б у списку ваших пристроїв.'
    $driveEn = 'Via Google Drive, files and the clipboard are kept in your own Google account, like your other files on Google Drive; no exchange server takes part.'
    $driveRu = 'Через Google Drive файлы и буфер хранятся в вашем собственном аккаунте Google, как и другие ваши файлы на Google Drive; сервер обмена в этом не участвует.'
    $driveUk = 'Через Google Drive файли й буфер зберігаються у вашому власному акаунті Google, як і інші ваші файли на Google Drive; сервер обміну в цьому не бере участі.'
    $ewEn = 'This server''s certificate is not issued by a trusted authority, so the program cannot check it. Its fingerprint is shown below. Go on only if you trust this server and the fingerprint is the one its operator gave you.'
    $ewRu = 'Сертификат этого сервера выдан не доверенным центром, поэтому программа не может его проверить. Ниже его отпечаток. Продолжайте, только если доверяете этому серверу и отпечаток совпадает с тем, который назвал вам тот, кто им управляет.'
    $ewUk = 'Сертифікат цього сервера видано не довіреним центром, тому програма не може його перевірити. Нижче його відбиток. Продовжуйте, лише якщо довіряєте цьому серверу і відбиток збігається з тим, який назвав вам той, хто ним керує.'
    $czPortEn = 'The server has no free port to open for this folder.'
    $czPortRu = 'У сервера нет свободного порта для этой папки.'
    $czPortUk = 'У сервера немає вільного порту для цієї папки.'
    $cyGuestEn = 'Join the main Wi-Fi network, not the router''s guest network: in a guest network devices often cannot see each other.'
    $cyGuestRu = 'Подключитесь к основной сети Wi-Fi, а не к гостевой сети роутера: в гостевой сети устройства часто не видят друг друга.'
    $cyGuestUk = 'Підключіться до основної мережі Wi-Fi, а не до гостьової мережі роутера: у гостьовій мережі пристрої часто не бачать одне одного.'
    $cyVpnEn = 'Turn the VPN off on this device for a moment and try again.'
    $cyVpnRu = 'Ненадолго выключите VPN на этом устройстве и попробуйте ещё раз.'
    $cyVpnUk = 'На хвилину вимкніть VPN на цьому пристрої й спробуйте ще раз.'
    $cyIpEn = 'Try another network, for example mobile data: this network may not support the kind of network address the server uses.'
    $cyIpRu = 'Попробуйте другую сеть, например мобильный интернет: возможно, эта сеть не поддерживает тот вид сетевого адреса, который использует сервер.'
    $cyIpUk = 'Спробуйте іншу мережу, наприклад мобільний інтернет: можливо, ця мережа не підтримує той вид мережевої адреси, який використовує сервер.'
    $cyFwdEn = 'In the router''s settings, forward the server''s port to the computer that runs it.'
    $cyFwdRu = 'В настройках роутера пробросьте порт сервера на компьютер, на котором он работает.'
    $cyFwdUk = 'У налаштуваннях роутера пробросіть порт сервера на комп''ютер, на якому він працює.'
    $cyCertEn = 'If you did not expect this, do not go on: ask whoever runs the server. If the server was reinstalled, confirm its new fingerprint.'
    $cyCertRu = 'Если вы этого не ждали, не продолжайте: спросите того, кто управляет сервером. Если сервер переустановили, подтвердите его новый отпечаток.'
    $cyCertUk = 'Якщо ви цього не чекали, не продовжуйте: запитайте того, хто керує сервером. Якщо сервер перевстановили, підтвердьте його новий відбиток.'
    $unitSamples = @(
        @{ Lang = 'en'; Text = 'fms.example.org:22022'; Want = @(); Units = @('BN', 'ED') }
        @{ Lang = '*'; Text = '192.168.1.20:22022'; Want = @(); Units = @('BN', 'ED') }
        @{ Lang = 'en'; Text = 'Address (host:port)'; Want = @('port', 'host', 'address'); Units = @() }
        @{ Lang = 'en'; Text = 'Address: fms.example.org:22022'; Want = @('address'); Units = @() }
        @{ Lang = 'en'; Text = $ewEn; Want = @(); Units = @('EW') }
        @{ Lang = 'ru'; Text = $ewRu; Want = @(); Units = @('EW') }
        @{ Lang = 'uk'; Text = $ewUk; Want = @(); Units = @('EW') }
        @{ Lang = 'en'; Text = ($ewEn + ' Open port 8443.'); Want = @('port'); Units = @('EW') }
        @{ Lang = 'en'; Text = ($ewEn -replace 'Go on only', 'Check the SHA-256 hash, go on only'); Want = @('fingerprint', 'hash', 'certificate', 'server'); Units = @() }
        @{ Lang = 'en'; Text = $honestEn; Want = @(); Units = @('DE') }
        @{ Lang = 'ru'; Text = $honestRu; Want = @(); Units = @('DE') }
        @{ Lang = 'uk'; Text = $honestUk; Want = @(); Units = @('DE') }
        @{ Lang = 'en'; Text = ($honestEn + ' The relay tunnel is open.'); Want = @('relay', 'tunnel'); Units = @('DE') }
        @{ Lang = 'en'; Text = ($honestEn -replace 'folders and broadcasts', 'folders and ports'); Want = @('port', 'server', 'encryption'); Units = @() }
        @{ Lang = 'en'; Text = $driveEn; Want = @(); Units = @('DE', 'DO') }
        @{ Lang = 'ru'; Text = $driveRu; Want = @(); Units = @('DE', 'DO') }
        @{ Lang = 'uk'; Text = $driveUk; Want = @(); Units = @('DE', 'DO') }
        @{ Lang = 'en'; Text = ($driveEn + ' Uses the proxy.'); Want = @('proxy'); Units = @('DE', 'DO') }
        @{ Lang = 'en'; Text = $czPortEn; Want = @(); Units = @('CZ') }
        @{ Lang = 'ru'; Text = $czPortRu; Want = @(); Units = @('CZ') }
        @{ Lang = 'uk'; Text = $czPortUk; Want = @(); Units = @('CZ') }
        @{ Lang = 'en'; Text = ($czPortEn + ' Check the firewall.'); Want = @('firewall'); Units = @('CZ') }
        @{ Lang = 'en'; Text = $cyGuestEn; Want = @(); Units = @('CY') }
        @{ Lang = 'ru'; Text = $cyGuestRu; Want = @(); Units = @('CY') }
        @{ Lang = 'uk'; Text = $cyGuestUk; Want = @(); Units = @('CY') }
        @{ Lang = 'en'; Text = ($cyGuestEn + ' Uses a proxy.'); Want = @('proxy'); Units = @('CY') }
        @{ Lang = 'en'; Text = $cyVpnEn; Want = @(); Units = @('CY') }
        @{ Lang = 'ru'; Text = $cyVpnRu; Want = @(); Units = @('CY') }
        @{ Lang = 'uk'; Text = $cyVpnUk; Want = @(); Units = @('CY') }
        @{ Lang = 'en'; Text = ($cyVpnEn + ' Check the firewall.'); Want = @('firewall'); Units = @('CY') }
        @{ Lang = 'en'; Text = $cyIpEn; Want = @(); Units = @('CY') }
        @{ Lang = 'ru'; Text = $cyIpRu; Want = @(); Units = @('CY') }
        @{ Lang = 'uk'; Text = $cyIpUk; Want = @(); Units = @('CY') }
        @{ Lang = 'en'; Text = ($cyIpEn + ' Check the tunnel.'); Want = @('tunnel'); Units = @('CY') }
        @{ Lang = 'en'; Text = 'Try another network, for example mobile data: the server may be reachable only by a kind of address (IPv4 or IPv6) that this network does not give you.'; Want = @('server', 'address', 'ip-address'); Units = @() }
        @{ Lang = 'en'; Text = $cyFwdEn; Want = @(); Units = @('CY') }
        @{ Lang = 'ru'; Text = $cyFwdRu; Want = @(); Units = @('CY') }
        @{ Lang = 'uk'; Text = $cyFwdUk; Want = @(); Units = @('CY') }
        @{ Lang = 'en'; Text = ($cyFwdEn + ' Open the relay.'); Want = @('relay'); Units = @('CY') }
        @{ Lang = 'en'; Text = $cyCertEn; Want = @(); Units = @('CY') }
        @{ Lang = 'ru'; Text = $cyCertRu; Want = @(); Units = @('CY') }
        @{ Lang = 'uk'; Text = $cyCertUk; Want = @(); Units = @('CY') }
        @{ Lang = 'en'; Text = ($cyCertEn + ' Check the SHA-256 hash.'); Want = @('hash'); Units = @('CY') }
    )
    $bad = @()
    foreach ($s in $unitSamples) {
        $au = Find-AllowedUnits $s.Text $s.Lang
        $gotUnits = @($au.Units | ForEach-Object { $_.Items } | Sort-Object -Unique)
        $wantUnits = @($s.Units | Sort-Object -Unique)
        if (($gotUnits -join ',') -ne ($wantUnits -join ',')) { $bad += "units '$($gotUnits -join ',')' instead of '$($wantUnits -join ',')' in [$($s.Lang)] $($s.Text)" }
        $got = @(Find-NoviceWords $au.Rest $s.Lang | ForEach-Object Term)
        foreach ($w in $s.Want) { if ($w -notin $got) { $bad += "missed '$w' beside a unit in [$($s.Lang)] $($s.Text)" } }
        foreach ($g in $got) { if ($g -notin $s.Want) { $bad += "false '$g' beside a unit in [$($s.Lang)] $($s.Text)" } }
    }
    foreach ($s in $samples) {
        $got = @(Find-NoviceWords $s.Text $s.Lang | ForEach-Object Term)
        foreach ($w in $s.Want) { if ($w -notin $got) { $bad += "missed '$w' in [$($s.Lang)] $($s.Text)" } }
        foreach ($g in $got) { if ($g -notin $s.Want) { $bad += "false '$g' in [$($s.Lang)] $($s.Text)" } }
    }
    if ($bad.Count) { $bad | ForEach-Object { Write-Host "  - $_" }; Exit-Verdict 'Test-NoviceWords' 1 "$($bad.Count) sample(s) misbehaved; $($terms.Count) terms" }
    Exit-Verdict 'Test-NoviceWords' 0 "$($samples.Count + $unitSamples.Count) samples, $($terms.Count) terms, $(@($units).Count) allowed units; $([int]$watch.Elapsed.TotalMilliseconds) ms"
}

# --- static census ---
if ($PSCmdlet.ParameterSetName -eq 'static') {
    $repoMap = @{}
    foreach ($pair in ($Repos -split ';' | Where-Object { $_ -match '=' })) { $k, $v = $pair -split '=', 2; $repoMap[$k.Trim()] = $v.Trim() }
    if (-not $repoMap.Count) {
        $map = Get-LabNodeMap (Resolve-LabRoot $LabRoot)
        if ($map -and $map.repos) { foreach ($p in $map.repos.PSObject.Properties) { $repoMap[$p.Name] = $p.Value } }
    }
    if (-not $repoMap.ContainsKey('fms-lite')) { $repoMap['fms-lite'] = $repoRoot }
    Write-Subject 'Test-NoviceWords' "string tables of the lab's programs in $($repoMap.Count) repositories (static census)"
    $catalog = (Read-LabJson (Join-Path $PSScriptRoot 'programs.json')).Data.programs
    $selected = @($catalog | Where-Object { @($_.strings).Count -gt 0 -and (-not $Programs.Count -or $_.id -in $Programs) })
    # programs that read the same sources are one census
    $groups = $selected | Group-Object { "$($_.project)|" + (($_.strings | ForEach-Object { "$($_.glob)>$($_.format)" }) -join ',') }
    $md = [Text.StringBuilder]::new()
    [void]$md.AppendLine('# Novice words - static census').AppendLine()
    [void]$md.AppendLine("Generated $((Get-Date).ToString('yyyy-MM-dd HH:mm')) by scripts/exchange-lab/Test-NoviceWords.ps1 -Static (FMSWIN-0724 D4), lexicon of $($terms.Count) terms.").AppendLine()
    [void]$md.AppendLine('A census counts every string a program has, including screens the novice never meets; only a live scan of a scenario''s screens judges its happy path. Each row is a lead for the program''s child ticket, not a verdict by itself.').AppendLine()
    $summary = [Collections.Generic.List[object]]::new()
    $missing = @()
    $totalHard = 0
    foreach ($g in $groups) {
        $first = $g.Group[0]
        $label = ($g.Group | ForEach-Object id) -join ', '
        $root = $repoMap[$first.project]
        if (-not $root -or -not (Test-FileDoPath -Path $root -PathType Container)) { $missing += "$label (no repository for $($first.project))"; continue }
        $strings = foreach ($src in $first.strings) {
            $globNorm = $src.glob -replace '\\', '/'
            if ($src.glob -like '*values`**') {
                $resDir = Join-Path $root (Split-Path (Split-Path $src.glob -Parent) -Parent)
                $leaf = Split-Path $src.glob -Leaf
                $files = @(Get-FileDoDirectories -Path $resDir -Depth 1 -Name 'values*' | ForEach-Object { Get-FileDoFiles -Path $_.fullPath -Depth 1 -Name $leaf })
            } elseif ($globNorm -match '[*?]') {
                $fixedPrefix = ($globNorm -split '[*?]')[0]
                $slashIdx = $fixedPrefix.LastIndexOf('/')
                $baseRel = if ($slashIdx -ge 0) { $fixedPrefix.Substring(0, $slashIdx) } else { '' }
                $baseDir = if ($baseRel) { Join-Path $root ($baseRel -replace '/', '\') } else { $root }
                $leafPat = Split-Path $src.glob -Leaf
                $globParent = (Split-Path $globNorm -Parent) -replace '\\', '/'
                $depth = if ($baseRel -eq $globParent) { 1 } else { 0 }
                $rx = '^' + [regex]::Escape($globNorm).Replace('\*', '[^/]*').Replace('\?', '[^/]') + '$'
                $files = @(Get-FileDoFiles -Path $baseDir -Depth $depth -Name $leafPat | Where-Object {
                    $relPath = $_.fullPath.Substring($root.Length).TrimStart('\', '/').Replace('\', '/')
                    $relPath -match $rx
                })
            } else {
                $fullSingle = Join-Path $root $src.glob
                $files = if (Test-FileDoPath -Path $fullSingle -PathType Leaf) { @([pscustomobject]@{ fullPath = $fullSingle }) } else { @() }
            }
            foreach ($f in $files) { Get-StringsFromFile $f.fullPath $src.format ($f.fullPath.Substring($root.Length).TrimStart('\', '/').Replace('\', '/')) }
        }
        $strings = @($strings)
        if (-not $strings.Count) { $missing += "$label (no strings found under $($first.project))"; continue }
        $m = Measure-Strings $strings
        $hard = @($m.Hits | Where-Object Tier -eq 'hard').Count
        $totalHard += $hard
        $summary.Add([pscustomobject]@{ programs = $label; project = $first.project; strings = $m.Strings; hard = $hard; soft = @($m.Hits | Where-Object Tier -eq 'soft').Count
            terms = @($m.Hits | Group-Object Term | Sort-Object Count -Descending | ForEach-Object { [ordered]@{ term = $_.Name; tier = $_.Group[0].Tier; strings = $_.Count } }) })
        [void]$md.Append((Format-Census $label $m))
        Write-Host ("  {0,-45} {1,6} strings  hard {2,5}  soft {3,5}" -f $label, $m.Strings, $hard, @($m.Hits | Where-Object Tier -eq 'soft').Count)
    }
    if ($missing.Count) { [void]$md.AppendLine('## Not scanned').AppendLine(); $missing | ForEach-Object { [void]$md.AppendLine("- $_"); Write-Host "  not scanned: $_" } }
    Write-Report 'novice-words-static' ([ordered]@{ generated = (Get-Date).ToString('s'); terms = $terms.Count; programs = $summary; notScanned = $missing }) $md.ToString()
    if (-not $summary.Count) { Exit-Verdict 'Test-NoviceWords' 2 'no program could be scanned' }
    $detail = "$($summary.Count) censuses, $totalHard strings with a hard word$(if ($missing.Count) { "; $($missing.Count) not scanned" }); $([int]$watch.Elapsed.TotalMilliseconds) ms"
    if ($totalHard -gt 0) { Exit-Verdict 'Test-NoviceWords' 1 $detail }
    if ($missing.Count) { Exit-Verdict 'Test-NoviceWords' 2 $detail }
    Exit-Verdict 'Test-NoviceWords' 0 $detail
}

# --- live ---
Write-Subject 'Test-NoviceWords' "captured screen text: $($Live -join ', ')"
$strings = foreach ($path in $Live) {
    if (-not (Test-FileDoPath -Path $path -PathType Leaf)) { Exit-Verdict 'Test-NoviceWords' 2 "not found: $path" }
    $raw = Read-FileDoText -Path $path -Encoding 'utf-8'
    $lineIx = New-LineIndex $raw
    $name = [IO.Path]::GetFileName($path)
    if ($raw -match '<hierarchy') {
        foreach ($m in [regex]::Matches($raw, '\b(text|content-desc)="([^"]*)"')) {
            $t = [Net.WebUtility]::HtmlDecode($m.Groups[2].Value).Trim()
            if ($t) { [pscustomobject]@{ Lang = $Language; Text = $t; Where = "${name}:$(Get-LineAt $lineIx $m.Index)" } }
        }
    } elseif ($path -like '*.json') {
        $stack = [Collections.Generic.Stack[object]]::new(); $stack.Push(($raw | ConvertFrom-Json -Depth 64))
        while ($stack.Count) {
            $o = $stack.Pop()
            if ($o -is [string]) { if ($o.Trim()) { [pscustomobject]@{ Lang = $Language; Text = $o; Where = $name } } }
            elseif ($o -is [Collections.IEnumerable] -and $o -isnot [string]) { foreach ($x in $o) { $stack.Push($x) } }
            elseif ($o -is [psobject]) { foreach ($p in $o.PSObject.Properties) { $stack.Push($p.Value) } }
        }
    } else {
        $lines = $raw -split "`n"
        for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i].Trim()) { [pscustomobject]@{ Lang = $Language; Text = $lines[$i].Trim(); Where = "${name}:$($i + 1)" } } }
    }
}
$m = Measure-Strings @($strings)
foreach ($h in $m.Hits) { Write-Host ("  [{0}] {1}: '{2}' in '{3}' ({4})" -f $h.Tier, $h.Term, $h.Match, $h.Text, $h.Where) }
foreach ($k in $m.AllowedUnits.Keys) { Write-Host "  [unit] $k x$($m.AllowedUnits[$k])" }
Write-Report 'novice-words-live' ([ordered]@{ generated = (Get-Date).ToString('s'); inputs = $Live; strings = $m.Strings; hits = $m.Hits; allowedUnits = $m.AllowedUnits }) (Format-Census 'Live capture' $m)
$hard = @($m.Hits | Where-Object Tier -eq 'hard').Count
$detail = "$($m.Strings) strings, $hard with a hard word, $(@($m.Hits | Where-Object Tier -eq 'soft').Count) with a soft word, $(@($m.AllowedUnits.Values | Measure-Object -Sum).Sum + 0) allowed units"
Exit-Verdict 'Test-NoviceWords' ([int]($hard -gt 0)) $detail
