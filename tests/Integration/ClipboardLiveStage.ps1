<#
.SYNOPSIS
    FMSWIN-1429: the product's clipboard paths against the real clipboard of an interactive stage session.
.DESCRIPTION
    Loads the built viewer, Share Manager and UI kit assemblies and drives their secret copy, hand-over, exchange
    send/receive and paste paths on the session's own clipboard, then reads that clipboard back with a Win32 reader
    of its own. IT OVERWRITES AND FINALLY EMPTIES THE CLIPBOARD, so it runs on a stage machine only and refuses to
    start without -OverwriteClipboard. Every value it copies is made up by the script.

    -ProductDir holds the built assemblies; the output of tests/Ui.Tests carries all of them (only the files of its
    top folder are needed). The dialog checks also need FastMediaSorter.sln and assets\glyphs at the repository root
    above the script (push both to the stage). Needs PowerShell 7 (STA) on a runtime that loads net10 assemblies.
    Exit 0 pass, 1 a check failed, 2 could not verify.
#>
param(
    [Parameter(Mandatory)][string]$ProductDir,
    [switch]$OverwriteClipboard,
    [string]$Report = ''
)
$ErrorActionPreference = 'Stop'
$script:lines = [System.Collections.Generic.List[string]]::new()
$script:passed = 0
$script:failed = 0

function Write-Line([string]$text) {
    $script:lines.Add($text)
    Write-Output $text
}

function Stop-Unverified([string]$why) {
    "ClipboardLiveStage: COULD NOT VERIFY - $why"
    if ($Report) { "COULD NOT VERIFY - $why" | Set-Content -LiteralPath $Report -Encoding utf8 }
    exit 2
}

if (-not $OverwriteClipboard) { Stop-Unverified 'this run overwrites the clipboard; pass -OverwriteClipboard on a stage machine' }
if ([Threading.Thread]::CurrentThread.GetApartmentState() -ne 'STA') { Stop-Unverified 'the thread is not STA' }

try {
    Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase, System.Windows.Forms, System.Drawing
    Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Text; using System.Threading;
public static class RawClipboard {
    [DllImport("user32.dll", SetLastError=true)] static extern bool OpenClipboard(IntPtr h);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern bool EmptyClipboard();
    [DllImport("user32.dll")] static extern uint EnumClipboardFormats(uint format);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClipboardFormatNameW(uint f, StringBuilder name, int max);
    [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint f);
    [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);
    [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr h);

    static void Open() {
        for (int i = 0; i < 100; i++) { if (OpenClipboard(IntPtr.Zero)) return; Thread.Sleep(20); }
        throw new InvalidOperationException("the clipboard stayed held");
    }

    static string Standard(uint f) {
        switch (f) {
            case 1: return "CF_TEXT"; case 2: return "CF_BITMAP"; case 3: return "CF_METAFILEPICT"; case 7: return "CF_OEMTEXT";
            case 8: return "CF_DIB"; case 13: return "CF_UNICODETEXT"; case 14: return "CF_ENHMETAFILE";
            case 15: return "CF_HDROP"; case 16: return "CF_LOCALE"; case 17: return "CF_DIBV5"; default: return "CF_" + f;
        }
    }

    // Every listed format with its bytes; a format that is a GDI handle keeps an empty array.
    public static Dictionary<string, byte[]> Dump() {
        var found = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        Open();
        try {
            for (uint f = EnumClipboardFormats(0); f != 0; f = EnumClipboardFormats(f)) {
                var name = new StringBuilder(256);
                string key = f >= 0xC000 && GetClipboardFormatNameW(f, name, name.Capacity) > 0 ? name.ToString() : Standard(f);
                byte[] data = new byte[0];
                if (f != 2 && f != 3 && f != 9 && f != 14) {
                    IntPtr handle = GetClipboardData(f);
                    if (handle != IntPtr.Zero) {
                        IntPtr locked = GlobalLock(handle);
                        if (locked != IntPtr.Zero) {
                            data = new byte[(int)GlobalSize(handle)];
                            Marshal.Copy(locked, data, 0, data.Length);
                            GlobalUnlock(handle);
                        }
                    }
                }
                found[key] = data;
            }
        } finally { CloseClipboard(); }
        return found;
    }

    public static void Clear() { Open(); try { EmptyClipboard(); } finally { CloseClipboard(); } }
}
'@

    $root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
    . (Join-Path $root 'scripts\lib\FileDoCli.ps1')

    $product = (Resolve-Path -LiteralPath $ProductDir).Path
    $assemblies = @{}
    foreach ($name in 'Sza.ClipboardGuard', 'Sza.UiKit', 'FastMediaSorter_LITE', 'FastMediaSorterCompanion', 'Ui.Tests') {
        $dll = Join-Path $product "$name.dll"
        if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) { Stop-Unverified "$name.dll is not in $product" }
        $assemblies[$name] = [Reflection.Assembly]::LoadFrom($dll)
    }
}
catch { Stop-Unverified "setup failed: $($_.Exception.Message)" }

