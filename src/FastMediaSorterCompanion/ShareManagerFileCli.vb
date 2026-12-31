#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion.AppCommands
Imports Sza.AppCommandsKit

' Target resolution, argument validation, and CLI dispatch for `file send`, `file queue`, and `file cancel` (FMSWIN-0801).
' Pure `ResolveTargetDevice` and `ValidateArguments` helpers live here alongside execution so unit tests exercise them
' directly without starting the Exchange agent or touching the network.

Friend Enum FileTargetMatchKind
    Matched = 0
    NotFound = 1
    Ambiguous = 2
End Enum

Friend NotInheritable Class FileTargetResolution

    Public ReadOnly Kind As FileTargetMatchKind
    Public ReadOnly Device As ExchangeDeviceRecord
    Public ReadOnly Candidates As IReadOnlyList(Of ExchangeDeviceRecord)

    Private Sub New(kind As FileTargetMatchKind, device As ExchangeDeviceRecord, candidates As IReadOnlyList(Of ExchangeDeviceRecord))
        Me.Kind = kind
        Me.Device = device
        Me.Candidates = If(candidates, Array.Empty(Of ExchangeDeviceRecord)())
    End Sub

    Public Shared Function Found(device As ExchangeDeviceRecord) As FileTargetResolution
        Return New FileTargetResolution(FileTargetMatchKind.Matched, device, Array.Empty(Of ExchangeDeviceRecord)())
    End Function

    Public Shared Function Missing() As FileTargetResolution
        Return New FileTargetResolution(FileTargetMatchKind.NotFound, Nothing, Array.Empty(Of ExchangeDeviceRecord)())
    End Function

    Public Shared Function AmbiguousMatch(candidates As IReadOnlyList(Of ExchangeDeviceRecord)) As FileTargetResolution
        Return New FileTargetResolution(FileTargetMatchKind.Ambiguous, Nothing, candidates)
    End Function

    Public Function FormatCandidates() As String
        If Candidates Is Nothing OrElse Candidates.Count = 0 Then Return ""
        Dim parts As New List(Of String)(Candidates.Count)
        For Each d As ExchangeDeviceRecord In Candidates
            Dim cleanName As String = If(d.DeviceName, "").Trim()
            Dim cleanProduct As String = If(d.Product, "").Trim()
            Dim programLabel As String = ExternalControlWords.ProgramDisplayName(cleanProduct)
            Dim display As String
            If programLabel.Length = 0 Then
                display = cleanName
            ElseIf cleanName.Length = 0 OrElse String.Equals(cleanName, cleanProduct, StringComparison.Ordinal) Then
                display = programLabel
            Else
                display = ExternalControlModel.DeviceWithProgram(cleanName, programLabel)
            End If
            Dim label As String = If(display.Length = 0, d.DeviceId, display & " (" & d.DeviceId & ")")
            parts.Add(label)
        Next
        Return String.Join(", ", parts)
    End Function

End Class

