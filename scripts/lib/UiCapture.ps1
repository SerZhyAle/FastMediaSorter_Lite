# Shared helpers for UI kit layout, capture and gallery scripts.
# Library only: caller scripts dot-source scripts/lib/Verdict.ps1 themselves.
if (-not (Get-Command Remove-FileDoItem -ErrorAction SilentlyContinue) -or -not (Get-Command New-FileDoDirectory -ErrorAction SilentlyContinue) -or -not (Get-Command Get-FileDoInfo -ErrorAction SilentlyContinue) -or -not (Get-Command Get-FileDoProcesses -ErrorAction SilentlyContinue) -or -not (Get-Command Test-FileDoPath -ErrorAction SilentlyContinue) -or -not (Get-Command Read-FileDoText -ErrorAction SilentlyContinue) -or -not (Get-Command Write-FileDoText -ErrorAction SilentlyContinue)) {
    $fileDoHelper = Join-Path $PSScriptRoot 'FileDoCli.ps1'
    # bootstrap before FileDoCli is loaded
    if (Test-Path -LiteralPath $fileDoHelper -PathType Leaf) { . $fileDoHelper }
}

function Split-UiList {
    param($Values)
    @($Values | Where-Object { $_ } | ForEach-Object { "$_" -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
}

function Get-UiWindowPrograms {
    [ordered]@{
        viewer  = @('settings', 'files', 'editor', 'ask', 'hotkeys', 'photo-compare', 'my-devices')
        manager = @('share-main', 'scheduled-manager', 'scheduled-history', 'exchange-server', 'offered-screen')
        fixture = @('kit-fixture')
    }
}

function Get-UiWindowProgram {
    param([Parameter(Mandatory)][string]$WindowId)
    if ($WindowId -eq 'viewer') { return 'viewer' }
    # Declared by both catalogs; the captured program is Share Manager (not a layout-run window).
    if ($WindowId -eq 'external-control') { return 'manager' }
    $programs = Get-UiWindowPrograms
    foreach ($prog in $programs.Keys) {
        if ($WindowId -in $programs[$prog]) { return $prog }
    }
    throw "unknown window id: $WindowId"
}

function Get-UiCaptureName {
    param(
        [Parameter(Mandatory)][string]$Window,
        [Parameter(Mandatory)][string]$Entry,
        [Parameter(Mandatory)][string]$State,
        [Parameter(Mandatory)][string]$Set,
        [Parameter(Mandatory)][string]$Language,
        [Parameter(Mandatory)][string]$Theme,
        [Parameter(Mandatory)][int]$Scale,
        [Parameter(Mandatory)][string]$UiProfile
    )
    $safeState = $State -replace ':', '-'
    $fields = @($Window, $Entry, $safeState, $Set, $Language, $Theme, "$Scale", $UiProfile)
    foreach ($f in $fields) {
        if ([string]::IsNullOrWhiteSpace($f) -or $f.Contains('__')) {
            throw "invalid capture name field: '$f'"
        }
    }
    ($fields -join '__') + '.png'
}

function ConvertFrom-UiCaptureName {
    param([Parameter(Mandatory)][string]$FileName)
    $leaf = [System.IO.Path]::GetFileName($FileName)
    if ($leaf -notmatch '\.png$') { return $null }
    $stem = $leaf.Substring(0, $leaf.Length - 4)
    $parts = $stem.Split([string[]]@('__'), [System.StringSplitOptions]::None)
    if ($parts.Count -ne 8) { return $null }
    foreach ($p in $parts) {
        if ([string]::IsNullOrWhiteSpace($p)) { return $null }
    }
    if ($parts[6] -notmatch '^\d+$') { return $null }
    if ($parts[7] -notin 'compact', 'ordinary') { return $null }
    [pscustomobject]@{
        window   = $parts[0]
        entry    = $parts[1]
        state    = $parts[2]
        set      = $parts[3]
        language = $parts[4]
        theme    = $parts[5]
        scale    = [int]$parts[6]
        profile  = $parts[7]
    }
}

# What the layout walk did not judge, by name (KIT_API 7.6: never dropped), from the rows of its summary file: one
# line per window, entry and state with the sets and the scene count, and one line per entry that got no scene at
# all. Scenes and Entries are the two counts of the verdict detail.
function Get-UiNotApplicableReport {
    param([object[]]$Rows)
    $lines = [System.Collections.Generic.List[string]]::new()
    $scenes = 0
    $entries = 0
    foreach ($row in @($Rows | Where-Object { $_ })) {
        $name = if ($row.entry -eq '-') { $row.window } else { "$($row.window)/$($row.entry)" }
        $skipped = @($row.notApplicableScenes | Where-Object { $_ })
        if (-not $skipped.Count) {
            if ($row.notApplicable) {
                $why = if ($row.entry -eq '-') { 'no page or dialog' } else { 'no scene in the requested sets' }
                $lines.Add("NOT APPLICABLE ${name}: $why")
                $entries++
            }
            continue
        }
        foreach ($group in ($skipped | Group-Object -Property state)) {
            $count = [int]($group.Group | Measure-Object -Property scenes -Sum).Sum
            $sets = @($group.Group | ForEach-Object { $_.set } | Sort-Object -Unique) -join ', '
            $scenes += $count
            $lines.Add("NOT APPLICABLE $name state $($group.Name) (sets $sets): $count scenes")
        }
    }
    [pscustomobject]@{ Lines = $lines.ToArray(); Scenes = $scenes; Entries = $entries }
}

function Resolve-UiTestAssembly {
    param(
        [Parameter(Mandatory)][string]$RepoRoot,
        [string]$ExplicitPath = ''
    )
    if (-not [string]::IsNullOrWhiteSpace($ExplicitPath)) {
        $resolved = [System.IO.Path]::GetFullPath($ExplicitPath, (Get-Location).ProviderPath)
        if (Test-FileDoPath -Path $resolved -PathType Leaf) { return $resolved }
        return $null
    }
    $candidates = @(
        (Join-Path $RepoRoot 'tests\Ui.Tests\bin\Release\net10.0-windows10.0.19041\Ui.Tests.dll'),
        (Join-Path $RepoRoot 'tests\Ui.Tests\bin\Debug\net10.0-windows10.0.19041\Ui.Tests.dll'),
        (Join-Path $RepoRoot 'Ui.Tests.dll')
    ) | Where-Object { Test-FileDoPath -Path $_ -PathType Leaf }
    if (-not $candidates) { return $null }
    return ($candidates | Sort-Object {
        $mt = [string](Get-FileDoInfo -Path $_).modTime
        $dt = [DateTimeOffset]::MinValue
        # Native timestamp fallback only when FileDO info omits modTime.
        if ($mt -and [DateTimeOffset]::TryParse($mt, [ref]$dt)) { $dt.UtcDateTime } else { [IO.File]::GetLastWriteTimeUtc($_) }
    } -Descending | Select-Object -First 1)
}

function Test-DotnetSdkAvailable {
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $cmd) { return $false }
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $sdks = @(& $cmd.Source --list-sdks 2>$null | Where-Object { -not [string]::IsNullOrWhiteSpace("$_") })
        return ($LASTEXITCODE -eq 0 -and $sdks.Count -gt 0)
    } catch {
        return $false
    } finally {
        $ErrorActionPreference = $prevEap
    }
}

