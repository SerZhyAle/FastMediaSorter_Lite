<#
.SYNOPSIS
    One universal External control window reader for every program of the exchange lab (REMOTE-CONTROL 0.21/0.22
    cases W16 and W17; WINDOW.md section 3; ticket FMSWIN-0777).

.DESCRIPTION
    Reads the External control window of any program by the stable element ids of WINDOW.md section 3, with NO
    per-program branches. Platform capture sources:

      -Source Windows   live Windows UI Automation (AutomationId + accessibility patterns), or -InputFile <uia.json>
      -Source Android   live Android / Wear OS via `adb` uiautomator dump XML (resource-id), or -InputFile <dump.xml>
      -Source Web       live Chrome DevTools Protocol (`[data-key]` DOM elements), or -InputFile <dom.json>
      -Source Snapshot  re-validates a saved reading JSON (fms-exchange-lab-window-reading/1)

    Role, platform and Google Drive carrier flags come from explicit parameters (-Platform, -NoTarget,
    -NoController, -NoDrive) or by looking up the data row of -Program <id> in programs.json.

    Modes:
      -SelfTest                  offline proof over Windows UIA, Android XML, Wear OS Compose XML, Web DOM,
                                 cross-platform comparison, negative defect cases and the zero-branch guard
      -Source <..> [-Out <f>]    captures, normalizes, validates (W4/W16/W17) and optionally writes JSON
      -Compare <ref,other,..>    compares saved readings across programs (W17), allowing only contract role,
                                 platform and Drive-carrier differences

.NOTES
    Exit codes (CHECK-VERDICT): 0 PASS; 1 FAIL (contract violation or non-contract difference); 2 COULD NOT
    VERIFY (no catalog, missing device/window/endpoint, or tool failure).
    Last line: `Read-ControlWindow: <WORD> (..)`.
#>
[CmdletBinding(DefaultParameterSetName = 'read', PositionalBinding = $false)]
param(
    [Parameter(ParameterSetName = 'self', Mandatory)][switch]$SelfTest,
    [Parameter(ParameterSetName = 'read', Mandatory)][ValidateSet('Windows', 'Android', 'Web', 'Snapshot')][string]$Source,
    [Parameter(ParameterSetName = 'read')][string]$InputFile = '',
    [Parameter(ParameterSetName = 'read')][string]$Program = '',
    [Parameter(ParameterSetName = 'read')][ValidateSet('', 'windows', 'android', 'wear-os', 'browser')][string]$Platform = '',
    [Parameter(ParameterSetName = 'read')][switch]$NoTarget,
    [Parameter(ParameterSetName = 'read')][switch]$NoController,
    [Parameter(ParameterSetName = 'read')][switch]$NoDrive,
    [Parameter(ParameterSetName = 'read')][ValidateSet('auto', 'en', 'ru', 'uk')][string]$Language = 'auto',
    [Parameter(ParameterSetName = 'read')][int]$ProcessId = 0,
    [Parameter(ParameterSetName = 'read')][string]$WindowTitle = '',
    [Parameter(ParameterSetName = 'read')][string]$Serial = '',
    [Parameter(ParameterSetName = 'read')][string]$CdpUrl = 'http://127.0.0.1:9222',
    [Parameter(ParameterSetName = 'read')][string]$UrlMatch = 'external-control',
    [Parameter(ParameterSetName = 'read')][string]$RawOut = '',
    [Parameter(ParameterSetName = 'compare', Mandatory)][string[]]$Compare,
    [string]$CatalogRoot = '',
    [string]$Out = ''
)

$ErrorActionPreference = 'Stop'
$watch = [Diagnostics.Stopwatch]::StartNew()
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $repoRoot 'scripts\lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\Lab.ps1')
. (Join-Path $PSScriptRoot 'lib\ControlWindowReader.ps1')
$me = 'Read-ControlWindow'
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict $me 2 'the reader itself failed' }

$CatalogRoot = Resolve-LabCatalogRoot $CatalogRoot
if (-not $CatalogRoot) { Exit-Verdict $me 2 'no contract catalog: pass -CatalogRoot or set FMS_CONTRACTS_ROOT' }
$contract = Get-ControlWindowContract $CatalogRoot

function Write-Utf8Json([string]$Path, $Obj) {
    $parent = Split-Path -Parent $Path
    if ($parent -and -not (Test-FileDoPath -Path $parent -PathType Container)) { New-FileDoDirectory -Path $parent | Out-Null }
    [void](Write-FileDoText -Path $Path -Text (($Obj | ConvertTo-Json -Depth 16) + "`n") -Replace -Encoding 'utf-8')
}

