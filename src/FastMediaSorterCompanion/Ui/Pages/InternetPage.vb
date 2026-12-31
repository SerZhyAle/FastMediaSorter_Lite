Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>W1 «Доступ из интернета» (structure/sm-folders.md section 3).</summary>
Friend NotInheritable Class InternetPage

    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode("internet", Localization.T("Доступ из интернета"), "system.internet") With {
            .IdentityInk = "settingsNavResources",
            .Purpose = Localization.T("Виден ли общий доступ снаружи вашей сети и что сделать, чтобы телефон подключался из любой сети."),
            .Part = "sharing",
            .HelpId = "share-main.internet",
            .Keywords = New String() {Localization.T("интернет"), Localization.T("роутер"), Localization.T("проброс порта"),
                                      "UPnP", "CGNAT", Localization.T("брандмауэр"), Localization.T("проверка")},
            .Availability = Function() If(Not ctx.ServerFeaturesOn, Availability.Absent,
                                          If(ctx.WorkerAvailable, Availability.Ready,
                                             Availability.Broken(ShareText.ServerEnableUnavailable(), Nothing))),
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ManagerPageContext) As SettingsPage
        Dim m As InternetAccessModel = ctx.Internet
        Dim probe As InternetProbe = ctx.Probe
        Dim test As New KitCommand("internet.test", Localization.T("Проверить доступ снаружи"),
            Async Function(c)
                Await probe.RunAsync(m.AddressText(), m.ExternalPort, c.Session.Cancel)
                If Not probe.Last.HasValue Then c.Session.Notify(Localization.T("Не удалось выполнить проверку."), Tone.Danger)
                Await c.Session.RefreshAsync()
            End Function) With {
            .Glyph = "action.test-connection", .Rank = CommandRank.Primary,
            .CanRun = Function(c) ctx.ServerRuns AndAlso m.HasOutsideAddress AndAlso Not probe.IsBusy,
            .DisabledReason = Function(c) If(m.HasOutsideAddress, Nothing, Localization.T("Адрес из интернета ещё не определён."))}

        Dim repair As New KitCommand("internet.state.firewall.repair", Localization.T("Разрешить доступ.."),
            Async Function(c)
                Await c.Session.RunAsync(RepairJob(ctx))
                Await c.Session.RefreshAsync()
            End Function) With {
            .Elevated = True,
            .Availability = Function() If(m.Verdict = PortVerdict.Blocked, Availability.Ready, Availability.Absent),
            .Confirm = Function(c) RepairQuestion(ctx, m.ListenPort)}

        Dim state As New SettingGroup("state", Localization.T("Состояние")) With {
            .InitiallyOpen = True,
            .Commands = New KitCommand() {test},
            .Rows = New SettingBase() {
                New StateSetting("internet.state.summary", Localization.T("Доступ с телефона")) With {
                    .HelpAnchor = "internet-access",
                    .Text = Function() m.SummaryText(),
                    .Tone = Function() ToneOf(m.SummaryTone()),
                    .Description = m.NextStepText()},
                New InfoSetting("internet.state.address", Localization.T("Адрес из интернета")) With {
                    .HelpAnchor = "internet-access",
                    .Description = Localization.T("Этот адрес телефон использует вне вашей сети Wi-Fi. Он уже есть в QR-коде и файле .fmscfg."),
                    .Value = Function() m.AddressText(), .IsData = True,
                    .Command = New KitCommand("internet.state.address.copy", Localization.T("Копировать"),
                        Function(c)
                            If ctx.CopyPlain(m.AddressText()) Then
                                c.Session.Notify(Localization.T("Скопировано в буфер."), Tone.Ok)
                            Else
                                c.Session.Notify(Localization.T("Не удалось скопировать в буфер обмена"), Tone.Danger)
                            End If
                            Return Task.CompletedTask
                        End Function) With {.Glyph = "action.copy", .CanRun = Function(c) m.HasOutsideAddress}},
                New InfoSetting("internet.state.port", Localization.T("Порт и способ проброса")) With {
                    .HelpAnchor = "internet-access",
                    .Description = Localization.T("Порт, который телефон использует снаружи. «Автоматически» значит, что роутер открыл его по запросу программы; точный результат подтверждает только проверка снаружи."),
                    .Value = Function() m.PortText()},
                New StateSetting("internet.state.firewall", Localization.T("Брандмауэр Windows")) With {
                    .Description = Localization.T("Правило брандмауэра для прямых подключений к серверу. Если порт закрыт, устройства в этой сети не подключатся напрямую; устройства учётной записи всё равно подключаются через сервер обмена."),
                    .Text = Function() m.FirewallText(),
                    .Tone = Function() If(m.Verdict = PortVerdict.Blocked, Tone.Danger,
                                          If(m.Verdict = PortVerdict.Open, Tone.Ok, Tone.Neutral)),
                    .Command = repair},
                New StateSetting("internet.state.probe", Localization.T("Последняя проверка")) With {
                    .HelpAnchor = "share-access-test",
                    .Text = Function() probe.ResultLine(),
                    .Tone = Function() ToneOf(If(probe.Last.HasValue, InternetProbe.VerdictTone(probe.Last.Value), "Neutral")),
                    .Busy = Function() probe.IsBusy,
                    .Description = probe.DetailText()}}}

        Dim router As New SettingGroup("router", Localization.T("Настройка роутера")) With {
            .InitiallyOpen = Not m.WorksBothWays,
            .Rows = New SettingBase() {
                New InfoSetting("internet.router.model", Localization.T("Роутер")) With {
                    .HelpAnchor = "internet-access",
                    .Description = Localization.T("Страница настроек вашего роутера. Там задаётся проброс порта."),
                    .Value = Function() If(String.IsNullOrEmpty(m.RouterModel), Localization.T("не определён"), m.RouterModel),
                    .Command = New KitCommand("internet.router.model.open", Localization.T("Открыть настройки роутера"),
                        Function(c)
                            NetworkInfo.OpenInBrowser("http://" & m.RouterAddress)
                            Return Task.CompletedTask
                        End Function) With {
                        .Glyph = "nav.open-external",
                        .CanRun = Function(c) Not String.IsNullOrEmpty(m.RouterAddress)}},
                New InfoSetting("internet.router.steps", Localization.T("Что сделать на роутере")) With {
                    .HelpAnchor = "internet-access",
                    .Value = Function() m.RouterSteps(), .IsData = False,
                    .Command = New KitCommand("internet.router.steps.copy", Localization.T("Копировать"),
                        Function(c)
                            If ctx.CopyPlain(m.RouterSteps()) Then
                                c.Session.Notify(Localization.T("Скопировано в буфер."), Tone.Ok)
                            Else
                                c.Session.Notify(Localization.T("Не удалось скопировать в буфер обмена"), Tone.Danger)
                            End If
                            Return Task.CompletedTask
                        End Function) With {.Glyph = "action.copy"}},
                New InfoSetting("internet.router.security", Localization.T("О безопасности")) With {
                    .HelpAnchor = "internet-access",
                    .Value = Function() ShareText.SecurityText()},
                WebLink("internet.router.guide", Localization.T("Подробная инструкция"),
                        Localization.T("Открыть подробную инструкцию (HTML, с вашими значениями и моделью роутера).."),
                        Localization.T("Страница с вашими значениями и моделью роутера - откроется в браузере."),
                        Function() ctx.OpenRouterGuide()),
                WebLink("internet.router.portal", Localization.T("Портал"),
                        Localization.T("Доступ из дома и из других сетей (портал)"),
                        Localization.T("Описание доступа из дома и из других сетей на сайте."),
                        Function() ctx.OpenAccessPortal())}}

        Return New SettingsPage With {
            .ShowRowCounts = False,
            .Refresh = Function(ct) ctx.RefreshInternetAsync(ct),
            .Subscribe = Function(changed) ctx.OnFoldersChanged(changed),
            .Groups = New SettingGroup() {state, router}}
    End Function

    Private Shared Function WebLink(id As String, caption As String, commandCaption As String, description As String,
                                    open As Func(Of Boolean)) As ActionSetting
        Return New ActionSetting(id, caption) With {
            .HelpAnchor = "internet-access",
            .Description = description,
            .Commands = New KitCommand() {
                New KitCommand(id & ".open", commandCaption,
                    Function(c)
                        If Not open() Then c.Session.Notify(Localization.T("Не удалось открыть инструкцию."), Tone.Danger)
                        Return Task.CompletedTask
                    End Function) With {.Glyph = "nav.open-external"}}}
    End Function

    ''' <summary>D1 5.6 row 3. Friend: FolderDialogScenes builds it for the probe (M23).
    ''' Cancel is declared before Affirmative for M21 AnswerRules.Order; Affirmative stays default (R-20).</summary>
    Friend Shared Function RepairQuestion(ctx As ManagerPageContext, port As Integer) As QuestionDialog
        Dim q = ctx.Firewall.Question(port)
        Return New QuestionDialog("firewall-repair", q.Title, q.Prompt) With {
            .Severity = Tone.Neutral,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel),
                New DialogAnswer("repair", q.Affirmative, AnswerRole.Affirmative) With {.IsDefault = True, .Elevated = True}}}
    End Function

    ''' <summary>D2 5.7.2. Its own id: a D2 never shares the id of its D1 question (M1).
    ''' <paramref name="attempt"/> stands in for the elevated step in probe scenes.</summary>
    Friend Shared Function RepairJob(ctx As ManagerPageContext,
                                     Optional attempt As Func(Of Task(Of FirewallRepairOutcome)) = Nothing) As ProgressDialog
        Dim run As Func(Of Task(Of FirewallRepairOutcome)) =
            If(attempt, Function() Task.Run(Function() ctx.Firewall.Run()))
        Return New ProgressDialog("firewall-repair-run", Localization.T("Открыть порт в брандмауэре"),
            Async Function(sink, ct)
                sink.Report(Nothing, Nothing)
                Return RepairJobOf(Await run())
            End Function) With {.CanCancel = False, .CloseWhenDone = True}
    End Function

    ''' <summary>The job result of a repair. Friend: the failed preview of the dialog states it without a job.</summary>
    Friend Shared Function RepairJobOf(r As FirewallRepairOutcome) As JobResult
        Select Case r.Kind
            Case FirewallRepairKind.Done, FirewallRepairKind.Declined : Return JobResult.Done("")
            Case Else : Return JobResult.Failed(r.Text)
        End Select
    End Function

    Private Shared Function ToneOf(name As String) As Tone
        Select Case name
            Case "Success" : Return Tone.Ok
            Case "Warning" : Return Tone.Warning
            Case "Danger" : Return Tone.Danger
            Case Else : Return Tone.Neutral
        End Select
    End Function

End Class
