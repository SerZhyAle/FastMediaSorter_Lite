Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Runtime.InteropServices
Imports System.Text.RegularExpressions
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Interop
Imports System.Windows.Media
Imports fmsl
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Xunit
Imports Drawing = System.Drawing
Imports Forms = System.Windows.Forms

''' <summary>The viewer's floating notice as data and arithmetic (FMSWIN-0393, slice 23-P). A notice is not a window of
''' the catalog, so there is no Window trait.</summary>
<Trait("Kind", "UiModel")>
Public NotInheritable Class ViewerNoticeFacts

    <Fact>
    Public Sub Information_is_never_a_notice()
        Assert.False(NotifyRules.ShouldToast(NotifyLevel.Info, statusLineVisible:=False))
        Assert.Equal(0, NotifyRules.ToastMilliseconds(NotifyLevel.Info))
    End Sub

    <Theory>
    <InlineData(1, 2500)>
    <InlineData(2, 3000)>
    Public Sub A_warning_and_an_error_are_an_owned_anchored_card_with_their_lifetime(levelValue As Integer, milliseconds As Integer)
        Dim level As NotifyLevel = CType(levelValue, NotifyLevel)
        Dim anchor As Func(Of Drawing.Rectangle) = Function() New Drawing.Rectangle(1, 2, 3, 4)

        Dim spec = ViewerNotices.Toast(New NotifyMessage("refused", level), New IntPtr(42), anchor)

        Assert.Equal("notice", spec.Id)
        Assert.Equal(NoticeKind.Toast, spec.Kind)
        Assert.Equal(NoticeLook.Card, spec.Look)
        Assert.Equal("refused", spec.Text.Invoke())
        Assert.Equal(If(level = NotifyLevel.Error, Tone.Danger, Tone.Warning), spec.Tone)
        Assert.Equal(TimeSpan.FromMilliseconds(milliseconds), spec.Timeout)
        Assert.Equal(New IntPtr(42), spec.OwnerHandle)
        Assert.Same(anchor, spec.Anchor)
        Assert.Null(spec.Commands)
        Assert.Null(spec.Glyph)
    End Sub

    <Theory>
    <InlineData(0, 0, 1920, 1080)>
    <InlineData(-1281, 40, 1280, 983)>
    <InlineData(10, 10, 150, 90)>
    Public Sub The_card_lies_where_the_old_toast_lay(x As Integer, y As Integer, width As Integer, height As Integer)
        Dim media As New Drawing.Rectangle(x, y, width, height)
        Dim old = DialogPlacement.ToastBounds(media, New Drawing.Size(401, 121), 64)

        Dim placed = NoticePlacement.OverAnchor(New Rect(x, y, width, height), New Size(401, 121), 64)

        Assert.Equal(old, New Drawing.Rectangle(CInt(placed.X), CInt(placed.Y), CInt(placed.Width), CInt(placed.Height)))
    End Sub

    <Theory>
    <InlineData(100, 100)>
    <InlineData(190, 160)>
    <InlineData(400, 352)>
    <InlineData(1920, 560)>
    Public Sub The_card_has_the_old_toasts_width_limit(anchorWidth As Integer, expected As Integer)
        Assert.Equal(CDbl(expected), NoticePlacement.AnchoredWidthLimit(anchorWidth, 1.0))
    End Sub

    <Fact>
    Public Sub The_cards_text_and_stripes_read_on_its_fill()
        Assert.True(Sza.UiKit.Host.KitPalette.Contrast(NoticeCard.Ink, NoticeCard.Fill) >= 7.0)
        For Each tone As Tone In {Tone.Warning, Tone.Danger}
            Assert.True(Sza.UiKit.Host.KitPalette.Contrast(NoticeCard.StripeFor(tone), NoticeCard.Fill) >= 4.5)
        Next
    End Sub

    <Fact>
    Public Sub A_card_takes_no_command()
        Dim spec As New NoticeSpec("bad", NoticeKind.Toast, Function() "x") With {
            .Look = NoticeLook.Card,
            .Commands = {New KitCommand("c1", "1", Function(c) Task.CompletedTask)}}
        Assert.Throws(Of ArgumentException)(Sub()
                                                Dim unused = KitNotices.Show(spec)
                                            End Sub)
    End Sub

    ''' <summary>One notice at a time: the viewer takes the one on screen down before it raises the next.</summary>
    <Fact>
    Public Sub A_second_message_replaces_the_first()
        Dim source As String = String.Join(vbLf, ScanFiles.Lines("src/Main_Form.Notify.vb"))
        Dim body As Integer = source.IndexOf("Private Sub ShowToast(", StringComparison.Ordinal)
        Assert.True(body >= 0)
        Dim dismiss As Integer = source.IndexOf("DismissNotifyToast()", body, StringComparison.Ordinal)
        Dim show As Integer = source.IndexOf("KitNotices.Show(", body, StringComparison.Ordinal)
        Assert.True(dismiss > body AndAlso show > dismiss, "ShowToast raises a notice without taking the old one down")
    End Sub

    ''' <summary>Every WinForms/tray/background-event file calling KitNotices.Show must call KitWindows.EnsureApp()
    ''' earlier in the same method (and after any UI-thread dispatch line) so theme and metric resources are merged
    ''' before FloatingNotice resolves DynamicResource references (FMSWIN-1496).</summary>
    <Fact>
    Public Sub Every_top_level_notice_call_site_ensures_the_kit_app_first()
        Dim files As String() = {
            "src/Main_Form.RemoteControl.vb",
            "src/Main_Form.Notify.vb",
            "src/Main_Form.AppCommands.vb",
            "src/RemoteConsentPrompt.vb",
            "src/ExternalControl/RemotePowerNotice.vb",
            "src/FastMediaSorterCompanion/TrayContext.RemoteCommand.vb",
            "src/FastMediaSorterCompanion/Core/ScheduledRemoteConsentPrompt.vb"
        }
        Dim methodStart As New Regex(
            "^\s*(?:(?:Public|Private|Friend|Protected|Shared|Overloads|Overrides|Async|Iterator|NotOverridable|MustOverride)\s+)*(?:Sub|Function)\s+[A-Za-z_][A-Za-z0-9_]*\s*\(",
            RegexOptions.Compiled)
        Dim dispatchRx As New Regex("\b(?:_post\.Invoke|PostRemoteCommand|PostToUi|notice\.Show)\s*\(", RegexOptions.Compiled)

        For Each relPath As String In files
            Dim lines As String() = ScanFiles.Lines(relPath)
            Assert.True(lines.Length > 0, "Missing source file: " & relPath)
            Dim showCount As Integer = 0
            Dim lastEnsureLine As Integer = -1
            Dim lastDispatchLine As Integer = -1

            For i As Integer = 0 To lines.Length - 1
                Dim code As String = ScanFiles.Code(lines(i))
                If methodStart.IsMatch(code) Then
                    lastEnsureLine = -1
                    lastDispatchLine = -1
                End If
                If dispatchRx.IsMatch(code) Then lastDispatchLine = i
                If code.Contains("KitWindows.EnsureApp()", StringComparison.Ordinal) Then lastEnsureLine = i
                If code.Contains("KitNotices.Show(", StringComparison.Ordinal) Then
                    showCount += 1
                    Dim floorLine As Integer = Math.Max(0, lastDispatchLine + 1)
                    Assert.True(lastEnsureLine >= floorLine AndAlso lastEnsureLine < i,
                                $"{relPath}:{i + 1} calls KitNotices.Show( without KitWindows.EnsureApp() earlier in the same method/dispatch")
                End If
            Next

            Assert.True(showCount > 0, "No KitNotices.Show( call found in " & relPath)
        Next
    End Sub

