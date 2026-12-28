<#
.SYNOPSIS
    Validates the exchange lab of FMSWIN-0724: the node map, the program list, the scenario catalog, the
    novice lexicon, and the coverage of the contract items the scenarios prove.

.DESCRIPTION
    One pass, files only - no device, no network, no build:

      1. nodes.example.json against nodes.schema.json, its references (servers, accounts, agent, programs)
         and that it holds placeholders only (no address, no mail address). With -NodeMap or -Local the
         real node map of the local lab folder is validated the same way, except the placeholder rule.
      2. programs.json: unique ids, known string formats.
      3. scenarios\F*.json against scenario.schema.json; unique ids under their area; every role names a
         known program and known nodes; every step is done by a declared role; every area F1..F15 has a
         happy path with at least one failure case.
      4. lexicon\novice-words.json: every pattern compiles, every language is one of the 13.
      5. With the contract catalog (-CatalogRoot, FMS_CONTRACTS_ROOT): every cited DEVICE-EXCHANGE,
         REMOTE-CONTROL and CLIPBOARD-GUARD item exists; prints per contract the items proved and the items
         no scenario proves. Without the catalog that part is COULD NOT VERIFY, never a pass.
      6. Active run kits (PLAN\*\RUN_KIT.md, excluding PLAN\DONE and PLAN\archive; or -KitPaths): every
         repo-relative tools/ or scripts/ path and every repo-rooted path referenced in a kit exists on disk.
         With -Local or -LabRoot, helper .ps1 scripts in the local lab folder are checked the same way for
         repo-rooted paths.

    -ListItems prints the item index (id, title, file) for scenario authors and exits.
    -MatrixOut <file> writes the full matrix (item -> scenarios) as JSON.

.NOTES
    Exit codes (CHECK-VERDICT): 0 every part passed; 1 a defect; 2 could not verify (no catalog for the
    coverage part, or the check itself failed). Last line: `Test-ExchangeLab: <WORD> (..)`.
#>
[CmdletBinding()]
param(
    [string]$CatalogRoot = '',
    [string]$LabRoot = '',
    [string]$NodeMap = '',
    [switch]$Local,
    [switch]$ListItems,
    [string]$MatrixOut = '',
    [switch]$ShowUnproved,
    [string[]]$KitPaths = @()
)