function Invoke-UiTestAssemblyDirect {
    param(
        [Parameter(Mandatory)][string]$AssemblyPath,
        [Parameter(Mandatory)][string]$Filter,
        [Parameter(Mandatory)][string]$Variable,
        [Parameter(Mandatory)][string]$RequestPath,
        [Parameter(Mandatory)][string]$LogPath,
        [Parameter(Mandatory)][string]$RepoRoot,
        [ref]$ExitCode
    )
    $targetType = if ($Filter -match 'ShownCapture') {
        'Ui.Tests.ShownCapture'
    } elseif ($Filter -match 'ReviewCapture') {
        'Ui.Tests.ReviewCapture'
    } else {
        throw "direct Ui.Tests assembly execution supports only ShownCapture or ReviewCapture filters, got: $Filter"
    }

    $fullAsm = [System.IO.Path]::GetFullPath($AssemblyPath)
    $binDir = Split-Path -Parent $fullAsm
    $logDir = Split-Path -Parent $LogPath
    if ($logDir) { New-FileDoDirectory -Path $logDir | Out-Null }
    $runnerId = [guid]::NewGuid().ToString('N')
    $runnerPath = Join-Path $logDir "ui-direct-$runnerId.ps1"
    $csPath = Join-Path $logDir "ui-direct-$runnerId.cs"

    $qVar = $Variable.Replace("'", "''")
    $qReq = $RequestPath.Replace("'", "''")
    $qAsm = $fullAsm.Replace("'", "''")
    $qBin = $binDir.Replace("'", "''")
    $qRoot = $RepoRoot.Replace("'", "''")
    $qType = $targetType.Replace("'", "''")
    $qCs = $csPath.Replace("'", "''")

    $loaderCs = @'
using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

public static class FmsUiDirectLoader {
    private static AssemblyDependencyResolver _resolver;
    private static string _binDir;
    private static bool _hooked;
    private static readonly object _gate = new object();

    public static Assembly InstallAndLoad(string assemblyPath, string binDir) {
        lock (_gate) {
            _resolver = new AssemblyDependencyResolver(assemblyPath);
            _binDir = binDir;
            if (!_hooked) {
                AssemblyLoadContext.Default.Resolving += OnResolving;
                AssemblyLoadContext.Default.ResolvingUnmanagedDll += OnResolvingUnmanaged;
                _hooked = true;
            }
        }
        return AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
    }

    private static Assembly OnResolving(AssemblyLoadContext ctx, AssemblyName name) {
        if (name == null || string.IsNullOrEmpty(name.Name)) return null;
        string resolved = _resolver != null ? _resolver.ResolveAssemblyToPath(name) : null;
        if (!string.IsNullOrEmpty(resolved) && File.Exists(resolved)) {
            return ctx.LoadFromAssemblyPath(resolved);
        }
        if (!string.IsNullOrEmpty(_binDir)) {
            string candidate = Path.Combine(_binDir, name.Name + ".dll");
            if (File.Exists(candidate)) return ctx.LoadFromAssemblyPath(candidate);
        }
        return null;
    }

    private static IntPtr OnResolvingUnmanaged(Assembly loadingAsm, string name) {
        if (string.IsNullOrEmpty(name)) return IntPtr.Zero;
        string resolved = _resolver != null ? _resolver.ResolveUnmanagedDllToPath(name) : null;
        if (!string.IsNullOrEmpty(resolved) && File.Exists(resolved)) {
            return NativeLibrary.Load(resolved);
        }
        if (!string.IsNullOrEmpty(_binDir)) {
            string leaf = name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name : name + ".dll";
            string candidate = Path.Combine(_binDir, leaf);
            if (File.Exists(candidate)) return NativeLibrary.Load(candidate);
        }
        return IntPtr.Zero;
    }
}
'@

    $runnerBody = @"
`$ErrorActionPreference = 'Stop'
[System.Environment]::SetEnvironmentVariable('$qVar', '$qReq', 'Process')
[AppContext]::SetData('APP_CONTEXT_BASE_DIRECTORY', '$qBin')
Add-Type -AssemblyName PresentationFramework, WindowsBase, PresentationCore, UIAutomationClient, UIAutomationTypes, System.Windows.Forms
Add-Type -Path '$qCs'
try {
    `$asm = [FmsUiDirectLoader]::InstallAndLoad('$qAsm', '$qBin')
    # isolated child runner without FileDoCli
    if (-not (Test-Path -LiteralPath (Join-Path '$qRoot' 'FastMediaSorter.sln'))) {
        `$rrType = `$asm.GetType('Ui.Tests.RepoRoot', `$false)
        if (`$rrType) {
            `$field = `$rrType.GetField('_cached', [System.Reflection.BindingFlags]'Static,NonPublic')
            if (`$field) { `$field.SetValue(`$null, '$qRoot') }
        }
    }
    `$t = `$asm.GetType('$qType', `$true)
    `$inst = [Activator]::CreateInstance(`$t)
    `$inst.Render()
    Write-Output 'Passed! - Failed: 0, Passed: 1, Skipped: 0, Total: 1'
    exit 0
} catch {
    Write-Output (`$_ | Out-String)
    exit 1
}
"@
    [void](Write-FileDoText -Path $csPath -Text $loaderCs -Replace -Encoding 'utf-8')
    [void](Write-FileDoText -Path $runnerPath -Text $runnerBody -Replace -Encoding 'utf-8')
    $selfProc = Get-FileDoProcesses | Where-Object { [int]$_.pid -eq $PID } | Select-Object -First 1
    # Native fallback only when FileDO process entry omits path.
    $pwshExe = if ($selfProc -and $selfProc.path) { [string]$selfProc.path } else { (Get-Process -Id $PID).Path }
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $pwshExe -NoProfile -Sta -File $runnerPath *> $LogPath
        if ($null -ne $ExitCode) { $ExitCode.Value = $LASTEXITCODE }
    } finally {
        $ErrorActionPreference = $prevEap
        Remove-FileDoItem -Path $runnerPath -Permanent -IgnoreErrors
        Remove-FileDoItem -Path $csPath -Permanent -IgnoreErrors
    }
    if (Test-FileDoPath -Path $LogPath) {
        return Read-FileDoText -Path $LogPath
    }
    return ''
}

