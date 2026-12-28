# Shared helpers of the exchange lab (FMSWIN-0724). Dot-source it:
#     . (Join-Path $PSScriptRoot 'lib\Lab.ps1')
#
# The lab's real data - the node map, secrets, generated content, run evidence - lives in the local lab
# folder, never in the repository: -LabRoot, then FMS_EXCHANGE_LAB (process, then user), then
# %LOCALAPPDATA%\SZA\ExchangeLab. The repository holds only the schema, the placeholder example and the
# tools.

$script:LabToolRoot = Split-Path $PSScriptRoot -Parent
$script:LabRepoRoot = Split-Path (Split-Path $script:LabToolRoot -Parent) -Parent
if (-not (Get-Command New-FileDoDirectory -ErrorAction SilentlyContinue)) {
    . (Join-Path $script:LabRepoRoot 'scripts\lib\FileDoCli.ps1')
}

function Get-LabToolRoot { $script:LabToolRoot }
function Get-LabRepoRoot { $script:LabRepoRoot }

function Resolve-LabRoot([string]$LabRoot = '') {
    if ($LabRoot) { return [IO.Path]::GetFullPath($LabRoot) }
    $fromEnv = $env:FMS_EXCHANGE_LAB
    if (-not $fromEnv) { $fromEnv = [Environment]::GetEnvironmentVariable('FMS_EXCHANGE_LAB', 'User') }
    if ($fromEnv) { return [IO.Path]::GetFullPath($fromEnv) }
    $base = $env:LOCALAPPDATA
    if (-not $base) { $base = Join-Path $HOME 'AppData\Local' }
    return (Join-Path $base 'SZA\ExchangeLab')
}

# The contract catalog root, the way scripts\Sync-ExchangeMark.ps1 finds it. Empty when none is known.
function Resolve-LabCatalogRoot([string]$CatalogRoot = '') {
    if (-not $CatalogRoot) { $CatalogRoot = $env:FMS_CONTRACTS_ROOT }
    if (-not $CatalogRoot) { $CatalogRoot = [Environment]::GetEnvironmentVariable('FMS_CONTRACTS_ROOT', 'User') }
    if (-not $CatalogRoot) { $CatalogRoot = $env:SZA_CONTRACTS_ROOT }
    if ($CatalogRoot -and (Test-FileDoPath -Path (Join-Path $CatalogRoot 'README.md') -PathType Leaf)) { return [IO.Path]::GetFullPath($CatalogRoot) }
    return ''
}

function Read-LabJson([string]$Path) {
    $raw = Read-FileDoText -Path $Path -Encoding 'utf-8'
    return @{ Raw = $raw; Data = ($raw | ConvertFrom-Json -Depth 64) }
}

# Validates a JSON file against a schema of this folder. Returns a list of problem strings.
function Test-LabJsonSchema([string]$Path, [string]$SchemaName) {
    $problems = [Collections.Generic.List[string]]::new()
    $schemaPath = Join-Path $script:LabToolRoot $SchemaName
    $schema = Read-FileDoText -Path $schemaPath -Encoding 'utf-8'
    $raw = Read-FileDoText -Path $Path -Encoding 'utf-8'
    $before = $Error.Count
    $ok = $false
    try { $ok = Test-Json -Json $raw -Schema $schema -ErrorAction SilentlyContinue } catch { $problems.Add("$([IO.Path]::GetFileName($Path)): $($_.Exception.Message)") }
    if (-not $ok -and $problems.Count -eq 0) {
        $new = @($Error | Select-Object -First ($Error.Count - $before))
        if ($new.Count -eq 0) { $problems.Add("$([IO.Path]::GetFileName($Path)): does not match $SchemaName") }
        foreach ($e in $new) { $problems.Add("$([IO.Path]::GetFileName($Path)): $($e.Exception.Message)") }
    }
    return , $problems
}

# The node map: the local one when present, else nothing (the example is only ever validated).
function Get-LabNodeMap([string]$LabRoot) {
    $path = Join-Path $LabRoot 'nodes.json'
    if (-not (Test-FileDoPath -Path $path -PathType Leaf)) { return $null }
    $map = (Read-LabJson $path).Data
    $map | Add-Member -NotePropertyName '_path' -NotePropertyValue $path -Force
    return $map
}

