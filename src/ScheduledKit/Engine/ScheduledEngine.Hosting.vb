Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Linq
Imports System.Text.Json
Imports System.Text.Json.Nodes
Imports System.Threading
Imports System.Threading.Tasks

' Shared-store election and propagation (SCHEDULED-OPERATIONS rules 11-20).
Partial Friend NotInheritable Class ScheduledEngine
    Private ReadOnly election As ScheduledElection
    Private ReadOnly storeTimers As IScheduleTimerFactory
    Private pollTimer As IDisposable
    Private retryTimer As IDisposable
    Private pausedValue As Boolean
    Private pauseGeneration As Integer
    Private ReadOnly catchUpRevisions As New Dictionary(Of String, Integer)(StringComparer.Ordinal)
    Private listing As New Dictionary(Of String, (Length As Long, Modified As DateTime))(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly unreadableFileNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly actedRequests As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly runningRequests As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    Friend Event HostingChanged As EventHandler

    Friend ReadOnly Property IsHosting As Boolean
        Get
            SyncLock gate
                Return election.IsHosting
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property HostProduct As String
        Get
            SyncLock gate
                Return election.HostProduct
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property HostUnavailable As Boolean
        Get
            SyncLock gate
                Return election.Unavailable
            End SyncLock
        End Get
    End Property

    ''' <summary>File names of unreadable operation definitions skipped when loading or polling the store.</summary>
    Friend ReadOnly Property UnreadableFiles As IReadOnlyList(Of String)
        Get
            SyncLock gate
                If unreadableFileNames.Count = 0 Then Return Array.Empty(Of String)()
                Dim names As String() = unreadableFileNames.ToArray()
                Array.Sort(names, StringComparer.OrdinalIgnoreCase)
                Return names
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property IsWaitingForHost As Boolean
        Get
            SyncLock gate
                Return started AndAlso Not disposed AndAlso Not retired AndAlso Not election.IsHosting AndAlso
                    Not election.Unavailable AndAlso serviceHostProductValue.Length = 0
            End SyncLock
        End Get
    End Property

    Friend Function UnsupportedByHost() As String()
        SyncLock gate
            If IsHosting OrElse election.Capabilities.Length = 0 Then Return Array.Empty(Of String)()
            Return ops.Values.Where(Function(op) Not HostSupports(op)).Select(Function(op) op.DisplayName()).ToArray()
        End SyncLock
    End Function

    Private Function HostSupports(op As ScheduledOperation) As Boolean
        Return Not op.IsHeld AndAlso op.Halt <> ScheduledHalt.InvalidDefinition AndAlso
            ServiceLetter(op).Length = 0 AndAlso ScheduledServiceConditions.Supports(op, election.Capabilities)
    End Function

    Private Sub LoadStoreLocked()
        listing = ReadListing()
        ops.Clear()
        unreadableFileNames.Clear()
        Dim skipped As New List(Of String)()
        For Each op As ScheduledOperation In store.LoadAll(skipped)
            ops(op.Id) = op
        Next
        For Each name As String In skipped
            unreadableFileNames.Add(name)
        Next
        pausedValue = store.ReadPaused()
    End Sub

    Private Sub TryElectionLocked()
        If disposed OrElse Not started OrElse IsHosting OrElse store.LayoutTooNew OrElse retired Then Return
        ' Dormancy: an absent store folder with no operations is not created just by starting the engine.
        If ops.Count = 0 AndAlso Not Directory.Exists(store.FolderPath) Then Return
        Dim now As DateTime = services.Clock.Invoke()
        ' Rule 33 / S1: a program in the session makes no try while the named service runs the list.
        If hostModeValue = ScheduledHostMode.App AndAlso StaysOutForServiceLocked(now) Then
            ArmRetryLocked()
            Return
        End If
        If hostModeValue = ScheduledHostMode.Service Then election.OfferedCapabilities = ServiceCapabilities()
        If Not election.TryAcquire(now) Then
            ' Rule 34 / S2: a service asks a session host to hand over.
            AskHostToYieldLocked(now)
            ArmRetryLocked()
            Return
        End If
        retryTimer?.Dispose()
        retryTimer = Nothing
        serviceHostProductValue = ""
        yieldSentToPid = Nothing
        yieldFastUntil = Nothing
        Try
            If Not File.Exists(Path.Combine(store.FolderPath, ScheduledStoreFiles.StoreFileName)) Then
                If Not store.WritePaused(ScheduledSettings.LegacyPaused, seedOnly:=True) Then Throw New ScheduledStoreBusyException()
            End If
            LoadStoreLocked()
            StartHostingLocked()
        Catch ex As Exception
            For Each id As String In armed.Keys.ToArray()
                Disarm(id)
            Next
            election.Dispose()
            election.Unavailable = True
            AppFileLogger.LogException("Scheduled operations: taking the host", ex)
            ArmRetryLocked()
            Return
        End Try
        RaiseEvent HostingChanged(Me, EventArgs.Empty)
    End Sub

    Private Sub ArmRetryLocked()
        If retryTimer Is Nothing AndAlso storeTimers IsNot Nothing Then
            retryTimer = storeTimers.Start(ElectionRetryDelayLocked(), AddressOf RetryElection)
        End If
    End Sub

    Friend Sub RetryElection()
        SyncLock gate
            retryTimer?.Dispose()
            retryTimer = Nothing
            TryElectionLocked()
        End SyncLock
        RaiseChanged()
        RaiseServiceStopIfPending()
    End Sub

    Private Sub StartHostingLocked()
        catchUpRevisions.Clear()
        Dim tz As TimeZoneInfo = CurrentTimeZone()
        If tz IsNot Nothing Then lastTimeZoneId = tz.Id
        Dim now As DateTime = services.Clock.Invoke()
        Dim late As New List(Of (Id As String, Revision As Integer, Slot As DateTime))()
        For Each op As ScheduledOperation In ops.Values.OrderBy(Function(o) o.CreatedAt).ToList()
            If ServiceHolds(op) Then Continue For
            Dim due As DateTime? = op.Record.NextRunAt
            Select Case MissedRunRules.DecideAtStart(op, now, StandDown)
                Case StartupDecision.Missed
                    WriteNote(op, "missed", ScheduledTrigger.Schedule, ScheduledJson.FormatTime(due))
                Case StartupDecision.RunLate
                    late.Add((op.Id, op.Revision, If(due.HasValue AndAlso due.Value <= now, due.Value, now)))
                    catchUpRevisions(op.Id) = op.Revision
                    Continue For
            End Select
            ArmLocked(op, now)
        Next
        If late.Count = 0 Then Return
        Dim generation As Integer = pauseGeneration
        Dim token As CancellationToken = cancellation.Token
        Track(Task.Run(Async Function()
                           Try
                               Await Task.Delay(CatchUpDelay, token).ConfigureAwait(False)
                           Catch ex As OperationCanceledException
                               Return
                           End Try
                           For Each item In late
                               Dim run As Task
                               SyncLock gate
                                   If disposed OrElse StandDown OrElse generation <> pauseGeneration Then Return
                                   Dim op As ScheduledOperation = Nothing
                                   catchUpRevisions.Remove(item.Id)
                                   If Not ops.TryGetValue(item.Id, op) OrElse op.Revision <> item.Revision Then Continue For
                                   run = Enqueue(item.Id, ScheduledTrigger.CatchUp, item.Slot)
                               End SyncLock
                               Await run.ConfigureAwait(False)
                           Next
                       End Function))
    End Sub

    Private Sub ArmStorePollLocked()
        If Not disposed AndAlso storeTimers IsNot Nothing Then
            pollTimer = storeTimers.Start(TimeSpan.FromSeconds(5), AddressOf PollStore)
        End If
    End Sub

    Private Function ReadListing() As Dictionary(Of String, (Length As Long, Modified As DateTime))
        Dim result As New Dictionary(Of String, (Length As Long, Modified As DateTime))(StringComparer.OrdinalIgnoreCase)
        If Not Directory.Exists(store.FolderPath) Then Return result
        For Each file As FileInfo In New DirectoryInfo(store.FolderPath).EnumerateFiles("*.json")
            If String.Equals(file.Name, "service.json", StringComparison.OrdinalIgnoreCase) Then Continue For
            result(file.Name) = (file.Length, file.LastWriteTimeUtc)
        Next
        Dim requests As New DirectoryInfo(Path.Combine(store.FolderPath, "requests"))
        If requests.Exists Then
            For Each file As FileInfo In requests.EnumerateFiles("*.json")
                result("requests\" & file.Name) = (file.Length, file.LastWriteTimeUtc)
            Next
        End If
        Return result
    End Function

    ''' <summary>One read of the listing; reload only files whose name, size or UTC write time differs.</summary>
    Friend Sub PollStore()
        Dim changed As Boolean = False
        SyncLock gate
            If disposed OrElse Not started Then Return
            pollTimer?.Dispose()
            pollTimer = Nothing
            Dim wasHosting As Boolean = IsHosting
            Dim previousProduct As String = election.HostProduct
            Dim previousCapabilities As String() = election.Capabilities
            Dim wasUnavailable As Boolean = election.Unavailable
            Dim previousServiceHost As String = serviceHostProductValue
            Try
                ' Rules 36 and 37: a service reads its program's switch at every poll and its origin every 24 hours.
                ServiceChecksLocked(services.Clock.Invoke())
                If store.LayoutTooNew Then
                    changed = ops.Count > 0 OrElse listing.Count > 0 OrElse unreadableFileNames.Count > 0
                    For Each id As String In armed.Keys.ToArray()
                        Disarm(id)
                    Next
                    ops.Clear()
                    unreadableFileNames.Clear()
                    ReleaseHostIfIdleLocked()
                    listing.Clear()
                Else
                    changed = PollListingLocked()
                    changed = RefreshPauseLocked() OrElse changed
                    If IsHosting AndAlso leaving Then
                        FinishLeaveIfIdleLocked()
                    ElseIf IsHosting Then
                        If hostModeValue = ScheduledHostMode.Service Then
                            changed = election.RefreshCapabilities(ServiceCapabilities()) OrElse changed
                            For Each op As ScheduledOperation In ops.Values
                                If ServiceHolds(op) Then
                                    Disarm(op.Id)
                                ElseIf Not armed.ContainsKey(op.Id) Then
                                    ArmLocked(op, services.Clock.Invoke())
                                End If
                            Next
                        End If
                        TakeRequestsLocked()
                    ElseIf retired Then
                        election.ReadNotice()
                    ElseIf retryTimer Is Nothing Then
                        TryElectionLocked()
                    Else
                        election.ReadNotice()
                    End If
                End If
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                AppFileLogger.LogException("Scheduled operations: reading the store listing", ex)
            Finally
                ArmStorePollLocked()
            End Try
            changed = changed OrElse wasHosting <> IsHosting OrElse previousProduct <> election.HostProduct OrElse
                wasUnavailable <> election.Unavailable OrElse Not previousCapabilities.SequenceEqual(election.Capabilities) OrElse
                previousServiceHost <> serviceHostProductValue
        End SyncLock
        If changed Then RaiseChanged()
        RaiseServiceStopIfPending()
    End Sub

    Private Function PollListingLocked() As Boolean
        Dim changed As Boolean
        Dim countBefore As Integer = ops.Count
        Dim rearm As New List(Of ScheduledOperation)()
        Dim current = ReadListing()
        For Each name As String In listing.Keys.Union(current.Keys, StringComparer.OrdinalIgnoreCase)
            Dim oldStamp As (Length As Long, Modified As DateTime)
            Dim newStamp As (Length As Long, Modified As DateTime)
            If listing.TryGetValue(name, oldStamp) AndAlso current.TryGetValue(name, newStamp) AndAlso oldStamp.Equals(newStamp) Then Continue For
            If name.StartsWith("requests\", StringComparison.OrdinalIgnoreCase) Then
                changed = True
                Continue For
            End If
            If String.Equals(name, "host.json", StringComparison.OrdinalIgnoreCase) OrElse
               String.Equals(name, "store.json", StringComparison.OrdinalIgnoreCase) Then Continue For
            Dim id As String = Path.GetFileNameWithoutExtension(name)
            Dim existsNow As Boolean = current.ContainsKey(name)
            Dim stored As ScheduledOperation = If(existsNow, store.TryLoad(id), Nothing)
            Dim previous As ScheduledOperation = Nothing
            ops.TryGetValue(id, previous)
            If stored Is Nothing Then
                Disarm(id)
                catchUpRevisions.Remove(id)
                changed = ops.Remove(id) OrElse changed
                If existsNow Then
                    If unreadableFileNames.Add(name) Then
                        AppFileLogger.WriteLine("Scheduled operations: unreadable definition skipped: " & name)
                        changed = True
                    End If
                Else
                    If unreadableFileNames.Remove(name) Then changed = True
                End If
            Else
                If unreadableFileNames.Remove(name) Then changed = True
                If previous Is Nothing OrElse previous.Revision <> stored.Revision OrElse
                   previous.IsHeld <> stored.IsHeld OrElse Not IsHosting Then
                    catchUpRevisions.Remove(id)
                    ops(id) = stored
                    rearm.Add(stored)
                    changed = True
                End If
            End If
        Next
        If (countBefore = 0) <> (ops.Count = 0) Then ScheduledSettings.FollowList(ops.Count)
        For Each op As ScheduledOperation In rearm
            ArmLocked(op, services.Clock.Invoke())
        Next
        listing = current
        Return changed
    End Function

    Private Function RefreshPauseLocked() As Boolean
        Dim value As Boolean = store.ReadPaused(pausedValue)
        If value = pausedValue Then Return False
        pausedValue = value
        pauseGeneration += 1
        catchUpRevisions.Clear()
        If Not IsHosting Then Return True
        journalLog.Append(New JournalEntry With {.Timestamp = services.Clock.Invoke(), .Kind = "note",
                          .Code = If(value, "paused", "resumed")})
        For Each op In ops.Values.ToList()
            ArmLocked(op, services.Clock.Invoke())
        Next
        Return True
    End Function

    Private Function RequestRunLocked(verb As String, id As String) As TriggerOutcome
        If election.Unavailable Then Return TriggerOutcome.StoreBusy
        If verb = "run" Then
            Dim op As ScheduledOperation = Nothing
            If Not ops.TryGetValue(id, op) Then Return TriggerOutcome.NotFound
            If op.IsHeld OrElse ServiceLetter(op).Length > 0 Then Return TriggerOutcome.NothingToRun
        End If
        Try
            Dim folder As String = Path.Combine(store.FolderPath, "requests")
            Directory.CreateDirectory(folder)
            If Directory.EnumerateFiles(folder, "*.json").Take(100).Count() >= 100 Then Return TriggerOutcome.StoreBusy
            Dim file As String = Path.Combine(folder, Guid.NewGuid().ToString("N") & ".json")
            Dim request As New JsonObject From {
                {"version", 1}, {"verb", verb}, {"operationId", id},
                {"requestedAt", ScheduledJson.FormatTime(services.Clock.Invoke())}, {"requestedBy", ScheduledElection.Product}}
            ScheduledStoreFiles.ReplaceText(file, ScheduledStoreFiles.ToText(request))
            Return TriggerOutcome.Requested
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppFileLogger.LogException("Scheduled operations: writing a run request", ex)
            Return TriggerOutcome.StoreBusy
        End Try
    End Function

    Private Sub TakeRequestsLocked()
        Dim folder As String = Path.Combine(store.FolderPath, "requests")
        If Not Directory.Exists(folder) Then Return
        Dim files As String() = Directory.GetFiles(folder, "*.json")
        actedRequests.IntersectWith(files)
        For Each file As String In files
            ' S3: once a yield is taken, the requests that remain wait for the next host.
            If leaving Then Exit For
            If runningRequests.Contains(file) Then Continue For
            If actedRequests.Add(file) Then
                Dim run As Task
                Try
                    run = TakeRequestLocked(file)
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    actedRequests.Remove(file)
                    Continue For
                End Try
                If run IsNot Nothing Then
                    runningRequests.Add(file)
                    Track(FinishRequestAsync(file, run))
                    Continue For
                End If
            End If
            DeleteTakenRequestLocked(file)
        Next
        If leaving Then FinishLeaveIfIdleLocked()
    End Sub

    Private Async Function FinishRequestAsync(file As String, run As Task) As Task
        Try
            Await run.ConfigureAwait(False)
        Catch ex As Exception
            AppFileLogger.LogException("Scheduled operations: request run", ex)
        Finally
            SyncLock gate
                If IsHosting AndAlso Not store.LayoutTooNew Then DeleteTakenRequestLocked(file)
                runningRequests.Remove(file)
                If disposed OrElse store.LayoutTooNew Then
                    ReleaseHostIfIdleLocked()
                ElseIf leaving Then
                    FinishLeaveIfIdleLocked()
                End If
            End SyncLock
        End Try
    End Function

    Private Sub DeleteTakenRequestLocked(file As String)
        Try
            IO.File.Delete(file)
            actedRequests.Remove(file)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppFileLogger.LogException("Scheduled operations: removing a taken request", ex)
        End Try
    End Sub

    Private Sub ReleaseHostIfIdleLocked()
        If inLane.Count <> 0 OrElse runningRequests.Count <> 0 Then Return
        Dim wasHosting As Boolean = IsHosting
        election.Dispose()
        leaving = False
        leaveNote = ""
        If wasHosting Then RaiseEvent HostingChanged(Me, EventArgs.Empty)
    End Sub

    Private Function TakeRequestLocked(file As String) As Task
        Dim root As JsonObject = Nothing
        Try
            root = TryCast(JsonNode.Parse(IO.File.ReadAllText(file), New JsonNodeOptions With {.PropertyNameCaseInsensitive = True}), JsonObject)
        Catch ex As JsonException
            ' A malformed request is unsupported; the host records and removes it.
        End Try
        Dim verb As String = ScheduledStoreFiles.ReadText(root, "verb")
        Dim id As String = ScheduledStoreFiles.ReadText(root, "operationId")
        Dim requestedAt As DateTime = If(ScheduledJson.ParseTime(ScheduledStoreFiles.ReadText(root, "requestedAt")), IO.File.GetLastWriteTime(file))
        Dim code As String = ""
        Dim requestId As Guid
        If services.Clock.Invoke() - requestedAt > TimeSpan.FromMinutes(10) Then
            code = "request-expired"
        ElseIf root Is Nothing OrElse Not Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", requestId) OrElse
               ScheduledStoreFiles.ReadInteger(root, "version", 1) > 1 Then
            code = "request-unsupported"
        ElseIf verb = "run" Then
            Dim run As Task(Of ScheduledRunResult) = Nothing
            Select Case RunNowTracked(id, run)
                Case TriggerOutcome.Started : Return run
                Case TriggerOutcome.NotFound : code = "request-unknown-operation"
                Case TriggerOutcome.NothingToRun : code = "request-unsupported"
            End Select
        ElseIf verb = "runAll" Then
            Dim batch As Task(Of List(Of ScheduledRunResult)) = Nothing
            Dim count As Integer
            Select Case RunAllNowTracked(batch, count)
                Case TriggerOutcome.Started : Return batch
                Case TriggerOutcome.Paused : code = "paused"
                Case TriggerOutcome.NothingToRun : code = "busy"
            End Select
        ElseIf verb = YieldVerb AndAlso hostModeValue = ScheduledHostMode.App Then
            ' Rule 34 / S3: hand over after the running run ends; the note is journaled when host.json closes.
            BeginLeaveLocked(YieldedNote)
            Return Nothing
        Else
            ' Rule 34 / S5: a service never yields - a yield it takes is unsupported, like any unknown verb.
            code = "request-unsupported"
        End If
        If code.Length > 0 Then
            journalLog.Append(New JournalEntry With {.Timestamp = services.Clock.Invoke(), .Kind = "note",
                              .Code = code, .OperationId = id,
                              .Trigger = If(verb = "runAll", "runAll", If(verb = YieldVerb, "", "runNow"))})
        End If
        Return Nothing
    End Function
End Class
