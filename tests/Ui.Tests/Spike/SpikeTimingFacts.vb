Option Strict On

Imports System.Diagnostics
Imports System.Globalization
Imports System.IO
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell
Imports Fms.UiKit.Spike
Imports Xunit

<Trait("Kind", "UiTiming")>
Public NotInheritable Class SpikeTimingFacts

    Private Shared ReadOnly TimingLogPath As String = Path.Combine(Path.GetTempPath(), "fms-tests", "spike-timing.txt")
    Private Shared ReadOnly LogLock As New Object()

    Private Shared Sub RecordLine(line As String)
        SyncLock LogLock
            Directory.CreateDirectory(Path.GetDirectoryName(TimingLogPath))
            File.AppendAllText(TimingLogPath, line & Environment.NewLine)
        End SyncLock
    End Sub

    Private Shared Function BuildTenThousandModel(rows As List(Of Object), grouped As Boolean) As SpikeListModel
        Dim model As New SpikeListModel("bench",
                                        Function(r) DirectCast(r, FixtureHost.BenchRow).Id,
                                        Function() rows) With {
            .MultiSelect = True
        }
        If grouped Then
            model.GroupKey = Function(r) DirectCast(r, FixtureHost.BenchRow).Group
            model.GroupCaption = Function(k) k
        End If
        model.Columns.Add(New SpikeColumn("c1", Function() "Name", Function(r) DirectCast(r, FixtureHost.BenchRow).C1) With {.MinWidth = 120, .Weight = 2, .Required = True})
        model.Columns.Add(New SpikeColumn("c2", Function() "Action", Function(r) DirectCast(r, FixtureHost.BenchRow).C2) With {.MinWidth = 80, .Weight = 1})
        model.Columns.Add(New SpikeColumn("c3", Function() "Path", Function(r) DirectCast(r, FixtureHost.BenchRow).C3) With {.MinWidth = 180, .Weight = 3})
        model.Columns.Add(New SpikeColumn("c4", Function() "Schedule", Function(r) DirectCast(r, FixtureHost.BenchRow).C4) With {.MinWidth = 100, .Weight = 1})
        model.Columns.Add(New SpikeColumn("c5", Function() "Last", Function(r) DirectCast(r, FixtureHost.BenchRow).C5) With {.MinWidth = 120, .Weight = 1})
        model.Columns.Add(New SpikeColumn("c6", Function() "Next", Function(r) DirectCast(r, FixtureHost.BenchRow).C6) With {.MinWidth = 100, .Weight = 1})
        Return model
    End Function

    <Fact>
    Public Sub List_scroll_frame_time()
        Sta.Run(
            Sub()
                Using host As New FixtureHost("dark", 1.0, "ru")
                    Dim baseKind As SpikeListBase = SpikeOptions.ListBase
                    Dim baseName As String = baseKind.ToString().ToLowerInvariant()
                    KitApp.EnsureForTest(host, New KitCatalog("bench", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                    SpikeWindows.EnsureSpikeResources()
                    Dim rows = FixtureHost.TenThousandRows()

                    For Each grouped As Boolean In {False, True}
                        Dim model = BuildTenThousandModel(rows, grouped)
                        Dim list As New SpikeList(model, host)
                        list.Measure(New Size(960, 540))
                        list.Arrange(New Rect(0, 0, 960, 540))
                        list.UpdateLayout()
                        Sta.PumpDispatcher()

                        Dim maxMs As Double = 0.0
                        For stepIdx As Integer = 1 To 200
                            Dim sw As Stopwatch = Stopwatch.StartNew()
                            list.ScrollToFraction(stepIdx / 200.0)
                            list.UpdateLayout()
                            sw.Stop()
                            If sw.Elapsed.TotalMilliseconds > maxMs Then maxMs = sw.Elapsed.TotalMilliseconds
                        Next
                        Dim modeLabel As String = If(grouped, "grouped", "flat")
                        RecordLine($"P7 {baseName} {modeLabel} scroll max-frame-ms={maxMs.ToString("F2", CultureInfo.InvariantCulture)}")
                    Next
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub List_sync_ten_changes()
        Sta.Run(
            Sub()
                Using host As New FixtureHost("dark", 1.0, "ru")
                    Dim baseName As String = SpikeOptions.ListBase.ToString().ToLowerInvariant()
                    KitApp.EnsureForTest(host, New KitCatalog("bench", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                    SpikeWindows.EnsureSpikeResources()
                    Dim rows = FixtureHost.TenThousandRows()
                    Dim model = BuildTenThousandModel(rows, grouped:=False)
                    Dim list As New SpikeList(model, host)
                    list.Measure(New Size(960, 540))
                    list.Arrange(New Rect(0, 0, 960, 540))
                    list.UpdateLayout()

                    Dim samples As New List(Of Double)(20)
                    For iter As Integer = 1 To 20
                        For k As Integer = 0 To 9
                            DirectCast(rows(k * 100), FixtureHost.BenchRow).C5 = "Run " & iter.ToString(CultureInfo.InvariantCulture)
                        Next
                        Dim sw As Stopwatch = Stopwatch.StartNew()
                        list.Sync()
                        sw.Stop()
                        samples.Add(sw.Elapsed.TotalMilliseconds)
                    Next
                    samples.Sort()
                    Dim med As Double = samples(samples.Count \ 2)
                    RecordLine($"P7 {baseName} sync-10 median-ms={med.ToString("F2", CultureInfo.InvariantCulture)}")
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub List_editor_open_and_commit()
        Sta.Run(
            Sub()
                Using host As New FixtureHost("dark", 1.0, "ru")
                    Dim baseName As String = SpikeOptions.ListBase.ToString().ToLowerInvariant()
                    KitApp.EnsureForTest(host, New KitCatalog("bench", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                    SpikeWindows.EnsureSpikeResources()
                    Dim rows = FixtureHost.TenThousandRows().Take(50).ToList()
                    Dim model = BuildTenThousandModel(rows, grouped:=False)
                    model.Columns(1).Editor = New SpikeChoiceEditor With {
                        .Choices = Function(r) New KeyValuePair(Of String, String)() {
                            New KeyValuePair(Of String, String)("a", "A"),
                            New KeyValuePair(Of String, String)("b", "B")
                        },
                        .Current = Function(r) "a",
                        .Commit = Sub(r, v) DirectCast(r, FixtureHost.BenchRow).C2 = v
                    }
                    Dim list As New SpikeList(model, host)
                    list.Measure(New Size(960, 540))
                    list.Arrange(New Rect(0, 0, 960, 540))
                    list.UpdateLayout()

                    Dim sw As Stopwatch = Stopwatch.StartNew()
                    Dim opened As Boolean = list.BeginEdit("row-0", "c2")
                    Dim committed As Boolean = list.CommitEdit()
                    sw.Stop()
                    Assert.True(opened)
                    Assert.True(committed)
                    RecordLine($"P7 {baseName} editor-open-commit-ms={sw.Elapsed.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)}")
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub List_realized_rows()
        Sta.Run(
            Sub()
                Using host As New FixtureHost("dark", 1.0, "ru")
                    Dim baseName As String = SpikeOptions.ListBase.ToString().ToLowerInvariant()
                    KitApp.EnsureForTest(host, New KitCatalog("bench", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                    SpikeWindows.EnsureSpikeResources()
                    Dim rows = FixtureHost.TenThousandRows()
                    Dim model = BuildTenThousandModel(rows, grouped:=False)
                    Dim list As New SpikeList(model, host)
                    list.Measure(New Size(960, 540))
                    list.Arrange(New Rect(0, 0, 960, 540))
                    list.UpdateLayout()
                    Sta.PumpDispatcher()
                    Dim realized As Integer = list.RealizedRowCount
                    RecordLine($"P7 {baseName} realized-rows={realized}")
                    Assert.True(realized < 200, $"Expected virtualized realized rows < 200, got {realized}")
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub Hotkeys_list_with_every_action()
        Sta.Run(
            Sub()
                Using host As New FixtureHost("dark", 1.0, "ru")
                    Dim ctx = host.ViewerContext()
                    Dim spec = Global.fmsl.ViewerUiCatalog.Hotkeys(ctx)
                    KitApp.EnsureForTest(host, New KitCatalog("viewer", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                    Dim sw As Stopwatch = Stopwatch.StartNew()
                    Dim win As New KitWindow(spec, host)
                    Dim body As FrameworkElement = TryCast(win.Content, FrameworkElement)
                    Assert.NotNull(body)
                    body.Measure(New Size(720, 560))
                    body.Arrange(New Rect(0, 0, 720, 560))
                    body.UpdateLayout()
                    sw.Stop()
                    RecordLine($"P7 hotkeys-build-ms={sw.Elapsed.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)} actions={Global.fmsl.CustomHotkeys.Catalog.Length}")
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub Settings_page_build_and_one_commit()
        Sta.Run(
            Sub()
                Using host As New FixtureHost("dark", 1.0, "ru")
                    Dim ctx = host.ViewerContext()
                    Dim spec = Global.fmsl.ViewerUiCatalog.SpikeTextWindow(ctx)
                    KitApp.EnsureForTest(host, New KitCatalog("viewer", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                    Dim sw As Stopwatch = Stopwatch.StartNew()
                    Dim win As New KitWindow(spec, host)
                    Dim body As FrameworkElement = TryCast(win.Content, FrameworkElement)
                    Assert.NotNull(body)
                    body.Measure(New Size(960, 600))
                    body.Arrange(New Rect(0, 0, 960, 600))
                    body.UpdateLayout()
                    sw.Stop()

                    Dim page = Global.fmsl.SpikeText.BuildPage(ctx)
                    Dim totalRows As Integer = 0
                    For Each g In page.Groups
                        totalRows += g.Rows.Count
                    Next
                    Assert.Equal(29, totalRows)

                    Dim commitSw As Stopwatch = Stopwatch.StartNew()
                    page.Groups(0).Rows(0).SetValue.Invoke(CObj(True))
                    commitSw.Stop()
                    RecordLine($"P7 spike-text-29rows build-ms={sw.Elapsed.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)} commit-ms={commitSw.Elapsed.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)}")
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub Page_switch_and_dialog_open_timing()
        Sta.Run(
            Sub()
                Using host As New FixtureHost("dark", 1.0, "ru")
                    Dim mgrCtx = host.ManagerContext("filled")
                    Dim smSpec = Global.FastMediaSorterCompanion.ManagerUiCatalog.ScheduledManager(mgrCtx)
                    KitApp.EnsureForTest(host, New KitCatalog("manager", New WindowSpec() {smSpec}, Array.Empty(Of DialogScene)()))
                    Dim smWin As New KitWindow(smSpec, host)
                    Dim smShell = SpikeWindows.ShellOf(smWin)
                    Dim smBody = TryCast(smWin.Content, FrameworkElement)
                    smBody.Measure(New Size(960, 600)) : smBody.Arrange(New Rect(0, 0, 960, 600)) : smBody.UpdateLayout()

                    ' P5 scheduled -> scheduled-history (first) then 20 repeat switches
                    Dim swFirst As Stopwatch = Stopwatch.StartNew()
                    smShell.Navigate("scheduled-history")
                    smBody.UpdateLayout()
                    swFirst.Stop()
                    Dim smRepeats As New List(Of Double)()
                    For i As Integer = 1 To 20
                        Dim target As String = If(i Mod 2 = 1, "scheduled", "scheduled-history")
                        Dim sw As Stopwatch = Stopwatch.StartNew()
                        smShell.Navigate(target)
                        smBody.UpdateLayout()
                        sw.Stop()
                        smRepeats.Add(sw.Elapsed.TotalMilliseconds)
                    Next
                    smRepeats.Sort()
                    Dim smRepP95 As Double = smRepeats(CInt(Math.Ceiling(0.95 * smRepeats.Count)) - 1)
                    RecordLine($"P5 scheduled-manager first-ms={swFirst.Elapsed.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)} repeat-p95-ms={smRepP95.ToString("F2", CultureInfo.InvariantCulture)} repeat-med-ms={smRepeats(smRepeats.Count \ 2).ToString("F2", CultureInfo.InvariantCulture)}")

                    ' P5 hotkeys keys -> gestures (first) then 20 repeat switches
                    Dim vwCtx = host.ViewerContext()
                    Dim hkSpec = Global.fmsl.ViewerUiCatalog.Hotkeys(vwCtx)
                    KitApp.EnsureForTest(host, New KitCatalog("viewer", New WindowSpec() {hkSpec}, Array.Empty(Of DialogScene)()))
                    Dim hkWin As New KitWindow(hkSpec, host)
                    Dim hkShell = SpikeWindows.ShellOf(hkWin)
                    Dim hkBody = TryCast(hkWin.Content, FrameworkElement)
                    hkBody.Measure(New Size(720, 560)) : hkBody.Arrange(New Rect(0, 0, 720, 560)) : hkBody.UpdateLayout()

                    Dim swHkFirst As Stopwatch = Stopwatch.StartNew()
                    hkShell.ShowView("gestures")
                    hkBody.UpdateLayout()
                    swHkFirst.Stop()
                    Dim hkRepeats As New List(Of Double)()
                    For i As Integer = 1 To 20
                        Dim target As String = If(i Mod 2 = 1, "keys", "gestures")
                        Dim sw As Stopwatch = Stopwatch.StartNew()
                        hkShell.ShowView(target)
                        hkBody.UpdateLayout()
                        sw.Stop()
                        hkRepeats.Add(sw.Elapsed.TotalMilliseconds)
                    Next
                    hkRepeats.Sort()
                    Dim hkRepP95 As Double = hkRepeats(CInt(Math.Ceiling(0.95 * hkRepeats.Count)) - 1)
                    RecordLine($"P5 hotkeys-view first-ms={swHkFirst.Elapsed.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)} repeat-p95-ms={hkRepP95.ToString("F2", CultureInfo.InvariantCulture)} repeat-med-ms={hkRepeats(hkRepeats.Count \ 2).ToString("F2", CultureInfo.InvariantCulture)}")

                    ' P6 dialog open (SpikeAsk window build + show + idle + close, 20 runs)
                    Dim dlgTimes As New List(Of Double)()
                    For i As Integer = 1 To 20
                        Dim sw As Stopwatch = Stopwatch.StartNew()
                        Dim dlg As New Window With {
                            .Title = "Confirm",
                            .Width = 400, .Height = 160,
                            .WindowStyle = WindowStyle.ToolWindow,
                            .ResizeMode = ResizeMode.NoResize,
                            .ShowActivated = False,
                            .Left = -32000, .Top = -32000,
                            .UseLayoutRounding = True
                        }
                        dlg.SetResourceReference(Window.BackgroundProperty, "Theme.SurfaceWindow")
                        Dim sp As New StackPanel With {.Margin = New Thickness(12)}
                        sp.Children.Add(New TextBlock With {.Text = "Run all enabled operations now?", .TextWrapping = TextWrapping.Wrap})
                        Dim row As New StackPanel With {.Orientation = Orientation.Horizontal, .HorizontalAlignment = HorizontalAlignment.Right, .Margin = New Thickness(0, 12, 0, 0)}
                        Dim b1 As New Button With {.Content = host.Strings.Cancel, .Margin = New Thickness(0, 0, 8, 0)}
                        b1.SetResourceReference(FrameworkElement.StyleProperty, "Spike.Button")
                        Dim b2 As New Button With {.Content = host.Strings.Ok, .IsDefault = True}
                        b2.SetResourceReference(FrameworkElement.StyleProperty, "Spike.Button")
                        row.Children.Add(b1) : row.Children.Add(b2)
                        sp.Children.Add(row)
                        dlg.Content = sp
                        dlg.Show()
                        dlg.UpdateLayout()
                        Sta.PumpDispatcher()
                        sw.Stop()
                        dlgTimes.Add(sw.Elapsed.TotalMilliseconds)
                        dlg.Close()
                    Next
                    dlgTimes.Sort()
                    Dim dlgP95 As Double = dlgTimes(CInt(Math.Ceiling(0.95 * dlgTimes.Count)) - 1)
                    RecordLine($"P6 dialog-open p95-ms={dlgP95.ToString("F2", CultureInfo.InvariantCulture)} med-ms={dlgTimes(dlgTimes.Count \ 2).ToString("F2", CultureInfo.InvariantCulture)} n={dlgTimes.Count}")
                End Using
            End Sub)
    End Sub

End Class
