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
    Public Const StateNoChannel As String = "state-no-channel"
    Public Const OpenExchange As String = "open-exchange"
    Public Const StateSignIn As String = "state-sign-in"
    Public Const SignIn As String = "sign-in"
    Public Const StateOffline As String = "state-offline"
    Public Const StateOfflineChannel As String = "state-offline-channel"
    Public Const StateReady As String = "state-ready"
    Public Const T2 As String = "t2"
    Public Const T3 As String = "t3"
    Public Const T3Off As String = "t3-off"
    Public Const T3Empty As String = "t3-empty"
    Public Const T3EmptyChannel As String = "t3-empty-channel"
    Public Const Online As String = "online"
    Public Const OfflineSince As String = "offline-since"
    Public Const LastSeen As String = "last-seen"
    Public Const AllowDevice As String = "allow-device"
    Public Const T3For As String = "t3-for"
    Public Const AllDevices As String = "all-devices"
    Public Const NewDevices As String = "new-devices"
    Public Const SumNone As String = "sum-none"
    Public Const SumSafe As String = "sum-safe"
    Public Const SumAll As String = "sum-all"
    Public Const SumCustom As String = "sum-custom"
    Public Const ColCommand As String = "col-command"
    Public Const ColNone As String = "col-none"
    Public Const ColAsk As String = "col-ask"
    Public Const ColAlways As String = "col-always"
    Public Const Mixed As String = "mixed"
    Public Const RowBasics As String = "row-basics"
    Public Const BulkNone As String = "bulk-none"
    Public Const BulkSafe As String = "bulk-safe"
    Public Const BulkAsk As String = "bulk-ask"
    Public Const BulkAlways As String = "bulk-always"
    Public Const BulkCopy As String = "bulk-copy"
    Public Const BulkAllToAll As String = "bulk-all-to-all"
    Public Const BulkDone As String = "bulk-done"
    Public Const Undo As String = "undo"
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
    Public Const BulkAlwaysBody As String = "bulk-always-body"
    Public Const BulkAllToAllBody As String = "bulk-all-to-all-body"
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
    Public Const C1NoAccount As String = "c1-no-account"
    Public Const C1NoAccountChannel As String = "c1-no-account-channel"
    Public Const C2 As String = "c2"
    Public Const Send As String = "send"
    Public Const Waiting As String = "waiting"
    Public Const WaitingGd As String = "waiting-gd"
    Public Const SendTitle As String = "send-title"
    Public Const SendTitleNamed As String = "send-title-named"
    Public Const SendClassLeavesMachine As String = "send-class-leaves-machine"
    Public Const SendClassDevicePower As String = "send-class-device-power"
    Public Const SendClassRunsCode As String = "send-class-runs-code"
    Public Const SendRestartAfterSignIn As String = "send-restart-after-sign-in"
    Public Const C3 As String = "c3"
    Public Const C3Empty As String = "c3-empty"
    Public Const ViewControl As String = "view-control"
    Public Const ViewThis As String = "view-this"
    Public Const GSound As String = "g-sound"
    Public Const GScreen As String = "g-screen"
    Public Const GPower As String = "g-power"
    Public Const GFind As String = "g-find"
    Public Const GBroadcasts As String = "g-broadcasts"
    Public Const GShares As String = "g-shares"
    Public Const GSchedule As String = "g-schedule"
    Public Const GTerminal As String = "g-terminal"
    Public Const More As String = "more"
    Public Const NotAllowedThere As String = "not-allowed-there"
    Public Const ConnectedTo As String = "connected-to"

    ' WINDOW.md 0.29 / PERSONAL-ACCESS-WORDS.md (39 keys, 37 distinct Russian rows; "Удалить" shared by 3 remove keys).
    ' WINDOW.md 0.35 adds my-devices-unlinked; WINDOW.md 0.36 adds the 13 guided link-screen keys.
    Public Const MyDevices As String = "my-devices"
    Public Const MyDevicesAdd As String = "my-devices-add"
    Public Const MyDevicesOpenFiles As String = "my-devices-open-files"
    Public Const MyDevicesControl As String = "my-devices-control"
    Public Const MyDevicesRemove As String = "my-devices-remove"
    Public Const MyDevicesEmpty As String = "my-devices-empty"
    Public Const MyDevicesUpgradeOffer As String = "my-devices-upgrade-offer"
    Public Const MyDevicesUpdateDevice As String = "my-devices-update-device"
    Public Const MyDevicesServerUpdate As String = "my-devices-server-update"
    Public Const MyDevicesLog As String = "my-devices-log"
    Public Const MyDevicesUnlinked As String = "my-devices-unlinked"
    Public Const MyDevicesRelinkNote As String = "my-devices-relink-note"
    Public Const MyDevicesRelink As String = "my-devices-relink"
    Public Const MyDevicesAccountMismatchNote As String = "my-devices-account-mismatch-note"
    Public Const MyDevicesUseHereToo As String = "my-devices-use-here-too"
    Public Const MyDevicesRemoveTitle As String = "my-devices-remove-title"
    Public Const MyDevicesRemoveBody As String = "my-devices-remove-body"
    Public Const MyDevicesRemovedDone As String = "my-devices-removed-done"
    Public Const MyDevicesDuplicates As String = "my-devices-duplicates"
    Public Const MyDevicesCleanOld As String = "my-devices-clean-old"
    Public Const MyDevicesCleanOldTitle As String = "my-devices-clean-old-title"
    Public Const MyDevicesCleanOldBody As String = "my-devices-clean-old-body"
    Public Const MyDevicesCleanOldDone As String = "my-devices-clean-old-done"
    Public Const AccessMode As String = "access-mode"
    Public Const AccessModePersonal As String = "access-mode.personal"
    Public Const AccessModeStrict As String = "access-mode.strict"
    Public Const AccessModeNote As String = "access-mode-note"
    Public Const LinkScreen As String = "link-screen"
    Public Const LinkAddMine As String = "link-add-mine"
    Public Const LinkJoinMine As String = "link-join-mine"
    Public Const LinkStepAddOpen As String = "link-step-add-open"
    Public Const LinkStepAddQr As String = "link-step-add-qr"
    Public Const LinkStepAddFile As String = "link-step-add-file"
    Public Const LinkStepJoinOpen As String = "link-step-join-open"
    Public Const LinkStepJoinQr As String = "link-step-join-qr"
    Public Const LinkStepJoinFile As String = "link-step-join-file"
    Public Const LinkStepNext As String = "link-step-next"
    Public Const LinkStepBack As String = "link-step-back"
    Public Const LinkQrShow As String = "link-qr-show"
    Public Const LinkQrScan As String = "link-qr-scan"
    Public Const LinkCodeField As String = "link-code-field"
    Public Const LinkWayFirst As String = "link-way-first"
    Public Const LinkWaySecond As String = "link-way-second"
    Public Const LinkFileCarry As String = "link-file-carry"
    Public Const LinkDone As String = "link-done"
    Public Const LinkDoneName As String = "link-done-name"
    Public Const LinkDoneOthers As String = "link-done-others"
    Public Const LinkOptInNote As String = "link-opt-in-note"
    Public Const LinkQr As String = "link-qr"
    Public Const LinkFileSave As String = "link-file-save"
    Public Const LinkFileOpen As String = "link-file-open"
    Public Const LinkSasPrompt As String = "link-sas-prompt"
    Public Const LinkSasCode As String = "link-sas-code"
    Public Const LinkConfirm As String = "link-confirm"
    Public Const NoticeDeviceAdded As String = "notice-device-added"
    Public Const NoticeDevicesAdded As String = "notice-devices-added"
    Public Const NoticeDeviceAddedRemove As String = "notice-device-added-remove"
    Public Const NoticeDevicesAddedShow As String = "notice-devices-added-show"
    Public Const NoticeSamePcJoined As String = "notice-same-pc-joined"
    Public Const NoticeSamePcUndo As String = "notice-same-pc-undo"
    Public Const OfferedScreen As String = "offered-screen"
    Public Const OfferedList As String = "offered-list"
    Public Const OfferedAddDrive As String = "offered-add-drive"
    Public Const OfferedAddFolder As String = "offered-add-folder"
    Public Const OfferedRename As String = "offered-rename"
    Public Const OfferedReadOnly As String = "offered-read-only"
    Public Const OfferedRemove As String = "offered-remove"
    Public Const OfferedCloudMark As String = "offered-cloud-mark"
    Public Const OfferedCloudNote As String = "offered-cloud-note"
    Public Const OfferedCloudAllow As String = "offered-cloud-allow"
    Public Const OfferedAddAllDrives As String = "offered-add-all-drives"
    Public Const OfferedShowAllDrives As String = "offered-show-all-drives"
    Public Const OfferedShowAllStorages As String = "offered-show-all-storages"
    Public Const OfferedNewDriveOffer As String = "offered-new-drive-offer"
    Public Const OfferedEmpty As String = "offered-empty"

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

    ''' <summary>The outcome words of `device ask` (FMSWIN-0909, REMOTE-CONTROL rule 30). Controller only, as
    ''' <see cref="OutcomeTimeout"/>: this program is no target of `device ask`, so its log never carries them.</summary>
    Public Const OutcomeNoReply As String = "no-reply"
    Public Const OutcomeAskWithdrawn As String = "ask-withdrawn"

    ''' <summary>Every key the dual-role window shows (WINDOW.md 0.11 section 6: the target rows T1 to T5, then the
    ''' controller rows C1 to C3), in the order of the catalog's table.</summary>
    Public Shared ReadOnly TargetKeys As IReadOnlyList(Of String) = New List(Of String)({
        Name, [Switch], SwitchNote, [Open], [Close], T1, StateOff, StateNoServer, StateNoChannel, OpenExchange, StateSignIn, SignIn, StateOffline, StateOfflineChannel, StateReady,
        T2, T3, T3Off, T3Empty, T3EmptyChannel, Online, OfflineSince, LastSeen, AllowDevice,
        T3For, AllDevices, NewDevices, SumNone, SumSafe, SumAll, SumCustom,
        ColCommand, ColNone, ColAsk, ColAlways, Mixed, RowBasics,
        BulkNone, BulkSafe, BulkAsk, BulkAlways, BulkCopy, BulkAllToAll, BulkDone, Undo,
        ClassSafe, ClassReadsUserData, ClassWritesUserData, ClassLeavesMachine,
        ClassDevicePower, ClassRunsCode, TransportServer, TransportViaGd,
        NoAccess, Ask, Always, AlwaysTitle, AlwaysBody, BulkAlwaysBody, BulkAllToAllBody, Cancel, SaveFailed, T4, AsksHere, T5, T5Empty, OpenLog,
        PromptTitle, PromptKind, PromptCountdown, Allow, Decline,
        PowerTitle, PowerCountdown, PowerCancel, C1, C1Empty, C1NoAccount, C1NoAccountChannel, C2,Send, Waiting, WaitingGd, SendTitle,
        SendTitleNamed, SendClassLeavesMachine, SendClassDevicePower, SendClassRunsCode, SendRestartAfterSignIn,
        C3, C3Empty,
        ViewControl, ViewThis,
        GSound, GScreen, GPower, GFind, GBroadcasts, GShares, GSchedule, GTerminal,
        More, NotAllowedThere, ConnectedTo,
        MyDevices, MyDevicesAdd, MyDevicesOpenFiles, MyDevicesControl, MyDevicesRemove,
        MyDevicesEmpty, MyDevicesUpgradeOffer, MyDevicesUpdateDevice, MyDevicesServerUpdate, MyDevicesLog, MyDevicesUnlinked,
        AccessMode, AccessModePersonal, AccessModeStrict, AccessModeNote,
        LinkScreen, LinkOptInNote, LinkQr, LinkFileSave, LinkFileOpen, LinkSasPrompt, LinkSasCode, LinkConfirm,
        LinkAddMine, LinkJoinMine, LinkStepAddOpen, LinkStepAddQr, LinkStepAddFile,
        LinkStepJoinOpen, LinkStepJoinQr, LinkStepJoinFile, LinkStepNext, LinkStepBack,
        LinkQrShow, LinkQrScan, LinkCodeField,
        LinkWayFirst, LinkWaySecond, LinkFileCarry, LinkDone, LinkDoneName, LinkDoneOthers,
        NoticeDeviceAdded, NoticeDevicesAdded, NoticeDeviceAddedRemove, NoticeDevicesAddedShow, NoticeSamePcJoined, NoticeSamePcUndo,
        OfferedScreen, OfferedList, OfferedAddDrive, OfferedAddFolder, OfferedRename, OfferedReadOnly,
        OfferedRemove, OfferedAddAllDrives, OfferedShowAllDrives, OfferedShowAllStorages, OfferedNewDriveOffer,
        OfferedEmpty, OfferedCloudMark, OfferedCloudNote, OfferedCloudAllow,
        MyDevicesRelinkNote, MyDevicesRelink,
        MyDevicesRemoveTitle, MyDevicesRemoveBody, MyDevicesRemovedDone,
        MyDevicesAccountMismatchNote, MyDevicesUseHereToo,
        MyDevicesDuplicates, MyDevicesCleanOld, MyDevicesCleanOldTitle, MyDevicesCleanOldBody, MyDevicesCleanOldDone}).AsReadOnly()

    ''' <summary>All 75 personal access mode keys in the order of PERSONAL-ACCESS-WORDS.md (WINDOW.md 0.29, 0.35, 0.36, 0.37, 0.40, 0.42) plus product-local keys.</summary>
    Public Shared ReadOnly PersonalAccessKeys As IReadOnlyList(Of String) = New List(Of String)({
        MyDevices, MyDevicesAdd, MyDevicesOpenFiles, MyDevicesControl, MyDevicesRemove,
        MyDevicesEmpty, MyDevicesUpgradeOffer, MyDevicesUpdateDevice, MyDevicesServerUpdate, MyDevicesLog, MyDevicesUnlinked,
        AccessMode, AccessModePersonal, AccessModeStrict, AccessModeNote,
        LinkScreen, LinkOptInNote, LinkQr, LinkFileSave, LinkFileOpen, LinkSasPrompt, LinkSasCode, LinkConfirm,
        LinkAddMine, LinkJoinMine, LinkStepAddOpen, LinkStepAddQr, LinkStepAddFile,
        LinkStepJoinOpen, LinkStepJoinQr, LinkStepJoinFile, LinkStepNext, LinkStepBack,
        LinkQrShow, LinkQrScan, LinkCodeField,
        LinkWayFirst, LinkWaySecond, LinkFileCarry, LinkDone, LinkDoneName, LinkDoneOthers,
        NoticeDeviceAdded, NoticeDevicesAdded, NoticeDeviceAddedRemove, NoticeDevicesAddedShow, NoticeSamePcJoined, NoticeSamePcUndo,
        OfferedScreen, OfferedList, OfferedAddDrive, OfferedAddFolder, OfferedRename, OfferedReadOnly,
        OfferedRemove, OfferedAddAllDrives, OfferedShowAllDrives, OfferedShowAllStorages, OfferedNewDriveOffer,
        OfferedEmpty, OfferedCloudMark, OfferedCloudNote, OfferedCloudAllow,
        MyDevicesRelinkNote, MyDevicesRelink,
        MyDevicesRemoveTitle, MyDevicesRemoveBody, MyDevicesRemovedDone,
        MyDevicesAccountMismatchNote, MyDevicesUseHereToo,
        MyDevicesDuplicates, MyDevicesCleanOld, MyDevicesCleanOldTitle, MyDevicesCleanOldBody, MyDevicesCleanOldDone}).AsReadOnly()

    ''' <summary>The word key for a target access mode (REMOTE-CONTROL 0.29 rule 32 P4).</summary>
    Public Shared Function AccessModeKey(mode As RemoteControlAccessMode) As String
        Return If(mode = RemoteControlAccessMode.Personal, AccessModePersonal, AccessModeStrict)
    End Function

    ''' <summary>The fixed non-program intent group keys of C2 (WINDOW.md 0.20 section 4 C2).</summary>
    Public Shared ReadOnly PanelGroupKeys As IReadOnlyList(Of String) = New List(Of String)({
        GSound, GScreen, GPower, GFind, GBroadcasts, GShares, GSchedule, GTerminal}).AsReadOnly()

    ''' <summary>The standardized argument field keys of C2 (WINDOW.md 0.20 section 6).</summary>
    Public Shared ReadOnly FieldNameKeys As IReadOnlyList(Of String) = New List(Of String)({
        "title", "text", "minutes", "seconds", "delay-seconds", "folder", "for", "command"}).AsReadOnly()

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

    ''' <summary>Controller-side class key without "this device" (WINDOW.md 0.17 section 4 C2 and section 6).</summary>
    Public Shared Function SendClassKey(risk As RemoteControlRisk) As String
        Select Case risk
            Case RemoteControlRisk.LeavesMachine : Return SendClassLeavesMachine
            Case RemoteControlRisk.DevicePower : Return SendClassDevicePower
            Case RemoteControlRisk.RunsCode : Return SendClassRunsCode
            Case Else : Return ClassKey(risk)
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

    ''' <summary>The key of the T1 state line, accounting for Google Drive carrier support (WINDOW.md 0.18).</summary>
    Public Shared Function StateKey(state As ExternalControlState, supportsDrive As Boolean) As String
        If supportsDrive Then
            Select Case state
                Case ExternalControlState.NoServer : Return StateNoChannel
                Case ExternalControlState.Offline : Return StateOfflineChannel
            End Select
        End If
        Return StateKey(state)
    End Function

    ''' <summary>The key of the empty T3 controller list line (WINDOW.md 0.18).</summary>
    Public Shared Function T3EmptyKey(supportsDrive As Boolean) As String
        Return If(supportsDrive, T3EmptyChannel, T3Empty)
    End Function

    ''' <summary>The key of the C1 line of a controller with no exchange account in use (WINDOW.md 0.27 section 4).</summary>
    Public Shared Function C1NoAccountKey(supportsDrive As Boolean) As String
        Return If(supportsDrive, C1NoAccountChannel, C1NoAccount)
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

