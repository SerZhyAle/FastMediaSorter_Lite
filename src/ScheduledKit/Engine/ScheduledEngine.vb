Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks

' The scheduler of scheduled file operations (ticket 222, sections 4.4 and 5): the part that lives
' inside the Share Manager's tray process and turns stored definitions into runs.
'
' ONE TIMER PER ENABLED OPERATION, armed from the one next-slot function and re-armed AFTER each run,
' outside the run itself (re-arming from inside the worker races). A timer fires on a pool thread,
' never on the UI thread. A single timer never sleeps longer than <see cref="MaxTimerSpan"/>: it wakes,
' asks the clock, and re-arms - which keeps a laptop that slept through a slot, a clock that was
' changed and a daylight-saving jump from silently moving a run by hours.
'
' ONE LANE. At most one operation runs at a time; a second one due while one runs waits its turn. A
' trigger for an operation that is already running or already waiting is REFUSED with a note - no queue
' of copies, no replacement (12.2 default 5).
'
' THE STATE LIVES IN THE STORE. The engine keeps an in-memory copy for reading, but every run state it
' changes - the two timestamps, the armed slot, a halt - is written to the operation's file when it
' changes, so a restart, a kill or a crash arms from what is on disk.

Friend Interface IScheduleTimerFactory
    ''' <summary>A one-shot timer: <paramref name="callback"/> once, after <paramref name="due"/>.</summary>
    Function Start(due As TimeSpan, callback As Action) As IDisposable
End Interface

Friend NotInheritable Class ThreadingTimerFactory
    Implements IScheduleTimerFactory

    Public Function Start(due As TimeSpan, callback As Action) As IDisposable Implements IScheduleTimerFactory.Start
        Return New Timer(Sub(state As Object) callback(), Nothing, due, Timeout.InfiniteTimeSpan)
    End Function
End Class

''' <summary>The last run that did not end well, as the tray and the page show it.</summary>
Friend NotInheritable Class ScheduledFailureInfo
    Friend ReadOnly OperationId As String
    Friend ReadOnly OperationName As String
    Friend ReadOnly Outcome As ScheduledRunOutcome
    ''' <summary>The machine text of the run's record: "code|argument".</summary>
    Friend ReadOnly Detail As String

    Friend Sub New(operationId As String, operationName As String, outcome As ScheduledRunOutcome, detail As String)
        Me.OperationId = operationId
        Me.OperationName = operationName
        Me.Outcome = outcome
        Me.Detail = detail
    End Sub
End Class

''' <summary>What a manual trigger came to.</summary>
Public Enum TriggerOutcome
    Started = 0
    NotFound = 1
    ''' <summary>That operation is running or waiting its turn.</summary>
    AlreadyRunning = 2
    ''' <summary>Run all now while the scheduler is paused.</summary>
    Paused = 3
    NothingToRun = 4
    Requested = 5
    StoreBusy = 6
End Enum

