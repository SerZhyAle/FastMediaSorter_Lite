Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Runtime.CompilerServices
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Threading
Imports Sza.UiKit.Model

''' <summary>Page exchange-account (ticket FMSWIN-0402, part 13-E3; structure/sm-account.md section 1): the connection group
''' and the account's devices. Which commands and rows exist comes from <see cref="ExchangeAccountGroupModel"/>; every read
''' and every act goes through <see cref="ManagerPageContext"/>. No row, cell or log line shows a password or a pairing
''' code, except the hand-over dialog of a code the server has just made.</summary>
Friend NotInheritable Class ExchangeAccountPage

    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode("exchange-account", Localization.T("Учётная запись"), "content.person") With {
            .IdentityInk = "settingsNavRecipients",
            .Purpose = Localization.T("Вход на сервер обмена, состояние связи и устройства учётной записи."),
            .Part = "exchange-account",
            .HelpId = "exchange-account",
            .Keywords = New String() {Localization.T("сервер обмена"), Localization.T("вход"), Localization.T("логин"),
                                      Localization.T("пароль"), Localization.T("устройства"), Localization.T("проверка"), "fmsexch"},
            .Availability = Function() If(ctx.ExchangeGateOpen, Availability.Ready, Availability.Absent),
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ManagerPageContext) As SettingsPage
        Dim ecGroup As SettingGroup = ExternalControlDialogs.SettingsGroup(
            ExchangeCommandSwitchNames.ShareManager,
            Function() ctx.ExternalControlPorts(),
            Sub(fromSwitch) ctx.OpenExternalControl(fromSwitch),
            part:="exchange-account")
        Dim ecRows As New List(Of SettingBase)(ecGroup.Rows)
        ecRows.Add(NoGrantsNote(ctx))
        ecGroup.Rows = ecRows.ToArray()
        Return New SettingsPage With {
            .ShowRowCounts = False,
            .Subscribe = Function(changed) SubscribeWithSwitch(ctx, changed),
            .Groups = New SettingGroup() {MyDevicesSection.OpenGroup(ctx), AccountGroup(ctx), DevicesGroup(ctx), ecGroup,
                                          MyDevicesSection.AccessModeGroup(ctx)}}
    End Function

    ''' <summary>FMSWIN-0982: the nobody-allowed note beside the receive-commands switch: shown while the switch is on
    ''' and no controller holds a grant above no-access, in the existing empty-state words of the External control
    ''' window (no new translations).</summary>
    Private Shared Function NoGrantsNote(ctx As ManagerPageContext) As InfoSetting
        Return New InfoSetting("acc-no-grants-note", "") With {
            .Value = Function() ExternalControlWords.Text(ExternalControlKeys.T3Empty),
            .VisibleWhen = Function() SwitchOnAndNobodyAllowed(ctx)}
    End Function

    ''' <summary>FMSWIN-0982: True while the receive-commands switch is on and the access table counts no allowed
    ''' controller (the same <see cref="ExternalControlAccessTable.AllowedCount"/> predicate the window uses).</summary>
    Private Shared Function SwitchOnAndNobodyAllowed(ctx As ManagerPageContext) As Boolean
        Dim ports As ExternalControlPorts = ctx.ExternalControlPorts()
        If ports Is Nothing OrElse ports.Switch Is Nothing OrElse Not ports.Switch.IsOn Then Return False
        If ExternalControlPanel.IsPersonalLinked(ports) Then Return False   ' personal mode uses no grant table
        Dim snap As ExternalControlAccessSnapshot
        Try
            snap = ExternalControlAccessTable.Capture(ports)
        Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
            AppFileLogger.WriteLine("Exchange account page: the no-grants note could not read the access snapshot (" & ex.GetType().Name & ").")
            Return False
        End Try
        Return ExternalControlAccessTable.AllowedCount(snap) = 0
    End Function

    Private Shared Function SubscribeWithSwitch(ctx As ManagerPageContext, changed As Action) As IDisposable
        Dim accountSub As IDisposable = ctx.SubscribeAccount(changed)
        Dim ports As ExternalControlPorts = ctx.ExternalControlPorts()
        If ports Is Nothing OrElse ports.Switch Is Nothing OrElse changed Is Nothing Then Return accountSub
        Dim disp As Dispatcher = Dispatcher.CurrentDispatcher
        Dim onSwitch As EventHandler = Sub(s, e) disp.BeginInvoke(changed)
        AddHandler ports.Switch.Changed, onSwitch
        Return New CombinedAccountSub(accountSub, Sub() RemoveHandler ports.Switch.Changed, onSwitch)
    End Function

    Private NotInheritable Class CombinedAccountSub
        Implements IDisposable
        Private _inner As IDisposable
        Private _extra As Action
        Friend Sub New(inner As IDisposable, extra As Action)
            _inner = inner : _extra = extra
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            Dim e As Action = Interlocked.Exchange(_extra, Nothing)
            e?.Invoke()
            Dim i As IDisposable = Interlocked.Exchange(_inner, Nothing)
            i?.Dispose()
        End Sub
    End Class

    ' ---- shared pieces ------------------------------------------------------------------------------------

    Private Shared Function Status(ctx As ManagerPageContext) As ExchangeDeviceStatus
        Return ctx.AccountStatus()
    End Function

    Private Shared Function Configured(ctx As ManagerPageContext) As Boolean
        Dim s As ExchangeDeviceStatus = ctx.AccountStatus()
        Return s IsNot Nothing AndAlso s.Configured
    End Function

    ''' <summary>One text of the status, empty while there is no agent.</summary>
    Private Shared Function StatusText(ctx As ManagerPageContext, pick As Func(Of ExchangeDeviceStatus, String)) As Func(Of String)
        Return Function()
                   Dim s As ExchangeDeviceStatus = ctx.AccountStatus()
                   Return If(s Is Nothing, "", pick(s))
               End Function
    End Function

    Private Shared Function Shown(test As Func(Of Boolean)) As Func(Of Availability)
        Return Function() If(test(), Availability.Ready, Availability.Absent)
    End Function

    Private Shared Function Busy(ctx As ManagerPageContext) As Func(Of CommandContext, String)
        Return Function(c) If(ctx.AccountBusy, Localization.T("Идёт другая операция. Дождитесь её окончания."), Nothing)
    End Function

    ''' <summary>Runs a command body with the page busy flag held and refreshes after it.</summary>
    Private Shared Function Guarded(ctx As ManagerPageContext, body As Func(Of CommandContext, Task)) As Func(Of CommandContext, Task)
        Return Async Function(c)
                   If ctx.AccountBusy Then Return
                   ctx.AccountBusy = True
                   Try
                       Await body(c)
                   Finally
                       ctx.AccountBusy = False
                   End Try
                   Await c.Session.RefreshAsync()
               End Function
    End Function

    ' ---- group «Подключение» ------------------------------------------------------------------------------

    Private Shared Function AccountGroup(ctx As ManagerPageContext) As SettingGroup
        Dim m As Func(Of ExchangeAccountGroupModel) = Function() ctx.AccountModel()
        Dim signIn As KitCommand = SignInCommand(ctx, m)
        Dim moved As Func(Of String) =
            Function()
                Dim s As ExchangeDeviceStatus = Status(ctx)
                If s Is Nothing OrElse Not s.Configured OrElse ExchangeLocalJoin.IsLocalServer(s.Server) Then Return ""
                Return If(ExchangeEntryMove.Announced(s.Server, s.PublicEndpoint), "")
            End Function

        Return New SettingGroup("account", Localization.T("Подключение")) With {
            .InitiallyOpen = True,
            .Collapsible = True,
            .Summary = Function() ExchangeDeviceText.StateLine(Status(ctx)),
            .Rows = New SettingBase() {
                New StateSetting("acc-state", Localization.T("Связь с сервером")) With {
                    .Text = Function() ExchangeDeviceText.StateLine(Status(ctx)),
                    .Busy = Function() Configured(ctx) AndAlso Status(ctx).State = ExchangeAgentState.Connecting,
                    .State = Function() StateOf(Status(ctx), signIn)},
                New InfoSetting("acc-state-reason", Localization.T("Причина")) With {
                    .Value = Function() ExchangeDeviceText.StateDetail(Status(ctx)),
                    .VisibleWhen = Function() ExchangeDeviceText.StateDetail(Status(ctx)).Length > 0},
                New InfoSetting("acc-moved", Localization.T("Сервер сообщил новый адрес")) With {
                    .Description = Localization.T("Устройство, сохранённый вход и опубликованные папки сохраняются."),
                    .Value = Function() Localization.LtrValue(moved()), .IsData = True,
                    .VisibleWhen = Function() moved().Length > 0,
                    .Command = New KitCommand("acc-update-address", Localization.T("Обновить адрес"),
                        Guarded(ctx, Function(c) UpdateAddressAsync(c, ctx, moved()))) With {
                        .Glyph = "action.refresh", .DisabledReason = Busy(ctx)}},
                New InfoSetting("acc-server", Localization.T("Адрес сервера")) With {
                    .Description = Localization.T("Адрес, под которым этот компьютер входит на сервер. Меняется только новым входом или записью нового адреса."),
                    .Value = StatusText(ctx, Function(s) Localization.LtrValue(s.Server)), .IsData = True,
                    .VisibleWhen = Function() Configured(ctx)},
                New InfoSetting("acc-login", Localization.T("Логин")) With {
                    .Description = Localization.T("Учётная запись, в которую вошёл этот компьютер."),
                    .Value = StatusText(ctx, Function(s) s.Login),
                    .VisibleWhen = Function() Configured(ctx)},
                New InfoSetting("acc-device-name", Localization.T("Имя этого устройства")) With {
                    .Description = Localization.T("Так это устройство называется в списке устройств учётной записи."),
                    .Value = StatusText(ctx, Function(s) s.DeviceName),
                    .VisibleWhen = Function() Configured(ctx)},
                New InfoSetting("acc-fingerprint", Localization.T("Код проверки сервера")) With {
                    .Description = Localization.T("Код для сверки с владельцем сервера, если вы подключаетесь вручную."),
                    .Value = StatusText(ctx, Function(s) Localization.LtrValue(s.Fingerprint)), .IsData = True,
                    .VisibleWhen = Function() Configured(ctx) AndAlso Status(ctx).Fingerprint.Length > 0,
                    .Command = CopyFingerprintCommand(ctx)},
                Sentence("acc-join-note", Localization.T("Как подключиться"),
                         Localization.T("Строку подключения, адрес сервера, логин и пароль даёт оператор сервера обмена. Строку можно вставить, открыть из файла .fmsexch или считать камерой."), ctx),
                Sentence("acc-gives-publish", Localization.T("Публикация"),
                         Localization.T("Общие папки этого компьютера открываются на сервере обмена для ваших устройств и, по ссылке, для гостей."), ctx),
                Sentence("acc-gives-clipboard", Localization.T("Буфер обмена"),
                         Localization.T("То, что скопировано на одном устройстве, вставляется на другом через сервер."), ctx),
                Sentence("acc-gives-control", ExternalControlWords.Text(ExternalControlKeys.Name),
                         Localization.T("Ваши устройства присылают этой программе команды; выполняется только то, что вы разрешили."), ctx),
                New InfoSetting("acc-commands-note", "") With {
                    .Value = Function() CommandsNote(ctx, m)}},
            .Commands = New KitCommand() {
                signIn,
                New KitCommand("acc-publish", ExchangeJoinText.PublishButton(),
                    Function(c) SignInDialog.OpenAsync(c.Session, ctx, "", "", publishNow:=True)) With {
                    .Glyph = "action.confirm", .DisabledReason = Busy(ctx),
                    .Availability = Shown(Function() m().ShowSignIn AndAlso Not Configured(ctx))},
                New KitCommand("acc-join-local", ExchangeJoinText.JoinLocalButton(),
                    Guarded(ctx, Function(c) JoinLocalAsync(c, ctx))) With {
                    .Glyph = "action.confirm", .DisabledReason = Busy(ctx),
                    .Availability = Shown(Function() m().ShowSignIn AndAlso Not Configured(ctx) AndAlso ctx.LocalServerInstalled)},
                New KitCommand("acc-scan", Localization.T("Сканировать камерой.."),
                    Async Function(c)
                        Dim text As String = CameraScan.Show(c.Session.OwnerHandle)
                        If String.IsNullOrEmpty(text) Then Return
                        Await SignInDialog.OpenAsync(c.Session, ctx, "", "", False, presetString:=text)
                    End Function) With {
                    .Place = CommandPlace.More, .DisabledReason = Busy(ctx),
                    .Availability = Shown(Function() m().ShowSignIn)},
                New KitCommand("acc-paste", ExchangeJoinText.PasteButton(),
                    Function(c) PasteStringAsync(c, ctx)) With {
                    .Glyph = "action.paste", .Place = CommandPlace.More, .DisabledReason = Busy(ctx),
                    .Availability = Shown(Function() m().ShowSignIn)},
                New KitCommand("acc-open-file", ExchangeJoinText.OpenFileButton(),
                    Async Function(c)
                        Dim text As String = Await ctx.ReadConnectionFileAsync(c.Session)
                        If String.IsNullOrEmpty(text) Then Return
                        Await SignInDialog.OpenAsync(c.Session, ctx, "", "", False, presetString:=text)
                    End Function) With {
                    .Glyph = "action.choose-file", .Place = CommandPlace.More, .DisabledReason = Busy(ctx),
                    .Availability = Shown(Function() m().ShowSignIn)},
                New KitCommand("acc-diagnose", ConnectionDiagnosisLocalization.DoorButtonText(Localization.CurrentCode),
                    Function(c) ctx.RunConnectionDiagnosisAsync(c.Session, ctx.LastSignIn.DiagnosisContext())) With {
                    .Glyph = "action.test-connection", .Place = CommandPlace.More, .DisabledReason = Busy(ctx),
                    .Availability = Shown(Function() ctx.LastSignIn IsNot Nothing AndAlso ctx.LastSignIn.LastDiagnosisMessage IsNot Nothing)},
                New KitCommand("acc-accept-cert", Localization.T("Подтвердить сервер.."),
                    Guarded(ctx, Function(c) AcceptCertificateAsync(c, ctx))) With {
                    .Glyph = "action.confirm", .DisabledReason = Busy(ctx),
                    .Availability = Shown(Function() m().ShowAcceptCertificate)},
                New KitCommand("acc-connstring", ExchangeConnectionStringText.GetButton(),
                    Function(c) OpenConnectionString(c, ctx)) With {
                    .Glyph = "action.export", .DisabledReason = Busy(ctx),
                    .Availability = Shown(Function() Configured(ctx))},
                New KitCommand("acc-change-password", Localization.T("Сменить пароль.."),
                    Async Function(c)
                        Dim answer = Await c.Session.ShowAsync(AccountDialogs.PasswordChange(ctx, Status(ctx)))
                        If answer.IsAffirmative Then c.Session.Notify(ExchangePasswordChangeText.Success(), Tone.Ok)
                        Await c.Session.RefreshAsync()
                    End Function) With {
                    .Glyph = "action.edit", .DisabledReason = Busy(ctx),
                    .Availability = Shown(Function() m().ShowChangePassword)},
                New KitCommand("acc-disconnect", Localization.T("Выйти на этом устройстве"),
                    Guarded(ctx, Function(c) DisconnectAsync(c, ctx))) With {
                    .Glyph = "system.network-off", .DisabledReason = Busy(ctx),
                    .Availability = Shown(Function() m().ShowDisconnect)},
                New KitCommand("acc-delete", Localization.T("Удалить учётную запись") & "..",
                    Async Function(c)
                        Dim holder As New StrongBox(Of ExchangeAccountDeleteResult)()
                        Dim answer = Await c.Session.ShowAsync(AccountDialogs.AccountDelete(ctx, Status(ctx), holder))
                        If Not answer.IsAffirmative OrElse holder.Value Is Nothing Then Return
                        c.Session.Notify(ExchangeDeviceText.AccountDeletion(holder.Value),
                                         If(holder.Value.Outcome = ExchangeAccountDeleteOutcome.Deleted, Tone.Ok, Tone.Warning))
                        Await c.Session.RefreshAsync()
                    End Function) With {
                    .Glyph = "action.remove", .Rank = CommandRank.Destructive, .Place = CommandPlace.More,
                    .DisabledReason = Busy(ctx),
                    .CanRun = Function(c) Configured(ctx) AndAlso Status(ctx).State = ExchangeAgentState.Online,
                    .Availability = Shown(Function() m().ShowChangePassword)},
                New KitCommand("acc-delete-portal", Localization.T("Как удалить учётную запись (портал)"),
                    Function(c)
                        ctx.OpenBrowser(SitePages.ExchangePortalUrl("account-deletion", Localization.CurrentCode))
                        Return Task.CompletedTask
                    End Function) With {.Glyph = "nav.open-external", .Place = CommandPlace.More},
                New KitCommand("acc-remote-admin", Localization.T("Администрирование сервера обмена.."),
                    Function(c)
                        Dim shell As New KitShellSession(c.Session)
                        shell.OpenWindow("exchange-server", "remote-exchange")
                        Return Task.CompletedTask
                    End Function) With {
                    .Glyph = "app.settings", .Place = CommandPlace.More,
                    .Availability = Shown(Function() ExchangeRemoteAdminFeatures.IsEnabled())}}}
    End Function

    ''' <summary>FMSWIN-0982: the commands note names the delete and portal actions as drawn, and only while they
    ''' exist: the «Удалить учётную запись..» command is drawn only on line (ShowChangePassword).</summary>
    Private Shared Function CommandsNote(ctx As ManagerPageContext, m As Func(Of ExchangeAccountGroupModel)) As String
        If Not Configured(ctx) Then
            Return Localization.T("«Войти..» открывает окно с адресом сервера, логином и паролем или кодом другого устройства. «Опубликовать через сервер обмена..» делает то же и сразу включает публикацию общих папок.")
        End If
        If m().ShowChangePassword Then
            Return Localization.T("Пароль меняется на сервере; этот компьютер остаётся в учётной записи. «Выйти на этом устройстве» убирает его из списка устройств. Учётная запись удаляется командой «Удалить учётную запись..»; справка о портале - «Как удалить учётную запись (портал)».")
        End If
        Return Localization.T("Пароль меняется на сервере; этот компьютер остаётся в учётной записи. «Выйти на этом устройстве» убирает его из списка устройств. Удаление учётной записи доступно на связи; справка о портале - «Как удалить учётную запись (портал)».")
    End Function

    Private Shared Function SignInCommand(ctx As ManagerPageContext, m As Func(Of ExchangeAccountGroupModel)) As KitCommand
        Return New KitCommand("acc-signin", Localization.T("Войти.."),
            Function(c)
                Dim s As ExchangeDeviceStatus = Status(ctx)
                Dim held As Boolean = s IsNot Nothing AndAlso s.Configured
                Return SignInDialog.OpenAsync(c.Session, ctx, If(held, s.Server, ""), If(held, s.Login, ""), publishNow:=False)
            End Function) With {
            .Glyph = "action.confirm", .Rank = CommandRank.Primary, .DisabledReason = Busy(ctx),
            .Availability = Shown(Function() m().ShowSignIn)}
    End Function

    Private Shared Function CopyFingerprintCommand(ctx As ManagerPageContext) As KitCommand
        Return New KitCommand("acc-copy-fingerprint", ExchangeText.CopyFingerprintButton(),
            Function(c)
                Dim ok As Boolean = ctx.CopyPlain(StatusText(ctx, Function(s) s.Fingerprint).Invoke())
                c.Session.Notify(If(ok, Localization.T("Скопировано в буфер."), Localization.T("Не удалось скопировать в буфер обмена")),
                                 If(ok, Tone.Ok, Tone.Warning))
                Return Task.CompletedTask
            End Function) With {.Glyph = "action.copy"}
    End Function

    ''' <summary>FMSWIN-1000: opens the existing connection-string and QR dialog from the signed-in account's announced
    ''' public endpoint. With no usable announced endpoint, makes no string and notifies why.</summary>
    Private Shared Function OpenConnectionString(c As CommandContext, ctx As ManagerPageContext) As Task
        Dim s As ExchangeDeviceStatus = Status(ctx)
        If s Is Nothing OrElse Not s.Configured Then Return Task.CompletedTask
        If Not HasAnnouncedEndpoint(s.PublicEndpoint) Then
            c.Session.Notify(ExchangeConnectionStringText.NoEndpoint(), Tone.Warning)
            Return Task.CompletedTask
        End If
        ServerSetupDialogs.Current.ShowConnectionString(
            c.Session.OwnerHandle,
            Function(name, login) BuildConnectionString(Status(ctx), name, login),
            Nothing)
        Return Task.CompletedTask
    End Function

    Friend Shared Function HasAnnouncedEndpoint(publicEndpoint As String) As Boolean
        Return ExchangeEndpointRules.CheckClientEndpoint(publicEndpoint) = ExchangeEndpointVerdict.Valid
    End Function

    ''' <summary>FMSWIN-1000: builds the DEVICE-EXCHANGE section 5.5 connection string from the signed-in account's
    ''' announced public endpoint and pin (when pinned). Never guesses loopback or LAN, adds no login unless supplied,
    ''' and carries no password, code or invitation.</summary>
    Friend Shared Function BuildConnectionString(status As ExchangeDeviceStatus, name As String, login As String) As ExchangeProcess.ConnectionStringResult
        Dim result As New ExchangeProcess.ConnectionStringResult() With {
            .Outcome = ExchangeProcess.ConnectionStringOutcome.Refused}
        If status Is Nothing OrElse Not status.Configured Then Return result
        If Not HasAnnouncedEndpoint(status.PublicEndpoint) Then Return result
        Dim pin As String = If(status.Certificate = ExchangeCertificateKind.Pinned AndAlso
                               ExchangeTrust.IsFingerprint(status.Fingerprint), status.Fingerprint, "")
        Dim built As ExchangeConnectionStringResult = ExchangeConnectionString.Build(
            status.PublicEndpoint.Trim(), pin, If(name, "").Trim(), If(login, "").Trim())
        If Not built.Succeeded Then Return result
        Dim refusal As ExchangeConnectionStringResult = Nothing
        Dim text As String = ExchangeConnectionString.Format(built.Value, refusal)
        If refusal IsNot Nothing OrElse String.IsNullOrEmpty(text) Then Return result
        result.Outcome = ExchangeProcess.ConnectionStringOutcome.Made
        result.Text = text
        Return result
    End Function

    Private Shared Function StateOf(s As ExchangeDeviceStatus, signIn As KitCommand) As Availability
        If s Is Nothing OrElse Not s.Configured Then
            Return Availability.Off(ExchangeDeviceText.StateLine(s), signIn)
        End If
        Select Case s.State
            Case ExchangeAgentState.Online, ExchangeAgentState.Connecting
                Return Availability.Ready
            Case Else
                Return Availability.Broken(ExchangeDeviceText.StateLine(s), Nothing)
        End Select
    End Function

    ''' <summary>The signed-out sentences: drawn only while not configured.</summary>
    Private Shared Function Sentence(id As String, caption As String, text As String, ctx As ManagerPageContext) As InfoSetting
        Return New InfoSetting(id, caption) With {
            .Value = Function() text,
            .VisibleWhen = Function() Not Configured(ctx)}
    End Function

    Private Shared Async Function UpdateAddressAsync(c As CommandContext, ctx As ManagerPageContext, target As String) As Task
        Dim s As ExchangeDeviceStatus = Status(ctx)
        If s Is Nothing OrElse target.Length = 0 Then Return
        Dim answer = Await c.Session.ShowAsync(UpdateAddressQuestion(s.Server, target))
        If Not answer.IsAffirmative Then Return
        Dim agent As ExchangeDeviceAgent = ctx.Agent()
        If agent Is Nothing Then
            c.Session.Notify(ExchangeDeviceText.NoConnectionForAction(), Tone.Warning)
            Return
        End If
        agent.ReplaceServerAndRestart(target)
        c.Session.Notify(ExchangeDeviceText.AddressUpdated(), Tone.Ok)
    End Function

    ''' <summary>The quick join to the local server. The flow calls its sinks from worker threads, so the line and the picker
    ''' are brought back to the thread of the page; the colour class of the old status line is the tone of the notice.</summary>
    Private Shared Async Function JoinLocalAsync(c As CommandContext, ctx As ManagerPageContext) As Task
        Dim ui As Dispatcher = Dispatcher.CurrentDispatcher
        Dim kind As LocalJoinFlow.LineTone = LocalJoinFlow.LineTone.Progress
        Dim say As Action(Of String) =
            Sub(text As String)
                Dim shade As Tone = ToneOf(kind)
                ui.BeginInvoke(New Action(Sub() c.Session.Notify(text, shade)))
            End Sub
        Await LocalJoinFlow.RunAsync(Nothing, say,
                                     Sub(b) ctx.AccountBusy = b,
                                     Function(logins) ui.InvokeAsync(Function() ctx.PickLocalAccountAsync(c.Session, logins)).Task.Unwrap(),
                                     tone:=Sub(k) kind = k)
        Await SignInDialog.AskFirstSignInIfDueAsync(c.Session, ctx.Agent())
        Await c.Session.RefreshAsync()
    End Function

    Private Shared Function ToneOf(kind As LocalJoinFlow.LineTone) As Tone
        Select Case kind
            Case LocalJoinFlow.LineTone.Success : Return Tone.Ok
            Case LocalJoinFlow.LineTone.Failure : Return Tone.Warning
            Case Else : Return Tone.Neutral
        End Select
    End Function

    ''' <summary>The connection string from the clipboard: text, or a copied picture of the QR code.</summary>
    Private Shared Async Function PasteStringAsync(c As CommandContext, ctx As ManagerPageContext) As Task
        Dim decoded As QrDecodeResult = Await QrCodeDecoder.DecodeClipboardAsync()
        If Not decoded.Succeeded OrElse String.IsNullOrEmpty(decoded.Text) Then
            c.Session.Notify(If(String.IsNullOrEmpty(decoded.FailureMessage),
                                Localization.T("В буфере обмена нет строки подключения."),
                                decoded.FailureMessage), Tone.Warning)
            Return
        End If
        Await SignInDialog.OpenAsync(c.Session, ctx, "", "", False, presetString:=decoded.Text)
    End Function

    ''' <summary>The one explicit act that lets a changed certificate in: the new fingerprint is fetched and shown first.</summary>
    Private Shared Async Function AcceptCertificateAsync(c As CommandContext, ctx As ManagerPageContext) As Task
        Dim agent As ExchangeDeviceAgent = ctx.Agent()
        Dim s As ExchangeDeviceStatus = Status(ctx)
        If agent Is Nothing OrElse s Is Nothing Then
            c.Session.Notify(ExchangeDeviceText.NoConnectionForAction(), Tone.Warning)
            Return
        End If
        Dim probe As ExchangeCertificateInfo
        Try
            probe = Await agent.ProbeCertificateAsync(s.Server, c.Session.Cancel)
        Catch ex As ExchangeConnectException
            c.Session.Notify(ExchangeDeviceText.EnrollFailure(New ExchangeEnrollResult(
                If(ex.Failure = ExchangeConnectFailure.TimedOut, ExchangeEnrollOutcome.TimedOut,
                   If(ex.Failure = ExchangeConnectFailure.Unanswered, ExchangeEnrollOutcome.Unanswered,
                      If(ex.Failure = ExchangeConnectFailure.TlsFailed, ExchangeEnrollOutcome.TlsFailed, ExchangeEnrollOutcome.Network))),
                ExchangeRefusal.Unknown, "")), Tone.Warning)
            Return
        End Try
        Dim answer = Await c.Session.ShowAsync(AcceptCertQuestion(s.Fingerprint, probe.Fingerprint))
        If answer.IsAffirmative Then agent.ReplacePinAndRestart(probe.Fingerprint, probe.PlatformValid, probe.KeyPin)
    End Function

    Private Shared Async Function DisconnectAsync(c As CommandContext, ctx As ManagerPageContext) As Task
        Dim disconnectAction As Func(Of Task) = ctx.DisconnectAccountAction
        Dim agent As ExchangeDeviceAgent = Nothing
        If disconnectAction Is Nothing Then
            agent = ctx.Agent()
            If agent Is Nothing Then
                c.Session.Notify(ExchangeDeviceText.NoConnectionForAction(), Tone.Warning)
                Return
            End If
        End If
        Dim hasViewer As Boolean = ctx.HasSamePcViewerEntries()
        Dim answer As DialogOutcome = Await c.Session.ShowAsync(DisconnectQuestion(hasViewer))
        If answer Is Nothing Then Return
        Dim allPrograms As Boolean = String.Equals(answer.AnswerId, ExternalControlDialogs.SignOutAllProgramsAnswer, StringComparison.Ordinal)
        Dim thisOnly As Boolean = String.Equals(answer.AnswerId, ExternalControlDialogs.SignOutThisOnlyAnswer, StringComparison.Ordinal) OrElse
                                  String.Equals(answer.AnswerId, "act", StringComparison.Ordinal)
        If Not allPrograms AndAlso Not thisOnly Then Return
        If disconnectAction IsNot Nothing Then
            Await disconnectAction.Invoke()
        Else
            Await agent.DisconnectAsync()
        End If
        If allPrograms Then
            Await ctx.SignOutSamePcViewerAsync(c.Session.Cancel)
            c.Session.Notify(ExternalControlWords.SignedOutThisDeviceNotice(allPrograms:=True), Tone.Ok)
        Else
            c.Session.Notify(ExchangeJoinText.LeftLocally(), Tone.Ok)
        End If
    End Function

    ' ---- group «Мои устройства» ---------------------------------------------------------------------------

    Private Shared Function DevicesGroup(ctx As ManagerPageContext) As SettingGroup
        Dim m As Func(Of ExchangeAccountGroupModel) = Function() ctx.AccountModel()
        Dim myId As Func(Of String) = StatusText(ctx, Function(s) s.DeviceId)
        Dim spec As New ListSpec(Of ExchangeDeviceRecord)("acc-devices-list",
            Function(r) r.DeviceId,
            Function(ct) Task.FromResult(Devices(ctx))) With {
            .Columns = New ListColumn(Of ExchangeDeviceRecord)() {
                New ListColumn(Of ExchangeDeviceRecord)("device", Localization.T("Устройство"),
                    Function(r) ExchangeDeviceText.DeviceName(NameOfDevice(r), r.DeviceId = myId())) With {
                    .MinWidth = 140, .Weight = 3, .Required = True, .Trim = ColumnTrim.End, .Sortable = False},
                New ListColumn(Of ExchangeDeviceRecord)("program", Localization.T("Программа"),
                    Function(r) ExternalControlWords.ProgramDisplayName(r.Product)) With {
                    .MinWidth = 120, .Weight = 2, .Trim = ColumnTrim.End, .Sortable = False},
                New ListColumn(Of ExchangeDeviceRecord)("state", Localization.T("Состояние"),
                    Function(r) ExchangeDeviceText.PresenceText(r)) With {
                    .MinWidth = 100, .MaxWidth = 180, .Weight = 1, .Trim = ColumnTrim.End, .MaxLines = 1,
                    .Tone = Function(r) If(r.IsOnline, Tone.Ok, If(r.IsSharePaused, Tone.Warning, Tone.Neutral)), .Sortable = False},
                New ListColumn(Of ExchangeDeviceRecord)("last-seen", Localization.T("Последний раз в сети"),
                    Function(r) ExchangeDeviceText.DeviceLastSeen(r)) With {
                    .MinWidth = 110, .MaxWidth = 190, .Weight = 1, .Align = ColumnAlign.End, .Priority = 1, .LtrValue = True, .Sortable = False}},
            .Empty = Function() New EmptyState(Localization.T("В учётной записи нет устройств.")) With {
                .Detail = Localization.T("Добавьте устройство кнопкой «Добавить устройство» ниже.")},
            .Commands = New KitCommand() {
                New KitCommand("acc-revoke", Localization.T("Отозвать"),
                    Guarded(ctx, Function(c) RevokeAsync(c, ctx))) With {
                    .Glyph = "action.remove", .Rank = CommandRank.Destructive,
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu, .Shortcut = "Delete",
                    .NeedsSelection = True, .SingleSelection = True, .DisabledReason = Busy(ctx),
                    .Availability = Shown(Function() m().ShowRevoke),
                    .Confirm = Function(c)
                                   Dim d As ExchangeDeviceRecord = DirectCast(c.SelectedRows(0), ExchangeDeviceRecord)
                                   Return If(d.DeviceId = myId(), RevokeThisDeviceQuestion(), RevokeDeviceQuestion(NameOfDevice(d)))
                               End Function}}}

        Return New SettingGroup("devices", Localization.T("Устройства")) With {
            .InitiallyOpen = True,
            .ShowRowCount = False,
            .VisibleWhen = Function() Configured(ctx),
            .Availability = Function() If(m().ShowDevices, Availability.Ready,
                Availability.Broken(Localization.T("Нет связи с сервером. Список устройств появится, когда связь восстановится."), Nothing)),
            .Rows = New SettingBase() {
                New ListSetting("acc-devices", Localization.T("Устройства")) With {
                    .Description = Localization.T("Устройства, на которых вы вошли в эту учётную запись. Этот компьютер отмечен. Отозванное устройство теряет доступ к учётной записи."),
                    .List = spec, .MaxRows = 8, .SearchOnlyCaption = True,
                    .VisibleWhen = Function() m().ShowDevices},
                New InfoSetting("acc-devices-offline", "") With {
                    .Value = Function() Localization.T("Нет связи с сервером. Список устройств появится, когда связь восстановится."),
                    .VisibleWhen = Function() Not m().ShowDevices},
                New InfoSetting("acc-add-device-note", "") With {
                    .Value = Function() Localization.T("Показывает одноразовый код: введите его на другом устройстве при входе по коду. Код действует недолго."),
                    .VisibleWhen = Function() m().ShowAddDevice}},
            .Commands = New KitCommand() {
                New KitCommand("acc-add-device", Localization.T("Добавить устройство"),
                    Guarded(ctx, Function(c) AddDeviceAsync(c, ctx))) With {
                    .Glyph = "action.connect-device", .Rank = CommandRank.Primary, .DisabledReason = Busy(ctx),
                    .Availability = Shown(Function() m().ShowAddDevice)}}}
    End Function

    ''' <summary>This device first, then the devices on line, then the rest; empty without a signed-in account.</summary>
    Private Shared Function Devices(ctx As ManagerPageContext) As IReadOnlyList(Of ExchangeDeviceRecord)
        Dim s As ExchangeDeviceStatus = Status(ctx)
        If s Is Nothing OrElse Not s.Configured Then Return Array.Empty(Of ExchangeDeviceRecord)()
        Return ExchangeDeviceListModel.Order(s, ctx.AccountDevices())
    End Function

    ''' <summary>The device's name, or its program display label / id while it has none.</summary>
    Private Shared Function NameOfDevice(r As ExchangeDeviceRecord) As String
        If Not String.IsNullOrEmpty(r.DeviceName) Then Return r.DeviceName
        Dim program As String = ExternalControlWords.ProgramDisplayName(r.Product)
        Return If(program.Length > 0, program, r.DeviceId)
    End Function

    ''' <summary>Revoking this device is leaving the account: the PC forgets it whether or not the server was told, so only
    ''' another device's revocation that was not sent is said.</summary>
    Private Shared Async Function RevokeAsync(c As CommandContext, ctx As ManagerPageContext) As Task
        If c.SelectedRows.Count <> 1 Then Return
        Dim d As ExchangeDeviceRecord = DirectCast(c.SelectedRows(0), ExchangeDeviceRecord)
        Dim agent As ExchangeDeviceAgent = ctx.Agent()
        If agent Is Nothing Then
            c.Session.Notify(ExchangeDeviceText.NoConnectionForAction(), Tone.Warning)
            Return
        End If
        Dim isThisDevice As Boolean = d.DeviceId = StatusText(ctx, Function(s) s.DeviceId).Invoke()
        Dim sent As Boolean = Await agent.RevokeAsync(d.DeviceId, c.Session.Cancel)
        If Not sent AndAlso Not isThisDevice Then c.Session.Notify(ExchangeDeviceText.NoConnectionForAction(), Tone.Warning)
    End Function

    Private Shared Async Function AddDeviceAsync(c As CommandContext, ctx As ManagerPageContext) As Task
        Dim agent As ExchangeDeviceAgent = ctx.Agent()
        If agent Is Nothing Then
            c.Session.Notify(ExchangeDeviceText.NoConnectionForAction(), Tone.Warning)
            Return
        End If
        Dim r As ExchangePairingResult = Await agent.RequestPairingCodeAsync(c.Session.Cancel)
        If Not r.Succeeded Then
            c.Session.Notify(ExchangeDeviceText.PairingFailure(r), Tone.Warning)
            Return
        End If
        Await c.Session.ShowAsync(PairingCode(r.Code, PairingExpiry(r.ExpiresAt)))
    End Function

    ''' <summary>The server's UTC time as local time, which the dialog counts down against; ten minutes from now when the
    ''' text is not a time.</summary>
    Private Shared Function PairingExpiry(text As String) As DateTime
        Dim expiry As DateTimeOffset
        If DateTimeOffset.TryParse(text, Globalization.CultureInfo.InvariantCulture,
                                   Globalization.DateTimeStyles.AssumeUniversal, expiry) Then Return expiry.LocalDateTime
        Return DateTime.Now.AddMinutes(10)
    End Function

    ' ---- dialogs (Friend Shared: AccountDialogScenes builds them) -----------------------------------------

    Friend Shared Function PairingCode(code As String, expiresLocal As DateTime) As HandOverDialog
        Return New HandOverDialog("dlg-pairing-code", Localization.T("Код для другого устройства"),
            Localization.T("Введите этот код на другом устройстве в окне входа, выбрав «Войти по коду другого устройства»."),
            Function() code) With {
            .Width = DialogWidth.Narrow, .IsSecret = True, .ShowQr = False,
            .Warning = Localization.T("Код одноразовый и действует недолго."),
            .ExpiresAt = Function() expiresLocal,
            .ExpiredText = Localization.T("Код истёк."),
            .CopiedLine = Localization.T("Код скопирован."),
            .CopyFailedLine = Localization.T("Не удалось скопировать код.")}
    End Function

    Friend Shared Function AcceptCertQuestion(oldFingerprint As String, newFingerprint As String) As EditorDialog
        Dim detailRows As New List(Of SettingBase)()
        If Not String.IsNullOrEmpty(oldFingerprint) Then
            detailRows.Add(New InfoSetting("accept-cert-old", Localization.T("Прежний код проверки")) With {
                .Value = Function() Localization.LtrValue(oldFingerprint), .IsData = True})
        End If
        detailRows.Add(New InfoSetting("accept-cert-new", Localization.T("Новый код проверки")) With {
            .Value = Function() Localization.LtrValue(newFingerprint), .IsData = True})

        Dim summary As New SettingGroup("summary", String.Empty) With {
            .Collapsible = False,
            .InitiallyOpen = True,
            .Rows = New SettingBase() {
                New InfoSetting("accept-cert-note", String.Empty) With {
                    .Value = Function() Localization.T("Сервер обмена изменился. Подтвердите его, только если знаете, что сервер переустанавливали или меняли его настройки.")}}}

        Dim details As New SettingGroup("details", Localization.T("Подробности")) With {
            .Collapsible = True,
            .InitiallyOpen = False,
            .Rows = detailRows.ToArray()}

        Return New EditorDialog("dlg-accept-cert", Localization.T("Подтвердить сервер"),
                                New SettingGroup() {summary, details},
                                Function(v, ct) Task.FromResult(DraftResult.Applied)) With {
            .Width = DialogWidth.Medium,
            .SaveCaption = Localization.T("Подтвердить сервер")}
    End Function

    Friend Shared Function DisconnectQuestion(Optional includeAllPrograms As Boolean = False) As QuestionDialog
        If includeAllPrograms Then
            Return ExternalControlDialogs.SignOutThisDeviceQuestion(hasOtherPrograms:=True, dialogId:="dlg-disconnect")
        End If
        Dim question = Destructive("dlg-disconnect", Localization.T("Выйти на этом устройстве"),
                                   Localization.T("Покинуть сервер обмена на этом ПК?"),
                                   Localization.T("Выйти на этом устройстве"))
        question.Detail = Localization.T("Публикация общих папок на нём прекратится, это устройство будет удалено из списка устройств учётной записи, а сохранённый вход и настройки сотрутся. Сами общие папки, их пароль и QR-коды не меняются.")
        Return question
    End Function

    Friend Shared Function UpdateAddressQuestion(oldAddress As String, newAddress As String) As QuestionDialog
        Return New QuestionDialog("dlg-update-address", Localization.T("Обновить адрес"),
                                  ExchangeDeviceText.UpdateAddressQuestion(Localization.LtrValue(oldAddress),
                                                                           Localization.LtrValue(newAddress))) With {
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel),
                New DialogAnswer("update", Localization.T("Обновить адрес"), AnswerRole.Affirmative) With {.IsDefault = True}}}
    End Function

    Friend Shared Function RevokeDeviceQuestion(name As String) As QuestionDialog
        Return Destructive("dlg-revoke-device", Localization.T("Отозвать устройство"),
            Localization.TF("Отозвать устройство «{0}»? Оно потеряет доступ к учётной записи, а его ресурсы исчезнут из списка.", name),
            Localization.T("Отозвать"))
    End Function

    Friend Shared Function RevokeThisDeviceQuestion() As QuestionDialog
        Return Destructive("dlg-revoke-this-device", Localization.T("Выйти из учётной записи"),
            Localization.T("Выйти из учётной записи на этом ПК? Это устройство будет отозвано, а сохранённый вход удалён."),
            Localization.T("Выйти на этом устройстве"))
    End Function

    ''' <summary>The shape of every warning question of structure 7.4: a destructive answer and the default Cancel.</summary>
    Friend Shared Function Destructive(id As String, title As String, message As String, act As String) As QuestionDialog
        Return New QuestionDialog(id, title, message) With {
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("act", act, AnswerRole.Destructive)}}
    End Function

End Class
