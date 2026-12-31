#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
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

' DEVICE-EXCHANGE 1.15 items FQ-FV: remote schedule requester wire models, payload codec,
' and sealed request/result correlation over ExchangeControlSession.
'
' No window, no registry, no user-facing strings, no scheduled-engine types: this file lives
' in src/Exchange/ so both the viewer glob and Share Manager compile it cleanly.
' A log line carries no token, key, device id, or request id.

Friend NotInheritable Class RemoteScheduleLocation

    Public ReadOnly Property DeviceId As String
    Public ReadOnly Property ResourceId As String
    Public ReadOnly Property Path As String
    Public ReadOnly Property IsLocal As Boolean
    Public ReadOnly Property LocalLabel As String

    Public Sub New(deviceId As String, resourceId As String, path As String,
                   Optional isLocal As Boolean = False, Optional localLabel As String = "")
        Me.DeviceId = If(deviceId, String.Empty)
        Me.ResourceId = If(resourceId, String.Empty)
        Me.Path = If(path, String.Empty)
        Me.IsLocal = isLocal
        Me.LocalLabel = If(localLabel, String.Empty)
    End Sub

End Class

Friend NotInheritable Class RemoteSchedulePlace

    Public ReadOnly Property DeviceId As String
    Public ReadOnly Property ResourceId As String
    Public ReadOnly Property Name As String
    Public ReadOnly Property [ReadOnly] As Boolean

    Public Sub New(deviceId As String, resourceId As String, name As String, [readOnly] As Boolean)
        Me.DeviceId = If(deviceId, String.Empty)
        Me.ResourceId = If(resourceId, String.Empty)
        Me.Name = If(name, String.Empty)
        Me.[ReadOnly] = [readOnly]
    End Sub

End Class

Friend NotInheritable Class RemoteScheduleConditions

    Public Property NameMask As String
    Public Property ExcludeMask As String
    Public Property MinAgeHours As Long?
    Public Property MaxAgeHours As Long?
    Public Property MinSizeBytes As Long?
    Public Property MaxSizeBytes As Long?
    Public Property IncludeHidden As Boolean?

End Class

Friend NotInheritable Class RemoteScheduleDefinition

    Public Property Name As String
    Public Property Enabled As Boolean?
    Public Property Action As String
    Public Property Source As RemoteScheduleLocation
    Public Property Destination As RemoteScheduleLocation
    Public Property FileTypes As IReadOnlyList(Of String)
    Public Property TimeFilter As String
    Public Property Conditions As RemoteScheduleConditions
    Public Property AtHour As Integer?
    Public Property AtMinute As Integer?
    Public Property IntervalMinutes As Integer?
    Public Property Conflict As String
    Public Property DeleteOriginalsAfterVerify As Boolean?
    Public Property KeepCount As Integer?
    Public Property [Sealed] As Boolean?
    ''' <summary>Optional extra JSON-encoded members for conformance/edge requests (values are raw JSON fragments).</summary>
    Public Property ExtraMembers As IReadOnlyDictionary(Of String, String)

End Class

' DEVICE-EXCHANGE 1.50 item JJ: the cause tokens of state.haltReason and runs[].reason.
Friend Module RemoteScheduleReasons

    Friend Const SourceMissing As String = "source-missing"
    Friend Const SourceUnreachable As String = "source-unreachable"
    Friend Const SourceDenied As String = "source-denied"
    Friend Const DestinationMissing As String = "destination-missing"
    Friend Const DestinationUnreachable As String = "destination-unreachable"
    Friend Const DestinationDenied As String = "destination-denied"
    Friend Const ResourceRemoved As String = "resource-removed"
    Friend Const PinRequired As String = "pin-required"
    Friend Const PermissionRequired As String = "permission-required"
    Friend Const DiskFull As String = "disk-full"
    Friend Const InvalidDefinition As String = "invalid-definition"

    ''' <summary>The token when it is one of the vocabulary, else "": an unknown cause is read as no cause.</summary>
    Friend Function Known(token As String) As String
        Select Case If(token, String.Empty)
            Case SourceMissing, SourceUnreachable, SourceDenied, DestinationMissing, DestinationUnreachable,
                 DestinationDenied, ResourceRemoved, PinRequired, PermissionRequired, DiskFull, InvalidDefinition
                Return token
            Case Else
                Return String.Empty
        End Select
    End Function

End Module

Friend NotInheritable Class RemoteScheduleState

    Public Property LastRunAt As String = String.Empty
    Public Property LastSuccessAt As String = String.Empty
    Public Property NextRunAt As String = String.Empty
    Public Property LastOutcome As String = "none"
    Public Property LastFileCount As Long
    Public Property LastFailedCount As Long
    Public Property Running As Boolean
    Public Property Halt As String = "none"
    Public Property HaltReason As String = String.Empty

End Class

Friend NotInheritable Class RemoteScheduleOperation

    Public ReadOnly Property OperationId As String
    Public ReadOnly Property Definition As RemoteScheduleDefinition
    Public ReadOnly Property State As RemoteScheduleState

    Public Sub New(operationId As String, definition As RemoteScheduleDefinition, state As RemoteScheduleState)
        Me.OperationId = If(operationId, String.Empty)
        Me.Definition = If(definition, New RemoteScheduleDefinition())
        Me.State = If(state, New RemoteScheduleState())
    End Sub

End Class

