Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>Where a run of the access check ended up, for a caller that awaits it.</summary>
Friend NotInheritable Class AccessCheckResult
    ''' <summary>The check reached a verdict (allowed or blocked). While False the code, the file and the mail are not issued.</summary>
    Friend Property Finished As Boolean
    Friend Property State As PreflightState
    ''' <summary>What the state asks the user to know ("" = nothing to add); never a secret.</summary>
    Friend Property Hint As String = ""
End Class

''' <summary>
''' The access check of a phone code (ticket FMSWIN-0400, part 11-E1; the bodies of the old package wizard's
''' <c>BeginAccessCheck</c>, <c>StartScan</c>, <c>OnScanFinished</c>, <c>AccessKeyOf</c>, <c>PreflightHint</c> and
''' <c>AllRootsBlocked</c>, moved). Handing out a code for a tree the serving account cannot read is the failure this exists to
''' remove: the recipient scans it, gets an empty folder, and nothing on this PC ever says why. The scan runs off the UI thread,
''' its answer is cached per selection (<see cref="PreflightTracker"/> decides who may be handed the code), and an answer for a
''' selection that has since changed is dropped. No window type here: the owner passes a liveness probe and a callback that runs
''' on the context that started the check.
''' </summary>
Friend NotInheritable Class PhoneCodeAccessCheck

    ''' <summary>The wizard gets a tighter budget than the default: it runs while someone is clicking
    ''' checkboxes. Running out of it is a TIMEOUT - not a pass; the user can ask again with room.</summary>
    Friend Shared ReadOnly Access_Check_Budget As TimeSpan = TimeSpan.FromSeconds(2)
    Friend Shared ReadOnly Retry_Check_Budget As TimeSpan = TimeSpan.FromSeconds(20)

    Private Shared ReadOnly AccessProbes As New ProbeScheduler(Of FolderAccess.SubtreeScan)(
        New ProbePolicy With {.MaxActive = 2, .MaxPending = 8, .ReplacePendingOfSameOwner = True})
    Private Shared ReadOnly AccessRunner As New PreflightScanRunner(Of FolderAccess.SubtreeScan)(AccessProbes)

    Private ReadOnly _tracker As New PreflightTracker()
    Private ReadOnly _isAlive As Func(Of Boolean)
    Private ReadOnly _changed As Action
    Private _accessScan As FolderAccess.SubtreeScan
    Private _exportServiceAccount As Boolean
    Private _scanTicket As Integer
    ''' <summary>The first scan keeps the 2 s budget; an explicit "check again" gets room for a big tree.</summary>
    Private _retryBudget As Boolean
    Private _lastSelected As New List(Of ShareFolder)()
    Private _lastRequested As New List(Of String)()
    Private _scanTask As Task = Task.CompletedTask
    Private _finishedOverride As Boolean?

    ''' <summary>Fixture seam: when set, <see cref="ScanAsync"/> calls this instead of <see cref="FolderAccess.ScanRoots"/>.</summary>
    Friend Property ScanOverride As Func(Of List(Of ShareFolder), TimeSpan, Boolean, FolderAccess.SubtreeScan)

    ''' <summary>The time budget the next scan will receive (<see cref="Retry_Check_Budget"/> once a retry has been requested).</summary>
    Friend ReadOnly Property CurrentBudget As TimeSpan
        Get
            Return If(_retryBudget, Retry_Check_Budget, Access_Check_Budget)
        End Get
    End Property

    ''' <param name="isAlive">False once the owner is gone: a scan then answers nothing.</param>
    ''' <param name="changed">Called when a scan finished and the state moved, on the context that started the check.</param>
    Friend Sub New(isAlive As Func(Of Boolean), changed As Action)
        _isAlive = If(isAlive, Function() True)
        _changed = changed
    End Sub

    ''' <summary>Fixture seam: when set, <see cref="Finished"/> answers this value and <see cref="RunAsync(IReadOnlyList(Of FolderRow), WorkerStatus, CancellationToken)"/>
    ''' touches no disk.</summary>
    Friend Property FinishedOverride As Boolean?
        Get
            Return _finishedOverride
        End Get
        Set(value As Boolean?)
            _finishedOverride = value
        End Set
    End Property

    ''' <summary>True when the check reached a verdict (allowed or blocked) so the code may be built.</summary>
    Friend ReadOnly Property Finished As Boolean
        Get
            If _finishedOverride.HasValue Then Return _finishedOverride.Value
            Return _tracker.State = PreflightState.Allowed OrElse _tracker.State = PreflightState.Blocked
        End Get
    End Property

    ''' <summary>The one decision about who may be handed a payload (108 H02); the owner calls its Edit, PayloadBuilt, Revision and
    ''' CanRetry as it did on the old field.</summary>
    Friend ReadOnly Property Tracker As PreflightTracker
        Get
            Return _tracker
        End Get
    End Property

    ''' <summary>The mode of the host the code is built for: set when a revision is built, compared when it is offered.</summary>
    Friend Sub NoteHostMode()
        _exportServiceAccount = IsServiceHost()
    End Sub

    ''' <summary>The ONE question every surface asks, minus "is there a code": may the code, the file or the mail go out for the
    ''' current revision, with the serving mode it was built for still the serving mode? Never "is the button enabled".</summary>
    Friend Function CanOffer() As Boolean
        Return _tracker.CanOffer() AndAlso _exportServiceAccount = IsServiceHost()
    End Function

    Private Shared Function IsServiceHost() As Boolean
        Return ServerFeatures.HostMode() = ServerFeatures.ServerHostMode.SystemService
    End Function

    ''' <summary>Identity of what the scan looks at: the roots, their read/write flags (a folder shared
    ''' writable needs more from the serving account than a read-only one) and the host mode - the
    ''' account that will actually serve them.</summary>
    Friend Shared Function AccessKeyOf(selected As List(Of ShareFolder)) As String
        Dim mode As String
        Try
            mode = ServerFeatures.HostMode().ToString()
        Catch
            mode = "?"
        End Try
        Return AccessKeyOf(selected, mode)
    End Function

    ''' <summary>The same key for a given host mode name (a fact in a test needs no service query).</summary>
    Friend Shared Function AccessKeyOf(selected As List(Of ShareFolder), hostMode As String) As String
        Dim sb As New StringBuilder()
        sb.Append("mode=").Append(hostMode).Append(vbLf)
        If selected IsNot Nothing Then
            For Each r As ShareFolder In selected
                If r Is Nothing Then Continue For
                sb.Append(If(r.hostPath, "")).Append(If(r.readOnly, "|ro", "|rw")).Append(vbLf)
            Next
        End If
        Return sb.ToString()
    End Function

    ''' <summary>Abandons any scan: nothing may land afterwards (the selection moved on, or the owner is closing).</summary>
    Friend Sub Abandon()
        _tracker.Cancel()
        Volatile.Write(_scanTicket, 0)
        AccessProbes.CancelOwner(Me)
    End Sub

    ''' <summary>
    ''' Starts - or joins, or reuses the verdict of - the access check for the current selection. Run off the UI thread: the walk is
    ''' bounded but far too slow for a 250 ms debounce, and a scan for a selection that has since changed can never answer for the
    ''' new one (PreflightTracker). <paramref name="requestedPaths"/> are the host paths of every row the code was asked for.
    ''' </summary>
    Friend Sub Begin(selected As List(Of ShareFolder), requestedPaths As IEnumerable(Of String),
                     Optional forceRetry As Boolean = False)
        _lastSelected = New List(Of ShareFolder)(selected)
        _lastRequested = New List(Of String)(If(requestedPaths, Enumerable.Empty(Of String)()))
        Dim id As Integer = If(forceRetry, _tracker.Retry(), _tracker.Begin())
        If id = 0 Then Return ' a verdict for this exact selection is in hand, or its scan is in flight
        _scanTask = ScanAsync(id, _lastSelected, CurrentBudget)
    End Sub

    ''' <summary>"Check again" with room for a big tree. Nothing to ask again about when no check was ever started.</summary>
    Friend Sub Retry()
        _retryBudget = True
        Dim id As Integer = _tracker.Retry()
        If id <> 0 Then _scanTask = ScanAsync(id, _lastSelected, Retry_Check_Budget)
    End Sub

    ''' <summary>Runs the check again for the served rows of a folder list using <see cref="Retry_Check_Budget"/>.</summary>
    Friend Function RetryAsync(rows As IReadOnlyList(Of FolderRow), status As WorkerStatus,
                               ct As CancellationToken) As Task(Of AccessCheckResult)
        _retryBudget = True
        Return RunAsyncCore(rows, status, ct, forceRetry:=True)
    End Function

    ''' <summary>Runs the check for the served rows of a folder list against the current worker status.</summary>
    Friend Function RunAsync(rows As IReadOnlyList(Of FolderRow), status As WorkerStatus,
                             ct As CancellationToken) As Task(Of AccessCheckResult)
        Return RunAsyncCore(rows, status, ct, forceRetry:=False)
    End Function

    Private Async Function RunAsyncCore(rows As IReadOnlyList(Of FolderRow), status As WorkerStatus,
                                        ct As CancellationToken, forceRetry As Boolean) As Task(Of AccessCheckResult)
        If _finishedOverride.HasValue Then
            Return New AccessCheckResult With {.Finished = _finishedOverride.Value, .State = _tracker.State, .Hint = Hint()}
        End If
        Dim selection As PhoneCodeSelection = PhoneCodeBuilder.SelectFolders(status, rows)
        _tracker.Edit(AccessKeyOf(selection.Selected))
        NoteHostMode()
        If selection.Selected.Count = 0 Then Return ResultNow()
        Return Await RunAsyncCore(selection.Selected, selection.RequestedPaths, ct, forceRetry)
    End Function

    ''' <summary>Runs the check for the rows and answers when it ended: <see cref="AccessCheckResult.Finished"/> False for pending,
    ''' timed out, failed or cancelled - the code is then not issued and the hint says so.</summary>
    Friend Function RunAsync(selected As List(Of ShareFolder), requestedPaths As IEnumerable(Of String), ct As CancellationToken) As Task(Of AccessCheckResult)
        Return RunAsyncCore(selected, requestedPaths, ct, forceRetry:=False)
    End Function

    Private Async Function RunAsyncCore(selected As List(Of ShareFolder), requestedPaths As IEnumerable(Of String),
                                        ct As CancellationToken, forceRetry As Boolean) As Task(Of AccessCheckResult)
        If ct.IsCancellationRequested Then
            Abandon()
            Return ResultNow()
        End If
        Begin(selected, requestedPaths, forceRetry)
        Using registration As CancellationTokenRegistration = ct.Register(Sub() Abandon())
            Try
                Await _scanTask
            Catch ex As Exception
                AppFileLogger.LogException("Phone code: access preflight wait", ex)
            End Try
        End Using
        Return ResultNow()
    End Function

    Private Function ResultNow() As AccessCheckResult
        Return New AccessCheckResult With {
            .State = _tracker.State,
            .Finished = _tracker.State = PreflightState.Allowed OrElse _tracker.State = PreflightState.Blocked,
            .Hint = Hint()}
    End Function

    Private Async Function ScanAsync(id As Integer, selected As List(Of ShareFolder), budget As TimeSpan) As Task
        Volatile.Write(_scanTicket, id)
        _accessScan = Nothing
        ' The state is now Checking: Hint() says so, and the owner shows it when it refreshes (the old StartScan set the
        ' same line itself, held back so that a code that appears and then turns out to be worthless is never scanned).
        Dim roots As List(Of ShareFolder) = selected.Select(Function(root) New ShareFolder With {
            .hostPath = root.hostPath, .readOnly = root.readOnly}).ToList()
        Dim serviceAccount As Boolean = _exportServiceAccount
        Dim scanOverrideFn = ScanOverride
        Try
            Dim result As ProbeResult(Of FolderAccess.SubtreeScan) = Await AccessRunner.Run(Me, id.ToString(),
                Function() If(scanOverrideFn IsNot Nothing,
                              scanOverrideFn(roots, budget, serviceAccount),
                              FolderAccess.ScanRoots(roots, budget, forServiceAccount:=serviceAccount)),
                budget, Function() Volatile.Read(_scanTicket) = id AndAlso _isAlive(),
                Sub(ex) AppFileLogger.LogException("Package wizard: late access preflight", ex))
            If result.Failure IsNot Nothing Then AppFileLogger.LogException("Package wizard: access preflight", result.Failure)
            OnScanFinished(id, result.Value, result.Status = ProbeStatus.Faulted)
        Catch ex As Exception
            AppFileLogger.LogException("Package wizard: access preflight", ex)
            OnScanFinished(id, Nothing, True)
        End Try
    End Function

    Private Sub OnScanFinished(id As Integer, scan As FolderAccess.SubtreeScan, faulted As Boolean)
        If Not _isAlive() Then Return
        Dim outcome As PreflightOutcome = PreflightLogic.Judge(
            faulted, scan IsNot Nothing AndAlso scan.Completed,
            If(scan Is Nothing, 0, scan.Blocked.Count), scan IsNot Nothing AndAlso AllRootsBlocked(scan))
        If Not _tracker.Complete(id, outcome) Then Return ' stale: the selection moved on or the owner closed
        _accessScan = scan
        If _changed IsNot Nothing Then _changed()
    End Sub

    ''' <summary>What the current state asks the user to know ("" = nothing to add).</summary>
    Friend Function Hint() As String
        Select Case _tracker.State
            Case PreflightState.Checking
                Return HostingText.CheckingAccessHint()
            Case PreflightState.Blocked
                Return HostingText.SubtreeNothingReadable()
            Case PreflightState.TimedOut, PreflightState.Failed, PreflightState.Cancelled
                Return Localization.T("Проверка доступа не завершена - код и файл не выдаются. Нажмите «Проверить доступ снова».")
            Case PreflightState.Allowed
                If _accessScan IsNot Nothing AndAlso _accessScan.Blocked.Count > 0 Then
                    ' Part of the tree is served: the code is real, shown with what it will NOT deliver.
                    Return HostingText.SubtreeBlockedWarning(_accessScan.Blocked.Count)
                End If
        End Select
        Return ""
    End Function

    ''' <summary>True when every requested folder is blocked at its own root - the case
    ''' where the code promises nothing at all.</summary>
    Private Function AllRootsBlocked(scan As FolderAccess.SubtreeScan) As Boolean
        If _lastRequested.Count = 0 Then Return False
        Dim blocked As New HashSet(Of String)(scan.Blocked, StringComparer.OrdinalIgnoreCase)
        For Each hostPath As String In _lastRequested
            If Not blocked.Contains(hostPath) Then Return False
        Next
        Return True
    End Function

End Class
