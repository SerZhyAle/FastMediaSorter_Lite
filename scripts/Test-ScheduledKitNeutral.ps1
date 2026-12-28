<#
.SYNOPSIS
    Fast static gate: the scheduled-operations library names no Share Manager type and reaches the host only
    through its seam (FMSWIN-0941, FMSWIN-0927 D2 and D3).

.DESCRIPTION
    Reads src/ScheduledKit/Sza.ScheduledKit.vbproj and every source it compiles (its <Compile Include> items, in place),
    the Share Manager project, its Program.vb and its host file.

    Holds that:
      - no compiled source of the library names a Share Manager or viewer-program type outside comments:
        ShareSettings, CompanionGlobals, CompanionCommand, InstallComponentSelection, FileDoDiskManager, TrayContext,
        ManagerPageContext, ProductNames, Main_Form, KitHost, FmsWin*Host, the namespaces FastMediaSorterCompanion and
        fmsl, or a source path under src/FastMediaSorterCompanion or src/UiKitHost;
      - every program name the shared viewer files keep (Localization, AppFileLogger, App_name, Second_App_Name,
        FileManager) is declared by the library's own shims (ScheduledKitShims.vb, namespace Shims, imported by the
        library project only), and nothing outside the seam and the shims calls the bare GetSetting / SaveSetting;
      - the host interface IScheduledKitHost declares every seam member, the default host exists, and the Share Manager
        references the library, links none of its sources and installs its host in Program.Main.

.NOTES
    Exit codes (CHECK-VERDICT):
      0 - PASS;
      1 - FAIL (a forbidden name, a missing shim or seam member, a source linked twice, the install call missing);
      2 - COULD NOT VERIFY (a required file is missing).
    The last line is `Test-ScheduledKitNeutral: <WORD> (..)`.
#>
[CmdletBinding()]
param(
    [string]$Root = ''
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
$Root = [IO.Path]::GetFullPath($Root)
$check = 'Test-ScheduledKitNeutral'
Write-Subject $check "scheduled kit host-neutral sources and host seam; $(Get-TreeLabel $Root)"

$kitDir = Join-Path $Root 'src\ScheduledKit'
$kitProject = Join-Path $kitDir 'Sza.ScheduledKit.vbproj'
$managerProject = Join-Path $Root 'src\FastMediaSorterCompanion\FastMediaSorterCompanion.vbproj'
$program = Join-Path $Root 'src\FastMediaSorterCompanion\Program.vb'
$hostFile = Join-Path $kitDir 'ScheduledKitHost.vb'
$shimFile = Join-Path $kitDir 'ScheduledKitShims.vb'
$requiredFiles = @($kitProject, $managerProject, $program, $hostFile, $shimFile)
$requiredCheck = (Test-FileDoPaths -Path $requiredFiles).paths
for ($i = 0; $i -lt $requiredFiles.Count; $i++) {
    if (-not ($requiredCheck[$i].exists -and $requiredCheck[$i].kind -eq 'file')) {
        Exit-Verdict $check 2 "missing $($requiredFiles[$i].Substring($Root.Length + 1))"
    }
}

$vbTextCache = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::OrdinalIgnoreCase)
function Read-CachedText([string]$Path) {
    $fp = [IO.Path]::GetFullPath($Path)
    if (-not $vbTextCache.ContainsKey($fp)) { $vbTextCache[$fp] = Read-FileDoText -Path $fp -MaxBytes '8MB' }
    return $vbTextCache[$fp]
}

$problems = [System.Collections.Generic.List[string]]::new()
$kitText = Read-CachedText $kitProject
$sources = @(foreach ($m in [regex]::Matches($kitText, '<Compile Include="([^"]+)"')) { [IO.Path]::GetFullPath((Join-Path $kitDir $m.Groups[1].Value)) })
if ($sources.Count -eq 0) { Exit-Verdict $check 2 'the library project compiles no source' }

function Get-CodeLines([string]$Path) {
    # The code of a VB file without comments and string literals: a name in prose or in a message is not a reference.
    foreach ($line in ((Read-CachedText $Path) -split "`r?`n")) {
        $code = [regex]::Replace($line, '"([^"]|"")*"', '""')
        $quote = $code.IndexOf("'")
        if ($quote -ge 0) { $code = $code.Substring(0, $quote) }
        $code
    }
}

