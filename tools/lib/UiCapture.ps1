# Shared helpers for UI kit layout, capture and gallery scripts.
# Library only: caller scripts dot-source tools/lib/Verdict.ps1 themselves.

function Split-UiList {
    param($Values)
    @($Values | Where-Object { $_ } | ForEach-Object { "$_" -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
}

function Get-UiWindowPrograms {
    [ordered]@{
        viewer  = @('settings', 'files', 'editor', 'ask', 'hotkeys')
        manager = @('share-main', 'scheduled-manager', 'scheduled-history', 'exchange-server')
        fixture = @('kit-fixture')
    }
}

function Get-UiWindowProgram {
    param([Parameter(Mandatory)][string]$WindowId)
    if ($WindowId -eq 'viewer') { return 'viewer' }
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

function Invoke-UiTestHost {
    param(
        [Parameter(Mandatory)][string]$ProjectPath,
        [Parameter(Mandatory)][string]$Filter,
        [Parameter(Mandatory)][string]$Variable,
        [Parameter(Mandatory)][string]$RequestPath,
        [Parameter(Mandatory)][string]$LogPath,
        [switch]$NoBuild,
        [ref]$ExitCode
    )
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
    if (Test-Path -LiteralPath $LogPath) {
        return Get-Content -LiteralPath $LogPath -Raw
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
    if (-not (Test-Path -LiteralPath $Path)) {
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
