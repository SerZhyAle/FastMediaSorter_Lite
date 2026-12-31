Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq

''' <summary>Who owns the Share Manager's single-instance mutex after a launch tried to take it.</summary>
Friend Enum InstanceRole
    ''' <summary>This process acquired the mutex: it may build the tray icon and own the worker.</summary>
    Primary = 0
    ''' <summary>Another instance owns it (or may - see <see cref="InstanceOwnership.Decide"/>).
    ''' Forward the request and exit; never start a second manager.</summary>
    Existing = 1
    ''' <summary>The mutex could not be examined for an unexpected reason. Neither a primary
    ''' (a second tray icon over one worker pipe) nor a silent exit: log it and say so.</summary>
    Unavailable = 2
End Enum

Friend Module InstanceOwnership

    ''' <summary>
    ''' The decision, as a function of what the mutex call did. Access denied is evidence that
    ''' an instance owned by a higher-integrity token exists - its default DACL excludes the same
    ''' user's ordinary token - so it means <see cref="InstanceRole.Existing"/>, never "first".
    ''' Any other failure is NOT "first" either (the old catch-all claimed ownership and produced
    ''' a second tray icon and two managers racing over one pipe, silently).
    ''' </summary>
    Friend Function Decide(createdNew As Boolean, failure As Exception) As InstanceRole
        If failure Is Nothing Then Return If(createdNew, InstanceRole.Primary, InstanceRole.Existing)
        If TypeOf failure Is UnauthorizedAccessException Then Return InstanceRole.Existing
        Return InstanceRole.Unavailable
    End Function

    ''' <summary>True when the failure should be written to the log (everything except the
    ''' ordinary "another instance exists" answers).</summary>
    Friend Function IsUnexpected(failure As Exception) As Boolean
        Return failure IsNot Nothing AndAlso Not TypeOf failure Is UnauthorizedAccessException
    End Function

End Module

Friend Enum CompanionCommandKind
    Invalid = 0
    ShowWindow = 1
    PlainStart = 2
    ShareFolder = 3
    Broadcast = 4
    ''' <summary>Spec 215: the viewer's wizard asks for the guided add-resource flow (214). An intent, never a path -
    ''' it carries nothing to share, so no consent queue and no staging are involved.</summary>
    AddResource = 5
    ''' <summary>Ticket 222 (7.4): the viewer's one launcher entry - open the Scheduled file operations page, with a
    ''' folder as the source of a new operation. A folder here is only ever the PRE-FILLED source of an editor the
    ''' user must save; nothing is staged, shared or scheduled by receiving it.</summary>
    Schedule = 6
    ''' <summary>Spec 227: scan QR code with camera intent from viewer.</summary>
    AddResourceCamera = 7
    ''' <summary>Spec 230: "send the clipboard to the server" - a desktop shortcut (or a second launch) asking the running
    ''' manager to act. An intent with no path in it; nothing is read until the manager runs it.</summary>
    ClipboardSend = 8
    ''' <summary>Spec 230: "get the clipboard from the server" - the mirror intent.</summary>
    ClipboardGet = 9
    ''' <summary>FMSWIN-0521: open the Media Exchange Server window (W3) in the Share Manager.</summary>
    ExchangeServer = 10
    ''' <summary>FMSWIN-0518: open the Scheduled file operations editor pre-filled with a Backup operation for the folder.</summary>
    ScheduleBackup = 11
    ''' <summary>FMSWIN-1507: silent notify after viewer joins or bootstraps a circle.</summary>
    CircleNotify = 12
    ''' <summary>FMSWIN-1507: explicit user-triggered safe switch of Share Manager to the viewer's circle account.</summary>
    CircleSwitch = 13
    ''' <summary>FMSWIN-1539: silent request asking Share Manager to open this computer's drives after linking.</summary>
    CircleOpenDrives = 14
    ''' <summary>FMSWIN-1539: silent notice that the user chose "Not now" for own drives after linking.</summary>
    CircleDeclineDrives = 15
    ''' <summary>FMSWIN-1540: silent sign-out request forwarded from viewer on the same PC.</summary>
    CircleSignOut = 16
End Enum

''' <summary>What a WM_COPYDATA payload asks of the Share Manager, parsed strictly.</summary>
Friend NotInheritable Class CompanionCommand
    Public Const BroadcastCommandPrefix As String = "::fms-broadcast::"
    ''' <summary>"::fms-schedule::" plus a folder (or nothing: just the page). Frozen once it ships.</summary>
    Public Const ScheduleCommandPrefix As String = "::fms-schedule::"
    ''' <summary>FMSWIN-0518: "::fms-schedule-backup::" plus a folder opens the Scheduled editor pre-filled as Backup.</summary>
    Public Const ScheduleBackupCommandPrefix As String = "::fms-schedule-backup::"
    ''' <summary>FMSWIN-0521: "::fms-exchange::" opens the Media Exchange Server window (W3).</summary>
    Public Const ExchangeCommand As String = "::fms-exchange::"
    ''' <summary>FMSWIN-1140: "::fms-viewer-share::" plus a folder marks a share request originating from our own viewer.</summary>
    Public Const ViewerShareCommandPrefix As String = "::fms-viewer-share::"
    ''' <summary>FMSWIN-1507: "::fms-circle-notify::" silently informs Share Manager that the viewer joined/bootstrapped a circle.</summary>
    Public Const CircleNotifyCommand As String = "::fms-circle-notify::"
    ''' <summary>FMSWIN-1507: "::fms-circle-switch::" explicitly asks Share Manager to switch to the viewer's circle account.</summary>
    Public Const CircleSwitchCommand As String = "::fms-circle-switch::"
    ''' <summary>FMSWIN-1539: "::fms-circle-open-drives::" silently asks Share Manager to open this computer's drives.</summary>
    Public Const CircleOpenDrivesCommand As String = "::fms-circle-open-drives::"
    ''' <summary>FMSWIN-1539: "::fms-circle-decline-drives::" silently records that the user declined opening own drives.</summary>
    Public Const CircleDeclineDrivesCommand As String = "::fms-circle-decline-drives::"
    ''' <summary>FMSWIN-1540: "::fms-circle-sign-out::" silently asks Share Manager to sign out on this PC.</summary>
    Public Const CircleSignOutCommand As String = "::fms-circle-sign-out::"

    Friend ReadOnly Property Kind As CompanionCommandKind
    ''' <summary>The canonical folder or target path (fully qualified, no trailing separator) for ShareFolder / Broadcast.</summary>
    Friend ReadOnly Property TargetPath As String
    ''' <summary>True when a <see cref="CompanionCommandKind.ShareFolder"/> request carried <see cref="ViewerShareCommandPrefix"/>.</summary>
    Friend ReadOnly Property FromViewer As Boolean
    ''' <summary>The canonical folder (fully qualified, no trailing separator) for ShareFolder.</summary>
    Friend ReadOnly Property Folder As String
        Get
            Return TargetPath
        End Get
    End Property

    Private Sub New(kind As CompanionCommandKind, targetPath As String, Optional fromViewer As Boolean = False)
        Me.Kind = kind
        Me.TargetPath = targetPath
        Me.FromViewer = fromViewer
    End Sub

    Friend Shared ReadOnly Invalid As New CompanionCommand(CompanionCommandKind.Invalid, "")

    ''' <summary>
    ''' The sentinels are exact; anything else must be a valid folder or broadcast path: a fully qualified drive or
    ''' UNC path, no device namespace, no wildcard or reserved characters, no ".." segment. The
    ''' path need not exist here - that check can block on a dead share, so the consent step
    ''' makes it off the UI thread.
    ''' </summary>
    Friend Shared Function Parse(payload As String) As CompanionCommand
        If String.IsNullOrWhiteSpace(payload) Then Return Invalid
        If String.Equals(payload, Program.ShowWindowCommand, StringComparison.Ordinal) Then
            Return New CompanionCommand(CompanionCommandKind.ShowWindow, "")
        End If
        If String.Equals(payload, Program.PlainStartCommand, StringComparison.Ordinal) Then
            Return New CompanionCommand(CompanionCommandKind.PlainStart, "")
        End If
        If String.Equals(payload, Program.AddResourceCommand, StringComparison.Ordinal) Then
            Return New CompanionCommand(CompanionCommandKind.AddResource, "")
        End If
        If String.Equals(payload, Program.AddResourceCameraCommand, StringComparison.Ordinal) Then
            Return New CompanionCommand(CompanionCommandKind.AddResourceCamera, "")
        End If
        If String.Equals(payload, Program.ClipboardSendCommand, StringComparison.Ordinal) Then
            Return New CompanionCommand(CompanionCommandKind.ClipboardSend, "")
        End If
        If String.Equals(payload, Program.ClipboardGetCommand, StringComparison.Ordinal) Then
            Return New CompanionCommand(CompanionCommandKind.ClipboardGet, "")
        End If
        If String.Equals(payload, ExchangeCommand, StringComparison.Ordinal) Then
            Return New CompanionCommand(CompanionCommandKind.ExchangeServer, "")
        End If
        If String.Equals(payload, CircleNotifyCommand, StringComparison.Ordinal) Then
            Return New CompanionCommand(CompanionCommandKind.CircleNotify, "")
        End If
        If String.Equals(payload, CircleSwitchCommand, StringComparison.Ordinal) Then
            Return New CompanionCommand(CompanionCommandKind.CircleSwitch, "")
        End If
        If String.Equals(payload, CircleOpenDrivesCommand, StringComparison.Ordinal) Then
            Return New CompanionCommand(CompanionCommandKind.CircleOpenDrives, "")
        End If
        If String.Equals(payload, CircleDeclineDrivesCommand, StringComparison.Ordinal) Then
            Return New CompanionCommand(CompanionCommandKind.CircleDeclineDrives, "")
        End If
        If String.Equals(payload, CircleSignOutCommand, StringComparison.Ordinal) Then
            Return New CompanionCommand(CompanionCommandKind.CircleSignOut, "")
        End If
        If payload.StartsWith(ScheduleBackupCommandPrefix, StringComparison.Ordinal) Then
            Dim rawFolder As String = payload.Substring(ScheduleBackupCommandPrefix.Length).Trim()
            If rawFolder.Length = 0 Then Return New CompanionCommand(CompanionCommandKind.ScheduleBackup, "")
            Dim canonicalBackup As String = CanonicalFolder(rawFolder)
            If canonicalBackup.Length = 0 Then Return Invalid
            Return New CompanionCommand(CompanionCommandKind.ScheduleBackup, canonicalBackup)
        End If
        If payload.StartsWith(ScheduleCommandPrefix, StringComparison.Ordinal) Then
            Dim rawFolder As String = payload.Substring(ScheduleCommandPrefix.Length).Trim()
            If rawFolder.Length = 0 Then Return New CompanionCommand(CompanionCommandKind.Schedule, "")
            Dim canonicalSchedule As String = CanonicalFolder(rawFolder)
            If canonicalSchedule.Length = 0 Then Return Invalid
            Return New CompanionCommand(CompanionCommandKind.Schedule, canonicalSchedule)
        End If
        If payload.StartsWith(BroadcastCommandPrefix, StringComparison.Ordinal) Then
            Dim rawPath As String = payload.Substring(BroadcastCommandPrefix.Length).Trim()
            Dim canonicalBroadcast As String = CanonicalFolder(rawPath)
            If canonicalBroadcast.Length = 0 Then Return Invalid
            Return New CompanionCommand(CompanionCommandKind.Broadcast, canonicalBroadcast)
        End If
        If payload.StartsWith(ViewerShareCommandPrefix, StringComparison.Ordinal) Then
            Dim rawViewerFolder As String = payload.Substring(ViewerShareCommandPrefix.Length).Trim()
            Dim canonicalViewer As String = CanonicalFolder(rawViewerFolder)
            If canonicalViewer.Length = 0 Then Return Invalid
            Return New CompanionCommand(CompanionCommandKind.ShareFolder, canonicalViewer, fromViewer:=True)
        End If
        Dim canonical As String = CanonicalFolder(payload)
        If canonical.Length = 0 Then Return Invalid
        Return New CompanionCommand(CompanionCommandKind.ShareFolder, canonical)
    End Function

    ''' <summary>The canonical spelling of a folder path, or "" when it is not an acceptable one. The rule lives in the
    ''' scheduled-operations library (FMSWIN-0942), which canonicalizes its own locations with it.</summary>
    Friend Shared Function CanonicalFolder(raw As String) As String
        Return ScheduledPaths.CanonicalFolder(raw)
    End Function

End Class

''' <summary>The generation of the sender, judged from the tag in dwData - NOT its identity.</summary>
Friend Enum SenderGeneration
    ''' <summary>Carries the Share Manager's tag: a build with the tagged protocol.</summary>
    Tagged = 0
    ''' <summary>dwData = 0: a build from before the tag. Its payload may only be PREVIEWED.</summary>
    LegacyUntagged = 1
    ''' <summary>Any other dwData: not ours.</summary>
    Unknown = 2
End Enum

Friend Module ActivationSender

    Friend Function Classify(dwData As IntPtr) As SenderGeneration
        If dwData = New IntPtr(CopyDataTransport.CompanionTag) Then Return SenderGeneration.Tagged
        If dwData = IntPtr.Zero Then Return SenderGeneration.LegacyUntagged
        Return SenderGeneration.Unknown
    End Function

End Module

Friend Enum ProposalVerdict
    ''' <summary>A new proposal is now pending (ack 1).</summary>
    Queued = 0
    ''' <summary>The same folder is already pending, or was refused/cancelled inside the retry
    ''' window: acknowledged, not scheduled again (ack 1).</summary>
    Duplicate = 1
    ''' <summary>The folder is already in the share list: acknowledged, shown, nothing broadened (ack 1).</summary>
    AlreadyShared = 2
    ''' <summary>32 proposals are pending: refused (ack 0).</summary>
    Full = 3
End Enum

''' <summary>One queued folder proposal with its origin.</summary>
Friend Structure FolderProposal
    Public ReadOnly Folder As String
    Public ReadOnly FromViewer As Boolean

    Friend Sub New(folder As String, fromViewer As Boolean)
        Me.Folder = If(folder, "")
        Me.FromViewer = fromViewer
    End Sub
End Structure

''' <summary>
''' Folders another process asked this one to share. A request is a PROPOSAL until the user has
''' answered it (108 H01): it is queued, de-duplicated by canonical folder for a retry window on a
''' monotonic clock - a cancelled one included, so a sender whose first send timed out cannot
''' reopen the question - and bounded. Nothing here shares anything.
''' </summary>
Friend NotInheritable Class FolderProposalQueue

    Friend Const MaxPending As Integer = 32
    Friend Const DedupWindowMs As Long = 10000

    Private ReadOnly clock As Func(Of Long)
    Private ReadOnly gate As New Object()
    Private ReadOnly pending As New Queue(Of FolderProposal)()
    Private ReadOnly seen As New Dictionary(Of String, Long)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly outstanding As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    Friend Sub New(clock As Func(Of Long))
        Me.clock = clock
    End Sub

    Friend ReadOnly Property PendingCount As Integer
        Get
            SyncLock gate
                Return pending.Count
            End SyncLock
        End Get
    End Property

    ''' <summary>The requests the person has not answered yet: the queued ones and the one on the screen now (ticket L0319,
    ''' what "exchange status" reports as pendingRequests). <see cref="PendingCount"/> alone would drop the question that is
    ''' open, which is exactly the one a script asks about.</summary>
    Friend ReadOnly Property OutstandingCount As Integer
        Get
            SyncLock gate
                Return outstanding.Count
            End SyncLock
        End Get
    End Property

    Friend Function Offer(canonicalFolder As String, isAlreadyShared As Func(Of String, Boolean),
                          Optional fromViewer As Boolean = False) As ProposalVerdict
        SyncLock gate
            Dim now As Long = clock()
            Dim expired As New List(Of String)()
            For Each entry As KeyValuePair(Of String, Long) In seen
                If now - entry.Value > DedupWindowMs AndAlso Not outstanding.Contains(entry.Key) Then expired.Add(entry.Key)
            Next
            For Each key As String In expired
                seen.Remove(key)
            Next

            If seen.ContainsKey(canonicalFolder) Then Return ProposalVerdict.Duplicate
            If isAlreadyShared IsNot Nothing AndAlso isAlreadyShared(canonicalFolder) Then
                seen(canonicalFolder) = now
                Return ProposalVerdict.AlreadyShared
            End If
            If pending.Count >= MaxPending Then Return ProposalVerdict.Full
            pending.Enqueue(New FolderProposal(canonicalFolder, fromViewer))
            outstanding.Add(canonicalFolder)
            seen(canonicalFolder) = now
            Return ProposalVerdict.Queued
        End SyncLock
    End Function

    ''' <summary>The next pending proposal for the UI to put to the user, or "" when none.</summary>
    Friend Function TakeNext() As String
        Return TakeNextProposal().Folder
    End Function

    ''' <summary>The next pending proposal with its origin, or an empty Folder when none.</summary>
    Friend Function TakeNextProposal() As FolderProposal
        SyncLock gate
            If pending.Count = 0 Then Return New FolderProposal("", False)
            Return pending.Dequeue()
        End SyncLock
    End Function

    ''' <summary>A pending or displayed proposal remains unique however long consent takes.
    ''' Cancellation stays deduplicated for a full retry window after handling finishes.</summary>
    Friend Sub Complete(folder As String)
        SyncLock gate
            outstanding.Remove(folder)
            seen(folder) = clock()
        End SyncLock
    End Sub

End Class

''' <summary>
''' The receiver's whole decision for one WM_COPYDATA, with no window in it: sender generation,
''' bounds, strict decode, command grammar, and the staging of a folder request. Returns the
''' acknowledgement (1 = accepted for handling, 0 = refused, nothing changed). A folder from
''' ANY accepted generation - tagged or the legacy untagged one - is only ever STAGED as a
''' proposal; no path through here shares anything.
''' </summary>
Friend Module ActivationReceiver

    Friend Function Evaluate(dwData As IntPtr, cbData As Integer, lpData As IntPtr,
                             stageFolder As Func(Of CompanionCommand, Boolean),
                             ByRef command As CompanionCommand) As Integer
        command = Nothing
        If ActivationSender.Classify(dwData) = SenderGeneration.Unknown Then
            AppFileLogger.WriteLine("Companion WM_COPYDATA: unknown tag ignored")
            Return 0
        End If

        Dim text As String = Nothing
        Dim refusal As PayloadRefusal
        If Not CopyDataTransport.TryDecode(cbData, lpData, text, refusal) Then
            AppFileLogger.WriteLine("Companion WM_COPYDATA: payload refused (" & refusal.ToString() & ")")
            Return 0
        End If

        Dim parsed As CompanionCommand = CompanionCommand.Parse(text)
        If parsed.Kind = CompanionCommandKind.Invalid Then
            AppFileLogger.WriteLine("Companion WM_COPYDATA: not a command or a folder - refused")
            Return 0
        End If

        If parsed.Kind = CompanionCommandKind.ShareFolder Then
            If stageFolder Is Nothing OrElse Not stageFolder(parsed) Then Return 0
        End If
        command = parsed
        Return 1
    End Function

End Module
