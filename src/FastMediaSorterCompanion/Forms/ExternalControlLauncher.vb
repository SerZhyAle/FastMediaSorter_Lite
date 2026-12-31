Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Windows.Forms
Imports FastMediaSorterCompanion.AppCommands

' FMSWIN-0387 P2: what the SHARE MANAGER hands the shared External control window (src\ExternalControl\ExternalControlForm.vb, linked). The
' window names neither the agent nor the question box nor the registry; this one class fills the ports from them and is the only place in
' the Share Manager that opens it:
'   Switch        ExchangeCommandSwitches.ShareManager (the window writes it only through SetByPerson, REMOTE-CONTROL rule 8)
'   Entries       the ONE account of this program (the agent's command surface): none while no account is configured
'   Verbs         the remote verbs of the Share Manager's own manifest, built once (RemoteVerbCatalogue)
'   ReadLog       the agent's person-log tail, else the log file of the credential folder
'   Pending       the Share Manager's open consent requests (ExternalControlPendingList.Current, filled by RemoteConsentPrompt): T2
'   Ask           ManagerBox.Choose (the product's question window, themed, cancel-first)
'   Bounds        the registry value Share_ExternalControlBounds of SZA\FastMediaSorter
'   T1 actions    the Manager settings window's Exchange account page, through the route the tray context registers
' It starts nothing: reading the agent creates no agent, no folder and no file.
'
' Owner: the window has NO owner and its own taskbar button. The Settings window it is opened from may close at any time and the window
' has to survive that (an owned window closes with its owner); the tray context's main window may be hidden or absent. ShowWindow shows it
' with the parameterless Show, because Form.Show(owner) with a null owner takes the ACTIVE window - the Settings window - as owner.

