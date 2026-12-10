#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-0625 Phase 3 (REMOTE-CONTROL 0.11 rules 21 and 22): the `device-power` guard of the target - the window math,
' the --delay-seconds reading and the pending state the three cancel paths write. Everything in src\RemoteControl is
' PURE: no registry, no DPAPI, no file or network I/O, no clock of its own (every judgement takes `now`), no UI string
' and no Localization key. The notice and the input polling that use this model are src\ExternalControl\RemotePowerNotice.vb.

''' <summary>The countdown of rule 22, pure on the clocks it is given: a power verb that passed the grants and the
''' consent runs only after a cancellable countdown of 15 seconds, and --delay-seconds (0 to 600) lengthens the wait
''' with the countdown as its last 15 seconds. The same cancel rules hold throughout the wait.</summary>
Public Module RemotePowerCountdown

    ''' <summary>The moment the action runs: <paramref name="now"/> plus the delay (0 to 600 seconds, REMOTE-CONTROL rule 22).</summary>
    Public Function RunAt(now As DateTimeOffset, delaySeconds As Integer) As DateTimeOffset
        Dim bounded As Integer = Math.Max(RemoteControlLimits.DelaySecondsMin, Math.Min(RemoteControlLimits.DelaySecondsMax, delaySeconds))
        Return now.AddSeconds(bounded)
    End Function

    ''' <summary>The moment the countdown notice appears: the last <see cref="RemoteControlLimits.PowerCountdownSeconds"/> of the wait.</summary>
    Public Function CountdownStart(runAt As DateTimeOffset) As DateTimeOffset
        Return runAt.AddSeconds(-RemoteControlLimits.PowerCountdownSeconds)
    End Function

    ''' <summary>True while the wait sits in its countdown part (the notice is on the screen).</summary>
    Public Function InCountdown(runAt As DateTimeOffset, now As DateTimeOffset) As Boolean
        Return now >= CountdownStart(runAt)
    End Function

    ''' <summary>The seconds the countdown line shows, 0 once the moment has come.</summary>
    Public Function SecondsLeft(runAt As DateTimeOffset, now As DateTimeOffset) As Integer
        Dim left As Long = CLng((runAt - now).TotalSeconds)
        Return CInt(Math.Max(0L, Math.Min(CLng(RemoteControlLimits.PowerCountdownSeconds), left)))
    End Function

    ''' <summary>Reads a --delay-seconds value: a whole number 0 to 600 (the bounds of rule 22).</summary>
    Public Function TryReadDelaySeconds(text As String, ByRef delaySeconds As Integer) As Boolean
        delaySeconds = 0
        If text Is Nothing Then Return False
        Dim value As Integer
        If Not Integer.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, value) Then Return False
        If value < RemoteControlLimits.DelaySecondsMin OrElse value > RemoteControlLimits.DelaySecondsMax Then Return False
        delaySeconds = value
        Return True
    End Function

    ''' <summary>The seconds the countdown line counts from: the constant of rule 22.</summary>
    Public ReadOnly CountdownSeconds As Integer = RemoteControlLimits.PowerCountdownSeconds

End Module

''' <summary>How a power verb waits out the countdown of rule 22. Called by the device verb runner (src\AppCommands\DeviceVerbs.vb)
''' for every verb of the class `device-power`, on the remote path and on the local command line alike. The implementation
''' (src\ExternalControl\RemotePowerNotice.vb) shows the notice of WINDOW.md section 5b and reads the local input.</summary>
Friend Interface IRemoteControlPowerGuard

    ''' <summary>Waits out the delay and the countdown of rule 22 for one power action. True when the action may run;
    ''' False when it was cancelled - the answer is <c>refused</c> with <c>power-cancelled</c> and nothing ran.</summary>
    ''' <param name="verb">The verb being run (the pending state's own fact).</param>
    ''' <param name="actionWord">The action in the product's words: the <c>{action}</c> of the power title.</param>
    ''' <param name="asker">The <c>{deviceName}</c> of the power title: the controller's name, or the program's own for a local command line.</param>
    ''' <param name="delaySeconds">The --delay-seconds wait, 0 to 600; the countdown is its last 15 seconds.</param>
    Function WaitAsync(verb As String, actionWord As String, asker As String, delaySeconds As Integer, ct As CancellationToken) As Task(Of Boolean)

