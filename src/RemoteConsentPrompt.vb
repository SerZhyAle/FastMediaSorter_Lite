#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

Friend NotInheritable Class RemoteConsentPrompt
    Implements IRemoteControlConsentPrompt

    Private ReadOnly _caption As String
    Private ReadOnly _post As Action(Of Action)
    Private ReadOnly _show As Action(Of Ask_Dialog)

    Friend Sub New(caption As String, post As Action(Of Action), show As Action(Of Ask_Dialog))
        _caption = caption
        _post = post
        _show = show
    End Sub

    Public Function AskAsync(request As RemoteControlConsentRequest, ct As CancellationToken) As Task(Of Boolean) Implements IRemoteControlConsentPrompt.AskAsync
        If request Is Nothing OrElse ct.IsCancellationRequested Then Return Task.FromResult(False)
        Dim result As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        _post.Invoke(
            Sub()
                Try
                    If ct.IsCancellationRequested Then
                        result.TrySetResult(False)
                        Return
                    End If
                    Dim buttons As New List(Of AskButton) From {
                        New AskButton(Localization.T("Разрешить"), role:=ButtonGlyphRole.Affirmative),
                        New AskButton(Localization.T("Отмена"), role:=ButtonGlyphRole.Dismissing)}
                    Dim spec As New AskSpec(_caption, Compose(request), AskIcon.Question, buttons, defaultIndex:=1, cancelIndex:=1)
                    Using dialog As New Ask_Dialog(spec)
                        Using registration = ct.Register(Sub()
                                                             result.TrySetResult(False)
                                                             _post.Invoke(Sub()
                                                                              If Not dialog.IsDisposed Then dialog.Close()
                                                                          End Sub)
                                                         End Sub)
                            If Not ct.IsCancellationRequested Then _show.Invoke(dialog)
                            result.TrySetResult(dialog.Answer = 0 AndAlso Not ct.IsCancellationRequested)
                        End Using
                    End Using
                Catch ex As Exception
                    AppFileLogger.WriteLine("Remote command: the question could not be shown - " & ex.GetType().Name)
                    result.TrySetResult(False)
                End Try
            End Sub)
        Return result.Task
    End Function

    ''' <summary>The question in the program's words. The controller's name and the arguments are data of another device: control characters are dropped and
    ''' both are cut, so they cannot shape the question.</summary>
    Friend Shared Function Compose(request As RemoteControlConsentRequest) As String
        Dim name As String = Clean(request.ControllerDeviceName, 64)
        If name.Length = 0 Then name = Localization.T("неизвестное устройство")
        Dim text As New StringBuilder()
        text.Append(Localization.TF("Устройство «{0}» просит выполнить на этом компьютере команду «{1}».", name, VerbWords(request.Verb)))
        Dim args As String = If(request.ArgsJson, "{}")
        If Not String.Equals(args, "{}", StringComparison.Ordinal) Then
            text.Append(vbCrLf & vbCrLf).Append(Localization.T("Параметры команды")).Append(vbCrLf).Append(Clean(args, 200))
        End If
        text.Append(vbCrLf & vbCrLf).Append(Localization.TF("Действие команды ({0}).", RiskWords(request.Risk)))
        Return text.ToString()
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
            Case "conformance read" : Return Localization.T("проверка разрешения на чтение")
            Case "conformance confirm" : Return Localization.T("проверка подтверждения")
#End If
            Case Else : Return Clean(verb, 64)
        End Select
    End Function

    Friend Shared Function RiskWords(risk As RemoteControlRisk) As String
        Select Case risk
            Case RemoteControlRisk.Safe : Return Localization.T("Безопасные команды")
            Case RemoteControlRisk.ReadsUserData : Return Localization.T("читает ваши данные")
            Case RemoteControlRisk.WritesUserData : Return Localization.T("изменяет ваши данные")
            Case Else : Return Localization.T("передаёт данные с компьютера")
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