# A secret named by a node map entry (secretFile, relative to the lab root). Never printed.
function Read-LabSecret([string]$LabRoot, [string]$SecretFile) {
    $path = if ([IO.Path]::IsPathRooted($SecretFile)) { $SecretFile } else { Join-Path $LabRoot $SecretFile }
    if (-not (Test-FileDoPath -Path $path -PathType Leaf)) { throw "secret file not found: $SecretFile" }
    return (Read-FileDoText -Path $path -Encoding 'utf-8').Trim()
}

# A new run folder under <lab>\runs\<yyyyMMdd-HHmmss>-<name>; every step writes its record there at once.
function New-LabRunFolder([string]$LabRoot, [string]$Name) {
    $stamp = (Get-Date).ToString('yyyyMMdd-HHmmss')
    $dir = Join-Path $LabRoot ("runs\$stamp-$Name")
    New-FileDoDirectory -Path $dir | Out-Null
    return $dir
}

function Write-LabRecord([string]$RunFolder, [string]$Name, $Object) {
    $path = Join-Path $RunFolder $Name
    $parent = Split-Path $path -Parent
    if (-not (Test-FileDoPath -Path $parent -PathType Container)) { New-FileDoDirectory -Path $parent | Out-Null }
    $json = $Object | ConvertTo-Json -Depth 32
    [void](Write-FileDoText -Path $path -Text ($json + "`n") -Replace -Encoding 'utf-8')
    return $path
}

# The FMS_Web agent client and Node.js the lab runs, from the node map (agent.client, else repos.fms-web;
# agent.node, else node on PATH). Returns @{ Client; Node } with an empty member for whatever is missing.
function Get-LabAgentTool($Map, [string]$AgentClient = '') {
    $client = if ($AgentClient) { $AgentClient } elseif ($Map.agent -and $Map.agent.client -and $Map.agent.client -notmatch '<') { $Map.agent.client } else { '' }
    if (-not $client -and $Map.repos -and $Map.repos.'fms-web' -and $Map.repos.'fms-web' -notmatch '<') { $client = Join-Path $Map.repos.'fms-web' 'agent-client\cli.js' }
    if ($client -and -not (Test-FileDoPath -Path $client -PathType Leaf)) { $client = '' }
    $node = if ($Map.agent -and $Map.agent.node) { $Map.agent.node } else { (Get-Command node -ErrorAction SilentlyContinue).Source }
    return @{ Client = $client; Node = $node }
}

# The agent identity's own LOCALAPPDATA under the lab root: agent.vaultHome for the account the map gives the
# agent, agent-home-<account> for any other account, so two identities never share a key vault.
function Get-LabAgentHome([string]$LabRoot, $Map, [string]$Account = '') {
    $default = if ($Map.agent.vaultHome) { $Map.agent.vaultHome } else { 'agent-home' }
    $name = if (-not $Account -or $Account -eq $Map.agent.account) { $default } else { "agent-home-$Account" }
    $dir = Join-Path $LabRoot $name
    New-FileDoDirectory -Path $dir | Out-Null
    return $dir
}

