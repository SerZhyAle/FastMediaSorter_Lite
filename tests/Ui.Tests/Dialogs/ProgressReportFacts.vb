Option Strict On

Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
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

End Class
