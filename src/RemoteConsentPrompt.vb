#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

' The consent prompt of REMOTE-CONTROL rule 10 on this program (one class, linked into the viewer and the Share Manager).
'
' FMSWIN-0387 P3: the question is no modal question box any more. A request is composed into the words of WINDOW.md section 5 (ExternalControlWords),
' added to the program's ExternalControlPendingList - which T2 of the External control window reads - and shown in a RemoteConsentWindow (a small
' topmost window that does not take the focus). The Task completes with the FIRST answer, from the window or from T2 (both go through
' ExternalControlPendingList.Answer, which lets only the first one through).
'
' The 60 seconds are decided in ONE place: the command host (ExchangeCommandTarget.AskAsync waits Task.Delay(ConsentWindow) and then cancels the
' token it gave this prompt). This class never starts a timer that decides: on cancellation it withdraws the window and the list entry and
' answers False, which is "declined" (rule 10). The window only SHOWS the time left, counted from the moment AskAsync was called.

''' <summary>Pure context for a remote <c>share add</c> consent question (shared by the prompt and tests).</summary>
Friend NotInheritable Class RemoteShareConsentContext
    Public Property Writable As Boolean = True
    Public Property AccountConfigured As Boolean
    Public Property PublishAllOn As Boolean
    Public Property AlreadyPublished As Boolean

    Public ReadOnly Property OffersPerFolderPublish As Boolean
        Get
            Return AccountConfigured AndAlso Not PublishAllOn AndAlso Not AlreadyPublished
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return NameOf(RemoteShareConsentContext)
    End Function
End Class

Friend NotInheritable Class RemoteConsentPrompt
    Implements IRemoteControlConsentPrompt
    Implements IRemoteControlConsentOutcomePrompt

    Private ReadOnly _program As String
    Private ReadOnly _post As Action(Of Action)
    Private ReadOnly _mainWindow As Func(Of Form)
    Private ReadOnly _pending As ExternalControlPendingList
    Private ReadOnly _shareContext As Func(Of String, RemoteShareConsentContext)

    ''' <param name="program">The visible name of the running program (a <c>ProductNames</c> constant): the <c>{program}</c> of <c>prompt-title</c>.</param>
    ''' <param name="post">Runs an action on the program's UI thread (posted; the caller does not wait).</param>
    ''' <param name="mainWindow">The program's main window, called on the UI thread, for the screen the window opens on; Nothing, or a call that gives
    ''' Nothing (a tray program with its window closed), puts the window on the screen under the pointer.</param>
    ''' <param name="pending">The list T2 reads; the program's <c>ExternalControlPendingList.Current</c> unless a test gives its own.</param>
    ''' <param name="shareContext">Optional provider of <see cref="RemoteShareConsentContext"/> for a <c>share add</c> folder.</param>
    Friend Sub New(program As String, post As Action(Of Action), mainWindow As Func(Of Form),
                   Optional pending As ExternalControlPendingList = Nothing,
                   Optional shareContext As Func(Of String, RemoteShareConsentContext) = Nothing)
        _program = If(program, String.Empty)
        _post = post
        _mainWindow = mainWindow
        _pending = If(pending, ExternalControlPendingList.Current)
        _shareContext = shareContext
    End Sub

    Public Async Function AskAsync(request As RemoteControlConsentRequest, ct As CancellationToken) As Task(Of Boolean) Implements IRemoteControlConsentPrompt.AskAsync
        Dim outcome As RemoteControlConsentOutcome = Await AskOutcomeAsync(request, ct).ConfigureAwait(False)
        Return outcome <> RemoteControlConsentOutcome.Declined
    End Function

    Public Function AskOutcomeAsync(request As RemoteControlConsentRequest, ct As CancellationToken) As Task(Of RemoteControlConsentOutcome) Implements IRemoteControlConsentOutcomePrompt.AskOutcomeAsync
        If request Is Nothing OrElse ct.IsCancellationRequested Then Return Task.FromResult(RemoteControlConsentOutcome.Declined)
        Return AskCoreAsync(request, ct, Environment.TickCount64)
    End Function

    Private Async Function AskCoreAsync(request As RemoteControlConsentRequest, ct As CancellationToken, askedAt As Long) As Task(Of RemoteControlConsentOutcome)
        Dim answer As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Dim id As String = Nothing
        Try
            Dim shareCtx As RemoteShareConsentContext = Nothing
            If String.Equals(request.Verb, "share add", StringComparison.Ordinal) AndAlso _shareContext IsNot Nothing Then
                Try
                    shareCtx = _shareContext.Invoke(ExtractArgString(request.ArgsJson, "folder"))
                Catch ex As Exception
                    AppFileLogger.WriteLine("Remote command: share context lookup failed - " & ex.GetType().Name)
                End Try
            End If
            Dim words As ExternalControlPendingRequest = ComposeWords(request, _program, shareCtx)
            id = _pending.Add(words.Title, words.Detail, words.Kind, Sub(allow) answer.TrySetResult(allow), words.AllowLabel)
            Dim openId As String = id
            Dim notice As IDisposable = Nothing
            Using registration As CancellationTokenRegistration = ct.Register(Sub() answer.TrySetResult(False))
                _post.Invoke(
                    Sub()
                        If answer.Task.IsCompleted Then Return
                        Try
                            KitWindows.EnsureApp()
                            notice = Sza.UiKit.Dialogs.KitNotices.Show(
                                RemoteConsentNotice.Notice(words, askedAt, RemoteControlLimits.ConsentWindowSeconds,
                                                           Sub(allowed) _pending.Answer(openId, allowed)))
                        Catch ex As Exception
                            ' The request stays in T2 and the host's time limit still ends it: a window that cannot be built is no answer.
                            AppFileLogger.WriteLine("Remote command: the confirmation window could not be shown - " & ex.GetType().Name)
                        End Try
                    End Sub)
                Try
                    Dim allowed As Boolean = Await answer.Task.ConfigureAwait(False)
                    If Not allowed Then Return RemoteControlConsentOutcome.Declined
                    If shareCtx IsNot Nothing AndAlso shareCtx.OffersPerFolderPublish Then Return RemoteControlConsentOutcome.AllowAndPublish
                    Return RemoteControlConsentOutcome.Allow
                Finally
                    _pending.Remove(openId)
                    _post.Invoke(Sub()
                                     If notice IsNot Nothing Then notice.Dispose()
                                 End Sub)
                End Try
            End Using
        Catch ex As Exception
            AppFileLogger.WriteLine("Remote command: the question could not be asked - " & ex.GetType().Name)
            If id IsNot Nothing Then _pending.Remove(id)
        End Try
        Return RemoteControlConsentOutcome.Declined
    End Function

    ''' <summary>The words of the confirmation (WINDOW.md section 5): the title with the controller's name and this program, what is asked, and the
    ''' kind line. The controller's name and the arguments are data of another device: control characters are dropped and both are cut, so
    ''' they cannot shape the question. The id of the result is empty (the list gives it).</summary>
    Friend Shared Function ComposeWords(request As RemoteControlConsentRequest, program As String,
                                        Optional shareContext As RemoteShareConsentContext = Nothing) As ExternalControlPendingRequest
        Dim name As String = Clean(request.ControllerDeviceName, 64)
        If name.Length = 0 Then name = Localization.T("неизвестное устройство")
        Dim title As String = ExternalControlWords.TextF(ExternalControlKeys.PromptTitle, name, If(program, String.Empty))
        Dim detail As New StringBuilder()
        detail.Append(VerbWords(request.Verb))
        For Each line As String In FormatArgs(request.Verb, request.ArgsJson)
            detail.Append(vbCrLf).Append(line)
        Next
        Dim allowLabel As String = String.Empty
        If String.Equals(request.Verb, "share add", StringComparison.Ordinal) Then
            Dim writable As Boolean = If(shareContext Is Nothing, True, shareContext.Writable)
            detail.Append(vbCrLf).Append(If(writable,
                                            Localization.T("Доступ: устройства смогут изменять файлы."),
                                            Localization.T("Доступ: только просмотр, без изменения файлов.")))
            If shareContext IsNot Nothing Then
                If shareContext.OffersPerFolderPublish Then
                    detail.Append(vbCrLf).Append(Localization.T("Публикация в учётной записи обмена выключена - без неё телефон не увидит папку. Разрешение откроет и опубликует только эту папку, остальные папки останутся скрыты."))
                    allowLabel = Localization.T("Разрешить и опубликовать")
                ElseIf shareContext.AccountConfigured Then
                    detail.Append(vbCrLf).Append(Localization.T("Папка будет опубликована в вашей учётной записи обмена."))
                Else
                    detail.Append(vbCrLf).Append(Localization.T("Учётная запись обмена не настроена - папка будет открыта только в локальной сети."))
                End If
            End If
        End If
        Dim kind As String = ExternalControlWords.TextF(ExternalControlKeys.PromptKind, ExternalControlWords.ClassName(request.Risk))
        Return New ExternalControlPendingRequest(String.Empty, title, detail.ToString(), kind, allowLabel)
    End Function

    ''' <summary>The confirmation as one text (title, what is asked, the kind line), for a place that shows no window, and for the tests.</summary>
    Friend Shared Function Compose(request As RemoteControlConsentRequest, program As String,
                                   Optional shareContext As RemoteShareConsentContext = Nothing) As String
        Dim words As ExternalControlPendingRequest = ComposeWords(request, program, shareContext)
        Dim parts As New List(Of String)()
        If words.Title.Length > 0 Then parts.Add(words.Title)
        If words.Detail.Length > 0 Then parts.Add(words.Detail)
        If words.Kind.Length > 0 Then parts.Add(words.Kind)
        Return String.Join(vbCrLf & vbCrLf, parts)
    End Function

    Friend Shared Function VerbWords(verb As String) As String
        Select Case verb
            Case "commands" : Return Localization.T("список команд")
            Case "version" : Return Localization.T("версия программы")
            Case "status" : Return Localization.T("состояние программы")
            Case "show" : Return Localization.T("показать окно")
            Case "quit" : Return Localization.T("закрыть программу")
            Case "open" : Return Localization.T("открыть папку или файл")
            Case "file current" : Return Localization.T("показать текущий файл")
            Case "file next" : Return Localization.T("перейти к следующему файлу")
            Case "file previous" : Return Localization.T("перейти к предыдущему файлу")
            Case "file first" : Return Localization.T("перейти к первому файлу")
            Case "file last" : Return Localization.T("перейти к последнему файлу")
            Case "file goto" : Return Localization.T("перейти к нужному файлу")
            Case "slideshow start" : Return Localization.T("начать слайд-шоу")
            Case "slideshow stop" : Return Localization.T("остановить слайд-шоу")
            Case "exchange status" : Return Localization.T("состояние обмена")
            Case "file send" : Return Localization.T("отправить файл с этого компьютера на другое устройство")
            Case "resource list" : Return Localization.T("список ресурсов")
            Case "share list" : Return Localization.T("список общих папок")
            Case "share add" : Return Localization.T("открыть общую папку")
            Case "share remove" : Return Localization.T("убрать общую папку")
            Case "share peer-copy-start" : Return Localization.T("копировать файлы между устройствами")
            Case "share peer-copy-status" : Return Localization.T("состояние копирования между устройствами")
            Case "share peer-copy-cancel" : Return Localization.T("отменить копирование между устройствами")
            Case "broadcast open" : Return Localization.T("открыть окно трансляций")
            Case "broadcast list" : Return Localization.T("список трансляций")
            Case "broadcast stop" : Return Localization.T("остановить активную трансляцию")
            Case "schedule open" : Return Localization.T("открыть окно расписания")
            Case "schedule list" : Return Localization.T("список задач расписания")
            Case "schedule history" : Return Localization.T("журнал расписания")
            Case "schedule run" : Return Localization.T("запустить задачу расписания")
            Case "schedule add" : Return Localization.T("добавить задачу расписания")
            Case "schedule remove" : Return Localization.T("удалить задачу расписания")
            ' FMSWIN-0747: never asked by another device; the lines of the person's own log (section T5) name them.
            Case "setup allow-commands" : Return Localization.T("настройка: команды от других программ")
            Case "setup listen" : Return Localization.T("настройка: команды с других устройств")
            Case "setup grant" : Return Localization.T("разрешение для устройства")
            Case "setup revoke" : Return Localization.T("отзыв разрешений устройства")
            Case "setup ticket-receive" : Return Localization.T("настройка: приём тикетов с телефона")
            Case ExternalControlKeys.NewDevices : Return ExternalControlWords.Text(ExternalControlKeys.NewDevices)
#If REMOTE_CONFORMANCE_BUILD Then
            Case AppCommands.RemoteConformanceVerbs.ReadVerb : Return Localization.T("проверка разрешения на чтение")
            Case AppCommands.RemoteConformanceVerbs.ConfirmVerb : Return Localization.T("проверка подтверждения")
#End If
            Case Else
                ' The `device *` verbs ask in the person's words (the shared runner's word table; 0.12's `device screenshot`
                ' and `device exec` joined it in FMSWIN-0630); anything else shows the cleaned verb name.
                If AppCommands.DeviceVerbRows.IsDeviceVerb(verb) Then Return AppCommands.DeviceVerbs.VerbWord(verb)
                Return Clean(verb, 64)
        End Select
    End Function

    Private Shared Function FormatArgs(verb As String, argsJson As String) As List(Of String)
        Dim lines As New List(Of String)()
        If String.IsNullOrWhiteSpace(argsJson) OrElse String.Equals(argsJson.Trim(), "{}", StringComparison.Ordinal) Then Return lines
        Try
            Using doc As JsonDocument = JsonDocument.Parse(argsJson)
                If doc.RootElement.ValueKind <> JsonValueKind.Object Then
                    Dim fallback As String = StripJsonSyntax(Clean(argsJson, 200))
                    If fallback.Length > 0 Then lines.Add(fallback)
                    Return lines
                End If
                For Each prop As JsonProperty In doc.RootElement.EnumerateObject()
                    ' FMSWIN-0914: the file that would leave the computer is shown whole - a cut path could hide its name.
                    Dim formattedValue As String = If(String.Equals(verb, "file send", StringComparison.Ordinal) AndAlso
                                                      String.Equals(prop.Name, "file", StringComparison.OrdinalIgnoreCase) AndAlso
                                                      prop.Value.ValueKind = JsonValueKind.String,
                                                      Localization.LtrValue(Clean(prop.Value.GetString(), 1024)),
                                                      FormatJsonValue(prop.Name, prop.Value))
                    If formattedValue.Length = 0 Then Continue For
                    Dim label As String = ConsentArgLabel(verb, prop.Name)
                    lines.Add(Localization.SafeFormat("{0}: {1}", New Object() {label, formattedValue}))
                Next
            End Using
        Catch ex As JsonException
            Dim fallback As String = StripJsonSyntax(Clean(argsJson, 200))
            If fallback.Length > 0 Then lines.Add(fallback)
        End Try
        Return lines
    End Function

    Private Shared Function ConsentArgLabel(verb As String, argName As String) As String
        If String.Equals(argName, "folder", StringComparison.OrdinalIgnoreCase) Then
            Return Localization.T("Папка")
        End If
        If String.Equals(verb, "share remove", StringComparison.Ordinal) AndAlso String.Equals(argName, "target", StringComparison.OrdinalIgnoreCase) Then
            Return Localization.T("Папка")
        End If
        Dim localized As String = ExternalControlWords.TargetArgTitle(verb, argName, Localization.CurrentCode)
        If Not String.IsNullOrEmpty(localized) Then Return localized
        Return Clean(argName, 64)
    End Function

    Private Shared Function FormatJsonValue(argName As String, element As JsonElement) As String
        Select Case element.ValueKind
            Case JsonValueKind.String
                Dim text As String = Clean(element.GetString(), 200)
                If text.Length = 0 Then Return String.Empty
                Return If(IsPathArg(argName), Localization.LtrValue(text), text)
            Case JsonValueKind.True
                Return Localization.T("Да")
            Case JsonValueKind.False
                Return Localization.T("Нет")
            Case JsonValueKind.Number
                Return Clean(element.GetRawText(), 64)
            Case JsonValueKind.Array
                Dim items As New List(Of String)()
                For Each item As JsonElement In element.EnumerateArray()
                    Dim part As String = FormatJsonValue(String.Empty, item)
                    If part.Length > 0 Then items.Add(part)
                Next
                Return Clean(String.Join(", ", items), 200)
            Case JsonValueKind.Object
                Dim pairs As New List(Of String)()
                For Each prop As JsonProperty In element.EnumerateObject()
                    Dim inner As String = FormatJsonValue(prop.Name, prop.Value)
                    If inner.Length > 0 Then pairs.Add(Clean(prop.Name, 32) & ": " & inner)
                Next
                Return Clean(String.Join("; ", pairs), 200)
            Case Else
                Return String.Empty
        End Select
    End Function

    Private Shared Function IsPathArg(argName As String) As Boolean
        Return String.Equals(argName, "folder", StringComparison.OrdinalIgnoreCase) OrElse
               String.Equals(argName, "source", StringComparison.OrdinalIgnoreCase) OrElse
               String.Equals(argName, "destination", StringComparison.OrdinalIgnoreCase) OrElse
               String.Equals(argName, "path", StringComparison.OrdinalIgnoreCase) OrElse
               String.Equals(argName, "target", StringComparison.OrdinalIgnoreCase)
    End Function

    Private Shared Function ExtractArgString(argsJson As String, argName As String) As String
        If String.IsNullOrWhiteSpace(argsJson) OrElse String.IsNullOrEmpty(argName) Then Return String.Empty
        Try
            Using doc As JsonDocument = JsonDocument.Parse(argsJson)
                Dim el As JsonElement = Nothing
                If doc.RootElement.ValueKind = JsonValueKind.Object AndAlso
                   doc.RootElement.TryGetProperty(argName, el) AndAlso
                   el.ValueKind = JsonValueKind.String Then
                    Return If(el.GetString(), String.Empty)
                End If
            End Using
        Catch ex As JsonException
        End Try
        Return String.Empty
    End Function

    Private Shared Function StripJsonSyntax(text As String) As String
        If String.IsNullOrEmpty(text) Then Return String.Empty
        Return text.Replace("{"c, " "c).Replace("}"c, " "c).Replace(""""c, String.Empty).Trim()
    End Function

    Private Shared Function Clean(value As String, maxLength As Integer) As String
        If String.IsNullOrEmpty(value) Then Return String.Empty
        Dim sb As New StringBuilder()
        For Each c As Char In value
            If Not Char.IsControl(c) AndAlso Char.GetUnicodeCategory(c) <> Globalization.UnicodeCategory.Format Then sb.Append(c)
            If sb.Length >= maxLength Then Exit For
        Next
        Return sb.ToString().Trim()
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(RemoteConsentPrompt)
    End Function

End Class
#End If
