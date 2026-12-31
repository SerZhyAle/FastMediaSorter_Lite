Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page `exchange-network` «Сеть и сертификат» (structure/sm-server.md 3). FMSWIN-0393 stage 15-C.</summary>
Friend NotInheritable Class ExchangeNetworkPage
    Private Sub New()
    End Sub

    Friend Const PageId As String = "exchange-network"
    Private Const ServiceResultKey As String = "exchange-network.service"

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode(PageId, Localization.T("Сеть и сертификат"), "system.address-ports") With {
            .IdentityInk = "settingsNavTranslation",
            .Part = "exchange-server",
            .Purpose = Localization.T("Порты, адрес для клиентов, сертификат и служба Windows."),
            .HelpId = "share-settings.exchange",
            .Content = Function() Content(ctx.Server)}
    End Function

    Private Shared Function Content(s As ServerAdminContext) As PageContent
        Return New SettingsPage With {
            .ShowRowCounts = False,
            .Refresh = Function(ct) s.RefreshAsync(ct),
            .RefreshEvery = TimeSpan.FromSeconds(10),
            .Subscribe = Function(onChange) s.Subscribe(onChange),
            .Groups = New SettingGroup() {PortsGroup(s), CertificateGroup(s), ServiceGroup(s)},
            .DraftSets = New DraftSet() {NetworkDraft(s)}}
    End Function

    Private Shared Function NetworkDraft(s As ServerAdminContext) As DraftSet
        Dim pending As Func(Of DraftValues, String) =
            Function(d As DraftValues) As String
                If d IsNot Nothing AndAlso d.IsChanged("exchange.ports.port") Then
                    Dim p As Integer = d.Get(Of Integer)("exchange.ports.port")
                    If s.Network.NeedsPortQuestion(p, s.Model) Then
                        Return ExchangeText.PortQuestion(p, s.Model.Kind = ExchangeRunKind.RunningConsole)
                    End If
                End If
                Return Nothing
            End Function

        Dim apply As Func(Of DraftValues, Task(Of DraftResult)) =
            Async Function(d As DraftValues) As Task(Of DraftResult)
                Dim port As Integer = d.Get(Of Integer)("exchange.ports.port")
                Dim endpoint As String = d.Get(Of String)("exchange.ports.endpoint")
                Dim range As NumberRange = d.Get(Of NumberRange)("exchange.ports.range")
                Dim results As IReadOnlyList(Of ServerActionResult) = Await s.Network.ApplyAsync(
                    port, endpoint, range.Low, range.High, s.Model, CancellationToken.None)
                Dim combinedText As String = String.Join(Environment.NewLine, results.Select(Function(r) r.Text).Where(Function(t) t.Length > 0))
                Dim allOk As Boolean = results.All(Function(r) r.Ok)
                If combinedText.Length > 0 Then s.SetResult(PageId, New ServerActionResult(combinedText, allOk))
                Dim issues As New List(Of RowIssue)()
                For Each r As ServerActionResult In results
                    If Not r.Ok Then issues.Add(New RowIssue(If(r.RowId.Length > 0, r.RowId, Nothing), r.Text))
                Next
                Return If(issues.Count = 0, DraftResult.Applied, DraftResult.Refused(issues))
            End Function

        Return New DraftSet("network", Localization.T("Применить"), apply) With {.PendingText = pending}
    End Function

    ' ---- Group 3.1: ports ----------------------------------------------------------------------

    Private Shared Function PortsGroup(s As ServerAdminContext) As SettingGroup
        Return New SettingGroup("ports", Localization.T("Порты и адрес")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {
                New NumberSetting("exchange.ports.port", Localization.T("Порт")) With {
                    .Minimum = ExchangeSettings.MinPort,
                    .Maximum = ExchangeSettings.MaxPort,
                    .Increment = 1,
                    .DefaultValue = Function() ExchangeSettings.DefaultPort,
                    .Description = ExchangeText.PortNote(),
                    .Key = "Exchange_ListenPort",
                    .Apply = ApplyMode.Draft,
                    .DraftSet = "network",
                    .Read = Function() s.Network.BaselinePort,
                    .Availability = Function() s.Row("exchange.ports.port")},
                New TextSetting("exchange.ports.endpoint", ExchangeAdminText.EndpointLabel()) With {
                    .Description = ExchangeAdminText.EndpointNote(),
                    .LtrValue = True,
                    .Monospace = True,
                    .MaxLength = 253,
                    .DefaultValue = Function() "",
                    .Apply = ApplyMode.Draft,
                    .DraftSet = "network",
                    .Read = Function() s.Network.BaselineEndpoint,
                    .Validate = AddressOf ExchangeNetworkSettings.ValidateEndpoint,
                    .Availability = Function() s.Row("exchange.ports.endpoint")},
                New ActionSetting("exchange.ports.endpoint.suggest", Localization.T("Подставить адрес")) With {
                    .Description = Localization.T("Домашний адрес подходит для устройств в вашей сети Wi-Fi. Внешний адрес нужен для подключения вне дома."),
                    .Availability = Function() s.Row("exchange.ports.endpoint.suggest"),
                    .Commands = New KitCommand() {SuggestHomeEndpointCommand(s), SuggestOutsideEndpointCommand(s)}},
                PortRangeEditor.CreateSetting(s),
                New ActionSetting("exchange.ports.check", ConnectionDiagnosisLocalization.GetUiText("check_visibility", Localization.CurrentCode)) With {
                    .Availability = Function() s.Row("exchange.ports.check"),
                    .Commands = New KitCommand() {CheckVisibilityCommand(s)}},
                New InfoSetting("exchange.ports.check.result", "") With {
                    .Value = Function() If(s.VisibilityResult IsNot Nothing, s.VisibilityResult.Text, ""),
                    .Tone = Function() If(s.VisibilityResult IsNot Nothing AndAlso s.VisibilityResult.Ok, Tone.Ok, Tone.Warning),
                    .VisibleWhen = Function() s.VisibilityResult IsNot Nothing AndAlso s.VisibilityResult.Text.Length > 0},
                New ActionSetting("exchange.ports.diagnose", ConnectionDiagnosisLocalization.DoorButtonText(Localization.CurrentCode)) With {
                    .HelpAnchor = "companion-connection-diagnosis",
                    .Availability = Function() s.Row("exchange.ports.diagnose"),
                    .Commands = New KitCommand() {DiagnoseCommand(s)}},
                New InfoSetting("exchange.ports.result", "") With {
                    .Value = Function() s.LastResult(PageId).Text,
                    .Tone = Function() If(s.LastResult(PageId).Ok, Tone.Ok, Tone.Danger),
                    .VisibleWhen = Function() s.LastResult(PageId).Text <> ""}}}
    End Function

    Private Shared Function SuggestHomeEndpointCommand(s As ServerAdminContext) As KitCommand
        Return New KitCommand("exchange.ports.endpoint.suggest.home", Localization.T("Домашний адрес (Wi-Fi)"),
                              Async Function(c As CommandContext) As Task
                                  Dim suggestion As String = s.SuggestHomeEndpoint(s.Network.BaselinePort)
                                  If String.IsNullOrEmpty(suggestion) Then
                                      c.Session.Notify(ExchangeAdminText.EndpointNote(), Tone.Neutral)
                                      Return
                                  End If
                                  Dim results = Await s.Network.ApplyAsync(
                                      s.Network.BaselinePort, suggestion, s.Network.BaselineRangeLow, s.Network.BaselineRangeHigh,
                                      s.Model, c.Session.Cancel)
                                  If results.Count > 0 Then s.SetResult(PageId, results(0))
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Availability = Function() s.Row("exchange.ports.endpoint.suggest")}
    End Function

    Private Shared Function SuggestOutsideEndpointCommand(s As ServerAdminContext) As KitCommand
        Return New KitCommand("exchange.ports.endpoint.suggest.outside", Localization.T("Внешний адрес (интернет)"),
                              Async Function(c As CommandContext) As Task
                                  Dim suggestion As String = ""
                                  Await c.Session.RunInStatusAsync(Localization.T("Определяю внешний адрес.."),
                                      Async Function(progress, ct)
                                          suggestion = Await s.SuggestOutsideEndpointAsync(s.Network.BaselinePort, ct)
                                      End Function)
                                  If String.IsNullOrEmpty(suggestion) Then
                                      c.Session.Notify(Localization.T("Не удалось узнать внешний адрес. Проверьте интернет или введите адрес вручную."), Tone.Warning)
                                      Return
                                  End If
                                  Dim results = Await s.Network.ApplyAsync(
                                      s.Network.BaselinePort, suggestion, s.Network.BaselineRangeLow, s.Network.BaselineRangeHigh,
                                      s.Model, c.Session.Cancel)
                                  If results.Count > 0 Then s.SetResult(PageId, results(0))
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Availability = Function() s.Row("exchange.ports.endpoint.suggest")}
    End Function

    Private Shared Function CheckVisibilityCommand(s As ServerAdminContext) As KitCommand
        Return New KitCommand("exchange.ports.check.run", ConnectionDiagnosisLocalization.GetUiText("check_visibility", Localization.CurrentCode),
                              Async Function(c As CommandContext) As Task
                                  Dim endpoint As String = If(s.Model.PublicEndpoint, "").Trim()
                                  If endpoint.Length = 0 Then Return
                                  Dim caption As String = ConnectionDiagnosisLocalization.GetUiText("checking", Localization.CurrentCode)
                                  Await c.Session.RunInStatusAsync(caption,
                                      Async Function(progress, ct)
                                          Dim r As ServerActionResult = Await ExchangeVisibilityCheck.RunAsync(endpoint, ct)
                                          s.VisibilityResult = r
                                      End Function)
                              End Function) With {
            .CanRun = Function(c) Not String.IsNullOrWhiteSpace(s.Model.PublicEndpoint),
            .DisabledReason = Function(c) ExchangeServerPageState.ReasonText(5),
            .Availability = Function() s.Row("exchange.ports.check")}
    End Function

    Private Shared Function DiagnoseCommand(s As ServerAdminContext) As KitCommand
        Return New KitCommand("exchange.ports.diagnose.run", ConnectionDiagnosisLocalization.DoorButtonText(Localization.CurrentCode),
                              Async Function(c As CommandContext) As Task
                                  If s.ShowDiagnosis Is Nothing Then Return
                                  Dim endpoint As String = If(s.Model.PublicEndpoint, "").Trim()
                                  If endpoint.Length = 0 Then Return
                                  Await s.ShowDiagnosis.Invoke(c.Session.OwnerHandle, ExchangeVisibilityCheck.DiagnosisContext(endpoint))
                              End Function) With {
            .CanRun = Function(c) s.ShowDiagnosis IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(s.Model.PublicEndpoint),
            .DisabledReason = Function(c) ExchangeServerPageState.ReasonText(5),
            .Availability = Function() s.Row("exchange.ports.diagnose")}
    End Function

    ' ---- Group 3.2: certificate ----------------------------------------------------------------

    Private Shared Function CertificateGroup(s As ServerAdminContext) As SettingGroup
        Return New SettingGroup("certificate", Localization.T("Сертификат")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {
                New InfoSetting("exchange.cert.fingerprint", ExchangeText.FingerprintLabel()) With {
                    .IsData = True,
                    .LtrValue = True,
                    .Description = ExchangeText.FingerprintNote(),
                    .Value = Function() If(s.Model.ShowFingerprint, Localization.LtrValue(s.Model.Fingerprint), ExchangeServerPageState.ReasonText(6)),
                    .Availability = Function() s.Row("exchange.cert.fingerprint")},
                New ActionSetting("exchange.cert.renew", Localization.T("Продлить сертификат с тем же ключом")) With {
                    .Description = ExchangeAdminText.CertificateRenewalNote() & " " & ExchangeAdminText.RenewBrowserNote(),
                    .Availability = Function() s.Row("exchange.cert.renew"),
                    .Commands = New KitCommand() {RenewCertCommand(s)}},
                New ActionSetting("exchange.cert.import", ExchangeAdminText.ImportCertificateButton()) With {
                    .Availability = Function() s.Row("exchange.cert.import"),
                    .Commands = New KitCommand() {ImportCertCommand(s)}},
                New ActionSetting("exchange.cert.replace", ExchangeAdminText.ReplaceCertificateButton()) With {
                    .Availability = Function() s.Row("exchange.cert.replace"),
                    .Commands = New KitCommand() {ReplaceCertCommand(s)}},
                New InfoSetting("exchange.cert.service-note", "") With {
                    .Value = Function() ExchangeServerPageState.ReasonText(4),
                    .Tone = Function() Tone.Info,
                    .VisibleWhen = Function() s.IsShown("exchange.cert.service-note")}}}
    End Function

    Private Shared Function RenewCertCommand(s As ServerAdminContext) As KitCommand
        Return New KitCommand("exchange.cert.renew.run", Localization.T("Продлить сертификат с тем же ключом"),
                              Async Function(c As CommandContext)
                                  Dim r As ServerActionResult = Await ExchangeCertificateService.RenewAsync(c.Session.Cancel)
                                  s.SetResult(PageId, r)
                                  Await c.Session.RefreshAsync()
                              End Function) With {.Availability = Function() s.Row("exchange.cert.renew")}
    End Function

    Private Shared Function ImportCertCommand(s As ServerAdminContext) As KitCommand
        Return New KitCommand("exchange.cert.import.run", ExchangeAdminText.ImportCertificateButton(),
                              Async Function(c As CommandContext) As Task
                                  Dim picked = ExchangeCertificateService.PickImportFiles(c.Session.OwnerHandle)
                                  If String.IsNullOrEmpty(picked.Certificate) OrElse String.IsNullOrEmpty(picked.Key) Then Return
                                  Dim q As New QuestionDialog("exchange.cert.import.confirm",
                                                              ExchangeAdminText.ImportCertificateButton(),
                                                              ExchangeAdminText.ImportCertificateQuestion()) With {
                                      .Severity = Tone.Warning,
                                      .Answers = New DialogAnswer() {
                                          New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                                          New DialogAnswer("import", Localization.T("Заменить"), AnswerRole.Destructive)}}
                                  Dim o As DialogOutcome = Await c.Session.ShowAsync(q)
                                  If Not o.IsAffirmative Then Return
                                  Dim r As ServerActionResult = Await ExchangeCertificateService.ImportAsync(picked.Certificate, picked.Key, c.Session.Cancel)
                                  s.SetResult(PageId, r)
                                  Await c.Session.RefreshAsync()
                              End Function) With {.Availability = Function() s.Row("exchange.cert.import")}
    End Function

    Private Shared Function ReplaceCertCommand(s As ServerAdminContext) As KitCommand
        Return New KitCommand("exchange.cert.replace.run", ExchangeAdminText.ReplaceCertificateButton(),
                              Async Function(c As CommandContext) As Task
                                  Dim r As ServerActionResult = Await ExchangeCertificateService.ReplaceAsync(c.Session.Cancel)
                                  s.SetResult(PageId, r)
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Rank = CommandRank.Destructive,
            .Availability = Function() s.Row("exchange.cert.replace"),
            .Confirm = Function(c) New QuestionDialog("exchange.cert.replace.confirm",
                                                      ExchangeAdminText.ReplaceCertificateButton(),
                                                      ExchangeAdminText.ReplaceCertificateQuestion()) With {
                .Severity = Tone.Warning,
                .Answers = New DialogAnswer() {
                    New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                    New DialogAnswer("replace", Localization.T("Заменить"), AnswerRole.Destructive)}}}
    End Function

    ' ---- Group 3.3: service --------------------------------------------------------------------

    Private Shared Function ServiceGroup(s As ServerAdminContext) As SettingGroup
        Dim fwPresent As Func(Of Boolean) = Function() ExchangeServiceController.FirewallRulePresent(s.Snapshot)
        Dim svcState As Func(Of ServiceControl.ServiceState) = Function() s.Snapshot.ServiceState
        Dim anyElevatedEnabled As Func(Of Boolean) =
            Function() As Boolean
                If s.Row("exchange.service.fw").State = PartState.Ready AndAlso s.Snapshot.CanChangeFirewall Then Return True
                If s.Model.ShowServiceRows AndAlso (s.Model.ShowServiceStart OrElse s.Model.ShowServiceStop OrElse s.Model.ShowRegisterService OrElse s.Model.ShowRemoveService) Then Return True
                Return False
            End Function

        Return New SettingGroup("service", Localization.T("Служба и брандмауэр")) With {
            .OpenWhen = Function() As Boolean?
                            Return Not (Not s.Snapshot.ServiceExists AndAlso fwPresent())
                        End Function,
            .Rows = New SettingBase() {
                New StateSetting("exchange.service.fw.state", "") With {
                    .Text = Function() ExchangeText.FirewallState(s.Snapshot.Firewall),
                    .Tone = Function() If(fwPresent(), Tone.Ok, If(s.Snapshot.Firewall = ExchangeFirewall.RuleState.None, Tone.Warning, Tone.Neutral))},
                New ActionSetting("exchange.service.fw", "") With {
                    .Description = ExchangeText.FirewallNote(),
                    .Availability = Function() s.Row("exchange.service.fw"),
                    .Commands = New KitCommand() {
                        New KitCommand("exchange.service.fw.enable", ExchangeText.FirewallEnableButton(),
                                       Async Function(c)
                                           Dim r = Await ExchangeServiceController.FirewallEnableAsync()
                                           s.SetResult(ServiceResultKey, r)
                                           Await c.Session.RefreshAsync()
                                       End Function) With {
                            .Elevated = True,
                            .CanRun = Function(c) s.Model.ShowFirewallEnable,
                            .DisabledReason = Function(c) Localization.T("Правило уже есть."),
                            .Availability = Function() s.Row("exchange.service.fw")},
                        New KitCommand("exchange.service.fw.remove", ExchangeText.FirewallRemoveButton(),
                                       Async Function(c)
                                           Dim r = Await ExchangeServiceController.FirewallRemoveAsync()
                                           s.SetResult(ServiceResultKey, r)
                                           Await c.Session.RefreshAsync()
                                       End Function) With {
                            .Elevated = True,
                            .Rank = CommandRank.Destructive,
                            .CanRun = Function(c) s.Model.ShowFirewallRemove,
                            .DisabledReason = Function(c) Localization.T("Правила нет."),
                            .Availability = Function() s.Row("exchange.service.fw"),
                            .Confirm = Function(c) New QuestionDialog("exchange.service.fw.remove.confirm",
                                                                      ExchangeText.FirewallRemoveButton(),
                                                                      ExchangeText.FirewallRemoveQuestion()) With {
                                .Severity = Tone.Warning,
                                .Answers = New DialogAnswer() {
                                    New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                                    New DialogAnswer("remove", Localization.T("Удалить"), AnswerRole.Destructive)}}}}},
                New StateSetting("exchange.service.state", "") With {
                    .Text = Function() s.Model.SummaryText() & Environment.NewLine & ExchangeText.ServiceNote(s.Snapshot.ServiceExists),
                    .Tone = Function() If(svcState() = ServiceControl.ServiceState.Running, Tone.Ok, Tone.Neutral),
                    .VisibleWhen = Function() s.Model.ShowServiceRows},
                New ActionSetting("exchange.service.control", "") With {
                    .VisibleWhen = Function() s.Model.ShowServiceRows,
                    .Commands = New KitCommand() {
                        New KitCommand("exchange.service.start", Localization.T("Запустить службу"),
                                       Async Function(c)
                                           Dim r = Await ExchangeServiceController.ServiceStartAsync()
                                           s.SetResult(ServiceResultKey, r)
                                           Await c.Session.RefreshAsync()
                                       End Function) With {
                            .Elevated = True,
                            .CanRun = Function(c) s.Model.ShowServiceStart,
                            .DisabledReason = Function(c) Localization.T("Служба в таком состоянии: это действие сейчас невозможно.")},
                        New KitCommand("exchange.service.stop", Localization.T("Остановить службу"),
                                       Async Function(c)
                                           Dim r = Await ExchangeServiceController.ServiceStopAsync()
                                           s.SetResult(ServiceResultKey, r)
                                           Await c.Session.RefreshAsync()
                                       End Function) With {
                            .Elevated = True,
                            .CanRun = Function(c) s.Model.ShowServiceStop,
                            .DisabledReason = Function(c) Localization.T("Служба в таком состоянии: это действие сейчас невозможно."),
                            .Confirm = Function(c) New QuestionDialog("exchange.service.stop.confirm",
                                                                      Localization.T("Остановить службу"),
                                                                      ExchangeText.ServiceNote(True)) With {
                                .Severity = Tone.Warning,
                                .Answers = New DialogAnswer() {
                                    New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                                    New DialogAnswer("stop", Localization.T("Остановить службу"), AnswerRole.Destructive)}}},
                        New KitCommand("exchange.service.register", ExchangeText.RegisterButton(),
                                       Async Function(c)
                                           Dim r = Await ExchangeServiceController.RegisterAsync()
                                           s.SetResult(ServiceResultKey, r)
                                           Await c.Session.RefreshAsync()
                                       End Function) With {
                            .Elevated = True,
                            .CanRun = Function(c) s.Model.ShowRegisterService,
                            .DisabledReason = Function(c) Localization.T("Служба в таком состоянии: это действие сейчас невозможно."),
                            .Confirm = Function(c) New QuestionDialog("exchange.service.register.confirm",
                                                                      ExchangeText.RegisterButton(),
                                                                      ExchangeText.RegisterQuestion()) With {
                                .Severity = Tone.Info,
                                .Answers = New DialogAnswer() {
                                    New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                                    New DialogAnswer("register", ExchangeText.RegisterButton(), AnswerRole.Affirmative)}}},
                        New KitCommand("exchange.service.remove", ExchangeText.RemoveServiceButton(),
                                       Async Function(c)
                                           Dim r = Await ExchangeServiceController.RemoveAsync()
                                           s.SetResult(ServiceResultKey, r)
                                           Await c.Session.RefreshAsync()
                                       End Function) With {
                            .Elevated = True,
                            .Rank = CommandRank.Destructive,
                            .CanRun = Function(c) s.Model.ShowRemoveService,
                            .DisabledReason = Function(c) Localization.T("Служба в таком состоянии: это действие сейчас невозможно."),
                            .Confirm = Function(c) New QuestionDialog("exchange.service.remove.confirm",
                                                                      ExchangeText.RemoveServiceButton(),
                                                                      ExchangeText.RemoveServiceQuestion()) With {
                                .Severity = Tone.Warning,
                                .Answers = New DialogAnswer() {
                                    New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                                    New DialogAnswer("remove", Localization.T("Удалить"), AnswerRole.Destructive)}}}}},
                New ActionSetting("exchange.service.trust", ShareText.TrustLinkText()) With {
                    .VisibleWhen = anyElevatedEnabled,
                    .Commands = New KitCommand() {
                        New KitCommand("exchange.service.trust.run", Localization.T("Открыть"),
                                       Function(c)
                                           Process.Start(New ProcessStartInfo(ShareText.TrustPageUrl()) With {.UseShellExecute = True})
                                           Return Task.CompletedTask
                                       End Function) With {.Glyph = "nav.open-external"}}},
                New BoolSetting("exchange.service.keeppw", ExchangeAdminText.KeepPasswordsCheckbox()) With {
                    .Description = ExchangeAdminText.KeepPasswordsNote(),
                    .DefaultValue = Function() False,
                    .Read = Function() s.Settings.KeepAccountPasswords,
                    .Write = Sub(v) s.SetKeepPasswords(v)},
                New ActionSetting("exchange.service.log.open", Localization.T("Открыть журнал сервера в редакторе")) With {
                    .EnabledWhen = Function() s.CanOpenManagementLog(),
                    .Commands = New KitCommand() {
                        New KitCommand("exchange.service.log.open.run", Localization.T("Открыть журнал сервера в редакторе"),
                                       Function(c)
                                           Try
                                               ManagementLogAccess.OpenServerLog(ExchangeProcess.DataDir(), False)
                                           Catch ex As Exception
                                               AppFileLogger.LogException("Exchange: open server log", ex)
                                               c.Session.Notify(ExchangeAdminText.Failure(ExchangeAdminCodes.Internal), Tone.Warning)
                                           End Try
                                           Return Task.CompletedTask
                                       End Function) With {.Glyph = "action.edit"}}},
                New ActionSetting("exchange.service.log.folder", Localization.T("Папка журналов сервера..")) With {
                    .Commands = New KitCommand() {
                        New KitCommand("exchange.service.log.folder.run", Localization.T("Папка журналов сервера.."),
                                       Function(c)
                                           Try
                                               ManagementLogAccess.OpenServerLog(ExchangeProcess.DataDir(), True)
                                           Catch ex As Exception
                                               AppFileLogger.LogException("Exchange: open server log folder", ex)
                                               c.Session.Notify(ExchangeAdminText.Failure(ExchangeAdminCodes.Internal), Tone.Warning)
                                           End Try
                                           Return Task.CompletedTask
                                       End Function) With {.Glyph = "content.folder"}}},
                New InfoSetting("exchange.service.result", "") With {
                    .Value = Function() s.LastResult(ServiceResultKey).Text,
                    .Tone = Function() If(s.LastResult(ServiceResultKey).Ok, Tone.Ok, Tone.Danger),
                    .VisibleWhen = Function() s.LastResult(ServiceResultKey).Text <> ""}}}
    End Function
End Class
