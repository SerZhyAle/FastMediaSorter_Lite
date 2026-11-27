Option Strict On

Imports System.IO
Imports System.Text
Imports System.Windows.Forms

''' <summary>
''' The logic of the Manager's server-log export (specification 272), without a dialog: the review state, the
''' archive lifetime and the explicit handoffs. <c>Forms/SendLogsFlow.vb</c> owns the windows and shows the
''' notices this module reports through <see cref="SendOutcome"/>. Neither opening a mail composer nor revealing a
''' file asserts delivery.
''' </summary>
Friend Module SendLogsCommand

    ''' <summary>The re-entry flag of <c>SendLogsFlow.RunAsync</c>: one export at a time.</summary>
    Friend _busy As Boolean

    ''' <summary>What <see cref="SendPackage"/> did, so the caller can show the matching notice.</summary>
    Friend Enum SendOutcome
        ''' <summary>MailSender.Send did not answer Failed (a cancelled composer included): no notice.</summary>
        Sent
        ''' <summary>No mail handler is registered: the mailto was skipped and the archive path must be shown.</summary>
        NoMailHandler
        ''' <summary>The plain mailto route ran; its notice is shown whether or not the mailto started.</summary>
        MailtoFailed
    End Enum

    ''' <summary>Once the user asks for either handoff, cancelling must preserve the same reviewed ZIP.</summary>
    Friend NotInheritable Class ExportReviewState
        Friend Property RetainArchive As Boolean
        Friend Sub RequestHandoff()
            RetainArchive = True
        End Sub
        Friend ReadOnly Property DeleteOnClose As Boolean
            Get
                Return Not RetainArchive
            End Get
        End Property
    End Class

    Friend Sub FinishReview(zipPath As String, state As ExportReviewState)
        If state.DeleteOnClose Then
            DeletePackage(zipPath)
        Else
            Try
                File.SetLastWriteTimeUtc(zipPath, DateTime.UtcNow)
            Catch ex As Exception
                AppFileLogger.LogException("Send logs: refreshing archive retention", ex)
            End Try
        End If
    End Sub

    ''' <summary>Simple MAPI first (the only path that carries an attachment); without a
    ''' MAPI client, the archive on the clipboard, shown in its folder, and a plain mailto.</summary>
    Friend Function SendPackage(ownerHandle As IntPtr, zipPath As String) As SendOutcome
        Dim subject As String = ProductNames.ShareManager & " " & Application.ProductVersion & " - logs"
        Dim body As String = MailBodyTemplate()
        If MailSender.Send(zipPath, subject, body, ownerHandle) <> MailSender.MailSendOutcome.Failed Then Return SendOutcome.Sent

        Try
            Clipboard.SetFileDropList(New Specialized.StringCollection() From {zipPath})
        Catch ex As Exception
            AppFileLogger.LogException("Send logs: clipboard", ex)
        End Try
        RevealPackage(zipPath)
        ' A blind mailto on a machine with no mail handler (every Windows Server) raises a "choose an app"
        ' prompt for nothing (ticket 182 L-6): without a registered handler it is skipped, and the message
        ' carries the archive's FULL path, so it can be read out or typed on another machine.
        If MailSender.ManualRouteFor(MailSender.HasMailHandler()) = MailSender.ManualRoute.PrintPathOnly Then
            AppFileLogger.WriteLine("Send logs: no mail handler is registered - the mailto was skipped, the archive path was shown")
            Return SendOutcome.NoMailHandler
        End If
        Try
            Dim url As String = "mailto:" & MailSender.AuthorAddress &
                                "?subject=" & Uri.EscapeDataString(subject) &
                                "&body=" & Uri.EscapeDataString(body)
            Process.Start(New ProcessStartInfo(url) With {.UseShellExecute = True})
        Catch ex As Exception
            AppFileLogger.LogException("Send logs: mailto", ex)
        End Try
        Return SendOutcome.MailtoFailed
    End Function

    Friend Function MailBodyTemplate() As String
        Dim sb As New StringBuilder()
        sb.AppendLine(Localization.T("Что произошло:"))
        sb.AppendLine()
        sb.AppendLine(Localization.T("Что ожидалось:"))
        sb.AppendLine()
        sb.AppendLine(Localization.T("Шаги для повторения:"))
        sb.AppendLine()
        sb.AppendLine("--")
        sb.AppendLine("Share Manager " & Application.ProductVersion & ", " & Environment.OSVersion.ToString() &
                      ", " & If(Environment.Is64BitProcess, "x64", "x86"))
        Return sb.ToString()
    End Function

    Friend Function RevealPackage(zipPath As String) As Boolean
        Try
            Process.Start(New ProcessStartInfo("explorer.exe", "/select,""" & zipPath & """") With {.UseShellExecute = True})
            Return True
        Catch ex As Exception
            AppFileLogger.LogException("Send logs: reveal", ex)
            Return False
        End Try
    End Function

    Friend Sub DeletePackage(zipPath As String)
        Try
            If File.Exists(zipPath) Then File.Delete(zipPath)
        Catch ex As Exception
            AppFileLogger.LogException("Send logs: cleanup", ex)
        End Try
    End Sub

End Module
