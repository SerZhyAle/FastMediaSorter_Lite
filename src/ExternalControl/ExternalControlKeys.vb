#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic

' FMSWIN-0387 P1: the vocabulary of the External control window (REMOTE-CONTROL 0.8 rule 18, WINDOW.md sections 4 to 6).
'
' Pure: no Localization call, no Form, no WinForms type. The keys are the keys of the catalog's table of words (WINDOW.md section 6),
' the same string on every platform; the window, the Settings group and the consent prompt name a word by one of these constants and
' never by a literal, and ExternalControlWords is the only place that turns a key into the program's words. The enums are the small
' closed sets the pure model (ExternalControlModel) answers with.
'
' Whole-file "#If Not NETFRAMEWORK": the feature is not in the x86 fallback, and no net48 project lists this file.

''' <summary>The three-way choice of one class row of a ticked device (WINDOW.md T3): it maps one to one onto rules 9 and 10 -
''' no-access is the class not granted, ask is granted with consent ask, always is granted with consent always.</summary>
Public Enum ExternalControlChoice
    NoAccess = 0
    Ask = 1
    Always = 2
End Enum

''' <summary>The state line of section T1, the first one that holds (WINDOW.md T1; assumption A2 of the ticket).</summary>
Public Enum ExternalControlState
    ''' <summary>The switch is off.</summary>
    Off = 0
    ''' <summary>The switch is on and no account entry exists.</summary>
    NoServer = 1
    ''' <summary>An entry must sign in again to declare command-v1.</summary>
    SignIn = 2
    ''' <summary>The switch is on and no entry has a live stream: the server cannot be reached now.</summary>
    Offline = 3
    ''' <summary>Otherwise.</summary>
    Ready = 4
End Enum

