Option Strict On
Option Explicit On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion.AppCommands

''' <summary>
''' The three observe verbs of the Share Manager (ticket L0319, APP-COMMANDS 0.1 rules 1, 9, 12, 13): <c>share list</c>,
''' <c>schedule list</c> and <c>exchange status</c>. Each answer is a documented object whose member names a test fixes, built
''' by a pure function from the program's own data and written here and nowhere else - so the one place that decides what may
''' leave the program in an answer is this file.
'''
''' What an answer NEVER carries: a password, a PIN, a token, a key, a fingerprint, the address of a peer, a
''' user name, a device id, a file name, an error text. For <c>exchange status</c>, REMOTE-CONTROL 0.23 rule 29 publishes
''' the server endpoint (<c>&lt;host&gt;:&lt;port&gt;</c>) beside <c>connected</c>, <c>since</c> and <c>functions</c>.
''' The builders therefore take only the members they publish (a shared folder's path and
''' writable flag, an operation's name, endpoints, schedule and tokens, the facts of an exchange status)
''' and never serialise a source object: the worker's status and an exchange status carry members that must stay out.
''' All three only READ: no window, no network call, no operation run, no scheduler started.
''' </summary>
Friend Module ShareManagerObserve

    ' --- share list -------------------------------------------------------------------------------------

    ''' <summary>One object per folder this program shares (the ones the window lists): the folder's path, whether the server
    ''' serves it now and whether it accepts uploads. Nothing else of the worker's record is read.</summary>
    Friend Function ShareListData(roots As IEnumerable(Of ShareFolder), serving As Boolean) As JsonObject
        Dim shares As New List(Of Object)()
        If roots IsNot Nothing Then
            For Each root As ShareFolder In roots
                If root Is Nothing OrElse Not root.IsFmsOwned Then Continue For
                Dim host As String = If(root.hostPath, "")
                If host.Length = 0 Then Continue For
                Dim row As New JsonObject()
                row.Add("folder", host)
                row.Add("state", If(serving, ShareManagerCommandTable.ShareServing, ShareManagerCommandTable.ShareStopped))
                row.Add("writable", Not root.[readOnly])
                shares.Add(row)
            Next
        End If
        Dim data As New JsonObject()
        data.Add("shares", shares)
        Return data
    End Function

    ''' <summary>The answer of <c>share list</c> in the running manager: the worker's status read without ever starting a worker.
    ''' With the sharing payload not installed, or sharing never turned on at this PC (the worker then sleeps by design), nothing is
    ''' shared (an empty list, the truth); a worker that should answer and does not is a failure, never an empty list that would
    ''' read as "nothing shared".</summary>
    Friend Async Function ShareListResponseAsync(requestId As String) As Task(Of CommandResponse)
        If Not WorkerProcess.IsAvailable() Then
            Return CommandResponse.Done(requestId, ShareManagerCommandText.SharedFolders(0), ShareListData(Nothing, False))
        End If
        Dim status As WorkerStatus = Await ShareController.GetStatusAsync()
        If status Is Nothing Then
            If Not ServerFeatures.IsEnabled() Then Return CommandResponse.Done(requestId, ShareManagerCommandText.SharedFolders(0), ShareListData(Nothing, False))
            Return New CommandResponse With {.RequestId = requestId, .Status = CommandStatus.Failed,
                                             .ExitCode = CommandExit.Failed, .Message = ShareManagerCommandText.WorkerSilent()}
        End If
        Dim data As JsonObject = ShareListData(status.Roots, status.Running)
        Dim count As Integer = CountOf(data, "shares")
        Return CommandResponse.Done(requestId, ShareManagerCommandText.SharedFolders(count), data)
    End Function

    ' --- schedule list ----------------------------------------------------------------------------------

    Friend Function ActionToken(action As ScheduledAction) As String
        Select Case action
            Case ScheduledAction.Copy : Return ShareManagerCommandTable.ActionCopy
            Case ScheduledAction.Move : Return ShareManagerCommandTable.ActionMove
            Case ScheduledAction.Delete : Return ShareManagerCommandTable.ActionDelete
            Case ScheduledAction.Archive : Return ShareManagerCommandTable.ActionArchive
            Case ScheduledAction.FillFreeSpace : Return ShareManagerCommandTable.ActionFillFreeSpace
            Case ScheduledAction.Backup : Return ShareManagerCommandTable.ActionBackup
            Case Else : Return ShareManagerCommandTable.ActionUnknown
        End Select
    End Function

    Friend Function ResultToken(outcome As ScheduledRunOutcome) As String
        Select Case outcome
            Case ScheduledRunOutcome.None : Return ShareManagerCommandTable.ResultNone
            Case ScheduledRunOutcome.Ok : Return ShareManagerCommandTable.ResultOk
            Case ScheduledRunOutcome.Failed : Return ShareManagerCommandTable.ResultFailed
            Case ScheduledRunOutcome.Refused : Return ShareManagerCommandTable.ResultRefused
            Case ScheduledRunOutcome.Wall : Return ShareManagerCommandTable.ResultWall
            Case ScheduledRunOutcome.Cancelled : Return ShareManagerCommandTable.ResultCancelled
            Case ScheduledRunOutcome.Skipped : Return ShareManagerCommandTable.ResultSkipped
            Case Else : Return ShareManagerCommandTable.ResultUnknown
        End Select
    End Function

    ''' <summary>The next run as ISO 8601 with the zone's offset, or Nothing while the scheduler does not arm the operation (it
    ''' is off, or parked until someone edits it). Computed by the one next-slot function the arming and the editor use, from the
    ''' clock - never read from the record, which is only as fresh as the last time a manager ran.</summary>
    Friend Function NextRunText(op As ScheduledOperation, now As DateTime, zone As TimeZoneInfo) As String
        If op Is Nothing OrElse Not op.IsArmable Then Return Nothing
        Dim tz As TimeZoneInfo = If(zone, TimeZoneInfo.Local)
        Dim slot As DateTime = DateTime.SpecifyKind(ScheduleMath.NextSlot(op, now, tz), DateTimeKind.Unspecified)
        Return New DateTimeOffset(slot, tz.GetUtcOffset(slot)).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture)
    End Function

    Friend Function RetentionToken(op As ScheduledOperation) As String
        If op Is Nothing OrElse op.BackupRetention <> BackupRetentionMode.Dated Then
            Return ShareManagerCommandTable.RetentionGenerations
        End If
        Return If(op.BackupKeepMonthly, ShareManagerCommandTable.RetentionKeepDaysMonthly, ShareManagerCommandTable.RetentionKeepDays)
    End Function

    ''' <summary>One object per operation: its id, the name its owner gave it, the action and last result as closed tokens, the
    ''' source and destination (as the Scheduled operations window shows them), the switch, daily time and interval, the next run
    ''' and, for backups, retention settings. No file name, credential or error text of the record is read.</summary>
    Friend Function ScheduleListData(operations As IEnumerable(Of ScheduledOperation), now As DateTime, zone As TimeZoneInfo) As JsonObject
        Dim list As New List(Of Object)()
        If operations IsNot Nothing Then
            For Each op As ScheduledOperation In operations
                If op Is Nothing Then Continue For
                Dim row As New JsonObject()
                row.Add("id", If(op.Id, ""))
                row.Add("name", If(op.Name, "").Trim())
                row.Add("action", ActionToken(op.Action))
                row.Add("source", If(op.Source IsNot Nothing, If(op.Source.Describe(), ""), ""))
                row.Add("destination", If(op.NeedsDestination AndAlso op.Destination IsNot Nothing, If(op.Destination.Describe(), ""), ""))
                row.Add("enabled", op.Enabled)
                row.Add("startTime", ScheduledText.TimeOfDay(op.AnchorMinutes))
                row.Add("intervalMinutes", CLng(ScheduleMath.NormalizeInterval(op.IntervalMinutes)))
                row.Add("nextRun", NextRunText(op, now, zone))
                row.Add("lastResult", ResultToken(If(op.Record Is Nothing, ScheduledRunOutcome.None, op.Record.LastOutcome)))
                If op.Action = ScheduledAction.Backup Then
                    row.Add("retention", RetentionToken(op))
                    If op.BackupRetention = BackupRetentionMode.Dated Then
                        row.Add("keepDays", CLng(op.BackupKeepDays))
                    Else
                        row.Add("keep", CLng(op.BackupKeepCount))
                    End If
                    row.Add("keepMonthly", op.BackupKeepMonthly)
                    row.Add("skipLinks", op.BackupSkipLinks)
                End If
                list.Add(row)
            Next
        End If
        Dim data As New JsonObject()
        data.Add("operations", list)
        Return data
    End Function

    ''' <summary>The answer of <c>schedule list</c>, the same in a running manager and in the one-shot process that has no manager:
    ''' read the operation files and answer. It constructs no engine, arms no timer and runs nothing.</summary>
    Friend Function ScheduleListResponse(requestId As String) As CommandResponse
        Try
            Dim operations As List(Of ScheduledOperation) = New ScheduledStore(ScheduledStore.DefaultFolder()).LoadAll()
            Dim data As JsonObject = ScheduleListData(operations, DateTime.Now, TimeZoneInfo.Local)
            Return CommandResponse.Done(requestId, ShareManagerCommandText.ScheduledOperations(operations.Count), data)
        Catch ex As Exception When TypeOf ex Is System.IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppFileLogger.LogException("App command: reading the scheduled operations", ex)
            Return New CommandResponse With {.RequestId = requestId, .Status = CommandStatus.Failed,
                                             .ExitCode = CommandExit.Failed, .Message = ShareManagerCommandText.Failed()}
        End Try
    End Function

    ' --- exchange status --------------------------------------------------------------------------------

    Friend Function ExchangeStateToken(configured As Boolean, state As ExchangeAgentState) As String
        If Not configured Then Return ShareManagerCommandTable.ExchangeNotConfigured
        Select Case state
            Case ExchangeAgentState.Connecting : Return ShareManagerCommandTable.ExchangeConnecting
            Case ExchangeAgentState.Online : Return ShareManagerCommandTable.ExchangeOnline
            Case ExchangeAgentState.Reconnecting : Return ShareManagerCommandTable.ExchangeReconnecting
            Case ExchangeAgentState.SignInAgain : Return ShareManagerCommandTable.ExchangeSignInAgain
            Case ExchangeAgentState.PinMismatch : Return ShareManagerCommandTable.ExchangePinMismatch
            Case ExchangeAgentState.UpdateNeeded : Return ShareManagerCommandTable.ExchangeUpdateNeeded
            Case ExchangeAgentState.Defect : Return ShareManagerCommandTable.ExchangeDefect
            ' Stopped, and the one combination that cannot be reached (configured yet "not configured"): an account that is there
            ' and not running reads as stopped.
            Case Else : Return ShareManagerCommandTable.ExchangeStopped
        End Select
    End Function

    ''' <summary>Builds the active function token list for REMOTE-CONTROL 0.23 rule 29.</summary>
    Friend Function ActiveExchangeFunctions(commandsOn As Boolean, sharePublishing As Boolean, broadcasting As Boolean,
                                            casting As Boolean, clipboardRunning As Boolean, schedulesEnabled As Boolean) As IReadOnlyList(Of String)
        Dim list As New List(Of String)()
        If commandsOn Then list.Add(ExchangeStatusFields.FunctionCommands)
        If sharePublishing Then list.Add(ExchangeStatusFields.FunctionShare)
        If broadcasting Then list.Add(ExchangeStatusFields.FunctionBroadcast)
        If casting Then list.Add(ExchangeStatusFields.FunctionCast)
        If clipboardRunning Then list.Add(ExchangeStatusFields.FunctionClipboard)
        If schedulesEnabled Then list.Add(ExchangeStatusFields.FunctionSchedules)
        Return list.AsReadOnly()
    End Function

    ''' <summary>Reads the Share Manager's active exchange functions without opening connections or starting engines.</summary>
    Friend Function CurrentExchangeFunctions(configured As Boolean) As IReadOnlyList(Of String)
        Dim gateOpen As Boolean = ExchangeFeatures.IsEnabled()
        Dim commandsOn As Boolean = gateOpen AndAlso ExchangeCommandSwitches.ShareManager.IsOn
        Dim sharePublishing As Boolean = False
        If configured AndAlso gateOpen Then
            Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
            Dim settings As ExchangePublishSettings = If(agent?.Publisher?.Settings, ExchangePublishSettings.CreateDefault())
            sharePublishing = settings.PublishShares() OrElse settings.HasAnyPublishedFolders()
        End If
        Dim liveState As LiveProducerState = If(LiveBroadcastHost.Offered(), LiveBroadcastHost.CurrentState(), Nothing)
        Dim broadcasting As Boolean = liveState IsNot Nothing AndAlso liveState.Running
        Dim casting As Boolean = Not String.IsNullOrEmpty(LiveSessionState.Current.CastReceiverId)
        Dim clipboardRunning As Boolean = ClipboardCoordinator.IsActiveNow()
        Dim schedulesEnabled As Boolean = ScheduledHost.HasEnabledOperations()
        Return ActiveExchangeFunctions(commandsOn, sharePublishing, broadcasting, casting, clipboardRunning, schedulesEnabled)
    End Function

    ''' <summary>The legacy members plus the four shared REMOTE-CONTROL 0.23 rule 29 members (<c>connected</c>, <c>server</c>,
    ''' <c>since</c>, <c>functions</c>). Only the safe facts named here leave the program.</summary>
    Friend Function ExchangeStatusData(configured As Boolean, state As ExchangeAgentState, pendingRequests As Integer,
                                       Optional server As String = "",
                                       Optional connectedSinceUtc As DateTimeOffset? = Nothing,
                                       Optional activeFunctions As IEnumerable(Of String) = Nothing) As JsonObject
        Dim connected As Boolean = configured AndAlso state = ExchangeAgentState.Online
        Dim normalizedServer As String = If(configured, ExchangeStatusFields.NormalizeServer(server), String.Empty)
        Dim sinceText As String = ExchangeStatusFields.FormatSinceUtc(connected, connectedSinceUtc)
        Dim functionsText As String = ExchangeStatusFields.FormatFunctions(activeFunctions)
        Dim data As New JsonObject()
        data.Add("accountConfigured", configured)
        data.Add("state", ExchangeStateToken(configured, state))
        data.Add("pendingRequests", Math.Max(0, pendingRequests))
        data.Add("connected", connected)
        data.Add("server", normalizedServer)
        data.Add("since", sinceText)
        data.Add("functions", functionsText)
        Return data
    End Function

    ''' <summary>The answer built from a status of the exchange agent. The status carries the login, the device id, the pinned
    ''' fingerprint and error reason; only <c>Configured</c>, <c>State</c>, <c>Server</c> (<c>&lt;host&gt;:&lt;port&gt;</c>)
    ''' and <c>ConnectedSinceUtc</c> are read here, so nothing secret can reach the data.</summary>
    Friend Function ExchangeStatusData(status As ExchangeDeviceStatus, pendingRequests As Integer,
                                       Optional activeFunctions As IEnumerable(Of String) = Nothing) As JsonObject
        If status Is Nothing Then
            Return ExchangeStatusData(False, ExchangeAgentState.NotConfigured, pendingRequests, String.Empty, Nothing, activeFunctions)
        End If
        Return ExchangeStatusData(status.Configured, status.State, pendingRequests, status.Server, status.ConnectedSinceUtc, activeFunctions)
    End Function

    ''' <summary>What the exchange client knows now, without a network call and without creating anything: Nothing when the client
    ''' is not offered or no account is set up (reading the account is a pure read, rule of the dormant state); the running agent's
    ''' own status otherwise; an account on disk with no agent reads as stopped with its configured server address.</summary>
    Friend Function CurrentExchangeStatus() As ExchangeDeviceStatus
        If Not ExchangeFeatures.IsEnabled() Then Return Nothing
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent IsNot Nothing Then Return agent.GetStatus()
        Dim account As ExchangeAccount = ExchangeAccountStore.CreateDefault().Load()
        If account Is Nothing Then Return Nothing
        Return New ExchangeDeviceStatus(True, ExchangeAgentState.Stopped, "", Array.Empty(Of String)(), "", "", "", account.Server, ExchangeCertificateKind.None, "")
    End Function

    ''' <summary>True when the exchange client gate is open, an account is signed in and currently online, and folder
    ''' publishing is turned on. Purely reads the running agent without constructing one or making network calls.</summary>
    Friend Function IsExchangeSharingLive() As Boolean
        If Not ExchangeFeatures.IsEnabled() Then Return False
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent Is Nothing Then Return False
        Dim status As ExchangeDeviceStatus = agent.GetStatus()
        If status Is Nothing OrElse Not status.Configured OrElse status.State <> ExchangeAgentState.Online Then Return False
        Dim publisher As ExchangePublisher = agent.Publisher
        Return publisher IsNot Nothing AndAlso publisher.Settings.PublishShares()
    End Function

    Friend Function ExchangeStatusResponse(requestId As String, pendingRequests As Integer) As CommandResponse
        Dim status As ExchangeDeviceStatus = CurrentExchangeStatus()
        Dim configured As Boolean = status IsNot Nothing AndAlso status.Configured
        Dim activeFunctions As IReadOnlyList(Of String) = CurrentExchangeFunctions(configured)
        Dim data As JsonObject = ExchangeStatusData(status, pendingRequests, activeFunctions)
        Dim message As String = If(configured,
            ShareManagerCommandText.ExchangeState(data.GetString("state"), Math.Max(0, pendingRequests)),
            ShareManagerCommandText.ExchangeNotSetUp())
        Return CommandResponse.Done(requestId, message, data)
    End Function

    ' --- share remove, broadcast list, broadcast stop (FMSWIN-0726) -------------------------------------

    ''' <summary>Matches an FMS-owned shared root by exact normalized path (case-insensitive) or unique leaf folder name.</summary>
    Friend Function ResolveSharedFolder(roots As IEnumerable(Of ShareFolder), query As String,
                                        ByRef matchedPath As String, ByRef ambiguous As Boolean) As Boolean
        matchedPath = String.Empty
        ambiguous = False
        Dim cleaned As String = TrimTrailingSeparators(If(query, String.Empty).Trim())
        If cleaned.Length = 0 OrElse roots Is Nothing Then Return False

        Dim unique As New List(Of String)()
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each root As ShareFolder In roots
            If root Is Nothing OrElse Not root.IsFmsOwned Then Continue For
            Dim host As String = If(root.hostPath, String.Empty).Trim()
            If host.Length = 0 Then Continue For
            If seen.Add(host) Then unique.Add(host)
        Next

        For Each host As String In unique
            If String.Equals(TrimTrailingSeparators(host), cleaned, StringComparison.OrdinalIgnoreCase) Then
                matchedPath = host
                Return True
            End If
        Next

        Dim matches As New List(Of String)()
        For Each host As String In unique
            Dim leaf As String = System.IO.Path.GetFileName(TrimTrailingSeparators(host))
            If String.Equals(leaf, cleaned, StringComparison.OrdinalIgnoreCase) Then matches.Add(host)
        Next
        If matches.Count = 1 Then
            matchedPath = matches(0)
            Return True
        End If
        If matches.Count > 1 Then ambiguous = True
        Return False
    End Function

    Private Function TrimTrailingSeparators(value As String) As String
        If String.IsNullOrEmpty(value) Then Return String.Empty
        Dim trimmed As String = value.TrimEnd("\"c, "/"c)
        If trimmed.Length = 2 AndAlso trimmed(1) = ":"c Then Return trimmed & "\"
        Return If(trimmed.Length > 0, trimmed, value)
    End Function

    Friend Async Function ShareRemoveResponseAsync(requestId As String, target As String) As Task(Of CommandResponse)
        Dim cleaned As String = If(target, String.Empty).Trim()
        If cleaned.Length = 0 Then
            Return CommandResponse.ForReason(requestId, CommandReasons.BadArgument, ShareManagerCommandText.BadValue("target"))
        End If
        If Not WorkerProcess.IsAvailable() Then
            Return CommandResponse.ForReason(requestId, CommandReasons.TargetMissing, ShareManagerCommandText.ShareNotFound(cleaned))
        End If
        Dim status As WorkerStatus = Await ShareController.GetStatusAsync()
        If status Is Nothing Then
            If Not ServerFeatures.IsEnabled() Then
                Return CommandResponse.ForReason(requestId, CommandReasons.TargetMissing, ShareManagerCommandText.ShareNotFound(cleaned))
            End If
            Return New CommandResponse With {.RequestId = requestId, .Status = CommandStatus.Failed,
                                             .ExitCode = CommandExit.Failed, .Message = ShareManagerCommandText.WorkerSilent()}
        End If

        Dim matchedPath As String = String.Empty
        Dim ambiguous As Boolean = False
        If Not ResolveSharedFolder(status.Roots, cleaned, matchedPath, ambiguous) Then
            If ambiguous Then
                Return CommandResponse.ForReason(requestId, CommandReasons.BadArgument, ShareManagerCommandText.ShareAmbiguous(cleaned))
            End If
            Return CommandResponse.ForReason(requestId, CommandReasons.TargetMissing, ShareManagerCommandText.ShareNotFound(cleaned))
        End If

        ' The serve step sends the WHOLE new folder list, taken from the last status. With no window opened yet that status is empty,
        ' and the step would then unshare every folder instead of this one.
        ShareServing.Current.LastStatus = status
        Dim cmd As New FolderCommands(Function(q) Task.FromResult(False))
        Dim removed As FolderCommandResult = Await cmd.RemoveAsync(matchedPath)
        If removed Is Nothing OrElse Not removed.Done OrElse
           (removed.Outcome IsNot Nothing AndAlso
            (removed.Outcome.Kind <> ServeOutcomeKind.Applied OrElse Not String.IsNullOrEmpty(removed.Outcome.Refused))) Then
            Return CommandResponse.ForReason(requestId, CommandReasons.OperationFailed, ShareManagerCommandText.Failed())
        End If
        Dim pubSettings As ExchangePublishSettings = If(ExchangeDeviceHost.Current?.Publisher?.Settings, ExchangePublishSettings.CreateDefault())
        pubSettings.RemovePublishedFolder(matchedPath)
        Dim data As New JsonObject()
        data.Add("folder", matchedPath)
        data.Add("removed", True)
        Return CommandResponse.Done(requestId, ShareManagerCommandText.ShareRemoved(matchedPath), data)
    End Function

    ''' <summary>One safe object per active broadcast (HTTP worker broadcasts and any active live broadcast). Never includes
    ''' <c>Token</c>, <c>Password</c> or <c>HostPath</c>.</summary>
    Friend Function BroadcastListData(httpBroadcasts As IEnumerable(Of WorkerBroadcast), liveState As LiveProducerState) As JsonObject
        Dim items As New List(Of Object)()
        If httpBroadcasts IsNot Nothing Then
            For Each b As WorkerBroadcast In httpBroadcasts
                If b Is Nothing OrElse String.IsNullOrEmpty(b.Id) Then Continue For
                Dim row As New JsonObject()
                row.Add("id", b.Id)
                row.Add("source", ShareManagerCommandTable.BroadcastSourceHttp)
                row.Add("kind", If(b.Kind, String.Empty))
                row.Add("mediaKind", If(b.MediaKind, String.Empty))
                row.Add("title", If(b.Title, String.Empty))
                row.Add("itemCount", b.ItemCount)
                row.Add("expiresAt", If(b.ExpiresAt, String.Empty))
                row.Add("expired", b.Expired)
                items.Add(row)
            Next
        End If
        If liveState IsNot Nothing AndAlso liveState.Running AndAlso Not String.IsNullOrEmpty(liveState.BroadcastId) Then
            Dim liveRow As New JsonObject()
            liveRow.Add("id", liveState.BroadcastId)
            liveRow.Add("source", ShareManagerCommandTable.BroadcastSourceLive)
            liveRow.Add("kind", ShareManagerCommandTable.BroadcastSourceLive)
            liveRow.Add("title", liveState.DisplayTitle())
            liveRow.Add("running", True)
            liveRow.Add("listeners", CLng(Math.Max(0, liveState.Listeners)))
            liveRow.Add("uploadBytesPerSecond", Math.Max(0L, liveState.UploadBytesPerSecond))
            items.Add(liveRow)
        End If
        Dim data As New JsonObject()
        data.Add("broadcasts", items)
        Return data
    End Function

    Friend Async Function BroadcastListResponseAsync(requestId As String) As Task(Of CommandResponse)
        Dim liveState As LiveProducerState = If(LiveBroadcastHost.Offered(), LiveBroadcastHost.CurrentState(), Nothing)
        Dim httpList As IEnumerable(Of WorkerBroadcast) = Nothing
        If WorkerProcess.IsAvailable() Then
            Dim status As WorkerStatus = Await ShareController.GetStatusAsync()
            If status Is Nothing Then
                If ServerFeatures.IsEnabled() AndAlso (liveState Is Nothing OrElse Not liveState.Running) Then
                    Return New CommandResponse With {.RequestId = requestId, .Status = CommandStatus.Failed,
                                                     .ExitCode = CommandExit.Failed, .Message = ShareManagerCommandText.WorkerSilent()}
                End If
            ElseIf BroadcastController.IsSupported(status) Then
                Dim listResp As WorkerResponse = Await BroadcastController.ListBroadcastsAsync()
                If listResp Is Nothing OrElse Not listResp.Ok Then
                    Return New CommandResponse With {.RequestId = requestId, .Status = CommandStatus.Failed,
                                                     .ExitCode = CommandExit.Failed, .Message = ShareManagerCommandText.WorkerSilent()}
                End If
                httpList = listResp.Broadcasts
            End If
        End If
        Dim data As JsonObject = BroadcastListData(httpList, liveState)
        Dim count As Integer = CountOf(data, "broadcasts")
        Return CommandResponse.Done(requestId, ShareManagerCommandText.BroadcastCount(count), data)
    End Function

    Friend Async Function BroadcastStopResponseAsync(requestId As String, id As String) As Task(Of CommandResponse)
        Dim cleaned As String = If(id, String.Empty).Trim()
        If cleaned.Length = 0 Then
            Return CommandResponse.ForReason(requestId, CommandReasons.BadArgument, ShareManagerCommandText.BadValue("id"))
        End If
        If LiveBroadcastHost.Offered() Then
            Dim liveState As LiveProducerState = LiveBroadcastHost.CurrentState()
            If liveState IsNot Nothing AndAlso liveState.Running AndAlso
               String.Equals(liveState.BroadcastId, cleaned, StringComparison.OrdinalIgnoreCase) Then
                Dim stoppedId As String = liveState.BroadcastId
                LiveBroadcastHost.StopOnAir()
                Dim liveData As New JsonObject()
                liveData.Add("id", stoppedId)
                liveData.Add("source", ShareManagerCommandTable.BroadcastSourceLive)
                liveData.Add("stopped", True)
                Return CommandResponse.Done(requestId, ShareManagerCommandText.BroadcastStopped(stoppedId), liveData)
            End If
        End If
        If WorkerProcess.IsAvailable() Then
            Dim status As WorkerStatus = Await ShareController.GetStatusAsync()
            If status IsNot Nothing AndAlso BroadcastController.IsSupported(status) Then
                Dim resp As WorkerResponse = Await BroadcastController.RevokeBroadcastAsync(cleaned)
                If resp IsNot Nothing AndAlso resp.Ok Then
                    Dim httpData As New JsonObject()
                    httpData.Add("id", cleaned)
                    httpData.Add("source", ShareManagerCommandTable.BroadcastSourceHttp)
                    httpData.Add("stopped", True)
                    Return CommandResponse.Done(requestId, ShareManagerCommandText.BroadcastStopped(cleaned), httpData)
                End If
            End If
        End If
        Return CommandResponse.ForReason(requestId, CommandReasons.TargetMissing, ShareManagerCommandText.BroadcastNotFound(cleaned))
    End Function

    ' --- shared -----------------------------------------------------------------------------------------

    Private Function CountOf(data As JsonObject, member As String) As Integer
        Dim value As Object = Nothing
        Dim items As List(Of Object) = Nothing
        If data.TryGet(member, value) Then items = TryCast(value, List(Of Object))
        Return If(items Is Nothing, 0, items.Count)
    End Function

End Module
