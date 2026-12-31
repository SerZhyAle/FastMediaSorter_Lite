#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Concurrent
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion.AppCommands
Imports Sza.AppCommandsKit

' `exchange ask` and `exchange ask-cancel` (FMSWIN-0803, REMOTE-CONTROL 0.25 rule 30): a question with two to four ready
' answers goes to other devices of the account as `device ask`, the first answer wins and the rest are withdrawn. The devices
' and their carriers are the External control controller's own (server directory first, Drive for a Drive-only device), so the
' command line and the window can never disagree about who can be asked. The question text is never written to the log.
Friend Module ShareManagerAskCli

    Friend Const AskVerb As String = "exchange ask"
    Friend Const CancelVerb As String = "exchange ask-cancel"
    ''' <summary>What rule 30 adds to the question's timeout for the device's wait over the server.</summary>
    Private Const ServerSlackSeconds As Integer = 90

    ''' <summary>The questions this manager is waiting on, by question id: `exchange ask-cancel` stops them here.</summary>
    Private ReadOnly Waiting As New ConcurrentDictionary(Of String, CancellationTokenSource)(StringComparer.Ordinal)

    ''' <summary>Checks the arguments of both verbs before the request leaves the client or reaches a device. Pure.</summary>
    Friend Function ValidateArguments(parsed As AppParsedCommand, ByRef refusal As AppCommandRefusal) As Boolean
        refusal = Nothing
        If parsed Is Nothing OrElse parsed.Command Is Nothing Then Return True
        Select Case parsed.Command.Name
            Case AskVerb
                If Values(parsed, "device").Count = 0 Then Return Refuse(refusal, AppCommandsProtocol.DetailMissingValue, "--device")
                For Each d As String In Values(parsed, "device")
                    If String.IsNullOrWhiteSpace(d) Then Return Refuse(refusal, AppCommandsProtocol.DetailBadValue, "--device")
                Next
                Dim seconds As Integer
                If Not TryTimeout(parsed, seconds) Then Return Refuse(refusal, AppCommandsProtocol.DetailBadValue, "--timeout")
                Dim id As String = If(parsed.Has("question-id"), parsed.Value("question-id"), "q")
                Dim question As RemoteControlPhoneQuestion = Nothing
                Dim wrong As String = RemoteControlPhoneQuestion.TryCreate(id, If(parsed.Value("question"), ""), Values(parsed, "option"),
                                                                           RemoteControlPhoneQuestion.DefaultSeconds, question)
                Select Case wrong
                    Case "question-id" : Return Refuse(refusal, AppCommandsProtocol.DetailBadValue, "--question-id")
                    Case "question" : Return Refuse(refusal, AppCommandsProtocol.DetailBadValue, "--question")
                    Case "options" : Return Refuse(refusal, AppCommandsProtocol.DetailBadValue, "--option")
                End Select
                If parsed.Has("default") AndAlso Not question.Options.Contains(If(parsed.Value("default"), "")) Then
                    Return Refuse(refusal, AppCommandsProtocol.DetailBadValue, "--default")
                End If
                If parsed.Has("stop-file") AndAlso String.IsNullOrWhiteSpace(parsed.Value("stop-file")) Then
                    Return Refuse(refusal, AppCommandsProtocol.DetailBadValue, "--stop-file")
                End If
                Return True
            Case CancelVerb
                If Not RemoteControlPhoneQuestion.ValidId(parsed.Value("question-id")) Then
                    Return Refuse(refusal, AppCommandsProtocol.DetailBadValue, "--question-id")
                End If
                For Each d As String In Values(parsed, "device")
                    If String.IsNullOrWhiteSpace(d) Then Return Refuse(refusal, AppCommandsProtocol.DetailBadValue, "--device")
                Next
                Return True
            Case Else
                Return True
        End Select
    End Function

    ''' <summary>The question's timeout in seconds: the default when left out, else 10..480 (the table's bound).</summary>
    Friend Function TryTimeout(parsed As AppParsedCommand, ByRef seconds As Integer) As Boolean
        seconds = ShareManagerCommandTable.AskDefaultTimeoutSeconds
        If parsed Is Nothing OrElse Not parsed.Has("timeout") Then Return True
        Return Integer.TryParse(parsed.Value("timeout"), NumberStyles.None, CultureInfo.InvariantCulture, seconds) AndAlso
               seconds >= ShareManagerCommandTable.AskMinTimeoutSeconds AndAlso seconds <= ShareManagerCommandTable.AskMaxTimeoutSeconds
    End Function

    ''' <summary>The bound of every device's wait: the device's own wait over the server (rule 30: timeout + 90 s), which also
    ''' cuts a Drive wait to what one command of the command line may last (APP-COMMANDS rule 8).</summary>
    Friend Function CapMs(timeoutSeconds As Integer) As Integer
        Return (timeoutSeconds + ServerSlackSeconds) * 1000
    End Function

    ''' <summary>One `--device` query against the devices that take commands: exact id, then exact name (ignoring case), then a
    ''' unique part of a name. Nothing and the candidates when it is not one device. Pure.</summary>
    Friend Function ResolveDevice(devices As IReadOnlyList(Of RemoteControlTargetDevice), query As String,
                                  ByRef candidates As List(Of RemoteControlTargetDevice)) As RemoteControlTargetDevice
        candidates = New List(Of RemoteControlTargetDevice)()
        If devices Is Nothing OrElse String.IsNullOrWhiteSpace(query) Then Return Nothing
        Dim wanted As String = query.Trim()
        For Each d As RemoteControlTargetDevice In devices
            If d IsNot Nothing AndAlso String.Equals(d.DeviceId, wanted, StringComparison.Ordinal) Then Return d
        Next
        For Each d As RemoteControlTargetDevice In devices
            If d IsNot Nothing AndAlso String.Equals(If(d.DeviceName, ""), wanted, StringComparison.OrdinalIgnoreCase) Then candidates.Add(d)
        Next
        If candidates.Count = 0 Then
            For Each d As RemoteControlTargetDevice In devices
                If d IsNot Nothing AndAlso Not String.IsNullOrEmpty(d.DeviceName) AndAlso
                   d.DeviceName.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0 Then candidates.Add(d)
            Next
        End If
        If candidates.Count = 1 Then
            Dim only As RemoteControlTargetDevice = candidates(0)
            candidates.Clear()
            Return only
        End If
        Return Nothing
    End Function

    Friend Async Function ExecuteAsync(parsed As AppParsedCommand, workingDir As String, requestId As String) As Task(Of AppCommandResponse)
        Dim refusal As AppCommandRefusal = Nothing
        If Not ValidateArguments(parsed, refusal) Then
            Return AppCommandsProtocol.ReasonResponse(requestId, refusal.Reason, ShareManagerCommandText.ForRefusal(refusal))
        End If
        If Not ExchangeFeatures.IsEnabled() Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, ShareManagerCommandText.ExchangeNotSetUp())
        End If
        Dim runtime As ExternalControlControllerHost = ExternalControlManagerController.Current().Runtime
        Dim devices As IReadOnlyList(Of RemoteControlTargetDevice) = If(runtime.Devices Is Nothing, Nothing, runtime.Devices.Invoke())
        Dim chosen As New List(Of RemoteControlTargetDevice)()
        For Each query As String In Values(parsed, "device")
            Dim candidates As List(Of RemoteControlTargetDevice) = Nothing
            Dim device As RemoteControlTargetDevice = ResolveDevice(devices, query, candidates)
            If device Is Nothing Then
                If candidates.Count > 1 Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                        Localization.TF("Найдено несколько устройств по запросу {0}: {1}", query, Labels(candidates)))
                End If
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.TF("Устройство не найдено: {0}", query))
            End If
            If Not chosen.Contains(device) Then chosen.Add(device)
        Next
        If String.Equals(parsed.Command.Name, CancelVerb, StringComparison.Ordinal) Then
            Return Await CancelAsync(parsed.Value("question-id"), chosen, runtime, requestId).ConfigureAwait(False)
        End If
        Return Await AskAsync(parsed, workingDir, requestId, chosen, runtime).ConfigureAwait(False)
    End Function

    Private Async Function AskAsync(parsed As AppParsedCommand, workingDir As String, requestId As String,
                                    chosen As List(Of RemoteControlTargetDevice), runtime As ExternalControlControllerHost) As Task(Of AppCommandResponse)
        Dim seconds As Integer
        TryTimeout(parsed, seconds)
        Dim id As String = If(parsed.Has("question-id"), parsed.Value("question-id"), ExchangeIds.NewId())
        Dim question As RemoteControlPhoneQuestion = Nothing
        RemoteControlPhoneQuestion.TryCreate(id, parsed.Value("question"), Values(parsed, "option"), seconds, question)
        ' The stopper is cancelled only to withdraw (ask-cancel, the stop file); the watch has a token of its own to end it.
        Dim stopper As New CancellationTokenSource()
        If Not Waiting.TryAdd(id, stopper) Then
            stopper.Dispose()
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Busy, Localization.TF("Вопрос {0} ещё ждёт ответа.", id))
        End If
        Dim watchEnd As New CancellationTokenSource()
        Dim watch As Task = If(parsed.Has("stop-file"),
                               WatchStopFileAsync(FullPath(workingDir, parsed.Value("stop-file")), stopper, watchEnd.Token),
                               Task.CompletedTask)
        Dim result As PhoneQuestionResult = Nothing
        Try
            result = Await RemoteControlPhoneAsk.AskAsync(question, chosen, runtime.CarrierOf, CapMs(seconds), stopper.Token).ConfigureAwait(False)
        Finally
            Dim removed As CancellationTokenSource = Nothing
            Waiting.TryRemove(id, removed)
            watchEnd.Cancel()
        End Try
        Await watch.ConfigureAwait(False)
        watchEnd.Dispose()
        stopper.Dispose()
        Return Answer(requestId, question, If(parsed.Has("default"), parsed.Value("default"), Nothing), result)
    End Function

    ''' <summary>Rule 30's outcome as the answer of the command (the table's exit codes).</summary>
    Friend Function Answer(requestId As String, question As RemoteControlPhoneQuestion, defaultAnswer As String,
                           result As PhoneQuestionResult) As AppCommandResponse
        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        Dim answerText As String = result.Answer
        Dim index As Integer? = result.Index
        Dim defaulted As Boolean = False
        If String.Equals(result.Outcome, PhoneQuestionOutcomes.NoReply, StringComparison.Ordinal) AndAlso defaultAnswer IsNot Nothing Then
            Dim at As Integer = -1
            For i As Integer = 0 To question.Options.Count - 1
                If String.Equals(question.Options(i), defaultAnswer, StringComparison.Ordinal) Then at = i
            Next
            If at >= 0 Then
                answerText = defaultAnswer
                index = at
                defaulted = True
            End If
        End If
        data.Add("outcome", AppJsonValue.Text(result.Outcome))
        data.Add("answer", AppJsonValue.Text(answerText))
        If index.HasValue Then data.Add("index", AppJsonValue.Number(index.Value)) Else data.Add("index", AppJsonValue.Null)
        data.Add("defaulted", AppJsonValue.Flag(defaulted))
        data.Add("questionId", AppJsonValue.Text(question.Id))
        data.Add("deviceId", AppJsonValue.Text(If(result.AnsweredBy Is Nothing, "", result.AnsweredBy.DeviceId)))
        data.Add("deviceName", AppJsonValue.Text(If(result.AnsweredBy Is Nothing, "", If(result.AnsweredBy.DeviceName, ""))))
        Dim list As AppJsonValue = AppCommandsProtocol.JsonArr()
        For Each t As PhoneQuestionTarget In result.Targets
            Dim o As AppJsonValue = AppCommandsProtocol.JsonObj()
            o.Add("deviceId", AppJsonValue.Text(t.DeviceId))
            o.Add("name", AppJsonValue.Text(If(t.DeviceName, "")))
            o.Add("product", AppJsonValue.Text(If(t.Product, "")))
            o.Add("outcome", AppJsonValue.Text(t.Outcome))
            list.Add(o)
        Next
        data.Add("devices", list)

        Dim response As AppCommandResponse
        Select Case result.Outcome
            Case PhoneQuestionOutcomes.Answered
                Dim who As String = If(result.AnsweredBy Is Nothing, "", Label(result.AnsweredBy))
                response = AppCommandsProtocol.DoneResponse(requestId, Localization.TF("Ответ с устройства {0}: {1}", who, answerText), data)
            Case PhoneQuestionOutcomes.NoReply
                If defaulted Then
                    response = AppCommandsProtocol.DoneResponse(requestId, Localization.TF("Ответа нет, взят ответ по умолчанию: {0}", answerText), data)
                Else
                    response = AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Timeout, ShareManagerCommandText.ForReason(AppCommandReason.Timeout))
                End If
            Case PhoneQuestionOutcomes.Withdrawn
                response = AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Cancelled, Localization.T("Вопрос отозван."))
            Case PhoneQuestionOutcomes.Unreachable
                response = AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, Localization.T("Ни одно из устройств не удалось спросить."))
            Case Else
                response = AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], ShareManagerCommandText.ForReason(AppCommandReason.[Error]))
        End Select
        response.Data = data
        Return response
    End Function

    ''' <summary>Stops a question this manager waits on; otherwise sends the withdrawal to the named devices.</summary>
    Private Async Function CancelAsync(id As String, chosen As List(Of RemoteControlTargetDevice), runtime As ExternalControlControllerHost,
                                       requestId As String) As Task(Of AppCommandResponse)
        Dim withdrawn As Boolean = StopWaiting(id)
        Dim list As AppJsonValue = AppCommandsProtocol.JsonArr()
        If Not withdrawn Then
            For Each device As RemoteControlTargetDevice In chosen
                Dim carrier As IRemoteCommandCarrier = If(runtime.CarrierOf Is Nothing, Nothing, runtime.CarrierOf.Invoke(device))
                Dim cancelled As Boolean = Await RemoteControlPhoneQuestion.WithdrawAsync(device, carrier, id,
                    RemoteControlPhoneQuestion.WithdrawWaitMs, CancellationToken.None).ConfigureAwait(False)
                withdrawn = withdrawn OrElse cancelled
                Dim o As AppJsonValue = AppCommandsProtocol.JsonObj()
                o.Add("deviceId", AppJsonValue.Text(device.DeviceId))
                o.Add("name", AppJsonValue.Text(If(device.DeviceName, "")))
                o.Add("product", AppJsonValue.Text(If(device.ProgramName, "")))
                o.Add("cancelled", AppJsonValue.Flag(cancelled))
                list.Add(o)
            Next
        End If
        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("outcome", AppJsonValue.Text(If(withdrawn, ShareManagerCommandTable.AskWithdrawn, ShareManagerCommandTable.AskNothingToWithdraw)))
        data.Add("questionId", AppJsonValue.Text(id))
        data.Add("devices", list)
        Return AppCommandsProtocol.DoneResponse(requestId,
            If(withdrawn, Localization.T("Вопрос отозван."), Localization.TF("Нет ожидающего вопроса с номером {0}.", id)), data)
    End Function

    ''' <summary>True when a question of this manager with <paramref name="id"/> was waiting and is now stopped.</summary>
    Friend Function StopWaiting(id As String) As Boolean
        Dim stopper As CancellationTokenSource = Nothing
        If id Is Nothing OrElse Not Waiting.TryGetValue(id, stopper) Then Return False
        Try
            stopper.Cancel()
            Return True
        Catch ex As ObjectDisposedException
            Return False
        End Try
    End Function

    ''' <summary>The library's presence-only stop-file watch (CLI-EVENT-STREAM rules 14 and 15).</summary>
    Private Function WatchStopFileAsync(path As String, stopper As CancellationTokenSource, ended As CancellationToken) As Task
        If path Is Nothing Then Return Task.CompletedTask
        Return AppStopFileWatcher.WatchAsync(path, stopper, ended)
    End Function

    Private Function Values(parsed As AppParsedCommand, name As String) As List(Of String)
        Dim list As IReadOnlyList(Of String) = Nothing
        If parsed Is Nothing OrElse Not parsed.Options.TryGetValue(name, list) OrElse list Is Nothing Then Return New List(Of String)()
        Return New List(Of String)(list)
    End Function

    Private Function Refuse(ByRef refusal As AppCommandRefusal, detail As String, token As String) As Boolean
        refusal = AppCommandRefusal.ForHost(AppCommandReason.BadArgument, detail, token, Nothing, AppExitCode.Usage)
        Return False
    End Function

    ''' <summary>Combines a device name with its item CX program display name (DEVICE-EXCHANGE item JA, DN-3).</summary>
    Friend Function FormatDeviceWithProgram(name As String, product As String) As String
        Dim cleanName As String = If(name, "").Trim()
        Dim cleanProduct As String = If(product, "").Trim()
        Dim programLabel As String = ExternalControlWords.ProgramDisplayName(cleanProduct)
        If programLabel.Length = 0 Then Return cleanName
        If cleanName.Length = 0 OrElse String.Equals(cleanName, cleanProduct, StringComparison.Ordinal) Then Return programLabel
        Return ExternalControlModel.DeviceWithProgram(cleanName, programLabel)
    End Function

    Private Function Label(device As RemoteControlTargetDevice) As String
        Dim display As String = FormatDeviceWithProgram(device.DeviceName, device.ProgramName)
        Return If(display.Length = 0, device.DeviceId, display)
    End Function

    ''' <summary>Formats ambiguous-device candidates with program identity and device id (DN-3).</summary>
    Friend Function Labels(devices As List(Of RemoteControlTargetDevice)) As String
        Dim parts As New List(Of String)(devices.Count)
        For Each d As RemoteControlTargetDevice In devices
            Dim display As String = FormatDeviceWithProgram(d.DeviceName, d.ProgramName)
            parts.Add(If(display.Length = 0, d.DeviceId, display & " (" & d.DeviceId & ")"))
        Next
        Return String.Join(", ", parts)
    End Function

    Private Function FullPath(baseDir As String, raw As String) As String
        Try
            If String.IsNullOrWhiteSpace(raw) Then Return Nothing
            Dim root As String = If(String.IsNullOrWhiteSpace(baseDir), Environment.CurrentDirectory, baseDir)
            Return Path.GetFullPath(If(Path.IsPathRooted(raw), raw, Path.Combine(root, raw)))
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse
                                   TypeOf ex Is PathTooLongException OrElse TypeOf ex Is IOException
            Return Nothing
        End Try
    End Function

End Module
#End If
