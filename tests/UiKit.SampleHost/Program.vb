Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Reflection
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Interop
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports System.Windows.Threading
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Sza.UiKit.Theme
Imports UiKitSample.NativeConsumer

''' <summary>
''' Standalone headless WPF sample consumer for Sza.UiKit binary-swap verification
''' (rules/SHARED_LIBRARIES.md section 5, FMSWIN-1392).
''' Exercises only public APIs present in both the baseline (0.19.2) and current releases,
''' instantiating NativeChoiceTableWindow (linked from tests/UiKit.NativeConsumer) strictly
''' offscreen without Show().
''' </summary>
Module Program

    Private NotInheritable Class SampleStrings
        Implements IKitStrings

        Public ReadOnly Property Search As String Implements IKitStrings.Search
            Get
                Return "Search"
            End Get
        End Property
        Public ReadOnly Property Help As String Implements IKitStrings.Help
            Get
                Return "Help"
            End Get
        End Property
        Public ReadOnly Property More As String Implements IKitStrings.More
            Get
                Return "More"
            End Get
        End Property
        Public ReadOnly Property Loading As String Implements IKitStrings.Loading
            Get
                Return "Loading"
            End Get
        End Property
        Public ReadOnly Property Close As String Implements IKitStrings.Close
            Get
                Return "Close"
            End Get
        End Property
        Public ReadOnly Property Cancel As String Implements IKitStrings.Cancel
            Get
                Return "Cancel"
            End Get
        End Property
        Public ReadOnly Property Ok As String Implements IKitStrings.Ok
            Get
                Return "OK"
            End Get
        End Property
        Public ReadOnly Property Apply As String Implements IKitStrings.Apply
            Get
                Return "Apply"
            End Get
        End Property
        Public ReadOnly Property Retry As String Implements IKitStrings.Retry
            Get
                Return "Retry"
            End Get
        End Property
        Public ReadOnly Property Reset As String Implements IKitStrings.Reset
            Get
                Return "Reset"
            End Get
        End Property
        Public ReadOnly Property ExpandAll As String Implements IKitStrings.ExpandAll
            Get
                Return "Expand all"
            End Get
        End Property
        Public ReadOnly Property CollapseAll As String Implements IKitStrings.CollapseAll
            Get
                Return "Collapse all"
            End Get
        End Property
        Public ReadOnly Property Browse As String Implements IKitStrings.Browse
            Get
                Return "Browse"
            End Get
        End Property
        Public ReadOnly Property Copy As String Implements IKitStrings.Copy
            Get
                Return "Copy"
            End Get
        End Property
        Public ReadOnly Property Columns As String Implements IKitStrings.Columns
            Get
                Return "Columns"
            End Get
        End Property
        Public ReadOnly Property NothingFound As String Implements IKitStrings.NothingFound
            Get
                Return "Nothing found"
            End Get
        End Property
        Public ReadOnly Property OpensWindow As String Implements IKitStrings.OpensWindow
            Get
                Return "Opens window"
            End Get
        End Property
        Public ReadOnly Property Pending As String Implements IKitStrings.Pending
            Get
                Return "Pending"
            End Get
        End Property
        Public ReadOnly Property CommandFailed As String Implements IKitStrings.CommandFailed
            Get
                Return "Command failed"
            End Get
        End Property
        Public ReadOnly Property PageHelpTip As String Implements IKitStrings.PageHelpTip
            Get
                Return "Page help"
            End Get
        End Property
        Public ReadOnly Property SearchPrompt As String Implements IKitStrings.SearchPrompt
            Get
                Return "Search settings"
            End Get
        End Property
        Public ReadOnly Property ClearSearch As String Implements IKitStrings.ClearSearch
            Get
                Return "Clear search"
            End Get
        End Property
        Public ReadOnly Property NavigationName As String Implements IKitStrings.NavigationName
            Get
                Return "Navigation"
            End Get
        End Property
        Public Function OpensWindowTip(windowTitle As String) As String Implements IKitStrings.OpensWindowTip
            Return "Opens " & windowTitle
        End Function
        Public ReadOnly Property OptionalStep As String Implements IKitStrings.OptionalStep
            Get
                Return "Optional"
            End Get
        End Property
        Public ReadOnly Property ChangeShortcut As String Implements IKitStrings.ChangeShortcut
            Get
                Return "Change shortcut"
            End Get
        End Property
        Public ReadOnly Property PressChord As String Implements IKitStrings.PressChord
            Get
                Return "Press keys"
            End Get
        End Property
        Public ReadOnly Property SecretSet As String Implements IKitStrings.SecretSet
            Get
                Return "Set"
            End Get
        End Property
        Public ReadOnly Property Clear As String Implements IKitStrings.Clear
            Get
                Return "Clear"
            End Get
        End Property
        Public ReadOnly Property OpenInExplorer As String Implements IKitStrings.OpenInExplorer
            Get
                Return "Open folder"
            End Get
        End Property
        Public ReadOnly Property PathNotFound As String Implements IKitStrings.PathNotFound
            Get
                Return "Path not found"
            End Get
        End Property
        Public ReadOnly Property ValueNotUnderstood As String Implements IKitStrings.ValueNotUnderstood
            Get
                Return "Value not understood"
            End Get
        End Property
        Public ReadOnly Property RevertDraft As String Implements IKitStrings.RevertDraft
            Get
                Return "Revert"
            End Get
        End Property
        Public ReadOnly Property StateOff As String Implements IKitStrings.StateOff
            Get
                Return "Off"
            End Get
        End Property
        Public ReadOnly Property StateBroken As String Implements IKitStrings.StateBroken
            Get
                Return "Broken"
            End Get
        End Property
        Public ReadOnly Property StateRestricted As String Implements IKitStrings.StateRestricted
            Get
                Return "Restricted"
            End Get
        End Property
        Public ReadOnly Property Refresh As String Implements IKitStrings.Refresh
            Get
                Return "Refresh"
            End Get
        End Property
        Public ReadOnly Property Filter As String Implements IKitStrings.Filter
            Get
                Return "Filter"
            End Get
        End Property
        Public Function SelectedCount(selected As Integer, total As Integer) As String Implements IKitStrings.SelectedCount
            Return CStr(selected) & " of " & CStr(total)
        End Function
        Public ReadOnly Property NothingSelected As String Implements IKitStrings.NothingSelected
            Get
                Return "Nothing selected"
            End Get
        End Property
        Public Function SelectedItems(count As Integer) As String Implements IKitStrings.SelectedItems
            Return CStr(count) & " selected"
        End Function
        Public ReadOnly Property LoadFailed As String Implements IKitStrings.LoadFailed
            Get
                Return "Load failed"
            End Get
        End Property
        Public ReadOnly Property DetailsPane As String Implements IKitStrings.DetailsPane
            Get
                Return "Details"
            End Get
        End Property
        Public ReadOnly Property ViewDetails As String Implements IKitStrings.ViewDetails
            Get
                Return "Details"
            End Get
        End Property
        Public ReadOnly Property ViewCompact As String Implements IKitStrings.ViewCompact
            Get
                Return "Compact"
            End Get
        End Property
        Public ReadOnly Property ViewTiles As String Implements IKitStrings.ViewTiles
            Get
                Return "Tiles"
            End Get
        End Property
        Public ReadOnly Property Save As String Implements IKitStrings.Save
            Get
                Return "Save"
            End Get
        End Property
        Public ReadOnly Property Back As String Implements IKitStrings.Back
            Get
                Return "Back"
            End Get
        End Property
        Public ReadOnly Property [Next] As String Implements IKitStrings.Next
            Get
                Return "Next"
            End Get
        End Property
        Public ReadOnly Property Finish As String Implements IKitStrings.Finish
            Get
                Return "Finish"
            End Get
        End Property
        Public ReadOnly Property Skip As String Implements IKitStrings.Skip
            Get
                Return "Skip"
            End Get
        End Property
        Public Function StepOf(index As Integer, count As Integer) As String Implements IKitStrings.StepOf
            Return "Step " & CStr(index) & " of " & CStr(count)
        End Function
        Public ReadOnly Property SaveToFile As String Implements IKitStrings.SaveToFile
            Get
                Return "Save to file"
            End Get
        End Property
        Public ReadOnly Property Checking As String Implements IKitStrings.Checking
            Get
                Return "Checking"
            End Get
        End Property
        Public ReadOnly Property SecretRepeat As String Implements IKitStrings.SecretRepeat
            Get
                Return "Repeat"
            End Get
        End Property
        Public ReadOnly Property SecretMismatch As String Implements IKitStrings.SecretMismatch
            Get
                Return "Mismatch"
            End Get
        End Property
        Public Function SecretTooShort(minLength As Integer) As String Implements IKitStrings.SecretTooShort
            Return "Min " & CStr(minLength)
        End Function
        Public Function ExpiresIn(remaining As String) As String Implements IKitStrings.ExpiresIn
            Return "Expires in " & remaining
        End Function
        Public ReadOnly Property Copied As String Implements IKitStrings.Copied
            Get
                Return "Copied"
            End Get
        End Property
    End Class

    Private NotInheritable Class SampleParts
        Implements IInstalledParts

        Public ReadOnly Property SetId As String Implements IInstalledParts.SetId
            Get
                Return "sample"
            End Get
        End Property

        Public Function Has(partId As String) As Boolean Implements IInstalledParts.Has
            Return True
        End Function
    End Class

    Private NotInheritable Class SampleHost
        Implements IKitHost

        Private ReadOnly _strings As IKitStrings = New SampleStrings()
        Private ReadOnly _parts As IInstalledParts = New SampleParts()
        Private ReadOnly _palette As KitPalette = KitThemes.For("light")
        Private ReadOnly _metrics As KitMetrics = KitMetrics.ForProfile(KitProfile.Ordinary, 1.0)

        Public ReadOnly Property Strings As IKitStrings Implements IKitHost.Strings
            Get
                Return _strings
            End Get
        End Property
        Public ReadOnly Property LanguageCode As String Implements IKitHost.LanguageCode
            Get
                Return "en"
            End Get
        End Property
        Public ReadOnly Property UiCulture As CultureInfo Implements IKitHost.UiCulture
            Get
                Return CultureInfo.InvariantCulture
            End Get
        End Property
        Public ReadOnly Property IsRightToLeft As Boolean Implements IKitHost.IsRightToLeft
            Get
                Return False
            End Get
        End Property
        Public ReadOnly Property FontFamilyName As String Implements IKitHost.FontFamilyName
            Get
                Return "Segoe UI"
            End Get
        End Property
        Public Event LanguageChanged As EventHandler Implements IKitHost.LanguageChanged
        Public Function Palette() As KitPalette Implements IKitHost.Palette
            Return _palette
        End Function
        Public ReadOnly Property IsHighContrast As Boolean Implements IKitHost.IsHighContrast
            Get
                Return False
            End Get
        End Property
        Public Event ThemeChanged As EventHandler Implements IKitHost.ThemeChanged
        Public Function Metrics() As KitMetrics Implements IKitHost.Metrics
            Return _metrics
        End Function
        Public ReadOnly Property Profile As KitProfile Implements IKitHost.Profile
            Get
                Return KitProfile.Ordinary
            End Get
        End Property
        Public Event ScaleChanged As EventHandler Implements IKitHost.ScaleChanged
        Public ReadOnly Property Parts As IInstalledParts Implements IKitHost.Parts
            Get
                Return _parts
            End Get
        End Property
        Public Event PartsChanged As EventHandler Implements IKitHost.PartsChanged
        Public Function OpenAsset(logicalName As String) As Stream Implements IKitHost.OpenAsset
            Return Nothing
        End Function
        Public Function HelpExists(surfaceId As String, anchor As String) As Boolean Implements IKitHost.HelpExists
            Return False
        End Function
        Public Sub OpenHelp(surfaceId As String, anchor As String) Implements IKitHost.OpenHelp
        End Sub
        Public Function LoadNavState(contextKey As String) As NavState Implements IKitHost.LoadNavState
            Return Nothing
        End Function
        Public Sub SaveNavState(contextKey As String, state As NavState) Implements IKitHost.SaveNavState
        End Sub
        Public Function LoadListState(contextKey As String, listId As String) As ListState Implements IKitHost.LoadListState
            Return Nothing
        End Function
        Public Sub SaveListState(contextKey As String, listId As String, state As ListState) Implements IKitHost.SaveListState
        End Sub
        Public Function LoadPlacement(placementKey As String) As KitPlacement Implements IKitHost.LoadPlacement
            Return Nothing
        End Function
        Public Sub SavePlacement(placementKey As String, placement As KitPlacement) Implements IKitHost.SavePlacement
        End Sub
        Public Function SearchMatches(query As String, caption As String, hint As String, options As IEnumerable(Of String)) As Boolean Implements IKitHost.SearchMatches
            Return True
        End Function
        Public Function TimingBegin() As Long Implements IKitHost.TimingBegin
            Return 0L
        End Function
        Public Sub TimingComplete(name As String, kind As KitTimingKind, startTicks As Long) Implements IKitHost.TimingComplete
        End Sub
        Public Sub ApplyTitleBar(hwnd As IntPtr) Implements IKitHost.ApplyTitleBar
        End Sub
        Public Sub EnableModelessKeyboard(window As Window) Implements IKitHost.EnableModelessKeyboard
        End Sub
        Public Sub PrepareDialog(dialogHwnd As IntPtr, ownerHwnd As IntPtr) Implements IKitHost.PrepareDialog
        End Sub
        Public Function IdentityInk(name As String) As Color? Implements IKitHost.IdentityInk
            Return Nothing
        End Function
    End Class

    Private Function NormalizeVersion(raw As String) As String
        If String.IsNullOrWhiteSpace(raw) Then Return ""
        Dim trimmed As String = raw.Trim()
        Dim plusIdx As Integer = trimmed.IndexOf("+"c)
        If plusIdx >= 0 Then trimmed = trimmed.Substring(0, plusIdx)
        Dim parts As String() = trimmed.Split("."c)
        Dim normalized As New List(Of String)(parts.Length)
        For Each p As String In parts
            Dim s As String = p.TrimStart("0"c)
            normalized.Add(If(s.Length > 0, s, "0"))
        Next
        Return String.Join(".", normalized)
    End Function

    Private Sub Require(condition As Boolean, message As String)
        If Not condition Then
            Throw New InvalidOperationException("Sample check failed: " & message)
        End If
    End Sub

    <StructLayout(LayoutKind.Sequential)>
    Private Structure NativeRect
        Public Left As Integer
        Public Top As Integer
        Public Right As Integer
        Public Bottom As Integer
    End Structure

    <DllImport("user32.dll", SetLastError:=True)>
    Private Function GetWindowRect(hwnd As IntPtr, ByRef lpRect As NativeRect) As Boolean
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Private Function PrintWindow(hwnd As IntPtr, hdcBlt As IntPtr, nFlags As UInteger) As Boolean
    End Function

    <DllImport("user32.dll")>
    Private Function GetDC(hwnd As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Function ReleaseDC(hwnd As IntPtr, hdc As IntPtr) As Integer
    End Function

    <DllImport("gdi32.dll")>
    Private Function CreateCompatibleDC(hdc As IntPtr) As IntPtr
    End Function

    <DllImport("gdi32.dll")>
    Private Function DeleteDC(hdc As IntPtr) As Boolean
    End Function

    <DllImport("gdi32.dll")>
    Private Function CreateCompatibleBitmap(hdc As IntPtr, width As Integer, height As Integer) As IntPtr
    End Function

    <DllImport("gdi32.dll")>
    Private Function SelectObject(hdc As IntPtr, hgdiobj As IntPtr) As IntPtr
    End Function

    <DllImport("gdi32.dll")>
    Private Function DeleteObject(hObject As IntPtr) As Boolean
    End Function

    Private Sub CaptureShownWindow(window As Window, outputPath As String)
        Dim helper As New WindowInteropHelper(window)
        Dim hwnd As IntPtr = helper.Handle
        Require(hwnd <> IntPtr.Zero, "shown window has no HWND")

        Dim rect As NativeRect
        Require(GetWindowRect(hwnd, rect), "GetWindowRect failed")
        Dim width As Integer = rect.Right - rect.Left
        Dim height As Integer = rect.Bottom - rect.Top
        Require(width > 0 AndAlso height > 0, "invalid window bounds: " & CStr(width) & "x" & CStr(height))

        Dim screenDc As IntPtr = GetDC(IntPtr.Zero)
        Require(screenDc <> IntPtr.Zero, "GetDC failed")
        Dim memDc As IntPtr = IntPtr.Zero
        Dim hBitmap As IntPtr = IntPtr.Zero
        Dim prevObj As IntPtr = IntPtr.Zero
        Try
            memDc = CreateCompatibleDC(screenDc)
            Require(memDc <> IntPtr.Zero, "CreateCompatibleDC failed")
            hBitmap = CreateCompatibleBitmap(screenDc, width, height)
            Require(hBitmap <> IntPtr.Zero, "CreateCompatibleBitmap failed")
            prevObj = SelectObject(memDc, hBitmap)
            Dim ok As Boolean = PrintWindow(hwnd, memDc, 2UI)
            If Not ok Then
                ok = PrintWindow(hwnd, memDc, 0UI)
            End If
            Require(ok, "PrintWindow failed")

            Dim source As BitmapSource = Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions())
            Dim parentDir As String = Path.GetDirectoryName(Path.GetFullPath(outputPath))
            If Not String.IsNullOrEmpty(parentDir) Then Directory.CreateDirectory(parentDir)
            Dim encoder As New PngBitmapEncoder()
            encoder.Frames.Add(BitmapFrame.Create(source))
            Using fs As New FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None)
                encoder.Save(fs)
            End Using
            Console.WriteLine("Captured shown window (" & CStr(width) & "x" & CStr(height) & "): " & outputPath)
        Finally
            If prevObj <> IntPtr.Zero AndAlso memDc <> IntPtr.Zero Then SelectObject(memDc, prevObj)
            If hBitmap <> IntPtr.Zero Then DeleteObject(hBitmap)
            If memDc <> IntPtr.Zero Then DeleteDC(memDc)
            ReleaseDC(IntPtr.Zero, screenDc)
        End Try
    End Sub

    Function Main(args As String()) As Integer
        Dim expectVersion As String = ""
        Dim capturePath As String = ""
        Dim i As Integer = 0
        While i < args.Length
            If String.Equals(args(i), "--expect-version", StringComparison.OrdinalIgnoreCase) AndAlso i + 1 < args.Length Then
                expectVersion = args(i + 1)
                i += 2
            ElseIf String.Equals(args(i), "--capture", StringComparison.OrdinalIgnoreCase) AndAlso i + 1 < args.Length Then
                capturePath = args(i + 1)
                i += 2
            Else
                Console.Error.WriteLine("Unknown argument: " & args(i))
                Return 2
            End If
        End While

        Dim failure As Exception = Nothing
        Dim worker As New Thread(
            Sub()
                Try
                    RunChecks(expectVersion, capturePath)
                Catch ex As Exception
                    failure = ex
                End Try
            End Sub)
        worker.SetApartmentState(ApartmentState.STA)
        worker.IsBackground = True
        worker.Start()
        If Not worker.Join(TimeSpan.FromSeconds(30)) Then
            Console.Error.WriteLine("UiKit.SampleHost: FAIL - STA verification timed out")
            Return 1
        End If
        If failure IsNot Nothing Then
            Console.Error.WriteLine("UiKit.SampleHost: FAIL - " & failure.Message)
            Return 1
        End If
        Console.WriteLine("UiKit.SampleHost: PASS")
        Return 0
    End Function

    Private Sub RunChecks(expectVersion As String, capturePath As String)
        Dim kitAsm As Assembly = GetType(KitThemes).Assembly
        Dim infoAttr As AssemblyInformationalVersionAttribute = kitAsm.GetCustomAttribute(Of AssemblyInformationalVersionAttribute)()
        Dim loadedVersion As String = If(infoAttr IsNot Nothing, infoAttr.InformationalVersion, kitAsm.GetName().Version.ToString())
        Console.WriteLine("Loaded Sza.UiKit: " & loadedVersion & " (" & kitAsm.Location & ")")

        If expectVersion.Length > 0 Then
            Require(
                String.Equals(NormalizeVersion(loadedVersion), NormalizeVersion(expectVersion), StringComparison.Ordinal),
                "loaded version '" & loadedVersion & "' does not match expected '" & expectVersion & "'")
        End If

        ' 1. Public themes and metrics across all shipped profiles
        For Each themeName As String In KitThemes.Names
            Dim palette As KitPalette = KitThemes.For(themeName)
            Require(palette IsNot Nothing, "KitThemes.For(" & themeName & ")")
        Next
        Require(KitMetrics.ForProfile(KitProfile.Compact, 1.0).RowHeight > 0, "compact metrics")
        Require(KitMetrics.ForProfile(KitProfile.Ordinary, 1.0).RowHeight > 0, "ordinary metrics")
        Require(KitMetrics.ForProfile(KitProfile.Touch, 1.0).TargetMin >= 48.0, "touch metrics")

        ' 2. Public settings-backup envelope reader
        Dim envelopeJson As String =
            "{""format"":""sza-settings-backup"",""version"":{""major"":1,""minor"":0}," &
            """producer"":""uikit-sample"",""exportedAt"":""2026-12-26T03:48:00Z""," &
            """settings"":{},""extensions"":{""uikit-sample"":{""general"":{""flag"":true}}}}"
        Dim parsedDoc As SettingsDocument = SettingsDocument.Parse(New UTF8Encoding(False).GetBytes(envelopeJson), "uikit-sample")
        Require(parsedDoc IsNot Nothing AndAlso String.Equals(parsedDoc.Producer, "uikit-sample", StringComparison.Ordinal), "SettingsDocument.Parse")

        ' 3. Headless offscreen WPF instantiation via KitApp.Ensure and UiKit.NativeConsumer.NativeChoiceTableWindow (never Show())
        Dim host As New SampleHost()
        Dim catalog As New KitCatalog("uikit-sample", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)())
        KitApp.Ensure(host, catalog)

        Dim tableData As New ChoiceTableData With {
            .CaptionHeading = "Action",
            .Columns = New ChoiceTableColumn() {
                New ChoiceTableColumn("none", "None"),
                New ChoiceTableColumn("allow", "Allow")
            },
            .Groups = New ChoiceTableGroup() {
                New ChoiceTableGroup("g1", "Sample group") With {
                    .SelectedColumnId = "allow",
                    .Rows = New ChoiceTableRow() {
                        New ChoiceTableRow("r1", "Sample item") With {.SelectedColumnId = "allow"}
                    }
                }
            }
        }
        Dim groups As SettingGroup() = {
            New SettingGroup("sample-group", "Sample group") With {
                .InitiallyOpen = True,
                .Rows = New SettingBase() {
                    New ChoiceTableSetting("sample-table", "Sample table") With {
                        .Read = Function() tableData,
                        .SelectCell = Function(sel) Task.CompletedTask
                    }
                }
            }
        }

        Dim window As New NativeChoiceTableWindow(groups)
        Try
            Require(window.RowsControl IsNot Nothing, "NativeChoiceTableWindow.RowsControl")
            Require(window.ScrollHost IsNot Nothing, "NativeChoiceTableWindow.ScrollHost")
            If capturePath.Length > 0 Then
                ' Shown-window capture mode (used strictly on the leased Windows stage machine, never on the owner desktop).
                window.Title = "Sza.UiKit Sample Consumer"
                window.WindowStartupLocation = WindowStartupLocation.Manual
                window.Left = 120.0
                window.Top = 80.0
                window.Width = 640.0
                window.Height = 480.0
                window.ResizeMode = ResizeMode.NoResize
                window.ShowInTaskbar = False
                Dim frame As New DispatcherFrame()
                Dim captureFailure As Exception = Nothing
                AddHandler window.ContentRendered,
                    Sub(s, e)
                        window.RefreshInPlace()
                        window.UpdateLayout()
                        Dim settle As New DispatcherTimer(DispatcherPriority.ApplicationIdle, window.Dispatcher) With {
                            .Interval = TimeSpan.FromMilliseconds(500)
                        }
                        AddHandler settle.Tick,
                            Sub(ts, te)
                                settle.Stop()
                                Try
                                    window.UpdateLayout()
                                    CaptureShownWindow(window, capturePath)
                                Catch ex As Exception
                                    captureFailure = ex
                                Finally
                                    frame.Continue = False
                                End Try
                            End Sub
                        settle.Start()
                    End Sub
                window.Show()
                Dispatcher.PushFrame(frame)
                If captureFailure IsNot Nothing Then
                    Throw New InvalidOperationException("Shown capture failed: " & captureFailure.Message, captureFailure)
                End If
            Else
                window.ApplyTemplate()
                window.ScrollHost.Measure(New Size(640.0, 480.0))
                window.ScrollHost.Arrange(New Rect(0.0, 0.0, 640.0, 480.0))
                window.ScrollHost.UpdateLayout()
                window.RefreshInPlace()
                window.ScrollHost.Measure(New Size(640.0, 480.0))
                window.ScrollHost.UpdateLayout()
                Require(Double.IsFinite(window.ScrollHost.DesiredSize.Width) AndAlso window.ScrollHost.DesiredSize.Width > 0, "offscreen width")
                Require(Double.IsFinite(window.ScrollHost.DesiredSize.Height) AndAlso window.ScrollHost.DesiredSize.Height > 0, "offscreen height")
                Console.WriteLine("Offscreen NativeChoiceTableWindow desired size: " &
                                  window.ScrollHost.DesiredSize.Width.ToString("0.##", CultureInfo.InvariantCulture) & "x" &
                                  window.ScrollHost.DesiredSize.Height.ToString("0.##", CultureInfo.InvariantCulture))
            End If
        Finally
            window.Close()
        End Try
    End Sub

End Module