Friend NotInheritable Class RemoteScheduleHistoryRun

    Public ReadOnly Property StartedAt As String
    Public ReadOnly Property FinishedAt As String
    Public ReadOnly Property Trigger As String
    Public ReadOnly Property Outcome As String
    Public ReadOnly Property Files As Long
    Public ReadOnly Property Failed As Long
    Public ReadOnly Property Reason As String

    Public Sub New(startedAt As String, finishedAt As String, trigger As String,
                   outcome As String, files As Long, failed As Long, Optional reason As String = "")
        Me.StartedAt = If(startedAt, String.Empty)
        Me.FinishedAt = If(finishedAt, String.Empty)
        Me.Trigger = If(trigger, String.Empty)
        Me.Outcome = If(outcome, String.Empty)
        Me.Files = files
        Me.Failed = failed
        Me.Reason = If(reason, String.Empty)
    End Sub

End Class

Friend Enum RemoteScheduleReplyKind
    Ok = 0
    RefusedByTarget = 1
    RefusedByServer = 2
    Timeout = 3
    ServerUnsupported = 4
    Offline = 5
    MissingOwnKey = 6
    TargetUnsupported = 7
    TargetE2eMissing = 8
    TargetKeyChanged = 9
    SealedFailed = 10
    PayloadTooLarge = 11
    ProtocolError = 12
End Enum

Friend NotInheritable Class RemoteScheduleReply

    Public ReadOnly Property Kind As RemoteScheduleReplyKind
    Public ReadOnly Property RequestId As String
    Public ReadOnly Property TargetDeviceId As String
    Public ReadOnly Property Reason As String
    Public ReadOnly Property Member As String
    Public ReadOnly Property RawJson As String
    Public ReadOnly Property Places As IReadOnlyList(Of RemoteSchedulePlace)
    Public ReadOnly Property Operations As IReadOnlyList(Of RemoteScheduleOperation)
    Public ReadOnly Property OperationId As String
    Public ReadOnly Property Operation As RemoteScheduleOperation
    Public ReadOnly Property Started As Boolean
    Public ReadOnly Property Runs As IReadOnlyList(Of RemoteScheduleHistoryRun)
    Public ReadOnly Property Truncated As Boolean

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Kind = RemoteScheduleReplyKind.Ok
        End Get
    End Property

    Public Sub New(kind As RemoteScheduleReplyKind, requestId As String, targetDeviceId As String,
                   Optional reason As String = "", Optional member As String = "", Optional rawJson As String = "",
                   Optional places As IReadOnlyList(Of RemoteSchedulePlace) = Nothing,
                   Optional operations As IReadOnlyList(Of RemoteScheduleOperation) = Nothing,
                   Optional operationId As String = "", Optional operation As RemoteScheduleOperation = Nothing,
                   Optional started As Boolean = False,
                   Optional runs As IReadOnlyList(Of RemoteScheduleHistoryRun) = Nothing,
                   Optional truncated As Boolean = False)
        Me.Kind = kind
        Me.RequestId = If(requestId, String.Empty)
        Me.TargetDeviceId = If(targetDeviceId, String.Empty)
        Me.Reason = If(reason, String.Empty)
        Me.Member = If(member, String.Empty)
        Me.RawJson = If(rawJson, String.Empty)
        Me.Places = If(places, Array.Empty(Of RemoteSchedulePlace)())
        Me.Operations = If(operations, Array.Empty(Of RemoteScheduleOperation)())
        Me.OperationId = If(operationId, String.Empty)
        Me.Operation = operation
        Me.Started = started
        Me.Runs = If(runs, Array.Empty(Of RemoteScheduleHistoryRun)())
        Me.Truncated = truncated
    End Sub

    Public Shared Function Failure(kind As RemoteScheduleReplyKind, requestId As String, targetDeviceId As String,
                                   Optional reason As String = "", Optional member As String = "") As RemoteScheduleReply
        Return New RemoteScheduleReply(kind, requestId, targetDeviceId, reason, member)
    End Function

End Class

