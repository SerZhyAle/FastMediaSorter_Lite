<#
.SYNOPSIS
    Fixture self-test of scripts/Test-KitThemeKeys.ps1: proves clean VB/XAML trees pass,
    planted unknown, wrong-case, invalid-suffix and composed keys fail across kit and UI roots, and missing,
    unparseable, or zero-reference inputs exit 2 (ticket FMSWIN-0609).

.DESCRIPTION
    Writes throw-away repository trees under %TEMP% and runs scripts/Test-KitThemeKeys.ps1 against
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
    Exit-Verdict 'KitThemeKeys' 2 'the self-test could not run'
}

Write-Subject 'KitThemeKeys' 'scripts/Test-KitThemeKeys.ps1 against throw-away kit and UI trees'

$Check = Join-Path $RepoRoot 'scripts\Test-KitThemeKeys.ps1'
if (-not (Test-FileDoPath -Path $Check -PathType Leaf)) {
    Exit-Verdict 'KitThemeKeys' 2 "check script missing: $Check"
}

$selfRes = if (Test-FileDoCliOption -Name 'query processes' -Option '--pid') { Invoke-FileDoJson -Operation 'query processes' -Arguments @('query', 'processes', '--pid', [string]$PID) -AllowExitCodes @(0) } else { $null }
$pwsh = if ($selfRes -and $selfRes.Ok -and $selfRes.Json.data -and $selfRes.Json.data.PSObject.Properties['processes'] -and @($selfRes.Json.data.processes).Count -gt 0 -and @($selfRes.Json.data.processes)[0].path) { [string](@($selfRes.Json.data.processes)[0].path) } else { (Get-Process -Id $PID).Path }
$work = Join-Path ([IO.Path]::GetTempPath()) ("fms-kit-theme-keys-" + [guid]::NewGuid().ToString('N'))

$paletteVb = @'
Namespace Host
    Public NotInheritable Class KitPalette
        Private Shared ReadOnly _baseRoles As IReadOnlyList(Of String) = New ReadOnlyCollection(Of String)(New String() {
            "SurfaceRaised",
            "TextPrimary",
            "Accent",
            "Info",
            "Success",
            "Warning",
            "Danger"
        })
        Private Shared ReadOnly _derivedRoles As IReadOnlyList(Of String) = New ReadOnlyCollection(Of String)(New String() {
            "InfoTint",
            "SuccessTint",
            "WarningTint",
            "DangerTint"
        })
    End Class
End Namespace
'@

$cleanVb = @'
' Comment mentioning "Theme.Fake" and "Theme." & tone is ignored.
REM Another comment with $"Theme.{tone}" is ignored.
Friend NotInheritable Class CleanNotice
    Sub Wire()
        Dim p As Boolean = key.StartsWith("Theme.")
        Dim a As String = "Theme.Success"
        Dim b As String = "Theme.SuccessTint"
        Dim c As String = "Theme.Accent.Color"
    End Sub
End Class
'@

$cleanXaml = @'
<ResourceDictionary>
    <!-- Comment mentioning Theme.FakeXaml and Theme.{0}
         is ignored. -->
    <Style TargetType="Border">
        <Setter Property="Background" Value="{DynamicResource Theme.TextPrimary}" />
        <Setter Property="BorderBrush" Value="{DynamicResource Theme.InfoTint.Color}" />
        <Setter Property="Tag" Value="Theme." />
    </Style>
</ResourceDictionary>
'@

$roleVb = Read-FileDoText -Path (Join-Path $RepoRoot 'src\UiKit\Theme\ThemeResources.vb') -MaxBytes '8MB'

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
    # 1. Clean VB + XAML tree passes.
    Invoke-Case 'clean VB and XAML tree passes' 0 @(
        'Test-KitThemeKeys: PASS (4 files scanned, 6 Theme.* references valid against 11 palette roles)'
    ) @{
        'src/UiKit/Host/KitPalette.vb' = $paletteVb
        'src/UiKit/Dialogs/CleanNotice.vb' = $cleanVb
        'src/UiKit/Themes/Clean.xaml' = $cleanXaml
        'src/UiKit/Theme/ThemeResources.vb' = $roleVb
    }

    # 2. Planted FMSWIN-0609 keys fail in VB.
    $badNoticeVb = @'
