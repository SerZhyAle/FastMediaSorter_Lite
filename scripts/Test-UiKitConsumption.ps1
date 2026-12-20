<#
.SYNOPSIS
    Fast static check proving the program consumes the Sza.UiKit kit as the versioned
    package from the local feed, never as source (ticket FMSWIN-0577, FMSWIN-0523 C-2).

.DESCRIPTION
    Reads the two program project files (src/Modern/FastMediaSorter.Modern.vbproj,
    src/FastMediaSorterCompanion/FastMediaSorterCompanion.vbproj), the UI test project
    (tests/Ui.Tests/Ui.Tests.vbproj), the independent native consumer project
    (tests/UiKit.NativeConsumer/UiKit.NativeConsumer.vbproj), the net48 fallback project, the repository-root
    nuget.config, build.ps1, .github/workflows/release.yml and .gitignore, and scans
    every project and solution file of the tree for references to the kit's source
    project (src/UiKit/Sza.UiKit.vbproj).

    Holds that: every consumer (src/ScheduledKit too, where the tree has it) names
    <PackageReference Include="Sza.UiKit" Version=".."> with one identical pinned version,
    equal to the <Version> of src/UiKit (the pack step produces no other one on a clean
    checkout, FMSWIN-0949), and holds no project reference to the kit's source;
    no kit source is compiled into the program (the Modern glob keeps its ..\UiKit\**
    exclude, the Companion lists no kit path - ..\UiKitHost\** is program-side host code);
    the net48 fallback lists no kit file at all; the local feed dist\nuget is registered
    additively (no <clear/>) in nuget.config and stays git-ignored; build.ps1 and
    release.yml run the pack step (scripts/Pack-UiKit.ps1) before the first restore that
    needs it; and the kit's source project is referenced only by its own side (the
    solution, the gallery src/UiKitGallery, the token generator src/UiKitTokens) - a
    reference from any other project file is a private fork.

.NOTES
    Exit codes (CHECK-VERDICT):
      0 - PASS (every consumer takes the package, the feed is registered and packed
          ahead of the builds, and no kit source is compiled into the program);
      1 - FAIL (a consumer keeps a source reference, misses the package pin or splits
          the pinned version, kit source reaches the program or the fallback, the feed
          is unregistered or cleared, the pack step is missing or ordered too late, or
          an unexpected project file references the kit's source project);
      2 - COULD NOT VERIFY (a required input file is missing or unreadable, or the
          kit-side projects are absent so the fork scan has nothing to compare against).
    The last line is `Test-UiKitConsumption: <WORD> (..)`.
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [int]$Limit = 30
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'Test-UiKitConsumption' 2 'the check could not complete'
}

$Root = [IO.Path]::GetFullPath($Root)
Write-Subject 'Test-UiKitConsumption' "kit consumed as the versioned package, no source fork; $(Get-TreeLabel $Root)"

# --- Inputs ------------------------------------------------------------------------------------

$modernPath  = Join-Path $Root 'src\Modern\FastMediaSorter.Modern.vbproj'
$compPath    = Join-Path $Root 'src\FastMediaSorterCompanion\FastMediaSorterCompanion.vbproj'
$uiTestsPath = Join-Path $Root 'tests\Ui.Tests\Ui.Tests.vbproj'
$nativeConsumerPath = Join-Path $Root 'tests\UiKit.NativeConsumer\UiKit.NativeConsumer.vbproj'
$net48Path   = Join-Path $Root 'src\FastMediaSorter.vbproj'
$nugetConfig = Join-Path $Root 'nuget.config'
$buildPs1    = Join-Path $Root 'build.ps1'
$releaseYml  = Join-Path $Root '.github\workflows\release.yml'
$gitignore   = Join-Path $Root '.gitignore'
$kitPath     = Join-Path $Root 'src\UiKit\Sza.UiKit.vbproj'
$schedPath   = Join-Path $Root 'src\ScheduledKit\Sza.ScheduledKit.vbproj'

$consumers = @($modernPath, $compPath, $uiTestsPath, $nativeConsumerPath)
if (Test-Path -LiteralPath $schedPath -PathType Leaf) { $consumers += $schedPath }

foreach ($p in @($modernPath, $compPath, $uiTestsPath, $nativeConsumerPath, $net48Path, $nugetConfig, $buildPs1, $releaseYml, $gitignore, $kitPath)) {
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) {
        Exit-Verdict 'Test-UiKitConsumption' 2 "required input missing: $($p.Substring($Root.Length + 1))"
    }
}

$problems = [Collections.Generic.List[string]]::new()

# --- Consumers: the package, not the source project -------------------------------------------

