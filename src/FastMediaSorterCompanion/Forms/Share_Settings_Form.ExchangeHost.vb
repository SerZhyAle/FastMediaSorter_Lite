Option Strict On

Imports System.Drawing
Imports System.Threading.Tasks
Imports System.Windows.Forms

Partial Public NotInheritable Class Share_Settings_Form
    Private _chkXAwake As CheckBox
    Private _numXLogDays As NumericUpDown
    Private _numXMaxAccounts As NumericUpDown
    Private _btnXApplyHost As Button
    Private _btnXRenewCert As Button
    Private _lblXAwakeState As Label
    Private _lblXRetention As Label
    Private _loadingXHost As Boolean
    Private ReadOnly _xHost As New ExchangeHostSettings()

    Private Sub BuildXHostSettings()
        _chkXAwake = New CheckBox With {.Name = NameOf(_chkXAwake), .AutoSize = True, .Text = Localization.T("Не давать ПК уснуть, пока сервер работает")}
        _numXLogDays = New NumericUpDown With {.Minimum = 1, .Maximum = 36500, .Value = 31, .Width = 100,
            .AccessibleName = Localization.T("Хранить журналы, дней")}
        _numXMaxAccounts = New NumericUpDown With {.Minimum = 1, .Maximum = 1000, .Value = 10, .Width = 100,
            .AccessibleName = Localization.T("Максимум аккаунтов")}
        ' The boolean option row; its explanation is the note that stood under the box. The row stands in a top-down flow, so it
        ' takes the content width of the notes (FlowRow). The state line below it is live text and starts at the caption.
        Dim awakeRow As OptionRowHost = FlowRow(OptionRows.InFlow(_chkXAwake,
            OptionHint(_chkXAwake, Localization.T("Экран может выключаться. Настройки питания не меняются. Изменения применяются при следующем запуске сервера."))), ExchangeAdminWidth)
        _pnlXConfig.Controls.Add(awakeRow)
        _lblXAwakeState = AdminNote("")
        _lblXAwakeState.Margin = New Padding(CaptionInsetLogical, _lblXAwakeState.Margin.Top, 0, _lblXAwakeState.Margin.Bottom)
        _pnlXConfig.Controls.Add(_lblXAwakeState)
        _pnlXConfig.Controls.Add(SettingsEditorRow(XBold(Localization.T("Хранить журналы, дней")), _numXLogDays, New Padding(0, 2, 0, 2)))
        _lblXRetention = AdminNote("")
        _pnlXConfig.Controls.Add(_lblXRetention)
        _pnlXConfig.Controls.Add(XButton(Localization.T("Открыть журнал сервера в редакторе"),
            Sub() OpenServerManagementLog(Me, False), "action.edit"))
        _pnlXConfig.Controls.Add(XButton(Localization.T("Папка журналов сервера.."),
            Sub() OpenServerManagementLog(Me, True), "content.folder"))
        _pnlXConfig.Controls.Add(XButton(ExchangeAdminText.AuditLogButton(),
            Sub()
                Try
                    ManagementLogAccess.OpenServerAuditLog(ExchangeProcess.DataDir())
                Catch ex As Exception
                    ShowManagementLogError(Me, ex)
                End Try
            End Sub, "action.view"))
        _pnlXConfig.Controls.Add(SettingsEditorRow(XBold(Localization.T("Максимум аккаунтов")), _numXMaxAccounts, New Padding(0, 2, 0, 2)))
        _pnlXConfig.Controls.Add(AdminNote(Localization.T("Лимит регистраций на сервере. Добавление аккаунтов оператором не ограничено.")))
        _btnXApplyHost = XButton(Localization.T("Применить настройки сервера"), AddressOf OnXApplyHost, "action.confirm")
        _btnXApplyHost.Visible = False
        _pnlXConfig.Controls.Add(_btnXApplyHost)
        _pnlXConfig.Controls.Add(AdminNote(ExchangeAdminText.CertificateRenewalNote()))
        AddHandler _chkXAwake.CheckedChanged, Sub() UpdateXHostPending()
        AddHandler _numXLogDays.ValueChanged, Sub() UpdateXHostPending()
        AddHandler _numXMaxAccounts.ValueChanged, Sub() UpdateXHostPending()
    End Sub

    Private Function XHostPending() As Boolean
        Return _xHost.IsPending(_chkXAwake.Checked, CInt(_numXLogDays.Value), CInt(_numXMaxAccounts.Value))
    End Function

    Private Sub UpdateXHostPending()
        If Not _loadingXHost Then _btnXApplyHost.Visible = XHostPending()
    End Sub

    Private Sub ApplyXHostSettings(snap As ExchangeSnapshot)
        If snap.Report Is Nothing OrElse Not snap.Report.Answered Then Return
        If Not XHostPending() Then
            _loadingXHost = True
            Try
                _xHost.TakeBaseline(snap.Report)
                _chkXAwake.Checked = _xHost.BaselineAwake
                _numXLogDays.Value = _xHost.BaselineDays
                _numXMaxAccounts.Value = _xHost.BaselineMaxAccounts
            Finally
                _loadingXHost = False
            End Try
        End If
        If _txtXStatement IsNot Nothing Then _txtXStatement.Text = String.Join(vbCrLf & vbCrLf, ExchangeStatement.Paragraphs(snap.Report.LogRetentionDays, snap.Report.Sealed))
        _lblXRetention.Text = ExchangeHostSettings.RetentionNote(snap.Report.LogRetentionDays)
        UpdateXHostPending()
    End Sub

    Private Async Sub OnXApplyHost()
        Await ApplyExchangeHostAsync()
    End Sub

    Private Async Function ApplyExchangeHostAsync() As Task
        If _exBusy Then Return
        Dim awake As Boolean = _chkXAwake.Checked
        Dim days As Integer = CInt(_numXLogDays.Value)
        Dim maxAccounts As Integer = CInt(_numXMaxAccounts.Value)
        SetXBusy(True)
        Try
            Dim r As ServerActionResult = Await _xHost.ApplyAsync(awake, days, maxAccounts, Threading.CancellationToken.None)
            If IsDisposed OrElse Disposing Then Return
            ShowXResult(ExchangeResultTarget.Advanced, r.Text, r.Ok)
            Await RefreshExchangeAsync()
        Catch ex As Exception
            AppFileLogger.LogException("Exchange: host settings", ex)
        Finally
            If Not (IsDisposed OrElse Disposing) Then SetXBusy(False)
        End Try
    End Function

    Private Async Sub OnXRenewCertificate()
        If _exBusy Then Return
        Await RunXCertificate(Function() ExchangeProcess.RenewCertificate())
    End Sub
End Class