Friend Class BadNotice
    Function Keys() As String()
        Return New String() {"Theme.Ok", "Theme.OkBg", "Theme.InfoBg", "Theme.WarningBg", "Theme.DangerBg"}
    End Function
End Class
'@
    Invoke-Case 'planted FMSWIN-0609 unknown VB keys fail' 1 @(
        '"Theme.Ok"'
        '"Theme.OkBg"'
        '"Theme.InfoBg"'
        '"Theme.WarningBg"'
        '"Theme.DangerBg"'
        'Test-KitThemeKeys: FAIL (5 unknown theme key(s)'
    ) @{
        'src/UiKit/Host/KitPalette.vb' = $paletteVb
        'src/UiKit/Dialogs/BadNotice.vb' = $badNoticeVb
    }

    # 3. Wrong-case and bad-suffix VB keys fail.
    $badCaseSuffixVb = @'
Friend Class BadCaseSuffix
    Function Keys() As String()
        Return New String() {"Theme.success", "Theme.Success.Brush", "Theme.Ok.Color"}
    End Function
End Class
'@
    Invoke-Case 'wrong-case and bad-suffix VB keys fail' 1 @(
        '"Theme.success"'
        '"Theme.Success.Brush"'
        '"Theme.Ok.Color"'
        'Test-KitThemeKeys: FAIL (3 unknown theme key(s)'
    ) @{
        'src/UiKit/Host/KitPalette.vb' = $paletteVb
        'src/UiKit/Dialogs/BadCaseSuffix.vb' = $badCaseSuffixVb
    }

    # 4. Planted unknown XAML keys fail.
    $badXaml = @'
<ResourceDictionary>
    <Style TargetType="Border">
        <Setter Property="Background" Value="{DynamicResource Theme.NoSuchRole}" />
        <Setter Property="BorderBrush" Value="{DynamicResource Theme.Success.Extra}" />
    </Style>
</ResourceDictionary>
'@
    Invoke-Case 'planted unknown XAML keys fail' 1 @(
        "Theme.NoSuchRole"
        "Theme.Success.Extra"
        'Test-KitThemeKeys: FAIL (2 unknown theme key(s)'
    ) @{
        'src/UiKit/Host/KitPalette.vb' = $paletteVb
        'src/UiKit/Themes/Bad.xaml' = $badXaml
    }

    # 5. Planted unknown keys under src/Ui and src/FastMediaSorterCompanion/Ui fail.
    Invoke-Case 'planted unknown keys in viewer and companion UI roots fail' 1 @(
        'src/Ui/Viewer/Pages/BadPage.vb:2:'
        'src/FastMediaSorterCompanion/Ui/Pages/BadMgrPage.vb:2:'
        'Test-KitThemeKeys: FAIL (2 unknown theme key(s)'
    ) @{
        'src/UiKit/Host/KitPalette.vb' = $paletteVb
        'src/Ui/Viewer/Pages/BadPage.vb' = "Friend Class BadPage`n    Dim k = `"Theme.ViewerBad`"`nEnd Class`n"
        'src/FastMediaSorterCompanion/Ui/Pages/BadMgrPage.vb' = "Friend Class BadMgrPage`n    Dim k = `"Theme.MgrBad`"`nEnd Class`n"
    }

    # 6. Missing KitPalette.vb returns exit 2.
    Invoke-Case 'missing KitPalette.vb returns exit 2' 2 @(
        'KitPalette.vb not found'
        'Test-KitThemeKeys: COULD NOT VERIFY'
    ) @{
        'src/UiKit/Dialogs/CleanNotice.vb' = $cleanVb
    }

    # 7. Unparseable KitPalette.vb returns exit 2.
    Invoke-Case 'unparseable KitPalette.vb returns exit 2' 2 @(
        'could not parse _baseRoles'
        'Test-KitThemeKeys: COULD NOT VERIFY'
    ) @{
        'src/UiKit/Host/KitPalette.vb' = "Public Class KitPalette`nEnd Class`n"
        'src/UiKit/Dialogs/CleanNotice.vb' = $cleanVb
    }

    # 8. Zero Theme.* references returns exit 2.
    Invoke-Case 'zero Theme.* references returns exit 2' 2 @(
        'no Theme.* resource references found to verify'
        'Test-KitThemeKeys: COULD NOT VERIFY'
    ) @{
        'src/UiKit/Host/KitPalette.vb' = $paletteVb
        'src/Ui/Viewer/Pages/EmptyPage.vb' = "Friend Class EmptyPage`nEnd Class`n"
    }

    $composedVb = @'