$rxPackage = '<PackageReference\s+Include="Sza\.UiKit"\s+Version="([^"]*)"'
$rxKitProjectRef = '<ProjectReference\s+Include="[^"]*Sza\.UiKit\.vbproj"'
$pinned = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($p in $consumers) {
    $rel = $p.Substring($Root.Length + 1)
    $text = [IO.File]::ReadAllText($p)
    $m = [regex]::Match($text, $rxPackage)
    if (-not $m.Success) {
        $problems.Add("${rel}: no PackageReference to Sza.UiKit - the kit must be consumed as the versioned package, not its source")
    } else {
        [void]$pinned.Add($m.Groups[1].Value)
    }
    if ([regex]::IsMatch($text, $rxKitProjectRef)) {
        $problems.Add("${rel}: project reference to the kit's source folder (src\UiKit) - a private fork of the package")
    }
}
$nativeConsumerDir = Split-Path $nativeConsumerPath -Parent
foreach ($consumerFile in Get-ChildItem -LiteralPath $nativeConsumerDir -Recurse -File | Where-Object { $_.Extension -in '.vb', '.vbproj' }) {
    $consumerText = [IO.File]::ReadAllText($consumerFile.FullName)
    if ([regex]::IsMatch($consumerText, 'InternalsVisibleTo')) {
        $rel = $consumerFile.FullName.Substring($Root.Length + 1)
        $problems.Add("${rel}: a consumer assembly must not receive an InternalsVisibleTo grant")
    }
}
if ($pinned.Count -gt 1) {
    $problems.Add("the pinned Sza.UiKit version splits across consumers: $(@($pinned | Sort-Object) -join ', ') - one version, everywhere")
}
$kitVersion = [regex]::Match([IO.File]::ReadAllText($kitPath), '<Version>\s*([^<\s]+)\s*</Version>')
if (-not $kitVersion.Success) {
    Exit-Verdict 'Test-UiKitConsumption' 2 'src\UiKit\Sza.UiKit.vbproj declares no <Version> to compare the pins with'
}
$kitVersion = $kitVersion.Groups[1].Value
foreach ($pin in $pinned) {
    if ($pin -cne $kitVersion) {
        $problems.Add("consumers pin Sza.UiKit $pin but src\UiKit is at $kitVersion - a clean checkout packs only $kitVersion and cannot restore the pin")
    }
}

# --- No kit source compiled into the program ---------------------------------------------------

$modernText = [IO.File]::ReadAllText($modernPath)
if (-not [regex]::IsMatch($modernText, 'Exclude="[^"]*\.\.\\UiKit\\\*\*')) {
    $problems.Add('src\Modern\FastMediaSorter.Modern.vbproj: the compile glob no longer excludes ..\UiKit\** - kit source would compile into the program')
}
$compText = [IO.File]::ReadAllText($compPath)
$rxIntoKitFolder = '(?i)<(?:Compile|Content|EmbeddedResource|None|Page|ApplicationDefinition|Resource)\s+Include="[^"]*\.\.\\UiKit\\'
foreach ($m in [regex]::Matches($compText, $rxIntoKitFolder)) {
    $problems.Add("src\FastMediaSorterCompanion\FastMediaSorterCompanion.vbproj: item include reaches into the kit source folder: $($m.Value)")
}

# --- The fallback consumes no kit at all -------------------------------------------------------

$net48Text = [IO.File]::ReadAllText($net48Path)
$net48Hits = [regex]::Matches($net48Text, 'uikit', 'IgnoreCase').Count
if ($net48Hits -gt 0) {
    $problems.Add("src\FastMediaSorter.vbproj: $net48Hits case-insensitive 'uikit' match(es) - the net48 fallback lists no kit file (FMSWIN-0576 criterion 8)")
}

# --- The feed: registered additively, ignored by git, packed before the builds ------------------

$nugetText = [IO.File]::ReadAllText($nugetConfig)
if (-not [regex]::IsMatch($nugetText, 'value="dist\\nuget"')) {
    $problems.Add('nuget.config: the local feed dist\nuget is not registered - no consumer can restore Sza.UiKit')
}
if ([regex]::IsMatch($nugetText, '(?s)<packageSources[^>]*>\s*<clear\s*/?>')) {
    $problems.Add('nuget.config: a <clear/> in packageSources hides machine-level sources (nuget.org included) - the feed must be additive')
}

$ignoreLines = [IO.File]::ReadAllLines($gitignore)
if (-not (@($ignoreLines | Where-Object { $_.Trim() -match '^dist/?$' }).Count)) {
    $problems.Add('.gitignore: dist/ is not ignored - the feed folder must never be committed (FMSWIN-0576: the pack script is the only writer)')
}