function Invoke-UiTestHost {
    param(
        [Parameter(Mandatory)][string]$ProjectPath,
        [Parameter(Mandatory)][string]$Filter,
        [Parameter(Mandatory)][string]$Variable,
        [Parameter(Mandatory)][string]$RequestPath,
        [Parameter(Mandatory)][string]$LogPath,
        [switch]$NoBuild,
        [ref]$ExitCode,
        [string]$TestAssembly = '',
        [string]$RepoRoot = ''
    )
    $resolvedRoot = if ($RepoRoot) { $RepoRoot } else { Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $ProjectPath)) }
    if ($TestAssembly -or -not (Test-FileDoPath -Path $ProjectPath) -or -not (Test-DotnetSdkAvailable)) {
        $dll = Resolve-UiTestAssembly -RepoRoot $resolvedRoot -ExplicitPath $TestAssembly
        if ($dll) {
            if ($null -ne $ExitCode) {
                return Invoke-UiTestAssemblyDirect -AssemblyPath $dll -Filter $Filter -Variable $Variable `
                    -RequestPath $RequestPath -LogPath $LogPath -RepoRoot $resolvedRoot -ExitCode $ExitCode
            }
            return Invoke-UiTestAssemblyDirect -AssemblyPath $dll -Filter $Filter -Variable $Variable `
                -RequestPath $RequestPath -LogPath $LogPath -RepoRoot $resolvedRoot
        }
    }

    $dotnetArgs = @('test', $ProjectPath, '-v', 'minimal', '--nologo', '--filter', $Filter)
    if ($NoBuild) { $dotnetArgs += '--no-build' }
    [System.Environment]::SetEnvironmentVariable($Variable, $RequestPath, 'Process')
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & dotnet @dotnetArgs *> $LogPath
        if ($null -ne $ExitCode) { $ExitCode.Value = $LASTEXITCODE }
    }
    finally {
        $ErrorActionPreference = $prevEap
        [System.Environment]::SetEnvironmentVariable($Variable, $null, 'Process')
    }
    if (Test-FileDoPath -Path $LogPath) {
        return Read-FileDoText -Path $LogPath
    }
    return ''
}