Friend Class BadThemeKeys
    Sub Wire()
        Dim tone As NoticeTone = NoticeTone.Ok
        Dim a = "Theme." & tone.ToString()
        Dim b = "Theme." _
                + tone.ToString()
        Dim c = $"Theme.{tone}"
        Dim d = String.Concat("Theme.", tone.ToString())
        Dim e = String.Format("Theme.{0}", tone)
        Dim f = "Theme.Success" &
                suffix
    End Sub
End Class
'@
    $composedXaml = @'
<ResourceDictionary xmlns:local="clr-namespace:Fixture">
    <Style TargetType="Border">
        <Setter Property="Background"
                Value="{DynamicResource {local:ThemeKey Prefix=Theme., Role=Ok}}" />
        <Setter Property="Tag" Value="{Binding Tone, StringFormat=Theme.{0}}" />
        <Setter Property="BorderBrush" Value="{StaticResource Theme.Success{local:Suffix}}" />
    </Style>
</ResourceDictionary>
'@
    Invoke-Case 'VB and XAML composition fail outside the role mapper' 1 @(
        'src/UiKit/Theme/Other.vb:'
        'src/Ui/Viewer/Pages/Composed.vb:4: dynamic VB theme resource key'
        'src/Ui/Viewer/Pages/Composed.vb:5: dynamic VB theme resource key'
        'src/Ui/Viewer/Pages/Composed.vb:7: dynamic VB theme resource key'
        'src/Ui/Viewer/Pages/Composed.vb:8: dynamic VB theme resource key'
        'src/Ui/Viewer/Pages/Composed.vb:9: dynamic VB theme resource key'
        'src/Ui/Viewer/Pages/Composed.vb:10: dynamic VB theme resource key'
        'src/UiKit/Themes/Composed.xaml:4: dynamic XAML theme resource key'
        'src/UiKit/Themes/Composed.xaml:5: dynamic XAML theme resource key'
        'src/UiKit/Themes/Composed.xaml:6: dynamic XAML theme resource key'
        'Test-KitThemeKeys: FAIL (0 unknown theme key(s), 10 dynamic theme key(s)'
    ) @{
        'src/UiKit/Host/KitPalette.vb' = $paletteVb
        'src/UiKit/Theme/Other.vb' = $roleVb
        'src/UiKit/Theme/ThemeResources.vb' = $roleVb
        'src/Ui/Viewer/Pages/Composed.vb' = $composedVb
        'src/UiKit/Themes/Composed.xaml' = $composedXaml
    }

    Invoke-Case 'role mapper file still rejects other compositions' 1 @(
        'src/UiKit/Theme/ThemeResources.vb:'
        'Test-KitThemeKeys: FAIL (0 unknown theme key(s), 1 dynamic theme key(s)'
    ) @{
        'src/UiKit/Host/KitPalette.vb' = $paletteVb
        'src/UiKit/Theme/ThemeResources.vb' = $roleVb.Replace('    End Class', '        Private badKey As String = "Theme." & tone.ToString()' + "`n    End Class")
    }
} finally {
    Remove-FileDoItem -Path $work -Permanent -IgnoreErrors
}

if ($failures.Count -gt 0) {
    Exit-Verdict 'KitThemeKeys' 1 "$($failures.Count) case(s) wrong: $($failures -join '; ')"
}
Exit-Verdict 'KitThemeKeys' 0 "literal and role lookup passes, unknown and dynamic VB/XAML keys rejected, unavailable evidence exits 2; run=$cases skipped=0"