$all = [Reflection.BindingFlags]'Public,NonPublic,Static,Instance'

function Get-ProductType([string]$assembly, [string]$name) {
    try { $types = $assemblies[$assembly].GetTypes() }
    catch [Reflection.ReflectionTypeLoadException] { $types = $_.Exception.Types | Where-Object { $_ } }
    $type = @($types | Where-Object { $_.Name -ceq $name }) | Select-Object -First 1
    if (-not $type) { throw "type $name is not in $assembly" }
    $type
}

# Calls a static or instance member the program keeps Friend.
function Invoke-Member($target, [string]$member, [object[]]$arguments = @()) {
    $type = if ($target -is [type]) { $target } else { $target.GetType() }
    $method = @($type.GetMethods($all) | Where-Object { $_.Name -ceq $member -and $_.GetParameters().Count -eq $arguments.Count }) |
        Select-Object -First 1
    if (-not $method) { throw "member $($type.Name).$member/$($arguments.Count) is missing" }
    $instance = if ($target -is [type]) { $null } else { $target }
    $method.Invoke($instance, $arguments)
}

function Assert-That([bool]$condition, [string]$what) {
    if (-not $condition) { throw $what }
}

function Invoke-Check([string]$name, [scriptblock]$body) {
    try {
        [RawClipboard]::Clear()
        $detail = & $body
        $script:passed++
        Write-Line "PASS  $name  $detail"
    }
    catch {
        $script:failed++
        Write-Line "FAIL  $name  $($_.Exception.Message)"
    }
}

$markers = 'ExcludeClipboardContentFromMonitorProcessing', 'Clipboard Viewer Ignore', 'CanIncludeInClipboardHistory', 'CanUploadToCloudClipboard'

function Get-ClipText($dump) {
    Assert-That $dump.ContainsKey('CF_UNICODETEXT') 'no CF_UNICODETEXT'
    ([Text.Encoding]::Unicode.GetString($dump['CF_UNICODETEXT']) -split "`0")[0]
}

function Assert-Guarded($dump) {
    foreach ($marker in $markers) {
        Assert-That $dump.ContainsKey($marker) "privacy marker missing: $marker"
        $bytes = $dump[$marker]
        Assert-That ($bytes.Length -ge 4 -and -not ($bytes | Where-Object { $_ -ne 0 })) "privacy marker is not a zero DWORD: $marker"
    }
}

function Assert-Unmarked($dump) {
    foreach ($marker in $markers) { Assert-That (-not $dump.ContainsKey($marker)) "privacy marker present: $marker" }
}

function Assert-SameText([string]$actual, [string]$expected) {
    Assert-That ([string]::Equals($actual, $expected, [StringComparison]::Ordinal)) "text differs: $($actual.Length) characters read, $($expected.Length) expected"
}

function Get-DropPaths($dump) {
    Assert-That $dump.ContainsKey('CF_HDROP') 'no CF_HDROP'
    $block = $dump['CF_HDROP']
    $offset = [BitConverter]::ToInt32($block, 0)
    @([Text.Encoding]::Unicode.GetString($block, $offset, $block.Length - $offset) -split "`0" | Where-Object { $_ })
}