$ErrorActionPreference = 'Stop'
$watch = [Diagnostics.Stopwatch]::StartNew()
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repo 'scripts\lib\Verdict.ps1')
. (Join-Path $repo 'scripts\lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\Lab.ps1')
. (Join-Path $PSScriptRoot 'lib\ContractItems.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'Test-ExchangeLab' 2 'the check itself failed' }

$CatalogRoot = Resolve-LabCatalogRoot $CatalogRoot
Write-Subject 'Test-ExchangeLab' "scripts\exchange-lab (node map, programs, scenarios, lexicon) and its contract coverage; $(Get-TreeLabel $repo)"

if ($ListItems) {
    if (-not $CatalogRoot) { Exit-Verdict 'Test-ExchangeLab' 2 'no contract catalog: pass -CatalogRoot or set FMS_CONTRACTS_ROOT' }
    $items = Get-LabContractItems $CatalogRoot
    foreach ($c in 'DEVICE-EXCHANGE', 'REMOTE-CONTROL', 'CLIPBOARD-GUARD') {
        Write-Host "== $c ($($items[$c].Count) items)"
        foreach ($k in $items[$c].Keys) { Write-Host ("{0}:{1}`t{2}`t[{3}]" -f $c, $k, $items[$c][$k].Title, $items[$c][$k].File) }
    }
    exit 0
}

$problems = [Collections.Generic.List[string]]::new()
function Problem([string]$m) { $problems.Add($m) }

# --- programs ---
$programsDoc = (Read-LabJson (Join-Path $PSScriptRoot 'programs.json')).Data
$programIds = @{}
$formats = @('vb-add13', 'android-xml', 'xaml-strings', 'literals')
foreach ($p in $programsDoc.programs) {
    if ($programIds.ContainsKey($p.id)) { Problem "programs.json: duplicate id $($p.id)" }
    $programIds[$p.id] = $p
    foreach ($s in @($p.strings)) { if ($s -and $s.format -notin $formats) { Problem "programs.json: $($p.id) has unknown string format '$($s.format)'" } }
}

# --- node maps ---
function Test-NodeMapFile([string]$Path, [bool]$IsExample) {
    $name = [IO.Path]::GetFileName($Path)
    foreach ($p in (Test-LabJsonSchema $Path 'nodes.schema.json')) { Problem $p }
    $map = (Read-LabJson $Path).Data
    $nodeIds = @{}
    foreach ($n in @($map.nodes)) {
        if ($nodeIds.ContainsKey($n.id)) { Problem "${name}: duplicate node $($n.id)" }
        $nodeIds[$n.id] = $n
        foreach ($prog in @($n.programs)) { if (-not $programIds.ContainsKey($prog)) { Problem "${name}: node $($n.id) runs unknown program '$prog'" } }
        if ($n.twinOf -and -not ($map.nodes | Where-Object { $_.id -eq $n.twinOf })) { Problem "${name}: node $($n.id) is the twin of unknown node $($n.twinOf)" }
    }
    $serverIds = @{}
    foreach ($s in @($map.servers)) {
        $serverIds[$s.id] = $s
        if (-not $nodeIds.ContainsKey($s.node)) { Problem "${name}: server $($s.id) runs on unknown node $($s.node)" }
    }
    $accountIds = @{}
    foreach ($a in @($map.accounts)) {
        $accountIds[$a.id] = $a
        if (-not $serverIds.ContainsKey($a.server)) { Problem "${name}: account $($a.id) is on unknown server $($a.server)" }
        if ([IO.Path]::IsPathRooted($a.secretFile)) { Problem "${name}: account $($a.id) secretFile must be relative to the lab folder" }
    }
    if ($map.agent -and -not $accountIds.ContainsKey($map.agent.account)) { Problem "${name}: the agent enrolls in unknown account $($map.agent.account)" }
    if ($IsExample) {
        $raw = (Read-LabJson $Path).Raw
        foreach ($m in [regex]::Matches($raw, '\b(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})\b')) {
            if ($m.Value -ne '127.0.0.1') { Problem "${name}: holds an address ($($m.Value)); the example holds placeholders only" }
        }
        if ($raw -match '[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}') { Problem "${name}: holds a mail address; the example holds placeholders only" }
    }
    return $nodeIds
}
$exampleNodes = Test-NodeMapFile (Join-Path $PSScriptRoot 'nodes.example.json') $true
if ($Local -and -not $NodeMap) { $NodeMap = Join-Path (Resolve-LabRoot $LabRoot) 'nodes.json' }
$localNote = ''
if ($NodeMap) {
    if (Test-FileDoPath -Path $NodeMap -PathType Leaf) { [void](Test-NodeMapFile $NodeMap $false); $localNote = '; local node map checked' }
    else { Problem "node map not found: $NodeMap" }
}

# --- scenarios ---
$scenarioDir = Join-Path $PSScriptRoot 'scenarios'
$scenarioFiles = @(Get-FileDoFiles -Path $scenarioDir -Depth 1 -Name 'F*.json' | Sort-Object name)
$all = [Collections.Generic.List[object]]::new()
$ids = @{}
$areas = @{}
foreach ($f in $scenarioFiles) {
    foreach ($p in (Test-LabJsonSchema $f.fullPath 'scenario.schema.json')) { Problem $p }
    $doc = (Read-LabJson $f.fullPath).Data
    if ($areas.ContainsKey($doc.area)) { Problem "$($f.name): area $($doc.area) is also in $($areas[$doc.area].File)" }
    $areas[$doc.area] = @{ File = $f.name; Happy = 0; HappyWithFailures = 0; Count = 0 }
    foreach ($s in @($doc.scenarios)) {
        if (-not $s.id) { continue }
        if ($ids.ContainsKey($s.id)) { Problem "$($f.name): duplicate scenario id $($s.id)" }
        $ids[$s.id] = $true
        if (-not $s.id.StartsWith("$($doc.area)-")) { Problem "$($f.name): $($s.id) is not under area $($doc.area)" }
        $areas[$doc.area].Count++
        if ($s.kind -eq 'happy') {
            $areas[$doc.area].Happy++
            if (@($s.failures).Count -gt 0) { $areas[$doc.area].HappyWithFailures++ }
        }
        $roleNames = @()
        if ($s.roles) {
            foreach ($rp in $s.roles.PSObject.Properties) {
                $roleNames += $rp.Name
                if (-not $programIds.ContainsKey($rp.Value.program)) { Problem "$($s.id): role $($rp.Name) runs unknown program '$($rp.Value.program)'" }
                foreach ($nid in @($rp.Value.nodes)) { if (-not $exampleNodes.ContainsKey($nid)) { Problem "$($s.id): role $($rp.Name) on unknown node '$nid'" } }
            }
        }
        foreach ($st in @($s.steps)) { if ($st.by -and $st.by -notin $roleNames) { Problem "$($s.id): a step is done by undeclared role '$($st.by)'" } }
        $proofs = @($s.proves) + @($s.failures | ForEach-Object { @($_.proves) } | Where-Object { $_ })
        foreach ($pr in $proofs) {
            $sp = Split-LabProof $pr
            if ($sp.Contract -notin (Get-LabKnownContracts)) { Problem "$($s.id): cites unknown contract '$($sp.Contract)'" }
        }
        $all.Add([pscustomobject]@{ Id = $s.id; Area = $doc.area; Proofs = $proofs })
    }
}
foreach ($n in 1..15) {
    $a = "F$n"
    if (-not $areas.ContainsKey($a)) { Problem "area $a has no scenario file"; continue }
    if ($areas[$a].Happy -lt 1) { Problem "area $a has no happy-path scenario" }
    elseif ($areas[$a].HappyWithFailures -lt 1) { Problem "area $a has no happy path with a failure case" }
}

# --- lexicon ---
$lexPath = Join-Path $PSScriptRoot 'lexicon\novice-words.json'
$termCount = 0
$unitCount = 0
if (Test-FileDoPath -Path $lexPath -PathType Leaf) {
    $lex = (Read-LabJson $lexPath).Data
    $langs = Get-LabLanguages
    foreach ($t in @($lex.terms)) {
        $termCount++
        if ($t.tier -notin @('hard', 'soft')) { Problem "lexicon: $($t.id) has tier '$($t.tier)'" }
        foreach ($prop in @($t.patterns.PSObject.Properties)) {
            if ($prop.Name -ne '*' -and $prop.Name -notin $langs) { Problem "lexicon: $($t.id) names unknown language '$($prop.Name)'" }
            foreach ($pat in @($prop.Value)) {
                try { [void][regex]::new($pat) } catch { Problem "lexicon: $($t.id)/$($prop.Name) pattern does not compile: $pat" }
            }
        }
    }
    foreach ($u in @($lex.allowedUnits)) {
        if (-not $u) { continue }
        $unitCount++
        if (-not @($u.items).Count) { Problem "lexicon: allowed unit $($u.id) names no contract item" }
        if (-not $u.patterns -and -not $u.texts) { Problem "lexicon: allowed unit $($u.id) has neither patterns nor texts" }
        foreach ($grp in @($u.patterns, $u.texts)) {
            foreach ($prop in @($grp.PSObject.Properties | Where-Object { $_ })) {
                if ($prop.Name -ne '*' -and $prop.Name -notin $langs) { Problem "lexicon: allowed unit $($u.id) names unknown language '$($prop.Name)'" }
            }
        }
        foreach ($prop in @($u.patterns.PSObject.Properties)) {
            foreach ($pat in @($prop.Value)) {
                try { [void][regex]::new($pat) } catch { Problem "lexicon: allowed unit $($u.id)/$($prop.Name) pattern does not compile: $pat" }
            }
        }
    }
} else { Problem 'lexicon\novice-words.json is missing' }

# --- run kits and local helpers ---
function Test-RepoScriptRefs([string]$FilePath, [string]$Label, [bool]$CheckRelative) {
    $lines = @(Read-FileDoLines -Path $FilePath -Encoding 'utf-8')
    $repoEsc = [regex]::Escape($repo)
    $absPattern = "(?i)$repoEsc[/\\](?:tools|scripts)[/\\][A-Za-z0-9_.\-/\\]+"
    $relPattern = '(?<![A-Za-z0-9_>\\\/:])(?:tools|scripts)[/\\][A-Za-z0-9_.\-/\\]+'
    $refs = [Collections.Generic.List[object]]::new()
    $uniquePaths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    for ($i = 0; $i -lt $lines.Length; $i++) {
        $line = $lines[$i]
        if (-not $line) { continue }
        $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        if ($CheckRelative) {
            foreach ($m in [regex]::Matches($line, $relPattern)) {
                $tok = $m.Value.TrimEnd('.', ',', ')', '`', "'", '"', ';', ':')
                if (-not $tok -or $tok.EndsWith('/') -or $tok.EndsWith('\') -or $tok -match '[*<>]' -or $tok.Contains('..')) { continue }
                if (-not $seen.Add($tok)) { continue }
                $full = [IO.Path]::GetFullPath((Join-Path $repo ($tok -replace '/', '\')))
                $refs.Add([pscustomobject]@{ Line = ($i + 1); Tok = $tok; Full = $full })
                [void]$uniquePaths.Add($full)
            }
        }
        foreach ($m in [regex]::Matches($line, $absPattern)) {
            $tok = $m.Value.TrimEnd('.', ',', ')', '`', "'", '"', ';', ':')
            if (-not $tok -or $tok.EndsWith('/') -or $tok.EndsWith('\') -or $tok -match '[*<>]' -or $tok.Contains('..')) { continue }
            if (-not $seen.Add($tok)) { continue }
            $full = [IO.Path]::GetFullPath(($tok -replace '/', '\'))
            $refs.Add([pscustomobject]@{ Line = ($i + 1); Tok = $tok; Full = $full })
            [void]$uniquePaths.Add($full)
        }
    }
    if ($uniquePaths.Count -eq 0) { return }
    $batch = Test-FileDoPaths -Path @($uniquePaths)
    $existsMap = @{}
    foreach ($entry in $batch.paths) {
        if ($entry -and $entry.path) {
            $existsMap[[IO.Path]::GetFullPath([string]$entry.path)] = [bool]$entry.exists
        }
    }
    foreach ($r in $refs) {
        if (-not $existsMap.ContainsKey($r.Full) -or -not $existsMap[$r.Full]) {
            Problem "${Label}:$($r.Line): references missing path '$($r.Tok)'"
        }
    }
}

$kitCount = 0
if ($KitPaths.Count -gt 0) {
    foreach ($kp in $KitPaths) {
        if (-not $kp) { continue }
        $fullKit = if ([IO.Path]::IsPathRooted($kp)) { $kp } else { Join-Path $repo $kp }
        if (-not (Test-FileDoPath -Path $fullKit -PathType Leaf)) { Problem "run kit not found: $kp"; continue }
        $kitCount++
        $label = if ($fullKit.StartsWith($repo + '\', [StringComparison]::OrdinalIgnoreCase)) { $fullKit.Substring($repo.Length + 1) } else { $kp }
        Test-RepoScriptRefs $fullKit $label $true
    }
} else {
    $planDir = Join-Path $repo 'PLAN'
    if (Test-FileDoPath -Path $planDir -PathType Container) {
        $kitDirs = @(Get-FileDoDirectories -Path $planDir -Depth 1 | Where-Object { $_.name -notin @('DONE', 'archive') } | Sort-Object name)
        if ($kitDirs.Count -gt 0) {
            $kitCandidates = @($kitDirs | ForEach-Object { Join-Path $_.fullPath 'RUN_KIT.md' })
            $kitBatch = Test-FileDoPaths -Path $kitCandidates
            $kitExists = @{}
            foreach ($entry in $kitBatch.paths) {
                if ($entry -and $entry.path -and $entry.exists -and $entry.kind -eq 'file') {
                    $kitExists[[IO.Path]::GetFullPath([string]$entry.path)] = $true
                }
            }
            foreach ($kd in $kitDirs) {
                $kitFile = [IO.Path]::GetFullPath((Join-Path $kd.fullPath 'RUN_KIT.md'))
                if (-not $kitExists.ContainsKey($kitFile)) { continue }
                $kitCount++
                $label = "PLAN\$($kd.name)\RUN_KIT.md"
                Test-RepoScriptRefs $kitFile $label $true
            }
        }
    }
}

if ($Local -or $LabRoot) {
    $resolvedLab = Resolve-LabRoot $LabRoot
    if (Test-FileDoPath -Path $resolvedLab -PathType Container) {
        $skipLabDirs = @('runs', 'secrets', 'builds', 'content', 'staging', 'fault-fixture', 'home-server', 'drive-probe', 'chrome-profile', 'chrome-profiles')
        $helperFiles = [Collections.Generic.List[object]]::new()
        foreach ($f in @(Get-FileDoFiles -Path $resolvedLab -Depth 1 -Name '*.ps1')) { $helperFiles.Add($f) }
        foreach ($d in @(Get-FileDoDirectories -Path $resolvedLab -Depth 1 | Sort-Object name)) {
            if ($d.name -in $skipLabDirs -or $d.name -like 'agent-home*') { continue }
            foreach ($f in @(Get-FileDoFiles -Path $d.fullPath -Depth 1 -Name '*.ps1' | Sort-Object name)) { $helperFiles.Add($f) }
        }
        foreach ($hf in $helperFiles) {
            $hLabel = $hf.fullPath.Substring($resolvedLab.Length + 1)
            Test-RepoScriptRefs $hf.fullPath "lab helper $hLabel" $false
        }
        $localNote += "; $($helperFiles.Count) local helpers checked"
    }
}

# --- coverage ---
$coverage = ''
$coverageCode = 0
if ($CatalogRoot) {
    $items = Get-LabContractItems $CatalogRoot
    $matrix = @{}
    foreach ($c in $items.Keys) { $matrix[$c] = [ordered]@{}; foreach ($k in $items[$c].Keys) { $matrix[$c][$k] = [Collections.Generic.List[string]]::new() } }
    foreach ($s in $all) {
        foreach ($pr in $s.Proofs) {
            $sp = Split-LabProof $pr
            if (-not $sp.Resolvable) { continue }
            if (-not $matrix[$sp.Contract].Contains($sp.Item)) { Problem "$($s.Id): cites $pr, which the catalog does not define"; continue }
            if (-not $matrix[$sp.Contract][$sp.Item].Contains($s.Id)) { $matrix[$sp.Contract][$sp.Item].Add($s.Id) }
        }
    }
    $parts = @()
    foreach ($c in 'DEVICE-EXCHANGE', 'REMOTE-CONTROL', 'CLIPBOARD-GUARD') {
        $total = $matrix[$c].Count
        $unproved = @($matrix[$c].Keys | Where-Object { $matrix[$c][$_].Count -eq 0 })
        $parts += "$c $($total - $unproved.Count)/$total"
        Write-Host ("  {0}: {1} of {2} items proved by a scenario" -f $c, ($total - $unproved.Count), $total)
        if ($ShowUnproved -and $unproved.Count) { Write-Host ("    unproved: " + ($unproved -join ' ')) }
    }
    $coverage = 'coverage ' + ($parts -join ', ')
    if ($MatrixOut) {
        $out = [ordered]@{ generated = (Get-Date).ToString('s'); scenarios = $all.Count; contracts = [ordered]@{} }
        foreach ($c in 'DEVICE-EXCHANGE', 'REMOTE-CONTROL', 'CLIPBOARD-GUARD') {
            $out.contracts[$c] = [ordered]@{}
            foreach ($k in $matrix[$c].Keys) { $out.contracts[$c][$k] = [ordered]@{ title = $items[$c][$k].Title; scenarios = @($matrix[$c][$k]) } }
        }
        [void](Write-FileDoText -Path $MatrixOut -Text (($out | ConvertTo-Json -Depth 8) + "`n") -Replace -Encoding 'utf-8')
    }
} else {
    $coverage = 'coverage not checked: no contract catalog'
    $coverageCode = 2
}

$summary = "$($scenarioFiles.Count) areas, $($all.Count) scenarios, $termCount lexicon terms, $unitCount allowed units, $kitCount run kits, $coverage$localNote; $([int]$watch.Elapsed.TotalMilliseconds) ms"
if ($problems.Count) {
    $problems | Select-Object -First 60 | ForEach-Object { Write-Host "  - $_" }
    if ($problems.Count -gt 60) { Write-Host "  .. and $($problems.Count - 60) more" }
    Exit-Verdict 'Test-ExchangeLab' 1 "$($problems.Count) problem(s); $summary"
}
Exit-Verdict 'Test-ExchangeLab' $coverageCode $summary
