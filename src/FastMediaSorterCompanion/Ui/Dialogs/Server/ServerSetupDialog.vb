Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>D7 «Мой сервер на этом ПК» (structure/sm-server.md 9.1). FMSWIN-0393 stage 15-G1.
''' The run happens in the Leave of step "account" (Validate then Leave with the frame busy); the result is read
''' by the caller through Holder after the dialog closes. No password is drawn here and no dialog opens from here.</summary>
Friend NotInheritable Class ServerSetupDialog
    Private Sub New()
    End Sub

    Friend Const DialogId As String = "exchange.setup"

    ''' <summary>What the run produced; Nothing until Next of step 1 ran it. The caller wipes it.</summary>
    Friend NotInheritable Class Holder
        Friend Property Result As ExchangeWizardResult
        Friend Property Kept As Boolean
        Friend Property OpenAddressSettings As Boolean = True
    End Class

    Friend Shared Function Build(ports As IExchangeWizardPorts, defaultLogin As String, firstRun As Boolean,
                                 enrollThisPc As Boolean, run As Holder,
                                 Optional makeConnString As Func(Of ExchangeProcess.ConnectionStringResult) = Nothing) As WizardDialog
        If run Is Nothing Then Throw New ArgumentNullException(NameOf(run))
        Dim effectivePorts As IExchangeWizardPorts = If(ports, New ExchangeWizardPorts())
        Dim connProvider As Func(Of ExchangeProcess.ConnectionStringResult) = If(makeConnString, Function() ExchangeProcess.ConnectionString("", ""))
        Dim draft As New DraftValues()
        Dim initialLogin As String = If(String.IsNullOrEmpty(defaultLogin),
                                        ExchangeLoginRules.SuggestFrom(Environment.UserName), defaultLogin)

        Dim accountStep As New WizardStep("account", Localization.T("Учётная запись"), New SettingGroup() {
            New SettingGroup("setup.account", Localization.T("Учётная запись")) With {
                .Collapsible = False,
                .Rows = New SettingBase() {
                    New TextSetting("setup.login", Localization.T("Логин вашей учётной записи")) With {
                        .Read = Function() initialLogin,
                        .MaxLength = 64,
                        .LtrValue = True,
                        .Description = ExchangeAdminText.LoginHint(),
                        .EnabledWhen = Function() Not firstRun,
                        .Validate = Function(v) If(ExchangeLoginRules.Check(v) = ExchangeLoginRules.Verdict.Accepted,
                                                   Nothing, ExchangeAdminText.LoginHint())},
                    New InfoSetting("setup.statement", ExchangeAdminText.StatementTitle()) With {
                        .Value = Function() String.Join(Environment.NewLine & Environment.NewLine, ExchangeStatement.Paragraphs()),
                        .Description = ExchangeAdminText.StatementBeforeFirst()}}}}) With {
            .Purpose = ExchangeAdminText.WizardIntro(),
            .Leave = Async Function(d, ct)
                         ' Going Back and Next again never creates a second account.
                         If run.Result IsNot Nothing AndAlso run.Result.AccountCreated Then Return DraftResult.Applied
                         Dim login As String = d.Get(Of String)("setup.login")
                         If String.IsNullOrEmpty(login) Then login = initialLogin
                         Dim outcome As ExchangeWizardResult
                         Try
                             outcome = Await ExchangeServerWizard.RunAsync(login, effectivePorts, Nothing, ct,
                                                                           allowManagedService:=firstRun, enrollThisPc:=enrollThisPc)
                         Catch ex As OperationCanceledException
                             Throw
                         Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is IO.IOException
                             If firstRun Then
                                 AppFileLogger.WriteLine("Exchange first run: account engine failed")
                             Else
                                 AppFileLogger.LogException("Exchange wizard", ex)
                             End If
                             outcome = New ExchangeWizardResult With {.Outcome = ExchangeWizardOutcome.AccountFailed}
                         End Try
                         run.Result = outcome
                         If outcome.Outcome = ExchangeWizardOutcome.Done OrElse
                            outcome.Outcome = ExchangeWizardOutcome.DoneNoAgent OrElse outcome.AccountCreated Then
                             run.Kept = Not firstRun AndAlso outcome.Password <> "" AndAlso KeepIfChosen(outcome.Login, outcome.Password)
                             Return DraftResult.Applied
                         End If
                         Return DraftResult.Refused(ExchangeAdminText.WizardOutcome(outcome, enrollThisPc), "setup.login")
                     End Function}

        Dim startStep As New WizardStep("start", Localization.T("Запуск сервера"), New SettingGroup() {
            New SettingGroup("setup.start", Localization.T("Запуск сервера")) With {
                .Collapsible = False,
                .Rows = New SettingBase() {
                    New InfoSetting("setup.outcome", "") With {
                        .Value = Function() If(run.Result Is Nothing, "", ExchangeAdminText.WizardOutcome(run.Result, enrollThisPc))}}}})

        Dim resultStep As New WizardStep("result", Localization.T("Результат"), New SettingGroup() {
            New SettingGroup("setup.facts", Localization.T("Результат")) With {
                .Collapsible = False,
                .Rows = New SettingBase() {
                    New InfoSetting("setup.fact.thispc", Localization.T("Адрес для этого ПК")) With {
                        .Value = Function() If(run.Result Is Nothing, "", Localization.LtrValue(run.Result.LocalAddress)),
                        .IsData = True},
                    New InfoSetting("setup.fact.others", Localization.T("Адрес для других устройств")) With {
                        .Value = Function() If(run.Result IsNot Nothing AndAlso run.Result.PublicEndpoint <> "",
                                               Localization.LtrValue(run.Result.PublicEndpoint), ExchangeAdminText.FactOthersUnset()),
                        .IsData = True},
                    New BoolSetting("setup.fact.open-network", Localization.T("Открыть выбор адреса после закрытия мастера")) With {
                        .Description = Localization.T("Откроет страницу «Сеть и сертификат», где можно подставить домашний адрес (Wi-Fi) или внешний адрес (интернет) и проверить доступ снаружи."),
                        .DefaultValue = Function() True,
                        .Read = Function() run.OpenAddressSettings,
                        .Write = Sub(v) run.OpenAddressSettings = v,
                        .VisibleWhen = Function() Not firstRun AndAlso run.Result IsNot Nothing AndAlso run.Result.AccountCreated AndAlso String.IsNullOrEmpty(run.Result.PublicEndpoint)},
                    New InfoSetting("setup.fact.login", Localization.T("Логин")) With {
                        .Value = Function() If(run.Result Is Nothing, "", Localization.LtrValue(run.Result.Login)),
                        .IsData = True},
                    New InfoSetting("setup.fact.password", Localization.T("Пароль")) With {
                        .Value = Function() Localization.T("Пароль не показывается. Он откроется для копирования, когда вы закроете мастер.")},
                    New InfoSetting("setup.fact.fingerprint", Localization.T("Отпечаток сертификата")) With {
                        .Value = Function() If(run.Result Is Nothing, "", Localization.LtrValue(run.Result.Fingerprint)),
                        .IsData = True,
                        .Description = ExchangeAdminText.FactFingerprintHint(),
                        .VisibleWhen = Function() run.Result IsNot Nothing AndAlso run.Result.Fingerprint <> ""},
                    New InfoSetting("setup.fact.connstring", Localization.T("Строка подключения")) With {
                        .IsData = True,
                        .Compute = Function(ct)
                                       If firstRun OrElse run.Result Is Nothing OrElse Not run.Result.AccountCreated Then
                                           Return Task.FromResult("")
                                       End If
                                       Return Task.Run(Function()
                                                           Dim made As ExchangeProcess.ConnectionStringResult = connProvider()
                                                           Return If(made IsNot Nothing AndAlso made.Outcome = ExchangeProcess.ConnectionStringOutcome.Made,
                                                                     Localization.LtrValue(made.Text), "")
                                                       End Function, ct)
                                   End Function}}}})

        Return New WizardDialog(DialogId, ExchangeAdminText.WizardTitle(), New WizardStep() {accountStep, startStep, resultStep},
                                Function(d, ct)
                                    If d IsNot Nothing AndAlso d.IsChanged("setup.fact.open-network") Then
                                        run.OpenAddressSettings = d.Get(Of Boolean)("setup.fact.open-network")
                                    End If
                                    Return Task.FromResult(DraftResult.Applied)
                                End Function) With {
            .Draft = draft,
            .FinishCaption = Localization.T("Закрыть"),
            .HelpSurface = "exchange-server-settings",
            .HelpAnchor = "exchange-server-wizard",
            .Width = DialogWidth.Wide}
    End Function

    Private Shared Function KeepIfChosen(login As String, password As String) As Boolean
        Dim settings As New ExchangeSettings()
        settings.Load()
        If Not settings.KeepAccountPasswords Then Return False
        Dim kept As Boolean = ExchangeAccountPasswordStore.CreateDefault().Save(login, password)
        If Not kept Then AppFileLogger.WriteLine("Exchange admin: the account credential could not be kept")
        Return kept
    End Function
End Class
