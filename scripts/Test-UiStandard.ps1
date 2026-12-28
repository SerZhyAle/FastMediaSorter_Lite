<#
.SYNOPSIS
    Fast source-scan check enforcing KIT_API 8.5 rules W2, W3, and W8 over UI declarations and
    hand-written Canvas bodies (ticket FMSWIN-0536, parent FMSWIN-0523 Stage A criterion A-4).

.DESCRIPTION
    Scans every .vb and .xaml file under src/Ui and src/FastMediaSorterCompanion/Ui (excluding
    bin/ and obj/) against the unified UI standard rules derived from KIT_API 8.5 and
    docs/guides/UI_STANDARD_MATRIX.md section 6:

      W2-control          raw WPF control construction (Button, TextBox, CheckBox, ProgressBar, Border,
                          TextBlock, Image, etc.) instead of public kit controls
      W2-template         ControlTemplate, DataTemplate, ItemsPanelTemplate, FrameworkElementFactory,
                          or inline Style / Trigger construction
      W2-kit-style        direct string references to kit/dialog styles ("Kit.*", "Dialog.*")
      W2-custom           CustomSetting, CustomValueSetting, or CustomPage outside explicit allow-list
      W2-extra-view       ExtraViewFactory hand-written dialog view
      W2-window-subclass  subclassing KitWindow or WPF Window
      W2-xaml             private .xaml files under UI declaration folders
      W3-colour           colour literals (Color.FromArgb/FromRgb/FromScRgb, Colors.*, Brushes.*,
                          SystemColors.*, SolidColorBrush, ColorConverter, BrushConverter, hex "#...")
      W3-size             non-zero numeric Thickness, CornerRadius, pixel GridLength, Width/Height/FontSize,
                          or Min/Max Width/Height outside declarative WindowSpec / ListColumn initializers
      W3-font             hardcoded FontFamily or FontWeight overrides
      W8-winforms         WinForms controls, Form/UserControl/Control subclasses, ElementHost,
                          WindowsFormsHost, MessageBox.Show, or TaskDialog.ShowDialog

    WinForms chrome of the viewer main window (src/Chrome, src/Main_Form*.vb) is out of scope.
    System common file/folder pickers (OpenFileDialog, SaveFileDialog, FolderBrowserDialog) and
    interop helpers (IWin32Window, Screen, Clipboard, DialogResult, Keys) are permitted.

    Surviving recorded exceptions live in scripts/ui-standard-allow.jsonl with exact repo-relative
    path (no wildcards), rule, finding key, ticket id, pattern, and reason. Malformed, duplicate,
    or stale allow-list entries fail the check so the list only shrinks.

.NOTES
    Exit codes (CHECK-VERDICT):
      0 - PASS (every scanned file conforms and every allow-list record is active and valid);
      1 - FAIL (one or more unapproved violations or allow-list defects);
      2 - COULD NOT VERIFY (missing allow-list, missing UI folders, no files scanned, or script error).
    The last line is `Test-UiStandard: <WORD> (..)`.
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$AllowList = '',
    [switch]$ShowAllowed,
    [int]$Limit = 60
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'Test-UiStandard' 2 'the check could not complete'
}

$Root = [IO.Path]::GetFullPath($Root)
if (-not $AllowList) { $AllowList = Join-Path $Root 'scripts\ui-standard-allow.jsonl' }
Write-Subject 'Test-UiStandard' "UI standard W2/W3/W8 source scan over src/Ui and src/FastMediaSorterCompanion/Ui; $(Get-TreeLabel $Root)"

if (-not (Test-FileDoPath -Path $AllowList -PathType Leaf)) {
    Exit-Verdict 'Test-UiStandard' 2 "allow-list not found: $AllowList"
}

$validRules = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($r in @(
    'W2-control', 'W2-template', 'W2-kit-style', 'W2-custom', 'W2-extra-view',
    'W2-window-subclass', 'W2-xaml', 'W3-colour', 'W3-size', 'W3-font', 'W8-winforms'
)) { [void]$validRules.Add($r) }

$problems = [Collections.Generic.List[string]]::new()
function Add-Problem([string]$msg) { $problems.Add($msg) }