''' <summary>The Share Manager's door to the External control window.</summary>
Friend NotInheritable Class ExternalControlLauncher

    Private Sub New()
    End Sub

    ''' <summary>The registry value that keeps the window's rectangle (the window writes and reads its own text format).</summary>
    Friend Const BoundsKey As String = "Share_ExternalControlBounds"
    Friend Const LastTargetKey As String = "Share_ExternalControlLastTarget"
    Friend Const LastViewKey As String = "Share_ExternalControlLastView"

    ''' <summary>The Manager settings page that holds the exchange account (Share_Settings_Form.ExchangeAccount.vb).</summary>
    Friend Const AccountPage As String = "exchange-account"

    ''' <summary>Opens a Manager settings page: registered by the tray context, the owner of the settings windows (the same hook the
    ''' scheduling and live broadcast windows use). Nothing in a test or a host without a tray: the T1 actions then bring the window the
    ''' person came from forward.</summary>
    Friend Shared OpenManagerSettingsPage As Action(Of String)

    Private Shared ReadOnly Catalogue As New Lazy(Of RemoteControlVerbCatalogue)(Function() RemoteVerbCatalogue.Build(ShareManagerCommandTable.Build()))
    Private Shared ReadOnly Ports As New Lazy(Of ExternalControlPorts)(AddressOf CreatePorts)
    Private Shared _openedFromSwitchOn As Integer

    Friend Shared Sub MarkOpenedFromSwitchOn()
        System.Threading.Interlocked.Exchange(_openedFromSwitchOn, 1)
    End Sub

    Friend Shared Function ConsumeOpenedFromSwitchOn() As Boolean
        Return System.Threading.Interlocked.Exchange(_openedFromSwitchOn, 0) = 1
    End Function

    ''' <summary>FMSWIN-0402 13-I: the ports the kit page <c>external-control</c> reads.</summary>
    Friend Shared Function PagePorts() As ExternalControlPorts
        Return Ports.Value
    End Function

    ''' <summary>FMSWIN-1319 (WINDOW.md 0.29 section 4a): selects a device in C1/C2 and switches the remembered view to view-control.</summary>
    Friend Shared Function SelectDeviceForControl(deviceId As String) As Boolean
        If String.IsNullOrEmpty(deviceId) Then Return False
        SaveSetting(App_name, Second_App_Name, LastViewKey, ExternalControlKeys.ViewControl)
        Dim rt As ExternalControlControllerHost = ExternalControlManagerController.Current().Runtime
        If Not rt.Pick(deviceId) Then Return False
        Dim unused As System.Threading.Tasks.Task = rt.LoadCommandsAsync(System.Threading.CancellationToken.None)
        Return True
    End Function

    Private Shared Function CreatePorts() As ExternalControlPorts
        Return New ExternalControlPorts With {
            .Switch = ExchangeCommandSwitches.ShareManager,
            .AccessMode = ExchangeAccessModes.ShareManager,
            .PersonalLinked = AddressOf ShareManagerObserve.IsPersonalLinked,
            .Entries = AddressOf EntriesNow,
            .Verbs = Function() Catalogue.Value.Verbs(),
            .VerbSummary = AddressOf RemoteConsentPrompt.VerbWords,
            .ReadLog = AddressOf LogLines,
            .Pending = ExternalControlPendingList.Current,
            .OpenExchangeSettings = AddressOf ShowAccountPage,
            .SignIn = AddressOf ShowAccountPage,
            .LoadBounds = Function() GetSetting(App_name, Second_App_Name, BoundsKey, String.Empty),
            .SaveBounds = Sub(text) SaveSetting(App_name, Second_App_Name, BoundsKey, text),
            .LoadLastView = Function() GetSetting(App_name, Second_App_Name, LastViewKey, String.Empty),
            .SaveLastView = Sub(viewKey) SaveSetting(App_name, Second_App_Name, LastViewKey, If(viewKey, String.Empty)),
            .OpenedFromSwitchOn = AddressOf ConsumeOpenedFromSwitchOn,
            .Ask = Function(parent, spec) ManagerBox.Choose(parent, spec),
            .ShowWindow = AddressOf ShowTopLevel,
            .Controller = ExternalControlManagerController.Current().Runtime}
    End Function

    ''' <summary>The command carrier entries of this program: the exchange server account (when configured) and Google Drive
    ''' (when signed in). Reading creates no agent when dormant; if Drive is signed in and no agent exists yet, starts the Drive-only agent.</summary>
    Private Shared Function EntriesNow() As IReadOnlyList(Of ExternalControlEntry)
        Dim list As New List(Of ExternalControlEntry)()
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent IsNot Nothing Then
            Dim status As ExchangeDeviceStatus = agent.GetStatus()
            If status IsNot Nothing AndAlso status.Configured Then
                Dim serverAgent As ExchangeDeviceAgent = agent
                list.Add(New ExternalControlEntry(ExchangeDeviceAgent.CommandEntryId, status.Server,
                    Function() ServerControllersOf(serverAgent),
                    Function() serverAgent.CommandSnapshot(),
                    Function(edit) serverAgent.UpdateCommandSettings(edit),
                    Function() serverAgent.GetStatus().State = ExchangeAgentState.SignInAgain,
                    Function() serverAgent.GetStatus().State = ExchangeAgentState.Online,
                    RemoteControlTransportKind.Server,
                    storageGroup:="share-manager-store",
                    isGuest:=Function() serverAgent.GetStatus().IsGuestAccount))
            End If
        End If
        If DriveChannelHosts.IsSignedInNow() Then
            If agent Is Nothing Then
                ExchangeDeviceHost.DriveSignInChanged()
                agent = ExchangeDeviceHost.Current
            End If
            If agent IsNot Nothing Then
                Dim driveAgent As ExchangeDeviceAgent = agent
                list.Add(New ExternalControlEntry(ExchangeDeviceAgent.DriveCommandEntryId, DriveChannelText.PageTitle(),
                    Function() DriveControllersOf(driveAgent),
                    Function() driveAgent.CommandSnapshot(),
                    Function(edit) driveAgent.UpdateCommandSettings(edit),
                    Function() False,
                    Function() DriveChannelHosts.IsActiveNow(),
                    RemoteControlTransportKind.Drive,
                    storageGroup:="share-manager-store"))
            End If
        End If
        Return list.AsReadOnly()
    End Function

    Private Shared Function ServerControllersOf(agent As ExchangeDeviceAgent) As IReadOnlyList(Of ExternalControlController)
        Return agent.CommandControllerCandidates().Select(
            Function(device) New ExternalControlController(device.DeviceId, device.KeyId, device.DeviceName, device.IsOnline, device.LastSeen, device.Program,
                                                           RemoteControlTransportKind.Server, declaresCommand:=device.DeclaresCommand)).
            ToList().AsReadOnly()
    End Function

    Private Shared Function DriveControllersOf(agent As ExchangeDeviceAgent) As IReadOnlyList(Of ExternalControlController)
        Return agent.DriveCommandControllerCandidates().Select(
            Function(device) New ExternalControlController(device.DeviceId, device.KeyId, device.DeviceName, device.IsOnline, device.LastSeen, device.Program,
                                                           RemoteControlTransportKind.Drive, declaresCommand:=device.DeclaresCommand)).
            ToList().AsReadOnly()
    End Function

    ''' <summary>The last lines of the person's log, oldest first: the agent's own reader, else the log file of the credential folder (a pure read).</summary>
    Private Shared Function LogLines(count As Integer) As IReadOnlyList(Of String)
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent IsNot Nothing Then Return agent.CommandLogLines(count)
        Return New ExchangeCommandLogFile(ExchangeCredentialStore.CreateDefault().FolderPath).Tail(count)
    End Function

    ''' <summary>T1's two actions lead to the Manager settings page that holds the exchange account.</summary>
    Private Shared Sub ShowAccountPage()
        Dim route As Action(Of String) = OpenManagerSettingsPage
        If route IsNot Nothing Then route.Invoke(AccountPage)
    End Sub

    ''' <summary>A top-level, non-modal window: themed before its first paint, timed when FMS_UI_TIMING=1, shown WITHOUT an owner (see the header).</summary>
    Private Shared Sub ShowTopLevel(window As Form, owner As IWin32Window)
        ThemeService.Attach(window)
        UiTiming.WatchWindow(window, UiTiming.Begin())
        window.Show()
    End Sub

End Class

''' <summary>FMSWIN-0625 (WINDOW.md C1 to C3, REMOTE-CONTROL 0.11 rules 14 and 23 to 25): the Share Manager's controller half. The
''' Share Manager is the only program that signs into Drive (the area rule: the viewer never holds the OAuth pair), so its C1 lists
''' the devices of BOTH transports - the agent's server directory first (a device both list is `transport-server`, rule 25), then the
''' Drive records only the Drive directory lists (`transport-via-gd`) - its C2 asks over the agent's server carrier or the Drive
''' carrier of the running service, and a device reached `via GD` shows the delay of its polling in the waiting line (rule 24).
''' One object for the run; it owns no session and starts nothing (the agent and the Drive host are read at every ask).</summary>
Friend NotInheritable Class ExternalControlManagerController

    Private Shared ReadOnly Gate As New Object()
    Private Shared _current As ExternalControlManagerController

    ''' <summary>The shared run-time of the controller half; the launcher's ports carry it to the window's C1 to C3.</summary>
    Friend ReadOnly Runtime As New ExternalControlControllerHost()

    Private Sub New()
        Runtime.Devices = Function() Devices()
        Runtime.CarrierOf = Function(device) CarrierFor(device)
        Runtime.DriveDelayMinutes = Function(device) DriveDelayMinutes(device)
        Runtime.LoadLastTargetId = Function() GetSetting(App_name, Second_App_Name, ExternalControlLauncher.LastTargetKey, String.Empty)
        Runtime.SaveLastTargetId = Sub(id) SaveSetting(App_name, Second_App_Name, ExternalControlLauncher.LastTargetKey, If(id, String.Empty))
        Runtime.Log = Sub(line As String) AppFileLogger.WriteLine(line)
    End Sub

    ''' <summary>The one controller of this run; creating it opens nothing (no session, no stream, no file).</summary>
    Friend Shared Function [Current]() As ExternalControlManagerController
        SyncLock Gate
            If _current Is Nothing Then _current = New ExternalControlManagerController()
            Return _current
        End SyncLock
    End Function

    ''' <summary>The C1 rows (rule 14): the command-v1 devices of the agent's server directory and of the Drive directory - this
    ''' device excluded from both (a person does not ask their own machine) - merged by the pure core, the server's order first.</summary>
    Private Function Devices() As IReadOnlyList(Of RemoteControlTargetDevice)
        Dim server As IReadOnlyList(Of RemoteControlTargetFact) = Nothing
        Dim ownServerId As String = String.Empty
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent IsNot Nothing Then
            server = agent.CommandTargetFacts()
            Dim status As ExchangeDeviceStatus = agent.GetStatus()
            ownServerId = If(status Is Nothing, String.Empty, status.DeviceId)
        End If
        Dim driveHost As DriveChannelHost = DriveChannelHosts.Current()
        Dim drive As IReadOnlyList(Of RemoteControlTargetFact) = If(driveHost Is Nothing, Nothing, driveHost.CommandFacts)
        Dim ownDriveId As String = If(driveHost Is Nothing, String.Empty, driveHost.DeviceId)
        Return RemoteControlControllerDevices.List(WithoutOwn(server, ownServerId), WithoutOwn(drive, ownDriveId))
    End Function

    ''' <summary>A device of this own PC is never listed (rule 14, the same cut the viewer makes per session).</summary>
    Private Shared Function WithoutOwn(facts As IReadOnlyList(Of RemoteControlTargetFact),
                                        ownDeviceId As String) As IReadOnlyList(Of RemoteControlTargetFact)
        If facts Is Nothing OrElse String.IsNullOrEmpty(ownDeviceId) Then Return facts
        Dim rest As New List(Of RemoteControlTargetFact)()
        For Each fact As RemoteControlTargetFact In facts
            If fact IsNot Nothing AndAlso Not String.Equals(fact.DeviceId, ownDeviceId, StringComparison.Ordinal) Then rest.Add(fact)
        Next
        Return rest.AsReadOnly()
    End Function

    ''' <summary>The carrier that reaches one device (rule 25): the agent's server carrier for a device the server directory lists,
    ''' the Drive carrier of the running service for a Drive-only device. Nothing while neither runs: the ask then ends in the
    ''' controller's own timeout verdict, the outcome not proven.</summary>
    Private Function CarrierFor(device As RemoteControlTargetDevice) As IRemoteCommandCarrier
        If device Is Nothing Then Return Nothing
        If device.Transport = RemoteControlTransportKind.Drive Then
            Dim driveHost As DriveChannelHost = DriveChannelHosts.Current()
            Return If(driveHost Is Nothing, Nothing, driveHost.CommandCarrier)
        End If
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent Is Nothing Then Return Nothing
        Return agent.CommandCarrier()
    End Function

    ''' <summary>The Drive polling delay a device reached `via GD` shows in its waiting line (rule 24, `waiting-gd`): the wait
    ''' budget of an ordinary ask over Drive, in whole minutes. Nothing for a device the server reaches.</summary>
    Private Shared Function DriveDelayMinutes(device As RemoteControlTargetDevice) As Integer?
        If device Is Nothing OrElse device.Transport <> RemoteControlTransportKind.Drive Then Return Nothing
        Dim waitMs As Integer = RemoteControlWaits.DriveWaitMs(RemoteControlLimits.TtlDefaultSeconds, False, 0)
        Return CInt(Math.Ceiling(waitMs / 60000.0R))
    End Function

End Class
