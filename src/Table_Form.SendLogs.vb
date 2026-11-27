#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Drawing
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Threading.Tasks
Imports System.Windows.Forms

' "Send the logs to the author" - the support action on the About tab of the .NET 10
' settings shell (SPECIFICATION_SEND_LOGS_TO_AUTHOR.md).
'
' Modern build only, for the same two reasons as the Share button next door: the About
' tab exists only in Table_Form.ModernLayout.vb, and the x86 fallback takes no new
' features (CLAUDE.md maintenance policy).
'
' The whole flow is user-driven and offline: LogPackage writes a ZIP into %TEMP%, the
' user is shown exactly what is in it, and only then does the file go to the user's own
' mail client. The app itself never opens a network connection - that is what keeps the
' "no telemetry" promise on the privacy page true.
Partial Public Class Table_Form

    Private btn_Send_Logs As Button
    Private _sendLogsBusy As Boolean

    ''' <summary>Creates the button before the About page asks for it.</summary>
    Private Sub EnsureSendLogsButton()
        If btn_Send_Logs IsNot Nothing Then Return
        btn_Send_Logs = New Button With {.UseVisualStyleBackColor = True, .Height = 34}
        AddHandler btn_Send_Logs.Click, AddressOf OnSendLogsClick
    End Sub

    Private Async Sub OnSendLogsClick(sender As Object, e As EventArgs)
        If _sendLogsBusy Then Return
        _sendLogsBusy = True
        btn_Send_Logs.Enabled = False
        Dim previousCursor As Cursor = Me.Cursor
        Me.Cursor = Cursors.WaitCursor

        Try
            Dim result As LogPackage.LogPackageResult =
                Await Task.Run(Function()
                                   LogPackage.SweepOldPackages()
                                   Return LogPackage.Build()
                               End Function)

            ' The window is modeless and the build runs for a while: it may have been closed
            ' (and disposed) meanwhile. Nobody is left to ask, ShowDialog(Me) and the message
            ' boxes below would throw on the dead owner, and the ZIP would wait in %TEMP%.
            If Me.IsDisposed Then
                If Not String.IsNullOrEmpty(result.Path) Then DeletePackage(result.Path)
                Return
            End If

            Me.Cursor = previousCursor

            If String.IsNullOrEmpty(result.Path) Then
                ViewerBox.Show(Me,
                    Localization.TF("Не удалось собрать архив: {0}", FailureText.Describe(result.Failure)),
                    Me.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If

            ShowLogPackageDialog(result)
        Catch ex As Exception
            AppFileLogger.LogException("Table_Form send-logs click", ex)
            If Not Me.IsDisposed Then
                ViewerBox.Show(Me, Localization.TF("Не удалось собрать архив: {0}", FailureText.Describe(ex)),
                                Me.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End If
        Finally
            If Not Me.IsDisposed Then
                Me.Cursor = previousCursor
                btn_Send_Logs.Enabled = True
            End If
            _sendLogsBusy = False
        End Try
    End Sub

    ''' <summary>
    ''' The consent step. It is not a formality: the log carries the paths and names of
    ''' the files the user opened, so the dialog says so and offers to open the archive
    ''' before anything is sent.
    ''' </summary>
    Private Sub ShowLogPackageDialog(package As LogPackage.LogPackageResult)
        Dim sent As Boolean = False
        ' A control never owns its Font: every one made for this dialog is released with it.
        Dim ownedFonts As New List(Of Font)()

        Using dialog As New Form With {
            .Text = Me.Text,
            .FormBorderStyle = FormBorderStyle.FixedDialog,
            .StartPosition = FormStartPosition.CenterParent,
            .MinimizeBox = False,
            .MaximizeBox = False,
            .ShowInTaskbar = False,
            .ClientSize = New Size(560, 344)
        }
            ' A topmost owner does not reliably promote a WinForms modal child to the
            ' topmost band.  Without this explicit flag the consent window can be
            ' waiting behind the pinned viewer/settings windows, which looks exactly
            ' like the button froze until Esc happens to cancel it.
            dialog.TopMost = Me.TopMost OrElse MainWindowIsTopMost()
            AddHandler dialog.Disposed,
                Sub()
                    For Each owned As Font In ownedFonts
                        owned.Dispose()
                    Next
                    ownedFonts.Clear()
                End Sub

            Dim header As New Label With {
                .AutoSize = False, .Location = New Point(16, 14), .Size = New Size(528, 22),
                .Font = OwnFont(ownedFonts, New Font(dialog.Font, FontStyle.Bold)),
                .Text = Localization.TF("Готов архив {0} ({1}).",
                                        Path.GetFileName(package.Path),
                                        LogPackage.DescribeSize(package.SizeBytes))
            }

            Dim contents As New TextBox With {
                .Location = New Point(16, 44), .Size = New Size(528, 140),
                .Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical,
                .Text = String.Join(Environment.NewLine, package.Entries.ToArray())
            }

            Dim warning As New Label With {
                .AutoSize = False, .Location = New Point(16, 194), .Size = New Size(528, 58),
                .Text = Localization.T("В журнале есть пути и имена файлов, которые вы открывали, и названия ваших каталогов. Откройте архив и посмотрите, что уходит, если это важно.")
            }

            Dim oversize As New Label With {
                .AutoSize = False, .Location = New Point(16, 252), .Size = New Size(528, 34),
                .ForeColor = Color.Firebrick,
                .Visible = package.OverSizeLimit,
                .Text = Localization.TF("Архив получился больше {0} МБ - такое письмо почта не пропустит. Откройте архив и пришлите только нужное.",
                                        (LogPackage.MaxPackageBytes \ (1024L * 1024L)).ToString(CultureInfo.InvariantCulture))
            }

            Dim sendButton As New Button With {
                .Location = New Point(232, 296), .Size = New Size(150, 32),
                .Text = Localization.T("Отправить"),
                .Enabled = Not package.OverSizeLimit,
                .UseVisualStyleBackColor = True
            }
            Dim openButton As New Button With {
                .Location = New Point(16, 296), .Size = New Size(150, 32),
                .Text = Localization.T("Открыть архив"),
                .UseVisualStyleBackColor = True
            }
            Dim cancelButton As New Button With {
                .Location = New Point(394, 296), .Size = New Size(150, 32),
                .Text = Localization.T("Отмена"),
                .DialogResult = DialogResult.Cancel,
                .UseVisualStyleBackColor = True
            }

            ' WINDOWS-UI section 11: the answers carry their verb's glyph - the send in green, the cancel in red;
            ' opening the archive is a plain command, so it stays mono.
            ButtonGlyphs.Apply(sendButton, "action.confirm", ButtonGlyphRole.Affirmative)
            ButtonGlyphs.Apply(openButton, "nav.open-external", ButtonGlyphRole.Neutral)
            ButtonGlyphs.Apply(cancelButton, "action.cancel", ButtonGlyphRole.Dismissing)

            AddHandler openButton.Click, Sub() RevealPackage(package.Path)
            AddHandler sendButton.Click,
                Sub()
                    sent = True
                    dialog.DialogResult = DialogResult.OK
                End Sub

            dialog.Controls.AddRange(New Control() {header, contents, warning, oversize, sendButton, openButton, cancelButton})
            dialog.AcceptButton = If(package.OverSizeLimit, openButton, sendButton)
            dialog.CancelButton = cancelButton

            ' RightToLeft text only, never RightToLeftLayout - the mirrored device
            ' context is what turned Arabic into a mirror image everywhere else.
            If Localization.IsRightToLeft() Then
                dialog.RightToLeft = RightToLeft.Yes
                For Each child As Control In dialog.Controls
                    child.RightToLeft = RightToLeft.Yes
                Next
            End If
            ApplySendLogsScriptFont(dialog, header, ownedFonts)
            ' After the fonts above: the bold header and a script face are the controls' own fonts, and the Text size
            ' grows exactly those (ticket 279, T-2). It also scales the authored 96-dpi positions by the display ratio.
            DialogLayout.ApplyAutoScale(dialog)
            ' The authored 150x32 buttons stay as they are while caption and glyph fit; a longer caption in
            ' another language, or the glyph's picture at a high DPI, widens the button instead of clipping it
            ' (WINDOWS-UI section 11 item 3).
            AddHandler dialog.Load, Sub() DialogLayout.FitContent(dialog)

            DialogLayer.ShowViewerDialog(dialog, Me)
        End Using

        If sent Then
            SendPackage(package.Path)
        Else
            DeletePackage(package.Path)
        End If
    End Sub

    ''' <summary>
    ''' Devanagari, Bengali, Chinese, Arabic and Urdu have no glyphs in the pinned
    ''' Microsoft Sans Serif. Same rule as the main window: the font goes on the
    ''' individual controls, not on the form, so nothing shifts on the other languages.
    ''' </summary>
    Private Shared Sub ApplySendLogsScriptFont(dialog As Form, header As Label, ownedFonts As List(Of Font))
        Dim family As String = Localization.FontFamily()
        If family Is Nothing Then Return

        Try
            Dim body As Font = OwnFont(ownedFonts, New Font(family, 8.25!, FontStyle.Regular, GraphicsUnit.Point))
            For Each child As Control In dialog.Controls
                child.Font = body
            Next
            header.Font = OwnFont(ownedFonts, New Font(family, 8.25!, FontStyle.Bold, GraphicsUnit.Point))
        Catch ex As Exception
            AppFileLogger.LogException("Table_Form send-logs script font", ex)
        End Try
    End Sub

    ''' <summary>Records a Font for disposal when the dialog goes, and hands it back.</summary>
    Private Shared Function OwnFont(ownedFonts As List(Of Font), created As Font) As Font
        ownedFonts.Add(created)
        Return created
    End Function

    ''' <summary>
    ''' Hands the archive to the user's mail client. Simple MAPI is the only path that
    ''' can carry an attachment - a "mailto:" URI cannot - so a machine without a MAPI
    ''' client (anyone living in web Gmail) gets the manual route instead.
    ''' </summary>
    Private Sub SendPackage(zipPath As String)
        Dim ports As New LogPackagePorts With {
            .OwnerHandle = Me.Handle,
            .Version = Application.ProductVersion,
            .ViewerIsTopMost = AddressOf MainWindowIsTopMost,
            .SuspendTopMost = Function() Main_Form.SuspendAlwaysOnTop(),
            .ResumeTopMost = Sub(wasPinned As Boolean)
                                 If Main_Form IsNot Nothing AndAlso Not Main_Form.IsDisposed Then Main_Form.ResumeAlwaysOnTop(wasPinned)
                             End Sub,
            .CopyFile = Sub(path As String)
                            Try
                                Clipboard.SetFileDropList(New Specialized.StringCollection() From {path})
                            Catch ex As Exception
                                AppFileLogger.LogException("Table_Form send-logs clipboard", ex)
                            End Try
                        End Sub}
        Dim handoff As CommandResult = LogPackageHandoff.Send(zipPath, ports)
        If handoff IsNot Nothing Then
            ViewerBox.Show(Me, handoff.Text, Me.Text, MessageBoxButtons.OK, MessageBoxIcon.Information)
        End If
    End Sub

    Private Function MailBodyTemplate() As String
        Return LogPackageHandoff.MailBody(Application.ProductVersion)
    End Function

    Private Sub RevealPackage(zipPath As String)
        LogPackageHandoff.Reveal(zipPath)
    End Sub

    Private Sub DeletePackage(zipPath As String)
        LogPackageHandoff.Delete(zipPath)
    End Sub

    ''' <summary>Reads the pinned-viewer state defensively: settings may be closing
    ''' while an async archive build is completing.</summary>
    Private Shared Function MainWindowIsTopMost() As Boolean
        Try
            Return Main_Form IsNot Nothing AndAlso Not Main_Form.IsDisposed AndAlso Main_Form.TopMost
        Catch
            Return False
        End Try
    End Function

End Class
#End If
