#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Strict On

' FMSWIN-0373 P5. REMOTE-CONTROL 0.6 rule 8: ONE switch per PROGRAM, "Listen to commands from my other devices". Off on install and
' after every reset; changed only by the person: in the program's own settings window or, for the Share Manager, with its local command
' `setup listen on --yes` (FMSWIN-0747, canon:CANONR-0402); never by a remote request, an imported or exported settings file, or the server.
'
' What holds that here:
'   - The switch is its own registry value per program, in the host's registry key the other values share (IExchangeHost.RegistryKeyPath).
'     The viewer and the Share Manager are two programs of one hive, so each has a value of its own:
'     turning one on does not turn the other on.
'   - It is NOT a member of ModernViewerPreferences, so no .fmscfg export carries it and no import can set it (the typed import
'     ignores a name it does not own), and it is NOT on LogPackage.SafeSettingNames, so a log package neither shows nor counts it as
'     a value (tests: ExchangeCommandDeclarationTests). The viewer's value is in ProfileResetScope.ResetNames: a profile reset turns it off.
'   - There is exactly ONE writer, ExchangeRegistryCommandSwitch.SetByPerson, and only the program's own settings UI and
'     ShareManagerSetupCli (the local command) call it. The
'     decision core, the target, the verb runners and the exchange library only READ IsOn (a test scans the sources for a second call).
'   - Dormant rule (204 section 2): reading opens the key read-only and creates nothing; an absent value is "off".
'
' It names no window and carries no user-facing text: the words of the setting live in the program's own UI.

''' <summary>The switch as everything outside the settings UI sees it: a state and the news that it moved. The news arrives on the
''' thread that changed it, after the value is stored; a handler does not throw and does not block.</summary>
Friend Interface IExchangeCommandSwitch
    ReadOnly Property IsOn As Boolean
    Event Changed As EventHandler
End Interface

''' <summary>The two Windows programs that can be a target. Each has its own switch, its own device in the account and its own declaration.</summary>
Friend Enum ExchangeCommandProgram
    Viewer = 0
    ShareManager = 1
End Enum

''' <summary>The registry value names of the two switches. Neither starts a sentence a person reads, and neither is allow-listed for a log package.</summary>
Friend NotInheritable Class ExchangeCommandSwitchNames

    Private Sub New()
    End Sub

    Friend Const Viewer As String = "Exchange_CommandSwitchViewer"
    Friend Const ShareManager As String = "Exchange_CommandSwitchShareManager"

    ''' <summary>Both names, so a test can assert that a dormant run wrote neither.</summary>
    Friend Shared ReadOnly All As String() = {Viewer, ShareManager}

    Friend Shared Function OfProgram(program As ExchangeCommandProgram) As String
        Return If(program = ExchangeCommandProgram.ShareManager, ShareManager, Viewer)
    End Function

End Class

''' <summary>The switch kept in the registry value of its program. <see cref="SetByPerson"/> is the only writer.</summary>
Friend NotInheritable Class ExchangeRegistryCommandSwitch
    Implements IExchangeCommandSwitch

    Private ReadOnly _port As IExchangeSettingsPort
    Private ReadOnly _name As String

    ''' <param name="port">A test's in-memory store; Nothing is the real registry hive.</param>
    Friend Sub New(program As ExchangeCommandProgram, Optional port As IExchangeSettingsPort = Nothing)
        _name = ExchangeCommandSwitchNames.OfProgram(program)
        _port = If(port, New ExchangeRegistrySettings())
    End Sub

    Public Event Changed As EventHandler Implements IExchangeCommandSwitch.Changed

    ''' <summary>True only for a stored "1". An absent, empty or unreadable value is off. A pure read.</summary>
    Public ReadOnly Property IsOn As Boolean Implements IExchangeCommandSwitch.IsOn
        Get
            Return String.Equals(_port.GetValue(_name), "1", StringComparison.Ordinal)
        End Get
    End Property

    ''' <summary>The one writer, for the program's own settings window and the person's local setup command. Stores the person's choice and, when it
    ''' differs from what was stored, tells <see cref="Changed"/>. Turning an already-off switch off writes nothing, so it creates no value.
    ''' Returns False only when the choice could not be stored (the switch is then unchanged).</summary>
    Friend Function SetByPerson(value As Boolean) As Boolean
        If IsOn = value Then Return True
        Try
            _port.SetValue(_name, If(value, "1", "0"))
        Catch ex As Exception When TypeOf ex Is System.Security.SecurityException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IO.IOException
            Return False
        End Try
        RaiseEvent Changed(Me, EventArgs.Empty)
        Return True
    End Function

End Class

''' <summary>The switch a package host's listener is judged by (REMOTE-CONTROL rules 8 and 32): on while the listener is on AND the
''' host's own strict switch says so, read live at every look. The declaration of `command-v1` stays on the listener's switch, so a
''' host keeps listening for its Personal circle with the strict switch off. No host answer to give means on; a host that fails means
''' off. It raises no news: nothing subscribes to the switch of a target.</summary>
Friend NotInheritable Class ExchangeStrictCommandSwitch
    Implements IExchangeCommandSwitch

    Private ReadOnly _listening As IExchangeCommandSwitch
    Private ReadOnly _strictOn As Func(Of Boolean)

    Friend Sub New(listening As IExchangeCommandSwitch, strictOn As Func(Of Boolean))
        If listening Is Nothing Then Throw New ArgumentNullException(NameOf(listening))
        _listening = listening
        _strictOn = strictOn
    End Sub

    Public Event Changed As EventHandler Implements IExchangeCommandSwitch.Changed

    Public ReadOnly Property IsOn As Boolean Implements IExchangeCommandSwitch.IsOn
        Get
            If Not _listening.IsOn Then Return False
            If _strictOn Is Nothing Then Return True
            Try
                Return _strictOn.Invoke()
            Catch ex As Exception
                Return False
            End Try
        End Get
    End Property

End Class

''' <summary>A switch that is off for good: what a program without a binding, or a test that has no opinion, is given. It never raises news.</summary>
Friend NotInheritable Class ExchangeOffCommandSwitch
    Implements IExchangeCommandSwitch

    Public Event Changed As EventHandler Implements IExchangeCommandSwitch.Changed

    Public ReadOnly Property IsOn As Boolean Implements IExchangeCommandSwitch.IsOn
        Get
            Return False
        End Get
    End Property

