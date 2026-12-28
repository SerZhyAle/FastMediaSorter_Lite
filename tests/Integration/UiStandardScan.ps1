<#
.SYNOPSIS
    Fixture self-test of scripts/Test-UiStandard.ps1: proves the check passes on clean UI trees,
    fails on planted W2/W3/W8 violations, honours valid allow-list entries, rejects stale or
    malformed allow-list entries, and returns exit 2 on missing inputs (ticket FMSWIN-0536).

.DESCRIPTION
    Writes throw-away repository trees under %TEMP% and runs scripts/Test-UiStandard.ps1 against
    each as a child process with -Root. Nothing in the repository is mutated.

    Ends in the shared one-line verdict (CHECK-VERDICT): exit 0 PASS / 1 FAIL / 2 COULD NOT VERIFY.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $RepoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $RepoRoot 'scripts\lib\FileDoCli.ps1')

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'UiStandardScan' 2 'the self-test could not run'
}

Write-Subject 'UiStandardScan' 'scripts/Test-UiStandard.ps1 against throw-away UI trees'

$Check = Join-Path $RepoRoot 'scripts\Test-UiStandard.ps1'
if (-not (Test-FileDoPath -Path $Check -PathType Leaf)) {
    Exit-Verdict 'UiStandardScan' 2 "check script missing: $Check"
}

$selfRes = if (Test-FileDoCliOption -Name 'query processes' -Option '--pid') { Invoke-FileDoJson -Operation 'query processes' -Arguments @('query', 'processes', '--pid', [string]$PID) -AllowExitCodes @(0) } else { $null }
$pwsh = if ($selfRes -and $selfRes.Ok -and $selfRes.Json.data -and $selfRes.Json.data.PSObject.Properties['processes'] -and @($selfRes.Json.data.processes).Count -gt 0 -and @($selfRes.Json.data.processes)[0].path) { [string](@($selfRes.Json.data.processes)[0].path) } else { (Get-Process -Id $PID).Path }
$work = Join-Path ([IO.Path]::GetTempPath()) ("fms-ui-standard-scan-" + [guid]::NewGuid().ToString('N'))

$cleanPage = @'
Option Explicit On
Option Strict On

Imports System.Windows.Forms
Imports Sza.UiKit.Model

' Comments mentioning New Button, Colors.Red, "#FF0000", "Kit.TextBox", MessageBox.Show are ignored.
REM New TextBox and Brushes.Black in REM comment are also ignored.
Friend NotInheritable Class CleanSamplePage
    Friend Shared Function Spec() As WindowSpec
        Dim note As String = "New Button and Colors.Red and MessageBox.Show in plain text"
        Dim dlg As New OpenFileDialog()
        Dim col As New ListColumn(Of String)("name", "Name", Function(x) x) With {
            .MinWidth = 120,
            .MaxWidth = 360
        }
        Dim rowDef As New RowDefinition With {.Height = New GridLength(1.0, GridUnitType.Star)}
        Dim pad As New Thickness(metrics.Gap, 0, metrics.Gap, 0)
        Return New WindowSpec("sample", Function() "Sample", Nothing) With {
            .MinWidth = 720,
            .MinHeight = 480
        }
    End Function
End Class
'@

$outOfScopeChrome = @'
Imports System.Windows.Forms
Friend Class MainChromeSample
    Inherits Form
    Private _b As New Button()
    Private _c As System.Drawing.Color = System.Drawing.Color.FromArgb(1, 2, 3)
End Class
'@

$failures = [Collections.Generic.List[string]]::new()
$cases = 0

