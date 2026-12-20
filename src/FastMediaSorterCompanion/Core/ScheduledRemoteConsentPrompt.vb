#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' Non-activating floating consent strip for remote schedule mutations under
''' <see cref="ScheduledRemoteConsent.Ask"/> (DEVICE-EXCHANGE 1.15 item FT).
''' Reuses <see cref="RemoteConsentNotice"/> (<see cref="Sza.UiKit.Model.NoticeKind.Consent"/>)
''' with a live 60-second countdown; the host cancels the request token on timeout.
''' </summary>
Friend NotInheritable Class ScheduledRemoteConsentPrompt
    Implements IScheduledRemoteConsentPrompt

    Private ReadOnly _program As String
    Private ReadOnly _post As Func(Of Action, Boolean)

    Friend Sub New(program As String, post As Func(Of Action, Boolean))
        _program = If(program, String.Empty)
        _post = post
    End Sub

    Public Async Function AskAsync(request As ScheduledRemoteConsentRequest, ct As CancellationToken) As Task(Of Boolean) Implements IScheduledRemoteConsentPrompt.AskAsync
        If request Is Nothing OrElse ct.IsCancellationRequested OrElse _post Is Nothing Then Return False

        Dim askedAt As Long = Environment.TickCount64
        Dim words As ExternalControlPendingRequest = ComposeWords(request, _program)
        Dim timeoutSeconds As Integer = Math.Max(1, request.TimeoutSeconds)
        Dim answer As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Dim notice As IDisposable = Nothing

        Using registration As CancellationTokenRegistration = ct.Register(Sub() answer.TrySetResult(False))
            Dim posted As Boolean = False
            Try
                posted = _post.Invoke(
                    Sub()
                        If answer.Task.IsCompleted Then Return
                        Try
                            KitWindows.EnsureApp()
                            notice = Sza.UiKit.Dialogs.KitNotices.Show(
                                RemoteConsentNotice.Notice(words, askedAt, timeoutSeconds,
                                                           Sub(allowed) answer.TrySetResult(allowed)))
                        Catch ex As Exception
                            AppFileLogger.WriteLine("Remote schedule: the confirmation window could not be shown - " & ex.GetType().Name)
                            answer.TrySetResult(False)
                        End Try
                    End Sub)
            Catch ex As Exception
                AppFileLogger.WriteLine("Remote schedule: could not dispatch confirmation - " & ex.GetType().Name)
                Return False
            End Try

            If Not posted Then Return False

            Try
                Return Await answer.Task.ConfigureAwait(False)
            Finally
                Try
                    _post.Invoke(Sub()
                                     If notice IsNot Nothing Then notice.Dispose()
                                 End Sub)
                Catch
                End Try
            End Try
        End Using
    End Function

    ''' <summary>Composes plain-language title and details naming the requesting device and operation.</summary>
    Friend Shared Function ComposeWords(request As ScheduledRemoteConsentRequest, program As String) As ExternalControlPendingRequest
        Dim name As String = Clean(If(request Is Nothing, String.Empty, request.RequesterDeviceName), 64)
        If name.Length = 0 Then name = Localization.T("неизвестное устройство")
        Dim title As String = ExternalControlWords.TextF(ExternalControlKeys.PromptTitle, name, If(program, String.Empty))

        Dim detail As New StringBuilder()
        detail.Append(VerbSummary(If(request Is Nothing, String.Empty, request.Verb), request IsNot Nothing AndAlso request.IsCreate))

        Dim op As ScheduledOperation = If(request Is Nothing, Nothing, request.Operation)
        If op IsNot Nothing Then
            Dim opName As String = Clean(op.Name, 80)
            If opName.Length > 0 Then
                AppendLabeledLine(detail, Localization.T("Название"), opName)
            End If
            AppendLabeledLine(detail, Localization.T("Действие"), ScheduledText.ShortActionName(op.Action))
            If op.Source IsNot Nothing Then
                Dim srcText As String = Clean(op.Source.Describe(), 160)
                If srcText.Length > 0 Then
                    AppendLabeledLine(detail, Localization.T("Источник"), Localization.LtrValue(srcText))
                End If
            End If
            If op.NeedsDestination AndAlso op.Destination IsNot Nothing Then
                Dim dstText As String = Clean(op.Destination.Describe(), 160)
                If dstText.Length > 0 Then
                    AppendLabeledLine(detail, Localization.T("Назначение"), Localization.LtrValue(dstText))
                End If
            End If
            AppendLabeledLine(detail, Localization.T("Расписание"), ScheduledText.ScheduleText(op))
        End If

        Return New ExternalControlPendingRequest(String.Empty, title, detail.ToString(), String.Empty, String.Empty)
    End Function

    ''' <summary>Returns the confirmation text as a single block for non-window consumers and unit tests.</summary>
    Friend Shared Function Compose(request As ScheduledRemoteConsentRequest, program As String) As String
        Dim words As ExternalControlPendingRequest = ComposeWords(request, program)
        Dim parts As New List(Of String)()
        If words.Title.Length > 0 Then parts.Add(words.Title)
        If words.Detail.Length > 0 Then parts.Add(words.Detail)
        Return String.Join(vbCrLf & vbCrLf, parts)
    End Function

    Private Shared Function VerbSummary(verb As String, isCreate As Boolean) As String
        Select Case If(verb, String.Empty)
            Case "save"
                Return If(isCreate, Localization.T("добавить задачу расписания"), Localization.T("изменить задачу расписания"))
            Case "delete"
                Return Localization.T("удалить задачу расписания")
            Case "run"
                Return Localization.T("запустить задачу расписания")
            Case Else
                Return Localization.T("Операция по расписанию")
        End Select
    End Function

    Private Shared Sub AppendLabeledLine(sb As StringBuilder, label As String, value As String)
        sb.Append(vbCrLf).Append(Localization.SafeFormat("{0}: {1}", New Object() {label, value}))
    End Sub

    Private Shared Function Clean(value As String, maxLength As Integer) As String
        If String.IsNullOrEmpty(value) Then Return String.Empty
        Dim sb As New StringBuilder()
        For Each c As Char In value
            If Not Char.IsControl(c) AndAlso Char.GetUnicodeCategory(c) <> UnicodeCategory.Format Then sb.Append(c)
            If sb.Length >= maxLength Then Exit For
        Next
        Return sb.ToString().Trim()
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(ScheduledRemoteConsentPrompt)
    End Function

End Class
#End If