End Interface

''' <summary>What stopped a pending power action. All three paths answer <c>power-cancelled</c> (rule 22); the reason is
''' the log's own fact, and the first one wins.</summary>
Public Enum RemotePowerCancelReason
    ''' <summary>The Cancel of the countdown notice (WINDOW.md section 5b).</summary>
    NoticeButton = 0
    ''' <summary>A `device power-cancel` request, from the controller or the local command line.</summary>
    PowerCancel = 1
    ''' <summary>Input of a person present at the device, read while the window is open.</summary>
    LocalInput = 2
End Enum

''' <summary>The one pending power action of this process (rule 22). A target handles requests one at a time and the
''' command line is one person, so at most one countdown stands; a second power verb that arrives while one stands is
''' refused busy, never queued behind it. PURE: in-memory state only, no clock of its own, no I/O.</summary>
Public NotInheritable Class RemotePowerPending

    Private Sub New()
    End Sub

    Private Shared ReadOnly Gate As New Object()
    Private Shared _standing As Boolean
    Private Shared _verb As String
    Private Shared _actionWord As String
    Private Shared _asker As String
    Private Shared _runAt As DateTimeOffset
    Private Shared _reason As RemotePowerCancelReason?

    ''' <summary>True while a power countdown stands; the reason names what stopped it once one has.</summary>
    Public Shared ReadOnly Property Standing As Boolean
        Get
            SyncLock Gate
                Return _standing
            End SyncLock
        End Get
    End Property

    ''' <summary>The verb of the pending action, or Nothing when none stands.</summary>
    Public Shared ReadOnly Property Verb As String
        Get
            SyncLock Gate
                Return If(_standing, _verb, Nothing)
            End SyncLock
        End Get
    End Property

    ''' <summary>The moment the action runs, or DateTimeOffset.MinValue when none stands.</summary>
    Public Shared ReadOnly Property RunAt As DateTimeOffset
        Get
            SyncLock Gate
                Return If(_standing, _runAt, DateTimeOffset.MinValue)
            End SyncLock
        End Get
    End Property

    ''' <summary>The reason of the last cancel, Nothing while the countdown stands or when none ever did.</summary>
    Public Shared ReadOnly Property CancelledBy As RemotePowerCancelReason?
        Get
            SyncLock Gate
                Return If(_standing, CType(Nothing, RemotePowerCancelReason?), _reason)
            End SyncLock
        End Get
    End Property

    ''' <summary>Opens the pending state for one power action (the guard calls this when its wait begins). False when
    ''' one already stands: the caller answers busy.</summary>
    Public Shared Function TryBegin(verb As String, actionWord As String, asker As String, runAt As DateTimeOffset) As Boolean
        SyncLock Gate
            If _standing Then Return False
            _standing = True
            _verb = If(verb, String.Empty)
            _actionWord = If(actionWord, String.Empty)
            _asker = If(asker, String.Empty)
            _runAt = runAt
            _reason = Nothing
            Return True
        End SyncLock
    End Function

    ''' <summary>The guard's own end: the wait is over, the action runs. The pending state clears.</summary>
    Public Shared Sub Completed()
        SyncLock Gate
            _standing = False
        End SyncLock
    End Sub

    ''' <summary>One of the three cancel paths of rule 22 stopped the pending action. True when a countdown stood; False
    ''' when nothing stood - `device power-cancel` answers with exactly this.</summary>
    Public Shared Function Cancel(Optional reason As RemotePowerCancelReason = RemotePowerCancelReason.PowerCancel) As Boolean
        SyncLock Gate
            If Not _standing Then Return False
            _standing = False
            _reason = reason
            Return True
        End SyncLock
    End Function

End Class
#End If
