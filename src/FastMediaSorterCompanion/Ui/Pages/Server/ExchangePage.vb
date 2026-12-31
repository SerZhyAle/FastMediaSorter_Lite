Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Diagnostics
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page `exchange` «Сервер» (structure/sm-server.md 2). FMSWIN-0393 stage 15-B.</summary>
Friend NotInheritable Class ExchangePage
    Private Sub New()
    End Sub

    Friend Const PageId As String = "exchange"

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode(PageId, Localization.T("Сервер"), "source.exchange-server") With {
            .IdentityInk = "settingsNavTranslation",
            .Part = "exchange-server",
            .Purpose = Localization.T("Работает ли сервер и как его держать запущенным."),
            .HelpId = "share-settings.exchange",
            .Content = Function() Content(ctx.Server)}
    End Function

    Private Shared Function Content(s As ServerAdminContext) As PageContent
        Return New SettingsPage With {
            .ShowRowCounts = False,
            .Refresh = Function(ct) s.RefreshAsync(ct),
            .RefreshEvery = TimeSpan.FromSeconds(10),
            .Subscribe = Function(onChange) s.Subscribe(onChange),
            .Commands = New KitCommand() {RunCommand(s)},
            .Groups = New SettingGroup() {ServerGroup(s)},
            .DraftSets = New DraftSet() {HostDraft(s)}}
    End Function

    Private Shared Function RunCommand(s As ServerAdminContext) As KitCommand
        Return New KitCommand("exchange.run", ExchangeText.StartButton(),
                              Async Function(c As CommandContext)
                                  Dim running As Boolean = (s.Model.Kind = ExchangeRunKind.RunningConsole)
                                  Dim r As ServerActionResult = If(running,
                                      Await s.Run.StopAsync(c.Session.Cancel),
                                      Await s.Run.StartAsync(s.Model.ShownPort(), c.Session.Cancel))
                                  s.SetResult(PageId, r)
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Rank = CommandRank.Primary,
            .Glyph = "action.run",
            .LiveCaption = Function() If(s.Model.Kind = ExchangeRunKind.RunningConsole, ExchangeText.StopButton(), ExchangeText.StartButton()),
            .Availability = Function() s.Row("exchange.run")}
    End Function

    Private Shared Function ServerGroup(s As ServerAdminContext) As SettingGroup
        Return New SettingGroup("server", Localization.T("Состояние и работа")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {
                New StateSetting("exchange.server.state", "") With {
                    .Text = Function() s.Model.SummaryText(),
                    .Tone = Function() StateTone(s.Model.Kind),
                    .Description = ExchangeText.Intro()},
                New InfoSetting("exchange.server.reach", "") With {
                    .Value = Function() ExchangeText.ReachabilityNote(),
                    .VisibleWhen = Function() s.IsShown("exchange.server.reach")},
                New InfoSetting("exchange.server.wins", "") With {
                    .Value = Function() ExchangeServerPageState.ReasonText(1),
                    .Tone = Function() Tone.Info,
                    .VisibleWhen = Function() s.IsShown("exchange.server.wins")},
                New ActionSetting("exchange.server.portal", Localization.T("Как устроен сервер обмена (портал)")) With {
                    .Commands = New KitCommand() {OpenUrlCommand("exchange.server.portal.run", ShareLinks.ExchangePortalUrl("exchange-server"))}},
                New ActionSetting("exchange.server.setup", Localization.T("Первоначальная настройка сервера")) With {
                    .Description = Localization.T("Создаст первую учётную запись и подключит к ней этот ПК."),
                    .HelpAnchor = "exchange-server-wizard",
                    .VisibleWhen = Function() s.IsShown("exchange.server.setup"),
                    .Availability = Function() s.Row("exchange.server.setup"),
                    .Commands = New KitCommand() {SetupCommand(s)}},
                New BoolSetting("exchange.server.keep", ExchangeText.KeepRunningCheckbox()) With {
                    .Description = Localization.T("После закрытия менеджера сервер обмена продолжит работать. Выключите, чтобы останавливать его при выходе."),
                    .Key = "Exchange_KeepRunningOnExit",
                    .Read = Function() s.Settings.KeepRunningOnExit,
                    .Write = Sub(v)
                                 s.Settings.KeepRunningOnExit = v
                                 s.SaveSettingsIfLive()
                             End Sub,
                    .DefaultValue = Function() False,
                    .Availability = Function() s.Row("exchange.server.keep")},
                New BoolSetting("exchange.server.awake", Localization.T("Не давать ПК уснуть, пока сервер работает")) With {
                    .Description = Localization.T("Экран может выключаться. Настройки питания не меняются. Изменения применяются при следующем запуске сервера."),
                    .Apply = ApplyMode.Draft,
                    .DraftSet = "host",
                    .Read = Function() s.Host.BaselineAwake,
                    .Availability = Function() s.Row("exchange.server.awake")},
                New NumberSetting("exchange.server.logdays", Localization.T("Хранить журналы, дней")) With {
                    .Minimum = 1,
                    .Maximum = 36500,
                    .Increment = 1,
                    .DefaultValue = Function() 31,
                    .Description = ExchangeHostSettings.RetentionNote(s.Host.BaselineDays),
                    .Apply = ApplyMode.Draft,
                    .DraftSet = "host",
                    .Read = Function() If(s.PendingLogDaysOverride.HasValue, s.PendingLogDaysOverride.Value, s.Host.BaselineDays),
                    .Availability = Function() s.Row("exchange.server.logdays")},
                New NumberSetting("exchange.server.maxacc", Localization.T("Наибольшее число учётных записей")) With {
                    .Minimum = 1,
                    .Maximum = 1000,
                    .Increment = 1,
                    .DefaultValue = Function() 10,
                    .Description = Localization.T("Предел регистраций на сервере. Оператор добавляет учётные записи без предела."),
                    .Apply = ApplyMode.Draft,
                    .DraftSet = "host",
                    .Read = Function() s.Host.BaselineMaxAccounts,
                    .Availability = Function() s.Row("exchange.server.maxacc")},
                New ActionSetting("exchange.server.connstring", Localization.T("Строка подключения")) With {
                    .HelpAnchor = "exchange-connection-string",
                    .VisibleWhen = Function() s.IsShown("exchange.server.connstring"),
                    .Availability = Function() s.Row("exchange.server.connstring"),
                    .Commands = New KitCommand() {ConnectionStringCommand(s)}},
                New ActionSetting("exchange.server.addresource", Localization.T("Ресурс для публикации")) With {
                    .VisibleWhen = Function() ExchangeFirstRunModel.GateOpen(),
                    .Commands = New KitCommand() {AddResourceCommand(s)}},
                New ActionSetting("exchange.server.welcome", Localization.T("Первоначальная настройка сервера")) With {
                    .VisibleWhen = Function() ExchangeFirstRunModel.GateOpen() AndAlso Not s.IsShown("exchange.server.setup"),
                    .Commands = New KitCommand() {WelcomeCommand(s)}},
                New InfoSetting("exchange.server.result", "") With {
                    .Value = Function() s.LastResult(PageId).Text,
                    .Tone = Function() If(s.LastResult(PageId).Ok, Tone.Ok, Tone.Danger),
                    .VisibleWhen = Function() s.LastResult(PageId).Text <> ""}}}
    End Function

    Private Shared Function HostDraft(s As ServerAdminContext) As DraftSet
        Return New DraftSet("host", Localization.T("Применить настройки сервера"),
                            Async Function(d As DraftValues) As Task(Of DraftResult)
                                Dim r As ServerActionResult = Await s.Host.ApplyAsync(
                                    d.Get(Of Boolean)("exchange.server.awake"),
                                    d.Get(Of Integer)("exchange.server.logdays"),
                                    d.Get(Of Integer)("exchange.server.maxacc"),
                                    CancellationToken.None)
                                s.SetResult(PageId, r)
                                Return If(r.Ok, DraftResult.Applied, DraftResult.Refused(r.Text, Nothing))
                            End Function)
    End Function

    Private Shared Function StateTone(kind As ExchangeRunKind) As Tone
        Select Case kind
            Case ExchangeRunKind.RunningConsole, ExchangeRunKind.ServiceRunning : Return Tone.Ok
            Case ExchangeRunKind.Unreadable : Return Tone.Danger
            Case Else : Return Tone.Neutral
        End Select
    End Function

    Private Shared Function SetupCommand(s As ServerAdminContext) As KitCommand
        Return New KitCommand("exchange.server.setup.run", Localization.T("Настроить сервер.."),
                              Async Function(c As CommandContext)
                                  Dim r As ExchangeWizardResult = ServerSetupDialogs.Current.ShowSetup(
                                      c.Session.OwnerHandle, Nothing, Nothing, False, True)
                                  If r IsNot Nothing Then r.Wipe()
                                  Await c.Session.RefreshAsync()
                              End Function)
    End Function

    Private Shared Function ConnectionStringCommand(s As ServerAdminContext) As KitCommand
        Return New KitCommand("exchange.server.connstring.run", ExchangeConnectionStringText.GetButton(),
                              Function(c As CommandContext)
                                  ServerSetupDialogs.Current.ShowConnectionString(c.Session.OwnerHandle,
                                      Function(name, login) ExchangeProcess.ConnectionString(name, login),
                                      Function(text) ExchangeProcess.BrowserSignInUrl(s.Snapshot.Report, text))
                                  Return Task.CompletedTask
                              End Function) With {.Glyph = "action.export"}
    End Function

    Private Shared Function AddResourceCommand(s As ServerAdminContext) As KitCommand
        Return New KitCommand("exchange.server.addresource.run", Localization.T("Добавить.."),
                              Async Function(c As CommandContext) As Task
                                  c.Session.CloseWindow(Nothing)
                                  If s.AddResource IsNot Nothing Then Await s.AddResource.Invoke()
                              End Function) With {.Glyph = "action.add", .CanRun = Function(c) s.AddResource IsNot Nothing}
    End Function

    Private Shared Function WelcomeCommand(s As ServerAdminContext) As KitCommand
        Return New KitCommand("exchange.server.welcome.run", Localization.T("Открыть мастер"),
                              Async Function(c As CommandContext) As Task
                                  c.Session.CloseWindow(Nothing)
                                  If s.ReplayWelcome IsNot Nothing Then Await s.ReplayWelcome.Invoke()
                              End Function) With {.Glyph = "app.tour", .CanRun = Function(c) s.ReplayWelcome IsNot Nothing}
    End Function

    Private Shared Function OpenUrlCommand(id As String, url As String) As KitCommand
        Return New KitCommand(id, Localization.T("Открыть"),
                              Function(c As CommandContext)
                                  Process.Start(New ProcessStartInfo(url) With {.UseShellExecute = True})
                                  Return Task.CompletedTask
                              End Function) With {.Glyph = "nav.open-external"}
    End Function
End Class