# One agent client call: JSON in, JSON out, the identity's own LOCALAPPDATA, stdin only for a secret. The
# record (arguments, exit, the answer's JSON, stderr, the time and the milliseconds it took) is written to
# <Run>\<Record> the moment the call ends, when both are given.
function Invoke-LabAgentCall {
    param(
        [Parameter(Mandatory)] $Tool,
        [Parameter(Mandatory)] [string]$VaultHome,
        [Parameter(Mandatory)] [string[]]$CliArgs,
        [string]$StdIn = $null,
        [string]$Run = '',
        [string]$Record = '',
        [int]$TimeoutMs = 20000
    )
    # Native ProcessStartInfo: sets per-identity LOCALAPPDATA env, pipes secrets on stdin, and captures JSON stdout/stderr in memory.
    $psi = [Diagnostics.ProcessStartInfo]::new($Tool.Node)
    $psi.ArgumentList.Add($Tool.Client); foreach ($a in $CliArgs) { $psi.ArgumentList.Add($a) }
    # The client prints text for a person unless it is asked for JSON.
    if ($CliArgs -notcontains '--json') { $psi.ArgumentList.Add('--json') }
    $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true; $psi.RedirectStandardInput = $true
    $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true
    $psi.StandardOutputEncoding = [Text.Encoding]::UTF8; $psi.StandardErrorEncoding = [Text.Encoding]::UTF8
    $psi.Environment['LOCALAPPDATA'] = $VaultHome
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $p = [Diagnostics.Process]::Start($psi)
    if ($null -ne $StdIn) { $p.StandardInput.Write($StdIn) }
    $p.StandardInput.Close()
    $outTask = $p.StandardOutput.ReadToEndAsync(); $errTask = $p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit($TimeoutMs + 15000)) {
        try { [void](Stop-FileDoProcess -ProcessId $p.Id -Tree -Force -Wait '3s') } catch { $p.Kill($true) }
        throw "agent client did not finish: $($CliArgs[0])"
    }
    $sw.Stop()
    $out = $outTask.Result.Trim(); $err = $errTask.Result.Trim()
    $data = $null
    $last = ($out -split "`n" | Where-Object { $_.Trim().StartsWith('{') } | Select-Object -Last 1)
    if ($last) { try { $data = $last | ConvertFrom-Json } catch { $data = $null } }
    $rec = [ordered]@{ args = ($CliArgs | ForEach-Object { $_ }); exit = $p.ExitCode; data = $data; stderr = $err; at = (Get-Date).ToString('s'); ms = $sw.ElapsedMilliseconds }
    if ($Run -and $Record) { [void](Write-LabRecord $Run $Record $rec) }
    return [pscustomobject]$rec
}

# The 13 UI languages of the portfolio, in the order of the localization tables (ru is the key language).
function Get-LabLanguages { @('ru', 'en', 'uk', 'de', 'it', 'es', 'fr', 'pt', 'ar', 'hi', 'bn', 'ur', 'zh') }

# Program catalog indexed by id (scripts/exchange-lab/programs.json).
function Get-LabProgramsIndex([string]$ProgramsPath = '') {
    if (-not $ProgramsPath) { $ProgramsPath = Join-Path $script:LabToolRoot 'programs.json' }
    $doc = (Read-LabJson $ProgramsPath).Data
    $index = @{}
    foreach ($p in @($doc.programs)) {
        if ($p -and $p.id) { $index[$p.id] = $p }
    }
    return $index
}

# True when a node is both marked as a target in the node map and runs at least one program that declares
# an External control target (programs.json window.target = true). A FastMediaSorter-only watch has no
# External control and therefore stays out of the expected target list.
function Test-LabNodeIsExpectedTarget($Node, [hashtable]$ProgramById) {
    if (-not $Node -or -not ($Node.roles -contains 'target')) { return $false }
    foreach ($progId in @($Node.programs)) {
        if ($progId -and $ProgramById.ContainsKey($progId)) {
            $prog = $ProgramById[$progId]
            if ($prog.window -and $prog.window.target -eq $true) { return $true }
        }
    }
    return $false
}