End Class

''' <summary>The notice as a window: what the WinForms toast it replaces did on screen. The owner stands far off screen
''' and is shown without activation.</summary>
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class ViewerNoticeWindowFacts

    Private Const GwlExStyle As Integer = -20
    Private Const GwOwner As UInteger = 4UI
    Private Const WsExTopmost As Integer = &H8
    Private Const WsExTransparent As Integer = &H20
    Private Const WsExToolWindow As Integer = &H80
    Private Const WsExLayered As Integer = &H80000
    Private Const WsExNoActivate As Integer = &H8000000

    <Theory>
    <InlineData(False, False)>
    <InlineData(True, True)>
    Public Sub The_card_is_owned_never_active_click_through_and_over_its_anchor(topMost As Boolean, rightToLeft As Boolean)
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                host.IsRightToLeft = rightToLeft
                Using owner As QuietOwner = QuietOwner.Open(topMost)
                    Dim anchor As Func(Of Drawing.Rectangle) = Function() owner.RectangleToScreen(owner.ClientRectangle)
                    Dim message As New NotifyMessage("The slot is offline", NotifyLevel.Error)
                    Using shown As IDisposable = KitNotices.Show(ViewerNotices.Toast(message, owner.Handle, anchor))
                        Dim notice = Assert.Single(KitNotices.Open, Function(n) n.Spec.Id = "notice")
                        ListTestHost.Pump(notice.Dispatcher)
                        Dim hwnd As IntPtr = New WindowInteropHelper(notice).Handle

                        Dim style As Integer = GetWindowLong(hwnd, GwlExStyle)
                        For Each bit As Integer In {WsExNoActivate, WsExTransparent, WsExLayered, WsExToolWindow}
                            Assert.True((style And bit) <> 0, "missing extended style " & bit.ToString("X"))
                        Next
                        Assert.Equal(topMost, (style And WsExTopmost) <> 0)
                        Assert.Equal(owner.Handle, GetWindow(hwnd, GwOwner))
                        Assert.False(notice.IsActive)
                        Assert.NotEqual(hwnd, GetActiveWindow())
                        Assert.Equal(0.94, notice.Opacity)
                        Assert.Equal(If(rightToLeft, FlowDirection.RightToLeft, FlowDirection.LeftToRight), notice.FlowDirection)

                        Dim media As Drawing.Rectangle = anchor.Invoke()
                        Dim r As NativeRect = Nothing
                        Assert.True(GetWindowRect(hwnd, r))
                        Dim scale As Double = GetDpiForWindow(owner.Handle) / 96.0
                        Assert.True(r.Left >= media.Left AndAlso r.Right <= media.Right AndAlso r.Top >= media.Top, "inside the media area")
                        Assert.InRange(Math.Abs((r.Left + r.Right) / 2.0 - (media.Left + media.Width / 2.0)), 0.0, 2.0)
                        Assert.InRange(Math.Abs(r.Bottom - (media.Bottom - 64.0 * scale)), 0.0, 2.0)

                        owner.WindowState = Forms.FormWindowState.Minimized
                        ListTestHost.Pump(notice.Dispatcher)
                        Assert.False(IsWindowVisible(hwnd), "hidden with its minimised owner")
                    End Using
                    Assert.DoesNotContain(KitNotices.Open, Function(n) n.Spec.Id = "notice")
                End Using
                host.IsRightToLeft = False
            End Sub)
    End Sub

    <Fact>
    Public Sub The_card_goes_by_itself_and_with_its_owner()
        Sta.Run(
            Sub()
                ListTestHost.EnsureHost()
                Using owner As QuietOwner = QuietOwner.Open(False)
                    Dim anchor As Func(Of Drawing.Rectangle) = Function() owner.RectangleToScreen(owner.ClientRectangle)
                    Dim quick As New NoticeSpec("quick-card", NoticeKind.Toast, Function() "x") With {
                        .Look = NoticeLook.Card, .OwnerHandle = owner.Handle, .Anchor = anchor,
                        .Timeout = TimeSpan.FromMilliseconds(100)}
                    Using shown As IDisposable = KitNotices.Show(quick)
                        Dim notice = Assert.Single(KitNotices.Open, Function(n) n.Spec.Id = "quick-card")
                        ListTestHost.WaitFor(Task.Delay(350), notice.Dispatcher)
                        Assert.DoesNotContain(KitNotices.Open, Function(n) n.Spec.Id = "quick-card")
                    End Using

                    Dim lasting As New NoticeSpec("orphan-card", NoticeKind.Toast, Function() "x") With {
                        .Look = NoticeLook.Card, .OwnerHandle = owner.Handle, .Anchor = anchor,
                        .Timeout = TimeSpan.FromSeconds(30)}
                    Using shown As IDisposable = KitNotices.Show(lasting)
                        Dim notice = Assert.Single(KitNotices.Open, Function(n) n.Spec.Id = "orphan-card")
                        owner.Close()
                        ListTestHost.Pump(notice.Dispatcher)
                        Assert.DoesNotContain(KitNotices.Open, Function(n) n.Spec.Id = "orphan-card")
                    End Using
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub A_standard_notice_is_what_it_was()
        Sta.Run(
            Sub()
                ListTestHost.EnsureHost()
                Dim spec As New NoticeSpec("plain-toast", NoticeKind.Toast, Function() "x")
                Using shown As IDisposable = KitNotices.Show(spec)
                    Dim notice = Assert.Single(KitNotices.Open, Function(n) n.Spec.Id = "plain-toast")
                    ListTestHost.Pump(notice.Dispatcher)
                    Dim hwnd As IntPtr = New WindowInteropHelper(notice).Handle
                    Dim style As Integer = GetWindowLong(hwnd, GwlExStyle)
                    Assert.True(notice.Topmost)
                    Assert.False(notice.AllowsTransparency)
                    Assert.Equal(0, style And WsExTransparent)
                    Assert.True((style And WsExNoActivate) <> 0)
                End Using
            End Sub)
    End Sub

    ''' <summary>FMSWIN-1496: with KitApp initialized, the same-PC joined notice resolves opaque themed surface and
    ''' readable StatusInk text (&gt;= 4.5:1) plus a styled KitCommandButton in both light and dark themes.</summary>
    <Fact>
    Public Sub The_joined_notice_resolves_themed_surface_and_readable_text_contrast_in_light_and_dark()
        Sta.Run(
            Sub()
                Try
                    For Each dark As Boolean In {False, True}
                        Dim host = ListTestHost.EnsureHost(dark:=dark)
                        Dim spec As New NoticeSpec("notice-same-pc-joined", NoticeKind.Toast,
                                                   Function() "Fast Media Sorter on this device joined your devices.") With {
                            .Commands = {New KitCommand("notice-same-pc-undo", "Undo", Function(c) Task.CompletedTask)},
                            .Timeout = TimeSpan.FromSeconds(12)
                        }
                        Using notice = KitNotices.Build(spec, host)
                            Dim body = Assert.IsAssignableFrom(Of Border)(notice.Content)
                            body.Measure(New Size(Double.PositiveInfinity, Double.PositiveInfinity))

                            Dim expectedSurface As Color = host.Palette().ColorOf("SurfaceRaised")
                            Dim windowBg = Assert.IsType(Of SolidColorBrush)(notice.Background)
                            Assert.Equal(CByte(255), windowBg.Color.A)
                            Assert.Equal(expectedSurface, windowBg.Color)

                            Dim frameBg = Assert.IsType(Of SolidColorBrush)(body.Background)
                            Assert.Equal(CByte(255), frameBg.Color.A)
                            Assert.Equal(expectedSurface, frameBg.Color)

                            Dim tb = FindLogicalChild(Of TextBlock)(body)
                            Assert.NotNull(tb)
                            Assert.Contains("joined your devices", tb.Text, StringComparison.Ordinal)
                            Dim inkBrush = Assert.IsType(Of SolidColorBrush)(tb.Foreground)
                            Assert.Equal(CByte(255), inkBrush.Color.A)
                            Assert.Equal(host.Palette().ColorOf("StatusInk"), inkBrush.Color)
                            Assert.True(KitPalette.Contrast(inkBrush.Color, frameBg.Color) >= 4.5,
                                        $"dark={dark}: notice text contrast {KitPalette.Contrast(inkBrush.Color, frameBg.Color):0.00}:1 < 4.5:1")

                            Dim btn = FindLogicalChild(Of KitCommandButton)(body)
                            Assert.NotNull(btn)
                            Assert.NotNull(btn.Style)
                        End Using
                    Next
                Finally
                    ListTestHost.EnsureHost(dark:=True)
                End Try
            End Sub)
    End Sub

    Private Shared Function FindLogicalChild(Of T As DependencyObject)(root As DependencyObject) As T
        If root Is Nothing Then Return Nothing
        Dim match As T = TryCast(root, T)
        If match IsNot Nothing Then Return match
        For Each child As Object In LogicalTreeHelper.GetChildren(root)
            Dim dep As DependencyObject = TryCast(child, DependencyObject)
            If dep Is Nothing Then Continue For
            Dim found As T = FindLogicalChild(Of T)(dep)
            If found IsNot Nothing Then Return found
        Next
        Return Nothing
    End Function

    Private NotInheritable Class QuietOwner
        Inherits Forms.Form

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property

        Friend Shared Function Open(topMost As Boolean) As QuietOwner
            Dim owner As New QuietOwner With {
                .StartPosition = Forms.FormStartPosition.Manual,
                .ShowInTaskbar = False,
                .Bounds = New Drawing.Rectangle(-20000, -20000, 900, 600),
                .TopMost = topMost
            }
            owner.Show()
            Return owner
        End Function

    End Class

    <StructLayout(LayoutKind.Sequential)>
    Private Structure NativeRect
        Public Left As Integer
        Public Top As Integer
        Public Right As Integer
        Public Bottom As Integer
    End Structure

    <DllImport("user32.dll", EntryPoint:="GetWindowLongW")>
    Private Shared Function GetWindowLong(hWnd As IntPtr, index As Integer) As Integer
    End Function

    <DllImport("user32.dll")>
    Private Shared Function GetWindow(hWnd As IntPtr, command As UInteger) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Shared Function GetActiveWindow() As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Shared Function GetWindowRect(hWnd As IntPtr, ByRef rect As NativeRect) As Boolean
    End Function

    <DllImport("user32.dll")>
    Private Shared Function GetDpiForWindow(hWnd As IntPtr) As UInteger
    End Function

    <DllImport("user32.dll")>
    Private Shared Function IsWindowVisible(hWnd As IntPtr) As Boolean
    End Function

End Class