# --- Load and validate allow-list -------------------------------------------------------------
$allowByKey = @{}
$allowAll = [Collections.Generic.List[object]]::new()
$seenAllow = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$lineNo = 0
foreach ($raw in (Read-FileDoLines -Path $AllowList)) {
    $lineNo++
    $trimmed = $raw.Trim()
    if (-not $trimmed -or $trimmed.StartsWith('#')) { continue }
    try { $rec = $trimmed | ConvertFrom-Json } catch {
        Add-Problem "allow-list line ${lineNo}: invalid JSON"
        continue
    }
    $missing = $false
    foreach ($field in 'path', 'rule', 'finding', 'ticket', 'pattern', 'reason') {
        $p = $rec.PSObject.Properties[$field]
        if (-not $p -or [string]::IsNullOrWhiteSpace([string]$p.Value)) {
            Add-Problem "allow-list line ${lineNo}: missing or empty '$field'"
            $missing = $true
        }
    }
    if ($missing) { continue }

    $relPath = ([string]$rec.path).Trim()
    $rule = ([string]$rec.rule).Trim()
    $finding = ([string]$rec.finding).Trim()
    $ticket = ([string]$rec.ticket).Trim()
    $pat = ([string]$rec.pattern)
    $reason = ([string]$rec.reason).Trim()

    if ($relPath -match '[*?\[\]\\]|^/|(^|/)\.\.(/|$)|:') {
        Add-Problem "allow-list line ${lineNo}: path '$relPath' must be an exact repo-relative forward-slash path without wildcards"
        continue
    }
    if (-not $validRules.Contains($rule)) {
        Add-Problem "allow-list line ${lineNo}: unknown rule '$rule'"
        continue
    }
    if ($ticket -notmatch '^(?:FMSWIN-\d{4}|L\d{4})$') {
        Add-Problem "allow-list line ${lineNo}: ticket '$ticket' must match FMSWIN-#### or L####"
        continue
    }
    if ($pat -match '^(\.\*|\.\+|\.)$') {
        Add-Problem "allow-list line ${lineNo}: pattern '$pat' is too broad"
        continue
    }
    try {
        $rx = [regex]::new($pat, 'IgnoreCase')
    } catch {
        Add-Problem "allow-list line ${lineNo}: pattern is not a valid regex"
        continue
    }

    $dedupeKey = "$($relPath.ToLowerInvariant())|$rule|$pat"
    if (-not $seenAllow.Add($dedupeKey)) {
        Add-Problem "allow-list line ${lineNo}: duplicate entry for '$relPath' ($rule)"
        continue
    }

    $entry = [pscustomobject]@{
        Line    = $lineNo
        Path    = $relPath
        Rule    = $rule
        Finding = $finding
        Ticket  = $ticket
        Pattern = $pat
        Rx      = $rx
        Reason  = $reason
        Hits    = 0
    }
    $allowAll.Add($entry)
    $mapKey = "$($relPath.ToLowerInvariant())|$rule"
    if (-not $allowByKey.ContainsKey($mapKey)) {
        $allowByKey[$mapKey] = [Collections.Generic.List[object]]::new()
    }
    $allowByKey[$mapKey].Add($entry)
}

function Test-Allowed([string]$relPath, [string]$rule, [string]$targetLine) {
    $mapKey = "$($relPath.ToLowerInvariant())|$rule"
    if (-not $allowByKey.ContainsKey($mapKey)) { return $null }
    foreach ($entry in $allowByKey[$mapKey]) {
        if ($entry.Rx.IsMatch($targetLine)) {
            $entry.Hits++
            return $entry
        }
    }
    return $null
}

# --- Enumerate target files -------------------------------------------------------------------
$scanRoots = @('src/Ui', 'src/FastMediaSorterCompanion/Ui')
$existingRoots = @()
foreach ($sr in $scanRoots) {
    $abs = Join-Path $Root $sr
    if (Test-FileDoPath -Path $abs -PathType Container) { $existingRoots += $abs }
}
if ($existingRoots.Count -eq 0) {
    Exit-Verdict 'Test-UiStandard' 2 'none of src/Ui or src/FastMediaSorterCompanion/Ui exists'
}