End Class

''' <summary>A switch held in memory, for tests of everything that reads one. It touches no registry. <see cref="SetForTest"/> is NOT
''' a second product writer: no product code constructs this class.</summary>
Friend NotInheritable Class ExchangeMemoryCommandSwitch
    Implements IExchangeCommandSwitch

    Private _on As Boolean

    Friend Sub New(Optional initial As Boolean = False)
        _on = initial
    End Sub

    Public Event Changed As EventHandler Implements IExchangeCommandSwitch.Changed

    Public ReadOnly Property IsOn As Boolean Implements IExchangeCommandSwitch.IsOn
        Get
            Return _on
        End Get
    End Property

    Friend Sub SetForTest(value As Boolean)
        If _on = value Then Return
        _on = value
        RaiseEvent Changed(Me, EventArgs.Empty)
    End Sub

End Class

''' <summary>The one switch object per program for the life of the process, so the settings window that writes it and the sessions that
''' listen to it are the same object. Creating them reads nothing.</summary>
Friend NotInheritable Class ExchangeCommandSwitches

    Private Sub New()
    End Sub

    Private Shared ReadOnly _viewer As New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.Viewer)
    Private Shared ReadOnly _shareManager As New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.ShareManager)
    Private Shared ReadOnly _off As IExchangeCommandSwitch = New ExchangeOffCommandSwitch()

    ''' <summary>The viewer's switch: used by the viewer's own process only.</summary>
    Friend Shared ReadOnly Property Viewer As ExchangeRegistryCommandSwitch
        Get
            Return _viewer
        End Get
    End Property

    ''' <summary>The Share Manager's switch: used by the Share Manager's own process only.</summary>
    Friend Shared ReadOnly Property ShareManager As ExchangeRegistryCommandSwitch
        Get
            Return _shareManager
        End Get
    End Property

    ''' <summary>A switch that is always off.</summary>
    Friend Shared ReadOnly Property Off As IExchangeCommandSwitch
        Get
            Return _off
        End Get
    End Property

End Class

' ---- REMOTE-CONTROL 0.29 rule 32 (P1-P2): local-only target access mode store --------------------------------

''' <summary>The target access mode as everything outside the local settings UI / local CLI sees it.</summary>
Friend Interface IExchangeAccessModeStore
    ReadOnly Property Mode As RemoteControlAccessMode
    Event Changed As EventHandler
End Interface

''' <summary>The registry value names of the two per-program access modes. Neither is allow-listed for LogPackage or exported in preferences.</summary>
Friend NotInheritable Class ExchangeAccessModeNames

    Private Sub New()
    End Sub

    Friend Const Viewer As String = "Exchange_AccessModeViewer"
    Friend Const ShareManager As String = "Exchange_AccessModeShareManager"

    ''' <summary>Both names, for isolation and dormancy tests.</summary>
    Friend Shared ReadOnly All As String() = {Viewer, ShareManager}

    Friend Shared Function OfProgram(program As ExchangeCommandProgram) As String
        Return If(program = ExchangeCommandProgram.ShareManager, ShareManager, Viewer)
    End Function

End Class

