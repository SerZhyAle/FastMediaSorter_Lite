#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Windows
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Model
Imports fmsl
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Lists
Imports Xunit

Namespace FilePanel

    ''' <summary>While a batch runs the window stays: its mode, the viewer's file and the window itself. The places tree
    ''' opens the selected node again when it is asked for.</summary>
    <Collection("UiSerial")>
    Public Class FilePanelBatchGuardFacts

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub A_running_batch_refuses_the_close_the_mode_change_and_the_open_in_the_viewer()
            FilePanelThreadFacts.InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As Window, folder As String)
                    Dim host = DirectCast(ctx.Files, FakeViewerFileHost)
                    Dim session As New FixtureSession()
                    ctx.Panel.Attach(session)
                    Dim pane As PaneModel = view.Pane
                    Dim spec As WindowSpec = FilePanelWindow.Window(ctx)
                    Dim viewing As PanelFileRow = host.SnapshotFileList().Rows(0)
                    Dim busy As String = fmsl.Localization.T("Идёт операция - дождитесь или нажмите Esc")

                    host.Running = True
                    Assert.False(spec.MayClose.Invoke())
                    Assert.Contains(session.Notices, Function(n) n.Text = busy)
                    ListTestHost.WaitFor(pane.OpenRowAsync(viewing, session), win.Dispatcher)
                    Assert.Null(session.CloseResult)
                    ListTestHost.WaitFor(pane.NavigateAsync(ManagerIntent.Go, FilePanelThreadFacts.LocationOf(folder)), win.Dispatcher)
                    Assert.False(pane.IsManagerMode)
                    ListTestHost.WaitFor(ctx.Panel.OpenPlaceAsync(FilePanelPlaces.FolderNodePrefix & folder, pane), win.Dispatcher)
                    Assert.False(pane.IsManagerMode)

                    host.Running = False
                    Assert.True(spec.MayClose.Invoke())
                    ListTestHost.WaitFor(pane.NavigateAsync(ManagerIntent.Go, FilePanelThreadFacts.LocationOf(folder)), win.Dispatcher)
                    Assert.True(pane.IsManagerMode)

                    host.Running = True
                    ListTestHost.WaitFor(pane.ReturnToTriageAsync(), win.Dispatcher)
                    Assert.True(pane.IsManagerMode)
                    Dim placed As PanelFileRow = pane.ListModel.Rows(0)
                    ListTestHost.WaitFor(pane.OpenRowAsync(placed, session), win.Dispatcher)
                    Assert.Null(session.CloseResult)

                    host.Running = False
                    ListTestHost.WaitFor(pane.OpenRowAsync(placed, session), win.Dispatcher)
                    Assert.IsType(Of FilePanelResult)(session.CloseResult)
                End Sub)
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub Asking_again_for_the_selected_place_opens_it_in_the_active_pane()
            FilePanelThreadFacts.InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As Window, folder As String)
                    ctx.Panel.ShowTree = True
                    Dim body As New FilePanelBody(ctx, New FixtureSession())
                    Dim bodyWindow As Window = ListTestHost.ShowElement(body, 1100, 700)
                    Try
                        Dim tree As KitTree = body.PlacesTree
                        Dim pane As PaneModel = ctx.Panel.ActivePane
                        tree.SelectedId = FilePanelPlaces.TriageNodeId
                        ListTestHost.Pump(bodyWindow.Dispatcher)
                        ListTestHost.WaitFor(pane.NavigateAsync(ManagerIntent.Go, FilePanelThreadFacts.LocationOf(folder)), bodyWindow.Dispatcher)
                        ListTestHost.Pump(bodyWindow.Dispatcher)
                        Assert.True(pane.IsManagerMode)

                        Dim row As FrameworkElement = tree.FindRowElement(FilePanelPlaces.TriageNodeId)
                        Assert.NotNull(row)
                        TreeInput.Mouse(row, Input.MouseButton.Left, down:=True, bubble:=False)
                        TreeInput.Mouse(row, Input.MouseButton.Left, down:=False, bubble:=False)
                        ListTestHost.Pump(bodyWindow.Dispatcher)
                        Assert.False(pane.IsManagerMode)
                    Finally
                        bodyWindow.Close()
                    End Try
                End Sub)
        End Sub

    End Class

End Namespace
#End If