$sourceExists = [Collections.Generic.Dictionary[string, bool]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($row in (Test-FileDoPaths -Path $sources).paths) {
    $sourceExists[[IO.Path]::GetFullPath($row.path)] = ($row.exists -and $row.kind -eq 'file')
}

$forbidden = '\b(ShareSettings|CompanionGlobals|CompanionCommand|InstallComponentSelection|FileDoDiskManager|TrayContext|ManagerPageContext|ProductNames|Main_Form|KitHost|FmsWin\w*Host|FastMediaSorterCompanion|fmsl)\b'
$bareSetting = '(?<![\.\w])(GetSetting|SaveSetting|DeleteSetting|GetAllSettings)\s*\('
$seamFiles = @($hostFile, $shimFile | ForEach-Object { [IO.Path]::GetFullPath($_) })
foreach ($source in $sources) {
    $rel = $source.Substring($Root.Length + 1)
    if (-not $sourceExists[$source]) { $problems.Add("$rel is compiled but missing"); continue }
    if ($rel -match '^src\\(FastMediaSorterCompanion|UiKitHost)\\') { $problems.Add("$rel is a program file compiled by the library") }
    $n = 0
    foreach ($code in Get-CodeLines $source) {
        $n++
        $hit = [regex]::Match($code, $forbidden)
        if ($hit.Success) { $problems.Add("${rel}:$n names $($hit.Value)") }
        if ($seamFiles -notcontains $source) {
            $bare = [regex]::Match($code, $bareSetting)
            if ($bare.Success) { $problems.Add("${rel}:$n calls the bare $($bare.Groups[1].Value) outside the seam") }
        }
    }
}

# Every program name the shared files keep resolves to a library shim.
$shimText = Read-CachedText $shimFile
if ($kitText -notmatch '<Import Include="Sza\.ScheduledKit\.Shims"\s*/>') { $problems.Add('the library project does not import Sza.ScheduledKit.Shims') }
if ($shimText -notmatch '(?m)^Namespace Shims\b') { $problems.Add('ScheduledKitShims.vb declares no Shims namespace') }
foreach ($shim in @(
        @{ Name = 'Localization'; Pattern = 'Friend Module Localization\b' },
        @{ Name = 'AppFileLogger'; Pattern = 'Friend Module AppFileLogger\b' },
        @{ Name = 'App_name'; Pattern = 'ReadOnly Property App_name\b' },
        @{ Name = 'Second_App_Name'; Pattern = 'ReadOnly Property Second_App_Name\b' },
        @{ Name = 'FileManager'; Pattern = 'Friend Module FileManager\b' })) {
    if ($shimText -notmatch $shim.Pattern) { $problems.Add("no library shim declares $($shim.Name)") }
}
if ($shimText -match 'Public (Module|Class)') { $problems.Add('a shim is Public: consumers would see a second Localization or logger') }

# D3: the seam members, the default host and the one install call.
$hostText = Read-CachedText $hostFile
if ($hostText -notmatch 'Public Interface IScheduledKitHost\b') { $problems.Add('IScheduledKitHost is not a Public interface') }
# FMSWIN-0961: the settings pair (the engine's own switches) and the resource registry pair are separate members.
$seamMembers = @('Sub Log\(', 'ReadOnly Property UiLanguage\b', 'Function ReadSetting\(', 'Sub WriteSetting\(',
        'ReadOnly Property ProductName\b', 'ReadOnly Property SettingsApplication\b', 'ReadOnly Property SettingsSection\b',
        'ReadOnly Property ResourceRegistryApplication\b', 'ReadOnly Property ResourceRegistrySection\b',
        'Sub OpenHelp\(', 'Sub TrayStateChanged\(', 'Sub NotifyError\(',
        'Function FeatureOffered\(', 'Function FileDoSearchPlaces\(', 'ReadOnly Property AutostartEnabled\b',
        'ReadOnly Property ExchangeAvailable\b')
foreach ($member in $seamMembers) {
    if ($hostText -notmatch "(?m)^\s{4}$member") {
        $memberName = $member.Replace('\b', '').Replace('\(', '')
        $problems.Add("IScheduledKitHost lacks $memberName")
    }
}
if ($hostText -notmatch 'Public Class DefaultScheduledKitHost\b') { $problems.Add('no DefaultScheduledKitHost') }

$managerText = Read-CachedText $managerProject
if ($managerText -notmatch '<ProjectReference Include="\.\.\\ScheduledKit\\Sza\.ScheduledKit\.vbproj"\s*/>') { $problems.Add('the Share Manager does not reference the library') }
$managerDir = Split-Path $managerProject -Parent
$managerLinks = @(foreach ($m in [regex]::Matches($managerText, '<Compile Include="([^"*]+)"')) { [IO.Path]::GetFullPath((Join-Path $managerDir $m.Groups[1].Value)) })
foreach ($source in $sources) {
    if ($managerLinks -contains $source) { $problems.Add("the Share Manager still links $($source.Substring($Root.Length + 1))") }
}
if ($managerText -match 'PackageReference Include="SSH\.NET"') { $problems.Add('the Share Manager still names SSH.NET itself') }
$installs = @([regex]::Matches((Read-CachedText $program), '(?m)^\s*ShareManagerScheduledHost\.Install\(\)'))
if ($installs.Count -ne 1) { $problems.Add("Program.vb calls ShareManagerScheduledHost.Install() $($installs.Count) times (expected 1)") }

if ($problems.Count -gt 0) {
    foreach ($p in $problems | Select-Object -First 40) { Write-Host "  $p" }
    Exit-Verdict $check 1 "$($problems.Count) problem(s) in $($sources.Count) library sources"
}
Exit-Verdict $check 0 "$($sources.Count) library sources host-neutral; seam has $($seamMembers.Count) members; Share Manager references the library and installs its host"