function Get-UiCaptureBlankBodyRefusal {
    param(
        [Parameter(Mandatory)][string]$Path,
        [double]$Threshold = 0.99,
        [int]$Tolerance = 4
    )
    $hint = 'retry with software rendering (HKCU\SOFTWARE\Microsoft\Avalon.Graphics DisableHWAcceleration=1 or -DisableHwAcceleration)'
    if (-not (Test-FileDoPath -Path $Path)) {
        return "missing capture file; $hint"
    }
    if (-not ('FmsUiCaptureBodyProbe' -as [type])) {
        Add-Type -AssemblyName PresentationCore, WindowsBase
        $refs = @(
            [System.Windows.Media.Imaging.PngBitmapDecoder].Assembly.Location,
            [System.Windows.Freezable].Assembly.Location
        ) | Sort-Object -Unique
        Add-Type -ReferencedAssemblies $refs -TypeDefinition @"
using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public static class FmsUiCaptureBodyProbe {
    public static double DominantFraction(string path, int tolerance) {
        using (var fs = File.OpenRead(path)) {
            var dec = new PngBitmapDecoder(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (dec.Frames.Count == 0) return 1.0;
            BitmapSource src = dec.Frames[0];
            if (src.PixelWidth <= 0 || src.PixelHeight <= 0) return 1.0;
            if (src.Format != PixelFormats.Bgra32 && src.Format != PixelFormats.Pbgra32)
                src = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0.0);
            int w = src.PixelWidth, h = src.PixelHeight;
            int y0 = Math.Max(1, (int)Math.Floor(h * 0.15));
            int insetX = Math.Min(Math.Max(2, (int)Math.Floor(w * 0.02)), Math.Max(0, (w - 1) / 4));
            int insetBottom = Math.Min(Math.Max(2, (int)Math.Floor(h * 0.02)), Math.Max(0, (h - 1) / 4));
            int x0 = insetX, x1 = w - insetX, y1 = h - insetBottom;
            if (x1 <= x0 || y1 <= y0) return 1.0;

            int stride = w * 4;
            byte[] buf = new byte[stride * h];
            src.CopyPixels(buf, stride, 0);

            int step = Math.Max(1, Math.Min(4, Math.Min(x1 - x0, y1 - y0)));
            int candidateBucket = 0, candR = 0, candG = 0, candB = 0, votes = 0, total = 0;
            for (int y = y0; y < y1; y += step) {
                int row = y * stride;
                for (int x = x0; x < x1; x += step) {
                    int off = row + x * 4;
                    int b = buf[off], g = buf[off + 1], r = buf[off + 2];
                    int bucket = ((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3);
                    if (votes == 0) {
                        candidateBucket = bucket;
                        candR = r; candG = g; candB = b;
                        votes = 1;
                    } else if (bucket == candidateBucket) {
                        votes++;
                    } else {
                        votes--;
                    }
                    total++;
                }
            }
            if (total == 0) return 1.0;

            int nearMatches = 0;
            for (int y = y0; y < y1; y += step) {
                int row = y * stride;
                for (int x = x0; x < x1; x += step) {
                    int off = row + x * 4;
                    int b = buf[off], g = buf[off + 1], r = buf[off + 2];
                    if (Math.Abs(r - candR) <= tolerance &&
                        Math.Abs(g - candG) <= tolerance &&
                        Math.Abs(b - candB) <= tolerance) {
                        nearMatches++;
                    }
                }
            }
            return (double)nearMatches / total;
        }
    }
}
"@
    }
    try {
        $frac = [FmsUiCaptureBodyProbe]::DominantFraction($Path, $Tolerance)
    } catch {
        return "unreadable capture PNG ($($_.Exception.Message)); $hint"
    }
    if ($frac -ge $Threshold) {
        $pct = ($frac * 100.0).ToString('0.0', [System.Globalization.CultureInfo]::InvariantCulture)
        return "blank client area ($pct% flat); $hint"
    }
    return $null
}
