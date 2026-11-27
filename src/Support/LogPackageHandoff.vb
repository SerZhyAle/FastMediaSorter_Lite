#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Text

''' <summary>
''' What the send-logs hand-off needs from the window around it (FMSWIN-0393 specs/20 slice 20-A4): the owner window
''' of the mail editor, the version, and three ports onto the pinned viewer and the clipboard. A port that is Nothing
''' does nothing. The caller wires <see cref="ViewerIsTopMost"/> to the old <c>MainWindowIsTopMost</c> body,
''' <see cref="SuspendTopMost"/> to <c>Main_Form.SuspendAlwaysOnTop</c>, <see cref="ResumeTopMost"/> to
''' <c>Main_Form.ResumeAlwaysOnTop</c> and <see cref="CopyFile"/> to a logged clipboard file-drop call.
''' </summary>
Friend NotInheritable Class LogPackagePorts

    ''' <summary>The window the mail client's editor is modal to; zero for none.</summary>
    Friend Property OwnerHandle As IntPtr

    ''' <summary>The running version, as the mail subject and body show it.</summary>
    Friend Property Version As String = String.Empty

    ''' <summary>True when the viewer is pinned above all windows (it would cover the mail editor).</summary>
    Friend Property ViewerIsTopMost As Func(Of Boolean)

    ''' <summary>Drops the pin; the answer is not used.</summary>
    Friend Property SuspendTopMost As Func(Of Boolean)

    ''' <summary>Restores the pin (True = it was pinned).</summary>
    Friend Property ResumeTopMost As Action(Of Boolean)

    ''' <summary>Puts the archive on the clipboard as a file; the caller logs a failure.</summary>
    Friend Property CopyFile As Action(Of String)

    Public Overrides Function ToString() As String
        Return NameOf(LogPackagePorts)
    End Function

End Class

''' <summary>
''' The send-logs hand-off without a window: the archive goes to the mail client; when that cannot carry it the
''' answer is a sentence for the caller to show (a <see cref="CommandResult"/> of the neutral tone), otherwise Nothing.
''' Moved from <c>Table_Form.SendLogs.vb</c> (<c>SendPackage</c>, <c>MailBodyTemplate</c>, <c>RevealPackage</c>,
''' <c>DeletePackage</c>). The app opens no network connection for this; no password or address book entry is shown.
''' </summary>
Friend NotInheritable Class LogPackageHandoff

    Private Sub New()
    End Sub

    ''' <summary>
    ''' Hands the archive to the user's mail client. Simple MAPI is the only path that can carry an attachment - a
    ''' "mailto:" URI cannot - so a machine without a MAPI client gets the manual route instead.
    ''' </summary>
    Friend Shared Function Send(zipPath As String, ports As LogPackagePorts) As CommandResult
        Dim usePorts As LogPackagePorts = If(ports, New LogPackagePorts())
        Dim subject As String = ProductNames.Full & " " & usePorts.Version & " - logs"
        Dim body As String = MailBody(usePorts.Version)

        ' Simple MAPI puts its editor up synchronously. A viewer pinned above all windows would otherwise cover that
        ' editor and make it appear hung. The pin is restored as soon as the editor returns.
        Dim restoreMainTopMost As Boolean = usePorts.ViewerIsTopMost IsNot Nothing AndAlso usePorts.ViewerIsTopMost.Invoke()
        If restoreMainTopMost AndAlso usePorts.SuspendTopMost IsNot Nothing Then usePorts.SuspendTopMost.Invoke()
        Try
            ' Owned by the caller's window, so the client's editor is modal to it (053 F-14).
            Select Case MailSender.FollowUpFor(MailSender.Send(zipPath, subject, body, usePorts.OwnerHandle))
                Case MailSender.MailFollowUp.Finished
                    Return Nothing
                Case MailSender.MailFollowUp.DiscardArchive
                    ' Nothing was sent: the archive would otherwise wait in %TEMP% for the next send-logs run a week later.
                    Try
                        File.Delete(zipPath)
                    Catch ex As Exception
                        AppFileLogger.LogException("Send-logs cleanup after cancel", ex)
                    End Try
                    Return Nothing
            End Select
        Finally
            If restoreMainTopMost AndAlso usePorts.ResumeTopMost IsNot Nothing Then usePorts.ResumeTopMost.Invoke(True)
        End Try

        If usePorts.CopyFile IsNot Nothing Then usePorts.CopyFile.Invoke(zipPath)

        Reveal(zipPath)

        ' No registered mail handler (a Windows Server has none): a blind mailto would only raise a "choose an app" prompt
        ' (ticket 182 L-6), so it is skipped and the archive's FULL path is printed instead - the file is already on the
        ' clipboard and selected in its folder.
        If MailSender.ManualRouteFor(MailSender.HasMailHandler()) = MailSender.ManualRoute.PrintPathOnly Then
            AppFileLogger.WriteLine("Send-logs: no mail handler is registered - the mailto was skipped, the archive path was shown")
            Return CommandResult.Neutral(Localization.TF("Почтовая программа не найдена. Архив скопирован в буфер обмена и показан в папке. Полный путь к архиву: {0}", zipPath))
        End If

        Try
            Dim url As String = "mailto:" & Common_Module.Author_Email &
                                "?subject=" & Uri.EscapeDataString(subject) &
                                "&body=" & Uri.EscapeDataString(body)
            Process.Start(New ProcessStartInfo(url) With {.UseShellExecute = True})
        Catch ex As Exception
            AppFileLogger.LogException("Send-logs mailto", ex)
        End Try

        Return CommandResult.Neutral(Localization.T("Почтовый клиент с вложением открыть не удалось. Архив скопирован в буфер обмена и показан в папке - вложите его в письмо вручную."))
    End Function

    ''' <summary>The three fields the author needs, plus one English identification line so the version is readable
    ''' whatever language the text is in.</summary>
    Friend Shared Function MailBody(version As String) As String
        Dim sb As New StringBuilder()
        sb.AppendLine(Localization.T("Что произошло:"))
        sb.AppendLine()
        sb.AppendLine(Localization.T("Что ожидалось:"))
        sb.AppendLine()
        sb.AppendLine(Localization.T("Шаги для повторения:"))
        sb.AppendLine()
        sb.AppendLine("--")
        sb.AppendLine(version & ", " & Environment.OSVersion.ToString() &
                      ", " & If(Environment.Is64BitProcess, "x64", "x86"))
        Return sb.ToString()
    End Function

    ''' <summary>Shows the archive selected in its folder; a failure is only logged.</summary>
    Friend Shared Sub Reveal(zipPath As String)
        Try
            Process.Start(New ProcessStartInfo("explorer.exe", "/select,""" & zipPath & """") With {.UseShellExecute = True})
        Catch ex As Exception
            AppFileLogger.LogException("Send-logs reveal", ex)
        End Try
    End Sub

    ''' <summary>Deletes the archive; a missing file is no error, nothing is shown, a failure is only logged.</summary>
    Friend Shared Sub Delete(zipPath As String)
        Try
            If File.Exists(zipPath) Then File.Delete(zipPath)
        Catch ex As Exception
            AppFileLogger.LogException("Send-logs cleanup", ex)
        End Try
    End Sub

End Class
#End If
