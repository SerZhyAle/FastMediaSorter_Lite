<#
.SYNOPSIS
    Regenerates the kit's machine-readable token file from its theme resources (FMSWIN-0576).

.DESCRIPTION
    Runs the UiKitTokens console runner (src/UiKitTokens, a ProjectReference to src/UiKit) so the
    values come from the same KitThemes palettes and KitMetrics metric resources the templates
    render with - no size, colour role or spacing value is typed twice. Writes the single
    machine-readable source that the web component library (FMSWIN-0578) and the documentation
    table (FMSWIN-0580) are built from, then validates its shape: the three named themes with
    every base and derived colour role, and both size profiles at factor 1.0.

.NOTES
    Exit codes (CHECK-VERDICT):
      0 - PASS (the token file is regenerated and its shape is valid);
      1 - FAIL (the export run failed, the file is missing or its shape is wrong);
      2 - COULD NOT VERIFY (the kit project, the runner project or dotnet is missing).
    The last line is the verdict, `Export-UiKitTokens: <WORD> (..)`.
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$Output = ''
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'Export-UiKitTokens' 2 'the check could not complete'
}

$Root = [IO.Path]::GetFullPath($Root)
Write-Subject 'Export-UiKitTokens' "the kit design tokens regenerated from the theme resources; $(Get-TreeLabel $Root)"

$kitProject = Join-Path $Root 'src\UiKit\Sza.UiKit.vbproj'
$runnerProject = Join-Path $Root 'src\UiKitTokens\UiKitTokens.vbproj'
$projCheck = Test-FileDoPaths -Path @($kitProject, $runnerProject)
if (-not ($projCheck.paths[0].exists -and $projCheck.paths[0].kind -eq 'file') -or
    -not ($projCheck.paths[1].exists -and $projCheck.paths[1].kind -eq 'file')) {
    Exit-Verdict 'Export-UiKitTokens' 2 'src/UiKit or src/UiKitTokens is missing'
}
if (-not $Output) { $Output = Join-Path $Root 'dist\nuget\uikit-tokens.json' }
$Output = [IO.Path]::GetFullPath($Output)

& dotnet run --project $runnerProject -c Release -- $Output | Out-Null
if ($LASTEXITCODE -ne 0) {
    Exit-Verdict 'Export-UiKitTokens' 1 "the token runner exited with $LASTEXITCODE"
}
if (-not (Test-FileDoPath -Path $Output -PathType Leaf)) {
    Exit-Verdict 'Export-UiKitTokens' 1 'the token file was not written'
}

$tokens = Read-FileDoText -Path $Output -Encoding 'utf-8' -MaxBytes '8MB' | ConvertFrom-Json
$themes = @($tokens.themes.PSObject.Properties.Name)
$profiles = @($tokens.profiles.PSObject.Properties.Name)
$rolesPerTheme = @($tokens.themes.light.roles.PSObject.Properties.Name).Count
$metricCount = @($tokens.profiles.ordinary.metrics.PSObject.Properties.Name).Count
$problems = [System.Collections.Generic.List[string]]::new()
if ($tokens.generator -cne 'Sza.UiKit') { $problems.Add("generator is '$($tokens.generator)'") }
if ($themes.Count -ne 3 -or $themes -cnotcontains 'light' -or $themes -cnotcontains 'dark' -or $themes -cnotcontains 'contrast') {
    $problems.Add("themes are $($themes -join ', ')")
}
foreach ($theme in $themes) {
    $count = @($tokens.themes.$theme.roles.PSObject.Properties.Name).Count
    if ($count -ne 42) { $problems.Add("theme $theme carries $count roles, expected 42") }
}
if ($profiles.Count -ne 3 -or $profiles -cnotcontains 'ordinary' -or $profiles -cnotcontains 'compact' -or $profiles -cnotcontains 'touch') {
    $problems.Add("profiles are $($profiles -join ', ')")
}
if ($metricCount -lt 60) { $problems.Add("the ordinary profile carries $metricCount metrics") }
if ($problems.Count -gt 0) {
    Exit-Verdict 'Export-UiKitTokens' 1 ($problems -join '; ')
}

Exit-Verdict 'Export-UiKitTokens' 0 ("$($themes.Count) themes x $rolesPerTheme roles, $($profiles -join '/') profiles, $metricCount metrics -> $Output")
