#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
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

    Private Shared ReadOnly Catalogue As New Lazy(Of RemoteControlVerbCatalogue)(Function() RemoteVerbCatalogue.Build(ViewerCommandTable.Build()))

    ''' <summary>Opens the window, or brings the open one forward. <paramref name="origin"/> is the window the person came from (the Settings
    ''' window). The new window is owned by the viewer's main window (the owner of that Settings window), never by the Settings window
    ''' itself, so closing Settings does not close it. <paramref name="atT3"/> scrolls the list of devices into view. It always opens
    ''' (WINDOW.md section 2: the button is never disabled): while the viewer holds no remote-control host - the switch is off, or the
    ''' host is still starting after the person turned it on - the window lists no entry and says what is missing; the host is looked up
    ''' at every read, so the window picks it up when it appears.</summary>
    Friend Shared Sub Open(origin As IWin32Window, Optional atT3 As Boolean = False)
        Dim originForm As Form = TryCast(origin, Form)
        Dim windowOwner As IWin32Window = origin
        If originForm IsNot Nothing AndAlso originForm.Owner IsNot Nothing Then windowOwner = originForm.Owner
        ExternalControlForm.ShowOrActivate(windowOwner, CreatePorts(originForm), atT3)
    End Sub

    Private Shared Function CreatePorts(ownerForm As Form) As ExternalControlPorts
        Dim store As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Return New ExternalControlPorts With {
            .Switch = ExchangeCommandSwitches.Viewer,
            .Entries = Function() EntriesOf(ExchangeViewerCommands.Current(), store),
            .Verbs = Function() Catalogue.Value.Verbs(),
            .VerbSummary = AddressOf RemoteConsentPrompt.VerbWords,
            .ReadLog = AddressOf LogLinesOf,
            .Pending = ExternalControlPendingList.Current,
            .OpenExchangeSettings = Sub() OpenSettingsAtResources(ownerForm),
            .SignIn = Sub() OpenSettingsAtResources(ownerForm),
            .LoadBounds = Function() GetSetting(App_name, Second_App_Name, BoundsKey, String.Empty),
            .SaveBounds = Sub(text) SaveSetting(App_name, Second_App_Name, BoundsKey, text),
            .Ask = Function(parent, spec) AskDialogs.Choose(parent, spec),
            .ShowWindow = Sub(window, parent) DialogLayer.ShowViewerWindow(window, parent)}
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
                Function() host.HasLiveStream(id)))
        Next
        Return list.AsReadOnly()
    End Function

    Private Shared Function ControllersOf(host As ExchangeCommandHost, entryId As String) As IReadOnlyList(Of ExternalControlController)
        Return host.Controllers(entryId).Select(
            Function(device) New ExternalControlController(device.DeviceId, device.KeyId, device.DeviceName, device.IsOnline, device.LastSeen, device.Program)).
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
#End If
