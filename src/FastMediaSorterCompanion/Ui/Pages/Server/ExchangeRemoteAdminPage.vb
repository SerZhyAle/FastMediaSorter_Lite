Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Diagnostics
Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page `exchange-remote-admin` «Доступ администратора по сети» (structure/sm-server.md 7).
''' FMSWIN-0393 stage 15-H / FMSWIN-0474. Part = "remote-admin": absent while the remote-admin gate is shut.</summary>
Friend NotInheritable Class ExchangeRemoteAdminPage
    Private Sub New()
    End Sub

    Friend Const PageId As String = "exchange-remote-admin"
    Private Const BrowserResultKey As String = "exchange-remote-admin.browser"

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode(PageId, Localization.T("Доступ администратора по сети"), "system.network-policy") With {
            .IdentityInk = "settingsNavTranslation",
            .Part = "remote-admin",
            .Purpose = Localization.T("Тот, у кого есть пароль администратора, управляет всеми учётными записями на этом сервере."),
            .HelpId = "exchange-account-admin",
            .Content = Function() Content(ctx.Server)}
    End Function

    Private Shared Function Content(s As ServerAdminContext) As PageContent
        Return New SettingsPage With {
            .ShowRowCounts = False,
            .Refresh = Function(ct) s.RefreshAsync(ct),
            .RefreshEvery = TimeSpan.FromSeconds(10),
            .Subscribe = Function(onChange) s.Subscribe(onChange),
            .Groups = New SettingGroup() {AccessGroup(s), BrowserGroup(s)},
            .DraftSets = New DraftSet() {RemoteAdminDraft(s)}}
    End Function

    Private Shared Function RemoteAdminDraft(s As ServerAdminContext) As DraftSet
        Dim apply As Func(Of DraftValues, Task(Of DraftResult)) =
            Async Function(d As DraftValues) As Task(Of DraftResult)
                Dim enabled As Boolean = If(d.IsChanged("exchange.radmin.enabled"), d.Get(Of Boolean)("exchange.radmin.enabled"), s.RemoteAdmin.BaselineEnabled)
                Dim allowed As String = If(d.IsChanged("exchange.radmin.allowed"), If(d.Get(Of String)("exchange.radmin.allowed"), ""), s.RemoteAdmin.BaselineAllowed)
                Dim lifetime As Integer = If(d.IsChanged("exchange.radmin.lifetime"), d.Get(Of Integer)("exchange.radmin.lifetime"), s.RemoteAdmin.BaselineLifetimeMinutes)
                Dim r As ServerActionResult = Await s.RemoteAdmin.ApplyAsync(enabled, allowed, lifetime, CancellationToken.None)
                s.SetResult(PageId, r)
                Return If(r.Ok, DraftResult.Applied, DraftResult.Refused(r.Text, "exchange.radmin.enabled"))
            End Function
        Return New DraftSet("radmin", Localization.T("Применить"), apply)
    End Function

    ' ---- Group 7.1: access ---------------------------------------------------------------------

    Private Shared Function AccessGroup(s As ServerAdminContext) As SettingGroup
        Return New SettingGroup("access", Localization.T("Доступ")) With {
            .InitiallyOpen = True,
            .Description = ExchangeAdminText.PageServedNotice(),
            .Rows = New SettingBase() {
                New BoolSetting("exchange.radmin.enabled", Localization.T("Включить удалённое администрирование")) With {
                    .DefaultValue = Function() False,
                    .Apply = ApplyMode.Draft,
                    .DraftSet = "radmin",
                    .Read = Function() s.RemoteAdmin.BaselineEnabled,
                    .EnabledWhen = Function() ExchangeRemoteAdminSettings.PasswordIsSet(s.Snapshot?.Report),
                    .DisabledReason = Function() Localization.T("Сначала задайте пароль администратора."),
                    .Availability = Function() s.Row("exchange.radmin.enabled")},
                New SecretSetting("exchange.radmin.password", Localization.T("Пароль администратора")) With {
                    .HasValue = Function() ExchangeRemoteAdminSettings.PasswordIsSet(s.Snapshot?.Report),
                    .Description = ExchangeText.PolicyHint(),
                    .Availability = Function() s.Row("exchange.radmin.password"),
                    .Command = SetPasswordCommand(s)},
                New ActionSetting("exchange.radmin.password.generate", Localization.T("Сгенерировать безопасный пароль (20 символов)")) With {
                    .Availability = Function() s.Row("exchange.radmin.password.generate"),
                    .Commands = New KitCommand() {GeneratePasswordCommand(s)}},
                New TextSetting("exchange.radmin.allowed", Localization.T("Разрешённые адреса")) With {
                    .Description = Localization.T("Необязательно: список сетевых адресов или диапазонов через запятую. Если список пуст, доступ открыт с любого адреса."),
                    .LtrValue = True,
                    .Monospace = True,
                    .DefaultValue = Function() "",
                    .Apply = ApplyMode.Draft,
                    .DraftSet = "radmin",
                    .Read = Function() s.RemoteAdmin.BaselineAllowed,
                    .Availability = Function() s.Row("exchange.radmin.allowed")},
                New NumberSetting("exchange.radmin.lifetime", Localization.T("Время сеанса, минут")) With {
                    .Description = Localization.T("Время бездействия, после которого сеанс администрирования завершается (по умолчанию 15 минут)."),
                    .Minimum = 1,
                    .Maximum = 1440,
                    .Increment = 1,
                    .DefaultValue = Function() 15,
                    .Apply = ApplyMode.Draft,
                    .DraftSet = "radmin",
                    .Read = Function() s.RemoteAdmin.BaselineLifetimeMinutes,
                    .Availability = Function() s.Row("exchange.radmin.lifetime")},
                New InfoSetting("exchange.radmin.result", "") With {
                    .Value = Function() s.LastResult(PageId).Text,
                    .Tone = Function() If(s.LastResult(PageId).Ok, Tone.Ok, Tone.Danger),
                    .VisibleWhen = Function() s.LastResult(PageId).Text <> ""}}}
    End Function

    Private Shared Function SetPasswordCommand(s As ServerAdminContext) As KitCommand
        Return New KitCommand("exchange.radmin.password.set", Localization.T("Задать.."),
                              Async Function(c As CommandContext) As Task
                                  Dim check As Func(Of String, CancellationToken, Task(Of String)) =
                                      Async Function(secret As String, ct As CancellationToken) As Task(Of String)
                                          Dim verdict As ExchangePasswordPolicy.Verdict = ExchangePasswordPolicy.Check(secret)
                                          If verdict <> ExchangePasswordPolicy.Verdict.Accepted Then
                                              Return ExchangeText.PolicyReason(verdict)
                                          End If
                                          Using sec As SecureString = ExchangeAccountOps.ToSecure(secret)
                                              Dim r As ServerActionResult = Await ExchangeRemoteAdminSettings.SetPasswordAsync(sec, ct)
                                              s.SetResult(PageId, r)
                                              Return If(r.Ok, Nothing, r.Text)
                                          End Using
                                      End Function
                                  Dim outcome As DialogOutcome = Await c.Session.ShowAsync(HandOverDialogs.AdminPassword(isSignIn:=False, check:=check))
                                  If outcome IsNot Nothing AndAlso outcome.IsAffirmative Then
                                      Await c.Session.RefreshAsync()
                                  End If
                              End Function) With {
            .Glyph = "action.edit",
            .Availability = Function() s.Row("exchange.radmin.password")}
    End Function

    Private Shared Function GeneratePasswordCommand(s As ServerAdminContext) As KitCommand
        Return New KitCommand("exchange.radmin.password.generate.run", Localization.T("Сгенерировать безопасный пароль (20 символов)"),
                              Async Function(c As CommandContext) As Task
                                  Dim g As AccountOpResult = Await ExchangeRemoteAdminSettings.GeneratePasswordAsync(c.Session.Cancel)
                                  s.SetResult(PageId, g.Result)
                                  If g.Result.Ok AndAlso g.Generated IsNot Nothing Then
                                      Dim plain As String = ExchangeAccountOps.ToPlain(g.Generated)
                                      Try
                                          Await c.Session.ShowAsync(HandOverDialogs.Password(
                                              Localization.T("Пароль администратора"),
                                              Function() plain,
                                              generated:=True,
                                              offerOwn:=False,
                                              kept:=False,
                                              subject:=ExchangePasswordSubject.Administrator))
                                      Finally
                                          plain = Nothing
                                          g.Generated.Dispose()
                                      End Try
                                  End If
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Glyph = "action.change-password",
            .Availability = Function() s.Row("exchange.radmin.password.generate")}
    End Function

    ' ---- Group 7.2: browser --------------------------------------------------------------------

    Private Shared Function BrowserGroup(s As ServerAdminContext) As SettingGroup
        Dim browserReason As Func(Of String) = Function() ExchangeRemoteAdminSettings.BrowserOffReason(s.Snapshot?.Report)
        Dim browserReady As Func(Of Boolean) = Function() browserReason().Length = 0
        Dim browserUrl As Func(Of String) = Function() ExchangeRemoteAdminSettings.BrowserUrl(s.Snapshot?.Report)
        Dim browserFp As Func(Of String) = Function() ExchangeRemoteAdminSettings.Fingerprint(s.Snapshot?.Report)

        Return New SettingGroup("browser", Localization.T("Управление в браузере")) With {
            .OpenWhen = Function() As Boolean?
                            Return s.Snapshot?.Report IsNot Nothing AndAlso s.Snapshot.Report.AdminOn
                        End Function,
            .Description = ExchangeAdminText.BrowserTrustNotice(browserFp()),
            .Rows = New SettingBase() {
                New InfoSetting("exchange.radmin.url", Localization.T("Ссылка на страницу администрирования")) With {
                    .IsData = True,
                    .LtrValue = True,
                    .HelpAnchor = "exchange-admin-browser",
                    .Value = Function() If(browserReady(), Localization.LtrValue(browserUrl()), browserReason()),
                    .Availability = Function() s.Row("exchange.radmin.url")},
                New InfoSetting("exchange.radmin.fp", Localization.T("Код проверки сервера")) With {
                    .IsData = True,
                    .LtrValue = True,
                    .HelpAnchor = "exchange-admin-browser",
                    .Value = Function() Localization.LtrValue(browserFp()),
                    .VisibleWhen = Function() browserFp().Length > 0,
                    .Availability = Function() s.Row("exchange.radmin.fp")},
                New ActionSetting("exchange.radmin.open", Localization.T("Открыть в браузере")) With {
                    .EnabledWhen = browserReady,
                    .DisabledReason = browserReason,
                    .Availability = Function() s.Row("exchange.radmin.open"),
                    .Commands = New KitCommand() {
                        New KitCommand("exchange.radmin.open.run", Localization.T("Открыть в браузере"),
                                       Function(c As CommandContext)
                                           OpenBrowserUrl(browserUrl())
                                           Return Task.CompletedTask
                                       End Function) With {
                            .Glyph = "action.browse",
                            .CanRun = Function(c) browserReady(),
                            .DisabledReason = Function(c) browserReason(),
                            .Availability = Function() s.Row("exchange.radmin.open")}}},
                New ActionSetting("exchange.radmin.copy", Localization.T("Копировать ссылку")) With {
                    .EnabledWhen = browserReady,
                    .DisabledReason = browserReason,
                    .Availability = Function() s.Row("exchange.radmin.copy"),
                    .Commands = New KitCommand() {
                        New KitCommand("exchange.radmin.copy.run", Localization.T("Копировать ссылку"),
                                       Function(c As CommandContext)
                                           Dim url As String = browserUrl()
                                           If url.Length > 0 AndAlso SecureClipboard.SetPlainText(url) Then
                                               s.SetResult(BrowserResultKey, New ServerActionResult(Localization.T("Ссылка скопирована в буфер обмена."), True))
                                               c.Session.Notify(Localization.T("Ссылка скопирована в буфер обмена."), Tone.Ok)
                                           Else
                                               s.SetResult(BrowserResultKey, New ServerActionResult(Localization.T("Не удалось скопировать."), False))
                                               c.Session.Notify(Localization.T("Не удалось скопировать."), Tone.Warning)
                                           End If
                                           Return Task.CompletedTask
                                       End Function) With {
                            .Glyph = "action.copy",
                            .CanRun = Function(c) browserReady(),
                            .DisabledReason = Function(c) browserReason(),
                            .Availability = Function() s.Row("exchange.radmin.copy")}}},
                New ActionSetting("exchange.radmin.qr", Localization.T("Показать QR-код")) With {
                    .HelpAnchor = "qr-zoom",
                    .EnabledWhen = browserReady,
                    .DisabledReason = browserReason,
                    .Availability = Function() s.Row("exchange.radmin.qr"),
                    .Commands = New KitCommand() {
                        New KitCommand("exchange.radmin.qr.run", Localization.T("Показать QR-код"),
                                       Async Function(c As CommandContext) As Task
                                           Dim url As String = browserUrl()
                                           If url.Length = 0 Then Return
                                           Await c.Session.ShowAsync(RemoteDialogs.BrowserQr(url, browserFp()))
                                       End Function) With {
                            .Glyph = "action.show-code",
                            .CanRun = Function(c) browserReady(),
                            .DisabledReason = Function(c) browserReason(),
                            .Availability = Function() s.Row("exchange.radmin.qr")}}},
                New InfoSetting("exchange.radmin.browser.result", "") With {
                    .Value = Function() s.LastResult(BrowserResultKey).Text,
                    .Tone = Function() If(s.LastResult(BrowserResultKey).Ok, Tone.Ok, Tone.Danger),
                    .VisibleWhen = Function() s.LastResult(BrowserResultKey).Text <> ""}}}
    End Function

    Private Shared Sub OpenBrowserUrl(url As String)
        If String.IsNullOrEmpty(url) Then Return
        Try
            Process.Start(New ProcessStartInfo(url) With {.UseShellExecute = True})
        Catch ex As Exception
            AppFileLogger.LogException("Exchange admin browser: opening URL", ex)
        End Try
    End Sub
End Class
