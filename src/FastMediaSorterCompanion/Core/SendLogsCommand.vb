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

    Friend ReadOnly Property Busy As Boolean
        Get
            Return _busy
        End Get
    End Property

    ''' <summary>What <see cref="SendPackage"/> did, so the caller can show the matching notice.</summary>
    Friend Enum SendOutcome
        ''' <summary>The mail client took the message: no notice.</summary>
        Sent
        ''' <summary>The user closed the mail editor without sending: nothing was handed over, no notice.</summary>
        Cancelled
        ''' <summary>No mail handler is registered: the mailto was skipped and the archive path must be shown.</summary>
        NoMailHandler
        ''' <summary>The plain mailto route ran; its notice is shown whether or not the mailto started.</summary>
        MailtoFailed
    End Enum

    ''' <summary>Once a handoff happened (the archive shown in its folder, a send the mail client took, the route
    ''' without a mail client), closing the review keeps the same reviewed ZIP. A cancelled mail editor is not one.</summary>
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
    ''' MAPI client, the archive on the clipboard, shown in its folder, and a plain mailto.
    ''' <paramref name="compose"/> stands in for the MAPI send in a test.</summary>
    Friend Function SendPackage(ownerHandle As IntPtr, zipPath As String,
                                Optional compose As Func(Of MailSender.MailSendOutcome) = Nothing) As SendOutcome
        Dim subject As String = ProductNames.ShareManager & " " & Application.ProductVersion & " - logs"
        Dim body As String = MailBodyTemplate()
        Dim answered As MailSender.MailSendOutcome =
            If(compose Is Nothing, MailSender.Send(zipPath, subject, body, ownerHandle), compose.Invoke())
        Select Case MailSender.FollowUpFor(answered)
            Case MailSender.MailFollowUp.Finished
                Return SendOutcome.Sent
            Case MailSender.MailFollowUp.DiscardArchive
                Return SendOutcome.Cancelled
        End Select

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

    ''' <summary>The review of one built archive: asks until the user leaves, or until a cancelled mail editor leaves
    ''' nothing handed off, then settles the archive (<see cref="FinishReview"/>). <paramref name="send"/> and
    ''' <paramref name="reveal"/> are the two handoffs.</summary>
    Friend Async Function ReviewAsync(zipPath As String,
                                      askConsent As Func(Of Task(Of String)),
                                      send As Func(Of SendOutcome),
                                      reveal As Func(Of Boolean),
                                      showNotice As Func(Of String, String, Task)) As Task
        Dim reviewState As New ExportReviewState()
        Using protection As IDisposable = LogPackage.ProtectPackage(zipPath)
            Do
                Dim answer As String = Await askConsent().ConfigureAwait(True)
                If String.Equals(answer, "reveal", StringComparison.Ordinal) Then
                    reviewState.RequestHandoff()
                    If Not reveal() Then
                        Await showNotice("reveal-failed", zipPath).ConfigureAwait(True)
                    End If
                ElseIf String.Equals(answer, "send", StringComparison.Ordinal) Then
                    Dim outcome As SendOutcome = send()
                    If outcome <> SendOutcome.Cancelled Then reviewState.RequestHandoff()
                    Select Case outcome
                        Case SendOutcome.NoMailHandler
                            Await showNotice("no-mail", zipPath).ConfigureAwait(True)
                        Case SendOutcome.MailtoFailed
                            Await showNotice("mailto-failed", zipPath).ConfigureAwait(True)
                        Case SendOutcome.Cancelled
                            ' Nothing was sent. With no earlier handoff the archive is discarded now
                            ' (DIAGNOSTIC-REPORT 0.16, cancellation cleanup), so the review has nothing left to show.
                            If reviewState.DeleteOnClose Then Exit Do
                    End Select
                Else
                    Exit Do
                End If
            Loop
        End Using
        FinishReview(zipPath, reviewState)
    End Function

    ''' <summary>Runs the kit log-export flow (ticket FMSWIN-0401, slice 12-E; structure sm-settings 4.2.16 and 5.4).</summary>
    Friend Async Function RunAsync(ownerHandle As IntPtr,
                                   inStatus As Func(Of String, Func(Of Task), Task),
                                   askConsent As Func(Of LogPackage.LogPackageResult, Task(Of String)),
                                   showNotice As Func(Of String, String, Task)) As Task
        If _busy Then Return
        _busy = True
        Dim unexpectedFailure As Boolean = False
        Try
            Try
                Dim extraEntries As List(Of KeyValuePair(Of String, String)) = Nothing
                Dim diagnosticsJson As String = DiagnosticsModel.LastEnvelopeJson
                If Not String.IsNullOrWhiteSpace(diagnosticsJson) Then
                    extraEntries = New List(Of KeyValuePair(Of String, String)) From {
                        New KeyValuePair(Of String, String)("diagnostics.json", diagnosticsJson)}
                End If
                Dim result As LogPackage.LogPackageResult = Nothing
                Await inStatus(Localization.T("Сбор журналов.."),
                    Async Function()
                        result = Await Task.Run(
                            Function()
                                LogPackage.SweepOldPackages()
                                Return LogPackage.BuildServerLogs(extraEntries)
                            End Function).ConfigureAwait(True)
                    End Function).ConfigureAwait(True)

                If String.IsNullOrEmpty(result.Path) Then
                    AppFileLogger.LogException("Send logs: building the archive", result.Failure)
                    Await showNotice("build-failed", "").ConfigureAwait(True)
                    Return
                End If

                Await ReviewAsync(result.Path,
                                  Function() askConsent(result),
                                  Function() SendPackage(ownerHandle, result.Path),
                                  Function() RevealPackage(result.Path),
                                  showNotice).ConfigureAwait(True)
            Catch ex As Exception
                AppFileLogger.LogException("Send logs", ex)
                unexpectedFailure = True
            End Try
            If unexpectedFailure Then
                Await showNotice("build-failed", "").ConfigureAwait(True)
            End If
        Finally
            _busy = False
        End Try
    End Function

End Module
