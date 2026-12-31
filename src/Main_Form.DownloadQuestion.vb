#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Drawing
Imports System.Threading.Tasks
Imports System.Windows.Forms

' The question asked before a large file of another computer is downloaded (FMSWIN-1454, FMSWIN-1509):
' a panel in the middle of the media area, not a dialog, so navigation goes on working while it is up.
Partial Public Class Main_Form

    Private Structure DownloadQuestionAnswer
        Friend ReadOnly Approved As Boolean
        Friend ReadOnly Remember As Boolean

        Friend Sub New(approved As Boolean, remember As Boolean)
            Me.Approved = approved
            Me.Remember = remember
        End Sub
    End Structure

    Private download_Question As Panel
    Private download_Question_Answer As TaskCompletionSource(Of DownloadQuestionAnswer)

    ''' <summary>
    ''' Shows the question and waits. Nothing = the viewer moved on and nothing was answered.
    ''' </summary>
    Private Async Function AskBeforeDownload(session As ResourceSession, filePath As String, generation As Integer) As Task(Of DownloadQuestionAnswer?)
        CloseDownloadQuestion()
        BlankActiveMediaSurface()
        ShowFilePosition(filePath)

        Dim entry As ResourceEntry = session.EntryAt(filePath)
        Dim cacheProbePath As String = If(Not String.IsNullOrWhiteSpace(session.SessionDir), session.SessionDir, RemoteCachePaths.CacheRoot())
        Dim freeBytes As Long? = RemoteDownloadRules.TryAvailableFreeBytes(cacheProbePath)
        Dim questionText As String = RemoteDownloadRules.QuestionText(
            If(entry?.Name, ""),
            If(entry Is Nothing, 0L, entry.Length),
            session.Resource,
            freeBytes)

        Dim answer As New TaskCompletionSource(Of DownloadQuestionAnswer)()
        Dim panel As Panel = BuildDownloadQuestion(questionText, answer)
        download_Question = panel
        download_Question_Answer = answer
        panel_Media.Controls.Add(panel)
        Try
            While Not answer.Task.IsCompleted
                If generation <> media_Generation OrElse session IsNot ActiveResourceSession() OrElse
                   IsDisposed OrElse download_Question IsNot panel Then Return Nothing
                panel.Location = New Point(Math.Max(0, (panel_Media.ClientSize.Width - panel.Width) \ 2),
                                           Math.Max(0, (panel_Media.ClientSize.Height - panel.Height) \ 2))
                panel.BringToFront()
                Await Task.WhenAny(answer.Task, Task.Delay(loading_Badge_Frame_Ms))
            End While
            If generation <> media_Generation OrElse session IsNot ActiveResourceSession() OrElse IsDisposed Then Return Nothing
            Return answer.Task.Result
        Finally
            If download_Question Is panel Then
                download_Question = Nothing
                download_Question_Answer = Nothing
            End If
            panel.Parent?.Controls.Remove(panel)
            panel.Dispose()
        End Try
    End Function

    Private Function BuildDownloadQuestion(text As String, answer As TaskCompletionSource(Of DownloadQuestionAnswer)) As Panel
        Dim pad As Integer = UiScale.Px(16, GetCurrentDpiScale())
        Dim maxTextWidth As Integer = Math.Max(pad * 10, panel_Media.ClientSize.Width - pad * 4)
        Dim layout As New FlowLayoutPanel With {
            .Name = "download_Question",
            .FlowDirection = FlowDirection.TopDown,
            .WrapContents = False,
            .AutoSize = True,
            .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .BackColor = Color.FromArgb(24, 24, 24),
            .ForeColor = Color.White,
            .BorderStyle = BorderStyle.FixedSingle,
            .Padding = New Padding(pad),
            .Font = New Font("Segoe UI", 11.0F * TextPointScale(TextSystemDpi()), FontStyle.Regular)
        }
        layout.Controls.Add(New Label With {
            .AutoSize = True,
            .MaximumSize = New Size(maxTextWidth, 0),
            .Margin = New Padding(0, 0, 0, pad),
            .Text = text})
        Dim rememberCheck As New CheckBox With {
            .Name = "chk_DownloadQuestionRemember",
            .AutoSize = True,
            .MaximumSize = New Size(maxTextWidth, 0),
            .ForeColor = Color.White,
            .BackColor = Color.Transparent,
            .TabStop = False,
            .UseMnemonic = False,
            .Margin = New Padding(0, 0, 0, pad),
            .Text = Localization.T("Больше не спрашивать для больших удалённых файлов")
        }
        layout.Controls.Add(rememberCheck)
        Dim buttons As New FlowLayoutPanel With {
            .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = False, .Margin = Padding.Empty}
        buttons.Controls.Add(DownloadQuestionButton(Localization.T("Скачать"), Sub() answer.TrySetResult(New DownloadQuestionAnswer(True, rememberCheck.Checked))))
        buttons.Controls.Add(DownloadQuestionButton(Localization.T("Отмена"), Sub() answer.TrySetResult(New DownloadQuestionAnswer(False, False))))
        layout.Controls.Add(buttons)
        AddHandler layout.Disposed, Sub() layout.Font.Dispose()
        Return layout
    End Function

    Private Shared Function DownloadQuestionButton(text As String, clicked As Action) As Button
        ' No tab stop: a focused button would take the arrow keys away from navigation.
        Dim button As New Button With {
            .Text = text, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .FlatStyle = FlatStyle.Flat, .TabStop = False, .UseMnemonic = False}
        AddHandler button.Click, Sub() clicked()
        Return button
    End Function

    ''' <summary>Takes an unanswered question off the screen; its waiter returns "nothing answered".</summary>
    Private Sub CloseDownloadQuestion()
        If download_Question Is Nothing Then Return
        download_Question.Visible = False
        download_Question = Nothing
        download_Question_Answer = Nothing
    End Sub

    ''' <summary>The status bar's number and name for a file that is selected but not shown.</summary>
    Private Sub ShowFilePosition(filePath As String)
        lbl_File_Number.Text = Localization.TF("{0} из {1}", current_File_Index + 1, total_File_Count)
        lbl_Current_File.Text = CurrentFileDisplayName(filePath)
    End Sub

    ''' <summary>A file whose download the person refused or stopped: selected, not shown, no error.</summary>
    Private Sub ShowDownloadCancelled(filePath As String)
        BlankActiveMediaSurface()
        ShowFilePosition(filePath)
        lbl_Status.Text = Localization.T("Загрузка отменена")
    End Sub

    ''' <summary>Esc on a question or a running download (the ladder's CancelDownload rung).</summary>
    Private Sub CancelResourceDownload()
        If download_Question_Answer IsNot Nothing Then
            download_Question_Answer.TrySetResult(New DownloadQuestionAnswer(False, False))
        ElseIf remote_Stream_Open_Cancel IsNot Nothing Then
            remote_Stream_Cancelled_By_User = remote_Stream_Open_Cancel
            remote_Stream_Open_Cancel.Cancel()
        ElseIf resource_Display_Cancel IsNot Nothing Then
            resource_Cancelled_By_User = resource_Display_Cancel
            resource_Display_Cancel.Cancel()
        End If
    End Sub

End Class
#End If
