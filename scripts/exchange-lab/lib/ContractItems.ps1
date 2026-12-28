# The conformance items the exchange lab's scenarios prove, read from the contract catalog (cited by id,
# located by Resolve-LabCatalogRoot). Dot-source after lib\Lab.ps1.
#
# Three contracts number their items in a form a machine can read:
#   DEVICE-EXCHANGE  item headings "**XX [TAG] - title**" in the contract and its satellite documents, and the
#                    "**Items:** XX (title), YY (title)" paragraphs of the satellites
#   REMOTE-CONTROL   the cases of section 4: table rows "| R1 |", "| W1 |" and inline sub-cases "**R1a**"
#   CLIPBOARD-GUARD  item headings "**X [TAG] - title**"
# Every other contract is cited by rule or section ("LIVE-BROADCAST:rule 12"); its id must be known, its
# reference is not resolved.

if (-not (Get-Command Get-FileDoFiles -ErrorAction SilentlyContinue)) {
    . (Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'lib\FileDoCli.ps1')
}

function Get-LabKnownContracts {
    @('DEVICE-EXCHANGE', 'REMOTE-CONTROL', 'CLIPBOARD-GUARD', 'LIVE-BROADCAST', 'ANYWHERE-ACCESS', 'SHARE-SESSION',
      'BROADCAST-RESOURCE', 'DISK-SHARE', 'TEST-LAB', 'TEST-LAB-ANDROID', 'TEST-LAB-WINDOWS', 'TEST-LAB-WEB',
      'APP-COMMANDS', 'SETTINGS-MANAGEMENT', 'LAN-DISCOVERY', 'SOURCE-ACCESS-PIN', 'REMOTE-FOLDER-ACCESS',
      'CLOUD-SOURCES', 'SYSTEM-SHARING', 'EXCHANGE-MARK', 'STREAM-PLAYBACK', 'WINDOWS-UI', 'APP-SETTINGS',
      'INSTALL-TRUST', 'PORT-LEDGER', 'WORKER-IPC', 'SECURE-CONTAINER', 'DIAGNOSTIC-REPORT', 'TASK-FLOW')
}

function Get-LabItemTitle([string]$Text) {
    $t = ($Text -replace '\*\*', '' -replace '`', '').Trim()
    $t = $t.TrimStart('-', ' ').Trim()
    if ($t.Length -gt 90) { $t = $t.Substring(0, 87) + '..' }
    return $t
}

# Returns @{ '<CONTRACT>' = [ordered]@{ '<item>' = @{ Title = ..; File = .. } } }.
function Get-LabContractItems([string]$CatalogRoot) {
    $result = @{}

    # --- DEVICE-EXCHANGE ---
    $dx = [ordered]@{}
    $dxDir = Join-Path $CatalogRoot 'device-exchange'
    # Accepted text only: the contract, its satellites, the accepted RECOMMENDATIONS rounds and the
    # PHONE-AND-WATCH index ("- title - **XX**"); open proposals and the history are not items yet.
    $files = @(Get-FileDoFiles -Path $dxDir -Depth 1 -Name '*.md' | Where-Object {
        $_.name -notmatch '^(PROPOSAL|HISTORY|NOTE-)' -and $_.name -notmatch 'PROMPT'
    } | Sort-Object name)
    foreach ($f in $files) {
        $lines = @(Read-FileDoLines -Path $f.fullPath -Encoding 'utf-8')
        $inItems = $false
        foreach ($line in $lines) {
            $m = [regex]::Match($line, '^(?:\*\*|#{2,4} )([A-Z]{1,2}) \[([^\]]+)\](.*)')
            if ($m.Success) {
                $id = $m.Groups[1].Value
                if (-not $dx.Contains($id)) { $dx[$id] = @{ Title = (Get-LabItemTitle $m.Groups[3].Value); File = $f.name } }
            }
            $b = [regex]::Match($line, '^- (.*) - \*\*([A-Z]{1,2})\*\*\s*$')
            if ($b.Success) {
                $id = $b.Groups[2].Value
                if (-not $dx.Contains($id)) { $dx[$id] = @{ Title = (Get-LabItemTitle $b.Groups[1].Value); File = $f.name } }
            }
            if ($line -match '^\*\*Items:?\*\*') { $inItems = $true }
            elseif ($inItems -and $line.Trim() -eq '') { $inItems = $false }
            if ($inItems) {
                foreach ($im in [regex]::Matches($line, '(?<![A-Za-z])([A-Z]{2}) \(([^)]*)\)?')) {
                    $id = $im.Groups[1].Value
                    if (-not $dx.Contains($id)) { $dx[$id] = @{ Title = (Get-LabItemTitle $im.Groups[2].Value); File = $f.name } }
                }
            }
        }
    }
    $result['DEVICE-EXCHANGE'] = $dx

    # --- REMOTE-CONTROL ---
    $rc = [ordered]@{}
    foreach ($name in 'README.md', 'WINDOW.md') {
        $path = Join-Path $CatalogRoot "remote-control\$name"
        if (-not (Test-FileDoPath -Path $path -PathType Leaf)) { continue }
        foreach ($line in @(Read-FileDoLines -Path $path -Encoding 'utf-8')) {
            $m = [regex]::Match($line, '^\| *([RW][0-9]{1,2}[a-z]?) *\| *(.*?)\|?\s*$')
            if ($m.Success) {
                $id = $m.Groups[1].Value
                if (-not $rc.Contains($id)) { $rc[$id] = @{ Title = (Get-LabItemTitle $m.Groups[2].Value); File = $name } }
                foreach ($sm in [regex]::Matches($line, '\*\*([RW][0-9]{1,2}[a-z])\*\*\s*-?\s*([^.]*)')) {
                    $sid = $sm.Groups[1].Value
                    if (-not $rc.Contains($sid)) { $rc[$sid] = @{ Title = (Get-LabItemTitle $sm.Groups[2].Value); File = $name } }
                }
            }
        }
    }
    $result['REMOTE-CONTROL'] = $rc

    # --- CLIPBOARD-GUARD ---
    $cg = [ordered]@{}
    $path = Join-Path $CatalogRoot 'clipboard-guard\README.md'
    if (Test-FileDoPath -Path $path -PathType Leaf) {
        foreach ($line in @(Read-FileDoLines -Path $path -Encoding 'utf-8')) {
            $m = [regex]::Match($line, '^\*\*([A-Z]{1,2}) \[([^\]]+)\](.*)')
            if ($m.Success -and -not $cg.Contains($m.Groups[1].Value)) { $cg[$m.Groups[1].Value] = @{ Title = (Get-LabItemTitle $m.Groups[3].Value); File = 'README.md' } }
        }
    }
    $result['CLIPBOARD-GUARD'] = $cg
    return $result
}

# A reference "CONTRACT:item" -> @{ Contract; Item; Resolvable }.
function Split-LabProof([string]$Proof) {
    $i = $Proof.IndexOf(':')
    $contract = $Proof.Substring(0, $i)
    $item = $Proof.Substring($i + 1).Trim()
    return @{ Contract = $contract; Item = $item; Resolvable = ($contract -in @('DEVICE-EXCHANGE', 'REMOTE-CONTROL', 'CLIPBOARD-GUARD')) }
}