# Partitions map nodes for Invoke-LabSmoke into:
#   expectedTargets    - nodes expected online in the exchange agent's target list
#   leftOutTargets     - expected target nodes omitted because -Nodes was given
#   adbObserved        - non-target nodes with outer adb (e.g., FastMediaSorter watch), observed via adb
#   nonTargetRequested - nodes explicitly passed in -Nodes that are neither targets nor adb-observed
function Resolve-LabSmokeSelection {
    param(
        [Parameter(Mandatory)] $Map,
        [hashtable]$ProgramById = $null,
        [string[]]$Nodes = @()
    )
    if (-not $ProgramById) { $ProgramById = Get-LabProgramsIndex }
    $requested = @($Nodes | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ } | Select-Object -Unique)
    $allNodes = @($Map.nodes)
    $allIds = @($allNodes | ForEach-Object { $_.id })
    $unknown = @($requested | Where-Object { $_ -notin $allIds })
    $allExpectedTargets = @($allNodes | Where-Object { Test-LabNodeIsExpectedTarget $_ $ProgramById })
    $allExpectedIds = @($allExpectedTargets | ForEach-Object { $_.id })
    $allAdbObserved = @($allNodes | Where-Object { ($_.id -notin $allExpectedIds) -and ($_.outer -contains 'adb') })
    $leftOutTargets = @()
    $expectedTargets = $allExpectedTargets
    $adbObserved = $allAdbObserved
    $nonTargetRequested = @()
    if ($requested.Count) {
        $leftOutTargets = @($allExpectedTargets | Where-Object { $_.id -notin $requested } | ForEach-Object { $_.id })
        $expectedTargets = @($allExpectedTargets | Where-Object { $_.id -in $requested })
        $adbObserved = @($allAdbObserved | Where-Object { $_.id -in $requested })
        $coveredIds = @($expectedTargets | ForEach-Object { $_.id }) + @($adbObserved | ForEach-Object { $_.id })
        $nonTargetRequested = @($requested | Where-Object { ($_ -notin $unknown) -and ($_ -notin $coveredIds) })
    }
    $adbNotes = @{}
    foreach ($n in $adbObserved) {
        $hasTargetProg = @($n.programs | Where-Object { $ProgramById.ContainsKey($_) -and $ProgramById[$_].window -and $ProgramById[$_].window.target -eq $true }).Count -gt 0
        $adbNotes[$n.id] = if (-not $hasTargetProg) {
            'no External control target program in programs.json; observed via adb'
        } else {
            'not marked as an External control target in roles; observed via adb'
        }
    }
    return [pscustomobject]@{
        unknownNodes       = @($unknown)
        expectedTargets    = @($expectedTargets)
        leftOutTargets     = @($leftOutTargets)
        adbObserved        = @($adbObserved)
        adbNotes           = $adbNotes
        nonTargetRequested = @($nonTargetRequested)
        filteredByNodes    = ($requested.Count -gt 0)
    }
}

# Parses `adb devices` output lines into a serial -> state map (device, offline, unauthorized, ..).
function ConvertFrom-LabAdbDevices([string[]]$Lines) {
    $map = @{}
    foreach ($line in @($Lines)) {
        if (-not $line) { continue }
        $t = $line.Trim()
        if (-not $t -or $t.StartsWith('List of devices') -or $t.StartsWith('*')) { continue }
        if ($t -match '^(\S+)\s+(\S+)') {
            $map[$Matches[1]] = $Matches[2]
        }
    }
    return $map
}

# Maps adb-observed nodes to sanitized status records (never exposes private serial values on stdout).
function Get-LabAdbObservedStatus {
    param(
        [object[]]$Nodes = @(),
        $AdbMap = $null,
        [hashtable]$AdbNotes = @{}
    )
    $list = [Collections.Generic.List[object]]::new()
    foreach ($n in @($Nodes)) {
        if (-not $n) { continue }
        $serial = if ($n.PSObject.Properties['adbSerial']) { [string]$n.adbSerial } else { '' }
        $hasSerial = (-not [string]::IsNullOrWhiteSpace($serial)) -and ($serial -notmatch '<')
        $state = if ($null -eq $AdbMap) {
            'adb-missing'
        } elseif (-not $hasSerial) {
            'unconfigured'
        } elseif ($AdbMap.ContainsKey($serial)) {
            if ($AdbMap[$serial] -eq 'device') { 'online' } else { "adb-$($AdbMap[$serial])" }
        } else {
            'not-attached'
        }
        $reason = if ($AdbNotes.ContainsKey($n.id)) { $AdbNotes[$n.id] } else { 'observed via adb' }
        $list.Add([pscustomobject][ordered]@{
            id        = $n.id
            kind      = $n.kind
            state     = $state
            hasSerial = $hasSerial
            reason    = $reason
        })
    }
    return , $list.ToArray()
}
