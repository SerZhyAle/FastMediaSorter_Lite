#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Windows
Imports System.Windows.Automation
Imports Sza.UiKit.Lists
Imports fmsl
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Lists
Imports Xunit

Namespace FilePanel

    ''' <summary>The kit calls a pane's load and its column delegates off the UI thread: these facts load the panes
    ''' through the real list, on a dispatcher thread, the way the window does.</summary>
    <Collection("UiSerial")>
    Public Class FilePanelThreadFacts

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub A_pane_list_shows_its_rows_in_triage_in_a_place_and_after_a_reload()
            InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As Window, folder As String)
                    Dim triage As Integer = ctx.Files.SnapshotFileList().Rows.Count
                    Assert.True(triage > 0)
                    AssertShows(view, win, triage, "triage")

                    ListTestHost.WaitFor(view.Pane.NavigateAsync(ManagerIntent.Go, LocationOf(folder)), win.Dispatcher)
                    AssertShows(view, win, 2, "place")

                    File.WriteAllText(Path.Combine(folder, "three.jpg"), "3")
                    ListTestHost.WaitFor(view.Pane.RefreshAsync(), win.Dispatcher)
                    AssertShows(view, win, 3, "reload")

                    ListTestHost.WaitFor(view.Pane.ReturnToTriageAsync(), win.Dispatcher)
                    AssertShows(view, win, triage, "back in triage")
                End Sub)
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub A_sort_leaves_the_model_alone_and_a_header_click_is_taken_once()
            InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As Window, folder As String)
                    Dim host = DirectCast(ctx.Files, FakeViewerFileHost)
                    Dim pane As PaneModel = view.Pane
                    ListTestHost.WaitFor(pane.NavigateAsync(ManagerIntent.Go, LocationOf(folder)), win.Dispatcher)
                    AssertShows(view, win, 2, "place")
                    Dim rebuilt As Integer = 0
                    AddHandler pane.ListModel.Changed, Sub(sender As Object, e As EventArgs) rebuilt += 1

                    view.List.ShowSort("col.size", True)
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(0, rebuilt)
                    Assert.Equal(0, host.SaveCalls)

                    view.List.Header.ClickHeaderForTest("col.modified")
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(1, rebuilt)
                    Assert.Equal(1, host.SaveCalls)
                    Dim column As PanelSortColumn
                    Dim descending As Boolean
                    Assert.True(host.Preferences().GetPlaceSort(pane.CurrentLocation.Place.Id, column, descending))
                    Assert.Equal(PanelSortColumn.Modified, column)
                    Assert.False(descending)
                End Sub)
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub An_order_chosen_in_the_viewing_list_ends_with_the_window()
            InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As Window, folder As String)
                    ListTestHost.WaitFor(view.List.RefreshAsync(), win.Dispatcher)
                    view.List.Header.ClickHeaderForTest("col.size")
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal("col.size", view.List.StateStore.State.SortColumn)

                    ctx.Panel.EndSession()

                    Assert.Null(view.List.StateStore.State.SortColumn)
                End Sub)
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub A_place_brings_its_order_to_the_header_and_the_viewing_list_comes_back_unsorted()
            InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As Window, folder As String)
                    Dim host = DirectCast(ctx.Files, FakeViewerFileHost)
                    Dim location As ManagerLocation = LocationOf(folder)
                    host.Preferences().SetPlaceSort(location.Place.Id, PanelSortColumn.Size, True)

                    ListTestHost.WaitFor(view.Pane.NavigateAsync(ManagerIntent.Go, location), win.Dispatcher)
                    AssertShows(view, win, 2, "place")
                    Assert.Equal(New String() {"two.jpg", "one.jpg"},
                                 view.List.Core.Rows.Select(Function(r) DirectCast(r.Source, PanelFileRow).Name).ToArray())
                    Assert.Equal("descending", AutomationProperties.GetItemStatus(view.List.Header.FindHeaderButton("col.size")))
                    Assert.Equal(0, host.SaveCalls)

                    ListTestHost.WaitFor(view.Pane.ReturnToTriageAsync(), win.Dispatcher)
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal("", AutomationProperties.GetItemStatus(view.List.Header.FindHeaderButton("col.size")))
                End Sub)
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub A_failed_first_navigation_after_the_viewing_list_keeps_no_folder_and_no_rows()
            InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As Window, folder As String)
                    Dim pane As PaneModel = view.Pane
                    ListTestHost.WaitFor(pane.NavigateAsync(ManagerIntent.Go, LocationOf(folder)), win.Dispatcher)
                    ListTestHost.WaitFor(pane.ReturnToTriageAsync(), win.Dispatcher)

                    Dim missing As ManagerLocation = LocationOf(Path.Combine(folder, "missing"))
                    ListTestHost.WaitFor(pane.NavigateAsync(ManagerIntent.Go, missing), win.Dispatcher)
                    AssertShows(view, win, 0, "failed place")
                    Assert.Null(pane.CurrentLocation)
                    Assert.False(pane.CanGoBack())
                    Assert.Empty(pane.ListModel.Rows)
                End Sub)
        End Sub

        Private Shared Sub AssertShows(view As FilePanelPaneView, win As Window, rows As Integer, stage As String)
            ListTestHost.WaitFor(view.List.RefreshAsync(), win.Dispatcher)
            ListTestHost.Pump(win.Dispatcher)
            Assert.True(view.List.Core.State <> ListLoadState.Failed, stage & ": the list failed to load")
            Assert.True(view.List.Core.Rows.Count = rows,
                        stage & ": " & view.List.Core.Rows.Count.ToString() & " rows shown, expected " & rows.ToString())
        End Sub

        Friend Shared Function LocationOf(folder As String) As ManagerLocation
            Dim resolved As ManagerAddressResult = ManagerAddress.Resolve(folder, New List(Of ResourceDescriptor)())
            Assert.Equal(ManagerAddressKind.Ok, resolved.Kind)
            Return resolved.Location
        End Function

        ''' <summary>Pane A's own view in a window, a live controller over the fixture host, and a folder of two files.</summary>
        Friend Shared Sub InPaneView(body As Action(Of ViewerPageContext, FilePanelPaneView, Window, String))
            Dim folder As String = Path.Combine(Path.GetTempPath(), "fms-panel-view-" & Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(folder)
            File.WriteAllText(Path.Combine(folder, "one.jpg"), "1")
            File.WriteAllText(Path.Combine(folder, "two.jpg"), "22")
            Try
                Sta.Run(
                    Sub()
                        Using SceneLanguage.Apply("ru")
                            Dim host = ListTestHost.EnsureHost()
                            Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                            ctx.Panel = New FilePanelController(ctx, isProbe:=False)
                            Dim view As New FilePanelPaneView(ctx, New FixtureSession(), ctx.Panel.PaneA, host.Metrics())
                            view.RebuildList(False)
                            Dim win As Window = ListTestHost.ShowElement(view, 700, 500)
                            Try
                                body.Invoke(ctx, view, win, folder)
                            Finally
                                ctx.Panel.EndSession()
                                win.Close()
                            End Try
                        End Using
                    End Sub)
            Finally
                Directory.Delete(folder, True)
            End Try
        End Sub

    End Class

End Namespace
#End If
