#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Linq
Imports System.Threading.Tasks
Imports System.Windows.Forms

Friend NotInheritable Class RemoteControlSettingsAccount
    Public ReadOnly Property Id As String
    Public ReadOnly Property DisplayName As String
    Public ReadOnly Candidates As Func(Of IReadOnlyList(Of RemoteControlGrant))
    Public ReadOnly ReadSettings As Func(Of RemoteControlSettings)
    Public ReadOnly SaveSettings As Func(Of Func(Of RemoteControlSettings, RemoteControlSettings), Boolean)

    Public Sub New(id As String, displayName As String, candidates As Func(Of IReadOnlyList(Of RemoteControlGrant)),
                   readSettings As Func(Of RemoteControlSettings), saveSettings As Func(Of Func(Of RemoteControlSettings, RemoteControlSettings), Boolean))
        Me.Id = id
        Me.DisplayName = displayName
        Me.Candidates = candidates
        Me.ReadSettings = readSettings
        Me.SaveSettings = saveSettings
    End Sub
End Class

Friend NotInheritable Class RemoteControlSettingsForm
    Inherits Form

    Private ReadOnly _switch As ExchangeRegistryCommandSwitch
    Private ReadOnly _readAccounts As Func(Of IReadOnlyList(Of RemoteControlSettingsAccount))
    Private ReadOnly _readLog As Func(Of Integer, IReadOnlyList(Of String))
    Private ReadOnly _listening As New CheckBox With {.AutoSize = True, .Enabled = False}
    Private ReadOnly _accounts As New RowFittingComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Dock = DockStyle.Fill}
    Private ReadOnly _devices As New RowFittingComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Dock = DockStyle.Fill}
    Private ReadOnly _grant As New CheckBox With {.AutoSize = True, .Enabled = False}
    Private ReadOnly _permissions As New Dictionary(Of RemoteControlRisk, ComboBox)()
    Private ReadOnly _feedback As New Label With {.AutoSize = True, .Dock = DockStyle.Fill}
    Private ReadOnly _log As New TextBox With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Both, .WordWrap = False, .Dock = DockStyle.Fill, .Height = 134}
    Private ReadOnly _watch As New System.Windows.Forms.Timer With {.Interval = 3000}
    Private _busy As Boolean
    Private _polling As Boolean
    Private _revision As Integer

    Public Sub New(commandSwitch As ExchangeRegistryCommandSwitch, readAccounts As Func(Of IReadOnlyList(Of RemoteControlSettingsAccount)),
                   readLog As Func(Of Integer, IReadOnlyList(Of String)))
        _switch = commandSwitch
        _readAccounts = readAccounts
        _readLog = readLog
        Text = Localization.T("Команды с других устройств")
        ShowInTaskbar = False
        MaximizeBox = False
        MinimizeBox = False
        StartPosition = FormStartPosition.CenterParent
        ClientSize = New Size(550, 500)
        If Localization.IsRightToLeft() Then RightToLeft = RightToLeft.Yes
        Dim family As String = Localization.FontFamily()
        If family IsNot Nothing Then
            Dim scriptFont As New Font(family, Font.Size)
            Font = scriptFont
            AddHandler Disposed, Sub() scriptFont.Dispose()
        End If

        Dim stack As New TableLayoutPanel With {.ColumnCount = 1, .AutoSize = True, .Dock = DockStyle.Top, .Padding = New Padding(12)}
        stack.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        _listening.Text = Localization.T("Принимать команды с моих других устройств")
        stack.Controls.Add(_listening)
        _accounts.AccessibleName = Localization.T("Сервер обмена")
        _accounts.DisplayMember = NameOf(RemoteControlSettingsAccount.DisplayName)
        stack.Controls.Add(_accounts)
        _devices.AccessibleName = Localization.T("Устройство для управления")
        _devices.DisplayMember = NameOf(RemoteControlGrant.DeviceName)
        stack.Controls.Add(_devices)
        _grant.Text = Localization.T("Разрешить управление с этого устройства")
        stack.Controls.Add(_grant)

        Dim rules As New TableLayoutPanel With {.ColumnCount = 2, .AutoSize = True, .Dock = DockStyle.Fill, .Margin = Padding.Empty}
        rules.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 53.0F))
        rules.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 47.0F))
        For Each risk As RemoteControlRisk In RemoteControlRisks.All
            Dim caption As String = RemoteConsentPrompt.RiskWords(risk)
            rules.Controls.Add(New Label With {.Text = caption, .AutoSize = True, .Anchor = AnchorStyles.Left})
            Dim permission As New RowFittingComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Dock = DockStyle.Fill, .AccessibleName = caption, .Enabled = False}
            permission.Items.AddRange({Localization.T("Доступ закрыт"), Localization.T("Спрашивать каждый раз"), Localization.T("Разрешать всегда")})
            _permissions.Add(risk, permission)
            rules.Controls.Add(permission)
            AddHandler permission.SelectionChangeCommitted, Async Sub() Await ChangeClassAsync(risk, permission.SelectedIndex)
        Next
        stack.Controls.Add(rules)
        stack.Controls.Add(_feedback)

        Dim logTitle As String = Localization.T("Последние команды")
        stack.Controls.Add(New Label With {.Text = logTitle, .AutoSize = True})
        _log.AccessibleName = logTitle
        stack.Controls.Add(_log)
        Dim actions As New FlowLayoutPanel With {.AutoSize = True, .Dock = DockStyle.Fill}
        Dim refreshButton As New Button With {.AutoSize = True, .Text = Localization.T("Обновить")}
        Dim closeButton As New Button With {.AutoSize = True, .Text = Localization.T("Закрыть"), .DialogResult = DialogResult.Cancel}
        actions.Controls.AddRange({refreshButton, closeButton})
        stack.Controls.Add(actions)
        CancelButton = closeButton
        Dim scroll As New Panel With {.Dock = DockStyle.Fill, .AutoScroll = True}
        scroll.Controls.Add(stack)
        Controls.Add(scroll)

        AddHandler _listening.CheckedChanged, Async Sub()
                                                  Dim wanted As Boolean = _listening.Checked
                                                  Await RefreshAsync(Function() _switch.SetByPerson(wanted))
                                              End Sub
        AddHandler _accounts.SelectedIndexChanged, Async Sub() Await RefreshAsync()
        AddHandler _devices.SelectedIndexChanged, Async Sub() Await RefreshAsync()
        AddHandler _grant.CheckedChanged, Async Sub()
                                              Dim wanted As Boolean = _grant.Checked
                                              Await SaveGrantAsync(Function(account, device, settings)
                                                                       If wanted Then Return settings.TickController(account.Id, device.DeviceId, device.KeyId, device.DeviceName)
                                                                       Return settings.WithoutController(account.Id, device.DeviceId)
                                                                   End Function)
                                          End Sub
        AddHandler refreshButton.Click, Async Sub() Await RefreshAsync(loadLog:=True)
        AddHandler _watch.Tick, Async Sub()
                                    If _accounts.DroppedDown OrElse _devices.DroppedDown OrElse _permissions.Values.Any(Function(box) box.DroppedDown) Then Return
                                    Await RefreshAsync(passive:=True)
                                End Sub
        AddHandler Disposed, Sub() _watch.Dispose()
        DialogLayout.ApplyAutoScale(Me)
    End Sub

    Protected Overrides Async Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        Await RefreshAsync(loadLog:=True)
        If Not IsDisposed Then _watch.Start()
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        DialogLayout.ClampToWorkingArea(Me)
    End Sub

    Private Function ChangeClassAsync(risk As RemoteControlRisk, selection As Integer) As Task
        Return SaveGrantAsync(
            Function(account, device, settings)
                Dim current As RemoteControlGrant = CurrentGrant(settings, account, device)
                If current Is Nothing Then Return settings
                Dim changed As RemoteControlGrant = If(selection = 0, current.WithoutClass(risk),
                    current.WithClass(risk, If(selection = 1, RemoteControlConsent.Ask, RemoteControlConsent.Always)))
                Return settings.WithController(account.Id, changed)
            End Function)
    End Function

    Private Function SaveGrantAsync(edit As Func(Of RemoteControlSettingsAccount, RemoteControlGrant, RemoteControlSettings, RemoteControlSettings)) As Task
        If _busy Then Return Task.CompletedTask
        Dim account As RemoteControlSettingsAccount = TryCast(_accounts.SelectedItem, RemoteControlSettingsAccount)
        Dim device As RemoteControlGrant = TryCast(_devices.SelectedItem, RemoteControlGrant)
        If account Is Nothing OrElse device Is Nothing Then Return Task.CompletedTask
        Return RefreshAsync(
            Function()
                If Not _switch.IsOn OrElse Not account.Candidates.Invoke().Any(Function(d) d.DeviceId = device.DeviceId AndAlso d.KeyId = device.KeyId) Then Return False
                Return account.SaveSettings.Invoke(Function(settings) edit(account, device, settings))
            End Function)
    End Function

    Private Async Function RefreshAsync(Optional save As Func(Of Boolean) = Nothing, Optional loadLog As Boolean = False,
                                        Optional passive As Boolean = False) As Task
        If _busy OrElse IsDisposed OrElse (passive AndAlso _polling) Then Return
        _revision += 1
        Dim revision As Integer = _revision
        If passive Then
            _polling = True
        Else
            _busy = True
        End If
        Dim account As RemoteControlSettingsAccount = TryCast(_accounts.SelectedItem, RemoteControlSettingsAccount)
        Dim device As RemoteControlGrant = TryCast(_devices.SelectedItem, RemoteControlGrant)
        Dim accountId As String = If(account?.Id, "")
        Dim deviceId As String = If(device?.DeviceId, "")
        Dim editors As Control() = {_listening, _accounts, _devices, _grant}
        Dim wasEnabled = editors.Concat(_permissions.Values.Cast(Of Control)()).Select(Function(control) (Editor:=control, Enabled:=control.Enabled)).ToArray()
        If Not passive Then
            For Each item In wasEnabled
                item.Editor.Enabled = False
            Next
        End If
        Try
            Dim snapshot = Await Task.Run(
                Function()
                    Dim saved As Boolean = save Is Nothing OrElse save.Invoke()
                    Dim listening As Boolean = _switch.IsOn
                    Dim accounts = _readAccounts.Invoke()
                    Dim selected = If(accounts.FirstOrDefault(Function(a) a.Id = accountId), accounts.FirstOrDefault())
                    Dim devices As IReadOnlyList(Of RemoteControlGrant) = If(listening AndAlso selected IsNot Nothing,
                        selected.Candidates.Invoke(), Array.Empty(Of RemoteControlGrant)())
                    Dim controller = If(devices.FirstOrDefault(Function(d) d.DeviceId = deviceId), devices.FirstOrDefault())
                    Dim grant As RemoteControlGrant = If(controller Is Nothing, Nothing, CurrentGrant(selected.ReadSettings.Invoke(), selected, controller))
                    Dim lines As String() = If(loadLog, _readLog.Invoke(20).ToArray(), Nothing)
                    Return New With {.Saved = saved, .Listening = listening, .Accounts = accounts, .Selected = selected,
                                     .Devices = devices, .Controller = controller, .Grant = grant, .Lines = lines}
                End Function)
            If IsDisposed OrElse revision <> _revision Then Return
            _busy = True
            _listening.Checked = snapshot.Listening
            _listening.Enabled = snapshot.Listening OrElse snapshot.Accounts.Count > 0
            _accounts.Enabled = snapshot.Accounts.Count > 1
            _accounts.Visible = snapshot.Accounts.Count > 1
            ReplaceChoices(_accounts, snapshot.Accounts, snapshot.Selected)
            _devices.Enabled = snapshot.Devices.Count > 0
            ReplaceChoices(_devices, snapshot.Devices, snapshot.Controller)
            _grant.Enabled = snapshot.Controller IsNot Nothing
            _grant.Checked = snapshot.Grant IsNot Nothing
            For Each item In _permissions
                item.Value.Enabled = snapshot.Grant IsNot Nothing
                item.Value.SelectedIndex = If(snapshot.Grant Is Nothing OrElse Not snapshot.Grant.IsGranted(item.Key), 0,
                    If(snapshot.Grant.ConsentFor(item.Key) = RemoteControlConsent.Ask, 1, 2))
            Next
            If Not snapshot.Saved Then
                _feedback.Text = Localization.T("Не удалось сохранить изменения. Обновите список и попробуйте ещё раз.")
            ElseIf snapshot.Accounts.Count = 0 OrElse (snapshot.Listening AndAlso snapshot.Devices.Count = 0) Then
                _feedback.Text = Localization.T("Войдите в один аккаунт обмена на обоих устройствах.")
            Else
                _feedback.Text = String.Empty
            End If
            If snapshot.Lines IsNot Nothing Then
                _log.Lines = If(snapshot.Lines.Length > 0, snapshot.Lines, {Localization.T("Команд пока нет.")})
            End If
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is InvalidOperationException
            AppFileLogger.WriteLine("Remote command settings: " & ex.GetType().Name)
            If Not IsDisposed AndAlso revision = _revision Then
                For Each item In wasEnabled
                    item.Editor.Enabled = item.Enabled
                Next
                _feedback.Text = Localization.T("Не удалось открыть настройки. Обновите список и попробуйте ещё раз.")
            End If
        Finally
            If passive Then _polling = False
            If revision = _revision Then _busy = False
        End Try
    End Function

    Private Shared Sub ReplaceChoices(Of T As Class)(picker As ComboBox, choices As IReadOnlyList(Of T), selected As T)
        picker.BeginUpdate()
        Try
            picker.Items.Clear()
            picker.Items.AddRange(choices.Cast(Of Object)().ToArray())
            picker.SelectedItem = selected
        Finally
            picker.EndUpdate()
        End Try
    End Sub

    Private Shared Function CurrentGrant(settings As RemoteControlSettings, account As RemoteControlSettingsAccount, device As RemoteControlGrant) As RemoteControlGrant
        Dim grant As RemoteControlGrant = settings.Controller(account.Id, device.DeviceId)
        Return If(grant IsNot Nothing AndAlso grant.KeyId = device.KeyId, grant, Nothing)
    End Function
End Class
#End If
