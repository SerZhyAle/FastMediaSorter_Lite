#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports fmsl
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Lists
Imports Xunit

Namespace FilePanel

    ''' <summary>What the old panel did around opening, refreshing and a running batch, kept by the window: the panes
    ''' load off the UI thread, so each fact waits for the rows.</summary>
    <Collection("UiSerial")>
    Public Class FilePanelOpeningFacts

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub The_window_opens_on_the_viewers_file_selected_and_in_view()
            Sta.Run(
                Sub()
                    Using SceneLanguage.Apply("ru")
                        Dim host = ListTestHost.EnsureHost()
                        Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                        Dim files = DirectCast(ctx.Files, FakeViewerFileHost)
                        files.ShowLongList(400, 300)
                        Dim current As String = files.SnapshotFileList().CurrentPath
                        ctx.Panel = New FilePanelController(ctx, isProbe:=False)
                        Dim win As New KitWindow(FilePanelWindow.Window(ctx), host) With {.Left = -32000}
                        Try
                            win.Show()
                            Dim view As FilePanelPaneView = Nothing
                            WaitUntil(win, Function()
                                               view = Descendants(Of FilePanelPaneView)(win).FirstOrDefault()
                                               Return view?.List IsNot Nothing AndAlso view.List.Selection.Keys.Count > 0
                                           End Function)
                            Assert.Equal(New String() {current}, view.List.Selection.Keys.ToArray())
                            Assert.Equal(current, view.List.Selection.CursorKey)
                            Assert.Equal(New String() {current}, view.Pane.SelectionKeys.ToArray())
                            WaitUntil(win, Function() InView(view.List, current))
                        Finally
                            ctx.Panel.EndSession()
                            win.Close()
                        End Try
                    End Using
                End Sub)
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub A_refresh_keeps_the_selection_and_another_folder_starts_with_none()
            FilePanelThreadFacts.InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As Window, folder As String)
                    Dim pane As PaneModel = view.Pane
                    Dim inner As String = Path.Combine(folder, "inner")
                    Directory.CreateDirectory(inner)
                    File.WriteAllText(Path.Combine(inner, "a.jpg"), "a")
                    File.WriteAllText(Path.Combine(inner, "b.jpg"), "b")
                    ListTestHost.WaitFor(pane.NavigateAsync(ManagerIntent.Go, FilePanelThreadFacts.LocationOf(folder)), win.Dispatcher)
                    Dim chosen As String = pane.ListModel.Rows.Single(Function(r) r.Name = "two.jpg").Identity
                    view.List.Selection.[Select](New String() {chosen})
                    ListTestHost.Pump(win.Dispatcher)

                    File.WriteAllText(Path.Combine(folder, "added.jpg"), "3")
                    ListTestHost.WaitFor(pane.RefreshAsync(), win.Dispatcher)
                    Assert.Equal(New String() {chosen}, view.List.Selection.Keys.ToArray())
                    Assert.Equal(chosen, view.List.Selection.CursorKey)
                    Assert.Equal(New String() {chosen}, pane.SelectionKeys.ToArray())
                    Assert.Equal(1, pane.SelectedCount)

                    ListTestHost.WaitFor(pane.NavigateAsync(ManagerIntent.Go, FilePanelThreadFacts.LocationOf(inner)), win.Dispatcher)
                    Assert.Empty(view.List.Selection.Keys)
                    Assert.True(String.IsNullOrEmpty(view.List.Selection.CursorKey))
                    Assert.Empty(pane.SelectionKeys)

                    ListTestHost.WaitFor(pane.ReturnToTriageAsync(), win.Dispatcher)
                    Dim current As String = ctx.Files.SnapshotFileList().CurrentPath
                    Assert.Equal(New String() {current}, view.List.Selection.Keys.ToArray())
                    Assert.Equal(New String() {current}, pane.SelectionKeys.ToArray())
                End Sub)
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub A_view_chosen_in_the_settings_shows_at_the_next_entry_into_a_place()
            FilePanelThreadFacts.InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As Window, folder As String)
                    Dim pane As PaneModel = view.Pane
                    Assert.Equal(FilePanelView.Details, pane.ViewMode)

                    FileManagerPage.ChooseViewMode(ctx.Files.Preferences(), "grid")
                    ListTestHost.WaitFor(pane.NavigateAsync(ManagerIntent.Go, FilePanelThreadFacts.LocationOf(folder)), win.Dispatcher)

                    Assert.Equal(FilePanelView.Thumbnails, pane.ViewMode)
                End Sub)
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub A_place_the_viewer_stands_in_opens_on_its_root_on_every_click()
            FilePanelThreadFacts.InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As Window, folder As String)
                    DirectCast(ctx.Files, FakeViewerFileHost).StartDirectory = folder
                    ctx.Panel.ReadPlaces()
                    Dim here As ManagerLocation = FilePanelThreadFacts.LocationOf(folder)
                    Dim root As ManagerLocation = ManagerLocation.AtRoot(here.Place)
                    Dim node As String = FilePanelPlaces.DriveNodePrefix & here.Place.Id
                    Dim pane As PaneModel = view.Pane

                    ListTestHost.WaitFor(ctx.Panel.OpenPlaceAsync(node, pane), win.Dispatcher)
                    Assert.True(root.SameAs(pane.CurrentLocation))

                    ListTestHost.WaitFor(ctx.Panel.OpenPlaceAsync(node, pane), win.Dispatcher)
                    Assert.True(root.SameAs(pane.CurrentLocation))
                End Sub)
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub A_place_changed_during_a_run_is_read_when_the_run_ends()
            FilePanelThreadFacts.InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As Window, folder As String)
                    Dim host = DirectCast(ctx.Files, FakeViewerFileHost)
                    ctx.Panel.Attach(New FixtureSession())
                    Dim pane As PaneModel = view.Pane
                    Dim here As ManagerLocation = FilePanelThreadFacts.LocationOf(folder)
                    ListTestHost.WaitFor(pane.NavigateAsync(ManagerIntent.Go, here), win.Dispatcher)

                    host.Running = True
                    File.WriteAllText(Path.Combine(folder, "three.jpg"), "3")
                    host.RaiseLocationChanged(here)
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.False(pane.IsListingBusy)
                    Assert.Equal(2, pane.ListModel.Rows.Count)

                    host.RaiseCompleted(New BatchReport With {.Kind = BatchRunKind.Manager})
                    WaitUntil(win, Function() pane.ListModel.Rows.Count = 3)
                End Sub)
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub A_blocked_file_offers_to_be_shown_in_explorer()
            FilePanelThreadFacts.InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As Window, folder As String)
                    ctx.Panel.Preferences().FileManagerContentMode = "all"
                    File.WriteAllText(Path.Combine(folder, "run.exe"), "x")
                    Dim pane As PaneModel = view.Pane
                    ListTestHost.WaitFor(pane.NavigateAsync(ManagerIntent.Go, FilePanelThreadFacts.LocationOf(folder)), win.Dispatcher)
                    Dim blocked As PanelFileRow = pane.ListModel.Rows.Single(Function(r) r.Name = "run.exe")

                    ListTestHost.WaitFor(pane.OpenRowAsync(blocked, New FixtureSession()), win.Dispatcher)
                    Dim said As StatusLine = ctx.Panel.Status()
                    Assert.Equal(Tone.Warning, said.Tone)
                    Assert.NotNull(said.Command)
                    ' Not invoked: it starts Explorer.
                    Assert.Equal(fmsl.Localization.T("Показать в проводнике"), said.Command.Caption)

                    ctx.Panel.ClearStatus()
                    Assert.Null(ctx.Panel.Status().Command)
                End Sub)
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub What_the_clipboard_holds_stays_in_the_status_after_the_notice()
            FilePanelThreadFacts.InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As Window, folder As String)
                    Dim pane As PaneModel = view.Pane
                    ListTestHost.WaitFor(pane.NavigateAsync(ManagerIntent.Go, FilePanelThreadFacts.LocationOf(folder)), win.Dispatcher)
                    Dim chosen As String = pane.ListModel.Rows.Single(Function(r) r.Name = "two.jpg").Identity
                    view.List.Selection.[Select](New String() {chosen})
                    ListTestHost.Pump(win.Dispatcher)
                    Dim held As String = fmsl.Localization.TF("{0}: {1}", fmsl.Localization.T("Переместить"), 1)
                    Assert.DoesNotContain(held, pane.CurrentStatusSummary())

                    ListTestHost.WaitFor(ctx.Panel.CaptureSelectionAsync(pane, True), win.Dispatcher)
                    Assert.Contains(held, pane.CurrentStatusSummary())
                    ctx.Panel.ClearStatus()
                    Assert.Equal("", ctx.Panel.Status().Text)
                    Assert.Contains(held, pane.CurrentStatusSummary())
                End Sub)
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub A_viewing_list_file_without_a_size_or_date_gets_them_from_the_disk()
            FilePanelThreadFacts.InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As Window, folder As String)
                    Dim pane As PaneModel = view.Pane
                    Dim two As String = Path.Combine(folder, "two.jpg")
                    DirectCast(ctx.Files, FakeViewerFileHost).ShowUnreadFiles(Path.Combine(folder, "one.jpg"), two)

                    ListTestHost.WaitFor(pane.RefreshAsync(), win.Dispatcher)

                    Dim shownSize As String = PanelText.FormatSize(2)
                    WaitUntil(win, Function() Descendants(Of TextBlock)(view.List).Any(Function(t) t.Text = shownSize))
                    Dim row As PanelFileRow = pane.ListModel.Rows.Single(Function(r) r.Path = two)
                    Assert.Equal(2L, row.SizeBytes)
                    Assert.Equal(File.GetLastWriteTime(two), row.Modified)
                End Sub)
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub The_windows_line_counts_the_selection_as_it_changes()
            Sta.Run(
                Sub()
                    Using SceneLanguage.Apply("ru")
                        Dim host = ListTestHost.EnsureHost()
                        Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                        Dim files = DirectCast(ctx.Files, FakeViewerFileHost)
                        files.ShowLongList(40, 0)
                        ctx.Panel = New FilePanelController(ctx, isProbe:=False)
                        Dim win As New KitWindow(FilePanelWindow.Window(ctx), host) With {.Left = -32000}
                        Try
                            win.Show()
                            Dim one As String = fmsl.Localization.TF("Выбрано: {0} из {1}", 1, 40)
                            Dim view As FilePanelPaneView = Nothing
                            WaitUntil(win, Function()
                                               view = Descendants(Of FilePanelPaneView)(win).FirstOrDefault()
                                               Return view?.List IsNot Nothing AndAlso view.List.Selection.Keys.Count = 1 AndAlso
                                                      PaneSays(view, one)
                                           End Function)
                            Assert.True(String.IsNullOrEmpty(win.StatusBandControl?.Text))

                            view.List.Selection.[Select](files.SnapshotFileList().Rows.Take(3).Select(Function(r) r.Identity).ToArray())

                            Dim three As String = fmsl.Localization.TF("Выбрано: {0} из {1}", 3, 40)
                            WaitUntil(win, Function() PaneSays(view, three))
                            Assert.True(String.IsNullOrEmpty(win.StatusBandControl?.Text))
                        Finally
                            ctx.Panel.EndSession()
                            win.Close()
                        End Try
                    End Using
                End Sub)
        End Sub

        Private Shared Function PaneSays(view As FilePanelPaneView, start As String) As Boolean
            If view Is Nothing Then Return False
            Dim statusId As String = "files.pane." & view.Pane.Id & ".status"
            Dim line As String = Descendants(Of TextBlock)(view).
                FirstOrDefault(Function(t) AutomationProperties.GetAutomationId(t) = statusId)?.Text
            Return line IsNot Nothing AndAlso line.StartsWith(start, StringComparison.Ordinal)
        End Function

        Private Shared Sub WaitUntil(win As Window, condition As Func(Of Boolean))
            Dim clock As Stopwatch = Stopwatch.StartNew()
            While Not condition()
                Assert.True(clock.ElapsedMilliseconds < 4000, "the window did not reach the expected state in time")
                ListTestHost.Pump(win.Dispatcher)
                win.UpdateLayout()
            End While
        End Sub

        Private Shared Iterator Function Descendants(Of T As DependencyObject)(root As DependencyObject) As IEnumerable(Of T)
            For i As Integer = 0 To VisualTreeHelper.GetChildrenCount(root) - 1
                Dim child As DependencyObject = VisualTreeHelper.GetChild(root, i)
                If TypeOf child Is T Then Yield DirectCast(child, T)
                For Each deeper As T In Descendants(Of T)(child)
                    Yield deeper
                Next
            Next
        End Function

        ''' <summary>Whether the row with this key is drawn inside the list's own bounds.</summary>
        Private Shared Function InView(list As KitList, key As String) As Boolean
            For Each item As ListBoxItem In Descendants(Of ListBoxItem)(list)
                Dim row = TryCast(item.DataContext, KitRow)
                If row Is Nothing OrElse row.Key <> key OrElse Not item.IsVisible Then Continue For
                Dim top As Double = item.TransformToAncestor(list).Transform(New Point(0, 0)).Y
                Return top >= 0 AndAlso top + item.ActualHeight <= list.ActualHeight + 1
            Next
            Return False
        End Function

    End Class

End Namespace
#End If
