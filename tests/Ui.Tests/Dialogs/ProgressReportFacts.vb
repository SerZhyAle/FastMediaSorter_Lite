Option Strict On

Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Input
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class ProgressReportFacts

    <Fact>
    Public Sub Failing_job_shows_retry_and_close_and_retry_swaps_to_report_in_same_dialog()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim prevWriter = KitClipboard.Writer
                Try
                    KitClipboard.Writer = Function(data) True   ' never the owner's clipboard
                    Dim failAt As Integer = 2
                    Dim spec As New ProgressDialog(
                        "fixture-retry-copy",
                        "Копирование",
                        Async Function(sink, cancel)
                            sink.Stage(0)
                            sink.Report(0.4, "Шаг 1")
                            Await Task.Delay(10, cancel)
                            If failAt >= 0 Then Return JobResult.Failed("Нет доступа к папке назначения.")
                            Return JobResult.Done("Готово", DialogFixtures.CopyReport())
                        End Function) With {
                        .Stages = {"Подготовка", "Копирование"}
                    }

                    Dim dlg = KitDialogs.Build(spec, host)
                    dlg.Left = -20000
                    dlg.Top = -20000
                    dlg.ShowActivated = False
                    dlg.Show()
                    Try
                        Dim pView = Assert.IsType(Of ProgressView)(dlg.View)
                        ListTestHost.WaitFor(pView.ActiveTask, dlg.Dispatcher)

                        Assert.Equal(JobPhase.Failed, pView.Runner.Phase)
                        Assert.Equal("Нет доступа к папке назначения.", dlg.LineText)
                        Assert.NotNull(dlg.Bar.ButtonFor("retry"))
                        Assert.NotNull(dlg.Bar.ButtonFor("close"))

                        failAt = -1
                        Dim retryPress = dlg.PressAnswerForTestAsync("retry")
                        ListTestHost.WaitFor(retryPress, dlg.Dispatcher)
                        ListTestHost.WaitFor(pView.ActiveTask, dlg.Dispatcher)

                        ' Same KitDialog swapped in-place to ReportView
                        Assert.IsType(Of ReportView)(dlg.View)
                        Assert.Equal("fixture-copy-report", dlg.Spec.Id)

                        ' Copy keeps dialog open and shows Copied line
                        Dim copyPress = dlg.PressAnswerForTestAsync("copy")
                        ListTestHost.WaitFor(copyPress, dlg.Dispatcher)
                        Assert.Null(dlg.Outcome)
                        Assert.Equal(host.Strings.Copied, dlg.LineText)

                        ' Values in report are selectable read-only TextBoxes
                        Dim valueBox = KitListBox.FindVisualChild(Of TextBox)(dlg.View.Content)
                        Assert.NotNull(valueBox)
                        Assert.True(valueBox.IsReadOnly)
                    Finally
                        dlg.Close()
                    End Try
                Finally
                    KitClipboard.Writer = prevWriter
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Probe_poses_a_declared_failure_and_never_starts_the_job()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim runs As Integer = 0
                Const reason As String = "Нет доступа к папке назначения."
                Dim spec As New ProgressDialog(
                    "fixture-posed-failure",
                    "Копирование",
                    Function(sink, cancel)
                        runs += 1
                        Return Task.FromResult(JobResult.Done(""))
                    End Function) With {
                    .CanCancel = False,
                    .ProbeFailure = JobResult.Failed(reason)}
                Dim scene As New ProbeScene With {.Language = "ru", .SetId = "viewer-only", .State = "failed"}
                Dim sceneHost As New SceneHost(host, scene, SceneSets.Parts("viewer-only"))

                Using stage = ProbeStage.ForDialog(spec, scene, sceneHost, ProbeOptions.Default)
                    Assert.True(stage.StateApplied)
                    Dim bar = Assert.Single(ProbeStage.FindAllVisuals(Of AnswerBar)(stage.PageBody))
                    Assert.NotNull(bar.ButtonFor("retry"))
                    Assert.NotNull(bar.ButtonFor("close"))
                    Assert.Contains(ProbeStage.FindAllVisuals(Of NoteLine)(stage.PageBody),
                                    Function(n) String.Equals(n.Text, reason, StringComparison.Ordinal))
                    Assert.Equal(0, runs)
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub Report_with_both_sections_and_table_throws()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim bad As New ReportDialog("bad-report", "Bad", "Summary") With {
                    .Sections = {New ReportSection("S", {New ReportLine("A", "B")})},
                    .Table = ListFixtures.Operations(ListFixtures.Rows(2), New List(Of String)())
                }
                Assert.Throws(Of InvalidOperationException)(Function() KitDialogs.Build(bad, host))
            End Sub)
    End Sub

    <Fact>
    Public Sub Report_sections_align_values_in_a_shared_label_column()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim spec As New ReportDialog("file-details-align", "About file", "sample.png") With {
                    .Sections = {
                        New ReportSection("File", {
                            New ReportLine("Name", "sample.png"),
                            New ReportLine("Folder", "C:\Temp\sample"),
                            New ReportLine("Modified", "2026-12-09 23:38:53")
                        }),
                        New ReportSection("Image", {
                            New ReportLine("Resolution", "320 x 240"),
                            New ReportLine("Color depth", "32 bpp")
                        })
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

                    Dim boxes = ProbeStage.FindAllVisuals(Of TextBoxBase)(dlg.View.Content)
                    Assert.Equal(5, boxes.Count)
                    Dim firstX As Double = boxes(0).TransformToAncestor(dlg.View.Content).Transform(New Point(0, 0)).X
                    For i As Integer = 1 To boxes.Count - 1
                        Dim boxX As Double = boxes(i).TransformToAncestor(dlg.View.Content).Transform(New Point(0, 0)).X
                        Assert.True(Math.Abs(boxX - firstX) <= 0.5,
                                    $"Report value box {i} aligned at {boxX}, expected shared column {firstX}")
                    Next
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

    Private Shared Function RaisePreviewKey(target As UIElement, key As Key) As KeyEventArgs
        Dim args As New KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target), 0, key) With {
            .RoutedEvent = Keyboard.PreviewKeyDownEvent
        }
        target.RaiseEvent(args)
        Return args
    End Function

    <Fact>
    Public Sub Scrollable_report_pages_body_with_PageDown_and_PageUp_from_button_and_value_boxes()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim sections As New List(Of ReportSection)()
                For i As Integer = 1 To 12
                    Dim markedValue As String = ChrW(&H202A) & "C:\Sample\Section" & i & "\item.png" & ChrW(&H202C)
                    sections.Add(New ReportSection("Section " & i, {
                        New ReportLine("Line " & i, "Value " & i & " sample text"),
                        New ReportLine("Path " & i, markedValue)
                    }))
                Next
                Dim spec As New ReportDialog("report-pagedown", "Help", "Summary") With {
                    .Sections = sections.ToArray()
                }

                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.Show()
                Try
                    dlg.SizeToContent = SizeToContent.Manual
                    dlg.Height = 320
                    ListTestHost.Pump(dlg.Dispatcher)
                    dlg.UpdateLayout()

                    Assert.True(dlg.BodyScroll.ScrollableHeight > 0.0, "Report body must be vertically scrollable.")
                    Assert.Equal(0.0, dlg.BodyScroll.VerticalOffset)

                    ' 1. Focus on Close answer button outside _bodyScroll
                    Dim closeBtn = dlg.Bar.ButtonFor("close")
                    Assert.NotNull(closeBtn)
                    closeBtn.Focus()
                    ListTestHost.Pump(dlg.Dispatcher)
                    Assert.True(closeBtn.IsKeyboardFocused, "Close button must hold keyboard focus.")

                    Dim downBtnArgs = RaisePreviewKey(closeBtn, Key.PageDown)
                    ListTestHost.Pump(dlg.Dispatcher)
                    dlg.UpdateLayout()
                    Assert.True(downBtnArgs.Handled)
                    Dim afterDownFromBtn As Double = dlg.BodyScroll.VerticalOffset
                    Assert.True(afterDownFromBtn > 0.0, $"Expected PageDown on Close to scroll down, offset={afterDownFromBtn}.")

                    Dim upBtnArgs = RaisePreviewKey(closeBtn, Key.PageUp)
                    ListTestHost.Pump(dlg.Dispatcher)
                    dlg.UpdateLayout()
                    Assert.True(upBtnArgs.Handled)
                    Assert.True(dlg.BodyScroll.VerticalOffset < afterDownFromBtn,
                                $"Expected PageUp on Close to scroll up from {afterDownFromBtn}, got {dlg.BodyScroll.VerticalOffset}.")

                    ' 2. Focus on a read-only plain TextBox value box inside _bodyScroll
                    Dim boxes = ProbeStage.FindAllVisuals(Of TextBoxBase)(dlg.View.Content)
                    Dim plainBox = boxes.OfType(Of TextBox)().FirstOrDefault()
                    Assert.NotNull(plainBox)
                    dlg.BodyScroll.ScrollToTop()
                    dlg.UpdateLayout()
                    plainBox.Focus()
                    ListTestHost.Pump(dlg.Dispatcher)
                    Assert.True(plainBox.IsKeyboardFocused, "Plain value TextBox must hold keyboard focus.")

                    Dim downBoxArgs = RaisePreviewKey(plainBox, Key.PageDown)
                    ListTestHost.Pump(dlg.Dispatcher)
                    dlg.UpdateLayout()
                    Assert.True(downBoxArgs.Handled)
                    Dim afterDownFromBox As Double = dlg.BodyScroll.VerticalOffset
                    Assert.True(afterDownFromBox > 0.0, $"Expected PageDown on value TextBox to scroll down, offset={afterDownFromBox}.")

                    Dim upBoxArgs = RaisePreviewKey(plainBox, Key.PageUp)
                    ListTestHost.Pump(dlg.Dispatcher)
                    dlg.UpdateLayout()
                    Assert.True(upBoxArgs.Handled)
                    Assert.True(dlg.BodyScroll.VerticalOffset < afterDownFromBox,
                                $"Expected PageUp on value TextBox to scroll up from {afterDownFromBox}, got {dlg.BodyScroll.VerticalOffset}.")

                    ' 3. Focus on a read-only RichTextBox value box (bidi-marked value) inside _bodyScroll
                    Dim richBox = boxes.OfType(Of RichTextBox)().FirstOrDefault()
                    Assert.NotNull(richBox)
                    dlg.BodyScroll.ScrollToTop()
                    dlg.UpdateLayout()
                    richBox.Focus()
                    ListTestHost.Pump(dlg.Dispatcher)
                    Assert.True(richBox.IsKeyboardFocused, "Rich value RichTextBox must hold keyboard focus.")

                    Dim downRichArgs = RaisePreviewKey(richBox, Key.PageDown)
                    ListTestHost.Pump(dlg.Dispatcher)
                    dlg.UpdateLayout()
                    Assert.True(downRichArgs.Handled)
                    Assert.True(dlg.BodyScroll.VerticalOffset > 0.0, "Expected PageDown on RichTextBox value to scroll down.")

                    ' 4. Escape still closes the report dialog
                    Dim escArgs = RaisePreviewKey(richBox, Key.Escape)
                    ListTestHost.Pump(dlg.Dispatcher)
                    Assert.True(escArgs.Handled)
                    Assert.False(dlg.IsLoaded)
                    Assert.NotNull(dlg.Outcome)
                    Assert.Equal("close", dlg.Outcome.AnswerId)
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Non_scrollable_report_does_not_handle_PageDown_or_PageUp()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim spec As New ReportDialog("report-short", "Short", "Summary") With {
                    .Sections = {New ReportSection("One", {New ReportLine("Key", "Value")})}
                }
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    dlg.UpdateLayout()
                    Assert.Equal(0.0, dlg.BodyScroll.ScrollableHeight)

                    Dim closeBtn = dlg.Bar.ButtonFor("close")
                    Assert.NotNull(closeBtn)
                    closeBtn.Focus()
                    ListTestHost.Pump(dlg.Dispatcher)

                    Assert.False(RaisePreviewKey(closeBtn, Key.PageDown).Handled)
                    Assert.False(RaisePreviewKey(closeBtn, Key.PageUp).Handled)
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

End Class
