<#
.SYNOPSIS
    Offline fixture self-test for scripts/soak/Build-PortableSoakPackage.ps1 and package wrappers.
.DESCRIPTION
    Verifies PS 5.1/7 syntax, missing-input refusal (exit 2), sensitive/x86/log exclusion,
    directory and ZIP -AppSource packaging, package-manifest.json schema/redaction,
    and archive verification. Runs in <= 5 s without launching any viewer window.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. (Join-Path $repoRoot 'scripts\lib\FileDoCli.ps1')
$packager = Join-Path $repoRoot 'scripts\soak\Build-PortableSoakPackage.ps1'

$passed = 0
$failed = 0
$failures = New-Object System.Collections.Generic.List[string]

function Invoke-TestCase {
    param(
        [string]$Name,
        [scriptblock]$Body
    )
    try {
        & $Body
        $script:passed++
    } catch {
        $script:failed++
        $script:failures.Add(("{0}: {1}" -f $Name, $_.Exception.Message))
    }
}

function Assert-True {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) { throw $Message }
}

function New-MockAppDir {
    param([string]$Root)
    $dirs = @(
        $Root,
        (Join-Path $Root 'libvlc\win-x64'),
        (Join-Path $Root 'libvlc\win-x86'),
        (Join-Path $Root 'webview2\win-x64'),
        (Join-Path $Root 'companion'),
        (Join-Path $Root 'x86')
    )
    [void](New-FileDoDirectory -Path $dirs)
    $files = @(
        'FastMediaSorter_LITE.exe',
        'Magick.Native-Q8-x64.dll',
        'pdfium.dll',
        'libvlc\win-x64\libvlc.dll',
        'libvlc\win-x64\libvlccore.dll',
        'webview2\win-x64\WebView2Loader.dll',
        'LICENSE',
        # Excluded / sensitive files that MUST NOT appear in the output ZIP:
        'current.log',
        'companion.log.old',
        'FastMediaSorter_x86.exe',
        'FastMediaSorter_x86.pdb',
        'FastMediaSorterCompanion.exe',
        'secret.key',
        'user.env',
        'settings.json',
        'libvlc\win-x86\libvlc.dll',
        'companion\fms-share-worker.exe',
        'x86\libwebpdecoder.dll'
    )
    foreach ($rel in $files) {
        [void](Write-FileDoText -Path (Join-Path $Root $rel) -Text ("mock:{0}" -f $rel) -Replace)
    }
}

$workRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("fms-soak-pkg-test-{0}" -f ([Guid]::NewGuid().ToString('N').Substring(0, 10)))
[void](New-FileDoDirectory -Path $workRoot)