''' <summary>The one action button under the T1 state line, if any.</summary>
Public Enum ExternalControlActionKind
    None = 0
    OpenExchange = 1
    SignIn = 2
End Enum

''' <summary>The keys of WINDOW.md sections 1 and 6 that a target shows, and the outcome tokens of the line of section T5.</summary>
Public NotInheritable Class ExternalControlKeys

    Private Sub New()
    End Sub

    Public Const Name As String = "name"
    Public Const [Switch] As String = "switch"
    Public Const SwitchNote As String = "switch-note"
    Public Const [Open] As String = "open"
    Public Const [Close] As String = "close"
    Public Const T1 As String = "t1"
    Public Const StateOff As String = "state-off"
    Public Const StateNoServer As String = "state-no-server"
    Public Const OpenExchange As String = "open-exchange"
    Public Const StateSignIn As String = "state-sign-in"
    Public Const SignIn As String = "sign-in"
    Public Const StateOffline As String = "state-offline"
    Public Const StateReady As String = "state-ready"
    Public Const T2 As String = "t2"
    Public Const T3 As String = "t3"
    Public Const T3Off As String = "t3-off"
    Public Const T3Empty As String = "t3-empty"
    Public Const Online As String = "online"
    Public Const OfflineSince As String = "offline-since"
    Public Const AllowDevice As String = "allow-device"
    Public Const ClassSafe As String = "class-safe"
    Public Const ClassReadsUserData As String = "class-reads-user-data"
    Public Const ClassWritesUserData As String = "class-writes-user-data"
    Public Const ClassLeavesMachine As String = "class-leaves-machine"
    Public Const ClassDevicePower As String = "class-device-power"
    Public Const ClassRunsCode As String = "class-runs-code"
    Public Const TransportServer As String = "transport-server"
    Public Const TransportViaGd As String = "transport-via-gd"
    Public Const NoAccess As String = "no-access"
    Public Const Ask As String = "ask"
    Public Const Always As String = "always"
    Public Const AlwaysTitle As String = "always-title"
    Public Const AlwaysBody As String = "always-body"
    Public Const Cancel As String = "cancel"
    Public Const SaveFailed As String = "save-failed"
    Public Const T4 As String = "t4"
    Public Const AsksHere As String = "asks-here"
    Public Const T5 As String = "t5"
    Public Const T5Empty As String = "t5-empty"
    Public Const OpenLog As String = "open-log"
    Public Const PromptTitle As String = "prompt-title"
    Public Const PromptKind As String = "prompt-kind"
    Public Const PromptCountdown As String = "prompt-countdown"
    Public Const Allow As String = "allow"
    Public Const Decline As String = "decline"
    Public Const PowerTitle As String = "power-title"
    Public Const PowerCountdown As String = "power-countdown"
    Public Const PowerCancel As String = "power-cancel"
    Public Const C1 As String = "c1"
    Public Const C1Empty As String = "c1-empty"
    Public Const C2 As String = "c2"
    Public Const Send As String = "send"
    Public Const Waiting As String = "waiting"
    Public Const WaitingGd As String = "waiting-gd"
    Public Const SendTitle As String = "send-title"
    Public Const C3 As String = "c3"
    Public Const C3Empty As String = "c3-empty"

    ' The outcome words (WINDOW.md section 6, "The outcome words"): the tokens are the log's own. `timeout` is C3 only, a target has none.
    Public Const OutcomeDone As String = "done"
    Public Const OutcomeAccepted As String = "accepted"
    Public Const OutcomeBusy As String = "busy"
    Public Const OutcomeFailed As String = "failed"
    Public Const OutcomeNotPermitted As String = "not-permitted"
    Public Const OutcomeDeclined As String = "declined"
    Public Const OutcomeExpired As String = "expired"
    Public Const OutcomeUnknownVerb As String = "unknown-verb"
    Public Const OutcomeBadArgument As String = "bad-argument"
    Public Const OutcomeSealedFailed As String = "sealed-failed"
    Public Const OutcomePowerCancelled As String = "power-cancelled"

    ''' <summary>The controller's own outcome word (FMSWIN-0625, WINDOW.md section 6 "The outcome words"): the wait budget of
    ''' REMOTE-CONTROL rules 13 and 24 passed with no answer. C3 only: it is not in <see cref="OutcomeTokens"/> - a target's log
    ''' has no such line.</summary>
    Public Const OutcomeTimeout As String = "timeout"

    ''' <summary>Every key the dual-role window shows (WINDOW.md 0.11 section 6: the target rows T1 to T5, then the
    ''' controller rows C1 to C3), in the order of the catalog's table.</summary>
    Public Shared ReadOnly TargetKeys As IReadOnlyList(Of String) = New List(Of String)({
        Name, [Switch], SwitchNote, [Open], [Close], T1, StateOff, StateNoServer, OpenExchange, StateSignIn, SignIn, StateOffline, StateReady,
        T2, T3, T3Off, T3Empty, Online, OfflineSince, AllowDevice, ClassSafe, ClassReadsUserData, ClassWritesUserData, ClassLeavesMachine,
        ClassDevicePower, ClassRunsCode, TransportServer, TransportViaGd,
        NoAccess, Ask, Always, AlwaysTitle, AlwaysBody, Cancel, SaveFailed, T4, AsksHere, T5, T5Empty, OpenLog,
        PromptTitle, PromptKind, PromptCountdown, Allow, Decline,
        PowerTitle, PowerCountdown, PowerCancel, C1, C1Empty, C2, Send, Waiting, WaitingGd, SendTitle, C3, C3Empty}).AsReadOnly()

    ''' <summary>The outcome tokens a target's line can carry, in the order of the catalog's table.</summary>
    Public Shared ReadOnly OutcomeTokens As IReadOnlyList(Of String) = New List(Of String)({
        OutcomeDone, OutcomeAccepted, OutcomeBusy, OutcomeFailed, OutcomeNotPermitted, OutcomeDeclined, OutcomeExpired,
        OutcomeUnknownVerb, OutcomeBadArgument, OutcomeSealedFailed, OutcomePowerCancelled}).AsReadOnly()

    ''' <summary>The key of the class name of a risk class (APP-COMMANDS rule 13; rule 21 adds `device-power`, rule 27
    ''' `runs-code`).</summary>
    Public Shared Function ClassKey(risk As RemoteControlRisk) As String
        Select Case risk
            Case RemoteControlRisk.Safe : Return ClassSafe
            Case RemoteControlRisk.ReadsUserData : Return ClassReadsUserData
            Case RemoteControlRisk.WritesUserData : Return ClassWritesUserData
            Case RemoteControlRisk.DevicePower : Return ClassDevicePower
            Case RemoteControlRisk.RunsCode : Return ClassRunsCode
            Case Else : Return ClassLeavesMachine
        End Select
    End Function

    ''' <summary>The key of the label of one choice of a class row.</summary>
    Public Shared Function ChoiceKey(choice As ExternalControlChoice) As String
        Select Case choice
            Case ExternalControlChoice.Ask : Return Ask
            Case ExternalControlChoice.Always : Return Always
            Case Else : Return NoAccess
        End Select
    End Function

    ''' <summary>The key of the T1 state line.</summary>
    Public Shared Function StateKey(state As ExternalControlState) As String
        Select Case state
            Case ExternalControlState.Off : Return StateOff
            Case ExternalControlState.NoServer : Return StateNoServer
            Case ExternalControlState.SignIn : Return StateSignIn
            Case ExternalControlState.Offline : Return StateOffline
            Case Else : Return StateReady
        End Select
    End Function

    ''' <summary>The key of the T1 action button, or Nothing for no action.</summary>
    Public Shared Function ActionKey(action As ExternalControlActionKind) As String
        Select Case action
            Case ExternalControlActionKind.OpenExchange : Return OpenExchange
            Case ExternalControlActionKind.SignIn : Return SignIn
            Case Else : Return Nothing
        End Select
    End Function

End Class
#End If
