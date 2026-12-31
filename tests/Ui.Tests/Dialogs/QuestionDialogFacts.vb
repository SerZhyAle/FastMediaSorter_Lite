Option Strict On

Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class QuestionDialogFacts

    <Fact>
    Public Sub Details_style_allows_a_display_member_on_record_items()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost(dark:=False, factor:=1.0)
                Dim entry As New DialogAnswer("review", "Review file", AnswerRole.Affirmative)
                Dim records As New ListBox With {.ItemsSource = {entry}}
                records.SetResourceReference(FrameworkElement.StyleProperty, "Dialog.QuestionDetailsList")
                Assert.NotNull(records.Style)

                records.DisplayMemberPath = NameOf(DialogAnswer.Caption)

                Assert.Null(records.ItemTemplate)
                Assert.NotNull(records.ItemTemplateSelector)

                Dim question As New QuestionDialog("question", "Confirm", "Continue?") With {
                    .Details = Function() New String() {"Review file"}}
                Dim view As New QuestionView(question, host)
                Assert.NotNull(view.DetailsListBox.ItemTemplate)
            End Sub)
    End Sub

    <Fact>
    Public Sub Question_heading_is_semibold_and_detail_has_its_own_text_block()
        Sta.Run(
            Sub()
                Dim spec As New QuestionDialog("question", "Confirmation", "Continue?") With {
                    .Severity = Tone.Warning,
                    .Detail = "This changes the current selection."}
                Dim view As New QuestionView(spec, ListTestHost.EnsureHost(dark:=False, factor:=1.0))
                Dim body = Assert.IsType(Of StackPanel)(view.Content)
                Dim header = Assert.IsType(Of Grid)(body.Children(0))
                Dim text = Assert.IsType(Of StackPanel)(header.Children(1))
                Dim heading = Assert.IsType(Of TextBlock)(text.Children(0))
                Dim detail = Assert.IsType(Of TextBlock)(text.Children(1))

                Assert.Equal(spec.Message, heading.Text)
                Assert.Equal(600, heading.FontWeight.ToOpenTypeWeight())
                Assert.Equal(spec.Detail, detail.Text)
                Assert.Equal(FontWeights.Normal, detail.FontWeight)
            End Sub)
    End Sub

    <Fact>
    Public Sub DeleteFiles_dialog_lays_out_width_details_height_default_and_skip_rules()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost(dark:=False, factor:=1.0)
                DialogFixtures.SkipDelete = False
                Dim names = Enumerable.Range(1, 30).Select(Function(i) $"photo_{i:D3}.jpg").ToArray()
                Dim spec = DialogFixtures.DeleteFiles(names)
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    dlg.UpdateLayout()

                    Assert.True(Math.Abs(dlg.ActualWidth - host.Metrics().DialogNarrow) <= 2.0,
                                $"Dialog width={dlg.ActualWidth}, expected={host.Metrics().DialogNarrow}")

                    Dim cancelBtn = dlg.Bar.ButtonFor("cancel")
                    Dim deleteBtn = dlg.Bar.ButtonFor("delete")
                    Assert.NotNull(cancelBtn)
                    Assert.NotNull(deleteBtn)
                    Assert.Same(cancelBtn, dlg.Bar.DefaultButton)
                    Assert.False(deleteBtn.IsKeyboardFocused)

                    Dim qView = Assert.IsType(Of QuestionView)(dlg.View)
                    Assert.NotNull(qView.DetailsListBox)
                    Dim expectedH As Double = 8.0 * host.Metrics().RowHeight + (2.0 * host.Metrics().Border)
                    Assert.True(Math.Abs(qView.DetailsListBox.Height - expectedH) <= 1.0)

                    ' The list carries the question's name and its lines are full targets.
                    Assert.Equal(spec.Title, System.Windows.Automation.AutomationProperties.GetName(qView.DetailsListBox))
                    Dim firstLine = Assert.IsAssignableFrom(Of FrameworkElement)(
                        qView.DetailsListBox.ItemContainerGenerator.ContainerFromIndex(0))
                    Assert.True(firstLine.ActualHeight >= host.Metrics().TargetMin - 0.5,
                                $"Line height={firstLine.ActualHeight}, target={host.Metrics().TargetMin}")

                    ' Answer row stands at bottom of window
                    Dim barTop = dlg.Bar.TransformToAncestor(dlg).Transform(New Point(0, 0)).Y
                    Assert.True(barTop + dlg.Bar.ActualHeight <= dlg.ActualHeight + 2.0)
                Finally
                    dlg.Close()
                End Try

                ' SkipWhen returns delete without building a window
                DialogFixtures.SkipDelete = True
                Try
                    Dim skipped = KitDialogs.TryResolveSkipped(spec, host)
                    Assert.NotNull(skipped)
                    Assert.Equal("delete", skipped.AnswerId)
                    Assert.False(skipped.OptionChecked)

                    spec.SkippedAnswer = "missing-id"
                    Assert.Throws(Of InvalidOperationException)(Function() KitDialogs.TryResolveSkipped(spec, host))
                Finally
                    DialogFixtures.SkipDelete = False
                End Try
            End Sub)
    End Sub

    ' The test project has no StaFact attribute (no Xunit.StaFact package): Fact + Sta.Run is the STA form used here.
    <Fact>
    <Trait("Kind", "UiKit")>
    Public Sub BuildBody_IsTheClientAreaOfTheFrame()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost(dark:=False, factor:=1.75)
                DialogFixtures.SkipDelete = False
                Dim spec = DialogFixtures.DeleteFiles({"a.jpg", "b.jpg"})
                Dim body = KitDialogs.BuildBody(spec, host)

                Assert.NotNull(body)
                Assert.Null(body.Parent)
                Assert.Equal(400.0 * host.Metrics().Factor, body.Width, 3)
                Assert.True(Double.IsNaN(body.Height))

                Dim bar = FindVisual(Of AnswerBar)(body)
                Assert.NotNull(bar)
                Dim cancelBtn = bar.ButtonFor("cancel")
                Assert.NotNull(cancelBtn)
                Assert.Equal("cancel", System.Windows.Automation.AutomationProperties.GetAutomationId(cancelBtn))
                Assert.Equal("delete", System.Windows.Automation.AutomationProperties.GetAutomationId(bar.ButtonFor("delete")))
            End Sub)
    End Sub

    Private Shared Function FindVisual(Of T As DependencyObject)(root As DependencyObject) As T
        If root Is Nothing Then Return Nothing
        If TypeOf root Is T Then Return DirectCast(root, T)
        For Each child In LogicalTreeHelper.GetChildren(root).OfType(Of DependencyObject)()
            Dim hit = FindVisual(Of T)(child)
            If hit IsNot Nothing Then Return hit
        Next
        Return Nothing
    End Function

    <Theory>
    <InlineData(1.0)>
    <InlineData(1.75)>
    <InlineData(2.25)>
    Public Sub Answer_bar_stays_at_bottom_across_scales(factor As Double)
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost(dark:=True, factor:=factor)
                Dim dlg = KitDialogs.Build(DialogFixtures.Notice(), host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    dlg.UpdateLayout()
                    Assert.True(dlg.Bar.ActualHeight >= host.Metrics().AnswerRowHeight - 1.0)
                    Assert.True(Math.Abs(dlg.Width - host.Metrics().DialogNarrow) <= 1.0)
                Finally
                    dlg.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub KitDialog_hides_minimize_and_maximize_buttons_while_keeping_resize_frame()
        Const WsMaximizeBox As Long = &H10000L
        Const WsMinimizeBox As Long = &H20000L
        Const WsThickFrame As Long = &H40000L
        Const WsSysMenu As Long = &H80000L

        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost(dark:=False, factor:=1.0)
                Dim resizableSpec = DialogFixtures.DeleteFiles({"a.jpg", "b.jpg"})
                Dim resizableDlg = KitDialogs.Build(resizableSpec, host)
                resizableDlg.Left = -20000
                resizableDlg.Top = -20000
                resizableDlg.ShowActivated = False
                resizableDlg.Show()
                Try
                    ListTestHost.Pump(resizableDlg.Dispatcher)
                    Dim hwnd = New System.Windows.Interop.WindowInteropHelper(resizableDlg).Handle
                    Assert.NotEqual(IntPtr.Zero, hwnd)
                    Dim style = Sza.UiKit.Shell.ShellNative.WindowStyle(hwnd)
                    Assert.Equal(ResizeMode.CanResize, resizableDlg.ResizeMode)
                    Assert.NotEqual(0L, style And WsThickFrame)
                    Assert.NotEqual(0L, style And WsSysMenu)
                    Assert.Equal(0L, style And WsMinimizeBox)
                    Assert.Equal(0L, style And WsMaximizeBox)
                Finally
                    resizableDlg.Close()
                End Try

                Dim fixedDlg = KitDialogs.Build(DialogFixtures.Notice(), host)
                fixedDlg.Left = -20000
                fixedDlg.Top = -20000
                fixedDlg.ShowActivated = False
                fixedDlg.Show()
                Try
                    ListTestHost.Pump(fixedDlg.Dispatcher)
                    Dim hwnd = New System.Windows.Interop.WindowInteropHelper(fixedDlg).Handle
                    Assert.NotEqual(IntPtr.Zero, hwnd)
                    Dim fixedStyle = Sza.UiKit.Shell.ShellNative.WindowStyle(hwnd)
                    Assert.Equal(ResizeMode.NoResize, fixedDlg.ResizeMode)
                    Assert.Equal(0L, fixedStyle And WsThickFrame)
                    Assert.NotEqual(0L, fixedStyle And WsSysMenu)
                    Assert.Equal(0L, fixedStyle And WsMinimizeBox)
                    Assert.Equal(0L, fixedStyle And WsMaximizeBox)

                    ' Swapping a shown fixed dialog to a resizable view must not bring back min/max buttons.
                    fixedDlg.SwapView(resizableSpec, New QuestionView(resizableSpec, host))
                    ListTestHost.Pump(fixedDlg.Dispatcher)
                    Dim swappedStyle = Sza.UiKit.Shell.ShellNative.WindowStyle(hwnd)
                    Assert.Equal(ResizeMode.CanResize, fixedDlg.ResizeMode)
                    Assert.NotEqual(0L, swappedStyle And WsThickFrame)
                    Assert.NotEqual(0L, swappedStyle And WsSysMenu)
                    Assert.Equal(0L, swappedStyle And WsMinimizeBox)
                    Assert.Equal(0L, swappedStyle And WsMaximizeBox)
                Finally
                    fixedDlg.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Disabled_answer_buttons_clear_accent_and_danger_border_across_themes()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost(dark:=False, factor:=1.0)
                Dim spec As New QuestionDialog("disabled-answers", "Confirmation", "Proceed?") With {
                    .Answers = {
                        New DialogAnswer("cancel", "Cancel", AnswerRole.Cancel),
                        New DialogAnswer("ok", "Add", AnswerRole.Affirmative) With {.IsDefault = True},
                        New DialogAnswer("delete", "Delete", AnswerRole.Destructive)
                    }
                }
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    dlg.UpdateLayout()

                    Dim ordinaryBtn = dlg.Bar.ButtonFor("cancel")
                    Dim defaultBtn = dlg.Bar.ButtonFor("ok")
                    Dim destructiveBtn = dlg.Bar.ButtonFor("delete")
                    Assert.NotNull(ordinaryBtn)
                    Assert.NotNull(defaultBtn)
                    Assert.NotNull(destructiveBtn)
                    Assert.Same(defaultBtn, dlg.Bar.DefaultButton)

                    Dim ordinaryFace = Assert.IsType(Of Border)(ordinaryBtn.Template.FindName("Face", ordinaryBtn))
                    Dim defaultFace = Assert.IsType(Of Border)(defaultBtn.Template.FindName("Face", defaultBtn))
                    Dim destructiveFace = Assert.IsType(Of Border)(destructiveBtn.Template.FindName("Face", destructiveBtn))

                    Dim singleThickness = Assert.IsType(Of Thickness)(ordinaryBtn.TryFindResource("Metric.BorderThickness"))
                    Dim defaultThickness = New Thickness(host.Metrics().Hair2)

                    Dim palettes As KitPalette() = {
                        ScenePalettes.For("light"),
                        ScenePalettes.For("dark"),
                        ScenePalettes.For("contrast")
                    }

                    For Each pal As KitPalette In palettes
                        host.SetPalette(pal)
                        host.RaiseThemeChanged()
                        ListTestHost.Pump(dlg.Dispatcher)
                        dlg.UpdateLayout()

                        Assert.Equal(pal.ColorOf("SurfaceRaised"), Assert.IsType(Of SolidColorBrush)(ordinaryFace.Background).Color)
                        Assert.Equal(pal.ColorOf("Hairline"), Assert.IsType(Of SolidColorBrush)(ordinaryFace.BorderBrush).Color)
                        Assert.Equal(pal.ColorOf("TextPrimary"), Assert.IsType(Of SolidColorBrush)(ordinaryBtn.Foreground).Color)
                        Assert.Equal(pal.ColorOf("AccentRing"), Assert.IsType(Of SolidColorBrush)(defaultFace.BorderBrush).Color)
                        Assert.Equal(defaultThickness, defaultFace.BorderThickness)
                        Assert.Equal(pal.ColorOf("Danger"), Assert.IsType(Of SolidColorBrush)(destructiveFace.BorderBrush).Color)
                        Assert.Equal(pal.ColorOf("Danger"), Assert.IsType(Of SolidColorBrush)(destructiveBtn.Foreground).Color)

                        dlg.Bar.SetBusy(True)
                        ListTestHost.Pump(dlg.Dispatcher)
                        dlg.UpdateLayout()

                        For Each btn As Button In {ordinaryBtn, defaultBtn, destructiveBtn}
                            Dim face = Assert.IsType(Of Border)(btn.Template.FindName("Face", btn))
                            Assert.False(btn.IsEnabled)
                            Assert.Equal(pal.ColorOf("SurfaceWindow"), Assert.IsType(Of SolidColorBrush)(face.Background).Color)
                            Assert.Equal(pal.ColorOf("DisabledFrame"), Assert.IsType(Of SolidColorBrush)(face.BorderBrush).Color)
                            Assert.Equal(singleThickness, face.BorderThickness)
                            Assert.Equal(pal.ColorOf("TextDisabled"), Assert.IsType(Of SolidColorBrush)(btn.Foreground).Color)
                        Next

                        dlg.Bar.SetBusy(False)
                        ListTestHost.Pump(dlg.Dispatcher)
                        dlg.UpdateLayout()

                        Assert.True(defaultBtn.IsEnabled)
                        Assert.Equal(pal.ColorOf("AccentRing"), Assert.IsType(Of SolidColorBrush)(defaultFace.BorderBrush).Color)
                        Assert.Equal(defaultThickness, defaultFace.BorderThickness)
                        Assert.Equal(pal.ColorOf("Danger"), Assert.IsType(Of SolidColorBrush)(destructiveFace.BorderBrush).Color)
                        Assert.Equal(pal.ColorOf("Danger"), Assert.IsType(Of SolidColorBrush)(destructiveBtn.Foreground).Color)
                    Next
                Finally
                    dlg.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Native_hwnd_owned_dialog_centers_over_owner_and_clamps_to_work_area()
        ' Pure geometry: fullscreen 1920x1080 (FMSWIN-1054 repro), offset viewer, partially off-screen owner,
        ' minimized off-screen owner fallback to work area, secondary monitor with negative coords, 150% DPI,
        ' taller/wider than work area, empty current rect, empty owner rect fallback, and empty work area.
        Assert.Equal(New Int32Rect(740, 430, 440, 220),
                     KitDialog.CenterRectOverOwner(New Int32Rect(26, 26, 440, 220), New Int32Rect(0, 0, 1920, 1080), New Int32Rect(0, 0, 1920, 1032)))
        Assert.Equal(New Int32Rect(780, 440, 440, 220),
                     KitDialog.CenterRectOverOwner(New Int32Rect(26, 26, 440, 220), New Int32Rect(500, 200, 1000, 700), New Int32Rect(0, 0, 1920, 1032)))
        Assert.Equal(New Int32Rect(1480, 812, 440, 220),
                     KitDialog.CenterRectOverOwner(New Int32Rect(26, 26, 440, 220), New Int32Rect(1500, 800, 800, 600), New Int32Rect(0, 0, 1920, 1032)))
        Assert.Equal(New Int32Rect(740, 406, 440, 220),
                     KitDialog.CenterRectOverOwner(New Int32Rect(26, 26, 440, 220), New Int32Rect(-32000, -32000, 160, 28), New Int32Rect(0, 0, 1920, 1032)))
        Assert.Equal(New Int32Rect(-1180, 430, 440, 220),
                     KitDialog.CenterRectOverOwner(New Int32Rect(-1894, 26, 440, 220), New Int32Rect(-1920, 0, 1920, 1080), New Int32Rect(-1920, 0, 1920, 1032)))
        Assert.Equal(New Int32Rect(630, 375, 660, 330),
                     KitDialog.CenterRectOverOwner(New Int32Rect(39, 39, 660, 330), New Int32Rect(0, 0, 1920, 1080), New Int32Rect(0, 0, 1920, 1008)))
        Assert.Equal(New Int32Rect(0, 0, 2000, 1200),
                     KitDialog.CenterRectOverOwner(New Int32Rect(26, 26, 2000, 1200), New Int32Rect(0, 0, 1920, 1080), New Int32Rect(0, 0, 1920, 1032)))
        Assert.Equal(New Int32Rect(26, 26, 0, 220),
                     KitDialog.CenterRectOverOwner(New Int32Rect(26, 26, 0, 220), New Int32Rect(0, 0, 1920, 1080), New Int32Rect(0, 0, 1920, 1032)))
        Assert.Equal(New Int32Rect(740, 406, 440, 220),
                     KitDialog.CenterRectOverOwner(New Int32Rect(26, 26, 440, 220), Int32Rect.Empty, New Int32Rect(0, 0, 1920, 1032)))
        Assert.Equal(New Int32Rect(740, 430, 440, 220),
                     KitDialog.CenterRectOverOwner(New Int32Rect(26, 26, 440, 220), New Int32Rect(0, 0, 1920, 1080), Int32Rect.Empty))

        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost(dark:=False, factor:=1.0)
                Dim fakeOwner As New IntPtr(12345)
                Dim ownerRect As New Int32Rect(0, 0, 1920, 1080)
                Dim work As New Int32Rect(0, 0, 1920, 1032)
                Dim moved As New List(Of Int32Rect)()
                Dim spec As New QuestionDialog("q.delete-one", "Confirm delete", "Move photo.jpg to Recycle Bin?") With {
                    .Width = DialogWidth.Narrow,
                    .Answers = New DialogAnswer() {
                        New DialogAnswer("delete", "Delete", AnswerRole.Destructive),
                        New DialogAnswer("cancel", "Cancel", AnswerRole.Cancel) With {.IsDefault = True}
                    }
                }
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.WindowStartupLocation = WindowStartupLocation.Manual
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.WorkAreaReader = Function(hwnd) work
                dlg.WindowRectReader = Function(hwnd)
                                           If hwnd = fakeOwner Then Return ownerRect
                                           Return New Int32Rect(26, 26, 440, 220)
                                       End Function
                dlg.WindowMover = Sub(hwnd, rect) moved.Add(rect)
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    ' Manual startup location is never moved.
                    dlg.OwnerHandleForPrep = fakeOwner
                    moved.Clear()
                    dlg.CenterOverOwner()
                    Assert.Empty(moved)

                    ' CenterOwner with a native owner handle centers over the owner's rect.
                    dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner
                    dlg.CenterOverOwner()
                    Assert.Single(moved)
                    Assert.Equal(New Int32Rect(740, 430, 0, 0), moved(0))

                    ' Zero owner handle skips native centering.
                    dlg.OwnerHandleForPrep = IntPtr.Zero
                    moved.Clear()
                    dlg.CenterOverOwner()
                    Assert.Empty(moved)
                Finally
                    dlg.Close()
                End Try
            End Sub)
    End Sub

End Class
