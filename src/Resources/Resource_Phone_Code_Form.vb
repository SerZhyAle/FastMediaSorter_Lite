#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Drawing
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>
''' "Show a code for the phone.." dialog (spec 227 rule 3, T-4, Q227-1).
''' Displays a QR code and URL for the phone to scan.
''' Runs a one-time LAN receive address with a single-use token while the window is open - never
''' before or after (Q227-1's recommendation); when the phone sends its code, the listener takes it,
''' closes the window, and the code goes through the same readers as typed text. The code is a
''' secret holder: it is never logged and never written anywhere.
'''
''' </summary>
Friend NotInheritable Class Resource_Phone_Code_Form
    Inherits Form

    Private ReadOnly _qrBox As PictureBox
    Private ReadOnly _codeBox As TextBox
    Private ReadOnly _statusLabel As Label
    Private ReadOnly _copyButton As Button
    Private ReadOnly _pasteButton As Button
    Private ReadOnly _closeButton As Button
    Private ReadOnly _answerRow As DialogButtonRow
    Private _scriptFont As Font
    Private _titleFont As Font

    Private _intake As PhoneCodeIntake
    Private ReadOnly _listenerCts As New CancellationTokenSource()
    Private _closing As Boolean
    Private _receivedCode As String = ""

    Public ReadOnly Property ReceivedCode As String
        Get
            Return _receivedCode
        End Get
    End Property

    Public Sub New()
        Text = Localization.T("Подключение телефона")
        FormBorderStyle = FormBorderStyle.FixedDialog
        MaximizeBox = False
        MinimizeBox = False
        ShowInTaskbar = False
        StartPosition = FormStartPosition.CenterParent
        ' The authored content ends at 410 (the status line); the bottom row below it is 50 tall (8 + one 32 line + 10) at 96 dpi.
        ClientSize = New Size(420, 460)

        Dim family As String = Localization.FontFamily()
        If family IsNot Nothing Then
            _scriptFont = New Font(family, Font.Size)
            Font = _scriptFont
        End If
        If Localization.IsRightToLeft() Then RightToLeft = RightToLeft.Yes

        _titleFont = New Font(Font.FontFamily, 10.0F, FontStyle.Bold)
        Dim titleLabel As New Label With {
            .Text = Localization.T("Отсканируйте этот QR-код телефоном, чтобы передать настройки папки"),
            .AutoSize = False,
            .Location = New Point(20, 16),
            .Size = New Size(380, 40),
            .TextAlign = ContentAlignment.TopCenter,
            .Font = _titleFont
        }

        _qrBox = New PictureBox With {
            .Location = New Point(85, 65),
            .Size = New Size(250, 250),
            .SizeMode = PictureBoxSizeMode.Zoom,
            .BorderStyle = BorderStyle.FixedSingle
        }

        _codeBox = New TextBox With {
            .Location = New Point(20, 330),
            .Size = New Size(275, 26),
            .ReadOnly = True
        }

        _copyButton = New Button With {
            .Text = Localization.T("Копировать"),
            .Location = New Point(303, 328),
            .Size = New Size(97, 28)
        }
        AddHandler _copyButton.Click, AddressOf OnCopyClicked
        ButtonGlyphs.Apply(_copyButton, "action.copy")

        _statusLabel = New Label With {
            .Text = Localization.T("Ожидание подключения телефона.."),
            .AutoSize = False,
            .Location = New Point(20, 370),
            .Size = New Size(380, 40),
            .TextAlign = ContentAlignment.MiddleCenter,
            .ForeColor = SystemColors.GrayText
        }

        _pasteButton = New Button With {
            .Name = "phone_Paste",
            .Text = Localization.T("Вставить из буфера..")
        }
        AddHandler _pasteButton.Click, AddressOf OnPasteClicked

        _closeButton = New Button With {
            .Name = "phone_Close",
            .Text = Localization.T("Закрыть"),
            .DialogResult = DialogResult.Cancel
        }

        ' The way out rides the shared bottom row (ticket 243 T-8b, BUTTONS 2.0 sections 3 and 4): the paste door is a
        ' command of the window and reads first, Close (the one dismissing answer) after it, widths from the caption and
        ' its glyph. Bind makes Close both Escape's target and, there being no affirmative answer here, the one Enter
        ' selects - it only ends the waiting, the phone's code is never taken by a key.
        _answerRow = New DialogButtonRow() With {.Dock = DockStyle.Bottom, .Name = "phone_Buttons", .Padding = New Padding(20, 8, 20, 10)}
        _answerRow.Add(_pasteButton, DialogButtonRole.Command, "action.paste")
        _answerRow.Add(_closeButton, DialogButtonRole.Dismissing, "action.cancel")

        Controls.AddRange({titleLabel, _qrBox, _codeBox, _copyButton, _statusLabel, _answerRow})
        _answerRow.Bind(Me)

        ' LAST line of the builder: scaling touches only the children that exist by now.
        DialogLayout.ApplyAutoScale(Me)
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        DialogLayout.FitContent(Me)
        DialogLayout.KeepRoomForRow(Me, _answerRow)
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _closing = True
            StopIntake()
            _listenerCts.Dispose()

            _scriptFont?.Dispose()
            _titleFont?.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

    Private Sub OnCopyClicked(sender As Object, e As EventArgs)
        Dim intakeUrl As String = _intake?.Url
        If String.IsNullOrEmpty(intakeUrl) Then Return
        ' CLIPBOARD-GUARD rule 6: the address carries the single-use token that lets whoever holds it hand a code to this window, so
        ' it takes the privacy markers (no Win+V history, no cloud sync) like every other credential copy.
        If Not SecretClipboard.SetSecret(intakeUrl) Then
            _statusLabel.Text = Localization.T("Буфер обмена занят другой программой")
        End If
    End Sub

    ''' <summary>The same bounded clipboard door as every other intake (text, or a screenshot of the phone's QR),
    ''' checked by the one reader before the window closes - a clipboard that is not a code says so here and the
    ''' window stays open for the phone.</summary>
    Private Async Sub OnPasteClicked(sender As Object, e As EventArgs)
        Dim qr As QrDecodeResult = Await QrCodeDecoder.DecodeClipboardAsync()
        If IsDisposed Then Return
        If Not qr.Succeeded Then
            _statusLabel.Text = qr.FailureMessage
            Return
        End If
        Dim read As FmsConfigReadResult = PhoneCodeIntake.Accept(qr.Text)
        If Not read.Succeeded Then
            _statusLabel.Text = ResourceMessages.ImportFailureText(read)
            Return
        End If
        OnCodeReceived(qr.Text.Trim())
    End Sub

    Private Sub OnCodeReceived(code As String)
        If IsDisposed OrElse _listenerCts.IsCancellationRequested OrElse _receivedCode.Length > 0 Then Return
        _receivedCode = code
        _statusLabel.Text = Localization.T("Код получен")
        DialogResult = DialogResult.OK
        Close()
    End Sub

    Protected Overrides Async Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        Try
            Dim intake As PhoneCodeIntake = Await Task.Run(Function() PhoneCodeIntake.Start())
            If _closing Then
                intake.Dispose()
                Return
            End If
            _intake = intake
            _codeBox.Text = _intake.Url
            _qrBox.Image = QrCodeRenderer.RenderBitmap(_intake.Url, 6)
            Dim code As String = Await _intake.ReceiveAsync(_listenerCts.Token)
            If code IsNot Nothing Then OnCodeReceived(code)
        Catch ex As Exception
            If Not _closing Then
                StopIntake()
                _statusLabel.Text = Localization.T("Не удалось запустить локальный приём")
            End If
        End Try
    End Sub

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        _closing = True
        StopIntake()
        MyBase.OnFormClosed(e)
    End Sub

    Private Sub StopIntake()
        If _intake IsNot Nothing Then
            _listenerCts.Cancel()
            _intake.Dispose()
            _intake = Nothing
        End If
        If _qrBox.Image IsNot Nothing Then
            _qrBox.Image.Dispose()
            _qrBox.Image = Nothing
        End If
    End Sub
End Class
#End If