function Test-SameBytes([byte[]]$a, [byte[]]$b) {
    $a.Length -eq $b.Length -and [Linq.Enumerable]::SequenceEqual($a, $b)
}

$none = [Threading.CancellationToken]::None
$secret = "Ключ 9A4F-✓-$([char]::ConvertFromUtf32(0x1F600)) `"quoted`"`r`nsecond line"
$plain = "plain value 7C2E - Привет, світ - 你好"
$work = Join-Path ([IO.Path]::GetTempPath()) "clipboard-live-$PID"

try {
    New-FileDoDirectory -Path $work | Out-Null
    $filePath = Join-Path $work 'файл для обмена 1.txt'
    [void](Write-FileDoText -Path $filePath -Text "exchange file $PID" -Replace)
    $fileHash = (Get-FileHash -LiteralPath $filePath -Algorithm SHA256).Hash

    $bitmap = [Drawing.Bitmap]::new(64, 48, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $canvas = [Drawing.Graphics]::FromImage($bitmap)
    $canvas.Clear([Drawing.Color]::FromArgb(255, 12, 200, 99))
    $canvas.FillRectangle([Drawing.Brushes]::Black, 4, 4, 20, 20)
    $canvas.Dispose()
    $stream = [IO.MemoryStream]::new()
    $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
    $png = $stream.ToArray()

    $viewerSecret = Get-ProductType 'FastMediaSorter_LITE' 'SecretClipboard'
    $viewerPaste = Get-ProductType 'FastMediaSorter_LITE' 'ClipboardPaste'
    $managerSecure = Get-ProductType 'FastMediaSorterCompanion' 'SecureClipboard'
    $managerQr = Get-ProductType 'FastMediaSorterCompanion' 'QrHandOver'
    $managerPort = Get-ProductType 'FastMediaSorterCompanion' 'ClipboardWin32'
    $kit = Get-ProductType 'Sza.UiKit' 'KitClipboard'

    # ------------------------------------------------------------------ secret and plain copy

    Invoke-Check 'viewer SecretClipboard.SetSecret' {
        Assert-That ([bool](Invoke-Member $viewerSecret 'SetSecret' @([string]$secret))) 'the copy returned False'
        $dump = [RawClipboard]::Dump()
        Assert-SameText (Get-ClipText $dump) $secret
        Assert-Guarded $dump
        '4 markers'
    }

    Invoke-Check 'Share Manager SecureClipboard.SetSecret' {
        Assert-That ([bool](Invoke-Member $managerSecure 'SetSecret' @([string]$secret))) 'the copy returned False'
        $dump = [RawClipboard]::Dump()
        Assert-SameText (Get-ClipText $dump) $secret
        Assert-Guarded $dump
        '4 markers'
    }

    Invoke-Check 'Share Manager SecureClipboard.SetPlainText' {
        Assert-That ([bool](Invoke-Member $managerSecure 'SetPlainText' @([string]$plain))) 'the copy returned False'
        $dump = [RawClipboard]::Dump()
        Assert-SameText (Get-ClipText $dump) $plain
        Assert-Unmarked $dump
        'no markers'
    }

    Invoke-Check 'Share Manager QrHandOver.CopyToClipboard' {
        $picturePath = Join-Path $work 'qr.png'
        $bitmap.Save($picturePath, [Drawing.Imaging.ImageFormat]::Png)
        Assert-That ([bool](Invoke-Member $managerQr 'CopyToClipboard' @($bitmap.psobject.BaseObject, [string]$picturePath))) 'the copy returned False'
        $dump = [RawClipboard]::Dump()
        Assert-Guarded $dump
        Assert-That ($dump.ContainsKey('PNG') -and $dump['PNG'].Length -gt 8) 'no PNG format'
        Assert-That ($dump.ContainsKey('CF_DIB') -or $dump.ContainsKey('CF_BITMAP')) 'no bitmap format'
        $dropped = @(Get-DropPaths $dump)
        Assert-That ($dropped.Count -eq 1 -and $dropped[0] -eq $picturePath) 'the file drop does not name the saved picture'
        '4 markers, PNG + bitmap + file'
    }

    Invoke-Check 'UI kit KitClipboard secret' {
        Assert-That ([bool](Invoke-Member $kit 'TrySetText' @([string]$secret, $true))) 'the copy returned False'
        $dump = [RawClipboard]::Dump()
        Assert-SameText (Get-ClipText $dump) $secret
        Assert-Guarded $dump
        '4 markers'
    }

    Invoke-Check 'UI kit KitClipboard plain' {
        Assert-That ([bool](Invoke-Member $kit 'TrySetText' @([string]$plain, $false))) 'the copy returned False'
        $dump = [RawClipboard]::Dump()
        Assert-SameText (Get-ClipText $dump) $plain
        Assert-Unmarked $dump
        'no markers'
    }

    # The shipped dialog with no writer seam: the Copy button and the value box's own copy command.
    $testHost = Get-ProductType 'Ui.Tests' 'ListTestHost'
    $dialogSpec = Get-ProductType 'Sza.UiKit' 'HandOverDialog'
    $dialogs = Get-ProductType 'Sza.UiKit' 'KitDialogs'
    # The fixture host looks for FastMediaSorter.sln above the base directory, which under pwsh is its own folder.
    $hostObject = $null
    $baseDirectory = [AppContext]::GetData('APP_CONTEXT_BASE_DIRECTORY')
    try {
        [AppContext]::SetData('APP_CONTEXT_BASE_DIRECTORY', "$root\")
        $hostObject = Invoke-Member $testHost 'EnsureHost' @($true, [double]1.0)
    }
    catch {
        $script:failed++
        Write-Line "FAIL  UI kit dialog fixture host  $($_.Exception.Message)"
    }
    finally { [AppContext]::SetData('APP_CONTEXT_BASE_DIRECTORY', $baseDirectory) }
    $dialogKinds = if ($hostObject) { $true, $false } else { @() }

    foreach ($isSecret in $dialogKinds) {
        $kind = if ($isSecret) { 'secret' } else { 'plain' }
        Invoke-Check "UI kit HandOverDialog $kind" {
            $value = if ($isSecret) { '9A4F-0000-STAGE' } else { 'public-7C2E-STAGE' }
            $spec = [Activator]::CreateInstance($dialogSpec, [object[]]@('fixture-clipboard-live', 'Code', 'Pass this code on.', [Func[string]] { $value }.GetNewClosure()))
            $spec.IsSecret = $isSecret
            $dialog = Invoke-Member $dialogs 'Build' @($spec, $hostObject)
            $dialog.Left = -20000
            $dialog.Top = -20000
            $dialog.ShowActivated = $false
            $dialog.Show()
            try {
                Invoke-Member $testHost 'Pump' @($dialog.Dispatcher) | Out-Null
                $pressed = Invoke-Member $dialog 'PressAnswerForTestAsync' @('copy')
                Invoke-Member $testHost 'WaitFor' @($pressed, $dialog.Dispatcher) | Out-Null
                $dump = [RawClipboard]::Dump()
                Assert-SameText (Get-ClipText $dump) $value
                if ($isSecret) { Assert-Guarded $dump } else { Assert-Unmarked $dump }

                [RawClipboard]::Clear()
                $view = $dialog.GetType().GetProperty('View', $all).GetValue($dialog)
                $box = $view.GetType().GetProperty('ValueBox', $all).GetValue($view)
                $box.SelectAll()
                $box.Copy()
                Invoke-Member $testHost 'Pump' @($dialog.Dispatcher) | Out-Null
                $dump = [RawClipboard]::Dump()
                if ($isSecret) {
                    Assert-SameText (Get-ClipText $dump) $value
                    Assert-Guarded $dump
                }
                else {
                    Assert-That ((Get-ClipText $dump).Length -gt 0) 'the value box copied nothing'
                    Assert-Unmarked $dump
                }
                'Copy button and value box'
            }
            finally { if ($dialog.IsLoaded) { $dialog.Close() } }
        }
    }

    # ------------------------------------------------------------------ exchange receive, then send

    $port = $managerPort.GetConstructors($all)[0].Invoke([object[]]@([TimeSpan]::Zero, [TimeSpan]::Zero))

    function Receive-AndSend($placed, [string]$expectedKind) {
        Assert-That ("$($placed.GetAwaiter().GetResult())" -eq 'Placed') "place outcome $($placed.GetAwaiter().GetResult())"
        $dump = [RawClipboard]::Dump()
        Assert-Unmarked $dump
        $sequence = [RawClipboard]::GetClipboardSequenceNumber()
        $snapshot = $port.ReadAsync($none).GetAwaiter().GetResult()
        Assert-That ("$($snapshot.Kind)" -eq $expectedKind) "read kind $($snapshot.Kind), expected $expectedKind"
        Assert-That ([RawClipboard]::GetClipboardSequenceNumber() -eq $sequence) 'the send read changed the clipboard'
        [pscustomobject]@{ Dump = $dump; Snapshot = $snapshot }
    }

    $short = "Прийнято: $([char]::ConvertFromUtf32(0x1F4CB)) line one`nline two`n"
    $large = (1..40000 | ForEach-Object { "рядок $_ of the large value" }) -join "`n"
    foreach ($case in @(@{ Name = 'short text'; Value = $short }, @{ Name = 'large text'; Value = $large })) {
        Invoke-Check "exchange $($case.Name)" {
            $wire = [Text.UTF8Encoding]::new($false).GetBytes([string]$case.Value)
            $both = Receive-AndSend ($port.PlaceTextAsync($wire, $none)) 'Text'
            Assert-SameText ((Get-ClipText $both.Dump).Replace("`r`n", "`n")) $case.Value
            Assert-That (Test-SameBytes $both.Snapshot.Content $wire) 'the sent bytes differ from the received ones'
            "$($wire.Length) bytes both ways, no markers"
        }
    }

    Invoke-Check 'viewer ClipboardPaste.Read text' {
        $port.PlaceTextAsync([Text.Encoding]::UTF8.GetBytes('paste me 5B1D'), $none).GetAwaiter().GetResult() | Out-Null
        $paste = Invoke-Member $viewerPaste 'Read'
        Assert-That ("$($paste.Outcome)" -eq 'Text') "outcome $($paste.Outcome)"
        Assert-SameText $paste.Text 'paste me 5B1D'
        'Text'
    }

    Invoke-Check 'exchange image' {
        $both = Receive-AndSend ($port.PlaceImageAsync($png, $none)) 'Image'
        Assert-That ($both.Dump.ContainsKey('PNG') -and $both.Dump.ContainsKey('CF_DIB')) 'PNG or CF_DIB missing'
        $sent = [Drawing.Bitmap]::new([IO.MemoryStream]::new([byte[]]$both.Snapshot.Content))
        Assert-That ($sent.Width -eq 64 -and $sent.Height -eq 48) "sent picture is $($sent.Width)x$($sent.Height)"
        foreach ($point in @(@(1, 1), @(10, 10), @(63, 47))) {
            Assert-That ($sent.GetPixel($point[0], $point[1]).ToArgb() -eq $bitmap.GetPixel($point[0], $point[1]).ToArgb()) "pixel $($point -join ',') differs"
        }
        $paste = Invoke-Member $viewerPaste 'Read'
        Assert-That ("$($paste.Outcome)" -eq 'Image' -and $paste.Bmp.Length -gt 0) "paste outcome $($paste.Outcome)"
        '64x48 both ways, pixels equal, no markers, paste reads it'
    }

    Invoke-Check 'exchange file' {
        $both = Receive-AndSend ($port.PlaceFileAsync($filePath, $none)) 'OneFile'
        $dropped = @(Get-DropPaths $both.Dump)
        Assert-That ($dropped.Count -eq 1 -and $dropped[0] -eq $filePath) 'the file drop does not name the file'
        Assert-That ($both.Dump.ContainsKey('Preferred DropEffect') -and [BitConverter]::ToInt32($both.Dump['Preferred DropEffect'], 0) -eq 1) 'the drop effect is not copy'
        Assert-That ($both.Snapshot.Path -eq $filePath) 'the sent path differs'
        Assert-That ((Get-FileHash -LiteralPath $filePath -Algorithm SHA256).Hash -eq $fileHash) 'the file changed'
        'path and bytes unchanged, copy effect, no markers'
    }

    # ------------------------------------------------------------------ send of what another program copied

    Invoke-Check 'send text copied by another program' {
        [Windows.Forms.Clipboard]::SetText($plain)
        $snapshot = $port.ReadAsync($none).GetAwaiter().GetResult()
        Assert-That ("$($snapshot.Kind)" -eq 'Text') "read kind $($snapshot.Kind)"
        Assert-SameText ([Text.Encoding]::UTF8.GetString($snapshot.Content)) $plain
        Assert-SameText (Get-ClipText ([RawClipboard]::Dump())) $plain
        'Text, clipboard intact'
    }

    Invoke-Check 'send a secret-marked text' {
        Invoke-Member $managerSecure 'SetSecret' @([string]'marked 3F0A') | Out-Null
        $snapshot = $port.ReadAsync($none).GetAwaiter().GetResult()
        Assert-That ("$($snapshot.Kind)" -eq 'Text') "read kind $($snapshot.Kind)"
        $dump = [RawClipboard]::Dump()
        Assert-SameText (Get-ClipText $dump) 'marked 3F0A'
        Assert-Guarded $dump
        'sent as asked, markers left on the clipboard'
    }

    Invoke-Check 'send a picture copied by another program' {
        [Windows.Forms.Clipboard]::SetImage($bitmap)
        $snapshot = $port.ReadAsync($none).GetAwaiter().GetResult()
        Assert-That ("$($snapshot.Kind)" -eq 'Image') "read kind $($snapshot.Kind)"
        $sent = [Drawing.Bitmap]::new([IO.MemoryStream]::new([byte[]]$snapshot.Content))
        Assert-That ($sent.Width -eq 64 -and $sent.Height -eq 48) "sent picture is $($sent.Width)x$($sent.Height)"
        Assert-That ($sent.GetPixel(10, 10).ToArgb() -eq $bitmap.GetPixel(10, 10).ToArgb()) 'pixel 10,10 differs'
        'Image'
    }

    Invoke-Check 'send a file copied by another program' {
        $list = [Collections.Specialized.StringCollection]::new()
        [void]$list.Add($filePath)
        [Windows.Forms.Clipboard]::SetFileDropList($list)
        $snapshot = $port.ReadAsync($none).GetAwaiter().GetResult()
        Assert-That ("$($snapshot.Kind)" -eq 'OneFile' -and $snapshot.Path -eq $filePath) "read kind $($snapshot.Kind)"
        Assert-That ((Get-FileHash -LiteralPath $filePath -Algorithm SHA256).Hash -eq $fileHash) 'the file changed'
        'OneFile'
    }
}
catch {
    Write-Line "ERROR  $($_.Exception.Message)"
    $script:failed++
}
finally {
    try { [RawClipboard]::Clear() } catch { Write-Line "WARN  the clipboard was not emptied: $($_.Exception.Message)" }
    if (Test-Path -LiteralPath $work) { [void](Remove-FileDoItem -Path $work -Permanent -IgnoreErrors) }
}

$verdict = if ($script:failed) { "ClipboardLiveStage: FAIL - $($script:failed) of $($script:passed + $script:failed) checks failed" }
else { "ClipboardLiveStage: PASS - $($script:passed) checks" }
Write-Line $verdict
if ($Report) { $script:lines | Set-Content -LiteralPath $Report -Encoding utf8 }
exit ([int][bool]$script:failed)