''' <summary>FMSWIN-0778 (REMOTE-CONTROL 0.21, WINDOW.md 0.21 section 3): stable element AutomationIds shared by both
''' Windows programs. Pure, deterministic, carrying no device name, account, address or translated text.</summary>
Public NotInheritable Class ExternalControlElementIds

    Private Sub New()
    End Sub

    ''' <summary>The state line under the view switch (WINDOW.md 0.27 section 3).</summary>
    Public Const ViewState As String = "view-state"

    ''' <summary>The action `open-exchange` when it stands in C1 (WINDOW.md 0.27 section 3).</summary>
    Public Const C1OpenExchange As String = "c1-open-exchange"

    ''' <summary>A class heading of section T4 (WINDOW.md 0.27 section 3).</summary>
    Public Shared Function AcceptedClass(risk As RemoteControlRisk) As String
        Return "accepted-class." & RemoteControlRisks.Token(risk)
    End Function

    ' WINDOW.md 0.29 section 3 stable element ids (personal access mode, My devices, link screen, notices, P10a offered folders).
    Public Const MyDevices As String = "my-devices"
    Public Const MyDevicesAdd As String = "my-devices-add"
    Public Const MyDevicesEmpty As String = "my-devices-empty"
    Public Const MyDevicesUpgradeOffer As String = "my-devices-upgrade-offer"
    Public Const MyDevicesUpdateDevice As String = "my-devices-update-device"
    Public Const MyDevicesServerUpdate As String = "my-devices-server-update"
    Public Const MyDevicesLog As String = "my-devices-log"
    Public Const MyDevicesRemove As String = "my-devices-remove"
    Public Const MyDevicesUnlinked As String = "my-devices-unlinked"
    Public Const MyDevicesRelinkNote As String = "my-devices-relink-note"
    Public Const MyDevicesRelink As String = "my-devices-relink"
    Public Const MyDevicesAccountMismatchNote As String = "my-devices-account-mismatch-note"
    Public Const MyDevicesUseHereToo As String = "my-devices-use-here-too"
    Public Const MyDevicesRemoveTitle As String = "my-devices-remove-title"
    Public Const MyDevicesRemoveBody As String = "my-devices-remove-body"
    Public Const MyDevicesRemovedDone As String = "my-devices-removed-done"
    Public Const MyDevicesDuplicates As String = "my-devices-duplicates"
    Public Const MyDevicesCleanOld As String = "my-devices-clean-old"
    Public Const MyDevicesCleanOldTitle As String = "my-devices-clean-old-title"
    Public Const MyDevicesCleanOldBody As String = "my-devices-clean-old-body"
    Public Const MyDevicesCleanOldDone As String = "my-devices-clean-old-done"

    ''' <summary>A computer group of "My devices", counted from 1 (WINDOW.md 0.35).</summary>
    Public Shared Function MyDevicesComputer(n As Integer) As String
        Return "my-devices-group." & n.ToString(Globalization.CultureInfo.InvariantCulture)
    End Function

    Public Const AccessMode As String = "access-mode"
    Public Const AccessModePersonal As String = "access-mode.personal"
    Public Const AccessModeStrict As String = "access-mode.strict"
    Public Const AccessModeNote As String = "access-mode-note"

    Public Const LinkScreen As String = "link-screen"
    Public Const LinkAddMine As String = "link-add-mine"
    Public Const LinkJoinMine As String = "link-join-mine"
    Public Const LinkStepAddOpen As String = "link-step-add-open"
    Public Const LinkStepAddQr As String = "link-step-add-qr"
    Public Const LinkStepAddFile As String = "link-step-add-file"
    Public Const LinkStepJoinOpen As String = "link-step-join-open"
    Public Const LinkStepJoinQr As String = "link-step-join-qr"
    Public Const LinkStepJoinFile As String = "link-step-join-file"
    Public Const LinkStepNext As String = "link-step-next"
    Public Const LinkStepBack As String = "link-step-back"
    Public Const LinkQrShow As String = "link-qr-show"
    Public Const LinkQrScan As String = "link-qr-scan"
    Public Const LinkCodeField As String = "link-code-field"
    Public Const LinkOptInNote As String = "link-opt-in-note"
    Public Const LinkQr As String = "link-qr"
    Public Const LinkFileSave As String = "link-file-save"
    Public Const LinkFileOpen As String = "link-file-open"
    Public Const LinkSasPrompt As String = "link-sas-prompt"
    Public Const LinkSasCode As String = "link-sas-code"
    Public Const LinkConfirm As String = "link-confirm"

    Public Const NoticeDeviceAdded As String = "notice-device-added"
    Public Const NoticeDevicesAdded As String = "notice-devices-added"
    Public Const NoticeDeviceAddedRemove As String = "notice-device-added-remove"
    Public Const NoticeDevicesAddedShow As String = "notice-devices-added-show"
    Public Const NoticeSamePcJoined As String = "notice-same-pc-joined"
    Public Const NoticeSamePcUndo As String = "notice-same-pc-undo"

    Public Const OfferedScreen As String = "offered-screen"
    Public Const OfferedList As String = "offered-list"
    Public Const OfferedAddDrive As String = "offered-add-drive"
    Public Const OfferedAddFolder As String = "offered-add-folder"
    Public Const OfferedAddAllDrives As String = "offered-add-all-drives"
    Public Const OfferedShowAllDrives As String = "offered-show-all-drives"
    Public Const OfferedShowAllStorages As String = "offered-show-all-storages"
    Public Const OfferedNewDriveOffer As String = "offered-new-drive-offer"
    Public Const OfferedEmpty As String = "offered-empty"

    Public Shared Function OfferedEntryCloud(oneBasedIndex As Integer) As String
        Return OfferedEntry(oneBasedIndex) & ".cloud"
    End Function

    Public Shared Function OfferedEntryCloudNote(oneBasedIndex As Integer) As String
        Return OfferedEntry(oneBasedIndex) & ".cloud-note"
    End Function

    Public Shared Function OfferedEntryCloudAllow(oneBasedIndex As Integer) As String
        Return OfferedEntry(oneBasedIndex) & ".cloud-allow"
    End Function

    Public Shared Function MyDevice(oneBasedIndex As Integer) As String
        Return "my-device." & oneBasedIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)
    End Function

    Public Shared Function MyDeviceOpenFiles(oneBasedIndex As Integer) As String
        Return MyDevice(oneBasedIndex) & ".open-files"
    End Function

    Public Shared Function MyDeviceControl(oneBasedIndex As Integer) As String
        Return MyDevice(oneBasedIndex) & ".control"
    End Function

    Public Shared Function MyDeviceRemove(oneBasedIndex As Integer) As String
        Return MyDevice(oneBasedIndex) & ".remove"
    End Function

    Public Shared Function OfferedEntry(oneBasedIndex As Integer) As String
        Return "offered-entry." & oneBasedIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)
    End Function

    Public Shared Function OfferedEntryReadOnly(oneBasedIndex As Integer) As String
        Return OfferedEntry(oneBasedIndex) & ".read-only"
    End Function

    Public Shared Function OfferedEntryRename(oneBasedIndex As Integer) As String
        Return OfferedEntry(oneBasedIndex) & ".rename"
    End Function

    Public Shared Function OfferedEntryRemove(oneBasedIndex As Integer) As String
        Return OfferedEntry(oneBasedIndex) & ".remove"
    End Function

    Public Shared Function VerbSlug(verbName As String) As String
        If String.IsNullOrWhiteSpace(verbName) Then Return String.Empty
        Return verbName.Trim().Replace(" "c, "-"c)
    End Function

    Public Shared Function Device(oneBasedIndex As Integer) As String
        Return "device." & oneBasedIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)
    End Function

    Public Shared Function Row(rowIdOrVerb As String) As String
        Return "row." & VerbSlug(rowIdOrVerb)
    End Function

    Public Shared Function CellPrefix(rowIdOrVerb As String) As String
        Return "cell." & VerbSlug(rowIdOrVerb)
    End Function

    Public Shared Function ClassCellPrefix(classKey As String) As String
        Return "cell." & If(classKey, String.Empty)
    End Function

    Public Shared Function Cell(rowIdOrVerb As String, columnId As String) As String
        Return CellPrefix(rowIdOrVerb) & "." & If(columnId, String.Empty)
    End Function

    Public Shared Function ClassCell(classKey As String, columnId As String) As String
        Return ClassCellPrefix(classKey) & "." & If(columnId, String.Empty)
    End Function

    Public Shared Function DoCommand(verbName As String) As String
        Return "do." & VerbSlug(verbName)
    End Function

    Public Shared Function DoCommandValue(verbName As String, valueToken As String) As String
        Return "do." & VerbSlug(verbName) & "." & If(valueToken, String.Empty)
    End Function

    Public Shared Function DoCommandRow(verbName As String, oneBasedIndex As Integer) As String
        Return "do." & VerbSlug(verbName) & "." & oneBasedIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)
    End Function

    Public Shared Function Arg(verbName As String, argName As String) As String
        Return "arg." & VerbSlug(verbName) & "." & If(argName, String.Empty)
    End Function

    Public Shared Function Answer(verbName As String) As String
        Return "answer." & VerbSlug(verbName)
    End Function

End Class
#End If
