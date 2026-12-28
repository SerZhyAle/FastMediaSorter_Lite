# Universal External control window reader core (REMOTE-CONTROL 0.21/0.22, WINDOW.md sections 3, 4, 6, 7;
# cases W16 and W17; ticket FMSWIN-0777). Dot-source after lib\Lab.ps1.
#
# Zero per-program branches: this module knows ONLY the contract (WINDOW.md), the three platform capture
# representations (Windows UI Automation, Android/Wear OS uiautomator XML, Web DOM data-key), and the
# contract's role/platform/drive profile (target, controller, drive, platform).

if (-not (Get-Command Test-FileDoPath -ErrorAction SilentlyContinue)) {
    . (Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'lib\FileDoCli.ps1')
}

function ConvertTo-WindowComparedText([string]$Text) {
    if ($null -eq $Text) { return '' }
    $t = [regex]::Replace($Text, '\$\{[^}]*\}|\{[^{}]*\}|%\d+\$[sd]|%[sd]', '{}')
    $t = $t.Replace([char]0x2019, [char]0x27).Replace([char]0x02BC, [char]0x27).Replace([char]0x00A0, [char]0x20)
    return ([regex]::Replace($t, '\s+', ' ')).Trim()
}

function Test-WindowWordMatch([string]$Actual, [string]$ExpectedTemplate) {
    $normActual = ConvertTo-WindowComparedText $Actual
    $normExpected = ConvertTo-WindowComparedText $ExpectedTemplate
    if ($normActual -eq $normExpected) { return $true }
    if (-not $normExpected.Contains('{}')) { return $false }
    $parts = @($normExpected -split '\{\}' | ForEach-Object { [regex]::Escape($_) })
    $pattern = '^' + ($parts -join '.+') + '$'
    return ($normActual -match $pattern)
}

