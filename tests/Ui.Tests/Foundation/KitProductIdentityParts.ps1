# Run after scripts/compile-check.ps1. Ui.Tests consumes the pinned package, so exercise
# the newly compiled reader directly before the next package is published.
#requires -Version 7.6
param([string]$ManifestPath)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot/../../.."
Add-Type -Path "$root/src/UiKit/obj/Debug/net10.0-windows/Sza.UiKit.dll"

$identity = [Sza.UiKit.About.KitProductIdentity]::Parse(@'
{
  "schemaVersion": 1, "product": "FileDO",
  "renditions": [{"surface":"app.about","path":"assets/icon.ico"}],
  "parts": [
    {"name":"FileDO Commander","exe":"filedo_commander.exe","multiWindow":true,
     "master":{"svg":"commander.svg","sha256":"abc"},
     "renditions":[{"surface":"app.about","path":"assets/commander.ico","width":64,"buildOnly":true}]},
    {"name":"Other","exe":"other.exe","renditions":[]}
  ]
}
'@)
if (!$identity.IsLoaded -or $identity.Problems.Count -or $identity.Parts.Count -ne 2) { throw 'Expected two valid parts' }
$part = $identity.FindPart('FileDO Commander')
if (!$part -or $part -ne $identity.FindPart('FILEDO_COMMANDER.EXE')) { throw 'Name and exe lookup disagree' }
if ($part.Product -cne 'FileDO Commander' -or !$part.MultiWindow -or $part.MasterSvg -cne 'commander.svg' -or
    $part.MasterSha256 -cne 'abc' -or $part.Parts.Count) { throw 'Part metadata lost' }
$about = $part.FindAboutRendition()
if ($about.Path -cne 'assets/commander.ico' -or $about.Width -ne 64 -or !$about.BuildOnly) { throw 'Wrong part artwork' }
if ($identity.FindAboutRendition().Path -cne 'assets/icon.ico' -or $identity.FindPart('Other').FindAboutRendition()) {
    throw 'Root and part renditions leaked across identities'
}
if ($identity.FindPart('unknown') -or $identity.FindPart(' ') -or $identity.FindPart($null)) { throw 'Unexpected match' }

foreach ($json in '{"schemaVersion":1}', '{"schemaVersion":1,"parts":[]}') {
    $single = [Sza.UiKit.About.KitProductIdentity]::Parse($json)
    if (!$single.IsLoaded -or $single.Parts.Count -or $single.Problems.Count) { throw 'Single product regressed' }
}
foreach ($bad in 'false', '[null,{},{"name":"Bad","exe":"bad.exe","renditions":42}]') {
    $parsed = [Sza.UiKit.About.KitProductIdentity]::Parse('{"schemaVersion":1,"product":"Root","parts":' + $bad + '}')
    if (!$parsed.IsLoaded -or $parsed.Product -cne 'Root' -or !$parsed.Problems.Count) { throw 'Lost root or diagnostics' }
}
$future = [Sza.UiKit.About.KitProductIdentity]::Parse('{"schemaVersion":2,"parts":[]}')
if ($future.IsLoaded -or $future.Parts.Count -or $future.FindPart('Other')) { throw 'Unsupported schema accepted' }

if ($ManifestPath) {
    $actual = [Sza.UiKit.About.KitProductIdentity]::LoadFromFile($ManifestPath)
    $commander = $actual.FindPart('filedo_commander.exe')
    if (!$commander -or $commander -ne $actual.FindPart('FileDO Commander') -or
        $commander.FindAboutRendition().Path -cne 'assets/commander.ico' -or
        $actual.FindAboutRendition().Path -cne 'assets/icon.ico') { throw 'FileDO artwork mismatch' }
    Write-Output 'FileDO Commander: assets/commander.ico, FileDO: assets/icon.ico'
}
Write-Output 'Product identity part checks passed.'
