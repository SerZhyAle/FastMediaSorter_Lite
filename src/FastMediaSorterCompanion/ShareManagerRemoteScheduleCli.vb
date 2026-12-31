#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion.AppCommands
Imports Sza.AppCommandsKit

' CLI argument validation and dispatch for `schedule remote-places`, `schedule remote-list`,
' `schedule remote-save`, `schedule remote-delete`, `schedule remote-run`, and `schedule remote-history` (FMSWIN-0887).

Friend Module ShareManagerRemoteScheduleCli

    Friend Const PlacesVerb As String = "schedule remote-places"
    Friend Const ListVerb As String = "schedule remote-list"
    Friend Const SaveVerb As String = "schedule remote-save"
    Friend Const DeleteVerb As String = "schedule remote-delete"
    Friend Const RunVerb As String = "schedule remote-run"
    Friend Const HistoryVerb As String = "schedule remote-history"

    Friend Const DefaultTimeoutSeconds As Integer = 90
    Friend Const MinTimeoutSeconds As Integer = 1
    Friend Const MaxTimeoutSeconds As Integer = 90
    Friend Const MaxHistoryLimit As Integer = 50
    Friend Const DefaultHistoryLimit As Integer = 20

    Friend Function IsRemoteScheduleVerb(verb As String) As Boolean
        Select Case verb
            Case PlacesVerb, ListVerb, SaveVerb, DeleteVerb, RunVerb, HistoryVerb
                Return True
            Case Else
                Return False
        End Select
    End Function

    Friend Function ValidateArguments(parsed As AppParsedCommand, ByRef refusal As AppCommandRefusal,
                                      Optional currentDirectory As String = Nothing,
                                      Optional checkFileExists As Boolean = True) As Boolean
        refusal = Nothing
        If parsed Is Nothing OrElse parsed.Command Is Nothing Then Return True
        Dim verb As String = parsed.Command.Name
        If Not IsRemoteScheduleVerb(verb) Then Return True

        Dim dev As String = parsed.Value("device")
        If String.IsNullOrWhiteSpace(dev) Then
            refusal = Bad("--device")
            Return False
        End If

        If parsed.Has("request-id") Then
            Dim reqId As String = parsed.Value("request-id")
            If Not RemoteSchedulePayload.IsValidRequestId(If(reqId, String.Empty).Trim()) Then
                refusal = Bad("--request-id")
                Return False
            End If
        End If

        If parsed.Has("timeout") Then
            Dim timeoutSec As Integer
            If Not Integer.TryParse(parsed.Value("timeout"), NumberStyles.Integer, CultureInfo.InvariantCulture, timeoutSec) OrElse
               timeoutSec < MinTimeoutSeconds OrElse timeoutSec > MaxTimeoutSeconds Then
                refusal = Bad("--timeout")
                Return False
            End If
        End If

        If parsed.Has("operation-id") Then
            Dim opId As String = If(parsed.Value("operation-id"), String.Empty).Trim()
            If Not RemoteSchedulePayload.IsValidRequestId(opId) Then
                refusal = Bad("--operation-id")
                Return False
            End If
        End If

        Select Case verb
            Case DeleteVerb, RunVerb
                If String.IsNullOrWhiteSpace(parsed.Value("operation-id")) Then
                    refusal = Missing("--operation-id")
                    Return False
                End If
                Return True

            Case HistoryVerb
                If String.IsNullOrWhiteSpace(parsed.Value("operation-id")) Then
                    refusal = Missing("--operation-id")
                    Return False
                End If
                If parsed.Has("last") Then
                    Dim lastVal As Integer
                    If Not Integer.TryParse(parsed.Value("last"), NumberStyles.Integer, CultureInfo.InvariantCulture, lastVal) OrElse
                       lastVal < 1 OrElse lastVal > MaxHistoryLimit Then
                        refusal = Bad("--last")
                        Return False
                    End If
                End If
                Return True

            Case SaveVerb
                Return ValidateSaveArguments(parsed, refusal, currentDirectory, checkFileExists)

            Case Else
                Return True
        End Select
    End Function

    Private Function ValidateSaveArguments(parsed As AppParsedCommand, ByRef refusal As AppCommandRefusal,
                                           currentDirectory As String, checkFileExists As Boolean) As Boolean
        Dim hasDefFile As Boolean = parsed.Has("definition-file")
        Dim hasAction As Boolean = parsed.Has("action")
        If hasDefFile AndAlso hasAction Then
            refusal = Bad("--definition-file")
            Return False
        End If

        If hasDefFile Then
            Dim rawPath As String = parsed.Value("definition-file")
            Dim baseDir As String = If(String.IsNullOrWhiteSpace(currentDirectory), Environment.CurrentDirectory, currentDirectory)
            Dim full As String = ResolveFullPath(baseDir, rawPath)
            If full Is Nothing Then
                refusal = Bad("--definition-file")
                Return False
            End If
            If checkFileExists Then
                If Directory.Exists(full) OrElse Not File.Exists(full) Then
                    refusal = Bad("--definition-file")
                    Return False
                End If
                Dim info As New FileInfo(full)
                If info.Length > ExchangeWire.MaxSchedulePayloadBytes Then
                    refusal = Bad("--definition-file")
                    Return False
                End If
                Dim rawJson As String = File.ReadAllText(full, Encoding.UTF8)
                Dim built As String = String.Empty
                If Not RemoteSchedulePayload.BuildSaveFromRawDefinition(parsed.Value("operation-id"), rawJson, built) Then
                    refusal = Bad("--definition-file")
                    Return False
                End If
            End If
            Return True
        End If

        Dim isCreate As Boolean = Not parsed.Has("operation-id") OrElse String.IsNullOrWhiteSpace(parsed.Value("operation-id"))
        Dim action As String = If(parsed.Value("action"), String.Empty).Trim().ToLowerInvariant()
        If isCreate AndAlso String.IsNullOrEmpty(action) Then
            refusal = Missing("--action")
            Return False
        End If

        If isCreate Then
            If String.IsNullOrWhiteSpace(parsed.Value("source-resource")) Then
                refusal = Missing("--source-resource")
                Return False
            End If
            If Not String.Equals(action, "delete", StringComparison.Ordinal) AndAlso
               String.IsNullOrWhiteSpace(parsed.Value("dest-resource")) Then
                refusal = Missing("--dest-resource")
                Return False
            End If
            If String.IsNullOrWhiteSpace(parsed.Value("at")) Then
                refusal = Missing("--at")
                Return False
            End If
            If Not parsed.Has("interval") Then
                refusal = Missing("--interval")
                Return False
            End If
        End If

        If parsed.Has("at") Then
            Dim dummyMin As Integer
            If Not ShareManagerScheduleCli.ResolveDailyMinutes(parsed.Value("at"), dummyMin) Then
                refusal = Bad("--at")
                Return False
            End If
        End If

        If parsed.Has("interval") Then
            Dim intervalMin As Integer
            If Not Integer.TryParse(parsed.Value("interval"), NumberStyles.Integer, CultureInfo.InvariantCulture, intervalMin) OrElse
               intervalMin < 15 Then
                refusal = Bad("--interval")
                Return False
            End If
        End If

        If parsed.Has("keep") Then
            Dim keepCount As Integer
            If Not Integer.TryParse(parsed.Value("keep"), NumberStyles.Integer, CultureInfo.InvariantCulture, keepCount) OrElse
               keepCount < ScheduledOperation.MinBackupKeepCount OrElse keepCount > ScheduledOperation.MaxBackupKeepCount Then
                refusal = Bad("--keep")
                Return False
            End If
        End If

        If parsed.Has("name") AndAlso If(parsed.Value("name"), String.Empty).Length > 80 Then
            refusal = Bad("--name")
            Return False
        End If

        If parsed.Has("file-types") Then
            Dim types As IReadOnlyList(Of String) = Nothing
            If Not TryParseFileTypes(parsed.Value("file-types"), types) Then
                refusal = Bad("--file-types")
                Return False
            End If
        End If

        If parsed.Has("source-path") AndAlso Not IsValidRelativeWirePath(parsed.Value("source-path")) Then
            refusal = Bad("--source-path")
            Return False
        End If
        If parsed.Has("dest-path") AndAlso Not IsValidRelativeWirePath(parsed.Value("dest-path")) Then
            refusal = Bad("--dest-path")
            Return False
        End If

        Return True
    End Function

    Friend Function ClientWaitBoundMs(parsed As AppParsedCommand) As Long
        If parsed Is Nothing OrElse parsed.Command Is Nothing Then Return 0L
        If Not IsRemoteScheduleVerb(parsed.Command.Name) Then Return 0L
        Dim sec As Integer = ResolveTimeoutSeconds(parsed)
        Return CLng(sec + 15) * 1000L
    End Function

    Private Function ResolveTimeoutSeconds(parsed As AppParsedCommand) As Integer
        If parsed IsNot Nothing AndAlso parsed.Has("timeout") Then
            Dim sec As Integer
            If Integer.TryParse(parsed.Value("timeout"), NumberStyles.Integer, CultureInfo.InvariantCulture, sec) AndAlso
               sec >= MinTimeoutSeconds AndAlso sec <= MaxTimeoutSeconds Then
                Return sec
            End If
        End If
        Return DefaultTimeoutSeconds
    End Function

    Friend Async Function ExecuteAsync(parsed As AppParsedCommand, workingDir As String, requestId As String,
                                       agent As ExchangeDeviceAgent, ct As CancellationToken) As Task(Of AppCommandResponse)
        Dim offered As Boolean = ExchangeFeatures.IsEnabled()
        Dim configured As Boolean = offered AndAlso ExchangeAccountStore.CreateDefault().IsConfigured()
        If Not offered OrElse Not configured Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, ShareManagerCommandText.ExchangeNotSetUp())
        End If
        If agent Is Nothing Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.NotRunning, ShareManagerCommandText.ForReason(AppCommandReason.NotRunning))
        End If

        Dim status As ExchangeDeviceStatus = agent.GetStatus()
        If status Is Nothing OrElse Not status.Configured Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, ShareManagerCommandText.ExchangeNotSetUp())
        End If
        If status.State <> ExchangeAgentState.Online Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, Localization.T("Поток управления с сервером не подключён."))
        End If

        Dim query As String = If(parsed.Value("device"), String.Empty).Trim()
        Dim fullDir As ExchangeDirectorySnapshot = agent.GetFullDirectory()
        Dim resolved As FileTargetResolution = ShareManagerFileCli.ResolveTargetDevice(fullDir.Devices, status.DeviceId, query)
        If resolved.Kind = FileTargetMatchKind.Ambiguous Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                                             Localization.TF("Найдено несколько устройств по запросу {0}: {1}", query, resolved.FormatCandidates()))
        End If

        Dim targetId As String = If(resolved.Kind = FileTargetMatchKind.Matched AndAlso resolved.Device IsNot Nothing,
                                    resolved.Device.DeviceId,
                                    query)
        Dim targetLabel As String = If(resolved.Kind = FileTargetMatchKind.Matched AndAlso resolved.Device IsNot Nothing AndAlso
                                       Not String.IsNullOrWhiteSpace(resolved.Device.DeviceName),
                                       resolved.Device.DeviceName,
                                       targetId)
        Dim wireReqId As String = If(parsed.Has("request-id"), If(parsed.Value("request-id"), String.Empty).Trim(), String.Empty)
        Dim timeoutMs As Integer = ResolveTimeoutSeconds(parsed) * 1000

        Select Case parsed.Command.Name
            Case PlacesVerb
                Dim reply As RemoteScheduleReply = Await agent.SendSchedulePlacesAsync(targetId, ct, wireReqId, timeoutMs).ConfigureAwait(False)
                If Not reply.Succeeded Then Return FailureResponse(requestId, targetId, targetLabel, reply, Nothing)
                Dim data As AppJsonValue = OkBaseData(targetId, targetLabel)
                Dim arr As AppJsonValue = AppCommandsProtocol.JsonArr()
                For Each p As RemoteSchedulePlace In reply.Places
                    Dim item As AppJsonValue = AppCommandsProtocol.JsonObj()
                    item.Add("deviceId", AppJsonValue.Text(p.DeviceId))
                    item.Add("resourceId", AppJsonValue.Text(p.ResourceId))
                    item.Add("name", AppJsonValue.Text(p.Name))
                    item.Add("readOnly", AppJsonValue.Flag(p.[ReadOnly]))
                    arr.Add(item)
                Next
                data.Add("places", arr)
                data.Add("truncated", AppJsonValue.Flag(reply.Truncated))
                Return AppCommandsProtocol.DoneResponse(requestId, Localization.TF("Доступных мест на {0}: {1}", targetLabel, reply.Places.Count), data)

            Case ListVerb
                Dim reply As RemoteScheduleReply = Await agent.SendScheduleListAsync(targetId, ct, wireReqId, timeoutMs).ConfigureAwait(False)
                If Not reply.Succeeded Then Return FailureResponse(requestId, targetId, targetLabel, reply, Nothing)
                Dim data As AppJsonValue = OkBaseData(targetId, targetLabel)
                Dim arr As AppJsonValue = AppCommandsProtocol.JsonArr()
                For Each op As RemoteScheduleOperation In reply.Operations
                    arr.Add(OperationToJson(op))
                Next
                data.Add("operations", arr)
                data.Add("truncated", AppJsonValue.Flag(reply.Truncated))
                Return AppCommandsProtocol.DoneResponse(requestId, Localization.TF("Операций на {0}: {1}", targetLabel, reply.Operations.Count), data)

            Case SaveVerb
                Dim opId As String = If(parsed.Value("operation-id"), String.Empty).Trim()
                Dim reply As RemoteScheduleReply
                Dim builtDef As RemoteScheduleDefinition = Nothing
                If parsed.Has("definition-file") Then
                    Dim baseDir As String = If(String.IsNullOrWhiteSpace(workingDir), Environment.CurrentDirectory, workingDir)
                    Dim full As String = ResolveFullPath(baseDir, parsed.Value("definition-file"))
                    If full Is Nothing OrElse Directory.Exists(full) OrElse Not File.Exists(full) Then
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, ShareManagerCommandText.BadValue("--definition-file"))
                    End If
                    Dim rawJson As String = File.ReadAllText(full, Encoding.UTF8)
                    reply = Await agent.SendScheduleSaveRawAsync(targetId, opId, rawJson, ct, wireReqId, timeoutMs).ConfigureAwait(False)
                Else
                    builtDef = BuildDefinitionFromArgs(parsed, targetId)
                    reply = Await agent.SendScheduleSaveAsync(targetId, opId, builtDef, ct, wireReqId, timeoutMs).ConfigureAwait(False)
                End If
                If Not reply.Succeeded Then Return FailureResponse(requestId, targetId, targetLabel, reply, builtDef)
                Dim data As AppJsonValue = OkBaseData(targetId, targetLabel)
                data.Add("operationId", AppJsonValue.Text(reply.OperationId))
                If reply.Operation IsNot Nothing Then
                    data.Add("operation", OperationToJson(reply.Operation))
                End If
                Return AppCommandsProtocol.DoneResponse(requestId, Localization.TF("Операция сохранена на устройстве {0}: {1}", targetLabel, reply.OperationId), data)

            Case DeleteVerb
                Dim opId As String = If(parsed.Value("operation-id"), String.Empty).Trim()
                Dim reply As RemoteScheduleReply = Await agent.SendScheduleDeleteAsync(targetId, opId, ct, wireReqId, timeoutMs).ConfigureAwait(False)
                If Not reply.Succeeded Then Return FailureResponse(requestId, targetId, targetLabel, reply, Nothing)
                Dim data As AppJsonValue = OkBaseData(targetId, targetLabel)
                data.Add("operationId", AppJsonValue.Text(opId))
                Return AppCommandsProtocol.DoneResponse(requestId, Localization.TF("Операция удалена на устройстве {0}.", targetLabel), data)

            Case RunVerb
                Dim opId As String = If(parsed.Value("operation-id"), String.Empty).Trim()
                Dim reply As RemoteScheduleReply = Await agent.SendScheduleRunAsync(targetId, opId, ct, wireReqId, timeoutMs).ConfigureAwait(False)
                If Not reply.Succeeded Then Return FailureResponse(requestId, targetId, targetLabel, reply, Nothing)
                Dim data As AppJsonValue = OkBaseData(targetId, targetLabel)
                data.Add("operationId", AppJsonValue.Text(opId))
                data.Add("started", AppJsonValue.Flag(reply.Started))
                Dim msg As String = If(reply.Started,
                                       Localization.TF("Запуск запрошен на устройстве {0}.", targetLabel),
                                       Localization.TF("На устройстве {0} эта операция уже выполняется.", targetLabel))
                Return AppCommandsProtocol.DoneResponse(requestId, msg, data)

            Case HistoryVerb
                Dim opId As String = If(parsed.Value("operation-id"), String.Empty).Trim()
                Dim limit As Integer = DefaultHistoryLimit
                If parsed.Has("last") Then
                    Integer.TryParse(parsed.Value("last"), NumberStyles.Integer, CultureInfo.InvariantCulture, limit)
                End If
                Dim reply As RemoteScheduleReply = Await agent.SendScheduleHistoryAsync(targetId, opId, limit, ct, wireReqId, timeoutMs).ConfigureAwait(False)
                If Not reply.Succeeded Then Return FailureResponse(requestId, targetId, targetLabel, reply, Nothing)
                Dim data As AppJsonValue = OkBaseData(targetId, targetLabel)
                data.Add("operationId", AppJsonValue.Text(opId))
                Dim arr As AppJsonValue = AppCommandsProtocol.JsonArr()
                For Each r As RemoteScheduleHistoryRun In reply.Runs
                    Dim item As AppJsonValue = AppCommandsProtocol.JsonObj()
                    item.Add("startedAt", AppJsonValue.Text(r.StartedAt))
                    item.Add("finishedAt", AppJsonValue.Text(r.FinishedAt))
                    item.Add("trigger", AppJsonValue.Text(r.Trigger))
                    item.Add("outcome", AppJsonValue.Text(r.Outcome))
                    item.Add("files", AppJsonValue.Number(r.Files))
                    item.Add("failed", AppJsonValue.Number(r.Failed))
                    If r.Reason.Length > 0 Then item.Add("reason", AppJsonValue.Text(r.Reason))
                    arr.Add(item)
                Next
                data.Add("runs", arr)
                Return AppCommandsProtocol.DoneResponse(requestId, Localization.TF("Записей истории на {0}: {1}", targetLabel, reply.Runs.Count), data)

            Case Else
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.UnknownVerb, ShareManagerCommandText.ForReason(AppCommandReason.UnknownVerb))
        End Select
    End Function

    Private Function FailureResponse(requestId As String, targetId As String, targetLabel As String,
                                     reply As RemoteScheduleReply, definition As RemoteScheduleDefinition) As AppCommandResponse
        Dim msg As String = ScheduledRemoteText.DescribeReplyFailure(reply, definition)
        Dim reasonToken As String = AppCommandReason.[Error]
        Select Case reply.Kind
            Case RemoteScheduleReplyKind.Timeout
                reasonToken = AppCommandReason.Timeout
            Case RemoteScheduleReplyKind.Offline, RemoteScheduleReplyKind.ServerUnsupported
                reasonToken = AppCommandReason.Network
            Case RemoteScheduleReplyKind.RefusedByServer
                If String.Equals(reply.Reason, "unavailable", StringComparison.OrdinalIgnoreCase) Then
                    reasonToken = AppCommandReason.Network
                End If
        End Select

        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("outcome", AppJsonValue.Text("refused"))
        data.Add("reason", AppJsonValue.Text(reply.Reason))
        If Not String.IsNullOrEmpty(reply.Member) Then data.Add("member", AppJsonValue.Text(reply.Member))
        data.Add("source", AppJsonValue.Text(SourceToken(reply.Kind)))
        data.Add("targetDeviceId", AppJsonValue.Text(targetId))
        data.Add("targetDeviceName", AppJsonValue.Text(targetLabel))

        Return New AppCommandResponse With {
            .SchemaVersion = AppCommandLines.SchemaVersion, .RequestId = requestId,
            .Status = AppCommandsProtocol.FmsReasonTable.Resolve(reasonToken).AnswerStatus,
            .ExitCode = AppCommandsProtocol.FmsReasonTable.Resolve(reasonToken).ExitCode,
            .Reason = reasonToken,
            .Message = msg,
            .Data = data}
    End Function

    Private Function SourceToken(kind As RemoteScheduleReplyKind) As String
        Select Case kind
            Case RemoteScheduleReplyKind.RefusedByTarget : Return "target"
            Case RemoteScheduleReplyKind.RefusedByServer, RemoteScheduleReplyKind.ServerUnsupported : Return "server"
            Case Else : Return "local"
        End Select
    End Function

    Private Function OkBaseData(targetId As String, targetLabel As String) As AppJsonValue
        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("outcome", AppJsonValue.Text("ok"))
        data.Add("targetDeviceId", AppJsonValue.Text(targetId))
        data.Add("targetDeviceName", AppJsonValue.Text(targetLabel))
        Return data
    End Function

    Private Function OperationToJson(op As RemoteScheduleOperation) As AppJsonValue
        Dim root As AppJsonValue = AppCommandsProtocol.JsonObj()
        root.Add("operationId", AppJsonValue.Text(op.OperationId))
        Dim defObj As AppJsonValue = AppCommandsProtocol.JsonObj()
        Dim d As RemoteScheduleDefinition = op.Definition
        If d.Name IsNot Nothing Then defObj.Add("name", AppJsonValue.Text(d.Name))
        If d.Enabled.HasValue Then defObj.Add("enabled", AppJsonValue.Flag(d.Enabled.Value))
        If Not String.IsNullOrEmpty(d.Action) Then defObj.Add("action", AppJsonValue.Text(d.Action))
        If d.Source IsNot Nothing Then defObj.Add("source", LocationToJson(d.Source))
        If d.Destination IsNot Nothing Then defObj.Add("destination", LocationToJson(d.Destination))
        If d.FileTypes IsNot Nothing AndAlso d.FileTypes.Count > 0 Then
            If d.FileTypes.Count = 1 AndAlso String.Equals(d.FileTypes(0), "all", StringComparison.OrdinalIgnoreCase) Then
                defObj.Add("fileTypes", AppJsonValue.Text("all"))
            Else
                Dim ft As AppJsonValue = AppCommandsProtocol.JsonArr()
                For Each s As String In d.FileTypes
                    ft.Add(AppJsonValue.Text(s))
                Next
                defObj.Add("fileTypes", ft)
            End If
        End If
        If Not String.IsNullOrEmpty(d.TimeFilter) Then defObj.Add("timeFilter", AppJsonValue.Text(d.TimeFilter))
        If d.AtHour.HasValue AndAlso d.AtMinute.HasValue Then
            Dim atObj As AppJsonValue = AppCommandsProtocol.JsonObj()
            atObj.Add("hour", AppJsonValue.Number(d.AtHour.Value))
            atObj.Add("minute", AppJsonValue.Number(d.AtMinute.Value))
            defObj.Add("at", atObj)
        End If
        If d.IntervalMinutes.HasValue Then defObj.Add("intervalMinutes", AppJsonValue.Number(d.IntervalMinutes.Value))
        If Not String.IsNullOrEmpty(d.Conflict) Then defObj.Add("conflict", AppJsonValue.Text(d.Conflict))
        If d.DeleteOriginalsAfterVerify.HasValue Then defObj.Add("deleteOriginalsAfterVerify", AppJsonValue.Flag(d.DeleteOriginalsAfterVerify.Value))
        If d.KeepCount.HasValue Then defObj.Add("keepCount", AppJsonValue.Number(d.KeepCount.Value))
        If d.[Sealed].HasValue Then defObj.Add("sealed", AppJsonValue.Flag(d.[Sealed].Value))
        root.Add("definition", defObj)

        Dim stObj As AppJsonValue = AppCommandsProtocol.JsonObj()
        Dim st As RemoteScheduleState = op.State
        If Not String.IsNullOrEmpty(st.LastRunAt) Then stObj.Add("lastRunAt", AppJsonValue.Text(st.LastRunAt))
        If Not String.IsNullOrEmpty(st.LastSuccessAt) Then stObj.Add("lastSuccessAt", AppJsonValue.Text(st.LastSuccessAt))
        If Not String.IsNullOrEmpty(st.NextRunAt) Then stObj.Add("nextRunAt", AppJsonValue.Text(st.NextRunAt))
        stObj.Add("lastOutcome", AppJsonValue.Text(st.LastOutcome))
        stObj.Add("lastFileCount", AppJsonValue.Number(st.LastFileCount))
        stObj.Add("lastFailedCount", AppJsonValue.Number(st.LastFailedCount))
        stObj.Add("running", AppJsonValue.Flag(st.Running))
        stObj.Add("halt", AppJsonValue.Text(st.Halt))
        If st.HaltReason.Length > 0 Then stObj.Add("haltReason", AppJsonValue.Text(st.HaltReason))
        root.Add("state", stObj)
        Return root
    End Function

    Private Function LocationToJson(loc As RemoteScheduleLocation) As AppJsonValue
        Dim obj As AppJsonValue = AppCommandsProtocol.JsonObj()
        If loc.IsLocal Then
            obj.Add("kind", AppJsonValue.Text("local"))
            obj.Add("label", AppJsonValue.Text(loc.LocalLabel))
        Else
            obj.Add("deviceId", AppJsonValue.Text(loc.DeviceId))
            obj.Add("resourceId", AppJsonValue.Text(loc.ResourceId))
            obj.Add("path", AppJsonValue.Text(loc.Path))
        End If
        Return obj
    End Function

    Private Function BuildDefinitionFromArgs(parsed As AppParsedCommand, targetId As String) As RemoteScheduleDefinition
        Dim def As New RemoteScheduleDefinition()
        If parsed.Has("name") Then def.Name = parsed.Value("name")
        If parsed.Has("enabled") Then
            Dim enVal As String = If(parsed.Value("enabled"), String.Empty).Trim().ToLowerInvariant()
            If enVal = "true" Then def.Enabled = True
            If enVal = "false" Then def.Enabled = False
        End If
        If parsed.Has("action") Then def.Action = parsed.Value("action").Trim().ToLowerInvariant()
        If parsed.Has("source-resource") Then
            Dim srcDev As String = If(parsed.Has("source-device"), parsed.Value("source-device"), targetId)
            Dim srcPath As String = If(parsed.Has("source-path"), NormalizeRelativeWirePath(parsed.Value("source-path")), String.Empty)
            def.Source = New RemoteScheduleLocation(srcDev, parsed.Value("source-resource").Trim(), srcPath)
        End If
        If parsed.Has("dest-resource") Then
            Dim dstDev As String = If(parsed.Has("dest-device"), parsed.Value("dest-device"), targetId)
            Dim dstPath As String = If(parsed.Has("dest-path"), NormalizeRelativeWirePath(parsed.Value("dest-path")), String.Empty)
            def.Destination = New RemoteScheduleLocation(dstDev, parsed.Value("dest-resource").Trim(), dstPath)
        End If
        If parsed.Has("at") Then
            Dim mins As Integer
            If ShareManagerScheduleCli.ResolveDailyMinutes(parsed.Value("at"), mins) Then
                def.AtHour = mins \ 60
                def.AtMinute = mins Mod 60
            End If
        End If
        If parsed.Has("interval") Then
            Dim intervalMin As Integer
            If Integer.TryParse(parsed.Value("interval"), NumberStyles.Integer, CultureInfo.InvariantCulture, intervalMin) Then
                def.IntervalMinutes = intervalMin
            End If
        End If
        If parsed.Has("conflict") Then def.Conflict = parsed.Value("conflict").Trim().ToLowerInvariant()
        If parsed.Flag("verify-before-delete") Then def.DeleteOriginalsAfterVerify = True
        If parsed.Has("file-types") Then
            Dim types As IReadOnlyList(Of String) = Nothing
            If TryParseFileTypes(parsed.Value("file-types"), types) Then def.FileTypes = types
        End If
        If parsed.Has("time-filter") Then def.TimeFilter = parsed.Value("time-filter").Trim().ToLowerInvariant()
        If parsed.Has("name-mask") OrElse parsed.Has("exclude-mask") OrElse parsed.Flag("include-hidden") Then
            def.Conditions = New RemoteScheduleConditions()
            If parsed.Has("name-mask") Then def.Conditions.NameMask = parsed.Value("name-mask")
            If parsed.Has("exclude-mask") Then def.Conditions.ExcludeMask = parsed.Value("exclude-mask")
            If parsed.Flag("include-hidden") Then def.Conditions.IncludeHidden = True
        End If
        If parsed.Has("keep") Then
            Dim keepCount As Integer
            If Integer.TryParse(parsed.Value("keep"), NumberStyles.Integer, CultureInfo.InvariantCulture, keepCount) Then
                def.KeepCount = keepCount
            End If
        End If
        Return def
    End Function

    Private Function TryParseFileTypes(raw As String, ByRef list As IReadOnlyList(Of String)) As Boolean
        list = Nothing
        If String.IsNullOrWhiteSpace(raw) Then Return False
        Dim trimmed As String = raw.Trim().ToLowerInvariant()
        If String.Equals(trimmed, "all", StringComparison.Ordinal) Then
            list = New String() {"all"}
            Return True
        End If
        Dim parts As String() = trimmed.Split(New Char() {","c}, StringSplitOptions.RemoveEmptyEntries)
        If parts.Length = 0 Then Return False
        Dim result As New List(Of String)(parts.Length)
        For Each p As String In parts
            Dim item As String = p.Trim()
            Select Case item
                Case "images", "audio", "video", "documents"
                    If Not result.Contains(item) Then result.Add(item)
                Case Else
                    Return False
            End Select
        Next
        list = result.AsReadOnly()
        Return result.Count > 0
    End Function

    Private Function IsValidRelativeWirePath(raw As String) As Boolean
        If raw Is Nothing Then Return True
        Dim normalized As String = raw.Replace("\"c, "/"c).Trim()
        If normalized.StartsWith("/"c) Then Return False
        For Each seg As String In normalized.Split("/"c)
            If seg = "." OrElse seg = ".." Then Return False
        Next
        Return True
    End Function

    Private Function NormalizeRelativeWirePath(raw As String) As String
        If String.IsNullOrWhiteSpace(raw) Then Return String.Empty
        Return raw.Replace("\"c, "/"c).Trim().Trim("/"c)
    End Function

    Private Function ResolveFullPath(baseDir As String, raw As String) As String
        Try
            If String.IsNullOrWhiteSpace(raw) Then Return Nothing
            Return Path.GetFullPath(Path.Combine(baseDir, raw.Trim()))
        Catch
            Return Nothing
        End Try
    End Function

    Private Function Bad(token As String) As AppCommandRefusal
        Return AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, token, Nothing, AppExitCode.Usage)
    End Function

    Private Function Missing(token As String) As AppCommandRefusal
        Return AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailMissingArgument, token, Nothing, AppExitCode.Usage)
    End Function

End Module
#End If
