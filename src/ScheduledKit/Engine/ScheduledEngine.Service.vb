Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Linq
Imports System.Text.Json.Nodes
Imports System.Threading.Tasks

' FMSWIN-0953 (phase P1 of FMSWIN-0930): the service host in the engine, SCHEDULED-OPERATIONS 0.2 group J rules 33-37 and the
' design's hand-over S1-S5 (CYRFLP-0259 section 7). A program in the session stays out of the election while the named
' service runs (S1); a service asks a session host to yield (S2, S4) and never yields (S5); a session host hands over after
' its running run ends (S3); a service follows its program's switch (rule 36) and its origin (rule 37).
Partial Friend NotInheritable Class ScheduledEngine
    ''' <summary>S1 (b) and (c): how long a service that just started, or that this program just yielded to, keeps a
    ''' program in the session out of the election.</summary>
    Friend Shared ReadOnly ServiceGrace As TimeSpan = TimeSpan.FromSeconds(60)
    ''' <summary>S4: after a <c>yield</c> the service tries the open every second for this long, then at the pace of rule 15.</summary>
    Friend Shared ReadOnly YieldFastWindow As TimeSpan = TimeSpan.FromMinutes(10)
    Friend Shared ReadOnly YieldFastRetry As TimeSpan = TimeSpan.FromSeconds(1)
    ''' <summary>Rule 37: the origin check runs at start and every 24 hours.</summary>
    Friend Shared ReadOnly OriginCheckInterval As TimeSpan = TimeSpan.FromHours(24)
    Friend Const YieldVerb As String = "yield"
    Friend Const YieldedNote As String = "yielded"

    Private hostModeValue As ScheduledHostMode = ScheduledHostMode.App
    ''' <summary>Leaving hosting by rule 16: nothing is armed or started, the running run ends, then host.json closes.</summary>
    Private leaving As Boolean
    Private leaveNote As String = ""
    ''' <summary>Takes no part in the election any more: a stopped service (rules 36, 37) or an orderly stop.</summary>
    Private retired As Boolean
    Private stopReasonValue As ScheduledServiceStopReason = ScheduledServiceStopReason.None
    Private stopSignalPending As Boolean
    Private lastYieldAt As DateTime?
    Private yieldSentToPid As Integer?
    Private yieldFastUntil As DateTime?
    Private observedServicePid As Integer = -1
    Private observedServiceSince As DateTime
    Private serviceHostProductValue As String = ""
    Private lastOriginCheck As DateTime?

    ''' <summary>The system's service-state query of S1; tests supply a fake.</summary>
    Friend Property ServiceStates As IScheduledServiceStateQuery = ScheduledServiceStateQuery.Instance

    ''' <summary>Rule 36: whether the program's own scheduled-operations switch is on, read as the person.</summary>
    Friend Property ComponentOn As Func(Of Boolean) = Function() ScheduledKitHost.Current.FeatureOffered("scheduled")

    Friend Property FixedVolume As Func(Of String, Boolean) = AddressOf ScheduledServiceConditions.IsFixed

    Private Function ServiceCapabilities() As String()
        Dim helper As String = services.LocateFileDo.Invoke()
        Dim host As IScheduledKitHost = ScheduledKitHost.Current
        Dim fill As Boolean = helper.Length > 0 AndAlso host.FeatureOffered("fill")
        Dim backup As Boolean = helper.Length > 0 AndAlso host.FeatureOffered("backup")
        Dim generations As Boolean = backup AndAlso services.FileDoHasBackupGenerations.Invoke(helper)
        Dim dated As Boolean = backup AndAlso services.FileDoHasBackupDatedRetention.Invoke(helper)
        Return ScheduledServiceConditions.Capabilities(fill, generations, dated, False)
    End Function

    Private Function ServiceLetter(op As ScheduledOperation) As String
        If hostModeValue <> ScheduledHostMode.Service AndAlso (IsHosting OrElse election.HostKind <> "service") Then Return ""
        Return ScheduledServiceConditions.UnreachableLetter(op, FixedVolume)
    End Function

    Private Function ServiceHolds(op As ScheduledOperation) As Boolean
        If hostModeValue <> ScheduledHostMode.Service Then Return False
        If ServiceLetter(op).Length > 0 OrElse Not ScheduledServiceConditions.Supports(op, election.OfferedCapabilities) Then Return True
        If op.Action <> ScheduledAction.FillFreeSpace AndAlso op.Action <> ScheduledAction.Backup Then Return False
        Dim helper As String = services.LocateFileDo.Invoke()
        If helper.Length = 0 Then Return True
        If op.Action = ScheduledAction.Backup Then
            If op.BackupSkipLinks AndAlso Not services.FileDoHasBackupSkipLinks.Invoke(helper) Then Return True
            Dim hasExcludes As Boolean = Not String.IsNullOrEmpty(op.BackupExcludeDirs) OrElse Not String.IsNullOrEmpty(op.BackupExcludeFiles)
            If hasExcludes AndAlso Not services.FileDoHasBackupExcludes.Invoke(helper) Then Return True
        End If
        Return False
    End Function

    ''' <summary>Rule 37: whether the program that registered the service still exists.</summary>
    Friend Property OriginPresent As Func(Of ScheduledServiceRecord, Boolean) =
        Function(record As ScheduledServiceRecord) ScheduledServiceRecord.OriginPresent(record, ScheduledElection.Product)

    ''' <summary>A service-mode engine found that its service should stop (rules 36, 37); see <see cref="ServiceStopReason"/>.
    ''' Raised once, outside the engine's lock.</summary>
    Friend Event ServiceStopRequested As EventHandler

    ''' <summary>App (a program in the session, the default) or service. Set before <see cref="Start"/>.</summary>
    Friend Property HostMode As ScheduledHostMode
        Get
            SyncLock gate
                Return hostModeValue
            End SyncLock
        End Get
        Set(value As ScheduledHostMode)
            SyncLock gate
                If started Then Throw New InvalidOperationException("The host mode is set before the engine starts.")
                hostModeValue = value
                election.Kind = If(value = ScheduledHostMode.Service, "service", "app")
            End SyncLock
        End Set
    End Property

    ''' <summary>S1: the product whose service runs the list while this program stays out of the election; empty otherwise.</summary>
    Friend ReadOnly Property ServiceHostProduct As String
        Get
            SyncLock gate
                Return serviceHostProductValue
            End SyncLock
        End Get
    End Property

    ''' <summary>Rules 36 and 37: why the service should stop, or None.</summary>
    Friend ReadOnly Property ServiceStopReason As ScheduledServiceStopReason
        Get
            SyncLock gate
                Return stopReasonValue
            End SyncLock
        End Get
    End Property

    ''' <summary>True while the host leaves by rule 16 (a yield, a stop) and waits for its running run to end.</summary>
    Friend ReadOnly Property IsLeaving As Boolean
        Get
            SyncLock gate
                Return leaving
            End SyncLock
        End Get
    End Property

    ''' <summary>The pause before the next try of the open: rule 15, or one second inside the S4 window.</summary>
    Friend ReadOnly Property ElectionRetryDelay As TimeSpan
        Get
            SyncLock gate
                Return ElectionRetryDelayLocked()
            End SyncLock
        End Get
    End Property

    Private Function ElectionRetryDelayLocked() As TimeSpan
        If hostModeValue = ScheduledHostMode.Service AndAlso yieldFastUntil.HasValue AndAlso
           services.Clock.Invoke() < yieldFastUntil.Value Then Return YieldFastRetry
        Return TimeSpan.FromMilliseconds(5000 + Random.Shared.Next(1001))
    End Function

    ''' <summary>Rule 37 (and rule 16): the orderly stop a service calls on stop and pre-shutdown. Nothing new is armed or
    ''' started and the election is not tried again; a running run may end within <paramref name="grace"/>, then whatever
    ''' still runs is cancelled; the journals are written synchronously, and host.json is closed last.</summary>
    Friend Async Function StopOrderlyAsync(grace As TimeSpan) As Task
        SyncLock gate
            If disposed Then Return
            retired = True
            retryTimer?.Dispose()
            retryTimer = Nothing
            If IsHosting Then
                BeginLeaveLocked("")
                FinishLeaveIfIdleLocked()
            End If
        End SyncLock
        RaiseChanged()
        If grace > TimeSpan.Zero Then
            Await Task.WhenAny(WhenIdleAsync(), Task.Delay(grace)).ConfigureAwait(False)
        End If
        Dispose()
    End Function

    ' --- leaving hosting (rule 16, S3) ----------------------------------------------------------------

    Private Sub BeginLeaveLocked(note As String)
        If leaving OrElse Not IsHosting Then Return
        leaving = True
        leaveNote = If(note, "")
        ' The catch-up task watches the generation: it starts nothing more.
        pauseGeneration += 1
        catchUpRevisions.Clear()
        For Each id As String In armed.Keys.ToArray()
            Disarm(id)
        Next
    End Sub

    ''' <summary>Closes host.json once nothing runs or waits: journals the leave note first (the journals are the host's),
    ''' then gives the open up (rule 16: host.json last).</summary>
    Private Sub FinishLeaveIfIdleLocked()
        If Not leaving Then Return
        If inLane.Count <> 0 OrElse runningRequests.Count <> 0 Then Return
        Dim now As DateTime = services.Clock.Invoke()
        Dim wasHosting As Boolean = IsHosting
        If wasHosting AndAlso leaveNote.Length > 0 AndAlso Not store.LayoutTooNew Then
            journalLog.Append(New JournalEntry With {.Timestamp = now, .Kind = "note", .Code = leaveNote})
        End If
        If String.Equals(leaveNote, YieldedNote, StringComparison.Ordinal) Then lastYieldAt = now
        election.Dispose()
        leaving = False
        leaveNote = ""
        If wasHosting Then
            AppFileLogger.WriteLine("Scheduled operations: left hosting the list")
            RaiseEvent HostingChanged(Me, EventArgs.Empty)
        End If
        If Not retired AndAlso Not disposed Then ArmRetryLocked()
    End Sub

    ' --- a program in the session (rule 33, S1) -------------------------------------------------------

    ''' <summary>S1: true while a program in the session makes no try of the open because the named service runs the list.</summary>
    Private Function StaysOutForServiceLocked(now As DateTime) As Boolean
        Dim record As ScheduledServiceRecord = ScheduledServiceRecord.TryRead(store.FolderPath)
        If record Is Nothing OrElse Not record.NamesService Then
            observedServicePid = -1
            serviceHostProductValue = ""
            Return False
        End If
        Dim status As ScheduledServiceStatus
        Try
            status = ServiceStates.Query(record.ServiceName)
        Catch ex As Exception When TypeOf ex Is ComponentModel.Win32Exception OrElse TypeOf ex Is DllNotFoundException OrElse
                                   TypeOf ex Is EntryPointNotFoundException
            status = New ScheduledServiceStatus With {.State = ScheduledServiceRunState.Gone}
        End Try
        If Not status.IsActive Then
            observedServicePid = -1
            serviceHostProductValue = ""
            Return False
        End If
        If status.ProcessId <> observedServicePid Then
            observedServicePid = status.ProcessId
            observedServiceSince = If(status.StartedAt, now)
        End If
        election.ReadNotice()
        Dim hostsIt As Boolean = status.ProcessId > 0 AndAlso
            String.Equals(election.HostKind, "service", StringComparison.Ordinal) AndAlso election.HostPid = status.ProcessId
        Dim justStarted As Boolean = now - observedServiceSince < ServiceGrace
        Dim justYielded As Boolean = lastYieldAt.HasValue AndAlso now - lastYieldAt.Value < ServiceGrace
        If hostsIt OrElse justStarted OrElse justYielded Then
            serviceHostProductValue = If(record.Product.Length > 0, record.Product, election.HostProduct)
            If serviceHostProductValue.Length = 0 Then serviceHostProductValue = ScheduledElection.Product
            Return True
        End If
        serviceHostProductValue = ""
        Return False
    End Function

    ' --- a service (rules 34, 36, 37; S2, S4, S5) -------------------------------------------------------

    ''' <summary>S2: after a failed open, one <c>yield</c> to a session host of kind app; another only for another pid.
    ''' A failure that is not a sharing violation, a holder of kind service and an unreadable notice send nothing.</summary>
    Private Sub AskHostToYieldLocked(now As DateTime)
        If hostModeValue <> ScheduledHostMode.Service OrElse retired Then Return
        If Not election.LastOpenWasHeld OrElse election.Unavailable Then Return
        If Not String.Equals(election.HostKind, "app", StringComparison.Ordinal) Then Return
        If yieldSentToPid.HasValue AndAlso yieldSentToPid.Value = election.HostPid Then Return
        If WriteYieldRequestLocked(now) Then
            yieldSentToPid = election.HostPid
            yieldFastUntil = now + YieldFastWindow
        End If
    End Sub

    Private Function WriteYieldRequestLocked(now As DateTime) As Boolean
        Try
            Dim folder As String = Path.Combine(store.FolderPath, "requests")
            Directory.CreateDirectory(folder)
            If Directory.EnumerateFiles(folder, "*.json").Take(100).Count() >= 100 Then Return False
            Dim file As String = Path.Combine(folder, Guid.NewGuid().ToString("N") & ".json")
            Dim request As New JsonObject From {
                {"version", 1}, {"verb", YieldVerb},
                {"requestedAt", ScheduledJson.FormatTime(now)}, {"requestedBy", ScheduledElection.Product}}
            ScheduledStoreFiles.ReplaceText(file, ScheduledStoreFiles.ToText(request))
            AppFileLogger.WriteLine("Scheduled operations: asked the program in the session to hand the list over")
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppFileLogger.LogException("Scheduled operations: writing a yield request", ex)
            Return False
        End Try
    End Function

    ''' <summary>Rules 36 and 37, at start and at every poll of rule 17: the switch each time, the origin at start and every
    ''' 24 hours. Either one failing retires the service.</summary>
    Private Sub ServiceChecksLocked(now As DateTime)
        If hostModeValue <> ScheduledHostMode.Service OrElse retired OrElse disposed Then Return
        If Not ComponentOn.Invoke() Then
            RetireLocked(ScheduledServiceStopReason.ComponentOff)
            Return
        End If
        If lastOriginCheck.HasValue AndAlso now >= lastOriginCheck.Value AndAlso now - lastOriginCheck.Value < OriginCheckInterval Then Return
        lastOriginCheck = now
        If Not OriginPresent.Invoke(ScheduledServiceRecord.TryRead(store.FolderPath)) Then
            RetireLocked(ScheduledServiceStopReason.OriginGone)
        End If
    End Sub

    Private Sub RetireLocked(reason As ScheduledServiceStopReason)
        If retired Then Return
        retired = True
        stopReasonValue = reason
        stopSignalPending = True
        retryTimer?.Dispose()
        retryTimer = Nothing
        AppFileLogger.WriteLine(If(reason = ScheduledServiceStopReason.OriginGone,
            "Scheduled operations: the program that registered this service is gone; the service stops",
            "Scheduled operations: the program's scheduled operations are off; the service stops"))
        If IsHosting Then
            BeginLeaveLocked("")
            FinishLeaveIfIdleLocked()
        End If
    End Sub

    Private Sub RaiseServiceStopIfPending()
        Dim raise As Boolean
        SyncLock gate
            raise = stopSignalPending
            stopSignalPending = False
        End SyncLock
        If raise Then RaiseEvent ServiceStopRequested(Me, EventArgs.Empty)
    End Sub
End Class