Friend Module RemoteSchedulePayload

    Friend Function IsValidRequestId(requestId As String) As Boolean
        If String.IsNullOrEmpty(requestId) OrElse requestId.Length > 64 Then Return False
        For Each ch As Char In requestId
            Dim ok As Boolean = (ch >= "A"c AndAlso ch <= "Z"c) OrElse
                                (ch >= "a"c AndAlso ch <= "z"c) OrElse
                                (ch >= "0"c AndAlso ch <= "9"c) OrElse
                                ch = "_"c OrElse ch = "-"c
            If Not ok Then Return False
        Next
        Return True
    End Function

    Friend Function BuildPlaces() As String
        Return "{""v"":1,""verb"":""places""}"
    End Function

    Friend Function BuildList() As String
        Return "{""v"":1,""verb"":""list""}"
    End Function

    Friend Function BuildDelete(operationId As String) As String
        Using ms As New MemoryStream()
            Using writer As New Utf8JsonWriter(ms)
                writer.WriteStartObject()
                writer.WriteNumber("v", 1)
                writer.WriteString("verb", "delete")
                writer.WriteString("operationId", If(operationId, String.Empty))
                writer.WriteEndObject()
            End Using
            Return Encoding.UTF8.GetString(ms.ToArray())
        End Using
    End Function

    Friend Function BuildRun(operationId As String) As String
        Using ms As New MemoryStream()
            Using writer As New Utf8JsonWriter(ms)
                writer.WriteStartObject()
                writer.WriteNumber("v", 1)
                writer.WriteString("verb", "run")
                writer.WriteString("operationId", If(operationId, String.Empty))
                writer.WriteEndObject()
            End Using
            Return Encoding.UTF8.GetString(ms.ToArray())
        End Using
    End Function

    Friend Function BuildHistory(operationId As String, Optional limit As Integer? = Nothing) As String
        Using ms As New MemoryStream()
            Using writer As New Utf8JsonWriter(ms)
                writer.WriteStartObject()
                writer.WriteNumber("v", 1)
                writer.WriteString("verb", "history")
                writer.WriteString("operationId", If(operationId, String.Empty))
                If limit.HasValue Then
                    writer.WriteNumber("limit", Math.Max(1, Math.Min(50, limit.Value)))
                End If
                writer.WriteEndObject()
            End Using
            Return Encoding.UTF8.GetString(ms.ToArray())
        End Using
    End Function

    Friend Function BuildSave(operationId As String, definition As RemoteScheduleDefinition) As String
        If definition Is Nothing Then Throw New ArgumentNullException(NameOf(definition))
        Using ms As New MemoryStream()
            Using writer As New Utf8JsonWriter(ms)
                writer.WriteStartObject()
                writer.WriteNumber("v", 1)
                writer.WriteString("verb", "save")
                If Not String.IsNullOrWhiteSpace(operationId) Then
                    writer.WriteString("operationId", operationId.Trim())
                End If
                writer.WriteStartObject("definition")
                If definition.Name IsNot Nothing Then writer.WriteString("name", definition.Name)
                If definition.Enabled.HasValue Then writer.WriteBoolean("enabled", definition.Enabled.Value)
                If Not String.IsNullOrEmpty(definition.Action) Then writer.WriteString("action", definition.Action)
                If definition.Source IsNot Nothing Then WriteLocation(writer, "source", definition.Source)
                If definition.Destination IsNot Nothing Then WriteLocation(writer, "destination", definition.Destination)
                If definition.FileTypes IsNot Nothing AndAlso definition.FileTypes.Count > 0 Then
                    If definition.FileTypes.Count = 1 AndAlso String.Equals(definition.FileTypes(0), "all", StringComparison.OrdinalIgnoreCase) Then
                        writer.WriteString("fileTypes", "all")
                    Else
                        writer.WriteStartArray("fileTypes")
                        For Each item As String In definition.FileTypes
                            If Not String.IsNullOrEmpty(item) Then writer.WriteStringValue(item)
                        Next
                        writer.WriteEndArray()
                    End If
                End If
                If Not String.IsNullOrEmpty(definition.TimeFilter) Then writer.WriteString("timeFilter", definition.TimeFilter)
                If definition.Conditions IsNot Nothing Then WriteConditions(writer, definition.Conditions)
                If definition.AtHour.HasValue AndAlso definition.AtMinute.HasValue Then
                    writer.WriteStartObject("at")
                    writer.WriteNumber("hour", definition.AtHour.Value)
                    writer.WriteNumber("minute", definition.AtMinute.Value)
                    writer.WriteEndObject()
                End If
                If definition.IntervalMinutes.HasValue Then writer.WriteNumber("intervalMinutes", definition.IntervalMinutes.Value)
                If Not String.IsNullOrEmpty(definition.Conflict) Then writer.WriteString("conflict", definition.Conflict)
                If definition.DeleteOriginalsAfterVerify.HasValue Then writer.WriteBoolean("deleteOriginalsAfterVerify", definition.DeleteOriginalsAfterVerify.Value)
                If definition.KeepCount.HasValue Then writer.WriteNumber("keepCount", definition.KeepCount.Value)
                If definition.[Sealed].HasValue Then writer.WriteBoolean("sealed", definition.[Sealed].Value)
                If definition.ExtraMembers IsNot Nothing Then
                    For Each kv As KeyValuePair(Of String, String) In definition.ExtraMembers
                        If String.IsNullOrEmpty(kv.Key) OrElse String.IsNullOrWhiteSpace(kv.Value) Then Continue For
                        writer.WritePropertyName(kv.Key)
                        writer.WriteRawValue(kv.Value)
                    Next
                End If
                writer.WriteEndObject()
                writer.WriteEndObject()
            End Using
            Return Encoding.UTF8.GetString(ms.ToArray())
        End Using
    End Function

    Friend Function BuildSaveFromRawDefinition(operationId As String, rawDefinitionJson As String, ByRef builtJson As String) As Boolean
        builtJson = String.Empty
        If String.IsNullOrWhiteSpace(rawDefinitionJson) Then Return False
        Try
            Using doc As JsonDocument = JsonDocument.Parse(rawDefinitionJson)
                If doc.RootElement.ValueKind <> JsonValueKind.Object Then Return False
                Using ms As New MemoryStream()
                    Using writer As New Utf8JsonWriter(ms)
                        writer.WriteStartObject()
                        writer.WriteNumber("v", 1)
                        writer.WriteString("verb", "save")
                        If Not String.IsNullOrWhiteSpace(operationId) Then
                            writer.WriteString("operationId", operationId.Trim())
                        End If
                        writer.WritePropertyName("definition")
                        doc.RootElement.WriteTo(writer)
                        writer.WriteEndObject()
                    End Using
                    builtJson = Encoding.UTF8.GetString(ms.ToArray())
                    Return True
                End Using
            End Using
        Catch ex As JsonException
            Return False
        End Try
    End Function

    Private Sub WriteLocation(writer As Utf8JsonWriter, propName As String, loc As RemoteScheduleLocation)
        writer.WriteStartObject(propName)
        writer.WriteString("deviceId", loc.DeviceId)
        writer.WriteString("resourceId", loc.ResourceId)
        writer.WriteString("path", loc.Path)
        writer.WriteEndObject()
    End Sub

    Private Sub WriteConditions(writer As Utf8JsonWriter, cond As RemoteScheduleConditions)
        writer.WriteStartObject("conditions")
        If cond.NameMask IsNot Nothing Then writer.WriteString("nameMask", cond.NameMask)
        If cond.ExcludeMask IsNot Nothing Then writer.WriteString("excludeMask", cond.ExcludeMask)
        If cond.MinAgeHours.HasValue Then writer.WriteNumber("minAgeHours", cond.MinAgeHours.Value)
        If cond.MaxAgeHours.HasValue Then writer.WriteNumber("maxAgeHours", cond.MaxAgeHours.Value)
        If cond.MinSizeBytes.HasValue Then writer.WriteNumber("minSizeBytes", cond.MinSizeBytes.Value)
        If cond.MaxSizeBytes.HasValue Then writer.WriteNumber("maxSizeBytes", cond.MaxSizeBytes.Value)
        If cond.IncludeHidden.HasValue Then writer.WriteBoolean("includeHidden", cond.IncludeHidden.Value)
        writer.WriteEndObject()
    End Sub

    Friend Function TryParseAnswer(verb As String, clearJson As String, targetDeviceId As String, requestId As String,
                                    ByRef reply As RemoteScheduleReply) As Boolean
        reply = Nothing
        If String.IsNullOrWhiteSpace(clearJson) Then Return False
        Try
            Using doc As JsonDocument = JsonDocument.Parse(clearJson)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return False
                Dim vEl As JsonElement = Nothing
                If Not root.TryGetProperty("v", vEl) OrElse vEl.ValueKind <> JsonValueKind.Number OrElse vEl.GetInt32() <> 1 Then
                    Return False
                End If
                Dim outcomeEl As JsonElement = Nothing
                If Not root.TryGetProperty("outcome", outcomeEl) OrElse outcomeEl.ValueKind <> JsonValueKind.String Then
                    Return False
                End If
                Dim outcome As String = If(outcomeEl.GetString(), String.Empty).Trim().ToLowerInvariant()
                If String.Equals(outcome, "refused", StringComparison.Ordinal) Then
                    Dim reason As String = ReadText(root, "reason")
                    If String.IsNullOrEmpty(reason) Then Return False
                    Dim member As String = ReadText(root, "member")
                    reply = New RemoteScheduleReply(RemoteScheduleReplyKind.RefusedByTarget, requestId, targetDeviceId,
                                                    reason, member, clearJson)
                    Return True
                End If
                If Not String.Equals(outcome, "ok", StringComparison.Ordinal) Then Return False

                Dim truncated As Boolean = ReadBool(root, "truncated")
                Select Case If(verb, String.Empty).Trim().ToLowerInvariant()
                    Case "places"
                        Dim placesEl As JsonElement = Nothing
                        If Not root.TryGetProperty("places", placesEl) OrElse placesEl.ValueKind <> JsonValueKind.Array Then Return False
                        Dim list As New List(Of RemoteSchedulePlace)()
                        For Each item As JsonElement In placesEl.EnumerateArray()
                            If item.ValueKind <> JsonValueKind.Object Then Return False
                            list.Add(New RemoteSchedulePlace(
                                ReadText(item, "deviceId"),
                                ReadText(item, "resourceId"),
                                ReadText(item, "name"),
                                ReadBool(item, "readOnly")))
                        Next
                        reply = New RemoteScheduleReply(RemoteScheduleReplyKind.Ok, requestId, targetDeviceId,
                                                        rawJson:=clearJson, places:=list.AsReadOnly(), truncated:=truncated)
                        Return True

                    Case "list"
                        Dim opsEl As JsonElement = Nothing
                        If Not root.TryGetProperty("operations", opsEl) OrElse opsEl.ValueKind <> JsonValueKind.Array Then Return False
                        Dim ops As New List(Of RemoteScheduleOperation)()
                        For Each item As JsonElement In opsEl.EnumerateArray()
                            Dim op As RemoteScheduleOperation = Nothing
                            If Not TryReadOperation(item, op) Then Return False
                            ops.Add(op)
                        Next
                        reply = New RemoteScheduleReply(RemoteScheduleReplyKind.Ok, requestId, targetDeviceId,
                                                        rawJson:=clearJson, operations:=ops.AsReadOnly(), truncated:=truncated)
                        Return True

                    Case "save"
                        Dim opId As String = ReadText(root, "operationId")
                        Dim opEl As JsonElement = Nothing
                        Dim op As RemoteScheduleOperation = Nothing
                        If root.TryGetProperty("operation", opEl) Then
                            If Not TryReadOperation(opEl, op) Then Return False
                            If String.IsNullOrEmpty(opId) Then opId = op.OperationId
                        End If
                        If String.IsNullOrEmpty(opId) Then Return False
                        reply = New RemoteScheduleReply(RemoteScheduleReplyKind.Ok, requestId, targetDeviceId,
                                                        rawJson:=clearJson, operationId:=opId, operation:=op)
                        Return True

                    Case "delete"
                        reply = New RemoteScheduleReply(RemoteScheduleReplyKind.Ok, requestId, targetDeviceId, rawJson:=clearJson)
                        Return True

                    Case "run"
                        Dim started As Boolean = ReadBool(root, "started")
                        reply = New RemoteScheduleReply(RemoteScheduleReplyKind.Ok, requestId, targetDeviceId,
                                                        rawJson:=clearJson, started:=started)
                        Return True

                    Case "history"
                        Dim runsEl As JsonElement = Nothing
                        If Not root.TryGetProperty("runs", runsEl) OrElse runsEl.ValueKind <> JsonValueKind.Array Then Return False
                        Dim runs As New List(Of RemoteScheduleHistoryRun)()
                        For Each item As JsonElement In runsEl.EnumerateArray()
                            If item.ValueKind <> JsonValueKind.Object Then Return False
                            runs.Add(New RemoteScheduleHistoryRun(
                                ReadText(item, "startedAt"),
                                ReadText(item, "finishedAt"),
                                ReadText(item, "trigger"),
                                ReadText(item, "outcome"),
                                ReadInt64(item, "files"),
                                ReadInt64(item, "failed"),
                                RemoteScheduleReasons.Known(ReadText(item, "reason"))))
                        Next
                        reply = New RemoteScheduleReply(RemoteScheduleReplyKind.Ok, requestId, targetDeviceId,
                                                        rawJson:=clearJson, runs:=runs.AsReadOnly())
                        Return True

                    Case Else
                        Return False
                End Select
            End Using
        Catch ex As JsonException
            Return False
        End Try
    End Function

    Private Function TryReadOperation(el As JsonElement, ByRef op As RemoteScheduleOperation) As Boolean
        op = Nothing
        If el.ValueKind <> JsonValueKind.Object Then Return False
        Dim opId As String = ReadText(el, "operationId")
        Dim def As New RemoteScheduleDefinition()
        Dim defEl As JsonElement = Nothing
        If el.TryGetProperty("definition", defEl) AndAlso defEl.ValueKind = JsonValueKind.Object Then
            Dim nameEl As JsonElement = Nothing
            If defEl.TryGetProperty("name", nameEl) AndAlso nameEl.ValueKind = JsonValueKind.String Then def.Name = nameEl.GetString()
            Dim enabledEl As JsonElement = Nothing
            If defEl.TryGetProperty("enabled", enabledEl) AndAlso (enabledEl.ValueKind = JsonValueKind.True OrElse enabledEl.ValueKind = JsonValueKind.False) Then
                def.Enabled = enabledEl.GetBoolean()
            End If
            def.Action = ReadText(defEl, "action")
            Dim srcEl As JsonElement = Nothing
            If defEl.TryGetProperty("source", srcEl) AndAlso srcEl.ValueKind = JsonValueKind.Object Then
                def.Source = ReadLocation(srcEl)
            End If
            Dim dstEl As JsonElement = Nothing
            If defEl.TryGetProperty("destination", dstEl) AndAlso dstEl.ValueKind = JsonValueKind.Object Then
                def.Destination = ReadLocation(dstEl)
            End If
            Dim ftEl As JsonElement = Nothing
            If defEl.TryGetProperty("fileTypes", ftEl) Then
                If ftEl.ValueKind = JsonValueKind.String Then
                    def.FileTypes = New String() {If(ftEl.GetString(), String.Empty)}
                ElseIf ftEl.ValueKind = JsonValueKind.Array Then
                    Dim ftList As New List(Of String)()
                    For Each item As JsonElement In ftEl.EnumerateArray()
                        If item.ValueKind = JsonValueKind.String Then ftList.Add(If(item.GetString(), String.Empty))
                    Next
                    def.FileTypes = ftList.AsReadOnly()
                End If
            End If
            def.TimeFilter = ReadText(defEl, "timeFilter")
            Dim condEl As JsonElement = Nothing
            If defEl.TryGetProperty("conditions", condEl) AndAlso condEl.ValueKind = JsonValueKind.Object Then
                def.Conditions = ReadConditions(condEl)
            End If
            Dim atEl As JsonElement = Nothing
            If defEl.TryGetProperty("at", atEl) AndAlso atEl.ValueKind = JsonValueKind.Object Then
                Dim hEl As JsonElement = Nothing
                Dim mEl As JsonElement = Nothing
                If atEl.TryGetProperty("hour", hEl) AndAlso hEl.ValueKind = JsonValueKind.Number Then def.AtHour = hEl.GetInt32()
                If atEl.TryGetProperty("minute", mEl) AndAlso mEl.ValueKind = JsonValueKind.Number Then def.AtMinute = mEl.GetInt32()
            End If
            Dim intEl As JsonElement = Nothing
            If defEl.TryGetProperty("intervalMinutes", intEl) AndAlso intEl.ValueKind = JsonValueKind.Number Then
                def.IntervalMinutes = intEl.GetInt32()
            End If
            def.Conflict = ReadText(defEl, "conflict")
            Dim delEl As JsonElement = Nothing
            If defEl.TryGetProperty("deleteOriginalsAfterVerify", delEl) AndAlso (delEl.ValueKind = JsonValueKind.True OrElse delEl.ValueKind = JsonValueKind.False) Then
                def.DeleteOriginalsAfterVerify = delEl.GetBoolean()
            End If
            Dim keepEl As JsonElement = Nothing
            If defEl.TryGetProperty("keepCount", keepEl) AndAlso keepEl.ValueKind = JsonValueKind.Number Then
                def.KeepCount = keepEl.GetInt32()
            End If
            Dim sealedEl As JsonElement = Nothing
            If defEl.TryGetProperty("sealed", sealedEl) AndAlso (sealedEl.ValueKind = JsonValueKind.True OrElse sealedEl.ValueKind = JsonValueKind.False) Then
                def.[Sealed] = sealedEl.GetBoolean()
            End If
        End If

        Dim state As New RemoteScheduleState()
        Dim stateEl As JsonElement = Nothing
        If el.TryGetProperty("state", stateEl) AndAlso stateEl.ValueKind = JsonValueKind.Object Then
            state.LastRunAt = ReadText(stateEl, "lastRunAt")
            state.LastSuccessAt = ReadText(stateEl, "lastSuccessAt")
            state.NextRunAt = ReadText(stateEl, "nextRunAt")
            Dim lastOutcome As String = ReadText(stateEl, "lastOutcome")
            If Not String.IsNullOrEmpty(lastOutcome) Then state.LastOutcome = lastOutcome
            state.LastFileCount = ReadInt64(stateEl, "lastFileCount")
            state.LastFailedCount = ReadInt64(stateEl, "lastFailedCount")
            state.Running = ReadBool(stateEl, "running")
            Dim halt As String = ReadText(stateEl, "halt")
            If Not String.IsNullOrEmpty(halt) Then state.Halt = halt
            state.HaltReason = RemoteScheduleReasons.Known(ReadText(stateEl, "haltReason"))
        End If

        op = New RemoteScheduleOperation(opId, def, state)
        Return True
    End Function

    Private Function ReadLocation(el As JsonElement) As RemoteScheduleLocation
        Dim kind As String = ReadText(el, "kind")
        If String.Equals(kind, "local", StringComparison.OrdinalIgnoreCase) Then
            Return New RemoteScheduleLocation(String.Empty, String.Empty, String.Empty, True, ReadText(el, "label"))
        End If
        Return New RemoteScheduleLocation(ReadText(el, "deviceId"), ReadText(el, "resourceId"), ReadText(el, "path"))
    End Function

    Private Function ReadConditions(el As JsonElement) As RemoteScheduleConditions
        Dim cond As New RemoteScheduleConditions()
        Dim p As JsonElement = Nothing
        If el.TryGetProperty("nameMask", p) AndAlso p.ValueKind = JsonValueKind.String Then cond.NameMask = p.GetString()
        If el.TryGetProperty("excludeMask", p) AndAlso p.ValueKind = JsonValueKind.String Then cond.ExcludeMask = p.GetString()
        If el.TryGetProperty("minAgeHours", p) AndAlso p.ValueKind = JsonValueKind.Number Then cond.MinAgeHours = p.GetInt64()
        If el.TryGetProperty("maxAgeHours", p) AndAlso p.ValueKind = JsonValueKind.Number Then cond.MaxAgeHours = p.GetInt64()
        If el.TryGetProperty("minSizeBytes", p) AndAlso p.ValueKind = JsonValueKind.Number Then cond.MinSizeBytes = p.GetInt64()
        If el.TryGetProperty("maxSizeBytes", p) AndAlso p.ValueKind = JsonValueKind.Number Then cond.MaxSizeBytes = p.GetInt64()
        If el.TryGetProperty("includeHidden", p) AndAlso (p.ValueKind = JsonValueKind.True OrElse p.ValueKind = JsonValueKind.False) Then
            cond.IncludeHidden = p.GetBoolean()
        End If
        Return cond
    End Function

    Private Function ReadText(el As JsonElement, name As String) As String
        Dim prop As JsonElement = Nothing
        If el.TryGetProperty(name, prop) AndAlso prop.ValueKind = JsonValueKind.String Then
            Return If(prop.GetString(), String.Empty)
        End If
        Return String.Empty
    End Function

    Private Function ReadBool(el As JsonElement, name As String) As Boolean
        Dim prop As JsonElement = Nothing
        If el.TryGetProperty(name, prop) Then
            If prop.ValueKind = JsonValueKind.True Then Return True
            If prop.ValueKind = JsonValueKind.False Then Return False
        End If
        Return False
    End Function

    Private Function ReadInt64(el As JsonElement, name As String) As Long
        Dim prop As JsonElement = Nothing
        If el.TryGetProperty(name, prop) AndAlso prop.ValueKind = JsonValueKind.Number Then
            Dim val As Long
            If prop.TryGetInt64(val) Then Return val
        End If
        Return 0L
    End Function