''' <summary>The per-program access mode stored in the registry. Pure dormant read: absent or unrecognized reads as Strict.</summary>
Friend NotInheritable Class ExchangeRegistryAccessModeStore
    Implements IExchangeAccessModeStore

    Private ReadOnly _port As IExchangeSettingsPort
    Private ReadOnly _name As String

    ''' <param name="port">A test's in-memory store; Nothing uses the real registry hive.</param>
    Friend Sub New(program As ExchangeCommandProgram, Optional port As IExchangeSettingsPort = Nothing)
        _name = ExchangeAccessModeNames.OfProgram(program)
        _port = If(port, New ExchangeRegistrySettings())
    End Sub

    Public Event Changed As EventHandler Implements IExchangeAccessModeStore.Changed

    ''' <summary>Ordinal exact "personal" -> Personal; absent or anything else -> Strict. Pure read: creates nothing.</summary>
    Public ReadOnly Property Mode As RemoteControlAccessMode Implements IExchangeAccessModeStore.Mode
        Get
            Dim parsed As RemoteControlAccessMode = RemoteControlAccessMode.Strict
            RemoteControlAccessModes.TryParse(_port.GetValue(_name), parsed)
            Return parsed
        End Get
    End Property

    ''' <summary>The ONE local writer (local UI or local `exchange mode` CLI). No-op write when unchanged (Strict when absent writes nothing).</summary>
    Friend Function SetLocally(mode As RemoteControlAccessMode) As Boolean
        If Me.Mode = mode Then Return True
        Try
            _port.SetValue(_name, RemoteControlAccessModes.Token(mode))
        Catch ex As Exception When TypeOf ex Is System.Security.SecurityException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IO.IOException
            Return False
        End Try
        RaiseEvent Changed(Me, EventArgs.Empty)
        Return True
    End Function

End Class

''' <summary>Always Strict; never raises Changed.</summary>
Friend NotInheritable Class ExchangeStrictAccessModeStore
    Implements IExchangeAccessModeStore

    Public Event Changed As EventHandler Implements IExchangeAccessModeStore.Changed

    Public ReadOnly Property Mode As RemoteControlAccessMode Implements IExchangeAccessModeStore.Mode
        Get
            Return RemoteControlAccessMode.Strict
        End Get
    End Property

End Class

''' <summary>In-memory access mode store for tests. No product code constructs this class.</summary>
Friend NotInheritable Class ExchangeMemoryAccessModeStore
    Implements IExchangeAccessModeStore

    Private _mode As RemoteControlAccessMode

    Friend Sub New(Optional initial As RemoteControlAccessMode = RemoteControlAccessMode.Strict)
        _mode = initial
    End Sub

    Public Event Changed As EventHandler Implements IExchangeAccessModeStore.Changed

    Public ReadOnly Property Mode As RemoteControlAccessMode Implements IExchangeAccessModeStore.Mode
        Get
            Return _mode
        End Get
    End Property

    Friend Sub SetForTest(mode As RemoteControlAccessMode)
        If _mode = mode Then Return
        _mode = mode
        RaiseEvent Changed(Me, EventArgs.Empty)
    End Sub

End Class

''' <summary>Read-only access mode adapter driven by a callback (used by ExchangeKit host bindings).</summary>
Friend NotInheritable Class ExchangeCallbackAccessModeStore
    Implements IExchangeAccessModeStore

    Private ReadOnly _reader As Func(Of RemoteControlAccessMode)

    Friend Sub New(reader As Func(Of RemoteControlAccessMode))
        _reader = If(reader, Function() RemoteControlAccessMode.Strict)
    End Sub

    Public Event Changed As EventHandler Implements IExchangeAccessModeStore.Changed

    Public ReadOnly Property Mode As RemoteControlAccessMode Implements IExchangeAccessModeStore.Mode
        Get
            Return _reader.Invoke()
        End Get
    End Property

End Class

''' <summary>The process-wide per-program access mode stores. Constructing them reads and writes nothing.</summary>
Friend NotInheritable Class ExchangeAccessModes

    Private Sub New()
    End Sub

    Private Shared ReadOnly _viewer As New ExchangeRegistryAccessModeStore(ExchangeCommandProgram.Viewer)
    Private Shared ReadOnly _shareManager As New ExchangeRegistryAccessModeStore(ExchangeCommandProgram.ShareManager)
    Private Shared ReadOnly _strictOnly As IExchangeAccessModeStore = New ExchangeStrictAccessModeStore()

    Friend Shared ReadOnly Property Viewer As ExchangeRegistryAccessModeStore
        Get
            Return _viewer
        End Get
    End Property

    Friend Shared ReadOnly Property ShareManager As ExchangeRegistryAccessModeStore
        Get
            Return _shareManager
        End Get
    End Property

    Friend Shared ReadOnly Property StrictOnly As IExchangeAccessModeStore
        Get
            Return _strictOnly
        End Get
    End Property

End Class
#End If
