#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic

' Ticket 187 T-3/T-4: the viewer's own entries as the rest of the viewer reaches them - one process-wide hub of sessions (empty and
' connection-free until something asks, 204 dual mode) and the one place that picks the sync of an attached resource.

Friend NotInheritable Class ExchangeViewerHub
    Private Sub New()
    End Sub

    Private Shared ReadOnly Gate As New Object()
    Private Shared _hub As ExchangeEntryHub

    ''' <summary>The hub if already created, or Nothing without creating one (dormant read).</summary>
    Friend Shared Function Current() As ExchangeEntryHub
        SyncLock Gate
            Return _hub
        End SyncLock
    End Function

    ''' <summary>The hub of this run. Creating it opens nothing: a session connects only while a lease is held.</summary>
    Friend Shared Function Instance() As ExchangeEntryHub
        SyncLock Gate
            If _hub Is Nothing Then
                Dim ports As ExchangeConsumerPorts = ExchangeConsumerPortsFactory.Create()
                ' FMSWIN-0373 P4: every session of this hub routes `command-request` and the directory to the viewer's remote-control host
                ' (a frame with no running host is dropped; the host is read when a frame arrives)
                ports.SessionHooks = Function(entry) ExchangeViewerCommands.HooksFor(entry)
                _hub = New ExchangeEntryHub(ports)
            End If
            Return _hub
        End SyncLock
    End Function

    ''' <summary>Closes every session (say `bye`) when the program ends.</summary>
    Friend Shared Sub Close()
        Dim h As ExchangeEntryHub
        SyncLock Gate
            h = _hub
            _hub = Nothing
        End SyncLock
        If h IsNot Nothing Then h.Dispose()
    End Sub
End Class

''' <summary>The viewer's remote-control host (FMSWIN-0373 P4/P5, REMOTE-CONTROL 0.6): one object for the run, made by the main window after it
''' exists (<see cref="Start"/>) and stopped when the program ends. It is the only place that joins the host to the entry store and the hub, so
''' the main window and the settings window name only this class. Starting it with the switch off opens nothing.</summary>
Friend NotInheritable Class ExchangeViewerCommands
    Private Sub New()
    End Sub

    Private Shared ReadOnly Gate As New Object()
    Private Shared _host As ExchangeCommandHost

    ''' <summary>The running host, or Nothing before <see cref="Start"/> and after <see cref="[Stop]"/>. The settings window reads grants,
    ''' controllers and the log through it.</summary>
    Friend Shared Function Current() As ExchangeCommandHost
        SyncLock Gate
            Return _host
        End SyncLock
    End Function

    ''' <summary>The session hooks of one entry's stream, bound to whichever host runs when a frame arrives. FMSWIN-0625: the
    ''' controller half wraps them (the carrier of the live session, <see cref="ExternalControlViewerController.Wire"/>), so a
    ''' `command-result` of an ask this program sent reaches the carrier that waits for it and every other frame is routed as before.</summary>
    Friend Shared Function HooksFor(entry As ExchangeEntry) As IExchangeSessionHooks
        Return ExternalControlViewerController.Wire(entry,
            New ExchangeCommandHostHooks(AddressOf Current, If(entry Is Nothing, String.Empty, entry.Id)))
    End Function

    ''' <summary>Creates and starts the host once; a second call returns the running one. The catalogue is built once by the caller.</summary>
    Friend Shared Function Start(catalogue As IRemoteControlVerbCatalogue, runner As IRemoteControlVerbRunner, prompt As IRemoteControlConsentPrompt, log As Action(Of String),
                                 Optional onNewDevices As Action(Of String, IReadOnlyList(Of ExternalControlController)) = Nothing) As ExchangeCommandHost
        Dim host As ExchangeCommandHost
        SyncLock Gate
            If _host IsNot Nothing Then Return _host
            Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
            Dim ports As New ExchangeCommandHostPorts With {
                .Switch = ExchangeCommandSwitches.Viewer,
                .Entries = Function() CType(entries.Load(), IReadOnlyList(Of ExchangeEntry)),
                .StorageFor = Function(entry) ExchangeCommandEntryStorage.ForFolder(entries.TokenStoreFor(entry.Id).FolderPath),
                .Hold = Function(entry) CType(New ExchangeEntrySessionHold(ExchangeViewerHub.Instance().SessionFor(entry)), IExchangeCommandHold),
                .Catalogue = catalogue, .Runner = runner, .Prompt = prompt, .Log = log,
                .OnNewDevices = onNewDevices}
            _host = New ExchangeCommandHost(ports)
            host = _host
        End SyncLock
        host.Start()
        Return host
    End Function

    ''' <summary>FMSWIN-0726 (REMOTE-CONTROL 0.15 rule 8): true when the first-sign-in prompt should be shown for <paramref name="entryId"/>.</summary>
    Friend Shared Function ShouldAskFirstSignIn(entryId As String) As Boolean
        If String.IsNullOrEmpty(entryId) Then Return False
        Dim folder As String = ExchangeEntryStore.CreateDefault().TokenStoreFor(entryId).FolderPath
        If String.IsNullOrEmpty(folder) Then Return False
        Return ExternalControlFirstSignIn.ShouldAskFirstSignIn(New ExternalControlOnboardingFile(folder), ExchangeCommandSwitches.Viewer.IsOn)
    End Function

    ''' <summary>FMSWIN-0726 (REMOTE-CONTROL 0.15 rule 8): applies the user's answer to the first-sign-in prompt for <paramref name="entryId"/>.</summary>
    Friend Shared Sub ApplyFirstSignInChoice(entryId As String, accepted As Boolean)
        If String.IsNullOrEmpty(entryId) Then Return
        Dim folder As String = ExchangeEntryStore.CreateDefault().TokenStoreFor(entryId).FolderPath
        If String.IsNullOrEmpty(folder) Then Return
        Dim store As New ExternalControlOnboardingFile(folder)
        Dim host As ExchangeCommandHost = Current()
        Dim controllers As New List(Of ExternalControlController)()
        If host IsNot Nothing Then
            For Each d As ExchangeCommandController In host.Controllers(entryId)
                controllers.Add(New ExternalControlController(d.DeviceId, d.KeyId, d.DeviceName, d.IsOnline, d.LastSeen, d.Program, declaresCommand:=d.DeclaresCommand))
            Next
        End If
        Dim updateSettings As Func(Of Func(Of RemoteControlSettings, RemoteControlSettings), Boolean) =
            Function(edit)
                If host IsNot Nothing Then Return host.UpdateSettings(entryId, edit)
                Dim settingsStore As New ExchangeCommandSettingsStore(folder)
                settingsStore.Save(edit(settingsStore.Load()))
                Return True
            End Function
        ExternalControlFirstSignIn.ApplyFirstSignInAnswer(
            accepted,
            ExchangeCommandSwitches.Viewer,
            updateSettings,
            entryId,
            controllers,
            store)
    End Sub

    ''' <summary>Stops the host (leases released, asks closed) and forgets it; the next <see cref="Start"/> makes a new one.</summary>
    Friend Shared Sub [Stop]()
        Dim host As ExchangeCommandHost
        SyncLock Gate
            host = _host
            _host = Nothing
        End SyncLock
        If host IsNot Nothing Then host.Dispose()
    End Sub
End Class

Friend NotInheritable Class ExchangeFollowSync
    Private Sub New()
    End Sub

    ''' <summary>The sync that follows the producer of this attached resource: through its own entry's session when it was attached through
    ''' one; the Share Manager's agent for a resource attached before entries existed; Nothing when its entry is gone (the resource then
    ''' keeps opening by its direct addresses, and its tunnel says "sign in again").</summary>
    Friend Shared Function [For](resource As ResourceDescriptor) As ExchangeSync
        If resource Is Nothing Then Return Nothing
        If String.IsNullOrEmpty(resource.ExchangeEntryId) Then Return ExchangeSync.CreateDefault()
        Dim entry As ExchangeEntry = ExchangeEntryStore.CreateDefault().Find(resource.ExchangeEntryId)
        If entry Is Nothing Then Return Nothing
        Return ExchangeSync.CreateFor(entry, New ExchangeEntryApi(ExchangeViewerHub.Instance().SessionFor(entry)))
    End Function
End Class
#End If