function Read-WindowsUiaLive([int]$PidFilter, [string]$TitleFilter, $ContractObj) {
    Add-Type -AssemblyName UIAutomationClient
    Add-Type -AssemblyName UIAutomationTypes

    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $knownTitles = @($ContractObj.Keys['name'].en, $ContractObj.Keys['name'].ru, $ContractObj.Keys['name'].uk)
    $children = $root.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)
    $targetWin = $null
    for ($i = 0; $i -lt $children.Count; $i++) {
        $win = $children[$i]
        try {
            $cur = $win.Current
            if ($PidFilter -gt 0 -and $cur.ProcessId -ne $PidFilter) { continue }
            if ($TitleFilter) {
                if ($cur.Name -like "*$TitleFilter*") { $targetWin = $win; break }
            } else {
                $matchedTitle = $false
                foreach ($kt in $knownTitles) {
                    if ($cur.Name -and (Test-WindowWordMatch $cur.Name $kt)) { $matchedTitle = $true; break }
                }
                if ($matchedTitle) { $targetWin = $win; break }
            }
        } catch { continue }
    }
    if ($null -eq $targetWin) {
        return $null
    }

    $winCur = $targetWin.Current
    $winRect = $winCur.BoundingRectangle
    $winInfo = [ordered]@{
        title  = [string]$winCur.Name
        width  = if ([double]::IsInfinity($winRect.Width) -or [double]::IsNaN($winRect.Width)) { 0 } else { [int][Math]::Round($winRect.Width) }
        height = if ([double]::IsInfinity($winRect.Height) -or [double]::IsNaN($winRect.Height)) { 0 } else { [int][Math]::Round($winRect.Height) }
    }

    $elements = [Collections.Generic.List[object]]::new()
    $walker = [System.Windows.Automation.TreeWalker]::RawViewWalker
    $stack = [Collections.Generic.Stack[System.Windows.Automation.AutomationElement]]::new()
    $stack.Push($targetWin)
    $visited = 0
    $maxNodes = 6000

    while ($stack.Count -gt 0 -and $visited -lt $maxNodes) {
        $el = $stack.Pop()
        $visited++
        try {
            $c = $el.Current
            $aid = [string]$c.AutomationId
            $role = if ($c.ControlType) { ($c.ControlType.ProgrammaticName -replace '^ControlType\.', '') } else { '' }
            if ($role -eq 'TitleBar') { continue }
            if ($aid -or $role -eq 'Button') {
                $checked = $null
                $selected = $null
                $expanded = $null
                $val = $null
                $pat = $null
                if ($el.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern, [ref]$pat)) {
                    $ts = $pat.Current.ToggleState
                    $checked = if ($ts -eq [System.Windows.Automation.ToggleState]::On) { $true } elseif ($ts -eq [System.Windows.Automation.ToggleState]::Off) { $false } else { 'mixed' }
                }
                if ($el.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$pat)) {
                    $selected = [bool]$pat.Current.IsSelected
                }
                if ($el.TryGetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern, [ref]$pat)) {
                    $es = $pat.Current.ExpandCollapseState
                    $expanded = ($es -eq [System.Windows.Automation.ExpandCollapseState]::Expanded)
                }
                if ($el.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$pat)) {
                    $val = [string]$pat.Current.Value
                } elseif ($el.TryGetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern, [ref]$pat)) {
                    $val = [string]$pat.Current.Value
                }
                $r = $c.BoundingRectangle
                $b = if ([double]::IsInfinity($r.Width) -or [double]::IsNaN($r.Width)) { $null } else {
                    [ordered]@{ x = [int][Math]::Round($r.X); y = [int][Math]::Round($r.Y); width = [int][Math]::Round($r.Width); height = [int][Math]::Round($r.Height) }
                }
                $elements.Add([pscustomobject]@{
                    rawId          = $aid
                    text           = [string]$c.Name
                    accessibleName = [string]$c.Name
                    role           = $role
                    enabled        = [bool]$c.IsEnabled
                    checked        = $checked
                    selected       = $selected
                    expanded       = $expanded
                    value          = $val
                    visible        = (-not [bool]$c.IsOffscreen)
                    bounds         = $b
                })
            }

            $kids = [Collections.Generic.List[System.Windows.Automation.AutomationElement]]::new()
            $child = $walker.GetFirstChild($el)
            while ($null -ne $child) {
                $kids.Add($child)
                $child = $walker.GetNextSibling($child)
            }
            for ($k = $kids.Count - 1; $k -ge 0; $k--) { $stack.Push($kids[$k]) }
        } catch { continue }
    }

    return [pscustomobject]@{ source = 'windows'; window = $winInfo; elements = $elements.ToArray() }
}

function Read-AndroidAdbLive([string]$DeviceSerial) {
    $adb = Get-Command adb -ErrorAction SilentlyContinue
    if (-not $adb) { return $null }
    $baseArgs = if ($DeviceSerial) { @('-s', $DeviceSerial) } else { @() }
    $remoteFile = '/data/local/tmp/fms_ec_window_dump.xml'
    $dumpArgs = $baseArgs + @('shell', 'uiautomator', 'dump', $remoteFile)
    $null = & $adb.Source @dumpArgs 2>&1
    if ($LASTEXITCODE -ne 0) { return $null }
    try {
        $catArgs = $baseArgs + @('exec-out', 'cat', $remoteFile)
        $xml = (& $adb.Source @catArgs 2>&1) -join "`n"
        if ($LASTEXITCODE -ne 0 -or -not $xml.Contains('<hierarchy')) { return $null }
        return ConvertFrom-AndroidUiDumpXml $xml
    } finally {
        $rmArgs = $baseArgs + @('shell', 'rm', '-f', $remoteFile)
        $null = & $adb.Source @rmArgs 2>&1
    }
}

