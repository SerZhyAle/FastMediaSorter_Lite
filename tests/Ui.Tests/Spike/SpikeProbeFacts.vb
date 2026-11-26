Option Strict On

Imports System.Diagnostics
Imports System.Globalization
Imports System.IO
Imports System.Windows
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell
Imports Fms.UiKit.Spike
Imports Xunit

<Trait("Kind", "UiLayout")>
Public NotInheritable Class SpikeProbeFacts

    Private Shared ReadOnly ProbeLogPath As String = Path.Combine(Path.GetTempPath(), "fms-tests", "spike-probe.txt")

    <Theory>
    <InlineData("F1")>
    <InlineData("F2")>
    <InlineData("F3")>
    <InlineData("F4")>
    <InlineData("F5")>
    <InlineData("F6")>
    <InlineData("F7")>
    <InlineData("F8")>
    <InlineData("F9")>
    <InlineData("F10")>
    <InlineData("F11")>
    <InlineData("F12")>
    Public Sub Each_seeded_page_reports_its_fault(code As String)
        Sta.Run(
            Sub()
                Using host As New FixtureHost("dark", 1.0, "ru")
                    KitApp.EnsureForTest(host, New KitCatalog("probe", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                    SpikeWindows.EnsureSpikeResources()
                    Dim root As FrameworkElement = SeededFaultPages.Seed(code, host)
                    root.Measure(New Size(600, 400))
                    root.Arrange(New Rect(0, 0, 600, 400))
                    root.UpdateLayout()
                    Sta.PumpDispatcher()
                    Dim faults As List(Of String) = SpikeProbe.Walk(root, 1.0)
                    Assert.Contains(faults, Function(f) f.StartsWith(code & " ", StringComparison.Ordinal))
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub Clean_windows_report_nothing()
        Sta.Run(
            Sub()
                Dim sw As Stopwatch = Stopwatch.StartNew()
                Dim scales As Integer() = {100, 150, 175, 225}
                Dim allFaults As New List(Of String)()

                For Each sc As Integer In scales
                    Dim m As Double = 1.0
                    Using host As New FixtureHost("dark", m, "ru")
                        Dim mgrCtx = host.ManagerContext("filled")
                        Dim schedSpec = Global.FastMediaSorterCompanion.ManagerUiCatalog.ScheduledManager(mgrCtx)
                        For Each sz In {New Size(960, 600), New Size(720, 440)}
                            For Each pageId As String In {"scheduled", "scheduled-history"}
                                Dim rendered = SpikeSceneHost.RenderWindow(schedSpec, host, sz.Width, sz.Height, sc,
                                                                           Sub(w, sh) sh.Navigate(pageId))
                                Dim body = TryCast(rendered.Item1.Content, FrameworkElement)
                                If body IsNot Nothing Then
                                    For Each f As String In SpikeProbe.Walk(body, m)
                                        allFaults.Add($"scheduled-manager/{pageId}@{sc} {sz.Width}x{sz.Height}: {f}")
                                    Next
                                End If
                            Next
                        Next

                        Dim vwCtx = host.ViewerContext()
                        Dim hkSpec = Global.fmsl.ViewerUiCatalog.Hotkeys(vwCtx)
                        For Each sz In {New Size(720, 560), New Size(720, 440)}
                            For Each viewId As String In {"keys", "gestures"}
                                Dim rendered = SpikeSceneHost.RenderWindow(hkSpec, host, sz.Width, sz.Height, sc,
                                                                           Sub(w, sh) sh.ShowView(viewId))
                                Dim body = TryCast(rendered.Item1.Content, FrameworkElement)
                                If body IsNot Nothing Then
                                    For Each f As String In SpikeProbe.Walk(body, m)
                                        allFaults.Add($"hotkeys/{viewId}@{sc} {sz.Width}x{sz.Height}: {f}")
                                    Next
                                End If
                            Next
                        Next

                        Dim txtSpec = Global.fmsl.ViewerUiCatalog.SpikeTextWindow(vwCtx)
                        For Each sz In {New Size(960, 600), New Size(720, 440)}
                            Dim rendered = SpikeSceneHost.RenderWindow(txtSpec, host, sz.Width, sz.Height, sc)
                            Dim body = TryCast(rendered.Item1.Content, FrameworkElement)
                            If body IsNot Nothing Then
                                For Each f As String In SpikeProbe.Walk(body, m)
                                    allFaults.Add($"spike-text@{sc} {sz.Width}x{sz.Height}: {f}")
                                Next
                            End If
                        Next
                    End Using
                Next

                sw.Stop()
                Directory.CreateDirectory(Path.GetDirectoryName(ProbeLogPath))
                File.AppendAllText(ProbeLogPath,
                    $"L2/L4 clean-walk-seconds={sw.Elapsed.TotalSeconds.ToString("F2", CultureInfo.InvariantCulture)} faults={allFaults.Count}" & Environment.NewLine)
                Assert.True(allFaults.Count = 0, "Unexpected faults on clean windows:" & Environment.NewLine & String.Join(Environment.NewLine, allFaults.Take(20)))
            End Sub)
    End Sub

    <Fact>
    Public Sub Review_matches_acceptance()
        Sta.Run(
            Sub()
                Dim maxDelta As Double = 0.0
                Dim checkedScales As Integer = 0
                For Each sc As Integer In {100, 175, 225}
                    Using host As New FixtureHost("dark", 1.0, "ru")
                        Dim ctx = host.ManagerContext("filled")
                        Dim spec = Global.FastMediaSorterCompanion.ManagerUiCatalog.ScheduledManager(ctx)
                        Dim rendered = SpikeSceneHost.RenderWindow(spec, host, 960, 600, sc)
                        Dim reviewBody = TryCast(rendered.Item1.Content, FrameworkElement)
                        Assert.NotNull(reviewBody)
                        Dim reviewSize As Size = reviewBody.RenderSize

                        If Environment.UserInteractive Then
                            Dim liveWin As New KitWindow(spec, host)
                            liveWin.WindowStartupLocation = WindowStartupLocation.Manual
                            liveWin.Left = 20 : liveWin.Top = 20
                            liveWin.Width = 960 : liveWin.Height = 600
                            liveWin.WindowStyle = WindowStyle.None
                            liveWin.ResizeMode = ResizeMode.NoResize
                            liveWin.ShowActivated = False
                            liveWin.Show()
                            Try
                                liveWin.UpdateLayout()
                                Sta.PumpDispatcher()
                                Dim shownBody = TryCast(liveWin.Content, FrameworkElement)
                                If shownBody IsNot Nothing Then
                                    Dim dx As Double = Math.Abs(reviewSize.Width - shownBody.ActualWidth)
                                    Dim dy As Double = Math.Abs(reviewSize.Height - shownBody.ActualHeight)
                                    maxDelta = Math.Max(maxDelta, Math.Max(dx, dy))
                                    checkedScales += 1
                                End If
                            Finally
                                liveWin.Close()
                            End Try
                        End If
                    End Using
                Next
                Directory.CreateDirectory(Path.GetDirectoryName(ProbeLogPath))
                File.AppendAllText(ProbeLogPath,
                    $"L3 review-vs-acceptance checked={checkedScales} max-delta-units={maxDelta.ToString("F2", CultureInfo.InvariantCulture)}" & Environment.NewLine)
                Assert.True(maxDelta <= 1.0, $"Review vs acceptance delta {maxDelta:F2} > 1.0")
            End Sub)
    End Sub

    <Fact>
    Public Sub Walk_wall_time()
        Sta.Run(
            Sub()
                Dim sw As Stopwatch = Stopwatch.StartNew()
                Using host As New FixtureHost("dark", 1.0, "ru")
                    Dim mgrCtx = host.ManagerContext("filled")
                    Dim schedSpec = Global.FastMediaSorterCompanion.ManagerUiCatalog.ScheduledManager(mgrCtx)
                    For Each pageId As String In {"scheduled", "scheduled-history"}
                        Dim r = SpikeSceneHost.RenderWindow(schedSpec, host, 960, 600, 100, Sub(w, sh) sh.Navigate(pageId))
                        SpikeProbe.Walk(TryCast(r.Item1.Content, FrameworkElement), 1.0)
                    Next
                    Dim vwCtx = host.ViewerContext()
                    Dim hkSpec = Global.fmsl.ViewerUiCatalog.Hotkeys(vwCtx)
                    For Each viewId As String In {"keys", "gestures"}
                        Dim r = SpikeSceneHost.RenderWindow(hkSpec, host, 720, 560, 100, Sub(w, sh) sh.ShowView(viewId))
                        SpikeProbe.Walk(TryCast(r.Item1.Content, FrameworkElement), 1.0)
                    Next
                End Using
                sw.Stop()
                Directory.CreateDirectory(Path.GetDirectoryName(ProbeLogPath))
                File.AppendAllText(ProbeLogPath,
                    $"L4 two-windows-walk-seconds={sw.Elapsed.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture)} pages=4" & Environment.NewLine)
                Assert.True(sw.Elapsed.TotalSeconds < 40.0)
            End Sub)
    End Sub

End Class
