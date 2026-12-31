#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports fmsl.AppCommands

' FMSWIN-0387 P2: what the VIEWER hands the shared External control window (src\ExternalControl\ExternalControlForm.vb). The window names
' neither the viewer's host nor its dialog layer; this one class fills the ports from them and is the only place in the viewer that opens it:
'   Switch        ExchangeCommandSwitches.Viewer (the window writes it only through SetByPerson, REMOTE-CONTROL rule 8)
'   Entries       the entries of ExchangeViewerCommands.Current(): controllers, the stored grants and the ONE writer of them per entry
'   Verbs         the remote verbs of the viewer's own manifest, built once (RemoteVerbCatalogue)
'   ReadLog       the host's person-log tail across the entries
'   Pending       the viewer's open consent requests (ExternalControlPendingList.Current, filled by RemoteConsentPrompt): T2
'   Ask / Show    the viewer's question window and its dialog layer (a non-modal window opens in the viewer's band)
'   Bounds        the registry value ExternalControl_Bounds of SZA\FastMediaSorter
'   T1 actions    the Settings window on the Server and resources page (Main_Form.ShowSettingsWindowAtResources)
' It starts nothing: with no running host (the switch is off, or the host is still starting) the window opens all the same, lists no entry and
' says what is missing; the host is looked up at every read (WINDOW.md section 2: the open button is never disabled).
'
' Whole-file "#If Not NETFRAMEWORK": the feature is not in the x86 fallback, and the net48 project does not list this file.

''' <summary>The viewer's door to the External control window.</summary>
Friend NotInheritable Class ExternalControlViewerHost

    Private Sub New()
    End Sub

    ''' <summary>The registry value that keeps the window's rectangle (the window writes and reads its own text format).</summary>
    Friend Const BoundsKey As String = "ExternalControl_Bounds"
    Friend Const LastTargetKey As String = "ExternalControl_LastTarget"
    Friend Const LastViewKey As String = "ExternalControl_LastView"

    Private Shared ReadOnly Catalogue As New Lazy(Of RemoteControlVerbCatalogue)(Function() RemoteVerbCatalogue.Build(ViewerCommandTable.Build()))
    Private Shared _openedFromSwitchOn As Integer

    Friend Shared Sub MarkOpenedFromSwitchOn()
        Interlocked.Exchange(_openedFromSwitchOn, 1)
    End Sub

    Friend Shared Function ConsumeOpenedFromSwitchOn() As Boolean
        Return Interlocked.Exchange(_openedFromSwitchOn, 0) = 1
    End Function

    Friend Shared Function CreatePorts(ownerForm As Form) As ExternalControlPorts
        Dim store As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Return New ExternalControlPorts With {
            .Switch = ExchangeCommandSwitches.Viewer,
            .AccessMode = ExchangeAccessModes.Viewer,
            .PersonalLinked = Function() ExchangeAccessModes.Viewer.Mode = RemoteControlAccessMode.Personal AndAlso
                                         store.Load().Any(Function(e) ExchangeConsumer.HoldsPersonalCircle(e, store)),
            .Entries = Function() EntriesOf(ExchangeViewerCommands.Current(), store),
            .Verbs = Function() Catalogue.Value.Verbs(),
            .VerbSummary = AddressOf RemoteConsentPrompt.VerbWords,
            .ReadLog = AddressOf LogLinesOf,
            .Pending = ExternalControlPendingList.Current,
            .OpenExchangeSettings = Sub() OpenSettingsAtResources(ownerForm),
            .SignIn = Sub() OpenSettingsAtResources(ownerForm),
            .LoadBounds = Function() GetSetting(App_name, Second_App_Name, BoundsKey, String.Empty),
            .SaveBounds = Sub(text) SaveSetting(App_name, Second_App_Name, BoundsKey, text),
            .LoadLastView = Function() GetSetting(App_name, Second_App_Name, LastViewKey, String.Empty),
            .SaveLastView = Sub(viewKey) SaveSetting(App_name, Second_App_Name, LastViewKey, If(viewKey, String.Empty)),
            .OpenedFromSwitchOn = AddressOf ConsumeOpenedFromSwitchOn,
            .Ask = Function(parent, spec) AskDialogs.Choose(parent, spec),
            .ShowWindow = Sub(window, parent) DialogLayer.ShowViewerWindow(window, parent),
            .Controller = ExternalControlViewerController.Current().Runtime}
    End Function

    ''' <summary>Selects a device in C1/C2 and switches the remembered view to view-control.</summary>
    Friend Shared Function SelectDeviceForControl(deviceId As String) As Boolean
        If String.IsNullOrEmpty(deviceId) Then Return False
        SaveSetting(App_name, Second_App_Name, LastViewKey, ExternalControlKeys.ViewControl)
        Dim rt As ExternalControlControllerHost = ExternalControlViewerController.Current().Runtime
        If Not rt.Pick(deviceId) Then Return False
        Dim unused As Task = rt.LoadCommandsAsync(CancellationToken.None)
        Return True
    End Function

    ''' <summary>One <see cref="ExternalControlEntry"/> per entry the host lists. Every member is a call into the host, run on a worker thread.</summary>
    Private Shared Function EntriesOf(host As ExchangeCommandHost, store As ExchangeEntryStore) As IReadOnlyList(Of ExternalControlEntry)
        If host Is Nothing Then Return Array.Empty(Of ExternalControlEntry)()
        Dim list As New List(Of ExternalControlEntry)()
        For Each info As ExchangeCommandEntryInfo In host.Entries()
            Dim id As String = info.EntryId
            list.Add(New ExternalControlEntry(id, info.DisplayName,
                Function() ControllersOf(host, id),
                Function() host.Snapshot(id),
                Function(edit) host.UpdateSettings(id, edit),
                Function() Not store.TokenStoreFor(id).Exists(),
                Function() host.HasLiveStream(id),
                isGuest:=Function() host.IsGuestAccount(id)))
        Next
        Return list.AsReadOnly()
    End Function

    Private Shared Function ControllersOf(host As ExchangeCommandHost, entryId As String) As IReadOnlyList(Of ExternalControlController)
        Return host.Controllers(entryId).Select(
            Function(device) New ExternalControlController(device.DeviceId, device.KeyId, device.DeviceName, device.IsOnline, device.LastSeen, device.Program,
                                                           declaresCommand:=device.DeclaresCommand)).
            ToList().AsReadOnly()
    End Function

    ''' <summary>The last lines of the person's log, oldest first; none while the viewer holds no host (a read creates nothing).</summary>
    Private Shared Function LogLinesOf(count As Integer) As IReadOnlyList(Of String)
        Dim host As ExchangeCommandHost = ExchangeViewerCommands.Current()
        If host Is Nothing Then Return Array.Empty(Of String)()
        Return host.LastLines(count)
    End Function

    ''' <summary>T1's two actions lead to the place where the exchange account is kept in the viewer: the Settings window on the Server
    ''' and resources page (<c>Main_Form.ShowSettingsWindowAtResources</c>, the same open-at entry the file manager and the live broadcast
    ''' links use). The Settings window is modal, so the call is posted: the click that asked for it returns first. Nothing when no viewer
    ''' window exists.</summary>
    Private Shared Sub OpenSettingsAtResources(ownerForm As Form)
        Dim viewer As Main_Form = ViewerDialogPrep.FindViewer(ownerForm)
        If viewer Is Nothing OrElse viewer.IsDisposed OrElse Not viewer.IsHandleCreated Then Return
        viewer.BeginInvoke(New MethodInvoker(Sub() viewer.ShowSettingsWindowAtResources()))
    End Sub

End Class

''' <summary>FMSWIN-0625 (WINDOW.md C1 to C3, REMOTE-CONTROL 0.11 rules 14, 23 and 25): the viewer's controller half. The viewer
''' sends over the exchange server ALONE - it never holds the Drive OAuth pair (the area rule: only the Share Manager signs into
''' Drive), so its C1 lists the server directory's devices alone and no device shows the Drive delay. One object for the run: it
''' keeps the server carrier of every entry's live session (a result is matched by requestId inside the carrier that sent, so one
''' carrier per live session, replaced when a session reconnects), reads the C1 facts from the sessions' mirrored directories and
''' hands the shared run-time (<see cref="ExternalControlControllerHost"/>) its seams. The session hooks it installs wrap the
''' command host's own (<see cref="ExchangeViewerCommands.HooksFor"/>), so a `command-result` reaches the carrier and every other
''' frame is routed exactly as before.</summary>
Friend NotInheritable Class ExternalControlViewerController

    Private Shared ReadOnly Gate As New Object()
    Private Shared _current As ExternalControlViewerController

    Private ReadOnly _lock As New Object()
    Private ReadOnly _sessions As New Dictionary(Of String, ExchangeControlSession)(StringComparer.Ordinal)
    Private ReadOnly _carriers As New Dictionary(Of String, ExchangeSessionCommandCarrier)(StringComparer.Ordinal)

    ''' <summary>The shared run-time of the controller half; the viewer's ports carry it to the window's C1 to C3.</summary>
    Friend ReadOnly Runtime As New ExternalControlControllerHost()

    Private Sub New()
        Runtime.Devices = Function() Devices()
        Runtime.CarrierOf = Function(device) CarrierFor(device)
        Runtime.LoadLastTargetId = Function() GetSetting(App_name, Second_App_Name, ExternalControlViewerHost.LastTargetKey, String.Empty)
        Runtime.SaveLastTargetId = Sub(id) SaveSetting(App_name, Second_App_Name, ExternalControlViewerHost.LastTargetKey, If(id, String.Empty))
        Runtime.Log = Sub(line As String) AppFileLogger.WriteLine(line)
    End Sub

    ''' <summary>The one controller of this run; creating it opens nothing (no session, no stream, no file).</summary>
    Friend Shared Function [Current]() As ExternalControlViewerController
        SyncLock Gate
            If _current Is Nothing Then _current = New ExternalControlViewerController()
            Return _current
        End SyncLock
    End Function

    ''' <summary>Wraps one entry's session hooks with the controller half: the carrier is made when a session is known (its
    ''' welcome), a `command-result` reaches it, and every other frame goes to the hooks the entry already has.</summary>
    Friend Shared Function Wire(entry As ExchangeEntry, inner As IExchangeSessionHooks) As IExchangeSessionHooks
        Return New ControllerHooks([Current](), If(entry Is Nothing, String.Empty, entry.Id), inner)
    End Function

    ''' <summary>The welcome of one entry's session: the carrier of THIS live session (the old one of a reconnect is disposed -
    ''' its waits end with no answer, the core's timeout verdict). Nothing when no session came (the hooks then pass frames on).</summary>
    Private Function NoteSession(entryId As String, session As ExchangeControlSession) As ExchangeSessionCommandCarrier
        If session Is Nothing Then Return Nothing
        Dim carrier As New ExchangeSessionCommandCarrier(session)
        SyncLock _lock
            Dim old As ExchangeSessionCommandCarrier = Nothing
            If _carriers.TryGetValue(entryId, old) Then old.Dispose()
            _sessions(entryId) = session
            _carriers(entryId) = carrier
        End SyncLock
        Return carrier
    End Function

    ''' <summary>The C1 rows (rule 14): the facts of every live session's mirrored directory, this device excluded (a person does
    ''' not ask their own machine through the account's server), merged by the pure core - the server's order first.</summary>
    Private Function Devices() As IReadOnlyList(Of RemoteControlTargetDevice)
        Dim facts As New List(Of RemoteControlTargetFact)()
        SyncLock _lock
            For Each pair As KeyValuePair(Of String, ExchangeControlSession) In _sessions
                Dim session As ExchangeControlSession = pair.Value
                Dim ofSession As IReadOnlyList(Of RemoteControlTargetFact) = ExchangeSessionCommandCarrier.TargetFactsOf(session)
                If ofSession Is Nothing Then Continue For
                Dim ownId As String = If(session.Sealed Is Nothing, String.Empty, session.Sealed.OwnDeviceId)
                For Each fact As RemoteControlTargetFact In ofSession
                    If String.Equals(fact.DeviceId, ownId, StringComparison.Ordinal) Then Continue For
                    facts.Add(fact)
                Next
            Next
        End SyncLock
        Return RemoteControlControllerDevices.List(facts, Nothing)
    End Function

    ''' <summary>The carrier that reaches one device: the carrier of the live session whose directory lists it (rule 25: the
    ''' server carries the ask when both parties hold one). Nothing while no live session lists the device.</summary>
    Private Function CarrierFor(device As RemoteControlTargetDevice) As IRemoteCommandCarrier
        If device Is Nothing Then Return Nothing
        SyncLock _lock
            For Each pair As KeyValuePair(Of String, ExchangeControlSession) In _sessions
                Dim facts As IReadOnlyList(Of RemoteControlTargetFact) = ExchangeSessionCommandCarrier.TargetFactsOf(pair.Value)
                If facts Is Nothing Then Continue For
                For Each fact As RemoteControlTargetFact In facts
                    If Not String.Equals(fact.DeviceId, device.DeviceId, StringComparison.Ordinal) Then Continue For
                    Dim carrier As ExchangeSessionCommandCarrier = Nothing
                    If _carriers.TryGetValue(pair.Key, carrier) Then Return carrier
                    Return Nothing
                Next
            Next
        End SyncLock
        Return Nothing
    End Function

    ''' <summary>The controller half of one entry's session hooks: makes the carrier at the session's welcome and delegates to
    ''' <see cref="ExchangeCommandControllerHooks"/> (a `command-result` to the carrier, every other frame to the hooks the entry
    ''' already has). A session with no welcome passes every frame on unchanged.</summary>
    Private NotInheritable Class ControllerHooks
        Implements IExchangeSessionHooks

        Private ReadOnly _owner As ExternalControlViewerController
        Private ReadOnly _entryId As String
        Private ReadOnly _inner As IExchangeSessionHooks
        Private _wired As ExchangeCommandControllerHooks

        Public Sub New(owner As ExternalControlViewerController, entryId As String, inner As IExchangeSessionHooks)
            _owner = owner
            _entryId = If(entryId, String.Empty)
            _inner = inner
        End Sub

        Public Function OnWelcomeAsync(session As ExchangeControlSession, ct As CancellationToken) As Task Implements IExchangeSessionHooks.OnWelcomeAsync
            Dim carrier As ExchangeSessionCommandCarrier = _owner.NoteSession(_entryId, session)
            If carrier IsNot Nothing Then _wired = New ExchangeCommandControllerHooks(carrier, _inner)
            Dim wired As ExchangeCommandControllerHooks = _wired
            If wired IsNot Nothing Then Return wired.OnWelcomeAsync(session, ct)
            If _inner IsNot Nothing Then Return _inner.OnWelcomeAsync(session, ct)
            Return Task.CompletedTask
        End Function

        Public Sub OnMessage(session As ExchangeControlSession, message As ExchangeEnvelope) Implements IExchangeSessionHooks.OnMessage
            Dim wired As ExchangeCommandControllerHooks = _wired
            If wired IsNot Nothing Then
                wired.OnMessage(session, message)
            ElseIf _inner IsNot Nothing Then
                _inner.OnMessage(session, message)
            End If
        End Sub

    End Class

End Class
#End If
