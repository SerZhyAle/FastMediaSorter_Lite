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

    ''' <summary>The Manager settings page that holds the exchange account (Share_Settings_Form.ExchangeAccount.vb).</summary>
    Friend Const AccountPage As String = "exchange-account"

    ''' <summary>Opens a Manager settings page: registered by the tray context, the owner of the settings windows (the same hook the
    ''' scheduling and live broadcast windows use). Nothing in a test or a host without a tray: the T1 actions then bring the window the
    ''' person came from forward.</summary>
    Friend Shared OpenManagerSettingsPage As Action(Of String)

    Private Shared ReadOnly Catalogue As New Lazy(Of RemoteControlVerbCatalogue)(Function() RemoteVerbCatalogue.Build(ShareManagerCommandTable.Build()))
    Private Shared ReadOnly Ports As New Lazy(Of ExternalControlPorts)(AddressOf CreatePorts)
    Private Shared _origin As Form

    ''' <summary>Opens the window, or brings the open one forward. <paramref name="origin"/> is the window the person came from (the Settings
    ''' window); it is NOT the owner of the new window. <paramref name="atT3"/> scrolls the list of devices into view.</summary>
    Friend Shared Sub Open(origin As IWin32Window, Optional atT3 As Boolean = False)
        _origin = TryCast(origin, Form)
        ExternalControlForm.ShowOrActivate(Nothing, Ports.Value, atT3)
    End Sub

    Private Shared Function CreatePorts() As ExternalControlPorts
        Return New ExternalControlPorts With {
            .Switch = ExchangeCommandSwitches.ShareManager,
            .Entries = AddressOf EntriesNow,
            .Verbs = Function() Catalogue.Value.Verbs(),
            .VerbSummary = AddressOf RemoteConsentPrompt.VerbWords,
            .ReadLog = AddressOf LogLines,
            .Pending = ExternalControlPendingList.Current,
            .OpenExchangeSettings = AddressOf ShowAccountPage,
            .SignIn = AddressOf ShowAccountPage,
            .LoadBounds = Function() GetSetting(App_name, Second_App_Name, BoundsKey, String.Empty),
            .SaveBounds = Sub(text) SaveSetting(App_name, Second_App_Name, BoundsKey, text),
            .Ask = Function(parent, spec) ManagerBox.Choose(parent, spec),
            .ShowWindow = AddressOf ShowTopLevel}
    End Function

    ''' <summary>The one entry of this program: the agent's account. None while the agent does not exist (nothing was ever signed in) or has no
    ''' account configured; a read creates nothing.</summary>
    Private Shared Function EntriesNow() As IReadOnlyList(Of ExternalControlEntry)
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent Is Nothing Then Return Array.Empty(Of ExternalControlEntry)()
        Dim status As ExchangeDeviceStatus = agent.GetStatus()
        If Not status.Configured Then Return Array.Empty(Of ExternalControlEntry)()
        Return {New ExternalControlEntry(ExchangeDeviceAgent.CommandEntryId, status.Server,
            Function() ControllersOf(agent),
            Function() agent.CommandSnapshot(),
            Function(edit) agent.UpdateCommandSettings(edit),
            Function() agent.GetStatus().State = ExchangeAgentState.SignInAgain,
            Function() agent.GetStatus().State = ExchangeAgentState.Online)}
    End Function

    Private Shared Function ControllersOf(agent As ExchangeDeviceAgent) As IReadOnlyList(Of ExternalControlController)
        Return agent.CommandControllerCandidates().Select(
            Function(device) New ExternalControlController(device.DeviceId, device.KeyId, device.DeviceName, device.IsOnline, device.LastSeen, device.Program)).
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
        If route IsNot Nothing Then
            route.Invoke(AccountPage)
            Return
        End If
        Dim settings As Form = _origin
        If settings Is Nothing OrElse settings.IsDisposed Then Return
        If settings.WindowState = FormWindowState.Minimized Then settings.WindowState = FormWindowState.Normal
        settings.Activate()
    End Sub

    ''' <summary>A top-level, non-modal window: themed before its first paint, timed when FMS_UI_TIMING=1, shown WITHOUT an owner (see the header).</summary>
    Private Shared Sub ShowTopLevel(window As Form, owner As IWin32Window)
        ThemeService.Attach(window)
        UiTiming.WatchWindow(window, UiTiming.Begin())
        window.Show()
    End Sub

End Class