function Read-WebCdpLive([string]$Endpoint, [string]$PageMatch) {
    $listUrl = $Endpoint.TrimEnd('/') + '/json/list'
    $targets = Invoke-RestMethod -Uri $listUrl -TimeoutSec 5
    $page = @($targets | Where-Object { $_.type -eq 'page' -and $_.webSocketDebuggerUrl -and (-not $PageMatch -or $_.url -like "*$PageMatch*") }) | Select-Object -First 1
    if (-not $page) {
        $page = @($targets | Where-Object { $_.type -eq 'page' -and $_.webSocketDebuggerUrl }) | Select-Object -First 1
    }
    if (-not $page) { return $null }

    $js = @'
(() => {
  const out = [];
  const nodes = document.querySelectorAll('[data-key], button');
  for (const el of nodes) {
    const dk = el.getAttribute('data-key') || '';
    if (!dk && el.tagName !== 'BUTTON') continue;
    const rect = el.getBoundingClientRect();
    const cs = window.getComputedStyle(el);
    const visible = cs.display !== 'none' && cs.visibility !== 'hidden' && (rect.width > 0 || rect.height > 0);
    const ariaLabel = el.getAttribute('aria-label') || '';
    const txt = (el.innerText || el.textContent || '').trim();
    const ariaChecked = el.getAttribute('aria-checked');
    const checked = typeof el.checked === 'boolean' && (el.type === 'checkbox' || el.type === 'radio')
      ? el.checked
      : (ariaChecked === 'true' ? true : (ariaChecked === 'false' ? false : (ariaChecked === 'mixed' ? 'mixed' : null)));
    const ariaSel = el.getAttribute('aria-selected');
    const ariaPressed = el.getAttribute('aria-pressed');
    const selected = typeof el.selected === 'boolean'
      ? el.selected
      : (ariaSel === 'true' || ariaPressed === 'true' ? true : (ariaSel === 'false' || ariaPressed === 'false' ? false : null));
    const ariaExp = el.getAttribute('aria-expanded');
    const expanded = ariaExp === 'true' ? true : (ariaExp === 'false' ? false : (el.tagName === 'DETAILS' ? !!el.open : null));
    const enabled = !el.disabled && el.getAttribute('aria-disabled') !== 'true';
    const val = ('value' in el && (el.tagName === 'INPUT' || el.tagName === 'SELECT' || el.tagName === 'TEXTAREA')) ? String(el.value) : null;
    out.push({
      rawId: dk,
      text: txt,
      accessibleName: ariaLabel || txt,
      role: el.getAttribute('role') || el.tagName.toLowerCase(),
      enabled,
      checked,
      selected,
      expanded,
      value: val,
      visible,
      bounds: { x: Math.round(rect.x), y: Math.round(rect.y), width: Math.round(rect.width), height: Math.round(rect.height) }
    });
  }
  return {
    source: 'web',
    window: { title: document.title || '', width: window.innerWidth, height: window.innerHeight },
    elements: out
  };
})()
'@

    $ws = [System.Net.WebSockets.ClientWebSocket]::new()
    $cts = [System.Threading.CancellationTokenSource]::new(8000)
    try {
        $ws.ConnectAsync([Uri]$page.webSocketDebuggerUrl, $cts.Token).GetAwaiter().GetResult()
        $req = ([ordered]@{ id = 1; method = 'Runtime.evaluate'; params = [ordered]@{ expression = $js; returnByValue = $true } } | ConvertTo-Json -Depth 6 -Compress)
        $bytes = [Text.Encoding]::UTF8.GetBytes($req)
        $ws.SendAsync([ArraySegment[byte]]::new($bytes), [System.Net.WebSockets.WebSocketMessageType]::Text, $true, $cts.Token).GetAwaiter().GetResult()

        $ms = [IO.MemoryStream]::new()
        $buf = New-Object byte[] 65536
        do {
            $res = $ws.ReceiveAsync([ArraySegment[byte]]::new($buf), $cts.Token).GetAwaiter().GetResult()
            if ($res.Count -gt 0) { $ms.Write($buf, 0, $res.Count) }
        } while (-not $res.EndOfMessage)
        $respText = [Text.Encoding]::UTF8.GetString($ms.ToArray())
        $resp = $respText | ConvertFrom-Json -Depth 32
        if ($resp.result -and $resp.result.result -and $resp.result.result.value) {
            return ConvertFrom-RawCaptureObject $resp.result.result.value 'web'
        }
        return $null
    } finally {
        $cts.Dispose()
        $ws.Dispose()
    }
}