End Module

''' <summary>
''' Requester half of remote schedule control over <see cref="ExchangeControlSession"/>
''' (DEVICE-EXCHANGE 1.15 items FQ-FV).
''' </summary>
Friend NotInheritable Class ExchangeScheduleRequester

    Private NotInheritable Class PendingRequest
        Public ReadOnly TargetDeviceId As String
        Public ReadOnly Verb As String
        Public ReadOnly RequestId As String
        Public ReadOnly Done As New TaskCompletionSource(Of RemoteScheduleReply)(TaskCreationOptions.RunContinuationsAsynchronously)

        Public Sub New(targetDeviceId As String, verb As String, requestId As String)
            Me.TargetDeviceId = targetDeviceId
            Me.Verb = verb
            Me.RequestId = requestId
        End Sub
    End Class

    Private ReadOnly _gate As New Object()
    Private ReadOnly _pending As New Dictionary(Of String, PendingRequest)(StringComparer.Ordinal)
    Private _disposed As Boolean

    Public Async Function SendAsync(session As ExchangeControlSession,
                                    ownKeyLoader As Func(Of ExchangeDeviceKey),
                                    targetDeviceId As String,
                                    verb As String,
                                    clearRequestJson As String,
                                    ct As CancellationToken,
                                    Optional requestId As String = "",
                                    Optional timeoutMs As Integer = 0,
                                    Optional log As Action(Of String) = Nothing) As Task(Of RemoteScheduleReply)
        Dim reqId As String = If(String.IsNullOrWhiteSpace(requestId), ExchangeIds.NewId(), requestId.Trim())
        If Not RemoteSchedulePayload.IsValidRequestId(reqId) Then
            Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.ProtocolError, reqId, If(targetDeviceId, String.Empty), "invalid-payload", "requestId")
        End If
        If String.IsNullOrWhiteSpace(targetDeviceId) Then
            Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.RefusedByServer, reqId, String.Empty, "unavailable")
        End If
        If session Is Nothing OrElse session.State <> ExchangeAgentState.Online Then
            Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.Offline, reqId, targetDeviceId, "unavailable")
        End If

        Dim features As IReadOnlyList(Of String) = session.Features
        Dim hasServerSupport As Boolean = features IsNot Nothing AndAlso
                                          features.Contains(ExchangeSealedNames.FeatureSealed) AndAlso
                                          features.Contains(ExchangeWire.FeatureSchedule)
        If Not hasServerSupport Then
            Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.ServerUnsupported, reqId, targetDeviceId, "unsupported")
        End If

        If Not session.Model.HasSnapshot OrElse session.Sealed Is Nothing Then
            Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.Offline, reqId, targetDeviceId, "unavailable")
        End If

        Dim snapshot As ExchangeDirectorySnapshot = session.Model.Snapshot()
        Dim targetRecord As ExchangeDeviceRecord = Nothing
        If snapshot IsNot Nothing AndAlso snapshot.Devices IsNot Nothing Then
            For Each rec As ExchangeDeviceRecord In snapshot.Devices
                If rec IsNot Nothing AndAlso String.Equals(rec.DeviceId, targetDeviceId, StringComparison.Ordinal) Then
                    targetRecord = rec
                    Exit For
                End If
            Next
        End If

        If targetRecord Is Nothing Then
            Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.RefusedByServer, reqId, targetDeviceId, "unavailable")
        End If
        If Not targetRecord.HasCapability(ExchangeWire.CapabilitySchedule) Then
            Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.TargetUnsupported, reqId, targetDeviceId, "unsupported")
        End If

        Dim sealState As ExchangeSealState? = session.Sealed.StateOf(targetDeviceId)
        If sealState.HasValue AndAlso sealState.Value = ExchangeSealState.KeyChanged Then
            Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.TargetKeyChanged, reqId, targetDeviceId, "key-changed")
        End If
        Dim targetKem As String = session.Sealed.TrustedKeyOf(targetDeviceId)
        If Not sealState.HasValue OrElse sealState.Value <> ExchangeSealState.Ready OrElse String.IsNullOrEmpty(targetKem) Then
            Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.TargetE2eMissing, reqId, targetDeviceId, "e2e-missing")
        End If

        Dim clearBytes As Byte() = Encoding.UTF8.GetBytes(If(clearRequestJson, String.Empty))
        If clearBytes.Length > ExchangeWire.MaxSchedulePayloadBytes Then
            Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.PayloadTooLarge, reqId, targetDeviceId, "invalid-payload")
        End If

        Dim ownDeviceId As String = session.Sealed.OwnDeviceId
        If String.IsNullOrEmpty(ownDeviceId) OrElse ownKeyLoader Is Nothing Then
            Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.MissingOwnKey, reqId, targetDeviceId, "e2e-missing")
        End If

        Dim boxJson As String
        Using ownKey As ExchangeDeviceKey = ownKeyLoader.Invoke()
            If ownKey Is Nothing Then
                Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.MissingOwnKey, reqId, targetDeviceId, "e2e-missing")
            End If
            Dim recipients As IReadOnlyList(Of ExchangeSealedRecipient) = New ExchangeSealedRecipient() {
                New ExchangeSealedRecipient(targetDeviceId, targetKem)
            }
            Dim sealResult As ExchangeSealResult = ExchangeSealedBoxes.Seal(
                clearBytes, ExchangeSealedContext.Schedule(reqId), ownDeviceId, ownKey, recipients)
            If Not sealResult.Succeeded OrElse sealResult.Box Is Nothing Then
                log?.Invoke("Exchange agent: remote schedule request could not be sealed")
                Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.MissingOwnKey, reqId, targetDeviceId, "e2e-missing")
            End If
            boxJson = sealResult.Box.ToJson()
        End Using

        Dim key As String = KeyOf(reqId, targetDeviceId)
        Dim pending As New PendingRequest(targetDeviceId, verb, reqId)
        SyncLock _gate
            If _disposed Then
                Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.Offline, reqId, targetDeviceId, "unavailable")
            End If
            _pending(key) = pending
        End SyncLock

        Dim effectiveTimeoutMs As Integer = If(timeoutMs > 0, timeoutMs, ExchangeWire.ScheduleRequesterTimeoutSeconds * 1000)
        Try
            Dim sent As Boolean = Await session.SendAsync(ExchangeMessages.ScheduleRequest(targetDeviceId, reqId, boxJson), ct).ConfigureAwait(False)
            If Not sent Then
                Take(key)
                Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.Offline, reqId, targetDeviceId, "unavailable")
            End If

            Using timeoutCts As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
                Dim delayTask As Task = Task.Delay(effectiveTimeoutMs, timeoutCts.Token)
                Dim finished As Task = Await Task.WhenAny(pending.Done.Task, delayTask).ConfigureAwait(False)
                If Object.ReferenceEquals(finished, pending.Done.Task) Then
                    timeoutCts.Cancel()
                    Return Await pending.Done.Task.ConfigureAwait(False)
                End If
                If ct.IsCancellationRequested Then
                    Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.Timeout, reqId, targetDeviceId, "timeout")
                End If
                Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.Timeout, reqId, targetDeviceId, "timeout")
            End Using
        Catch ex As OperationCanceledException
            Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.Timeout, reqId, targetDeviceId, "timeout")
        Finally
            SyncLock _gate
                Dim current As PendingRequest = Nothing
                If _pending.TryGetValue(key, current) AndAlso Object.ReferenceEquals(current, pending) Then
                    _pending.Remove(key)
                End If
            End SyncLock
        End Try
    End Function

    Public Function HandleResult(session As ExchangeControlSession,
                                 ownKeyLoader As Func(Of ExchangeDeviceKey),
                                 message As ExchangeEnvelope,
                                 Optional log As Action(Of String) = Nothing) As Boolean
        If session Is Nothing OrElse message Is Nothing OrElse Not message.Is(ExchangeEnvelopeTypes.ScheduleResult) Then Return False
        Try
            Dim reqId As String = If(message.Text("requestId"), String.Empty)
            Dim fromDeviceId As String = If(message.Text("fromDeviceId"), String.Empty)
            If reqId.Length = 0 OrElse fromDeviceId.Length = 0 Then Return False

            Dim key As String = KeyOf(reqId, fromDeviceId)
            Dim pending As PendingRequest = Take(key)
            If pending Is Nothing Then Return False

            Dim reason As String = If(message.Text("reason"), String.Empty).Trim()
            Dim boxJson As String = If(message.Record("box"), String.Empty).Trim()
            Dim hasReason As Boolean = reason.Length > 0
            Dim hasBox As Boolean = boxJson.Length > 0

            ' DEVICE-EXCHANGE 1.15 item FQ: a schedule-result carries exactly one of box and reason.
            If hasReason = hasBox Then
                pending.Done.TrySetResult(RemoteScheduleReply.Failure(RemoteScheduleReplyKind.ProtocolError, reqId, fromDeviceId, "invalid-payload"))
                Return True
            End If

            If hasReason Then
                pending.Done.TrySetResult(RemoteScheduleReply.Failure(RemoteScheduleReplyKind.RefusedByServer, reqId, fromDeviceId, reason))
                Return True
            End If

            If session.Sealed Is Nothing OrElse ownKeyLoader Is Nothing Then
                pending.Done.TrySetResult(RemoteScheduleReply.Failure(RemoteScheduleReplyKind.MissingOwnKey, reqId, fromDeviceId, "e2e-missing"))
                Return True
            End If

            Dim box As ExchangeSealedBox = Nothing
            If Not ExchangeSealedBox.TryParse(boxJson, box) Then
                log?.Invoke("Exchange agent: remote schedule result box dropped (sealed-failed)")
                pending.Done.TrySetResult(RemoteScheduleReply.Failure(RemoteScheduleReplyKind.SealedFailed, reqId, fromDeviceId, "sealed-failed"))
                Return True
            End If

            Dim ownDeviceId As String = session.Sealed.OwnDeviceId
            Using ownKey As ExchangeDeviceKey = ownKeyLoader.Invoke()
                If ownKey Is Nothing Then
                    pending.Done.TrySetResult(RemoteScheduleReply.Failure(RemoteScheduleReplyKind.MissingOwnKey, reqId, fromDeviceId, "e2e-missing"))
                    Return True
                End If
                Dim trustedKey As String = session.Sealed.TrustedKeyOf(fromDeviceId)
                Dim openResult As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(
                    box, ownDeviceId, ownKey, ExchangeSealedContext.ScheduleResult(reqId),
                    Function(devId As String) If(String.Equals(devId, fromDeviceId, StringComparison.Ordinal), trustedKey, String.Empty))
                If Not openResult.Succeeded OrElse openResult.Payload Is Nothing OrElse
                   Not String.Equals(box.FromDeviceId, fromDeviceId, StringComparison.Ordinal) Then
                    openResult.Wipe()
                    log?.Invoke("Exchange agent: remote schedule result box dropped (sealed-failed)")
                    pending.Done.TrySetResult(RemoteScheduleReply.Failure(RemoteScheduleReplyKind.SealedFailed, reqId, fromDeviceId, "sealed-failed"))
                    Return True
                End If
                Dim clearJson As String = Encoding.UTF8.GetString(openResult.Payload)
                openResult.Wipe()

                Dim parsed As RemoteScheduleReply = Nothing
                If Not RemoteSchedulePayload.TryParseAnswer(pending.Verb, clearJson, fromDeviceId, reqId, parsed) Then
                    pending.Done.TrySetResult(RemoteScheduleReply.Failure(RemoteScheduleReplyKind.ProtocolError, reqId, fromDeviceId, "invalid-payload"))
                    Return True
                End If
                pending.Done.TrySetResult(parsed)
                Return True
            End Using
        Catch ex As Exception When Not (TypeOf ex Is OutOfMemoryException OrElse TypeOf ex Is StackOverflowException OrElse TypeOf ex Is AccessViolationException)
            log?.Invoke("Exchange agent: remote schedule result could not be read")
            Return False
        End Try
    End Function

    Public Sub CancelAll()
        Dim waiting As New List(Of PendingRequest)()
        SyncLock _gate
            _disposed = True
            waiting.AddRange(_pending.Values)
            _pending.Clear()
        End SyncLock
        For Each item As PendingRequest In waiting
            item.Done.TrySetResult(RemoteScheduleReply.Failure(RemoteScheduleReplyKind.Offline, item.RequestId, item.TargetDeviceId, "unavailable"))
        Next
    End Sub

    Private Function Take(key As String) As PendingRequest
        SyncLock _gate
            Dim item As PendingRequest = Nothing
            If _pending.TryGetValue(key, item) Then _pending.Remove(key)
            Return item
        End SyncLock
    End Function

    Private Shared Function KeyOf(requestId As String, targetDeviceId As String) As String
        Return If(requestId, String.Empty) & vbLf & If(targetDeviceId, String.Empty)
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeScheduleRequester)
    End Function

End Class
#End If