''' <summary>An operation as the page shows it: the definition and what the engine is doing with it.</summary>
Friend NotInheritable Class ScheduledOperationState
    Friend ReadOnly Operation As ScheduledOperation
    Friend ReadOnly IsRunning As Boolean
    Friend ReadOnly IsQueued As Boolean
    Friend ReadOnly UnreachableServiceLetter As String

    Friend Sub New(operation As ScheduledOperation, isRunning As Boolean, isQueued As Boolean, Optional unreachableServiceLetter As String = "")
        Me.Operation = operation
        Me.IsRunning = isRunning
        Me.IsQueued = isQueued
        Me.UnreachableServiceLetter = unreachableServiceLetter
    End Sub
End Class

Friend NotInheritable Partial Class ScheduledEngine
    Implements IDisposable

    ''' <summary>The longest a timer sleeps before it asks the clock again.</summary>
    Friend Shared ReadOnly MaxTimerSpan As TimeSpan = TimeSpan.FromMinutes(30)

    Private ReadOnly store As ScheduledStore
    Private ReadOnly journalLog As ScheduledJournal
    Private ReadOnly services As ScheduledServices
    Private ReadOnly executor As ScheduledExecutor
    Private ReadOnly timers As IScheduleTimerFactory
    Private ReadOnly gate As New Object()
    Private ReadOnly ops As New Dictionary(Of String, ScheduledOperation)(StringComparer.Ordinal)
    Private ReadOnly armed As New Dictionary(Of String, IDisposable)(StringComparer.Ordinal)
    Private ReadOnly armTokens As New Dictionary(Of String, Object)(StringComparer.Ordinal)
    ''' <summary>Running or waiting for its turn: a trigger for one of these is refused.</summary>
    Private ReadOnly inLane As New HashSet(Of String)(StringComparer.Ordinal)
    Private ReadOnly lane As New SemaphoreSlim(1, 1)
    Private ReadOnly cancellation As New CancellationTokenSource()
    Private ReadOnly pending As New List(Of Task)()
    Private executing As String = ""
    Private started As Boolean
    Private disposed As Boolean
    Private lastFailureInfo As ScheduledFailureInfo
    Private lastTimeZoneId As String = ""

    ''' <summary>How long after start a missed slot waits before it runs (5): do not fight sign-in.</summary>
    Friend Property CatchUpDelay As TimeSpan = TimeSpan.FromSeconds(60)

    ''' <summary>Raised, on whatever thread, whenever what the page shows may have changed.</summary>
    Friend Event Changed As EventHandler

    Friend Sub New(store As ScheduledStore, journal As ScheduledJournal, services As ScheduledServices,
                   Optional timers As IScheduleTimerFactory = Nothing)
        Me.store = store
        Me.journalLog = journal
        Me.services = services
        Me.executor = New ScheduledExecutor(services)
        Me.timers = If(timers, New ThreadingTimerFactory())
        Me.election = New ScheduledElection(store.FolderPath)
        ' Tests which supply operation timers drive the two store callbacks explicitly.
        If timers Is Nothing Then storeTimers = New ThreadingTimerFactory()
    End Sub

    Friend ReadOnly Property Journal As ScheduledJournal
        Get
            Return journalLog
        End Get
    End Property

    Friend ReadOnly Property StoreInstance As ScheduledStore
        Get
            Return store
        End Get
    End Property

    Friend ReadOnly Property RunExecutor As ScheduledExecutor
        Get
            Return executor
        End Get
    End Property

    Friend ReadOnly Property EngineServices As ScheduledServices
        Get
            Return services
        End Get
    End Property

    ''' <summary>"The last failure", for the tray item's hint: which operation and what went wrong (a code,
    ''' composed into words where it is shown), or Nothing when the last run of every operation was fine.</summary>
    Friend ReadOnly Property LastFailure As ScheduledFailureInfo
        Get
            SyncLock gate
                Return lastFailureInfo
            End SyncLock
        End Get
    End Property

    ' --- machine switches --------------------------------------------------------------------------

    Private ReadOnly Property StandDown As Boolean
        Get
            Return Not IsHosting OrElse leaving OrElse Not ScheduledSettings.FeatureEnabled OrElse pausedValue
        End Get
    End Property

    Friend Property Paused As Boolean
        Get
            SyncLock gate
                Return If(started, pausedValue, store.ReadPaused())
            End SyncLock
        End Get
        Set(value As Boolean)
            TrySetPaused(value)
        End Set
    End Property

    Friend Function TrySetPaused(value As Boolean) As Boolean
        SyncLock gate
            If disposed OrElse store.LayoutTooNew Then Return False
            If Not store.WritePaused(value) Then Return False
            RefreshPauseLocked()
        End SyncLock
        RaiseChanged()
        Return True
    End Function

    Friend Property FeatureEnabled As Boolean
        Get
            Return ScheduledSettings.FeatureEnabled
        End Get
        Set(value As Boolean)
            If ScheduledSettings.FeatureEnabled = value Then Return
            ScheduledSettings.FeatureEnabled = value
            ReArmAll()
        End Set
    End Property

    Friend Property MissedRuns As MissedRunPolicy
        Get
            Return ScheduledSettings.MissedRuns
        End Get
        Set(value As MissedRunPolicy)
            ScheduledSettings.MissedRuns = value
            RaiseChanged()
        End Set
    End Property

    ''' <summary>The system woke from sleep, or the clock moved: a slot that came due meanwhile runs now (once),
    ''' everything else keeps its stored slot. Not a missed run - the program was here the whole time.
    ''' If the local time zone changed (ticket 231, 3.7), re-arms on the grid in the new zone.</summary>
    Friend Sub Wake()
        Dim due As New List(Of KeyValuePair(Of String, DateTime))()
        Dim zoneChanged As Boolean
        SyncLock gate
            If Not started OrElse disposed OrElse Not IsHosting Then Return
            Dim now As DateTime = services.Clock.Invoke()
            Dim tz As TimeZoneInfo = CurrentTimeZone()
            zoneChanged = lastTimeZoneId.Length > 0 AndAlso Not String.Equals(lastTimeZoneId, If(tz?.Id, ""), StringComparison.Ordinal)
            If tz IsNot Nothing Then lastTimeZoneId = tz.Id
            For Each op As ScheduledOperation In ops.Values.ToList()
                Dim catchUpRevision As Integer
                If Not op.IsArmable OrElse StandDown OrElse ServiceHolds(op) OrElse
                   (catchUpRevisions.TryGetValue(op.Id, catchUpRevision) AndAlso catchUpRevision = op.Revision) Then Continue For
                If zoneChanged Then
                    ArmLocked(op, now)
                    Continue For
                End If
                Dim slot As DateTime? = op.Record.NextRunAt
                If slot.HasValue AndAlso slot.Value <= now AndAlso Not inLane.Contains(op.Id) Then
                    Disarm(op.Id)
                    due.Add(New KeyValuePair(Of String, DateTime)(op.Id, slot.Value))
                Else
                    ArmLocked(op, now)
                End If
            Next
        End SyncLock
        For Each item As KeyValuePair(Of String, DateTime) In due
            Enqueue(item.Key, ScheduledTrigger.Schedule, item.Value)
        Next
        If zoneChanged Then RaiseChanged()
    End Sub

    Private Function CurrentTimeZone() As TimeZoneInfo
        Return If(services.TimeZone, Function() TimeZoneInfo.Local).Invoke()
    End Function

    ''' <summary>Stands every timer down or arms them again. Releasing a pause or the feature switch is
    ''' NOT a missed run (5): nothing catches up, the next slot is the first grid point after now.</summary>
    Private Sub ReArmAll()
        SyncLock gate
            If Not started OrElse Not IsHosting Then Return
            pauseGeneration += 1
            catchUpRevisions.Clear()
            Dim now As DateTime = services.Clock.Invoke()
            For Each op As ScheduledOperation In ops.Values.ToList()
                ArmLocked(op, now)
            Next
        End SyncLock
        RaiseChanged()
    End Sub

    ' --- lifetime ----------------------------------------------------------------------------------

    ''' <summary>Loads the stored operations and arms them; slots that came due while the program was not
    ''' running are handled by the missed-run policy (5).</summary>
    Friend Sub Start()
        SyncLock gate
            If started OrElse disposed Then Return
            started = True
            If store.LayoutTooNew Then
                ' Rule 5: nothing is listed, armed or written; the page says it once in plain words.
                AppFileLogger.WriteLine("Scheduled operations: the store layout is newer than this program; nothing is loaded")
            End If
            Try
                LoadStoreLocked()
                ServiceChecksLocked(services.Clock.Invoke())
                TryElectionLocked()
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                election.Unavailable = True
                AppFileLogger.LogException("Scheduled operations: opening the store", ex)
            Finally
                ArmStorePollLocked()
            End Try
        End SyncLock
        RaiseChanged()
        RaiseServiceStopIfPending()
    End Sub

    Friend Sub Dispose() Implements IDisposable.Dispose
        SyncLock gate
            If disposed Then Return
            disposed = True
            pollTimer?.Dispose()
            retryTimer?.Dispose()
            For Each timer As IDisposable In armed.Values
                Try : timer.Dispose() : Catch : End Try
            Next
            armed.Clear()
            armTokens.Clear()
            ' Keep the host handle while any run can still write a journal entry.
            ReleaseHostIfIdleLocked()
        End SyncLock
        Try : cancellation.Cancel() : Catch : End Try
    End Sub

    ''' <summary>Completes when nothing is running or waiting. For tests and for an orderly exit.</summary>
    Friend Async Function WhenIdleAsync() As Task
        While True
            Dim snapshot As Task()
            SyncLock gate
                pending.RemoveAll(Function(t As Task) t.IsCompleted)
                snapshot = pending.ToArray()
            End SyncLock
            If snapshot.Length = 0 Then Return
            Try
                Await Task.WhenAll(snapshot).ConfigureAwait(False)
            Catch
            End Try
        End While
    End Function

    Private Sub Track(task As Task)
        SyncLock gate
            pending.RemoveAll(Function(t) t.IsCompleted)
            pending.Add(task)
        End SyncLock
    End Sub

    ' --- reading -----------------------------------------------------------------------------------

    Friend Function Snapshot() As List(Of ScheduledOperationState)
        SyncLock gate
            Return ops.Values.OrderBy(Function(o As ScheduledOperation) o.CreatedAt).
                Select(Function(o As ScheduledOperation) New ScheduledOperationState(o.Clone(), executing = o.Id,
                                                                                    inLane.Contains(o.Id) AndAlso executing <> o.Id, ServiceLetter(o))).
                ToList()
        End SyncLock
    End Function

    Friend Function TryGet(id As String) As ScheduledOperation
        SyncLock gate
            Dim op As ScheduledOperation = Nothing
            Return If(ops.TryGetValue(id, op), op.Clone(), Nothing)
        End SyncLock
    End Function

    Private Sub RaiseChanged()
        RaiseEvent Changed(Me, EventArgs.Empty)
    End Sub

    ' --- editing -----------------------------------------------------------------------------------

    ''' <summary>Validates a candidate definition using the engine's own rules without storing or arming it.</summary>
    Friend Function Validate(operation As ScheduledOperation) As List(Of ScheduledIssue)
        If operation Is Nothing Then
            Return New List(Of ScheduledIssue) From {New ScheduledIssue(ScheduledIssueCode.DefinitionUnreadable)}
        End If
        Dim op As ScheduledOperation = operation.Clone()
        ScheduledValidation.Normalize(op)
        Dim issues As List(Of ScheduledIssue) = ScheduledValidation.Validate(op, services.Protection, services.ResourceFacts)
        If issues.Count > 0 Then Return issues
        SyncLock gate
            Dim existing As ScheduledOperation = Nothing
            If Not String.IsNullOrEmpty(op.Id) AndAlso ops.TryGetValue(op.Id, existing) AndAlso existing.Halt = ScheduledHalt.InvalidDefinition Then
                Return New List(Of ScheduledIssue) From {New ScheduledIssue(ScheduledIssueCode.DefinitionUnreadable)}
            End If
        End SyncLock
        Return issues
    End Function

    ''' <summary>
    ''' Saves a new or edited definition: corrections applied, refusals returned (the editor shows them
    ''' and keeps its dialog), then stored and armed. Editing is the user fixing the operation, so a halt
    ''' is lifted. A changed schedule restarts its grid from today.
    ''' </summary>
    Friend Function Upsert(operation As ScheduledOperation) As List(Of ScheduledIssue)
        Dim ignored As String = ""
        Return Upsert(operation, ignored)
    End Function

    ''' <param name="savedId">The id the operation is stored under (new ones get theirs here).</param>
    Friend Function Upsert(operation As ScheduledOperation, ByRef savedId As String) As List(Of ScheduledIssue)
        savedId = ""
        Dim op As ScheduledOperation = operation.Clone()
        ScheduledValidation.Normalize(op)
        Dim issues As List(Of ScheduledIssue) = ScheduledValidation.Validate(op, services.Protection, services.ResourceFacts)
        If issues.Count > 0 Then Return issues

        SyncLock gate
            Dim now As DateTime = services.Clock.Invoke()
            Dim existing As ScheduledOperation = Nothing
            If Not String.IsNullOrEmpty(op.Id) AndAlso ops.TryGetValue(op.Id, existing) AndAlso existing.Halt = ScheduledHalt.InvalidDefinition Then
                ' Saving would rewrite an action this build does not know as one it does - a newer build's
                ' definition is deleted or left alone, never "fixed" here.
                Return New List(Of ScheduledIssue) From {New ScheduledIssue(ScheduledIssueCode.DefinitionUnreadable)}
            End If
            If op.IsStored AndAlso Not ops.ContainsKey(op.Id) Then
                Return New List(Of ScheduledIssue) From {New ScheduledIssue(ScheduledIssueCode.ChangedElsewhere)}
            End If
            If String.IsNullOrEmpty(op.Id) OrElse Not ops.TryGetValue(op.Id, existing) Then
                If String.IsNullOrEmpty(op.Id) Then op.Id = Guid.NewGuid().ToString("N")
                op.CreatedAt = now
                op.StartDate = now.Date
                op.Record = New ScheduledRunRecord()
            Else
                op.CreatedAt = existing.CreatedAt
                op.Record = existing.Record
                ' Rule 9: preserve a loaded editor's revision even after a poll refreshed the engine.
                If Not op.IsStored Then
                    op.Revision = existing.Revision
                    op.IsStored = existing.IsStored
                End If
                If op.AnchorMinutes <> existing.AnchorMinutes OrElse op.IntervalMinutes <> existing.IntervalMinutes Then
                    op.StartDate = now.Date
                Else
                    op.StartDate = existing.StartDate
                End If
            End If
            op.Halt = ScheduledHalt.None
            op.HaltDetail = ""
            Dim outcome As ScheduledSaveOutcome = store.SaveDefinition(op, clearHalt:=True)
            If outcome <> ScheduledSaveOutcome.Saved Then
                issues.Add(New ScheduledIssue(IssueFor(outcome)))
                ' Rule 9: changed or removed elsewhere - the person is told and the list shows the stored operation.
                If outcome = ScheduledSaveOutcome.ChangedElsewhere OrElse outcome = ScheduledSaveOutcome.Removed Then ReloadLocked(op.Id, now)
            Else
                ops(op.Id) = op
                operation.Id = op.Id
                operation.Revision = op.Revision
                operation.IsStored = True
                savedId = op.Id
                ScheduledSettings.FollowList(ops.Count)
                ArmLocked(op, now)
            End If
        End SyncLock
        RaiseChanged()
        Return issues
    End Function

    ''' <summary>The refusal an unwritten save is shown as.</summary>
    Private Shared Function IssueFor(outcome As ScheduledSaveOutcome) As ScheduledIssueCode
        Select Case outcome
            Case ScheduledSaveOutcome.Busy : Return ScheduledIssueCode.StoreBusy
            Case ScheduledSaveOutcome.StoreTooNew : Return ScheduledIssueCode.StoreTooNew
            Case ScheduledSaveOutcome.Held : Return ScheduledIssueCode.DefinitionUnreadable
            Case Else : Return ScheduledIssueCode.ChangedElsewhere
        End Select
    End Function

    ''' <summary>Replaces the copy in memory with the stored one, or drops it when the file is gone. Caller holds the gate.</summary>
    Private Sub ReloadLocked(id As String, now As DateTime)
        Dim stored As ScheduledOperation = store.TryLoad(id)
        If stored Is Nothing Then
            Disarm(id)
            ops.Remove(id)
            Return
        End If
        ops(id) = stored
        If started AndAlso Not disposed Then ArmLocked(stored, now)
    End Sub

    ''' <summary>Re-reads one definition before a run starts (FMSWIN-0967): a file removed elsewhere must not run
    ''' when the poll has not seen it yet. A changed definition is armed by the new schedule exactly as the poll
    ''' would arm it (FMSWIN-0978); the caller decides to run. Caller holds the gate.
    ''' Returns Nothing when the file is gone.</summary>
    Private Function RefreshRunDefinitionLocked(id As String) As ScheduledOperation
        Dim stored As ScheduledOperation = store.TryLoad(id)
        If stored Is Nothing Then
            Disarm(id)
            ops.Remove(id)
            Return Nothing
        End If
        Dim previous As ScheduledOperation = Nothing
        If ops.TryGetValue(id, previous) Then
            If previous.Revision = stored.Revision AndAlso previous.IsHeld = stored.IsHeld AndAlso
               previous.Enabled = stored.Enabled Then
                Return previous
            End If
        End If
        ops(id) = stored
        ArmLocked(stored, services.Clock.Invoke())
        Return stored
    End Function

    ''' <summary>True when the store was made by a newer version: nothing is listed, armed or written (SCHEDULED-OPERATIONS rule 5).</summary>
    Friend ReadOnly Property StoreTooNew As Boolean
        Get
            Return store.LayoutTooNew
        End Get
    End Property

    Friend Sub Delete(id As String)
        SyncLock gate
            Disarm(id)
            ops.Remove(id)
            Try
                store.Delete(id)
            Catch ex As Exception
                AppFileLogger.LogException("Scheduled operations: deleting " & id, ex)
            End Try
            ScheduledSettings.FollowList(ops.Count)
        End SyncLock
        RaiseChanged()
    End Sub

    ''' <summary>The per-operation switch. Turning it on is the user acting, so a halt is lifted.</summary>
    Friend Sub SetEnabled(id As String, enabled As Boolean)
        SyncLock gate
            Dim op As ScheduledOperation = Nothing
            If Not ops.TryGetValue(id, op) OrElse op.Halt = ScheduledHalt.InvalidDefinition Then Return
            Dim wasEnabled As Boolean = op.Enabled
            Dim wasHalt As ScheduledHalt = op.Halt
            Dim wasDetail As String = op.HaltDetail
            op.Enabled = enabled
            If enabled Then
                op.Halt = ScheduledHalt.None
                op.HaltDetail = ""
            End If
            Dim outcome As ScheduledSaveOutcome = store.SaveDefinition(op, clearHalt:=enabled)
            If outcome <> ScheduledSaveOutcome.Saved Then
                ' Not written: the copy in memory goes back to what is stored (rules 3, 5, 9).
                AppFileLogger.WriteLine("Scheduled operations: the switch of an operation was not saved (" & outcome.ToString() & ")")
                op.Enabled = wasEnabled
                op.Halt = wasHalt
                op.HaltDetail = wasDetail
                If outcome = ScheduledSaveOutcome.ChangedElsewhere OrElse outcome = ScheduledSaveOutcome.Removed Then
                    ReloadLocked(id, services.Clock.Invoke())
                End If
            Else
                ArmLocked(op, services.Clock.Invoke())
            End If
        End SyncLock
        RaiseChanged()
    End Sub

    ''' <summary>Adds or replaces an operation imported by <see cref="ScheduledExportPackage"/>.</summary>
    Friend Sub ReloadImported(imported As ScheduledOperation)
        If imported Is Nothing OrElse String.IsNullOrEmpty(imported.Id) Then Return
        SyncLock gate
            Dim op As ScheduledOperation = imported.Clone()
            ops(op.Id) = op
            If started AndAlso Not disposed Then
                ArmLocked(op, services.Clock.Invoke())
            End If
        End SyncLock
        RaiseChanged()
    End Sub

    ' --- arming ------------------------------------------------------------------------------------

    Private Sub Disarm(id As String)
        armTokens.Remove(id)
        Dim timer As IDisposable = Nothing
        If armed.TryGetValue(id, timer) Then
            armed.Remove(id)
            Try : timer.Dispose() : Catch : End Try
        End If
    End Sub

    ''' <summary>Arms the first grid point after <paramref name="now"/>. Caller holds the gate.</summary>
    Private Sub ArmLocked(op As ScheduledOperation, now As DateTime)
        Disarm(op.Id)
        If disposed OrElse Not IsHosting OrElse store.LayoutTooNew OrElse op.IsHeld OrElse
           op.Halt = ScheduledHalt.InvalidDefinition OrElse ServiceHolds(op) Then Return
        If Not op.IsArmable Then
            SetNextRunLocked(op, Nothing)
            Return
        End If
        ' Stood down (paused or the feature off): the timers go, the stored slot stays - and a release
        ' re-arms from NOW, with no catch-up.
        If StandDown Then Return
        If inLane.Contains(op.Id) Then Return
        Dim waitingRevision As Integer
        If catchUpRevisions.TryGetValue(op.Id, waitingRevision) AndAlso waitingRevision = op.Revision Then Return
        Dim slot As DateTime = ScheduleMath.NextSlot(op, now, CurrentTimeZone())
        SetNextRunLocked(op, slot)
        Dim wait As TimeSpan = slot - now
        If wait > MaxTimerSpan Then wait = MaxTimerSpan
        If wait < TimeSpan.Zero Then wait = TimeSpan.Zero
        Dim id As String = op.Id
        Dim token As New Object()
        armTokens(id) = token
        armed(id) = timers.Start(wait, Sub() OnTimer(id, token))
    End Sub

    Private Sub SetNextRunLocked(op As ScheduledOperation, value As DateTime?)
        If Nullable.Equals(op.Record.NextRunAt, value) Then Return
        op.Record.NextRunAt = value
        PersistLocked(op)
    End Sub

    Private Sub PersistLocked(op As ScheduledOperation, Optional runCompleted As Boolean = False)
        If Not IsHosting OrElse op.IsHeld Then Return
        Try
            store.SaveRunState(op.Id, op.Record, op.Halt, op.HaltDetail, op.Revision, runCompleted)
        Catch ex As Exception
            AppFileLogger.LogException("Scheduled operations: saving the state of " & op.DisplayName(), ex)
        End Try
    End Sub

    ''' <summary>A timer woke. Runs on a pool thread.</summary>
    Private Sub OnTimer(id As String, token As Object)
        Dim dueSlot As DateTime
        SyncLock gate
            If disposed OrElse Not IsHosting Then Return
            Dim currentToken As Object = Nothing
            If Not armTokens.TryGetValue(id, currentToken) OrElse currentToken IsNot token Then Return
            Disarm(id)
            RefreshPauseLocked()
            Dim op As ScheduledOperation = Nothing
            If Not ops.TryGetValue(id, op) OrElse Not op.IsArmable OrElse StandDown OrElse ServiceHolds(op) Then Return
            Dim now As DateTime = services.Clock.Invoke()
            Dim slot As DateTime? = op.Record.NextRunAt
            If Not slot.HasValue OrElse slot.Value > now Then
                ' Woke early (the cap, or the clock moved): ask again from here.
                ArmLocked(op, now)
                Return
            End If
            dueSlot = slot.Value
        End SyncLock
        Enqueue(id, ScheduledTrigger.Schedule, dueSlot)
    End Sub

    ' --- running -----------------------------------------------------------------------------------

    ''' <summary>Run now: bypasses the due time and does not move the schedule. Allowed while paused -
    ''' pausing stops the SCHEDULE, and this is the user's own act.</summary>
    Friend Function RunNow(id As String) As TriggerOutcome
        Dim ignored As Task(Of ScheduledRunResult) = Nothing
        Return RunNowTracked(id, ignored)
    End Function

    ''' <summary>Run now, returning the task for that run so a CLI waiter can await its outcome (L0345).</summary>
    Friend Function RunNowTracked(id As String, ByRef runTask As Task(Of ScheduledRunResult)) As TriggerOutcome
        runTask = Nothing
        SyncLock gate
            If disposed OrElse Not started OrElse store.LayoutTooNew Then Return TriggerOutcome.NothingToRun
            If Not IsHosting Then
                TryElectionLocked()
                If Not IsHosting Then Return RequestRunLocked("run", id)
            End If
            ' S3: a host that is handing over starts nothing; the request waits for the next host.
            If leaving Then Return RequestRunLocked("run", id)
            RefreshPauseLocked()
            ' FMSWIN-0967: re-read before starting - the poll may not have seen a removal yet.
            Dim fresh As ScheduledOperation = RefreshRunDefinitionLocked(id)
            If fresh Is Nothing Then Return TriggerOutcome.NotFound
            ' SCHEDULED-OPERATIONS rule 7: a held operation is never run, not even by hand.
            If fresh.IsHeld OrElse ServiceHolds(fresh) Then Return TriggerOutcome.NothingToRun
            If inLane.Contains(id) Then
                WriteNote(ops(id), "busy", ScheduledTrigger.RunNow, "")
                Return TriggerOutcome.AlreadyRunning
            End If
            inLane.Add(id)
            runTask = RunLane(id, ScheduledTrigger.RunNow, Nothing)
            Track(runTask)
        End SyncLock
        RaiseChanged()
        Return TriggerOutcome.Started
    End Function

    ''' <summary>Run all now: one serialized chain over every enabled operation (5). Refused while paused.</summary>
    Friend Function RunAllNow() As TriggerOutcome
        Dim ignored As Task(Of List(Of ScheduledRunResult)) = Nothing
        Dim queued As Integer = 0
        Return RunAllNowTracked(ignored, queued)
    End Function

    ''' <summary>Run all now, returning the batch task and queued count so a CLI waiter can await every run (L0345).</summary>
    Friend Function RunAllNowTracked(ByRef batchTask As Task(Of List(Of ScheduledRunResult)), ByRef queuedCount As Integer) As TriggerOutcome
        batchTask = Nothing
        queuedCount = 0
        Dim ids As List(Of String)
        SyncLock gate
            If disposed OrElse Not started OrElse store.LayoutTooNew Then Return TriggerOutcome.NothingToRun
            RefreshPauseLocked()
            If pausedValue Then Return TriggerOutcome.Paused
            If Not IsHosting Then
                TryElectionLocked()
                If Not IsHosting Then
                    queuedCount = Enumerable.Count(ops.Values, Function(o) o.Enabled AndAlso Not o.IsHeld)
                    If queuedCount = 0 Then Return TriggerOutcome.NothingToRun
                    Return RequestRunLocked("runAll", "")
                End If
            End If
            If leaving Then
                queuedCount = Enumerable.Count(ops.Values, Function(o) o.Enabled AndAlso Not o.IsHeld)
                If queuedCount = 0 Then Return TriggerOutcome.NothingToRun
                Return RequestRunLocked("runAll", "")
            End If
            If pausedValue Then Return TriggerOutcome.Paused
            ' FMSWIN-0967: the poll may not have seen an external remove yet - reload before building the batch.
            PollListingLocked()
            ids = ops.Values.Where(Function(o As ScheduledOperation) o.Enabled AndAlso Not o.IsHeld AndAlso Not ServiceHolds(o) AndAlso Not inLane.Contains(o.Id)).
                OrderBy(Function(o As ScheduledOperation) o.CreatedAt).Select(Function(o As ScheduledOperation) o.Id).ToList()
            If ids.Count = 0 Then Return TriggerOutcome.NothingToRun
            For Each id As String In ids
                inLane.Add(id)
            Next
            queuedCount = ids.Count
            batchTask = Task.Run(Async Function() As Task(Of List(Of ScheduledRunResult))
                                 Dim results As New List(Of ScheduledRunResult)(ids.Count)
                                 For Each id As String In ids
                                     Dim r As ScheduledRunResult = Await RunLane(id, ScheduledTrigger.RunAll, Nothing)
                                     If r IsNot Nothing Then results.Add(r)
                                 Next
                                 Return results
                             End Function)
            Track(batchTask)
        End SyncLock
        RaiseChanged()
        Return TriggerOutcome.Started
    End Function

    ''' <summary>A trigger that arrives from the schedule or the catch-up: refused while the same
    ''' operation is already in the lane.</summary>
    Private Function Enqueue(id As String, trigger As ScheduledTrigger, dueSlot As DateTime?) As Task
        SyncLock gate
            If disposed OrElse Not IsHosting OrElse StandDown Then Return Task.CompletedTask
            ' FMSWIN-0967: a due slot must not run a definition removed elsewhere before the poll saw it.
            Dim op As ScheduledOperation = RefreshRunDefinitionLocked(id)
            If op Is Nothing OrElse Not op.IsArmable OrElse ServiceHolds(op) Then Return Task.CompletedTask
            If inLane.Contains(id) Then
                ' Still running (a run longer than its interval): refused with a note, and the schedule
                ' goes on from the next grid point - no second copy, no replacement.
                WriteNote(op, "busy", trigger, "")
                ArmLocked(op, services.Clock.Invoke())
                Return Task.CompletedTask
            End If
            inLane.Add(id)
            Dim run As Task = RunLane(id, trigger, dueSlot)
            Track(run)
            Return run
        End SyncLock
    End Function

    Private Async Function RunLane(id As String, trigger As ScheduledTrigger, dueSlot As DateTime?) As Task(Of ScheduledRunResult)
        Dim token As CancellationToken = cancellation.Token
        Try
            Await lane.WaitAsync(token).ConfigureAwait(False)
            Try
                Dim op As ScheduledOperation
                SyncLock gate
                    If disposed OrElse Not IsHosting OrElse leaving OrElse store.LayoutTooNew Then Return Nothing
                    RefreshPauseLocked()
                    ' FMSWIN-0967: the lane is the last gate - a delete between queueing and this turn stops the run.
                    op = RefreshRunDefinitionLocked(id)
                    If op Is Nothing OrElse op.IsHeld OrElse ServiceHolds(op) Then Return Nothing
                    If trigger <> ScheduledTrigger.RunNow AndAlso pausedValue Then Return Nothing
                    If (trigger = ScheduledTrigger.Schedule OrElse trigger = ScheduledTrigger.CatchUp) AndAlso
                       (StandDown OrElse Not op.IsArmable) Then Return Nothing
                    executing = id
                End SyncLock
                RaiseChanged()

                If op.Halt = ScheduledHalt.Wall AndAlso (trigger = ScheduledTrigger.Schedule OrElse trigger = ScheduledTrigger.CatchUp) Then
                    ' A walled operation is only re-checked, silently, at its slots: no run, no note, until
                    ' what stopped it is gone - then it comes back by itself and says so once.
                    Dim problem As SideProblem = SideProblem.Ok
                    Try
                        problem = Await Task.Run(Function() executor.Preflight(op)).ConfigureAwait(False)
                    Catch ex As Exception
                        AppFileLogger.LogException("Scheduled operations: re-checking " & op.DisplayName(), ex)
                        problem = New SideProblem(SideProblemKind.Unreachable, op.DescribeSource())
                    End Try
                    If problem.IsProblem Then
                        SyncLock gate
                            Dim live As ScheduledOperation = Nothing
                            If ops.TryGetValue(id, live) Then ArmLocked(live, services.Clock.Invoke())
                        End SyncLock
                        Return Nothing
                    End If
                    SyncLock gate
                        Dim live As ScheduledOperation = Nothing
                        If ops.TryGetValue(id, live) AndAlso live.Revision = op.Revision Then
                            live.Halt = ScheduledHalt.None
                            live.HaltDetail = ""
                            PersistLocked(live)
                            WriteNote(live, "resumed", trigger, "")
                        End If
                    End SyncLock
                    op.Halt = ScheduledHalt.None
                    op.HaltDetail = ""
                End If

                If trigger = ScheduledTrigger.CatchUp AndAlso dueSlot.HasValue Then
                    WriteNote(op, "late", trigger, ScheduledJson.FormatTime(dueSlot))
                End If

                AppFileLogger.WriteLine(DateTimeOffset.UtcNow.ToString("O", Globalization.CultureInfo.InvariantCulture) &
                    " [SHARE-STATE] scheduled-trigger " & ScheduledJson.TriggerName(trigger))
                Dim result As ScheduledRunResult = Await Task.Run(Function() executor.Run(op, token)).ConfigureAwait(False)
                Apply(op, result, trigger)
                Return result
            Finally
                SyncLock gate
                    executing = ""
                End SyncLock
                lane.Release()
            End Try
        Catch ex As OperationCanceledException
            ' Shutting down: the run ended early and nothing else is owed.
            Return New ScheduledRunResult With {.Outcome = ScheduledRunOutcome.Cancelled}
        Catch ex As Exception
            AppFileLogger.LogException("Scheduled operations: running " & id, ex)
            Return New ScheduledRunResult With {.Outcome = ScheduledRunOutcome.Failed, .FirstError = ScheduledFailure.Coded(ScheduledFailure.CodeOf(ex), "")}
        Finally
            SyncLock gate
                inLane.Remove(id)
                If disposed OrElse store.LayoutTooNew Then
                    ReleaseHostIfIdleLocked()
                ElseIf leaving Then
                    FinishLeaveIfIdleLocked()
                ElseIf IsHosting Then
                    Dim live As ScheduledOperation = Nothing
                    If ops.TryGetValue(id, live) AndAlso Not armed.ContainsKey(id) Then ArmLocked(live, services.Clock.Invoke())
                End If
            End SyncLock
            RaiseChanged()
        End Try
    End Function

    ''' <summary>Writes what a run left on the operation, journals it, and - for a scheduled run - re-arms
    ''' from the clock, so the next slot is the first grid point after the run, never the end of it
    ''' plus an interval.</summary>
    Private Sub Apply(op As ScheduledOperation, result As ScheduledRunResult, trigger As ScheduledTrigger)
        Dim notifySnapshot As ScheduledOperation = Nothing
        SyncLock gate
            If Not IsHosting OrElse store.LayoutTooNew Then Return
            Dim current As ScheduledOperation = Nothing
            ' An editor may have saved or deleted this operation while its old definition was running.
            Dim latest As ScheduledOperation = store.TryLoad(op.Id)
            If latest Is Nothing Then
                Disarm(op.Id)
                ops.Remove(op.Id)
            ElseIf ops.TryGetValue(op.Id, current) AndAlso latest.Revision <> current.Revision Then
                Disarm(op.Id)
                ops(op.Id) = latest
            End If
            If ops.TryGetValue(op.Id, current) AndAlso Not current.IsHeld Then
                Dim record As ScheduledRunRecord = current.Record
                record.LastRunAt = result.StartedAt
                record.LastTrigger = trigger
                If result.Outcome = ScheduledRunOutcome.Skipped Then
                    ' Ticket 231, 3.5: a skipped run marks SkippedSinceSuccess, never clears a prior failure
                    ' ("a failed run followed by a skipped run stays a failure"), and never halts the operation.
                    record.SkippedSinceSuccess = True
                    If record.LastOutcome <> ScheduledRunOutcome.Failed AndAlso record.LastOutcome <> ScheduledRunOutcome.Wall Then
                        record.LastOutcome = ScheduledRunOutcome.Skipped
                        record.LastFileCount = 0
                        record.LastFailedCount = 0
                        record.LastError = ErrorTextOf(result)
                    End If
                Else
                    record.LastOutcome = result.Outcome
                    record.LastFileCount = result.Files
                    record.LastFailedCount = result.Failed
                    record.LastError = ErrorTextOf(result)
                    If result.Outcome = ScheduledRunOutcome.Ok Then
                        record.LastSuccessAt = result.StartedAt
                        record.SkippedSinceSuccess = False
                        If result.DriveMark.Length > 0 Then record.DriveMark = result.DriveMark
                        If current.Revision = op.Revision AndAlso current.Halt = ScheduledHalt.Wall Then
                            current.Halt = ScheduledHalt.None
                            current.HaltDetail = ""
                        End If
                    End If
                End If
                If current.Revision = op.Revision AndAlso result.Halt <> ScheduledHalt.None Then
                    current.Halt = result.Halt
                    current.HaltDetail = result.Detail
                End If
                If trigger = ScheduledTrigger.Schedule OrElse trigger = ScheduledTrigger.CatchUp Then
                    ArmLocked(current, services.Clock.Invoke())
                End If
                PersistLocked(current, runCompleted:=True)
                If current.ShowBalloonOnError AndAlso
                   (result.Outcome = ScheduledRunOutcome.Failed OrElse result.Outcome = ScheduledRunOutcome.Wall) Then
                    notifySnapshot = current.Clone()
                End If
            End If

            If result.Outcome = ScheduledRunOutcome.Ok OrElse result.Outcome = ScheduledRunOutcome.None Then
                If lastFailureInfo IsNot Nothing AndAlso String.Equals(lastFailureInfo.OperationId, op.Id, StringComparison.Ordinal) Then
                    lastFailureInfo = Nothing
                End If
            ElseIf result.Outcome <> ScheduledRunOutcome.Cancelled AndAlso result.Outcome <> ScheduledRunOutcome.Skipped Then
                lastFailureInfo = New ScheduledFailureInfo(op.Id, op.DisplayName(), result.Outcome, ErrorTextOf(result))
            End If
        End SyncLock

        If notifySnapshot IsNot Nothing Then
            Try
                services.NotifyError?.Invoke(notifySnapshot, result)
            Catch ex As Exception
                AppFileLogger.LogException("Scheduled operations: error notification for " & notifySnapshot.DisplayName(), ex)
            End Try
        End If

        AppFileLogger.WriteLine(DateTimeOffset.UtcNow.ToString("O", Globalization.CultureInfo.InvariantCulture) &
            " [SHARE-STATE] scheduled-result " & ScheduledJson.OutcomeText(result.Outcome) &
            " processed=" & result.Files.ToString(Globalization.CultureInfo.InvariantCulture) &
            " failed=" & result.Failed.ToString(Globalization.CultureInfo.InvariantCulture))
        If Not IsHosting OrElse store.LayoutTooNew Then Return
        journalLog.Append(New JournalEntry With {
            .Timestamp = result.StartedAt, .Kind = "run", .Code = ScheduledJson.OutcomeText(result.Outcome),
            .OperationId = op.Id, .OperationName = op.DisplayName(), .Trigger = ScheduledJson.TriggerName(trigger),
            .Count = result.Files, .Failed = result.Failed, .Skipped = result.Skipped, .Bytes = result.Bytes,
            .DurationMs = CLng(result.Duration.TotalMilliseconds), .Verdict = result.Verdict,
            .Source = result.SourceDescription,
            .Destination = If(result.ArchivePath.Length > 0, result.ArchivePath, result.DestinationDescription),
            .Detail = ErrorTextOf(result), .LeftOut = result.LeftOut.Take(ScheduledJournal.HistoryLeftOutMax).ToList()})
    End Sub



    Private Shared Function ErrorTextOf(result As ScheduledRunResult) As String
        Select Case result.Outcome
            Case ScheduledRunOutcome.Wall, ScheduledRunOutcome.Refused, ScheduledRunOutcome.Skipped
                Return result.Detail
            Case ScheduledRunOutcome.Failed
                Return result.FirstError
            Case Else
                Return ""
        End Select
    End Function

    ''' <summary>One note line of the history: a missed or late slot, a refused trigger, a wall lifted.</summary>
    Private Sub WriteNote(op As ScheduledOperation, code As String, trigger As ScheduledTrigger, detail As String)
        If Not IsHosting OrElse store.LayoutTooNew Then Return
        journalLog.Append(New JournalEntry With {
            .Timestamp = services.Clock.Invoke(), .Kind = "note", .Code = code, .OperationId = op.Id,
            .OperationName = op.DisplayName(), .Trigger = ScheduledJson.TriggerName(trigger),
            .Source = op.DescribeSource(), .Detail = If(detail, "")})
    End Sub

End Class