# --- SelfTest ---
if ($SelfTest) {
    Write-Subject $me "offline self-test over WINDOW.md $($contract.Version) (Windows UIA, Android XML, Wear OS XML, Web DOM, W16/W17 checks, zero-program-branch guard)"
    $failures = [Collections.Generic.List[string]]::new()
    function Assert-True([bool]$Cond, [string]$Msg) { if (-not $Cond) { $failures.Add($Msg) } }

    # 1. Zero per-program branch guard: neither the reader script nor its library mentions any program id from programs.json
    $progs = @((Read-LabJson (Join-Path $PSScriptRoot 'programs.json')).Data.programs | Where-Object { $_.window } | ForEach-Object { $_.id })
    $readerFiles = @((Join-Path $PSScriptRoot 'Read-ControlWindow.ps1'), (Join-Path $PSScriptRoot 'lib\ControlWindowReader.ps1'))
    foreach ($rf in $readerFiles) {
        $rawCode = Read-FileDoText -Path $rf -Encoding 'utf-8'
        foreach ($pidName in $progs) {
            if ($rawCode -match [regex]::Escape($pidName)) {
                $failures.Add("zero-branch guard failed: $([IO.Path]::GetFileName($rf)) mentions program id '$pidName'")
            }
        }
    }

    # 2. UIA assembly load check on Windows
    Add-Type -AssemblyName UIAutomationClient
    Add-Type -AssemblyName UIAutomationTypes
    Assert-True ($null -ne [System.Windows.Automation.AutomationElement]::RootElement) 'UIAutomationClient RootElement unavailable'

    # 3. Separator equivalence and prefix stripping tests (WINDOW.md section 3)
    $id1 = ConvertTo-ContractElementId 'cell.device-volume-set.ask' $contract
    $id2 = ConvertTo-ContractElementId 'com.example.app:id/cell_device_volume_set_ask' $contract
    Assert-True ($null -ne $id1 -and $null -ne $id2 -and $id1.Id -eq $id2.Id -and $id1.Id -eq 'cell.device-volume-set.ask') 'cell id normalization mismatch across platforms'

    $id3 = ConvertTo-ContractElementId 'cell.class-device-power.none' $contract
    $id4 = ConvertTo-ContractElementId 'com.example.app:id/cell_class_device_power_none' $contract
    Assert-True ($null -ne $id3 -and $null -ne $id4 -and $id3.Id -eq $id4.Id -and $id3.Id -eq 'cell.class-device-power.none') 'class cell id normalization mismatch'

    $id5 = ConvertTo-ContractElementId 'do.device-media-control.next' $contract
    $id6 = ConvertTo-ContractElementId 'com.example.app:id/do_device_media_control_next' $contract
    Assert-True ($null -ne $id5 -and $null -ne $id6 -and $id5.Id -eq $id6.Id -and $id5.Id -eq 'do.device-media-control.next') 'do.<verb>.<value> normalization mismatch'

    $id7 = ConvertTo-ContractElementId 'arg.device-shutdown.delay-seconds' $contract
    $id8 = ConvertTo-ContractElementId 'com.example.app:id/arg_device_shutdown_delay_seconds' $contract
    Assert-True ($null -ne $id7 -and $null -ne $id8 -and $id7.Id -eq $id8.Id -and $id7.Id -eq 'arg.device-shutdown.delay-seconds') 'arg.<verb>.delay-seconds normalization mismatch'

    $id9 = ConvertTo-ContractElementId 'file:IMG_001.jpg' $contract
    Assert-True ($null -eq $id9) 'non-contract data-key was not ignored'

    # 4. Positive Windows UIA T3 reading (dual-role, Drive-capable)
    $winT3Cap = ConvertFrom-RawCaptureObject ([pscustomobject]@{
        source   = 'windows'
        window   = [pscustomobject]@{ title = 'External control'; width = 720; height = 600 }
        elements = @(
            @{ rawId = 'name'; text = 'External control'; role = 'Text' },
            @{ rawId = 'close'; text = 'Close'; role = 'Button' },
            @{ rawId = 'view-control'; text = 'Control others'; role = 'TabItem'; selected = $false },
            @{ rawId = 'view-this'; text = 'Who controls this one'; role = 'TabItem'; selected = $true },
            @{ rawId = 't1'; text = 'This device'; role = 'Group' },
            @{ rawId = 'switch'; text = 'Listen to commands from my other devices'; role = 'CheckBox'; checked = $true },
            @{ rawId = 'state-ready'; text = 'On. The devices you allow can send commands now.'; role = 'Text' },
            @{ rawId = 't3'; text = 'Who can control this device'; role = 'Group' },
            @{ rawId = 't3-for'; text = 'Set up for'; role = 'Text' },
            @{ rawId = 'all-devices'; text = 'All devices (2)'; role = 'ListItem'; selected = $false },
            @{ rawId = 'device.1'; text = 'Phone'; role = 'ListItem'; selected = $true },
            @{ rawId = 'bulk-none'; text = 'Deny everything'; role = 'Button' },
            @{ rawId = 'bulk-safe'; text = 'Safe only'; role = 'Button' },
            @{ rawId = 'bulk-ask'; text = 'Ask about everything'; role = 'Button' },
            @{ rawId = 'bulk-always'; text = 'Allow everything'; role = 'Button' },
            @{ rawId = 'bulk-copy'; text = 'Same for all devices'; role = 'Button' },
            @{ rawId = 'col-command'; text = 'Command'; role = 'HeaderItem' },
            @{ rawId = 'col-none'; text = 'Never'; role = 'HeaderItem' },
            @{ rawId = 'col-ask'; text = 'Ask'; role = 'HeaderItem' },
            @{ rawId = 'col-always'; text = 'Always'; role = 'HeaderItem' },
            @{ rawId = 'row.row-basics'; text = 'See that this program is on and what it can do'; role = 'DataItem' },
            @{ rawId = 'cell.row-basics.always'; text = ''; accessibleName = 'See that this program is on and what it can do: Always allow'; role = 'RadioButton'; selected = $true },
            @{ rawId = 'row.device-volume-set'; text = 'Change volume'; role = 'DataItem' },
            @{ rawId = 'cell.device-volume-set.ask'; text = ''; accessibleName = 'Change volume: Ask each time'; role = 'RadioButton'; selected = $true },
            @{ rawId = 'cell.class-device-power.none'; text = ''; accessibleName = 'Power: No access'; role = 'RadioButton'; selected = $true },
            @{ rawId = 't4'; text = 'Commands this program accepts'; role = 'Group'; expanded = $false },
            @{ rawId = 't5'; text = 'Recent requests'; role = 'Group' },
            @{ rawId = 't5-empty'; text = 'No requests yet.'; role = 'Text' },
            @{ rawId = 'open-log'; text = 'Open the full log'; role = 'Button' }
        )
    }) 'windows'
    $winT3 = New-ControlWindowReading -Capture $winT3Cap -Contract $contract -RoleProfile ([pscustomobject]@{ platform = 'windows'; target = $true; controller = $true; drive = $true })
    Assert-True $winT3.checks.ok ("Windows T3 positive failed: $($winT3.checks.problems -join '; ')")
    Assert-True ($winT3.detectedLanguage -eq 'en') "Windows T3 language detection failed: $($winT3.detectedLanguage)"
    Assert-True ($winT3.t3.rows.Count -eq 2) "Windows T3 row count expected 2, got $($winT3.t3.rows.Count)"

    # 5. Positive Android XML T3 reading (dual-role, non-Drive, prefixed underscored resource-ids)
    $androidXml = @'
<?xml version="1.0" encoding="UTF-8"?>
<hierarchy rotation="0">
  <node resource-id="com.example.app:id/name" text="External control" class="android.widget.TextView" enabled="true" bounds="[0,0][1080,120]" />
  <node resource-id="com.example.app:id/view_control" text="Control others" class="android.widget.Button" enabled="true" selected="false" bounds="[0,120][540,220]" />
  <node resource-id="com.example.app:id/view_this" text="Who controls this one" class="android.widget.Button" enabled="true" selected="true" bounds="[540,120][1080,220]" />
  <node resource-id="com.example.app:id/t1" text="This device" class="android.widget.TextView" enabled="true" bounds="[0,220][1080,280]" />
  <node resource-id="com.example.app:id/switch" text="Listen to commands from my other devices" class="android.widget.Switch" enabled="true" checkable="true" checked="true" bounds="[0,280][1080,360]" />
  <node resource-id="com.example.app:id/state_ready" text="On. The devices you allow can send commands now." class="android.widget.TextView" enabled="true" bounds="[0,360][1080,420]" />
  <node resource-id="com.example.app:id/t3" text="Who can control this device" class="android.widget.TextView" enabled="true" bounds="[0,420][1080,480]" />
  <node resource-id="com.example.app:id/t3_for" text="Set up for" class="android.widget.TextView" enabled="true" bounds="[0,480][1080,520]" />
  <node resource-id="com.example.app:id/all_devices" text="All devices (3)" class="android.widget.TextView" enabled="true" bounds="[0,520][1080,580]" />
  <node resource-id="com.example.app:id/device_1" text="Home PC" class="android.widget.TextView" enabled="true" selected="true" bounds="[0,580][1080,640]" />
  <node resource-id="com.example.app:id/bulk_none" text="Deny everything" class="android.widget.Button" enabled="true" bounds="[0,640][270,740]" />
  <node resource-id="com.example.app:id/bulk_safe" text="Safe only" class="android.widget.Button" enabled="true" bounds="[270,640][540,740]" />
  <node resource-id="com.example.app:id/bulk_ask" text="Ask about everything" class="android.widget.Button" enabled="true" bounds="[540,640][810,740]" />
  <node resource-id="com.example.app:id/bulk_always" text="Allow everything" class="android.widget.Button" enabled="true" bounds="[810,640][1080,740]" />
  <node resource-id="com.example.app:id/col_command" text="Command" class="android.widget.TextView" enabled="true" bounds="[0,740][540,800]" />
  <node resource-id="com.example.app:id/col_none" text="Never" class="android.widget.TextView" enabled="true" bounds="[540,740][720,800]" />
  <node resource-id="com.example.app:id/col_ask" text="Ask" class="android.widget.TextView" enabled="true" bounds="[720,740][900,800]" />
  <node resource-id="com.example.app:id/col_always" text="Always" class="android.widget.TextView" enabled="true" bounds="[900,740][1080,800]" />
  <node resource-id="com.example.app:id/row_device_volume_set" text="Volume" class="android.widget.TextView" enabled="true" bounds="[0,800][540,900]" />
  <node resource-id="com.example.app:id/cell_device_volume_set_ask" text="" content-desc="Volume: Ask each time" class="android.widget.RadioButton" enabled="true" checkable="true" checked="true" bounds="[720,800][900,900]" />
  <node resource-id="com.example.app:id/t4" text="Commands this program accepts" class="android.widget.TextView" enabled="true" bounds="[0,900][1080,960]" />
  <node resource-id="com.example.app:id/t5" text="Recent requests" class="android.widget.TextView" enabled="true" bounds="[0,960][1080,1020]" />
  <node resource-id="com.example.app:id/t5_empty" text="No requests yet." class="android.widget.TextView" enabled="true" bounds="[0,1020][1080,1080]" />
</hierarchy>
'@
    $andT3Cap = ConvertFrom-AndroidUiDumpXml $androidXml
    $andT3 = New-ControlWindowReading -Capture $andT3Cap -Contract $contract -RoleProfile ([pscustomobject]@{ platform = 'android'; target = $true; controller = $true; drive = $false })
    Assert-True $andT3.checks.ok ("Android T3 positive failed: $($andT3.checks.problems -join '; ')")

    # 6. Positive Wear OS Compose XML T3 reading (no col-* headers, bare testTags)
    $wearXml = @'
<?xml version="1.0" encoding="UTF-8"?>
<hierarchy rotation="0">
  <node resource-id="name" text="External control" class="android.widget.TextView" enabled="true" bounds="[0,0][450,60]" />
  <node resource-id="view-control" text="Control others" class="android.widget.Button" enabled="true" selected="false" bounds="[0,60][225,110]" />
  <node resource-id="view-this" text="Who controls this one" class="android.widget.Button" enabled="true" selected="true" bounds="[225,60][450,110]" />
  <node resource-id="t1" text="This device" class="android.widget.TextView" enabled="true" bounds="[0,110][450,150]" />
  <node resource-id="switch" text="Listen to commands from my other devices" class="android.widget.Switch" enabled="true" checkable="true" checked="true" bounds="[0,150][450,210]" />
  <node resource-id="state-ready" text="On. The devices you allow can send commands now." class="android.widget.TextView" enabled="true" bounds="[0,210][450,260]" />
  <node resource-id="t3" text="Who can control this device" class="android.widget.TextView" enabled="true" bounds="[0,260][450,300]" />
  <node resource-id="t3-for" text="Set up for" class="android.widget.TextView" enabled="true" bounds="[0,300][450,340]" />
  <node resource-id="all-devices" text="All devices (1)" class="android.widget.TextView" enabled="true" bounds="[0,340][450,380]" />
  <node resource-id="bulk-none" text="Deny everything" class="android.widget.Button" enabled="true" bounds="[0,380][450,420]" />
  <node resource-id="bulk-safe" text="Safe only" class="android.widget.Button" enabled="true" bounds="[0,420][450,460]" />
  <node resource-id="bulk-ask" text="Ask about everything" class="android.widget.Button" enabled="true" bounds="[0,460][450,500]" />
  <node resource-id="bulk-always" text="Allow everything" class="android.widget.Button" enabled="true" bounds="[0,500][450,540]" />
  <node resource-id="t4" text="Commands this program accepts" class="android.widget.TextView" enabled="true" bounds="[0,540][450,580]" />
  <node resource-id="t5" text="Recent requests" class="android.widget.TextView" enabled="true" bounds="[0,580][450,620]" />
  <node resource-id="t5-empty" text="No requests yet." class="android.widget.TextView" enabled="true" bounds="[0,620][450,660]" />
</hierarchy>
'@
    $wearT3Cap = ConvertFrom-AndroidUiDumpXml $wearXml
    $wearT3 = New-ControlWindowReading -Capture $wearT3Cap -Contract $contract -RoleProfile ([pscustomobject]@{ platform = 'wear-os'; target = $true; controller = $true; drive = $false })
    Assert-True $wearT3.checks.ok ("Wear OS T3 positive failed: $($wearT3.checks.problems -join '; ')")

    # 7. Cross-platform T3 comparison (Windows vs Android + Wear OS -> PASS)
    $cmpT3 = Compare-ControlWindowReadings -Reference $winT3 -Others @($andT3, $wearT3) -Contract $contract
    Assert-True $cmpT3.ok ("Cross-platform T3 comparison failed: $(($cmpT3.pairs | ForEach-Object { $_.differences }) -join '; ')")

    # 8. Positive Web DOM C2 reading (controller-only, Drive-capable, no view tabs)
    $webC2Cap = ConvertFrom-RawCaptureObject ([pscustomobject]@{
        source   = 'web'
        window   = [pscustomobject]@{ title = 'External control'; width = 960; height = 700 }
        elements = @(
            @{ rawId = 'name'; text = 'External control'; role = 'h1' },
            @{ rawId = 'c1'; text = 'Devices you can control'; role = 'h2' },
            @{ rawId = 'device.1'; text = 'Work PC'; role = 'option'; selected = $true },
            @{ rawId = 'c2'; text = 'Commands'; role = 'h2' },
            @{ rawId = 'g-sound'; text = 'Sound'; role = 'h3' },
            @{ rawId = 'do.device-media-control.previous'; text = 'Previous'; role = 'button' },
            @{ rawId = 'do.device-media-control.next'; text = 'Next'; role = 'button' },
            @{ rawId = 'do.device-volume-set'; text = 'Volume'; role = 'slider' },
            @{ rawId = 'g-power'; text = 'Power'; role = 'h3' },
            @{ rawId = 'do.device-lock'; text = 'Lock'; role = 'button' },
            @{ rawId = 'g-find'; text = 'Find and notify'; role = 'h3' },
            @{ rawId = 'do.device-notify'; text = 'Show a message..'; role = 'button' },
            @{ rawId = 'arg.device-notify.text'; text = 'Text'; role = 'textbox' },
            @{ rawId = 'send'; text = 'Send'; role = 'button' },
            @{ rawId = 'answer.device-notify'; text = 'done'; role = 'status' },
            @{ rawId = 'not-allowed-there'; text = 'Not allowed on that device: 1'; role = 'details' },
            @{ rawId = 'c3'; text = 'Sent commands'; role = 'h2' },
            @{ rawId = 'c3-empty'; text = 'No commands sent yet.'; role = 'p' }
        )
    }) 'web'
    $webC2 = New-ControlWindowReading -Capture $webC2Cap -Contract $contract -RoleProfile ([pscustomobject]@{ platform = 'browser'; target = $false; controller = $true; drive = $true })
    Assert-True $webC2.checks.ok ("Web C2 positive failed: $($webC2.checks.problems -join '; ')")

    # 9. Positive Android C2 reading (dual-role, non-Drive, underscored resource-ids) + compare against Web C2
    $andC2Xml = @'
<?xml version="1.0" encoding="UTF-8"?>
<hierarchy rotation="0">
  <node resource-id="com.example.app:id/name" text="External control" class="android.widget.TextView" enabled="true" bounds="[0,0][1080,100]" />
  <node resource-id="com.example.app:id/view_control" text="Control others" class="android.widget.Button" enabled="true" selected="true" bounds="[0,100][540,180]" />
  <node resource-id="com.example.app:id/view_this" text="Who controls this one" class="android.widget.Button" enabled="true" selected="false" bounds="[540,100][1080,180]" />
  <node resource-id="com.example.app:id/c1" text="Devices you can control" class="android.widget.TextView" enabled="true" bounds="[0,180][1080,240]" />
  <node resource-id="com.example.app:id/device_1" text="Work PC" class="android.widget.TextView" enabled="true" selected="true" bounds="[0,240][1080,320]" />
  <node resource-id="com.example.app:id/c2" text="Commands" class="android.widget.TextView" enabled="true" bounds="[0,320][1080,380]" />
  <node resource-id="com.example.app:id/g_sound" text="Sound" class="android.widget.TextView" enabled="true" bounds="[0,380][1080,440]" />
  <node resource-id="com.example.app:id/do_device_media_control_next" text="Next" class="android.widget.Button" enabled="true" bounds="[0,440][360,540]" />
  <node resource-id="com.example.app:id/g_power" text="Power" class="android.widget.TextView" enabled="true" bounds="[0,540][1080,600]" />
  <node resource-id="com.example.app:id/do_device_lock" text="Lock" class="android.widget.Button" enabled="true" bounds="[0,600][360,700]" />
  <node resource-id="com.example.app:id/g_find" text="Find and notify" class="android.widget.TextView" enabled="true" bounds="[0,700][1080,760]" />
  <node resource-id="com.example.app:id/do_device_notify" text="Show a message.." class="android.widget.Button" enabled="true" bounds="[0,760][540,860]" />
  <node resource-id="com.example.app:id/arg_device_notify_text" text="Text" class="android.widget.EditText" enabled="true" bounds="[0,860][1080,960]" />
  <node resource-id="com.example.app:id/c3" text="Sent commands" class="android.widget.TextView" enabled="true" bounds="[0,960][1080,1020]" />
  <node resource-id="com.example.app:id/c3_empty" text="No commands sent yet." class="android.widget.TextView" enabled="true" bounds="[0,1020][1080,1080]" />
</hierarchy>
'@
    $andC2 = New-ControlWindowReading -Capture (ConvertFrom-AndroidUiDumpXml $andC2Xml) -Contract $contract -RoleProfile ([pscustomobject]@{ platform = 'android'; target = $true; controller = $true; drive = $false })
    Assert-True $andC2.checks.ok ("Android C2 positive failed: $($andC2.checks.problems -join '; ')")
    $cmpC2 = Compare-ControlWindowReadings -Reference $webC2 -Others @($andC2) -Contract $contract
    Assert-True $cmpC2.ok ("Web vs Android C2 comparison failed: $(($cmpC2.pairs | ForEach-Object { $_.differences }) -join '; ')")

    # 10. Negative tests: every defect class must be caught
    $badCap = ConvertFrom-RawCaptureObject ([pscustomobject]@{
        source   = 'windows'
        window   = [pscustomobject]@{ title = 'External control'; width = 720; height = 600 }
        elements = @(
            @{ rawId = 'name'; text = 'External control'; role = 'Text' },
            @{ rawId = 'close'; text = 'Close'; role = 'Button' },
            @{ rawId = 'save-btn'; text = 'Save'; role = 'Button' },
            @{ rawId = 'view-control'; text = 'Control others'; role = 'TabItem'; selected = $false },
            @{ rawId = 'view-this'; text = 'Who controls this one'; role = 'TabItem'; selected = $true },
            @{ rawId = 't3'; text = 'Who can control this device'; role = 'Group' },
            @{ rawId = 't1'; text = 'This device'; role = 'Group' },
            @{ rawId = 'switch'; text = 'Listen to commands from my other devices'; role = 'CheckBox' },
            @{ rawId = 'state-no-channel'; text = 'No exchange server or Google Drive is connected for commands.'; role = 'Text' },
            @{ rawId = 'bulk-safe'; text = 'Safe commands only'; role = 'Button' },
            @{ rawId = 'bulk-safe'; text = 'Safe only'; role = 'Button' },
            @{ rawId = 'arg.device-notify.text'; text = '--text'; role = 'Text' },
            @{ rawId = 't4'; text = 'Commands this program accepts'; role = 'Group' },
            @{ rawId = 't5'; text = 'Recent requests'; role = 'Group' }
        )
    }) 'windows'
    $bad = New-ControlWindowReading -Capture $badCap -Contract $contract -RoleProfile ([pscustomobject]@{ platform = 'windows'; target = $true; controller = $true; drive = $false })
    Assert-True (-not $bad.checks.ok) 'negative case unexpectedly passed'
    Assert-True (-not $bad.checks.sectionOrderOk) 'negative case missed out-of-order sections (t3 before t1)'
    Assert-True (@($bad.checks.duplicates) -contains 'bulk-safe') 'negative case missed duplicate bulk-safe'
    Assert-True (@($bad.checks.wordMismatches | Where-Object { $_ -like 'bulk-safe:*' }).Count -gt 0) 'negative case missed wrong bulk-safe wording'
    Assert-True (@($bad.checks.wordMismatches | Where-Object { $_ -like 'arg.device-notify.text:*' }).Count -gt 0) 'negative case missed raw --text option flag'
    Assert-True (@($bad.checks.driveProblems).Count -gt 0) 'negative case missed Drive-only key on non-Drive program'
    Assert-True (@($bad.checks.forbiddenButtons).Count -gt 0) 'negative case missed forbidden Save button'

    $badCmp = Compare-ControlWindowReadings -Reference $winT3 -Others @($bad) -Contract $contract
    Assert-True (-not $badCmp.ok) 'negative comparison unexpectedly passed'

    # 11. Russian and Ukrainian language auto-detection + apostrophe normalization
    $ukCap = ConvertFrom-RawCaptureObject ([pscustomobject]@{
        source   = 'web'
        window   = [pscustomobject]@{ title = $contract.Keys['name'].uk; width = 960; height = 700 }
        elements = @(
            @{ rawId = 'name'; text = $contract.Keys['name'].uk; role = 'h1' },
            @{ rawId = 'c1'; text = $contract.Keys['c1'].uk; role = 'h2' },
            @{ rawId = 'c1-empty'; text = $contract.Keys['c1-empty'].uk; role = 'p' },
            @{ rawId = 'c3'; text = $contract.Keys['c3'].uk; role = 'h2' },
            @{ rawId = 'c3-empty'; text = $contract.Keys['c3-empty'].uk; role = 'p' }
        )
    }) 'web'
    $ukRead = New-ControlWindowReading -Capture $ukCap -Contract $contract -RoleProfile ([pscustomobject]@{ platform = 'browser'; target = $false; controller = $true; drive = $true })
    Assert-True ($ukRead.detectedLanguage -eq 'uk' -and $ukRead.checks.ok) ("Ukrainian reading failed: lang=$($ukRead.detectedLanguage); $($ukRead.checks.problems -join '; ')")

    $ruCap = ConvertFrom-RawCaptureObject ([pscustomobject]@{
        source   = 'windows'
        window   = [pscustomobject]@{ title = $contract.Keys['name'].ru; width = 720; height = 600 }
        elements = @(
            @{ rawId = 'name'; text = $contract.Keys['name'].ru; role = 'Text' },
            @{ rawId = 'close'; text = $contract.Keys['close'].ru; role = 'Button' },
            @{ rawId = 'view-control'; text = $contract.Keys['view-control'].ru; role = 'TabItem'; selected = $false },
            @{ rawId = 'view-this'; text = $contract.Keys['view-this'].ru; role = 'TabItem'; selected = $true },
            @{ rawId = 't1'; text = $contract.Keys['t1'].ru; role = 'Group' },
            @{ rawId = 'switch'; text = $contract.Keys['switch'].ru; role = 'CheckBox'; checked = $false },
            @{ rawId = 'state-off'; text = $contract.Keys['state-off'].ru; role = 'Text' },
            @{ rawId = 't3'; text = $contract.Keys['t3'].ru; role = 'Group' },
            @{ rawId = 't3-off'; text = $contract.Keys['t3-off'].ru; role = 'Text' },
            @{ rawId = 't4'; text = $contract.Keys['t4'].ru; role = 'Group' },
            @{ rawId = 't5'; text = $contract.Keys['t5'].ru; role = 'Group' },
            @{ rawId = 't5-empty'; text = $contract.Keys['t5-empty'].ru; role = 'Text' }
        )
    }) 'windows'
    $ruRead = New-ControlWindowReading -Capture $ruCap -Contract $contract -RoleProfile ([pscustomobject]@{ platform = 'windows'; target = $true; controller = $true; drive = $true })
    Assert-True ($ruRead.detectedLanguage -eq 'ru' -and $ruRead.checks.ok) ("Russian reading failed: lang=$($ruRead.detectedLanguage); $($ruRead.checks.problems -join '; ')")

    $ms = [int]$watch.Elapsed.TotalMilliseconds
    if ($failures.Count -gt 0) {
        foreach ($f in $failures) { Write-Host "  FAIL: $f" }
        Exit-Verdict $me 1 "$($failures.Count) self-test failure(s); $ms ms"
    }
    Exit-Verdict $me 0 "WINDOW.md $($contract.Version), 4 platforms, 3 languages (en/ru/uk), 7 negative defect checks + zero-branch guard passed; $ms ms"
}