function Get-ControlWindowContract([string]$CatalogRoot) {
    $windowPath = Join-Path $CatalogRoot 'remote-control\WINDOW.md'
    if (-not (Test-FileDoPath -Path $windowPath -PathType Leaf)) {
        throw "WINDOW.md not found in catalog: $windowPath"
    }

    $version = ''
    $keys = [ordered]@{}
    $verbs = [ordered]@{}
    $fields = [ordered]@{}
    $outcomes = [ordered]@{}
    $section = ''
    $tableKind = ''

    foreach ($line in @(Read-FileDoLines -Path $windowPath -Encoding 'utf-8')) {
        if (-not $version -and $line -match '`REMOTE-CONTROL` (\d+\.\d+)') { $version = $Matches[1] }
        if ($line -match '^## (\d+)\.') {
            $section = $Matches[1]
            $tableKind = ''
            continue
        }
        if ($section -notin @('1', '6')) { continue }
        if ($line -match '^\| (Key|Verb|Field|Outcome) \|') {
            $tableKind = $Matches[1]
            continue
        }
        if (-not $tableKind -or $line -notmatch '^\| `') { continue }

        $cells = @($line.Trim().Trim('|') -split '\|' | ForEach-Object { $_.Trim() })
        if ($cells.Count -lt 4) { continue }
        $n = $cells.Count
        $en = $cells[$n - 3]
        $ru = $cells[$n - 2]
        $uk = $cells[$n - 1]

        if ($tableKind -eq 'Key') {
            if ($cells[0] -match '^`([a-z0-9-]+)`') {
                $k = $Matches[1]
                $keys[$k] = [pscustomobject]@{ Key = $k; en = $en; ru = $ru; uk = $uk }
            }
        } elseif ($tableKind -eq 'Verb') {
            $group = ''
            if ($cells[1] -match '`([a-z0-9-]+)`') { $group = $Matches[1] }
            else { $group = $cells[1] }
            $enParts = @($en -split ', ' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
            $ruParts = @($ru -split ', ' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
            $ukParts = @($uk -split ', ' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
            foreach ($vm in [regex]::Matches($cells[0], '`([a-z0-9 -]+)`')) {
                $slug = ($vm.Groups[1].Value.Trim().ToLowerInvariant()) -replace ' ', '-'
                $verbs[$slug] = [pscustomobject]@{
                    Verb     = $slug
                    Group    = $group
                    Captions = [pscustomobject]@{ en = $enParts; ru = $ruParts; uk = $ukParts }
                }
            }
        } elseif ($tableKind -eq 'Field') {
            if ($cells[0] -match '^`([a-z0-9-]+)`') {
                $f = $Matches[1]
                $fields[$f] = [pscustomobject]@{ Field = $f; en = $en; ru = $ru; uk = $uk }
            }
        } elseif ($tableKind -eq 'Outcome') {
            if ($cells[0] -match '^`([a-z0-9-]+)`') {
                $o = $Matches[1]
                $outcomes[$o] = [pscustomobject]@{ Outcome = $o; en = $en; ru = $ru; uk = $uk }
            }
        }
    }

    if ($keys.Count -lt 40) {
        throw "Only $($keys.Count) keys read from WINDOW.md: table shape changed"
    }

    return [pscustomobject]@{
        Version                = $version
        Keys                   = $keys
        Verbs                  = $verbs
        Fields                 = $fields
        Outcomes               = $outcomes
        SortedVerbs            = @($verbs.Keys | Sort-Object Length -Descending)
        SortedFields           = @($fields.Keys | Sort-Object Length -Descending)
        TargetSectionOrder     = @('t1', 't2', 't3', 't4', 't5')
        ControllerSectionOrder = @('c1', 'c2', 'c3')
        GroupOrder             = @('g-sound', 'g-screen', 'g-power', 'g-find', 'g-broadcasts', 'g-shares', 'g-schedule', 'g-terminal', 'not-allowed-there')
        DriveKeys              = @('state-no-channel', 'state-offline-channel', 't3-empty-channel', 'transport-via-gd', 'waiting-gd', 'transport-server')
        ServerOnlyKeys         = @('state-no-server', 'state-offline', 't3-empty')
        WatchOmittedKeys       = @('open-exchange', 'sign-in', 'open', 'col-command', 'col-none', 'col-ask', 'col-always', 'switch-note', 'g-terminal')
        RepeatableKeys         = @('asks-here', 'mixed', 'sum-none', 'sum-safe', 'sum-all', 'sum-custom', 'online', 'offline-since', 'last-seen',
                                   'transport-server', 'transport-via-gd', 'allow', 'decline', 'prompt-title', 'prompt-kind', 'prompt-countdown',
                                   'no-access', 'ask', 'always')
        ForbiddenButtonWords   = @(
            'save', 'apply', 'ok', 'refresh',
            [regex]::Unescape('\u0441\u043e\u0445\u0440\u0430\u043d\u0438\u0442\u044c'),
            [regex]::Unescape('\u043f\u0440\u0438\u043c\u0435\u043d\u0438\u0442\u044c'),
            [regex]::Unescape('\u043e\u0431\u043d\u043e\u0432\u0438\u0442\u044c'),
            [regex]::Unescape('\u0437\u0431\u0435\u0440\u0435\u0433\u0442\u0438'),
            [regex]::Unescape('\u0437\u0430\u0441\u0442\u043e\u0441\u0443\u0432\u0430\u0442\u0438'),
            [regex]::Unescape('\u043e\u043d\u043e\u0432\u0438\u0442\u0438')
        )
    }
}

# Normalizes any platform element id into the canonical WINDOW.md section 3 id.
# Rules: strips Android "<package>:id/" prefix; treats '-', '.' and '_' as one separator.
# Returns $null for elements whose id is outside the WINDOW.md section 3 grammar.
function ConvertTo-ContractElementId([string]$RawId, $Contract) {
    if ([string]::IsNullOrWhiteSpace($RawId)) { return $null }
    $trimmed = $RawId.Trim()
    $clean = $trimmed -replace '^[^/:\s]+:id/', ''
    if ([string]::IsNullOrWhiteSpace($clean)) { return $null }
    if ($clean -notmatch '^[A-Za-z0-9._-]+$') { return $null }

    $norm = ($clean.ToLowerInvariant()) -replace '[-._]', '-'
    if ($Contract.Keys.Contains($norm)) {
        return [pscustomobject]@{ Id = $norm; NormalizedKey = $norm; Kind = 'key'; Verb = ''; Class = ''; Level = ''; Field = ''; Value = ''; Index = $null }
    }

    if ($clean -match '^device[-._](\d+)$') {
        $idx = [int]$Matches[1]
        $id = "device.$idx"
        return [pscustomobject]@{ Id = $id; NormalizedKey = ($id -replace '[-._]', '-'); Kind = 'device'; Verb = ''; Class = ''; Level = ''; Field = ''; Value = ''; Index = $idx }
    }

    if ($clean -match '^row[-._](.+)$') {
        $v = ($Matches[1].ToLowerInvariant()) -replace '[-._]', '-'
        $id = "row.$v"
        return [pscustomobject]@{ Id = $id; NormalizedKey = ($id -replace '[-._]', '-'); Kind = 'row'; Verb = $v; Class = ''; Level = ''; Field = ''; Value = ''; Index = $null }
    }

    if ($clean -match '^cell[-._]class[-._](.+)[-._](none|ask|always)$') {
        $cls = ($Matches[1].ToLowerInvariant()) -replace '[-._]', '-'
        $lvl = $Matches[2].ToLowerInvariant()
        $id = "cell.class-$cls.$lvl"
        return [pscustomobject]@{ Id = $id; NormalizedKey = ($id -replace '[-._]', '-'); Kind = 'class-cell'; Verb = ''; Class = $cls; Level = $lvl; Field = ''; Value = ''; Index = $null }
    }

    if ($clean -match '^cell[-._](.+)[-._](none|ask|always)$') {
        $v = ($Matches[1].ToLowerInvariant()) -replace '[-._]', '-'
        $lvl = $Matches[2].ToLowerInvariant()
        $id = "cell.$v.$lvl"
        return [pscustomobject]@{ Id = $id; NormalizedKey = ($id -replace '[-._]', '-'); Kind = 'cell'; Verb = $v; Class = ''; Level = $lvl; Field = ''; Value = ''; Index = $null }
    }

    if ($clean -match '^do[-._](.+)$') {
        if ($clean.Contains('.')) {
            $segs = @($clean.ToLowerInvariant() -split '\.')
            if ($segs.Count -eq 2 -and $segs[1]) {
                $v = $segs[1] -replace '[-._]', '-'
                $id = "do.$v"
                return [pscustomobject]@{ Id = $id; NormalizedKey = ($id -replace '[-._]', '-'); Kind = 'do'; Verb = $v; Class = ''; Level = ''; Field = ''; Value = ''; Index = $null }
            } elseif ($segs.Count -ge 3 -and $segs[1]) {
                $v = $segs[1] -replace '[-._]', '-'
                $sub = (($segs[2..($segs.Count - 1)] -join '-') -replace '[-._]', '-')
                if ($sub -match '^\d+$') {
                    $idx = [int]$sub
                    $id = "do.$v.$idx"
                    return [pscustomobject]@{ Id = $id; NormalizedKey = ($id -replace '[-._]', '-'); Kind = 'do-row'; Verb = $v; Class = ''; Level = ''; Field = ''; Value = ''; Index = $idx }
                }
                $id = "do.$v.$sub"
                return [pscustomobject]@{ Id = $id; NormalizedKey = ($id -replace '[-._]', '-'); Kind = 'do-value'; Verb = $v; Class = ''; Level = ''; Field = ''; Value = $sub; Index = $null }
            }
        } else {
            $rest = ($Matches[1].ToLowerInvariant()) -replace '[-._]', '-'
            if ($rest -match '^(.+)-(\d+)$') {
                $v = $Matches[1]
                $idx = [int]$Matches[2]
                $id = "do.$v.$idx"
                return [pscustomobject]@{ Id = $id; NormalizedKey = ($id -replace '[-._]', '-'); Kind = 'do-row'; Verb = $v; Class = ''; Level = ''; Field = ''; Value = ''; Index = $idx }
            }
            foreach ($knownVerb in $Contract.SortedVerbs) {
                if ($rest -eq $knownVerb) {
                    $id = "do.$knownVerb"
                    return [pscustomobject]@{ Id = $id; NormalizedKey = ($id -replace '[-._]', '-'); Kind = 'do'; Verb = $knownVerb; Class = ''; Level = ''; Field = ''; Value = ''; Index = $null }
                }
                if ($rest.StartsWith("$knownVerb-")) {
                    $sub = $rest.Substring($knownVerb.Length + 1)
                    $id = "do.$knownVerb.$sub"
                    return [pscustomobject]@{ Id = $id; NormalizedKey = ($id -replace '[-._]', '-'); Kind = 'do-value'; Verb = $knownVerb; Class = ''; Level = ''; Field = ''; Value = $sub; Index = $null }
                }
            }
            $id = "do.$rest"
            return [pscustomobject]@{ Id = $id; NormalizedKey = ($id -replace '[-._]', '-'); Kind = 'do'; Verb = $rest; Class = ''; Level = ''; Field = ''; Value = ''; Index = $null }
        }
    }

    if ($clean -match '^arg[-._](.+)$') {
        if ($clean.Contains('.')) {
            $segs = @($clean.ToLowerInvariant() -split '\.')
            if ($segs.Count -ge 3 -and $segs[1]) {
                $v = $segs[1] -replace '[-._]', '-'
                $f = (($segs[2..($segs.Count - 1)] -join '-') -replace '[-._]', '-')
                $id = "arg.$v.$f"
                return [pscustomobject]@{ Id = $id; NormalizedKey = ($id -replace '[-._]', '-'); Kind = 'arg'; Verb = $v; Class = ''; Level = ''; Field = $f; Value = ''; Index = $null }
            }
        } else {
            $rest = ($Matches[1].ToLowerInvariant()) -replace '[-._]', '-'
            foreach ($knownField in $Contract.SortedFields) {
                if ($rest.EndsWith("-$knownField") -and $rest.Length -gt ($knownField.Length + 1)) {
                    $v = $rest.Substring(0, $rest.Length - $knownField.Length - 1)
                    $id = "arg.$v.$knownField"
                    return [pscustomobject]@{ Id = $id; NormalizedKey = ($id -replace '[-._]', '-'); Kind = 'arg'; Verb = $v; Class = ''; Level = ''; Field = $knownField; Value = ''; Index = $null }
                }
            }
            $lastDash = $rest.LastIndexOf('-')
            if ($lastDash -gt 0 -and $lastDash -lt ($rest.Length - 1)) {
                $v = $rest.Substring(0, $lastDash)
                $f = $rest.Substring($lastDash + 1)
                $id = "arg.$v.$f"
                return [pscustomobject]@{ Id = $id; NormalizedKey = ($id -replace '[-._]', '-'); Kind = 'arg'; Verb = $v; Class = ''; Level = ''; Field = $f; Value = ''; Index = $null }
            }
        }
    }

    if ($clean -match '^answer[-._](.+)$') {
        $v = ($Matches[1].ToLowerInvariant()) -replace '[-._]', '-'
        $id = "answer.$v"
        return [pscustomobject]@{ Id = $id; NormalizedKey = ($id -replace '[-._]', '-'); Kind = 'answer'; Verb = $v; Class = ''; Level = ''; Field = ''; Value = ''; Index = $null }
    }

    return $null
}

function ConvertFrom-AndroidBounds([string]$Bounds) {
    if ($Bounds -match '^\[(-?\d+),(-?\d+)\]\[(-?\d+),(-?\d+)\]$') {
        $x1 = [int]$Matches[1]; $y1 = [int]$Matches[2]; $x2 = [int]$Matches[3]; $y2 = [int]$Matches[4]
        return [ordered]@{ x = $x1; y = $y1; width = [Math]::Max(0, $x2 - $x1); height = [Math]::Max(0, $y2 - $y1) }
    }
    return $null
}

# Parses an Android/Wear OS uiautomator dump XML into the normalized raw capture shape.
function ConvertFrom-AndroidUiDumpXml([string]$XmlText) {
    [xml]$doc = $XmlText
    $elements = [Collections.Generic.List[object]]::new()
    $maxW = 0; $maxH = 0; $title = ''

    function Visit-Node($node) {
        if ($null -eq $node) { return }
        if ($node.LocalName -eq 'node') {
            $rid = [string]$node.GetAttribute('resource-id')
            $txt = [string]$node.GetAttribute('text')
            $cd = [string]$node.GetAttribute('content-desc')
            $cls = [string]$node.GetAttribute('class')
            $enAttr = [string]$node.GetAttribute('enabled')
            $chkAttr = [string]$node.GetAttribute('checked')
            $chkbAttr = [string]$node.GetAttribute('checkable')
            $selAttr = [string]$node.GetAttribute('selected')
            $visAttr = [string]$node.GetAttribute('visible-to-user')
            $b = ConvertFrom-AndroidBounds ([string]$node.GetAttribute('bounds'))
            if ($b) {
                if (($b.x + $b.width) -gt $maxW) { $maxW = $b.x + $b.width }
                if (($b.y + $b.height) -gt $maxH) { $maxH = $b.y + $b.height }
            }
            $vis = ($visAttr -ne 'false') -and ($null -eq $b -or ($b.width -gt 0 -and $b.height -gt 0))
            $checked = if ($chkbAttr -eq 'true' -or $chkAttr -eq 'true') { $chkAttr -eq 'true' } else { $null }
            $selected = if ($selAttr -eq 'true') { $true } elseif ($selAttr -eq 'false') { $false } else { $null }
            $roleShort = if ($cls) { ($cls -split '\.')[-1] } else { '' }
            $cleanId = $rid -replace '^[^/:\s]+:id/', ''
            if (-not $title -and $cleanId -eq 'name' -and $txt) { $title = $txt }
            $elements.Add([pscustomobject]@{
                rawId          = $rid
                text           = $txt
                accessibleName = if ($cd) { $cd } else { $txt }
                role           = $roleShort
                enabled        = ($enAttr -ne 'false')
                checked        = $checked
                selected       = $selected
                expanded       = $null
                value          = $null
                visible        = $vis
                bounds         = $b
            })
        }
        foreach ($child in $node.ChildNodes) {
            if ($child.NodeType -eq [System.Xml.XmlNodeType]::Element) { Visit-Node $child }
        }
    }

    Visit-Node $doc.DocumentElement
    return [pscustomobject]@{
        source   = 'android'
        window   = [ordered]@{ title = $title; width = $maxW; height = $maxH }
        elements = $elements.ToArray()
    }
}

function Get-RawProp($Obj, [string]$Name) {
    if ($null -eq $Obj) { return $null }
    if ($Obj -is [System.Collections.IDictionary]) {
        if ($Obj.Contains($Name)) { return $Obj[$Name] }
        return $null
    }
    $p = $Obj.PSObject.Properties[$Name]
    if ($null -ne $p) { return $p.Value }
    return $null
}

# Normalizes a raw JSON capture (Windows UIA dump or Web DOM data-key dump).
function ConvertFrom-RawCaptureObject($Obj, [string]$DefaultSource = 'windows') {
    $srcVal = Get-RawProp $Obj 'source'
    $src = if ($srcVal) { [string]$srcVal } else { $DefaultSource }
    $winVal = Get-RawProp $Obj 'window'
    $win = if ($null -ne $winVal) {
        [ordered]@{
            title  = [string](Get-RawProp $winVal 'title')
            width  = [int](Get-RawProp $winVal 'width')
            height = [int](Get-RawProp $winVal 'height')
        }
    } else {
        [ordered]@{ title = ''; width = 0; height = 0 }
    }
    $list = [Collections.Generic.List[object]]::new()
    foreach ($e in @(Get-RawProp $Obj 'elements')) {
        if ($null -eq $e) { continue }
        $rawIdVal = Get-RawProp $e 'rawId'
        if ($null -eq $rawIdVal) { $rawIdVal = Get-RawProp $e 'id' }
        if ($null -eq $rawIdVal) { $rawIdVal = Get-RawProp $e 'automationId' }
        if ($null -eq $rawIdVal) { $rawIdVal = Get-RawProp $e 'dataKey' }
        $rawId = if ($null -ne $rawIdVal) { [string]$rawIdVal } else { '' }

        $txtVal = Get-RawProp $e 'text'
        if ($null -eq $txtVal) { $txtVal = Get-RawProp $e 'name' }
        $txt = if ($null -ne $txtVal) { [string]$txtVal } else { '' }

        $accVal = Get-RawProp $e 'accessibleName'
        $acc = if ($null -ne $accVal) { [string]$accVal } else { $txt }

        $visVal = Get-RawProp $e 'visible'
        $vis = if ($null -ne $visVal) { [bool]$visVal } else { $true }

        $enVal = Get-RawProp $e 'enabled'
        $en = if ($null -ne $enVal) { [bool]$enVal } else { $true }

        $roleVal = Get-RawProp $e 'role'
        $list.Add([pscustomobject]@{
            rawId          = $rawId
            text           = $txt
            accessibleName = $acc
            role           = if ($null -ne $roleVal) { [string]$roleVal } else { '' }
            enabled        = $en
            checked        = Get-RawProp $e 'checked'
            selected       = Get-RawProp $e 'selected'
            expanded       = Get-RawProp $e 'expanded'
            value          = Get-RawProp $e 'value'
            visible        = $vis
            bounds         = Get-RawProp $e 'bounds'
        })
    }
    return [pscustomobject]@{ source = $src; window = $win; elements = $list.ToArray() }
}

function Resolve-DetectedWindowLanguage($ProjectedElements, $Contract, [string]$RequestedLanguage = 'auto') {
    if ($RequestedLanguage -in @('en', 'ru', 'uk')) { return $RequestedLanguage }
    $scores = @{ en = 0; ru = 0; uk = 0 }
    foreach ($el in $ProjectedElements) {
        if (-not $el.visible -or $el.kind -ne 'key') { continue }
        if (-not $Contract.Keys.Contains($el.id)) { continue }
        $row = $Contract.Keys[$el.id]
        $cand = if ($el.text) { $el.text } else { $el.accessibleName }
        if (-not $cand) { continue }
        foreach ($lang in 'en', 'ru', 'uk') {
            if (Test-WindowWordMatch $cand $row.$lang) { $scores[$lang]++ }
        }
    }
    $best = 'en'
    $bestScore = -1
    foreach ($lang in 'en', 'ru', 'uk') {
        if ($scores[$lang] -gt $bestScore) { $bestScore = $scores[$lang]; $best = $lang }
    }
    return $best
}

function Test-OrderSubsequence([string[]]$Seen, [string[]]$ExpectedOrder) {
    $last = -1
    foreach ($item in $Seen) {
        $pos = [Array]::IndexOf($ExpectedOrder, $item)
        if ($pos -lt 0) { continue }
        if ($pos -lt $last) { return $false }
        $last = $pos
    }
    return $true
}

# Projects raw captured elements onto the WINDOW.md contract model and validates W4/W16/W17 invariants.
function New-ControlWindowReading {
    param(
        [Parameter(Mandatory)]$Capture,
        [Parameter(Mandatory)]$Contract,
        [Parameter(Mandatory)]$RoleProfile,
        [string]$Language = 'auto'
    )

    $projected = [Collections.Generic.List[object]]::new()
    $forbiddenButtons = [Collections.Generic.List[string]]::new()
    $order = 0

    foreach ($raw in @($Capture.elements)) {
        if ($raw.visible -and $raw.role -match 'button|menuitem') {
            $btnWord = (ConvertTo-WindowComparedText $raw.text).ToLowerInvariant()
            if ($btnWord -and $btnWord -in $Contract.ForbiddenButtonWords) {
                $forbiddenButtons.Add("forbidden button '$($raw.text)' (id='$($raw.rawId)')")
            }
        }

        $parsed = ConvertTo-ContractElementId $raw.rawId $Contract
        if ($null -eq $parsed) { continue }
        $order++
        $projected.Add([pscustomobject]@{
            id             = $parsed.Id
            normalizedKey  = $parsed.NormalizedKey
            rawId          = $raw.rawId
            kind           = $parsed.Kind
            verb           = $parsed.Verb
            className      = $parsed.Class
            level          = $parsed.Level
            field          = $parsed.Field
            subValue       = $parsed.Value
            index          = $parsed.Index
            order          = $order
            text           = $raw.text
            accessibleName = $raw.accessibleName
            role           = $raw.role
            enabled        = [bool]$raw.enabled
            checked        = $raw.checked
            selected       = $raw.selected
            expanded       = $raw.expanded
            value          = $raw.value
            visible        = [bool]$raw.visible
            bounds         = $raw.bounds
        })
    }

    $visible = @($projected | Where-Object { $_.visible })
    $detectedLang = Resolve-DetectedWindowLanguage $projected $Contract $Language

    # Views, sections, groups (visible elements in document order, deduplicated preserving first occurrence)
    $views = [Collections.Generic.List[string]]::new()
    $sections = [Collections.Generic.List[string]]::new()
    $groups = [Collections.Generic.List[string]]::new()
    foreach ($el in $visible) {
        if ($el.id -in @('view-control', 'view-this') -and -not $views.Contains($el.id)) { $views.Add($el.id) }
        if ($el.id -in @('t1', 't2', 't3', 't4', 't5', 'c1', 'c2', 'c3') -and -not $sections.Contains($el.id)) { $sections.Add($el.id) }
        if ($el.id -in $Contract.GroupOrder -and -not $groups.Contains($el.id)) { $groups.Add($el.id) }
    }

    $hasTargetSections = @($sections | Where-Object { $_ -like 't*' }).Count -gt 0
    $hasControllerSections = @($sections | Where-Object { $_ -like 'c*' }).Count -gt 0
    $activeView = 'unknown'
    $selectedViewEl = @($visible | Where-Object { $_.id -in @('view-control', 'view-this') -and ($_.selected -eq $true -or $_.checked -eq $true) }) | Select-Object -First 1
    if ($selectedViewEl) { $activeView = $selectedViewEl.id }
    elseif ($hasTargetSections -and -not $hasControllerSections) { $activeView = 'view-this' }
    elseif ($hasControllerSections -and -not $hasTargetSections) { $activeView = 'view-control' }
    elseif ($hasTargetSections -and $hasControllerSections) { $activeView = 'both' }

    # Build T3 summary
    $t3Devices = @($visible | Where-Object { $_.kind -eq 'device' } | ForEach-Object { $_.id })
    $t3Bulk = @($visible | Where-Object { $_.id -match '^bulk-(none|safe|ask|always|copy)$' } | ForEach-Object { $_.id })
    $t3RowsMap = [ordered]@{}
    foreach ($el in $visible) {
        if ($el.kind -eq 'row') {
            $t3RowsMap[$el.verb] = [ordered]@{
                id    = $el.id
                verb  = $el.verb
                text  = $el.text
                cells = [ordered]@{}
                level = 'unknown'
            }
        }
    }
    foreach ($el in $visible) {
        if ($el.kind -eq 'cell') {
            if (-not $t3RowsMap.Contains($el.verb)) {
                $t3RowsMap[$el.verb] = [ordered]@{ id = "row.$($el.verb)"; verb = $el.verb; text = ''; cells = [ordered]@{}; level = 'unknown' }
            }
            $isChosen = ($el.selected -eq $true) -or ($el.checked -eq $true)
            $t3RowsMap[$el.verb].cells[$el.level] = [ordered]@{
                id             = $el.id
                enabled        = $el.enabled
                selected       = $isChosen
                accessibleName = $el.accessibleName
            }
            if ($isChosen) { $t3RowsMap[$el.verb].level = $el.level }
        }
    }
    $t3ClassCells = [ordered]@{}
    foreach ($el in $visible) {
        if ($el.kind -eq 'class-cell') {
            if (-not $t3ClassCells.Contains($el.className)) { $t3ClassCells[$el.className] = [ordered]@{} }
            $t3ClassCells[$el.className][$el.level] = [ordered]@{
                id       = $el.id
                enabled  = $el.enabled
                selected = (($el.selected -eq $true) -or ($el.checked -eq $true))
            }
        }
    }
    $t3State = if (@($visible | Where-Object { $_.id -eq 't3-off' }).Count) { 'off' }
               elseif (@($visible | Where-Object { $_.id -in @('t3-empty', 't3-empty-channel') }).Count) { 'empty' }
               elseif ($t3RowsMap.Count -gt 0 -or $t3Bulk.Count -gt 0 -or @($visible | Where-Object { $_.id -eq 't3-for' }).Count) { 'table' }
               else { 'absent' }

    # Build C2 summary
    $c2Commands = [Collections.Generic.List[object]]::new()
    $c2Args = [Collections.Generic.List[object]]::new()
    $c2Answers = [Collections.Generic.List[object]]::new()
    $currentGroup = ''
    foreach ($el in $visible) {
        if ($el.id -in $Contract.GroupOrder) { $currentGroup = $el.id; continue }
        if ($el.kind -in @('do', 'do-value', 'do-row')) {
            $c2Commands.Add([ordered]@{
                id             = $el.id
                verb           = $el.verb
                subValue       = $el.subValue
                index          = $el.index
                text           = $el.text
                accessibleName = $el.accessibleName
                enabled        = $el.enabled
                group          = $currentGroup
            })
        } elseif ($el.kind -eq 'arg') {
            $c2Args.Add([ordered]@{
                id             = $el.id
                verb           = $el.verb
                field          = $el.field
                text           = $el.text
                accessibleName = $el.accessibleName
                value          = $el.value
                enabled        = $el.enabled
            })
        } elseif ($el.kind -eq 'answer') {
            $c2Answers.Add([ordered]@{
                id   = $el.id
                verb = $el.verb
                text = $el.text
            })
        }
    }

    # --- Contract checks ---
    $duplicates = [Collections.Generic.List[string]]::new()
    $seenSingletons = @{}
    foreach ($el in $visible) {
        if ($el.kind -eq 'key' -and $el.id -in $Contract.RepeatableKeys) { continue }
        if ($el.kind -eq 'device' -and $activeView -eq 'both') { continue }
        $key = $el.normalizedKey
        if ($seenSingletons.ContainsKey($key)) {
            $seenSingletons[$key]++
            if ($seenSingletons[$key] -eq 2) { $duplicates.Add($el.id) }
        } else {
            $seenSingletons[$key] = 1
        }
    }

    # Section order: T2 is allowed above both views (before t1) or between t1 and t3.
    $targetSecs = @($sections | Where-Object { $_ -like 't*' })
    $targetSecsNoLeadingT2 = if ($targetSecs.Count -gt 0 -and $targetSecs[0] -eq 't2') { @($targetSecs | Select-Object -Skip 1) } else { $targetSecs }
    $ctrlSecs = @($sections | Where-Object { $_ -like 'c*' })
    $sectionOrderOk = (Test-OrderSubsequence $targetSecsNoLeadingT2 $Contract.TargetSectionOrder) -and
                      (Test-OrderSubsequence $ctrlSecs $Contract.ControllerSectionOrder)

    $groupOrderOk = Test-OrderSubsequence @($groups) $Contract.GroupOrder

    $viewProblems = [Collections.Generic.List[string]]::new()
    $isDualRole = ([bool]$RoleProfile.target) -and ([bool]$RoleProfile.controller)
    if ($isDualRole) {
        if ($views.Count -eq 0) { $viewProblems.Add('dual-role window missing view-control / view-this tabs') }
        elseif (($views -join ',') -ne 'view-control,view-this') { $viewProblems.Add("dual-role view tabs order/set '$($views -join ',')' != 'view-control,view-this'") }
    } else {
        if ($views.Count -gt 0) { $viewProblems.Add("single-role window must not show view tabs ($($views -join ','))") }
    }

    # Word checks on visible screen elements
    $wordMismatches = [Collections.Generic.List[string]]::new()
    foreach ($el in $visible) {
        $cand = if ($el.text) { $el.text } else { $el.accessibleName }
        if ($el.kind -eq 'key' -and $Contract.Keys.Contains($el.id)) {
            if (-not $cand) { continue } # empty layout container carrying section id
            $expected = $Contract.Keys[$el.id].$detectedLang
            if (-not (Test-WindowWordMatch $cand $expected)) {
                # Also accept accessibleName matching when text holds extra formatted suffix (e.g. switch + note)
                if (-not ($el.accessibleName -and (Test-WindowWordMatch $el.accessibleName $expected))) {
                    $wordMismatches.Add("$($el.id): expected '$expected' ($detectedLang), got '$cand'")
                }
            }
        } elseif ($el.kind -eq 'row' -and $el.verb -eq 'row-basics' -and $Contract.Keys.Contains('row-basics')) {
            if ($cand) {
                $expected = $Contract.Keys['row-basics'].$detectedLang
                if (-not (Test-WindowWordMatch $cand $expected) -and -not ($el.accessibleName -and (Test-WindowWordMatch $el.accessibleName $expected))) {
                    $wordMismatches.Add("$($el.id): expected '$expected' ($detectedLang), got '$cand'")
                }
            }
        } elseif ($el.kind -in @('do', 'do-value') -and $Contract.Verbs.Contains($el.verb)) {
            if (-not $cand) { continue }
            $caps = @($Contract.Verbs[$el.verb].Captions.$detectedLang)
            $cleanCand = $cand.TrimEnd('.')
            $matched = $false
            foreach ($c in $caps) {
                if ((Test-WindowWordMatch $cand $c) -or (Test-WindowWordMatch $cleanCand $c)) { $matched = $true; break }
            }
            if (-not $matched) {
                $wordMismatches.Add("$($el.id): expected one of [$($caps -join ', ')] ($detectedLang), got '$cand'")
            }
        } elseif ($el.kind -eq 'arg') {
            if ($cand -match '(^|\s)--[a-z0-9-]+') {
                $wordMismatches.Add("$($el.id): raw option flag shown in field label '$cand'")
            } elseif ($cand -and $Contract.Fields.Contains($el.field)) {
                $expected = $Contract.Fields[$el.field].$detectedLang
                if (-not (Test-WindowWordMatch $cand $expected) -and -not ($el.accessibleName -and (Test-WindowWordMatch $el.accessibleName $expected))) {
                    $wordMismatches.Add("$($el.id): expected '$expected' ($detectedLang), got '$cand'")
                }
            }
        }
    }

    # Drive-carrier consistency
    $driveProblems = [Collections.Generic.List[string]]::new()
    foreach ($el in $visible) {
        if (-not $RoleProfile.drive -and $el.id -in $Contract.DriveKeys) {
            $driveProblems.Add("non-Drive program shows Drive-only key '$($el.id)'")
        }
        if ($RoleProfile.drive -and $el.id -in $Contract.ServerOnlyKeys) {
            $driveProblems.Add("Drive-capable program shows server-only key '$($el.id)' instead of channel-neutral variant")
        }
    }

    # Missing core elements for the active view
    $missingRequired = [Collections.Generic.List[string]]::new()
    $visibleIds = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($el in $visible) { [void]$visibleIds.Add($el.id) }

    $titleExpected = $Contract.Keys['name'].$detectedLang
    $hasTitle = $visibleIds.Contains('name') -or ($Capture.window.title -and (Test-WindowWordMatch $Capture.window.title $titleExpected))
    if (-not $hasTitle) { $missingRequired.Add('name') }
    if ($RoleProfile.platform -eq 'windows' -and -not $visibleIds.Contains('close')) { $missingRequired.Add('close') }

    if ($hasTargetSections) {
        foreach ($req in 't1', 'switch', 't3', 't4', 't5') {
            if (-not $visibleIds.Contains($req)) { $missingRequired.Add($req) }
        }
        $hasState = @($visible | Where-Object { $_.id -like 'state-*' }).Count -gt 0
        if (-not $hasState) { $missingRequired.Add('state-*') }
        if ($t3State -eq 'table') {
            foreach ($req in 't3-for', 'all-devices', 'bulk-none', 'bulk-safe', 'bulk-ask', 'bulk-always') {
                if (-not $visibleIds.Contains($req)) { $missingRequired.Add($req) }
            }
            if ($RoleProfile.platform -ne 'wear-os') {
                foreach ($req in 'col-command', 'col-none', 'col-ask', 'col-always') {
                    if (-not $visibleIds.Contains($req)) { $missingRequired.Add($req) }
                }
            }
        }
    }
    if ($hasControllerSections) {
        foreach ($req in 'c1', 'c3') {
            if (-not $visibleIds.Contains($req)) { $missingRequired.Add($req) }
        }
        if (-not $visibleIds.Contains('c1-empty') -and -not $visibleIds.Contains('c2')) {
            $missingRequired.Add('c2')
        }
    }

    $problems = [Collections.Generic.List[string]]::new()
    foreach ($d in $duplicates) { $problems.Add("duplicate singleton id: $d") }
    if (-not $sectionOrderOk) { $problems.Add("sections out of contract order: $($sections -join ', ')") }
    if (-not $groupOrderOk) { $problems.Add("C2 groups out of contract order: $($groups -join ', ')") }
    foreach ($vp in $viewProblems) { $problems.Add($vp) }
    foreach ($wm in $wordMismatches) { $problems.Add("word mismatch: $wm") }
    foreach ($dp in $driveProblems) { $problems.Add("carrier wording: $dp") }
    foreach ($mr in $missingRequired) { $problems.Add("missing required element: $mr") }
    foreach ($fb in $forbiddenButtons) { $problems.Add($fb) }

    return [pscustomobject][ordered]@{
        schema           = 'fms-exchange-lab-window-reading/1'
        contract         = $Contract.Version
        readAt           = (Get-Date).ToString('s')
        source           = $Capture.source
        platform         = $RoleProfile.platform
        roleProfile      = [ordered]@{
            target     = [bool]$RoleProfile.target
            controller = [bool]$RoleProfile.controller
            drive      = [bool]$RoleProfile.drive
        }
        language         = $Language
        detectedLanguage = $detectedLang
        window           = $Capture.window
        views            = @($views)
        activeView       = $activeView
        sections         = @($sections)
        groups           = @($groups)
        elements         = $projected.ToArray()
        t3               = [ordered]@{
            state       = $t3State
            devices     = @($t3Devices)
            bulkActions = @($t3Bulk)
            rows        = @($t3RowsMap.Values)
            classCells  = $t3ClassCells
        }
        c2               = [ordered]@{
            groups   = @($groups)
            commands = $c2Commands.ToArray()
            args     = $c2Args.ToArray()
            answers  = $c2Answers.ToArray()
        }
        checks           = [ordered]@{
            ok               = ($problems.Count -eq 0)
            duplicates       = @($duplicates)
            sectionOrderOk   = $sectionOrderOk
            groupOrderOk     = $groupOrderOk
            viewProblems     = @($viewProblems)
            wordMismatches   = @($wordMismatches)
            driveProblems    = @($driveProblems)
            missingRequired  = @($missingRequired)
            forbiddenButtons = @($forbiddenButtons)
            problems         = @($problems)
        }
    }
}

# Compares a reference reading with one or more other readings (REMOTE-CONTROL case W17).
# Allows ONLY differences the contract gives to role (target/controller), platform (wear-os/windows/android/browser)
# or the Google Drive carrier (drive true/false).
function Compare-ControlWindowReadings {
    param(
        [Parameter(Mandatory)]$Reference,
        [Parameter(Mandatory)][object[]]$Others,
        [Parameter(Mandatory)]$Contract
    )

    $pairs = [Collections.Generic.List[object]]::new()
    $allOk = $true

    $refById = @{}
    foreach ($el in @($Reference.elements | Where-Object { $_.visible })) {
        if (-not $refById.ContainsKey($el.id)) { $refById[$el.id] = $el }
    }

    foreach ($other in $Others) {
        $diffs = [Collections.Generic.List[string]]::new()

        if (-not $Reference.checks.ok) {
            foreach ($p in @($Reference.checks.problems)) { $diffs.Add("reference invalid: $p") }
        }
        if (-not $other.checks.ok) {
            foreach ($p in @($other.checks.problems)) { $diffs.Add("other invalid: $p") }
        }

        # Shared target sections must appear in identical order
        $refT = @($Reference.sections | Where-Object { $_ -like 't*' })
        $othT = @($other.sections | Where-Object { $_ -like 't*' })
        if ($refT.Count -gt 0 -and $othT.Count -gt 0) {
            $commonRefT = @($refT | Where-Object { $_ -in $othT })
            $commonOthT = @($othT | Where-Object { $_ -in $refT })
            if (($commonRefT -join ',') -ne ($commonOthT -join ',')) {
                $diffs.Add("target section order differs: ref=$($commonRefT -join ',') vs other=$($commonOthT -join ',')")
            }
        }

        # Shared controller sections must appear in identical order
        $refC = @($Reference.sections | Where-Object { $_ -like 'c*' })
        $othC = @($other.sections | Where-Object { $_ -like 'c*' })
        if ($refC.Count -gt 0 -and $othC.Count -gt 0) {
            $commonRefC = @($refC | Where-Object { $_ -in $othC })
            $commonOthC = @($othC | Where-Object { $_ -in $refC })
            if (($commonRefC -join ',') -ne ($commonOthC -join ',')) {
                $diffs.Add("controller section order differs: ref=$($commonRefC -join ',') vs other=$($commonOthC -join ',')")
            }
        }

        # Shared C2 groups must appear in identical order
        $refG = @($Reference.groups)
        $othG = @($other.groups)
        if ($refG.Count -gt 0 -and $othG.Count -gt 0) {
            $commonRefG = @($refG | Where-Object { $_ -in $othG })
            $commonOthG = @($othG | Where-Object { $_ -in $refG })
            if (($commonRefG -join ',') -ne ($commonOthG -join ',')) {
                $diffs.Add("C2 group order differs: ref=$($commonRefG -join ',') vs other=$($commonOthG -join ',')")
            }
        }

        # Shared T3 table bulk actions
        if ($Reference.t3.state -eq 'table' -and $other.t3.state -eq 'table') {
            $refBulk = @($Reference.t3.bulkActions)
            $othBulk = @($other.t3.bulkActions)
            foreach ($b in @('bulk-none', 'bulk-safe', 'bulk-ask', 'bulk-always')) {
                if (($b -in $refBulk) -ne ($b -in $othBulk)) {
                    $diffs.Add("T3 bulk action '$b' presence differs")
                }
            }
        }

        # Same-language exact word parity across all shared fixed keys and standardized commands/args
        if ($Reference.detectedLanguage -eq $other.detectedLanguage) {
            $othById = @{}
            foreach ($el in @($other.elements | Where-Object { $_.visible })) {
                if (-not $othById.ContainsKey($el.id)) { $othById[$el.id] = $el }
            }
            foreach ($id in $refById.Keys) {
                if (-not $othById.ContainsKey($id)) { continue }
                $rEl = $refById[$id]
                $oEl = $othById[$id]
                $isFixedKey = ($rEl.kind -eq 'key' -and $Contract.Keys.Contains($id))
                $isStdVerb = ($rEl.kind -in @('do', 'do-value') -and $Contract.Verbs.Contains($rEl.verb))
                $isStdArg = ($rEl.kind -eq 'arg' -and $Contract.Fields.Contains($rEl.field))
                if (-not ($isFixedKey -or $isStdVerb -or $isStdArg)) { continue }
                $rTxt = ConvertTo-WindowComparedText $(if ($rEl.text) { $rEl.text } else { $rEl.accessibleName })
                $oTxt = ConvertTo-WindowComparedText $(if ($oEl.text) { $oEl.text } else { $oEl.accessibleName })
                if (-not $rTxt -or -not $oTxt) { continue }
                # Normalize dynamic numbers inside templated keys (e.g. "All devices (2)" vs "All devices (3)")
                $isTemplated = $isFixedKey -and ($Contract.Keys[$id].$($Reference.detectedLanguage) -match '\{')
                if ($isTemplated) { continue } # template conformance already checked individually
                if ($rTxt -ne $oTxt) {
                    $diffs.Add("shared element '$id' text differs: ref='$rTxt' vs other='$oTxt'")
                }
            }
        }

        if ($diffs.Count -gt 0) { $allOk = $false }
        $pairs.Add([ordered]@{
            reference   = "$($Reference.source)/$($Reference.platform)"
            other       = "$($other.source)/$($other.platform)"
            ok          = ($diffs.Count -eq 0)
            differences = @($diffs)
        })
    }

    return [pscustomobject][ordered]@{
        ok    = $allOk
        pairs = $pairs.ToArray()
    }
}
