#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Text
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

Friend NotInheritable Class RemoteConsentPrompt
    Implements IRemoteControlConsentPrompt

    Private ReadOnly _program As String
    Private ReadOnly _post As Action(Of Action)
    Private ReadOnly _mainWindow As Func(Of Form)
    Private ReadOnly _pending As ExternalControlPendingList

    ''' <param name="program">The visible name of the running program (a <c>ProductNames</c> constant): the <c>{program}</c> of <c>prompt-title</c>.</param>
    ''' <param name="post">Runs an action on the program's UI thread (posted; the caller does not wait).</param>
    ''' <param name="mainWindow">The program's main window, called on the UI thread, for the screen the window opens on; Nothing, or a call that gives
    ''' Nothing (a tray program with its window closed), puts the window on the screen under the pointer.</param>
    ''' <param name="pending">The list T2 reads; the program's <c>ExternalControlPendingList.Current</c> unless a test gives its own.</param>
    Friend Sub New(program As String, post As Action(Of Action), mainWindow As Func(Of Form), Optional pending As ExternalControlPendingList = Nothing)
        _program = If(program, String.Empty)
        _post = post
        _mainWindow = mainWindow
        _pending = If(pending, ExternalControlPendingList.Current)
    End Sub

    Public Function AskAsync(request As RemoteControlConsentRequest, ct As CancellationToken) As Task(Of Boolean) Implements IRemoteControlConsentPrompt.AskAsync
        If request Is Nothing OrElse ct.IsCancellationRequested Then Return Task.FromResult(False)
        Return AskCoreAsync(request, ct, Environment.TickCount64)
    End Function

    Private Async Function AskCoreAsync(request As RemoteControlConsentRequest, ct As CancellationToken, askedAt As Long) As Task(Of Boolean)
        Dim answer As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Dim id As String = Nothing
        Try
            Dim words As ExternalControlPendingRequest = ComposeWords(request, _program)
            id = _pending.Add(words.Title, words.Detail, words.Kind, Sub(allow) answer.TrySetResult(allow))
            Dim openId As String = id
            Dim notice As IDisposable = Nothing
            Using registration As CancellationTokenRegistration = ct.Register(Sub() answer.TrySetResult(False))
                _post.Invoke(
                    Sub()
                        If answer.Task.IsCompleted Then Return
                        Try
                            notice = Sza.UiKit.Dialogs.KitNotices.Show(
                                RemoteConsentNotice.Notice(words, askedAt, RemoteControlLimits.ConsentWindowSeconds,
                                                           Sub(allowed) _pending.Answer(openId, allowed)))
                        Catch ex As Exception
                            ' The request stays in T2 and the host's time limit still ends it: a window that cannot be built is no answer.
                            AppFileLogger.WriteLine("Remote command: the confirmation window could not be shown - " & ex.GetType().Name)
                        End Try
                    End Sub)
                Try
                    Return Await answer.Task.ConfigureAwait(False)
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
        Return False
    End Function

    ''' <summary>The words of the confirmation (WINDOW.md section 5): the title with the controller's name and this program, what is asked, and the
    ''' kind line. The controller's name and the arguments are data of another device: control characters are dropped and both are cut, so
    ''' they cannot shape the question. The id of the result is empty (the list gives it).</summary>
    Friend Shared Function ComposeWords(request As RemoteControlConsentRequest, program As String) As ExternalControlPendingRequest
        Dim name As String = Clean(request.ControllerDeviceName, 64)
        If name.Length = 0 Then name = Localization.T("неизвестное устройство")
        Dim title As String = ExternalControlWords.TextF(ExternalControlKeys.PromptTitle, name, If(program, String.Empty))
        Dim detail As New StringBuilder()
        detail.Append(VerbWords(request.Verb))
        Dim args As String = If(request.ArgsJson, "{}")
        If Not String.Equals(args, "{}", StringComparison.Ordinal) Then
            Dim shown As String = Clean(args, 200)
            If shown.Length > 0 Then detail.Append(vbCrLf).Append(shown)
        End If
        Dim kind As String = ExternalControlWords.TextF(ExternalControlKeys.PromptKind, ExternalControlWords.ClassName(request.Risk))
        Return New ExternalControlPendingRequest(String.Empty, title, detail.ToString(), kind)
    End Function

    ''' <summary>The confirmation as one text (title, what is asked, the kind line), for a place that shows no window, and for the tests.</summary>
    Friend Shared Function Compose(request As RemoteControlConsentRequest, program As String) As String
        Dim words As ExternalControlPendingRequest = ComposeWords(request, program)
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
            Case "broadcast open" : Return Localization.T("открыть окно трансляций")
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