Friend Module ShareManagerFileCli

    Friend Const SendVerb As String = "file send"
    Friend Const QueueVerb As String = "file queue"
    Friend Const CancelVerb As String = "file cancel"
    Friend Const DefaultWaitSeconds As Integer = 300
    Friend Const MaxWaitSeconds As Integer = 86400

    ''' <summary>Matches <paramref name="query"/> against other devices in the directory snapshot:
    ''' exact DeviceId (Ordinal) -> exact DeviceName (OrdinalIgnoreCase; &gt;1 -> Ambiguous)
    ''' -> substring in DeviceName (OrdinalIgnoreCase; 1 -> Matched, &gt;1 -> Ambiguous, 0 -> NotFound).</summary>
    Friend Function ResolveTargetDevice(devices As IReadOnlyList(Of ExchangeDeviceRecord), ownDeviceId As String, query As String) As FileTargetResolution
        If String.IsNullOrWhiteSpace(query) OrElse devices Is Nothing Then Return FileTargetResolution.Missing()
        Dim trimmed As String = query.Trim()
        Dim others As New List(Of ExchangeDeviceRecord)()
        For Each d As ExchangeDeviceRecord In devices
            If d Is Nothing OrElse String.IsNullOrEmpty(d.DeviceId) Then Continue For
            If Not String.IsNullOrEmpty(ownDeviceId) AndAlso String.Equals(d.DeviceId, ownDeviceId, StringComparison.Ordinal) Then Continue For
            others.Add(d)
        Next
        If others.Count = 0 Then Return FileTargetResolution.Missing()

        ' 1. Exact DeviceId (Ordinal)
        For Each d As ExchangeDeviceRecord In others
            If String.Equals(d.DeviceId, trimmed, StringComparison.Ordinal) Then Return FileTargetResolution.Found(d)
        Next

        ' 2. Exact display/device name (OrdinalIgnoreCase)
        Dim exactNames As New List(Of ExchangeDeviceRecord)()
        For Each d As ExchangeDeviceRecord In others
            If String.Equals(If(d.DeviceName, ""), trimmed, StringComparison.OrdinalIgnoreCase) Then
                exactNames.Add(d)
            End If
        Next
        If exactNames.Count = 1 Then Return FileTargetResolution.Found(exactNames(0))
        If exactNames.Count > 1 Then Return FileTargetResolution.AmbiguousMatch(exactNames)

        ' 3. Substring across display/device names (OrdinalIgnoreCase)
        Dim partialMatches As New List(Of ExchangeDeviceRecord)()
        For Each d As ExchangeDeviceRecord In others
            If Not String.IsNullOrEmpty(d.DeviceName) AndAlso d.DeviceName.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0 Then
                partialMatches.Add(d)
            End If
        Next
        If partialMatches.Count = 1 Then Return FileTargetResolution.Found(partialMatches(0))
        If partialMatches.Count > 1 Then Return FileTargetResolution.AmbiguousMatch(partialMatches)
        Return FileTargetResolution.Missing()
    End Function

    ''' <summary>Validates arguments for `file send`, `file queue`, and `file cancel` before sending IPC to the running manager.</summary>
    Friend Function ValidateArguments(parsed As AppParsedCommand, ByRef refusal As AppCommandRefusal,
                                      Optional currentDirectory As String = Nothing,
                                      Optional checkFileExists As Boolean = True) As Boolean
        refusal = Nothing
        If parsed Is Nothing OrElse parsed.Command Is Nothing Then Return True
        Select Case parsed.Command.Name
            Case SendVerb
                Dim deviceVal As String = parsed.Value("device")
                If String.IsNullOrWhiteSpace(deviceVal) Then
                    refusal = AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--device", Nothing, AppExitCode.Usage)
                    Return False
                End If
                Dim rawFiles As IReadOnlyList(Of String) = Nothing
                If Not parsed.Options.TryGetValue("file", rawFiles) OrElse rawFiles Is Nothing OrElse rawFiles.Count = 0 Then
                    refusal = AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailMissingValue, "--file", Nothing, AppExitCode.Usage)
                    Return False
                End If
                If rawFiles.Count > ExchangeWire.MaxFileTransferFiles Then
                    refusal = AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--file", Nothing, AppExitCode.Usage)
                    Return False
                End If
                Dim baseDir As String = If(String.IsNullOrWhiteSpace(currentDirectory), Environment.CurrentDirectory, currentDirectory)
                For Each rawPath As String In rawFiles
                    If String.IsNullOrWhiteSpace(rawPath) Then
                        refusal = AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--file", Nothing, AppExitCode.Usage)
                        Return False
                    End If
                    Dim full As String = ResolveFullPath(baseDir, rawPath)
                    If full Is Nothing Then
                        refusal = AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--file", Nothing, AppExitCode.Usage)
                        Return False
                    End If
                    If checkFileExists Then
                        If Directory.Exists(full) OrElse Not File.Exists(full) Then
                            refusal = AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--file", Nothing, AppExitCode.Usage)
                            Return False
                        End If
                    End If
                Next
                If parsed.Has("timeout") Then
                    Dim tVal As Integer
                    If Not Integer.TryParse(parsed.Value("timeout"), NumberStyles.Integer, CultureInfo.InvariantCulture, tVal) OrElse
                       tVal < 1 OrElse tVal > MaxWaitSeconds Then
                        refusal = AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--timeout", Nothing, AppExitCode.Usage)
                        Return False
                    End If
                End If
                Return True

            Case CancelVerb
                Dim tid As String = If(parsed.Values.Count > 0, parsed.Values(0), "")
                If Not ExchangeIds.IsValidId(tid) Then
                    refusal = AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "transfer-id", Nothing, AppExitCode.Usage)
                    Return False
                End If
                Return True

            Case Else
                Return True
        End Select
    End Function

    ''' <summary>Client IPC reply bound in milliseconds (`--wait --timeout N` can outlast `CommandSpec.TimeoutMs`).</summary>
    Friend Function ClientWaitBoundMs(parsed As AppParsedCommand) As Long
        If parsed Is Nothing OrElse parsed.Command Is Nothing Then Return 0L
        If Not String.Equals(parsed.Command.Name, SendVerb, StringComparison.Ordinal) Then Return 0L
        If parsed.Flag("wait") Then
            Dim sec As Integer = DefaultWaitSeconds
            If parsed.Has("timeout") Then
                Dim parsedSec As Integer
                If Integer.TryParse(parsed.Value("timeout"), NumberStyles.Integer, CultureInfo.InvariantCulture, parsedSec) AndAlso
                   parsedSec >= 1 AndAlso parsedSec <= MaxWaitSeconds Then
                    sec = parsedSec
                End If
            End If
            Return CLng(sec) * 1000L + 30000L
        End If
        Return 120000L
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

        Select Case parsed.Command.Name
            Case SendVerb
                Return Await RunSendAsync(parsed, workingDir, requestId, agent, ct).ConfigureAwait(False)
            Case QueueVerb
                Return Await RunQueueAsync(parsed, requestId, agent, ct).ConfigureAwait(False)
            Case CancelVerb
                Return Await RunCancelAsync(parsed, requestId, agent, ct).ConfigureAwait(False)
            Case Else
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.UnknownVerb, ShareManagerCommandText.ForReason(AppCommandReason.UnknownVerb))
        End Select
    End Function

    Private Async Function RunSendAsync(parsed As AppParsedCommand, workingDir As String, requestId As String,
                                        agent As ExchangeDeviceAgent, ct As CancellationToken) As Task(Of AppCommandResponse)
        Dim status As ExchangeDeviceStatus = agent.GetStatus()
        If status Is Nothing OrElse Not status.Configured Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, ShareManagerCommandText.ExchangeNotSetUp())
        End If
        If status.State <> ExchangeAgentState.Online Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, Localization.T("Поток управления с сервером не подключён."))
        End If

        Dim baseDir As String = If(String.IsNullOrWhiteSpace(workingDir), Environment.CurrentDirectory, workingDir)
        Dim rawFiles As IReadOnlyList(Of String) = Nothing
        If Not parsed.Options.TryGetValue("file", rawFiles) OrElse rawFiles Is Nothing OrElse rawFiles.Count = 0 Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, ShareManagerCommandText.BadValue("--file"))
        End If
        Dim fullPaths As New List(Of String)(rawFiles.Count)
        For Each raw As String In rawFiles
            Dim full As String = ResolveFullPath(baseDir, raw)
            If full Is Nothing OrElse Directory.Exists(full) OrElse Not File.Exists(full) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, ShareManagerCommandText.BadValue("--file"))
            End If
            fullPaths.Add(full)
        Next

        Dim query As String = If(parsed.Value("device"), "")
        Dim fullDir As ExchangeDirectorySnapshot = agent.GetFullDirectory()
        Dim resolved As FileTargetResolution = ResolveTargetDevice(fullDir.Devices, status.DeviceId, query)
        Select Case resolved.Kind
            Case FileTargetMatchKind.NotFound
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.TF("Устройство не найдено: {0}", query))
            Case FileTargetMatchKind.Ambiguous
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                                                 Localization.TF("Найдено несколько устройств по запросу {0}: {1}", query, resolved.FormatCandidates()))
        End Select

        Dim waitForDelivery As Boolean = parsed.Flag("wait")
        Dim timeoutSec As Integer = DefaultWaitSeconds
        If parsed.Has("timeout") Then
            Dim v As Integer
            If Integer.TryParse(parsed.Value("timeout"), NumberStyles.Integer, CultureInfo.InvariantCulture, v) AndAlso v >= 1 AndAlso v <= MaxWaitSeconds Then
                timeoutSec = v
            End If
        End If

        Dim target As ExchangeDeviceRecord = resolved.Device
        Dim result As ExchangeFileSendResult = Await agent.SendFilesAsync(target.DeviceId, fullPaths, waitForDelivery, timeoutSec, ct).ConfigureAwait(False)
        Dim targetLabel As String = If(String.IsNullOrWhiteSpace(target.DeviceName), target.DeviceId, target.DeviceName)

        Select Case result.Outcome
            Case ExchangeFileSendOutcome.Stored
                Return AppCommandsProtocol.DoneResponse(requestId,
                    Localization.TF("Файлы загружены на сервер и ждут получателя: {0}", result.TransferId),
                    BuildSendData(ShareManagerCommandTable.OutcomeStored, result, target))
            Case ExchangeFileSendOutcome.Delivered
                Return AppCommandsProtocol.DoneResponse(requestId,
                    Localization.TF("Файлы доставлены устройству {0}: {1}", targetLabel, result.TransferId),
                    BuildSendData(ShareManagerCommandTable.OutcomeDelivered, result, target))
            Case ExchangeFileSendOutcome.CancelledByReceiverOrSender
                Return New AppCommandResponse With {
                    .SchemaVersion = AppCommandLines.SchemaVersion, .RequestId = requestId,
                    .Status = AppCommandStatus.Failed,
                    .ExitCode = AppExitCode.Failed,
                    .Reason = AppCommandReason.Cancelled,
                    .Message = Localization.TF("Передача отменена: {0}", result.TransferId),
                    .Data = BuildSendData(ShareManagerCommandTable.OutcomeCancelled, result, target)}
            Case ExchangeFileSendOutcome.TimedOutWaiting
                Return New AppCommandResponse With {
                    .SchemaVersion = AppCommandLines.SchemaVersion, .RequestId = requestId,
                    .Status = AppCommandStatus.Failed,
                    .ExitCode = AppExitCode.NotProven,
                    .Reason = AppCommandReason.Timeout,
                    .Message = Localization.TF("Время ожидания доставки истекло; передача остаётся в очереди на сервере: {0}", result.TransferId),
                    .Data = BuildSendData(ShareManagerCommandTable.OutcomeTimedOut, result, target)}
            Case ExchangeFileSendOutcome.Offline
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, Localization.T("Поток управления с сервером не подключён."))
            Case ExchangeFileSendOutcome.UnsupportedByServer
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, Localization.T("Передача файлов отключена на этом сервере обмена."))
            Case ExchangeFileSendOutcome.TargetNotEligible
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error],
                    ConnectionDiagnosisLocalization.GetMessageText(ConnectionDiagnosisMessages.OfFile("no-receiver").Code))
            Case ExchangeFileSendOutcome.MissingOwnKey
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], Localization.T("Отсутствует собственный ключ шифрования этого устройства."))
            Case ExchangeFileSendOutcome.TooLarge
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.NoSpace,
                    ConnectionDiagnosisLocalization.GetMessageText(ConnectionDiagnosisMessages.LimitReachedFile.Code))
            Case ExchangeFileSendOutcome.IOFailed
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], Localization.T("Не удалось прочитать или отправить выбранные файлы."))
            Case ExchangeFileSendOutcome.Refused
                Return MapFileRefusalResponse(requestId, result.RefusalReason)
            Case Else
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], Localization.T("Неожиданный ответ сервера обмена."))
        End Select
    End Function

    Private Async Function RunQueueAsync(parsed As AppParsedCommand, requestId As String,
                                         agent As ExchangeDeviceAgent, ct As CancellationToken) As Task(Of AppCommandResponse)
        Dim includeAll As Boolean = parsed.Flag("all")
        Dim res As ExchangeFileQueueResult = Await agent.ListOutgoingFilesAsync(includeAll, ct).ConfigureAwait(False)
        If Not res.Succeeded Then
            Select Case res.FailureCode
                Case "offline"
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, Localization.T("Поток управления с сервером не подключён."))
                Case "unsupported"
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, Localization.T("Передача файлов отключена на этом сервере обмена."))
                Case "refused"
                    Return MapFileRefusalResponse(requestId, res.RefusalReason)
                Case Else
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], Localization.T("Неожиданный ответ сервера обмена."))
            End Select
        End If

        Dim arr As AppJsonValue = AppCommandsProtocol.JsonArr()
        For Each e As ExchangeFileOutgoingEntry In res.Entries
            Dim o As AppJsonValue = AppCommandsProtocol.JsonObj()
            o.Add("transferId", AppJsonValue.Text(e.TransferId))
            o.Add("targetDeviceId", AppJsonValue.Text(e.TargetDeviceId))
            o.Add("targetDeviceName", AppJsonValue.Text(e.TargetDeviceName))
            o.Add("stage", AppJsonValue.Text(e.Stage))
            o.Add("sealedBytes", AppJsonValue.Number(e.SealedSize))
            o.Add("clearBytes", AppJsonValue.Number(e.TotalClearBytes))
            o.Add("manifestReadable", AppJsonValue.Flag(e.ManifestReadable))
            Dim filesArr As AppJsonValue = AppCommandsProtocol.JsonArr()
            For Each fn As String In e.FileNames
                filesArr.Add(AppJsonValue.Text(fn))
            Next
            o.Add("fileNames", filesArr)
            o.Add("storedAt", AppJsonValue.Text(e.StoredAt))
            o.Add("updatedAt", AppJsonValue.Text(e.UpdatedAt))
            o.Add("expiresAt", AppJsonValue.Text(e.ExpiresAt))
            arr.Add(o)
        Next
        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("transfers", arr)
        Dim msg As String = If(res.Entries.Count = 0,
                               Localization.T("Исходящая очередь пуста."),
                               Localization.TF("Исходящих передач: {0}", res.Entries.Count))
        Return AppCommandsProtocol.DoneResponse(requestId, msg, data)
    End Function

    Private Async Function RunCancelAsync(parsed As AppParsedCommand, requestId As String,
                                          agent As ExchangeDeviceAgent, ct As CancellationToken) As Task(Of AppCommandResponse)
        Dim tid As String = If(parsed.Values.Count > 0, parsed.Values(0), "")
        If Not ExchangeIds.IsValidId(tid) Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, ShareManagerCommandText.BadValue("transfer-id"))
        End If
        Dim res As ExchangeFileCancelResult = Await agent.CancelOutgoingFileAsync(tid, ct).ConfigureAwait(False)
        If res.Succeeded Then
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("outcome", AppJsonValue.Text(ShareManagerCommandTable.OutcomeCancelled))
            data.Add("transferId", AppJsonValue.Text(res.TransferId))
            Return AppCommandsProtocol.DoneResponse(requestId, Localization.TF("Передача {0} отменена и удалена с сервера.", res.TransferId), data)
        End If
        Select Case res.FailureCode
            Case "offline"
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, Localization.T("Поток управления с сервером не подключён."))
            Case "unsupported"
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, Localization.T("Передача файлов отключена на этом сервере обмена."))
            Case "refused"
                If String.Equals(res.RefusalReason, "not-found", StringComparison.Ordinal) Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.TF("Передача {0} не найдена или уже завершена.", tid))
                End If
                If String.Equals(res.RefusalReason, "not-permitted", StringComparison.Ordinal) Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], Localization.T("Отмена этой передачи не разрешена."))
                End If
                Return MapFileRefusalResponse(requestId, res.RefusalReason)
            Case Else
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], Localization.T("Неожиданный ответ сервера обмена."))
        End Select
    End Function

    Private Function MapFileRefusalResponse(requestId As String, reason As String) As AppCommandResponse
        Dim diag As ConnectionDiagnosisMessage = ConnectionDiagnosisMessages.OfFile(reason)
        Dim text As String = ConnectionDiagnosisLocalization.GetMessageText(diag.Code)
        Select Case If(reason, "").Trim().ToLowerInvariant()
            Case "too-large", "limit-reached", "capacity"
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.NoSpace, text)
            Case "not-found"
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, text)
            Case "rate-limited", "unavailable"
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, text)
            Case Else
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], text)
        End Select
    End Function

    Private Function BuildSendData(outcomeToken As String, result As ExchangeFileSendResult, target As ExchangeDeviceRecord) As AppJsonValue
        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("outcome", AppJsonValue.Text(outcomeToken))
        data.Add("transferId", AppJsonValue.Text(result.TransferId))
        data.Add("targetDeviceId", AppJsonValue.Text(target.DeviceId))
        data.Add("targetDeviceName", AppJsonValue.Text(If(target.DeviceName, "")))
        data.Add("fileCount", AppJsonValue.Number(result.FileCount))
        data.Add("clearBytes", AppJsonValue.Number(result.ClearBytes))
        data.Add("sealedBytes", AppJsonValue.Number(result.SealedBytes))
        data.Add("storedAt", AppJsonValue.Text(result.StoredAt))
        Return data
    End Function

    Private Function ResolveFullPath(baseDir As String, rawPath As String) As String
        Try
            If String.IsNullOrWhiteSpace(rawPath) Then Return Nothing
            Return Path.GetFullPath(rawPath, baseDir)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException
            Return Nothing
        End Try
    End Function

End Module
#End If