# --- Compare mode ---
if ($PSCmdlet.ParameterSetName -eq 'compare') {
    $paths = @($Compare | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
    if ($paths.Count -lt 2) { Exit-Verdict $me 2 '-Compare needs at least two reading JSON files (reference,other,..)' }
    Write-Subject $me "comparing $($paths.Count) readings against WINDOW.md $($contract.Version)"
    $readings = [Collections.Generic.List[object]]::new()
    foreach ($p in $paths) {
        if (-not (Test-FileDoPath -Path $p -PathType Leaf)) { Exit-Verdict $me 2 "reading file not found: $p" }
        $readings.Add((Read-LabJson $p).Data)
    }
    $ref = $readings[0]
    $others = @($readings | Select-Object -Skip 1)
    $cmp = Compare-ControlWindowReadings -Reference $ref -Others $others -Contract $contract
    if ($Out) { Write-Utf8Json $Out $cmp }
    $diffTotal = 0
    foreach ($pair in $cmp.pairs) {
        if ($pair.ok) {
            Write-Host "  OK    $($pair.reference) == $($pair.other)"
        } else {
            Write-Host "  DIFF  $($pair.reference) != $($pair.other) ($($pair.differences.Count) difference(s))"
            foreach ($d in $pair.differences) { Write-Host "        - $d" }
            $diffTotal += $pair.differences.Count
        }
    }
    $ms = [int]$watch.Elapsed.TotalMilliseconds
    if (-not $cmp.ok) { Exit-Verdict $me 1 "$diffTotal difference(s) across $($cmp.pairs.Count) pair(s); $ms ms" }
    Exit-Verdict $me 0 "$($cmp.pairs.Count) pair(s) match WINDOW.md $($contract.Version); $ms ms"
}

# --- Read mode ---
$roleProfile = [pscustomobject]@{
    platform   = if ($Platform) { $Platform } else { switch ($Source) { 'Windows' { 'windows' } 'Android' { 'android' } 'Web' { 'browser' } default { 'windows' } } }
    target     = (-not $NoTarget)
    controller = (-not $NoController)
    drive      = (-not $NoDrive)
}
if ($Program) {
    $progRow = @((Read-LabJson (Join-Path $PSScriptRoot 'programs.json')).Data.programs | Where-Object { $_.id -eq $Program }) | Select-Object -First 1
    if (-not $progRow -or -not $progRow.window) {
        Exit-Verdict $me 2 "programs.json has no window entry for '$Program'"
    }
    $roleProfile = [pscustomobject]@{
        platform   = if ($Platform) { $Platform } else { [string]$progRow.platform }
        target     = [bool]$progRow.window.target
        controller = [bool]$progRow.window.controller
        drive      = [bool]$progRow.window.drive
    }
}

Write-Subject $me "$Source capture (platform=$($roleProfile.platform), target=$($roleProfile.target), controller=$($roleProfile.controller), drive=$($roleProfile.drive)) against WINDOW.md $($contract.Version)"

$capture = $null
if ($Source -eq 'Snapshot') {
    if (-not $InputFile -or -not (Test-FileDoPath -Path $InputFile -PathType Leaf)) { Exit-Verdict $me 2 'Snapshot mode requires an existing -InputFile' }
    $snap = (Read-LabJson $InputFile).Data
    $capture = ConvertFrom-RawCaptureObject $snap ([string]$snap.source)
} elseif ($InputFile) {
    if (-not (Test-FileDoPath -Path $InputFile -PathType Leaf)) { Exit-Verdict $me 2 "input file not found: $InputFile" }
    if ($Source -eq 'Android') {
        $capture = ConvertFrom-AndroidUiDumpXml (Read-FileDoText -Path $InputFile -Encoding 'utf-8')
    } else {
        $capture = ConvertFrom-RawCaptureObject (Read-LabJson $InputFile).Data ($Source.ToLowerInvariant())
    }
} else {
    switch ($Source) {
        'Windows' { $capture = Read-WindowsUiaLive $ProcessId $WindowTitle $contract }
        'Android' { $capture = Read-AndroidAdbLive $Serial }
        'Web'     { $capture = Read-WebCdpLive $CdpUrl $UrlMatch }
    }
}

if ($null -eq $capture) {
    Exit-Verdict $me 2 "could not capture External control window from $Source"
}
if ($RawOut) { Write-Utf8Json $RawOut $capture }

$reading = New-ControlWindowReading -Capture $capture -Contract $contract -RoleProfile $roleProfile -Language $Language
if ($Out) { Write-Utf8Json $Out $reading }

Write-Host ("  detected={0}  view={1}  sections=[{2}]  groups=[{3}]  elements={4}" -f $reading.detectedLanguage, $reading.activeView, ($reading.sections -join ','), ($reading.groups -join ','), $reading.elements.Count)
foreach ($prob in @($reading.checks.problems)) {
    Write-Host "  - $prob"
}

$ms = [int]$watch.Elapsed.TotalMilliseconds
if (-not $reading.checks.ok) {
    Exit-Verdict $me 1 "$($reading.checks.problems.Count) problem(s), $($reading.elements.Count) contract element(s); $ms ms"
}
Exit-Verdict $me 0 "$($reading.elements.Count) contract element(s), sections=$($reading.sections -join ','); $ms ms"
