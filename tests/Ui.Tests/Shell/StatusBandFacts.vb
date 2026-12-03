Option Strict On

Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class StatusBandFacts

    Private Shared Sub PumpFor(ms As Integer)
        Dim stopAt As Long = Environment.TickCount64 + ms
        While Environment.TickCount64 < stopAt
            Sta.PumpDispatcher()
            Thread.Sleep(10)
        End While
    End Sub

    <Fact>
    Public Sub Merge_RunningOverNoticeOverDeclared_And_CommandSurvivesNotice()
        Dim cmd As New KitCommand("c1", "Cmd", Function(c) Task.CompletedTask)
        Dim decl As New StatusLine With {.Text = "decl", .Tone = Tone.Ok, .Command = cmd}
        Dim notice As New StatusLine With {.Text = "notice", .Tone = Tone.Warning}
        Dim running As New StatusLine With {.Text = "run", .Tone = Tone.Info, .Fraction = 0.25}

        Assert.Null(StatusBand.Merge(Nothing, Nothing, Nothing))
        Assert.Equal("decl", StatusBand.Merge(decl, Nothing, Nothing).Text)
        Assert.Equal("notice", StatusBand.Merge(Nothing, notice, Nothing).Text)
        Assert.Equal("run", StatusBand.Merge(Nothing, Nothing, running).Text)
        Assert.Equal("run", StatusBand.Merge(decl, notice, running).Text)
        Assert.Equal("run", StatusBand.Merge(Nothing, notice, running).Text)
        Assert.Equal("run", StatusBand.Merge(decl, Nothing, running).Text)

        Dim merged = StatusBand.Merge(decl, notice, Nothing)
        Assert.Equal("notice", merged.Text)
        Assert.Same(cmd, merged.Command)

        Dim pageStatus As New StatusLine With {.Text = "page", .Tone = Tone.Danger}
        Assert.Equal("page", StatusBand.Merge(decl, Nothing, Nothing, pageStatus).Text)
        Assert.Equal(Tone.Danger, StatusBand.Merge(decl, Nothing, Nothing, pageStatus).Tone)
        Assert.Equal("notice", StatusBand.Merge(decl, notice, Nothing, pageStatus).Text)
        Assert.Equal("run", StatusBand.Merge(decl, notice, running, pageStatus).Text)
    End Sub

    <Fact>
    Public Sub PageStatus_Persists_Across_Notice_And_Running_Work()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim spec As New WindowSpec("st-page", Function() "PageStatus", Function() New NavTree()) With {
                    .Kind = WindowKind.Canvas,
                    .StatusLine = Nothing
                }
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(spec, host)
                Try
                    Dim ps As PageSession = DirectCast(w.Session, PageSession)
                    ps.NoticeLife = TimeSpan.FromMilliseconds(50)

                    ps.SetStatus("1200 x 800", Tone.Neutral)
                    Assert.True(w.StatusBandControl.HasContent)
                    Assert.Equal("1200 x 800", w.StatusBandControl.Text)

                    ps.Notify("Saved", Tone.Ok)
                    Assert.Equal("Saved", w.StatusBandControl.Text)
                    PumpFor(200)
                    Assert.Equal("1200 x 800", w.StatusBandControl.Text)

                    Dim runTask As Task = ps.RunInStatusAsync("Working", Function(sink, ct) Task.CompletedTask)
                    PumpFor(50)
                    Assert.True(runTask.IsCompletedSuccessfully)
                    Assert.Equal("1200 x 800", w.StatusBandControl.Text)

                    ps.SetStatus(Nothing)
                    Assert.False(w.StatusBandControl.HasContent)
                Finally
                    w.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub ToneGlyph_Table()
        Dim root As String = HostTypeFacts.FindRepoRoot()
        Assert.Null(StatusBand.ToneGlyph(Tone.Neutral))
        Dim pairs = {
            Tuple.Create(Tone.Ok, "status.ok"),
            Tuple.Create(Tone.Info, "app.info"),
            Tuple.Create(Tone.Warning, "status.warning"),
            Tuple.Create(Tone.Danger, "status.error")
        }
        For Each p In pairs
            Dim glyph As String = StatusBand.ToneGlyph(p.Item1)
            Assert.Equal(p.Item2, glyph)
            Assert.True(File.Exists(Path.Combine(root, "assets", "glyphs", glyph & ".svg")))
        Next
    End Sub

    <Fact>
    Public Sub Notice_Expires_And_NoStatusLine_AppearsOnlyForNotice()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim specWith As New WindowSpec("st-1", Function() "St", Function() New NavTree()) With {
                    .StatusLine = Function() New StatusLine With {.Text = "Declared", .Tone = Tone.Ok}
                }
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {specWith}, Array.Empty(Of DialogScene)()))
                Dim w1 As New KitWindow(specWith, host)
                Dim ps1 As PageSession = DirectCast(w1.Session, PageSession)
                ps1.NoticeLife = TimeSpan.FromMilliseconds(50)

                Assert.Equal("Declared", w1.StatusBandControl.Text)
                ps1.Notify("Temp", Tone.Warning)
                Assert.Equal("Temp", w1.StatusBandControl.Text)
                PumpFor(200)
                Assert.Equal("Declared", w1.StatusBandControl.Text)

                Dim specNone As New WindowSpec("st-2", Function() "St2", Function() New NavTree()) With {.StatusLine = Nothing}
                Dim w2 As New KitWindow(specNone, host)
                Dim ps2 As PageSession = DirectCast(w2.Session, PageSession)
                ps2.NoticeLife = TimeSpan.FromMilliseconds(50)
                Assert.False(w2.StatusBandControl.HasContent)
                ps2.Notify("Hello", Tone.Info)
                Assert.True(w2.StatusBandControl.HasContent)
                PumpFor(200)
                Assert.False(w2.StatusBandControl.HasContent)
            End Sub)
    End Sub

    <Fact>
    Public Sub Strip_Follows_The_Band_Content()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim spec As New WindowSpec("st-strip", Function() "Strip", Function() New NavTree()) With {.Kind = WindowKind.SinglePage}
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(spec, host)
                Dim ps As PageSession = DirectCast(w.Session, PageSession)
                ps.NoticeLife = TimeSpan.FromMilliseconds(50)
                w.View.ApplyTemplate()
                w.View.Measure(New Size(1000.0, 700.0))
                w.View.Arrange(New Rect(0.0, 0.0, 1000.0, 700.0))
                w.View.UpdateLayout()
                Dim strip = DirectCast(w.View.Template.FindName("PART_StatusBand", w.View), Border)

                Assert.Equal(Visibility.Collapsed, strip.Visibility)
                ps.Notify("Hello", Tone.Info)
                Sta.PumpDispatcher()
                Assert.Equal(Visibility.Visible, strip.Visibility)
                PumpFor(200)
                Assert.Equal(Visibility.Collapsed, strip.Visibility)
            End Sub)
    End Sub

    <Fact>
    Public Sub Run_Fraction_Cancel_BgReport_And_SecondRunSerialized()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim spec As New WindowSpec("st-run", Function() "Run", Function() New NavTree())
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(spec, host)
                Dim ps As PageSession = DirectCast(w.Session, PageSession)

                Dim tcs1 As New TaskCompletionSource(Of Boolean)()
                Dim observedCancel As Boolean = False
                Dim task1 As Task = ps.RunInStatusAsync("Copying",
                    Async Function(sink, ct)
                        Await Task.Run(Sub() sink.Report(0.5, "3 / 6"))
                        Await tcs1.Task
                        If ct.IsCancellationRequested Then
                            observedCancel = True
                            ct.ThrowIfCancellationRequested()
                        End If
                    End Function)

                PumpFor(150)
                Assert.True(w.StatusBandControl.HasProgress)
                Assert.Equal(0.5, w.StatusBandControl.Fraction, 3)
                Assert.Equal("3 / 6", w.StatusBandControl.ProgressDetail)
                Assert.NotNull(w.StatusBandControl.CommandBar)

                Dim secondStarted As Boolean = False
                Dim task2 As Task = ps.RunInStatusAsync("Second",
                    Function(sink, ct)
                        secondStarted = True
                        Return Task.CompletedTask
                    End Function)
                PumpFor(50)
                Assert.False(secondStarted)

                Dim cancelCmd As KitCommand = w.StatusBandControl.ActiveCommand
                Assert.NotNull(cancelCmd)
                Assert.Equal("@cancel", cancelCmd.Id)
                cancelCmd.Run.Invoke(ps.NewContext()).Wait()
                tcs1.SetResult(True)
                PumpFor(150)

                Assert.True(task1.IsCompletedSuccessfully)
                Assert.True(observedCancel)
                Assert.True(secondStarted)
                Assert.True(task2.IsCompletedSuccessfully)
                Assert.False(w.StatusBandControl.HasProgress)
            End Sub)
    End Sub

End Class
