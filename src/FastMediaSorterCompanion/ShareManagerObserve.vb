Option Strict On
Option Explicit On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion.AppCommands

''' <summary>
''' The observe verbs of the Share Manager (ticket L0319, APP-COMMANDS 0.1 rules 1, 9, 12, 13): <c>share list</c>,
''' <c>schedule list</c>, <c>exchange status</c> and <c>disk list</c> (FMSWIN-1158). Each answer is a documented object whose
''' member names a test fixes, built by a pure function from the program's own data and written here and nowhere else - so the
''' one place that decides what may leave the program in an answer is this file.
'''
''' What an answer NEVER carries: a password, a PIN, a token, a key, a fingerprint, the address of a peer, a
''' user name, a device id, a file name. An error text leaves in two places only (FMSWIN-1158), both of the class that reads
''' user data: why the sharing server did not start (<c>share list</c>) and why disk sharing or one disk fails
''' (<c>disk list</c>). <c>status</c>, of the safe class, gets the closed kind token and the port and no text. For
''' <c>exchange status</c>, REMOTE-CONTROL 0.23 rule 29 publishes the server endpoint (<c>&lt;host&gt;:&lt;port&gt;</c>)
''' beside <c>connected</c>, <c>since</c> and <c>functions</c>.
''' The builders therefore take only the members they publish (a shared folder's path and
''' writable flag, an operation's name, endpoints, schedule and tokens, the facts of an exchange status)
''' and never serialise a source object: the worker's status and an exchange status carry members that must stay out.
''' All of them only READ: no window, no network call, no operation run, no scheduler started.
''' </summary>
Friend Module ShareManagerObserve

    Private Const SharesFileName As String = "shares.json"
    Private Const DiskSharesFileName As String = "diskshares.json"
    Private Const WorkerSettingsFileName As String = "settings.json"

    ' --- why sharing is down (FMSWIN-1158) --------------------------------------------------------------

    ''' <summary>The last failed start of the sharing server: the closed kind token (<see cref="StartErrorKinds"/>), the port it
    ''' was to listen on and the worker's own text. All empty while the server runs, when nothing failed, and when no status
    ''' could be read.</summary>
    Friend Structure StartFailure
        Public Kind As String
        Public Port As Integer
        Public Text As String
    End Structure

    Friend Function StartFailureOf(status As WorkerStatus) As StartFailure
        Dim failure As New StartFailure With {.Kind = StartErrorKinds.None, .Port = 0, .Text = ""}
        If status Is Nothing OrElse status.Running Then Return failure
        Dim kind As String = ShareController.StartErrorKindOf(status)
        If String.IsNullOrEmpty(kind) Then Return failure
        failure.Kind = kind
        failure.Port = Math.Max(0, status.DesiredPort)
        failure.Text = DiskSharing.SafeError(status.LastStartError)
        Return failure
    End Function

    ''' <summary>The two members <c>status</c> and <c>share list</c> share; the text is added by <c>share list</c> alone.</summary>
    Friend Sub AddStartFailure(data As JsonObject, failure As StartFailure)
        data.Add("lastStartErrorKind", If(failure.Kind, ""))
        data.Add("lastStartErrorPort", failure.Port)
    End Sub

    ''' <summary>The worker's status for <c>status</c>: read without ever starting a worker, Nothing when none answers in time.
    ''' The wait is short because <c>status</c> itself is bounded at two seconds.</summary>
    Friend Async Function ReadStartFailureAsync() As Task(Of StartFailure)
        If Not WorkerProcess.IsAvailable() Then Return StartFailureOf(Nothing)
        Dim resp As WorkerResponse = Await Task.Run(Function() WorkerProcess.TryGetStatus(800))
        Return StartFailureOf(If(resp IsNot Nothing AndAlso resp.Ok, resp.Status, Nothing))
    End Function

    ' --- share list -------------------------------------------------------------------------------------

    ''' <summary>One object per folder this program shares (the ones the window lists): the folder's path, whether the server
    ''' serves it now and whether it accepts uploads; beside them why the server did not start. Nothing else of the worker's
    ''' record is read.</summary>
    Friend Function ShareListData(roots As IEnumerable(Of ShareFolder), serving As Boolean,
                                  Optional failure As StartFailure = Nothing) As JsonObject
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
        AddStartFailure(data, failure)
        data.Add("lastStartError", If(failure.Text, ""))
        Return data
    End Function

    ''' <summary>The answer of <c>share list</c> in the running manager: the worker's status read without ever starting a worker.
    ''' With the sharing payload not installed, sharing never turned on at this PC, or sharing turned on while the worker is asleep
    ''' by design (no service host, never started, never answered in this session, no persisted shares, disks or broadcast policy),
    ''' nothing is shared (an empty list, the truth); a worker that should answer and does not, or refuses/fails, stays a failure
    ''' (<c>exitCode</c> 1), never an empty list that would read as "nothing shared".</summary>
    Friend Async Function ShareListResponseAsync(requestId As String) As Task(Of CommandResponse)
        If Not WorkerProcess.IsAvailable() Then
            Return CommandResponse.Done(requestId, ShareManagerCommandText.SharedFolders(0), ShareListData(Nothing, False))
        End If
        Dim resp As WorkerResponse = Await Task.Run(Function() WorkerProcess.TryGetStatus(2000))
        If resp Is Nothing Then
            If IsWorkerAsleepByDesign() Then
                Return CommandResponse.Done(requestId, ShareManagerCommandText.SharedFolders(0), ShareListData(Nothing, False))
            End If
            Return WorkerSilentResponse(requestId)
        End If
        If Not resp.Ok OrElse resp.Status Is Nothing Then Return WorkerSilentResponse(requestId)
        Dim data As JsonObject = ShareListData(resp.Status.Roots, resp.Status.Running, StartFailureOf(resp.Status))
        Dim count As Integer = CountOf(data, "shares")
        Return CommandResponse.Done(requestId, ShareManagerCommandText.SharedFolders(count), data)
    End Function

    ' --- disk list (FMSWIN-1158) ------------------------------------------------------------------------

    Friend Const DiskReasonNotInstalled As String = "the sharing component is not installed"
    Friend Const DiskReasonNotRunning As String = "the sharing worker is not running"
    Friend Const DiskReasonNotOffered As String = "the sharing worker does not offer disk sharing"

    ''' <summary>Whether shared <c>.fdd</c> disks can be served here, why not, and the disks. No container id, no stored-key
    ''' flag and no password reaches the answer.</summary>
    Friend Function DiskListData(available As Boolean, reason As String, disks As IEnumerable(Of SharedDisk)) As JsonObject
        Dim rows As New List(Of Object)()
        If disks IsNot Nothing Then
            For Each disk As SharedDisk In disks
                If disk Is Nothing Then Continue For
                Dim row As New JsonObject()
                row.Add("path", If(disk.ContainerPath, ""))
                row.Add("name", If(disk.RootName, ""))
                row.Add("state", If(disk.State, ""))
                row.Add("holder", If(disk.Holder, ""))
                row.Add("readOnly", disk.[ReadOnly])
                row.Add("autostart", disk.Autostart)
                row.Add("error", DiskSharing.SafeError(disk.ErrorMessage))
                rows.Add(row)
            Next
        End If
        Dim data As New JsonObject()
        data.Add("available", available)
        data.Add("reason", If(reason, ""))
        data.Add("disks", rows)
        Return data
    End Function

    ''' <summary>Why this status offers no disk sharing: the worker's own reason, or the fixed sentence when it gave none.</summary>
    Friend Function DiskRefusalReason(status As WorkerStatus) As String
        Dim reason As String = DiskSharing.SafeError(status?.DiskSharingError)
        Return If(reason.Length > 0, reason, DiskReasonNotOffered)
    End Function

    ''' <summary>The answer of <c>disk list</c> in the running manager: reads the worker without ever starting one. "Not
    ''' available" is an answer (exit 0); a worker that should answer and does not stays a failure.</summary>
    Friend Async Function DiskListResponseAsync(requestId As String) As Task(Of CommandResponse)
        If Not WorkerProcess.IsAvailable() Then Return DisksUnavailable(requestId, DiskReasonNotInstalled)
        Dim resp As WorkerResponse = Await Task.Run(Function() WorkerProcess.TryGetStatus(2000))
        If resp Is Nothing Then
            If IsWorkerAsleepByDesign() Then Return DisksUnavailable(requestId, DiskReasonNotRunning)
            Return WorkerSilentResponse(requestId)
        End If
        If Not resp.Ok OrElse resp.Status Is Nothing Then Return WorkerSilentResponse(requestId)
        If Not DiskSharing.Supported(resp.Status) Then Return DisksUnavailable(requestId, DiskRefusalReason(resp.Status))
        Dim listed As List(Of SharedDisk) = DiskSharing.DisksOf(
            Await DiskSharing.SendAsync(New WorkerRequest With {.type = "disk-list"}))
        If listed Is Nothing Then Return WorkerSilentResponse(requestId)
        Return CommandResponse.Done(requestId, ShareManagerCommandText.SharedDisks(listed.Count), DiskListData(True, "", listed))
    End Function

    Private Function DisksUnavailable(requestId As String, reason As String) As CommandResponse
        Return CommandResponse.Done(requestId, ShareManagerCommandText.DisksUnavailable(reason), DiskListData(False, reason, Nothing))
    End Function

    ' --- file received-folder ---------------------------------------------------------------------------

    ''' <summary>The answer of <c>file received-folder</c>, the same in a running manager and in the one-shot process: the folder
    ''' the received files land in (<see cref="ClipboardSettings.ReceivedFolder"/>). The message is the path itself, so the plain
    ''' output is usable as it is. It reads the setting and nothing else.</summary>
    Friend Function ReceivedFolderResponse(requestId As String) As CommandResponse
        Dim folder As String = ClipboardSettings.ReceivedFolder()
        Dim data As New JsonObject()
        data.Add("folder", folder)
        Return CommandResponse.Done(requestId, folder, data)
    End Function

    ' --- schedule list ----------------------------------------------------------------------------------

    Friend Function ActionToken(action As ScheduledAction) As String
        Return ScheduledCommandLogic.ActionToken(action)
    End Function

    Friend Function ResultToken(outcome As ScheduledRunOutcome) As String
        Return ScheduledCommandLogic.ResultToken(outcome)
    End Function

    Friend Function NextRunText(op As ScheduledOperation, now As DateTime, zone As TimeZoneInfo) As String
        Return ScheduledCommandLogic.NextRunText(op, now, zone)
    End Function

    ''' <summary>The data of <c>schedule list</c>; the rows and their member names are the library's (FMSWIN-0964).</summary>
    Friend Function ScheduleListData(operations As IEnumerable(Of ScheduledOperation), now As DateTime, zone As TimeZoneInfo) As JsonObject
        Dim list As New List(Of Object)()
        For Each row As ScheduledOperationRow In ScheduledCommandLogic.ListRows(operations, now, zone)
            list.Add(ShareManagerScheduleCli.ToJson(row.Members()))
        Next
        Dim data As New JsonObject()
        data.Add("operations", list)
        Return data
    End Function

    ''' <summary>The answer of <c>schedule list</c>, the same in a running manager and in the one-shot process that has no manager:
    ''' read the operation files and answer. It constructs no engine, arms no timer and runs nothing.</summary>
    Friend Function ScheduleListResponse(requestId As String) As CommandResponse
        ' Rule 12: with scheduling off the store folder is never read or created.
        Dim off As CommandResponse = ShareManagerScheduleCli.CheckInstalled(requestId, "schedule list")
        If off IsNot Nothing OrElse Not ScheduledHost.IsOffered() Then Return off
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

    ''' <summary>True when remote commands are effectively listening (strict switch on OR personal mode with a valid non-guest circle). Pure dormant read.</summary>
    Friend Function IsRemoteListeningEffective() As Boolean
        If ExchangeCommandSwitches.ShareManager.IsOn Then Return True
        If ExchangeAccessModes.ShareManager.Mode <> RemoteControlAccessMode.Personal Then Return False
        Dim account As ExchangeAccount = ExchangeAccountStore.CreateDefault().Load()
        If account IsNot Nothing AndAlso String.Equals(account.AccountKind, "guest", StringComparison.Ordinal) Then Return False
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent IsNot Nothing Then Return agent.IsPersonalCircleActive()
        Dim circleStore As New ExchangeCircleStore(ExchangeCredentialStore.CreateDefault().FolderPath)
        If Not circleStore.Exists() Then Return False
        Dim state As ExchangeCircleState = Nothing
        If Not circleStore.TryLoad(state) OrElse state Is Nothing Then Return False
        state.Dispose()
        Return True
    End Function

    ''' <summary>Reads the Share Manager's active exchange functions without opening connections or starting engines.</summary>
    Friend Function CurrentExchangeFunctions(configured As Boolean) As IReadOnlyList(Of String)
        Dim gateOpen As Boolean = ExchangeFeatures.IsEnabled()
        Dim commandsOn As Boolean = gateOpen AndAlso IsRemoteListeningEffective()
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
        Dim resp As WorkerResponse = Await Task.Run(Function() WorkerProcess.TryGetStatus(2000))
        If resp Is Nothing Then
            If IsWorkerAsleepByDesign() Then
                Return CommandResponse.ForReason(requestId, CommandReasons.TargetMissing, ShareManagerCommandText.ShareNotFound(cleaned))
            End If
            Return WorkerSilentResponse(requestId)
        End If
        If Not resp.Ok OrElse resp.Status Is Nothing Then Return WorkerSilentResponse(requestId)
        Dim status As WorkerStatus = resp.Status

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
            Dim resp As WorkerResponse = Await Task.Run(Function() WorkerProcess.TryGetStatus(2000))
            Dim status As WorkerStatus = If(resp IsNot Nothing AndAlso resp.Ok, resp.Status, Nothing)
            If status Is Nothing Then
                Dim asleep As Boolean = resp Is Nothing AndAlso IsWorkerAsleepByDesign()
                If Not asleep AndAlso (liveState Is Nothing OrElse Not liveState.Running) Then
                    Return WorkerSilentResponse(requestId)
                End If
            ElseIf BroadcastController.IsSupported(status) Then
                Dim listResp As WorkerResponse = Await BroadcastController.ListBroadcastsAsync()
                If listResp Is Nothing OrElse Not listResp.Ok Then
                    Return WorkerSilentResponse(requestId)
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

    Private Function WorkerSilentResponse(requestId As String) As CommandResponse
        Return New CommandResponse With {.RequestId = requestId, .Status = CommandStatus.Failed,
                                         .ExitCode = CommandExit.Failed, .Message = ShareManagerCommandText.WorkerSilent()}
    End Function

    ''' <summary>Pure decision for a silent worker (no answer on the control pipe): True only when nothing expects the worker to be
    ''' running right now (no refusal or pipe problem, and either server features are off or this is a user-session manager that
    ''' has never started the worker, never heard from it in this session, and has no persisted shares, disks or broadcast policy).</summary>
    Friend Function WorkerExpectedAsleep(serverFeaturesEnabled As Boolean, serviceHost As Boolean,
                                          workerEverStarted As Boolean, workerAnsweredInSession As Boolean,
                                          hasPersistedWork As Boolean, hasRefusalOrProblem As Boolean) As Boolean
        If hasRefusalOrProblem Then Return False
        If Not serverFeaturesEnabled Then Return True
        Return Not (serviceHost OrElse workerEverStarted OrElse workerAnsweredInSession OrElse hasPersistedWork)
    End Function

    ''' <summary>Checks whether the worker's state directory holds persisted shares, disk shares or an enabled broadcast gateway.
    ''' Fails closed (True) on an empty directory path, unreadable files or malformed JSON so a broken state never reads as empty.</summary>
    Friend Function HasPersistedWorkerWork(stateDir As String) As Boolean
        If String.IsNullOrWhiteSpace(stateDir) Then Return True
        Try
            Dim missing As Boolean = False
            Dim sharesText As String = ReadOptionalFile(Path.Combine(stateDir, SharesFileName), missing)
            If Not missing AndAlso HasPersistedSharesJson(sharesText) Then Return True
            Dim disksText As String = ReadOptionalFile(Path.Combine(stateDir, DiskSharesFileName), missing)
            If Not missing AndAlso HasPersistedDisksJson(disksText) Then Return True
            Dim settingsText As String = ReadOptionalFile(Path.Combine(stateDir, WorkerSettingsFileName), missing)
            If Not missing AndAlso HasPersistedBroadcastEnabledJson(settingsText) Then Return True
            Return False
        Catch
            Return True
        End Try
    End Function

    Friend Function HasPersistedSharesJson(json As String) As Boolean
        If String.IsNullOrWhiteSpace(json) Then Return True
        Try
            Using doc As JsonDocument = JsonDocument.Parse(json)
                If doc.RootElement.ValueKind = JsonValueKind.Null Then Return False
                If doc.RootElement.ValueKind = JsonValueKind.Array Then Return doc.RootElement.GetArrayLength() > 0
                Return True
            End Using
        Catch ex As JsonException
            Return True
        End Try
    End Function

    Friend Function HasPersistedDisksJson(json As String) As Boolean
        If String.IsNullOrWhiteSpace(json) Then Return True
        Try
            Using doc As JsonDocument = JsonDocument.Parse(json)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return True
                Dim versionElement As JsonElement
                Dim version As Integer
                If Not TryGetPropertyIgnoreCase(root, "version", versionElement) OrElse
                   versionElement.ValueKind <> JsonValueKind.Number OrElse
                   Not versionElement.TryGetInt32(version) OrElse version <> 1 Then Return True
                Dim disksElement As JsonElement
                If Not TryGetPropertyIgnoreCase(root, "disks", disksElement) Then Return True
                If disksElement.ValueKind = JsonValueKind.Null Then Return False
                If disksElement.ValueKind = JsonValueKind.Array Then Return disksElement.GetArrayLength() > 0
                Return True
            End Using
        Catch ex As JsonException
            Return True
        End Try
    End Function

    Friend Function HasPersistedBroadcastEnabledJson(json As String) As Boolean
        If String.IsNullOrWhiteSpace(json) Then Return True
        Try
            Using doc As JsonDocument = JsonDocument.Parse(json)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return True
                Dim enabledElement As JsonElement
                If Not TryGetPropertyIgnoreCase(root, "broadcastEnabled", enabledElement) Then Return False
                If enabledElement.ValueKind = JsonValueKind.False Then Return False
                Return True
            End Using
        Catch ex As JsonException
            Return True
        End Try
    End Function

    Private Function IsWorkerAsleepByDesign() As Boolean
        Dim hasProblem As Boolean = WorkerProcess.LastRefusal IsNot Nothing OrElse
                                    WorkerProcess.LastProblem <> WorkerExchangeProblem.None
        If hasProblem Then Return False
        Dim featuresOn As Boolean = ServerFeatures.IsEnabled()
        If Not featuresOn Then Return True
        Dim serviceHost As Boolean = True
        Try
            serviceHost = ServerFeatures.IsSystemServiceHost() OrElse ServiceControl.IsServiceServing()
        Catch
            serviceHost = True
        End Try
        If serviceHost Then Return False
        Dim everStarted As Boolean = True
        Try
            Dim settings As New ShareSettings()
            settings.Load()
            everStarted = settings.WorkerEverStarted
        Catch
            everStarted = True
        End Try
        If everStarted Then Return False
        Dim answeredInSession As Boolean = ManagerSnapshotService.Instance.LastWorkerStatus IsNot Nothing
        If answeredInSession Then Return False
        Dim persistedWork As Boolean = True
        Try
            persistedWork = HasPersistedWorkerWork(WorkerStateDir.Resolve())
        Catch
            persistedWork = True
        End Try
        Return WorkerExpectedAsleep(featuresOn, serviceHost, everStarted, answeredInSession, persistedWork, hasProblem)
    End Function

    Private Function ReadOptionalFile(path As String, ByRef missing As Boolean) As String
        missing = False
        Try
            Return File.ReadAllText(path, Encoding.UTF8)
        Catch ex As FileNotFoundException
            missing = True
            Return String.Empty
        Catch ex As DirectoryNotFoundException
            missing = True
            Return String.Empty
        End Try
    End Function

    Private Function TryGetPropertyIgnoreCase(element As JsonElement, propertyName As String, ByRef found As JsonElement) As Boolean
        If element.TryGetProperty(propertyName, found) Then Return True
        For Each prop As JsonProperty In element.EnumerateObject()
            If String.Equals(prop.Name, propertyName, StringComparison.OrdinalIgnoreCase) Then
                found = prop.Value
                Return True
            End If
        Next
        Return False
    End Function

    Private Function CountOf(data As JsonObject, member As String) As Integer
        Dim value As Object = Nothing
        Dim items As List(Of Object) = Nothing
        If data.TryGet(member, value) Then items = TryCast(value, List(Of Object))
        Return If(items Is Nothing, 0, items.Count)
    End Function

End Module