function IndexOf-FirstMatch([string[]]$lines, [string]$pattern) {
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match $pattern) { return $i }
    }
    return -1
}

$buildLines = [IO.File]::ReadAllLines($buildPs1)
$buildPack = IndexOf-FirstMatch $buildLines 'Pack-UiKit\.ps1'
$buildRestore = IndexOf-FirstMatch $buildLines '\$nuget restore'
if ($buildPack -lt 0) {
    $problems.Add('build.ps1: no Pack-UiKit.ps1 step - the local feed is git-ignored, so a fresh clone cannot restore Sza.UiKit')
} elseif ($buildRestore -ge 0 -and $buildPack -gt $buildRestore) {
    $problems.Add('build.ps1: the pack step runs after the first restore - the feed must exist before anything resolves Sza.UiKit')
}

$ymlLines = [IO.File]::ReadAllLines($releaseYml)
$ymlPack = IndexOf-FirstMatch $ymlLines 'Pack-UiKit\.ps1'
$ymlRestore = IndexOf-FirstMatch $ymlLines 'Restore NuGet packages'
if ($ymlPack -lt 0) {
    $problems.Add('.github\workflows\release.yml: no Pack-UiKit.ps1 step - the release checkout has no dist\nuget feed and cannot restore Sza.UiKit')
} elseif ($ymlRestore -ge 0 -and $ymlPack -gt $ymlRestore) {
    $problems.Add('.github\workflows\release.yml: the pack step runs after "Restore NuGet packages" - the feed must exist before anything resolves Sza.UiKit')
}

# --- No fork: the kit's source project is referenced only by its own side ----------------------

$allowed = @(
    'FastMediaSorter.sln'
    'src\UiKitGallery\UiKitGallery.vbproj'
    'src\UiKitTokens\UiKitTokens.vbproj'
)
$prunedDirs = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($d in @('bin', 'obj', '.git', 'packages', 'node_modules', 'TestResults', 'temp', 'dist', 'stage', '.vs')) {
    [void]$prunedDirs.Add($d)
}

function Find-ProjectFiles([string]$rootDir, [Collections.Generic.HashSet[string]]$skipDirs) {
    $found = [Collections.Generic.List[string]]::new()
    $stack = [Collections.Generic.Stack[string]]::new()
    $stack.Push($rootDir)
    while ($stack.Count -gt 0) {
        $dir = $stack.Pop()
        $di = [IO.DirectoryInfo]::new($dir)
        foreach ($entry in $di.EnumerateFileSystemInfos()) {
            $attrs = $entry.Attributes
            if (($attrs -band [IO.FileAttributes]::Directory) -ne 0) {
                if (($attrs -band [IO.FileAttributes]::ReparsePoint) -ne 0) { continue }
                if ($skipDirs.Contains($entry.Name)) { continue }
                $stack.Push($entry.FullName)
            } else {
                $ext = $entry.Extension
                if ($ext -eq '.vbproj' -or $ext -eq '.csproj' -or $ext -eq '.sln') {
                    $found.Add($entry.FullName)
                }
            }
        }
    }
    return $found
}

$projectFiles = @(Find-ProjectFiles $Root $prunedDirs)
foreach ($f in $projectFiles) {
    $rel = $f.Substring($Root.Length + 1)
    $text = [IO.File]::ReadAllText($f)
    if ($text.Contains('Sza.UiKit.vbproj') -and $allowed -cnotcontains $rel) {
        $problems.Add("${rel}: references the kit's source project - only the kit's own side (the solution, the gallery, the token generator) may do that")
    }
}
foreach ($a in $allowed) {
    $full = Join-Path $Root $a
    if (-not (Test-Path -LiteralPath $full -PathType Leaf)) {
        Exit-Verdict 'Test-UiKitConsumption' 2 "kit-side project missing, the fork scan has nothing to compare against: $a"
    }
    if (-not ([IO.File]::ReadAllText($full).Contains('Sza.UiKit.vbproj'))) {
        $problems.Add("${a}: the kit's own side no longer references the kit's source project")
    }
}

# --- Verdict ------------------------------------------------------------------------------------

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
    Exit-Verdict 'Test-UiKitConsumption' 1 "$($problems.Count) violation(s) across $($consumers.Count) consumers, the feed registration and $($projectFiles.Count) scanned project files"
}

$version = if ($pinned.Count -eq 1) { @($pinned)[0] } else { '(none)' }
Exit-Verdict 'Test-UiKitConsumption' 0 "$($consumers.Count) consumers pin Sza.UiKit $version from the local feed; no kit source in the program or the fallback; $($projectFiles.Count) project files scanned, the kit's source project named only by its own side"