try {
    Invoke-TestCase -Name 'PS51AndPS7SyntaxParse' -Body {
        $scripts = @(
            'scripts\soak\Build-PortableSoakPackage.ps1',
            'scripts\soak\package\Run-Soak.ps1',
            'scripts\soak\package\Compare-SoakRuns.ps1'
        )
        foreach ($rel in $scripts) {
            $full = Join-Path $repoRoot $rel
            Assert-True (Test-FileDoPath -Path $full -PathType Leaf) ("Missing script: {0}" -f $rel)
            $tokens = $null
            $errs = $null
            [void][System.Management.Automation.Language.Parser]::ParseFile($full, [ref]$tokens, [ref]$errs)
            Assert-True ($errs.Count -eq 0) ("Parse errors in {0}: {1}" -f $rel, ($errs -join '; '))
        }
    }

    Invoke-TestCase -Name 'RefuseMissingAppSource' -Body {
        $missing = Join-Path $workRoot 'does-not-exist'
        $out = & pwsh -NoProfile -File $packager -AppSource $missing 2>&1
        Assert-True ($LASTEXITCODE -eq 2) ("Expected exit 2 for missing -AppSource, got {0}" -f $LASTEXITCODE)
        Assert-True (($out -join "`n") -match 'COULD NOT VERIFY') 'Expected COULD NOT VERIFY verdict'
    }

    Invoke-TestCase -Name 'RefuseIncompleteAppBuild' -Body {
        $badDir = Join-Path $workRoot 'bad-app'
        [void](New-FileDoDirectory -Path $badDir)
        [void](Write-FileDoText -Path (Join-Path $badDir 'FastMediaSorter_LITE.exe') -Text 'mock' -Replace)
        $out = & pwsh -NoProfile -File $packager -AppSource $badDir -SkipVersionProbe 2>&1
        Assert-True ($LASTEXITCODE -eq 2) ("Expected exit 2 for incomplete build, got {0}" -f $LASTEXITCODE)
        Assert-True (($out -join "`n") -match 'Magick\.Native-Q8-x64\.dll') 'Expected missing dependency name in verdict'
    }

    Invoke-TestCase -Name 'PackageFromDirectoryExcludesSensitiveAndVerifies' -Body {
        $mockApp = Join-Path $workRoot 'mock-app'
        New-MockAppDir -Root $mockApp
        $outZip = Join-Path $workRoot 'out-dir.zip'

        $out = & pwsh -NoProfile -File $packager -AppSource $mockApp -OutZip $outZip -SkipVersionProbe 2>&1
        Assert-True ($LASTEXITCODE -eq 0) ("Expected exit 0, got {0}: {1}" -f $LASTEXITCODE, ($out -join "`n"))
        Assert-True (Test-FileDoPath -Path $outZip -PathType Leaf) 'Output ZIP not created'
        Assert-True (Test-FileDoPath -Path ($outZip + '.sha256') -PathType Leaf) 'SHA256 sidecar not created'

        $names = @(Get-FileDoArchiveEntries -Path $outZip | ForEach-Object { $_.path.Replace('\', '/') })
        foreach ($req in @('START_HERE.md', 'Run-Soak.ps1', 'Run-Soak.cmd', 'Compare-SoakRuns.ps1', 'package-manifest.json', 'app/FastMediaSorter_LITE.exe', 'app/Magick.Native-Q8-x64.dll', 'app/libvlc/win-x64/libvlc.dll', 'soak/Invoke-PortableSoak.ps1', 'soak/New-SoakReport.ps1')) {
            Assert-True ($names -contains $req) ("Missing required ZIP entry: {0}" -f $req)
        }
        foreach ($bad in @('app/current.log', 'app/companion.log.old', 'app/FastMediaSorter_x86.exe', 'app/FastMediaSorter_x86.pdb', 'app/FastMediaSorterCompanion.exe', 'app/secret.key', 'app/user.env', 'app/settings.json', 'app/libvlc/win-x86/libvlc.dll', 'app/companion/fms-share-worker.exe', 'app/x86/libwebpdecoder.dll')) {
            Assert-True (-not ($names -contains $bad)) ("Excluded file leaked into ZIP: {0}" -f $bad)
        }
        $mOut = Join-Path $workRoot 'dir-package-manifest.json'
        Expand-FileDoArchiveEntry -ArchivePath $outZip -EntryPath 'package-manifest.json' -Destination $mOut -Replace
        $mText = Read-FileDoText -Path $mOut -MaxBytes '8MB'
        Assert-True (-not ($mText -match [regex]::Escape($workRoot))) 'Manifest leaked local source path'
        $m = $mText | ConvertFrom-Json
        Assert-True ($m.schema -eq 'fms-soak-package/v1') 'Unexpected manifest schema'
        Assert-True ($m.sourceKind -eq 'directory') 'Expected sourceKind=directory'
    }

    Invoke-TestCase -Name 'PackageFromPortableZipSource' -Body {
        $mockApp = Join-Path $workRoot 'mock-app-zipsrc'
        New-MockAppDir -Root $mockApp
        $srcZip = Join-Path $workRoot 'portable-src.zip'
        New-FileDoZip -Source $mockApp -Destination $srcZip
        $outZip = Join-Path $workRoot 'out-from-zip.zip'

        $out = & pwsh -NoProfile -File $packager -AppSource $srcZip -OutZip $outZip -SkipVersionProbe 2>&1
        Assert-True ($LASTEXITCODE -eq 0) ("Expected exit 0 from ZIP source, got {0}: {1}" -f $LASTEXITCODE, ($out -join "`n"))
        $mOut = Join-Path $workRoot 'zip-package-manifest.json'
        Expand-FileDoArchiveEntry -ArchivePath $outZip -EntryPath 'package-manifest.json' -Destination $mOut -Replace
        $m = (Read-FileDoText -Path $mOut -MaxBytes '8MB') | ConvertFrom-Json
        Assert-True ($m.sourceKind -eq 'zip') 'Expected sourceKind=zip'
    }

    Invoke-TestCase -Name 'StartupGuideCoversRequiredTopics' -Body {
        $guide = Read-FileDoText -Path (Join-Path $repoRoot 'scripts\soak\package\START_HERE.md') -MaxBytes '8MB'
        foreach ($needle in @('isolated', 'stop.request', 'Compare-SoakRuns.ps1', 'Limitations', 'Privacy', 'soak-report.md')) {
            Assert-True ($guide -match [regex]::Escape($needle)) ("START_HERE.md missing required topic: {0}" -f $needle)
        }
    }
} finally {
    if (Test-FileDoPath -Path $workRoot) {
        Remove-FileDoItem -Path $workRoot -Permanent -IgnoreErrors
    }
}

if ($failed -gt 0) {
    foreach ($f in $failures) {
        Write-Host ("  FAIL: {0}" -f $f)
    }
    Write-Host ("PortableSoakPackage: FAIL ({0} passed, {1} failed)" -f $passed, $failed)
    exit 1
}

Write-Host ("PortableSoakPackage: PASS ({0} passed, 0 failed)" -f $passed)
exit 0