$rootPrefixLen = $Root.TrimEnd('\', '/').Length + 1
$vbFiles = [Collections.Generic.List[object]]::new()
$xamlFiles = [Collections.Generic.List[string]]::new()

foreach ($absRoot in $existingRoots) {
    foreach ($entry in (Get-FileDoFiles -Path $absRoot)) {
        $f = $entry.fullPath
        $rel = $f.Substring($rootPrefixLen).Replace('\', '/')
        if ($rel -match '(?i)(^|/)(bin|obj)/') { continue }
        $ext = [IO.Path]::GetExtension($f)
        if ($ext -ieq '.vb') {
            $vbFiles.Add([pscustomobject]@{ Full = $f; Rel = $rel })
        } elseif ($ext -ieq '.xaml') {
            $xamlFiles.Add($rel)
        }
    }
}

if ($vbFiles.Count -eq 0 -and $xamlFiles.Count -eq 0) {
    Exit-Verdict 'Test-UiStandard' 2 'no .vb or .xaml files found under target UI folders'
}

$vbFiles = @($vbFiles | Sort-Object Rel)
$xamlFiles = @($xamlFiles | Sort-Object)

$allowedHits = [Collections.Generic.List[string]]::new()
function Record-Hit([string]$rule, [string]$rel, [int]$ln, [string]$detail, [string]$rawLine) {
    $matched = Test-Allowed $rel $rule $rawLine
    if ($null -ne $matched) {
        if ($ShowAllowed) {
            $allowedHits.Add("  ALLOW [$rule/$($matched.Finding)/$($matched.Ticket)] ${rel}:${ln}: $detail")
        }
        return
    }
    Add-Problem "${rule} ${rel}:${ln}: $detail"
}

# --- W2-xaml: no private XAML under UI folders ------------------------------------------------
foreach ($rel in $xamlFiles) {
    Record-Hit 'W2-xaml' $rel 1 'private XAML file is forbidden under UI folders (XAML belongs in src/UiKit)' $rel
}

# --- Compiled regexes for VB scanning ---------------------------------------------------------
$rxStripStr = [regex]::new('"(?:""|[^"])*"')
$rxStripCmt = [regex]::new('''.*$|(?<![A-Za-z0-9_])REM(?:\s.*)?$', 'IgnoreCase')
$rxLiteralHint = [regex]::new('"(?:Kit|Dialog)\.|"#[0-9A-Fa-f]{3}')
$rxBraces = [regex]::new('[{}]')

$rxW2Control = [regex]::new(
    '\bNew\s+(?:System\.Windows\.Controls\.(?:Primitives\.)?)?(?:Button|ToggleButton|RepeatButton|CheckBox|RadioButton|TextBox|PasswordBox|RichTextBox|ComboBox|ListBox|ListView|DataGrid|TreeView|TabControl|TabItem|Slider|ProgressBar|Expander|GroupBox|Menu|MenuItem|ContextMenu|ToolBar|StatusBar|ScrollViewer|ScrollBar|Label|Calendar|DatePicker|ToolTip|Image|TextBlock|Border|Separator)\b',
    'IgnoreCase'
)
$rxW2Template = [regex]::new(
    '\b(?:ControlTemplate|DataTemplate|ItemsPanelTemplate|FrameworkElementFactory)\b|\bNew\s+(?:System\.Windows\.)?(?:Style|Trigger|DataTrigger|MultiTrigger|MultiDataTrigger)\b',
    'IgnoreCase'
)
$rxW2KitStyle = [regex]::new('"(?:Kit|Dialog)\.[A-Za-z0-9_.]+"')
$rxW2Custom = [regex]::new(
    '\bNew\s+(?:Sza\.UiKit\.Model\.)?(?:CustomSetting|CustomValueSetting|CustomPage)\b',
    'IgnoreCase'
)
$rxW2ExtraView = [regex]::new('\bExtraViewFactory\b', 'IgnoreCase')
$rxW2WinSub = [regex]::new(
    '^\s*Inherits\s+(?:(?:Sza\.UiKit\.Shell\.)?KitWindow|(?:System\.Windows\.)?Window)\b',
    'IgnoreCase'
)
$rxW3ColourCode = [regex]::new(
    '\b(?:Colors\.|Brushes\.|SystemColors\.|(?:System\.Windows\.Media\.)?Color\.From(?:Argb|Rgb|ScRgb)|(?:System\.Drawing\.)?Color\.FromArgb|System\.Drawing\.Color\.[A-Za-z]|ColorConverter|BrushConverter)\b|\bNew\s+(?:System\.Windows\.Media\.)?SolidColorBrush\b',
    'IgnoreCase'
)
$rxW3ColourHex = [regex]::new(
    '"#(?:[0-9A-Fa-f]{3}|[0-9A-Fa-f]{4}|[0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})"'
)
$rxNonZeroNum = [regex]::new('(?<![A-Za-z0-9_.])(?:[1-9]\d*(?:\.\d+)?|0\.\d*[1-9])(?![A-Za-z0-9_])')
$rxW3ThickCorner = [regex]::new(
    '\bNew\s+(?:System\.Windows\.)?(?:Thickness|CornerRadius)\s*\(([^)]*)\)',
    'IgnoreCase'
)
$rxW3GridLength = [regex]::new(
    '\bNew\s+(?:System\.Windows\.)?GridLength\s*\(([^)]*)\)',
    'IgnoreCase'
)
$rxW3DirectDim = [regex]::new(
    '\.(?:Width|Height|FontSize)\s*=\s*(?:Math\.Round\(\s*)?(?:[1-9]\d*(?:\.\d+)?|0\.\d*[1-9])',
    'IgnoreCase'
)
$rxW3MinMaxDim = [regex]::new(
    '\.(?:MinWidth|MaxWidth|MinHeight|MaxHeight)\s*=\s*(?:Math\.Round\(\s*)?(?:[1-9]\d*(?:\.\d+)?|0\.\d*[1-9])',
    'IgnoreCase'
)
$rxModelDecl = [regex]::new(
    '\bNew\s+(?:Sza\.UiKit\.Model\.)?(?:WindowSpec|ListColumn\b)',
    'IgnoreCase'
)
$rxW3Font = [regex]::new(
    '\.(?:FontFamily|FontWeight)\s*=|\bNew\s+(?:System\.Windows\.Media\.)?FontFamily\b',
    'IgnoreCase'
)
$rxW8WinForms = [regex]::new(
    '\bNew\s+(?:System\.Windows\.Forms\.)?(?:Form|UserControl|Panel|TableLayoutPanel|FlowLayoutPanel|SplitContainer|GroupBox|TabControl|TabPage|LinkLabel|MaskedTextBox|CheckedListBox|NumericUpDown|TrackBar|PictureBox|MenuStrip|ContextMenuStrip|ToolStrip|StatusStrip|NotifyIcon|WebBrowser|MonthCalendar|HScrollBar|VScrollBar|PropertyGrid|ErrorProvider|Splitter|TaskDialogPage)\b|\bNew\s+System\.Windows\.Forms\.(?:Button|CheckBox|RadioButton|Label|TextBox|RichTextBox|ComboBox|ListBox|ListView|TreeView|DataGridView|ProgressBar|ToolTip|DateTimePicker|Control)\b|^\s*Inherits\s+(?:System\.Windows\.Forms\.)?(?:Form|UserControl|Control)\b|\b(?:ElementHost|WindowsFormsHost|MessageBox\.Show|TaskDialog\.ShowDialog)\b',
    'IgnoreCase'
)

# Strict superset of every VB rule above; skips clean files before splitting into lines.
$preFilterRx = [regex]::new(
    '(?:' +
        $rxW2Control.ToString() + '|' +
        $rxW2Template.ToString() + '|' +
        $rxW2KitStyle.ToString() + '|' +
        $rxW2Custom.ToString() + '|' +
        $rxW2ExtraView.ToString() + '|' +
        $rxW2WinSub.ToString() + '|' +
        $rxW3ColourCode.ToString() + '|' +
        $rxW3ColourHex.ToString() + '|' +
        $rxW3ThickCorner.ToString() + '|' +
        $rxW3GridLength.ToString() + '|' +
        $rxW3DirectDim.ToString() + '|' +
        $rxW3MinMaxDim.ToString() + '|' +
        $rxW3Font.ToString() + '|' +
        $rxW8WinForms.ToString() +
    ')',
    'IgnoreCase, Multiline'
)

# Fast comment-stripper preserving string literals; only called on rare lines matching $rxLiteralHint.
function Get-VbActiveText([string]$line) {
    $inStr = $false
    $len = $line.Length
    for ($i = 0; $i -lt $len; $i++) {
        $ch = $line[$i]
        if ($inStr) {
            if ($ch -eq '"') {
                if ($i + 1 -lt $len -and $line[$i + 1] -eq '"') { $i++; continue }
                $inStr = $false
            }
            continue
        }
        if ($ch -eq '"') { $inStr = $true; continue }
        if ($ch -eq "'") { return $line.Substring(0, $i) }
        if (($ch -eq 'R' -or $ch -eq 'r') -and ($i + 3 -le $len) -and
            ($i -eq 0 -or [char]::IsWhiteSpace($line[$i - 1]) -or $line[$i - 1] -eq ':') -and
            [string]::Compare($line, $i, 'REM', 0, 3, [StringComparison]::OrdinalIgnoreCase) -eq 0 -and
            ($i + 3 -eq $len -or [char]::IsWhiteSpace($line[$i + 3]))) {
            return $line.Substring(0, $i)
        }
    }
    return $line
}

# --- Scan VB files ----------------------------------------------------------------------------
$vbTexts = Read-FileDoTexts -Path @($vbFiles | ForEach-Object { $_.Full }) -MaxBytes '8MB'
foreach ($item in $vbFiles) {
    $text = $vbTexts[[IO.Path]::GetFullPath($item.Full)]
    if (-not $preFilterRx.IsMatch($text)) { continue }

    $lines = $text -split "`r?`n"
    $rel = $item.Rel
    $trackBraces = $rxW3MinMaxDim.IsMatch($text)
    $braceStack = $null
    if ($trackBraces) { $braceStack = [Collections.Generic.Stack[bool]]::new() }
    $pendingModelBrace = $false

    for ($idx = 0; $idx -lt $lines.Length; $idx++) {
        $raw = $lines[$idx]
        if ([string]::IsNullOrWhiteSpace($raw)) { continue }

        $trimmed = $raw.TrimStart()
        if ($trimmed[0] -eq "'") { continue }

        $code = if ($raw.IndexOf('"') -ge 0) { $rxStripStr.Replace($raw, '""') } else { $raw }
        if ($code.IndexOf("'") -ge 0 -or $code.IndexOf('REM', [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            $code = $rxStripCmt.Replace($code, '')
        }
        if ([string]::IsNullOrWhiteSpace($code)) { continue }
        $ln = $idx + 1

        $hasModelDecl = $false
        $inModelThisLine = $false
        if ($trackBraces) {
            $hasModelDecl = $rxModelDecl.IsMatch($code)
            $inModelThisLine = $hasModelDecl -or ($braceStack.Count -gt 0 -and $braceStack.Peek())
        }

        # Only run rule checks on lines matching the combined pre-filter; update brace stack on every code line when needed.
        if ($preFilterRx.IsMatch($raw)) {
            $active = if ($raw.IndexOf('"') -ge 0 -and $rxLiteralHint.IsMatch($raw)) { Get-VbActiveText $raw } else { '' }

            # W2: controls, templates, kit style keys, Custom*, ExtraViewFactory, Window/KitWindow subclass
            $m = $rxW2Control.Match($code)
            if ($m.Success) {
                Record-Hit 'W2-control' $rel $ln "raw WPF control '$($m.Value.Trim())' (KIT_API 8.5 W2)" $raw
            }
            $m = $rxW2Template.Match($code)
            if ($m.Success) {
                Record-Hit 'W2-template' $rel $ln "inline template or style '$($m.Value.Trim())' (KIT_API 8.5 W2)" $raw
            }
            if ($active.Length -gt 0) {
                $m = $rxW2KitStyle.Match($active)
                if ($m.Success) {
                    Record-Hit 'W2-kit-style' $rel $ln "direct kit/dialog style reference $($m.Value) (KIT_API 8.5 W2)" $raw
                }
            }
            $m = $rxW2Custom.Match($code)
            if ($m.Success) {
                Record-Hit 'W2-custom' $rel $ln "custom descriptor '$($m.Value.Trim())' requires an explicit allow-list record (KIT_API 8.5 W2)" $raw
            }
            if ($rxW2ExtraView.IsMatch($code)) {
                Record-Hit 'W2-extra-view' $rel $ln 'ExtraViewFactory hand-written dialog view is forbidden (KIT_API 8.5 W2)' $raw
            }
            $m = $rxW2WinSub.Match($code)
            if ($m.Success) {
                Record-Hit 'W2-window-subclass' $rel $ln "subclassing Window/KitWindow '$($m.Value.Trim())' is forbidden (KIT_API 8.5 W1/W2)" $raw
            }

            # W3: colour literals, size literals, font literals
            $m = $rxW3ColourCode.Match($code)
            if ($m.Success) {
                Record-Hit 'W3-colour' $rel $ln "colour literal '$($m.Value.Trim())' (KIT_API 8.5 W3)" $raw
            } elseif ($active.Length -gt 0) {
                $mh = $rxW3ColourHex.Match($active)
                if ($mh.Success) {
                    Record-Hit 'W3-colour' $rel $ln "hex colour literal $($mh.Value) (KIT_API 8.5 W3)" $raw
                }
            }

            $sizeHit = $false
            foreach ($tm in $rxW3ThickCorner.Matches($code)) {
                if ($rxNonZeroNum.IsMatch($tm.Groups[1].Value)) {
                    Record-Hit 'W3-size' $rel $ln "numeric size literal in '$($tm.Value.Trim())' (KIT_API 8.5 W3)" $raw
                    $sizeHit = $true
                    break
                }
            }
            if (-not $sizeHit) {
                foreach ($gm in $rxW3GridLength.Matches($code)) {
                    $arg = $gm.Groups[1].Value
                    if ($arg.IndexOf('Star', [StringComparison]::OrdinalIgnoreCase) -lt 0 -and $rxNonZeroNum.IsMatch($arg)) {
                        Record-Hit 'W3-size' $rel $ln "pixel GridLength literal '$($gm.Value.Trim())' (KIT_API 8.5 W3)" $raw
                        $sizeHit = $true
                        break
                    }
                }
            }
            if (-not $sizeHit) {
                $dm = $rxW3DirectDim.Match($code)
                if ($dm.Success) {
                    Record-Hit 'W3-size' $rel $ln "numeric dimension literal '$($dm.Value.Trim())' (KIT_API 8.5 W3)" $raw
                    $sizeHit = $true
                } elseif (-not $inModelThisLine) {
                    $mm = $rxW3MinMaxDim.Match($code)
                    if ($mm.Success) {
                        Record-Hit 'W3-size' $rel $ln "numeric Min/Max dimension literal '$($mm.Value.Trim())' outside WindowSpec/ListColumn (KIT_API 8.5 W3)" $raw
                        $sizeHit = $true
                    }
                }
            }

            $m = $rxW3Font.Match($code)
            if ($m.Success) {
                Record-Hit 'W3-font' $rel $ln "hardcoded font override '$($m.Value.Trim())' (KIT_API 8.5 W3)" $raw
            }

            # W8: WinForms controls, forms, hosts, MessageBox.Show, TaskDialog
            $m = $rxW8WinForms.Match($code)
            if ($m.Success) {
                Record-Hit 'W8-winforms' $rel $ln "WinForms control/host/dialog '$($m.Value.Trim())' is forbidden (KIT_API 8.5 W8)" $raw
            }
        }

        if ($trackBraces) {
            if ($hasModelDecl -and $code.IndexOf('{') -lt 0) {
                $pendingModelBrace = $true
            }
            if ($code.IndexOf('{') -ge 0 -or $code.IndexOf('}') -ge 0) {
                foreach ($bm in $rxBraces.Matches($code)) {
                    if ($bm.Value -eq '{') {
                        $braceStack.Push($hasModelDecl -or $pendingModelBrace)
                        $pendingModelBrace = $false
                    } elseif ($braceStack.Count -gt 0) {
                        [void]$braceStack.Pop()
                    }
                }
            }
        }
    }
}

# --- Stale allow-list entries fail the check so the list only shrinks -------------------------
foreach ($entry in $allowAll) {
    if ($entry.Hits -eq 0) {
        Add-Problem "stale allow-list line $($entry.Line): $($entry.Path) [$($entry.Rule)/$($entry.Finding)/$($entry.Ticket)] matched nothing"
    }
}

if ($ShowAllowed -and $allowedHits.Count -gt 0) {
    $allowedHits | ForEach-Object { Write-Host $_ -ForegroundColor DarkGray }
}

$totalFiles = $vbFiles.Count + $xamlFiles.Count
$activeAllow = @($allowAll | Where-Object { $_.Hits -gt 0 }).Count

if ($problems.Count -gt 0) {
    $shown = 0
    foreach ($p in $problems) {
        if ($shown -ge $Limit) {
            Write-Host "  .. $($problems.Count - $shown) more violation(s)"
            break
        }
        Write-Host "  - $p"
        $shown++
    }
    Exit-Verdict 'Test-UiStandard' 1 "$($problems.Count) violation(s) across $totalFiles files ($activeAllow/$($allowAll.Count) allow-list active)"
}

Exit-Verdict 'Test-UiStandard' 0 "$totalFiles files scanned, $activeAllow allow-list exception(s) active"
