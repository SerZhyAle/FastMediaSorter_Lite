#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports Sza.UiKit.Model
Imports fmsl
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Lists
Imports Xunit

Namespace FilePanel

    ''' <summary>Server resources and exchange devices in the window, with the saved list, the connection and the device
    ''' agent held in memory: no network and no user data.</summary>
    <Collection("UiSerial")>
    <Trait("Kind", "UiModel")>
    <Trait("Window", "files")>
    Public Class FilePanelDeviceFacts

        <Fact>
        Public Sub A_resource_made_read_only_or_removed_stops_writing_at_once()
            FilePanelThreadFacts.InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As Window, folder As String)
                    Dim descriptor As New ResourceDescriptor With {.Id = "saved", .DisplayName = "Server",
                        .Kind = ResourceKind.Sftp, .RootPath = "/root", .Host = "example.invalid", .Port = 22, .UserName = "viewer"}
                    Dim saved As New List(Of ResourceDescriptor) From {descriptor}
                    ctx.Panel.ResourceSource = Function() saved.ToList()
                    Dim pane As PaneModel = view.Pane
                    OpenRoot(ctx, pane, win, descriptor)
                    Assert.True(pane.CurrentPolicy().CanWrite)

                    descriptor.ReadOnlyHint = True
                    Assert.False(pane.CurrentPolicy().CanWrite)

                    descriptor.ReadOnlyHint = False
                    saved.Clear()
                    Assert.False(pane.DestinationWritable())
                End Sub)
        End Sub

        <Fact>
        Public Sub Devices_are_read_again_on_F5_and_by_the_clock_and_a_vanished_one_is_said()
            FilePanelThreadFacts.InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As Window, folder As String)
                    Dim descriptor As New ResourceDescriptor With {.Id = "saved", .DisplayName = "Phone",
                        .Kind = ResourceKind.Sftp, .RootPath = "/root", .Origin = ResourceOrigin.Exchange,
                        .ExchangeEntryId = "entry", .ExchangeDeviceId = "device", .ExchangeResourceId = "resource"}
                    Dim account As New ExchangeEntry("entry", "example.invalid:1234", "viewer", "", ExchangeCertificateKind.None,
                                                      "self", "self", "Account", False)
                    Dim agent As New DeviceAgentFake()
                    ctx.Panel.ResourceSource = Function() New List(Of ResourceDescriptor) From {descriptor}
                    ctx.Panel.ExchangeSource = Function() New ManagerExchangePlaces(Function() {account},
                        Function() {descriptor}, Function(entry) New ManagerExchangeConnection(agent, Nothing))
                    ctx.Panel.Attach(New FixtureSession())
                    Dim place As ManagerPlace = ManagerPlace.ForResource(descriptor)
                    WaitUntil(win, Function() ctx.Panel.ExchangeAdapter IsNot Nothing AndAlso
                                              ctx.Panel.ExchangeAdapter.StateOf(place) = ManagerExchangeAvailability.Available)
                    Dim pane As PaneModel = view.Pane
                    OpenRoot(ctx, pane, win, descriptor)

                    Dim before As Integer = agent.DirectoryCalls
                    ListTestHost.WaitFor(ctx.Panel.RunRefreshAsync(pane), win.Dispatcher)
                    WaitUntil(win, Function() agent.DirectoryCalls > before)

                    ' Nothing is pressed from here on: the window's own period has to notice.
                    agent.Vanish()
                    WaitUntil(win, Function() ctx.Panel.ExchangeAdapter.StateOf(place) <> ManagerExchangeAvailability.Available AndAlso
                        ctx.Panel.Status().Text = FilePanelController.ExchangeStateText(ctx.Panel.ExchangeAdapter.StateOf(place)))
                    Assert.Equal(Tone.Warning, ctx.Panel.Status().Tone)
                End Sub)
        End Sub

        <Fact>
        Public Sub Offline_pane_heals_automatically_when_device_returns_online_and_reenables_to_other_pane()
            FilePanelThreadFacts.InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As Window, folder As String)
                    Dim descriptor As New ResourceDescriptor With {.Id = "saved", .DisplayName = "Phone",
                        .Kind = ResourceKind.Sftp, .RootPath = "/root", .Origin = ResourceOrigin.Exchange,
                        .ExchangeEntryId = "entry", .ExchangeDeviceId = "device", .ExchangeResourceId = "resource"}
                    Dim account As New ExchangeEntry("entry", "example.invalid:1234", "viewer", "", ExchangeCertificateKind.None,
                                                      "self", "self", "Account", False)
                    Dim agent As New DeviceAgentFake()
                    ctx.Panel.ResourceSource = Function() New List(Of ResourceDescriptor) From {descriptor}
                    ctx.Panel.ExchangeSource = Function() New ManagerExchangePlaces(Function() {account},
                        Function() {descriptor}, Function(entry) New ManagerExchangeConnection(agent, Nothing))
                    ctx.Panel.SetTwoPanes(True)
                    ctx.Panel.Attach(New FixtureSession())
                    Dim place As ManagerPlace = ManagerPlace.ForResource(descriptor)
                    WaitUntil(win, Function() ctx.Panel.ExchangeAdapter IsNot Nothing AndAlso
                                              ctx.Panel.ExchangeAdapter.StateOf(place) = ManagerExchangeAvailability.Available)

                    Dim paneA As PaneModel = ctx.Panel.PaneA
                    Dim paneB As PaneModel = ctx.Panel.PaneB
                    Dim provider As New ManagerFakeProvider()
                    provider.PutFile("/root/a.jpg")
                    Dim localPlace As ManagerPlace = ManagerPlace.ForDrive(folder, "Local")
                    ctx.Panel.PlaceOpener = Function(p, cancel)
                                                If Not p.NeedsConnection Then Return ManagerOpenResult.Ok(New LocalProvider(Function() False))
                                                Return ManagerOpenResult.Ok(provider)
                                            End Function
                    ListTestHost.WaitFor(paneA.NavigateAsync(ManagerIntent.Go, ManagerLocation.AtRoot(place)), win.Dispatcher)
                    ListTestHost.WaitFor(paneB.NavigateAsync(ManagerIntent.Go, ManagerLocation.AtRoot(localPlace)), win.Dispatcher)
                    Assert.Equal(1, paneA.ListModel.Rows.Count)

                    Dim firstRow As PanelFileRow = paneA.ListModel.Rows(0)
                    ctx.Panel.OnSelectionChanged(paneA, {firstRow.Identity}, {CObj(firstRow)})
                    Assert.Null(ctx.Panel.ToOtherRefusal(paneA, ManagerCommandKind.Copy))

                    ' Device drops offline/vanishes: pane records unavailable state and "To other pane" is disabled.
                    agent.Vanish()
                    Dim offlineText As String = String.Empty
                    WaitUntil(win, Function()
                                       Dim st As ManagerExchangeAvailability = ctx.Panel.ExchangeAdapter.StateOf(place)
                                       If st = ManagerExchangeAvailability.Available Then Return False
                                       offlineText = FilePanelController.ExchangeStateText(st)
                                       Return paneA.PlaceFailureText = offlineText
                                   End Function)
                    Assert.NotNull(ctx.Panel.ToOtherRefusal(paneA, ManagerCommandKind.Copy))

                    ' Device returns online with a new file; pane heals automatically without pressing Refresh.
                    provider.PutFile("/root/b.jpg")
                    agent.Restore()
                    WaitUntil(win, Function() ctx.Panel.ExchangeAdapter.StateOf(place) = ManagerExchangeAvailability.Available AndAlso
                                              paneA.PlaceFailureText.Length = 0 AndAlso
                                              paneA.ListModel.Rows.Count = 2)
                    Assert.DoesNotContain(offlineText, ctx.Panel.Status().Text, StringComparison.Ordinal)
                    Assert.Null(ctx.Panel.ToOtherRefusal(paneA, ManagerCommandKind.Copy))
                End Sub)
        End Sub

        ''' <summary>Opens the resource's root over a connection that holds one picture.</summary>
        Private Shared Sub OpenRoot(ctx As ViewerPageContext, pane As PaneModel, win As Window, descriptor As ResourceDescriptor)
            Dim provider As New ManagerFakeProvider()
            provider.PutFile("/root/a.jpg")
            ctx.Panel.PlaceOpener = Function(place, cancel) ManagerOpenResult.Ok(provider)
            ListTestHost.WaitFor(pane.NavigateAsync(ManagerIntent.Go, ManagerLocation.AtRoot(ManagerPlace.ForResource(descriptor))),
                                 win.Dispatcher)
            Assert.True(pane.ListModel.Rows.Count = 1, "listing: " & ctx.Panel.Status().Text)
        End Sub

        ''' <summary>Longer than the window's period of three seconds.</summary>
        Private Shared Sub WaitUntil(win As Window, condition As Func(Of Boolean))
            Dim clock As Stopwatch = Stopwatch.StartNew()
            While Not condition()
                Assert.True(clock.ElapsedMilliseconds < 8000, "the window did not reach the expected state in time")
                ListTestHost.Pump(win.Dispatcher)
                Thread.Sleep(10)
            End While
        End Sub

        ''' <summary>The device agent: one online device with one folder, until it vanishes.</summary>
        Private NotInheritable Class DeviceAgentFake
            Implements IExchangeAgentApi

            Private _calls As Integer
            Private _revision As Long = 1L
            Private _snapshot As New ExchangeDirectorySnapshot(1,
                {New ExchangeDeviceRecord("{}", "device", "Phone", "producer", "1", "android", Array.Empty(Of String)(), "online", "")},
                {New ExchangeResourceRecord("{}", "resource", "device", ExchangeWire.KindSftpShare, "Folder", "online", "", False, "pin-v1")},
                Array.Empty(Of ExchangeBroadcastRecord)())

            Friend ReadOnly Property DirectoryCalls As Integer
                Get
                    Return Volatile.Read(_calls)
                End Get
            End Property

            Friend Sub Vanish()
                Dim rev As Long = Interlocked.Increment(_revision)
                Volatile.Write(_snapshot, New ExchangeDirectorySnapshot(rev, Array.Empty(Of ExchangeDeviceRecord)(),
                    Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)()))
            End Sub

            Friend Sub Restore()
                Dim rev As Long = Interlocked.Increment(_revision)
                Volatile.Write(_snapshot, New ExchangeDirectorySnapshot(rev,
                    {New ExchangeDeviceRecord("{}", "device", "Phone", "producer", "1", "android", Array.Empty(Of String)(), "online", "")},
                    {New ExchangeResourceRecord("{}", "resource", "device", ExchangeWire.KindSftpShare, "Folder", "online", "", False, "pin-v1")},
                    Array.Empty(Of ExchangeBroadcastRecord)()))
            End Sub

            Public Function GetStateAsync(ct As CancellationToken) As Task(Of ExchangeAgentStateResult) Implements IExchangeAgentApi.GetStateAsync
                Return Task.FromResult(New ExchangeAgentStateResult(New ExchangeAgentReply(ExchangeAgentReplyKind.Ok, "", ""),
                    New ExchangeAgentStateInfo(True, ExchangeAgentState.Online, Array.Empty(Of String)(), "self", "self", "")))
            End Function

            Public Function GetDirectoryAsync(sinceRevision As Long, waitMs As Integer, ct As CancellationToken) As Task(Of ExchangeAgentDirectoryResult) Implements IExchangeAgentApi.GetDirectoryAsync
                Interlocked.Increment(_calls)
                Return Task.FromResult(New ExchangeAgentDirectoryResult(New ExchangeAgentReply(ExchangeAgentReplyKind.Ok, "", ""),
                    Volatile.Read(_snapshot)))
            End Function

            Public Function GetAccessAsync(resourceId As String, ct As CancellationToken) As Task(Of ExchangeAgentAccessResult) Implements IExchangeAgentApi.GetAccessAsync
                Throw New InvalidOperationException("Listing the devices never asks for access.")
            End Function
        End Class

    End Class

End Namespace
#End If