function Invoke-Case([string]$name, [int]$expectedCode, [string[]]$expectedFragments, [hashtable]$files) {
    $script:cases++
    $root = Join-Path $work "case$script:cases"
    [void](New-FileDoDirectory -Path $root)
    foreach ($key in $files.Keys) {
        $val = $files[$key]
        $full = Join-Path $root $key
        if ($null -eq $val) { continue }
        if ($val -eq '<DIR>') {
            [void](New-FileDoDirectory -Path $full)
            continue
        }
        [void](Write-FileDoText -Path $full -Text ([string]$val) -Replace)
    }

    $out = @(& $pwsh -NoProfile -File $Check -Root $root 2>&1 | ForEach-Object { "$_" })
    $got = $LASTEXITCODE
    $text = $out -join "`n"
    $missing = @($expectedFragments | Where-Object { -not $text.Contains($_) })
    if ($got -eq $expectedCode -and $missing.Count -eq 0) {
        Write-Host "  ok    $name" -ForegroundColor Green
    } else {
        Write-Host "  WRONG $name (wanted exit $expectedCode, got exit $got; missing: $($missing -join ' | '))" -ForegroundColor Red
        $out | ForEach-Object { Write-Host "        $_" }
        $failures.Add($name)
    }
}

try {
    # 1. Clean declared tree (with comments, string mentions, WindowSpec/ListColumn widths, Star GridLength,
    #    metrics Thickness, OpenFileDialog, and out-of-scope WinForms chrome under src/Chrome) passes.
    Invoke-Case 'clean tree and out-of-scope chrome pass' 0 @(
        'Test-UiStandard: PASS (1 files scanned, 0 allow-list exception(s) active)'
    ) @{
        'scripts/ui-standard-allow.jsonl' = "# empty allow-list`n"
        'src/Ui/Viewer/Pages/CleanSamplePage.vb' = $cleanPage
        'src/Chrome/MainChromeSample.vb' = $outOfScopeChrome
    }

    # 2. All W2 rules fire on planted examples.
    $w2Bad = @'
Friend Class BadW2
    Inherits KitWindow
    Sub Build()
        Dim b As New Button()
        Dim ct As New ControlTemplate()
        b.SetResourceReference(Button.StyleProperty, "Kit.FlatCommand")
        Dim cs As New CustomSetting("x", "y")
        Dim d = New EditorDialog("d", "t") With {.ExtraViewFactory = Function() Nothing}
    End Sub
End Class
'@
    Invoke-Case 'W2 rules fail on planted control, template, style, custom, ExtraViewFactory, KitWindow subclass, and private XAML' 1 @(
        'W2-window-subclass src/Ui/Viewer/Pages/BadW2.vb:2:'
        'W2-control src/Ui/Viewer/Pages/BadW2.vb:4:'
        'W2-template src/Ui/Viewer/Pages/BadW2.vb:5:'
        'W2-kit-style src/Ui/Viewer/Pages/BadW2.vb:6:'
        'W2-custom src/Ui/Viewer/Pages/BadW2.vb:7:'
        'W2-extra-view src/Ui/Viewer/Pages/BadW2.vb:8:'
        'W2-xaml src/Ui/Viewer/Pages/BadView.xaml:1:'
        'Test-UiStandard: FAIL'
    ) @{
        'scripts/ui-standard-allow.jsonl' = ""
        'src/Ui/Viewer/Pages/BadW2.vb' = $w2Bad
        'src/Ui/Viewer/Pages/BadView.xaml' = '<ResourceDictionary />'
    }

    # 3. All W3 rules fire on planted colour, size, and font literals.
    $w3Bad = @'
Friend Class BadW3
    Sub Build()
        Dim c1 = Color.FromRgb(32, 32, 32)
        Dim c2 = Brushes.Red
        Dim c3 = "#112233"
        Dim t1 = New Thickness(8, 0, 8, 0)
        Dim cr = New CornerRadius(4)
        Dim gl = New GridLength(180)
        Dim box = New ContentControl With {.Width = 200, .MinWidth = 120}
        Dim host = New ContentControl With {.MinWidth = 140}
        host.FontFamily = New FontFamily("Segoe UI")
    End Sub
End Class
'@
    Invoke-Case 'W3 rules fail on planted colour, hex, Thickness, CornerRadius, GridLength, Width, MinWidth, and FontFamily literals' 1 @(
        'W3-colour src/FastMediaSorterCompanion/Ui/Pages/BadW3.vb:3:'
        'W3-colour src/FastMediaSorterCompanion/Ui/Pages/BadW3.vb:4:'
        'W3-colour src/FastMediaSorterCompanion/Ui/Pages/BadW3.vb:5:'
        'W3-size src/FastMediaSorterCompanion/Ui/Pages/BadW3.vb:6:'
        'W3-size src/FastMediaSorterCompanion/Ui/Pages/BadW3.vb:7:'
        'W3-size src/FastMediaSorterCompanion/Ui/Pages/BadW3.vb:8:'
        'W3-size src/FastMediaSorterCompanion/Ui/Pages/BadW3.vb:9:'
        'W3-size src/FastMediaSorterCompanion/Ui/Pages/BadW3.vb:10:'
        'W3-font src/FastMediaSorterCompanion/Ui/Pages/BadW3.vb:11:'
        'Test-UiStandard: FAIL'
    ) @{
        'scripts/ui-standard-allow.jsonl' = ""
        'src/FastMediaSorterCompanion/Ui/Pages/BadW3.vb' = $w3Bad
    }

    # 4. W8 rule fires on WinForms controls, Form subclass, hosts, MessageBox.Show, and TaskDialog.ShowDialog.
    $w8Bad = @'
Friend Class BadW8
    Inherits Form
    Sub Build()
        Dim b As New System.Windows.Forms.Button()
        Dim p As New Panel()
        Dim h1 As New WindowsFormsHost()
        Dim h2 As New ElementHost()
        MessageBox.Show("hi")
        TaskDialog.ShowDialog(Nothing, New TaskDialogPage())
    End Sub
End Class
'@
    Invoke-Case 'W8 rule fails on WinForms Form, controls, hosts, MessageBox.Show, and TaskDialog' 1 @(
        'W8-winforms src/Ui/Viewer/Pages/BadW8.vb:2:'
        'W8-winforms src/Ui/Viewer/Pages/BadW8.vb:4:'
        'W8-winforms src/Ui/Viewer/Pages/BadW8.vb:5:'
        'W8-winforms src/Ui/Viewer/Pages/BadW8.vb:6:'
        'W8-winforms src/Ui/Viewer/Pages/BadW8.vb:7:'
        'W8-winforms src/Ui/Viewer/Pages/BadW8.vb:8:'
        'W8-winforms src/Ui/Viewer/Pages/BadW8.vb:9:'
        'Test-UiStandard: FAIL'
    ) @{
        'scripts/ui-standard-allow.jsonl' = ""
        'src/Ui/Viewer/Pages/BadW8.vb' = $w8Bad
    }

    # 5. Valid allow-list entry admits its exact line and passes.
    Invoke-Case 'valid allow-list record admits its exact line and passes' 0 @(
        'Test-UiStandard: PASS (1 files scanned, 1 allow-list exception(s) active)'
    ) @{
        'scripts/ui-standard-allow.jsonl' = '{"path":"src/Ui/Viewer/Pages/StatusPane.vb","rule":"W2-control","finding":"K-07","ticket":"FMSWIN-0528","pattern":"_status\\s*=\\s*New\\s+TextBlock\\b","reason":"Recognised per-pane status text."}'
        'src/Ui/Viewer/Pages/StatusPane.vb' = "Friend Class StatusPane`n    Dim _status = New TextBlock()`nEnd Class`n"
    }

    # 6. Stale allow-list entry (matches nothing) fails so the allow-list shrinks.
    Invoke-Case 'stale allow-list record fails' 1 @(
        'stale allow-list line 1:'
        'Test-UiStandard: FAIL'
    ) @{
        'scripts/ui-standard-allow.jsonl' = '{"path":"src/Ui/Viewer/Pages/CleanSamplePage.vb","rule":"W2-control","finding":"K-01","ticket":"FMSWIN-0528","pattern":"New\\s+Button\\b","reason":"Already removed."}'
        'src/Ui/Viewer/Pages/CleanSamplePage.vb' = $cleanPage
    }

    # 7. Malformed, wildcard, broad-pattern, bad-ticket, unknown-rule, and duplicate allow-list entries fail.
    $badAllow = @(
        'not json'
        '{"path":"src/Ui/*.vb","rule":"W2-control","finding":"K-01","ticket":"FMSWIN-0528","pattern":"New\\s+Button","reason":"Wildcard path."}'
        '{"path":"src/Ui/Viewer/Pages/CleanSamplePage.vb","rule":"W9-fake","finding":"K-01","ticket":"FMSWIN-0528","pattern":"New\\s+Button","reason":"Unknown rule."}'
        '{"path":"src/Ui/Viewer/Pages/CleanSamplePage.vb","rule":"W2-control","finding":"K-01","ticket":"BAD-1","pattern":"New\\s+Button","reason":"Bad ticket."}'
        '{"path":"src/Ui/Viewer/Pages/CleanSamplePage.vb","rule":"W2-control","finding":"K-01","ticket":"FMSWIN-0528","pattern":".*","reason":"Too broad."}'
        '{"path":"src/Ui/Viewer/Pages/CleanSamplePage.vb","rule":"W2-control","finding":"K-01","ticket":"FMSWIN-0528","pattern":"New\\s+Button"}'
        '{"path":"src/Ui/Viewer/Pages/StatusPane.vb","rule":"W2-control","finding":"K-07","ticket":"FMSWIN-0528","pattern":"_status\\s*=\\s*New\\s+TextBlock\\b","reason":"First."}'
        '{"path":"src/Ui/Viewer/Pages/StatusPane.vb","rule":"W2-control","finding":"K-07","ticket":"FMSWIN-0528","pattern":"_status\\s*=\\s*New\\s+TextBlock\\b","reason":"Duplicate."}'
    ) -join "`n"
    Invoke-Case 'malformed, wildcard, broad, unknown-rule, bad-ticket, and duplicate allow-list records fail' 1 @(
        'allow-list line 1: invalid JSON'
        'allow-list line 2: path'
        'allow-list line 3: unknown rule'
        'allow-list line 4: ticket'
        'allow-list line 5: pattern'
        'allow-list line 6: missing or empty'
        'allow-list line 8: duplicate entry'
        'Test-UiStandard: FAIL'
    ) @{
        'scripts/ui-standard-allow.jsonl' = $badAllow
        'src/Ui/Viewer/Pages/StatusPane.vb' = "Friend Class StatusPane`n    Dim _status = New TextBlock()`nEnd Class`n"
    }

    # 8. Missing allow-list file is COULD NOT VERIFY (exit 2).
    Invoke-Case 'missing allow-list returns exit 2' 2 @(
        'allow-list not found'
        'Test-UiStandard: COULD NOT VERIFY'
    ) @{
        'src/Ui/Viewer/Pages/CleanSamplePage.vb' = $cleanPage
    }

    # 9. Missing UI target folders is COULD NOT VERIFY (exit 2).
    Invoke-Case 'missing target UI folders returns exit 2' 2 @(
        'none of src/Ui or src/FastMediaSorterCompanion/Ui exists'
        'Test-UiStandard: COULD NOT VERIFY'
    ) @{
        'scripts/ui-standard-allow.jsonl' = ""
    }

    # 10. Empty UI folder (no .vb/.xaml files) is COULD NOT VERIFY (exit 2).
    Invoke-Case 'empty UI folder returns exit 2' 2 @(
        'no .vb or .xaml files found'
        'Test-UiStandard: COULD NOT VERIFY'
    ) @{
        'scripts/ui-standard-allow.jsonl' = ""
        'src/Ui' = '<DIR>'
    }
} finally {
    Remove-FileDoItem -Path $work -Permanent -IgnoreErrors
}

if ($failures.Count -gt 0) {
    Exit-Verdict 'UiStandardScan' 1 "$($failures.Count) case(s) wrong: $($failures -join '; ')"
}
Exit-Verdict 'UiStandardScan' 0 "the check passes clean trees, catches every W2/W3/W8 violation, enforces allow-list rules, and exits 2 on missing inputs; run=$cases skipped=0"
