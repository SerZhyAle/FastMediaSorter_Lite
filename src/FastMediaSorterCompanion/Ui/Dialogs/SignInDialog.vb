Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>D5 dlg-signin (ticket FMSWIN-0402, part 13-E1; structure/sm-account.md 7.1): sign in with a password, register
''' with the invitation a connection string carries, or pair with the code of another device. AccountSignInFlow holds every
''' decision; the order of Save is the guard: no secret leaves the draft before the certificate is vouched for.</summary>
Friend NotInheritable Class SignInDialog

    Friend Const ModePassword As String = AccountSignInFlow.ModePassword
    Friend Const ModeCode As String = AccountSignInFlow.ModeCode
    Friend Const ModeInvitationWord As String = AccountSignInFlow.ModeInvitationWord

    Private Sub New()
    End Sub

    ''' <summary>The one opener: the page commands acc-signin and acc-publish, and the page doors acc-scan, acc-paste and
    ''' acc-open-file (K-12, K-16), which pass the text they read as presetString. Without an agent nothing opens (the
    ''' command refuses with no dialog, as the account page always did).</summary>
    Friend Shared Async Function OpenAsync(session As IPageSession, ctx As ManagerPageContext,
                                           presetServer As String, presetLogin As String, publishNow As Boolean,
                                           Optional presetString As String = Nothing) As Task
        If session Is Nothing OrElse ctx Is Nothing Then Return
        Dim agent As ExchangeDeviceAgent = ctx.AgentOrCreate()
        If agent Is Nothing Then Return
        Dim flow As New AccountSignInFlow(agent, agent.GetStatus())
        ctx.LastSignIn = flow                                            ' acc-diagnose reads LastDiagnosisMessage
        Try
            Await session.ShowAsync(Create(flow, presetServer, presetLogin, publishNow, presetString))
        Finally
            flow.Wipe()                                                  ' the invitation code does not outlive the dialog
        End Try
        Await AskFirstSignInIfDueAsync(session, agent)
        Await session.RefreshAsync()
    End Function

    ''' <summary>FMSWIN-0726 (REMOTE-CONTROL 0.15 rule 8): asks the first-sign-in opt-in once after sign-in completes.</summary>
    Friend Shared Async Function AskFirstSignInIfDueAsync(session As IPageSession, agent As ExchangeDeviceAgent) As Task
        If session Is Nothing OrElse agent Is Nothing Then Return
        If Not agent.GetStatus().Configured Then Return
        Dim folder As String = agent.CommandFolder()
        If String.IsNullOrEmpty(folder) Then Return
        Dim store As New ExternalControlOnboardingFile(folder)
        If Not ExternalControlFirstSignIn.ShouldAskFirstSignIn(store, ExchangeCommandSwitches.ShareManager.IsOn) Then Return
        Dim outcome As DialogOutcome = Await session.ShowAsync(ExternalControlDialogs.FirstSignInQuestion())
        Dim accepted As Boolean = outcome IsNot Nothing AndAlso String.Equals(outcome.AnswerId, "yes", StringComparison.Ordinal)
        Dim candidates As IReadOnlyList(Of RemoteControlCandidate) = agent.CommandControllerCandidates()
        Dim controllers As New List(Of ExternalControlController)(candidates.Count)
        For Each d As RemoteControlCandidate In candidates
            controllers.Add(New ExternalControlController(d.DeviceId, d.KeyId, d.DeviceName, d.IsOnline, d.LastSeen, d.Program, declaresCommand:=d.DeclaresCommand))
        Next
        ExternalControlFirstSignIn.ApplyFirstSignInAnswer(
            accepted,
            ExchangeCommandSwitches.ShareManager,
            AddressOf agent.UpdateCommandSettings,
            ExchangeDeviceAgent.CommandEntryId,
            controllers,
            store)
    End Function

    ''' <summary>The dialog over a flow; Friend so AccountDialogScenes builds it over a scripted flow. deviceName Nothing is
    ''' this machine's name (a scene passes its own, so no capture carries a real machine name).</summary>
    Friend Shared Function Create(flow As AccountSignInFlow, presetServer As String, presetLogin As String,
                                  publishNow As Boolean, presetString As String,
                                  Optional deviceName As String = Nothing) As EditorDialog
        If flow Is Nothing Then Throw New ArgumentNullException(NameOf(flow))
        Dim d As New DraftValues()
        Dim seedText As String = If(presetString, "")
        Dim seed As ExchangeConnectInput = ExchangeConnectInput.Classify(seedText)
        Dim initialServer As String = If(seed.IsUsable, flow.ServerFor(presetServer, seed), If(presetServer, "").Trim())
        ' The first Observe only records what the draft starts with; reading the string after it keeps the pin it names.
        flow.Observe(initialServer, seedText)
        Dim current As ExchangeConnectInput = flow.ReadString(seedText)
        flow.SeedLoginHint(presetLogin)
        Dim initialLogin As String = If(seed.IsUsable, flow.LoginFor(presetLogin, seed), If(presetLogin, "").Trim())
        Dim held As ExchangeDeviceStatus = flow.HeldStatus()
        Dim isSameHeld As Boolean = held IsNot Nothing AndAlso held.Configured AndAlso Not flow.ReplacesHeld(initialServer, initialLogin)
        Dim fallbackName As String = If(isSameHeld AndAlso Not String.IsNullOrWhiteSpace(held.DeviceName),
                                        held.DeviceName,
                                        ExchangeDeviceAgent.DefaultDeviceName(Environment.MachineName))
        Dim initialName As String = If(deviceName, fallbackName)
        Dim lastText As String = seedText
        Dim lastTrust As Boolean = False

        ' K-16: a string read after the dialog opened cannot fill a row, so it supplies only what a row leaves empty.
        Dim server As Func(Of String) = Function() flow.ServerFor(If(d.IsChanged("si-server"), d.Get(Of String)("si-server"), initialServer), current)
        Dim login As Func(Of String) =
            Function()
                Dim typed As String = If(If(d.IsChanged("si-login"), d.Get(Of String)("si-login"), initialLogin), "").Trim()
                Return If(typed.Length > 0, typed, flow.LoginFor("", current).Trim())
            End Function
        Dim probed As Func(Of Boolean) = Function() flow.Probe IsNot Nothing
        Dim codeMode As Func(Of Boolean) =
            Function() Not flow.Register AndAlso String.Equals(d.Get(Of String)("si-mode"), ModeCode, StringComparison.Ordinal)
        Dim sharedWordMode As Func(Of Boolean) =
            Function() Not flow.Register AndAlso String.Equals(d.Get(Of String)("si-mode"), ModeInvitationWord, StringComparison.Ordinal)
        Dim isRegistering As Func(Of Boolean) =
            Function() flow.Register OrElse sharedWordMode()
        Dim replaces As Func(Of Boolean) = Function() flow.ReplacesHeld(server(), login())
        Dim stringRead As Func(Of Boolean) = Function() current IsNot Nothing AndAlso current.IsUsable

        AddHandler d.Changed,
            Sub(sender As Object, e As EventArgs)
                Dim text As String = If(d.Get(Of String)("si-string"), "")
                flow.Observe(d.Get(Of String)("si-server"), text)        ' a new server or string is a new trust decision
                If Not String.Equals(text, lastText, StringComparison.Ordinal) Then
                    lastText = text
                    current = flow.ReadString(text)                      ' a new hand-off: its pin, invitation and hints
                End If
                Dim ticked As Boolean = d.Get(Of Boolean)("si-trust")
                If ticked <> lastTrust Then                              ' K-16: only a change of the box vouches
                    lastTrust = ticked
                    flow.TrustTicked(ticked)
                End If
            End Sub

        Dim connection As New SettingGroup("si-connection", Localization.T("Сервер")) With {
            .InitiallyOpen = True, .Collapsible = False,
            .Rows = New SettingBase() {
                New TextSetting("si-string", Localization.T("Строка подключения (необязательно)")) With {
                    .Description = Localization.T("Строка заполняет адрес и логин и ничего не отправляет."),
                    .Read = Function() seedText,
                    .LtrValue = True, .Monospace = True, .Lines = 1,
                    .Validate = Function(t) StringRefusal(t)},
                New InfoSetting("si-string-read", Localization.T("Из строки")) With {
                    .Value = Function() If(stringRead(), ExchangeJoinText.StringRead(Localization.LtrValue(current.Value.Endpoint)), ""),
                    .VisibleWhen = stringRead},
                New TextSetting("si-server", Localization.T("Адрес сервера")) With {
                    .Read = Function() initialServer,
                    .LtrValue = True}}}

        Dim cert As New SettingGroup("si-cert", Localization.T("Проверка сервера")) With {
            .InitiallyOpen = True, .Collapsible = False,
            .VisibleWhen = probed,
            .Rows = New SettingBase() {
                New InfoSetting("si-cert-note", Localization.T("Проверка")) With {
                    .Value = Function() CertNote(flow)},
                New BoolSetting("si-trust", Localization.T("Доверять этому серверу")) With {
                    .Description = Localization.T("Этот сервер ещё не подтверждён. Отметьте этот пункт, только если доверяете серверу."),
                    .Read = Function() False,
                    .VisibleWhen = Function() flow.NeedsTrust()}}}

        Dim certDetails As New SettingGroup("si-cert-details", Localization.T("Подробности")) With {
            .InitiallyOpen = False, .Collapsible = True,
            .VisibleWhen = probed,
            .Rows = New SettingBase() {
                New InfoSetting("si-fingerprint", Localization.T("Код проверки сервера")) With {
                    .Value = Function() FingerprintOf(flow), .IsData = True}}}

        Dim who As New SettingGroup("si-who", Localization.T("Учётная запись")) With {
            .InitiallyOpen = True, .Collapsible = False,
            .Rows = New SettingBase() {
                New TextSetting("si-login", Localization.T("Логин")) With {
                    .Read = Function() initialLogin},
                New ChoiceSetting("si-mode", Localization.T("Как войти")) With {
                    .Style = ChoiceStyle.Radio,
                    .Read = Function() ModePassword,
                    .Choices = Function() New ChoiceItem() {
                        New ChoiceItem(ModePassword, Localization.T("Войти с паролем")),
                        New ChoiceItem(ModeCode, Localization.T("Войти по коду другого устройства")),
                        New ChoiceItem(ModeInvitationWord, Localization.T("Мне дали слово-приглашение"))},
                    .VisibleWhen = Function() Not flow.Register},
                New SecretSetting("si-password", Localization.T("Пароль")) With {
                    .HasValue = Function() False,
                    .VisibleWhen = Function() Not isRegistering() AndAlso Not codeMode()},
                New SecretSetting("si-pairing-code", Localization.T("Код сопряжения")) With {
                    .Description = Localization.T("Код показан на другом устройстве, где вы уже вошли: кнопка «Добавить устройство»."),
                    .HasValue = Function() False,
                    .VisibleWhen = codeMode},
                New SecretSetting("si-invitation-word", Localization.T("Слово-приглашение")) With {
                    .Description = Localization.T("Введите слово-приглашение, которое вам дали. Оно не показывается на экране и нигде не сохраняется."),
                    .HasValue = Function() False,
                    .VisibleWhen = sharedWordMode},
                New SecretSetting("si-new-password", Localization.T("Пароль учётной записи")) With {
                    .Description = ExchangeJoinText.PolicyLongForm(),
                    .HasValue = Function() False,
                    .Validate = Function(p) PolicyRefusal(p),
                    .VisibleWhen = isRegistering},
                New SecretSetting("si-new-password-repeat", Localization.T("Пароль ещё раз")) With {
                    .HasValue = Function() False,
                    .VisibleWhen = isRegistering},
                New InfoSetting("si-register-note", Localization.T("Регистрация")) With {
                    .Value = Function() If(flow.Register,
                                           Localization.T("Строка содержит приглашение: будет создана новая учётная запись с этим логином и паролем."),
                                           Localization.T("По слову-приглашению будет создана новая учётная запись с этим логином и паролем.")),
                    .VisibleWhen = isRegistering},
                New TextSetting("si-device-name", Localization.T("Имя этого устройства")) With {
                    .Description = Localization.T("Так это устройство называется в списке устройств учётной записи."),
                    .Read = Function() initialName, .MaxLength = 64},
                New InfoSetting("si-replace-note", Localization.T("Уже подключено")) With {
                    .Value = Function() If(replaces(), flow.ReplaceNote(server(), login()), ""),
                    .Tone = Function() Tone.Warning,
                    .VisibleWhen = replaces}}}

        Dim options As New SettingGroup("si-options", Localization.T("После входа")) With {
            .InitiallyOpen = True, .Collapsible = False,
            .Rows = New SettingBase() {
                New BoolSetting("si-publish", ExchangeJoinText.PublishCheckbox()) With {
                    .Description = ExchangePublishText.PublishNote(), .Read = Function() publishNow},
                New BoolSetting("si-autostart", Localization.TF("Запускать {0} при входе в Windows", ProductNames.ShareManagerForLabel)) With {
                    .Description = Localization.T("Без этого другие устройства не смогут отправить сюда трансляцию, пока менеджер не запущен."),
                    .Read = Function() False}}}

        Return New EditorDialog("dlg-signin", Localization.T("Вход в учётную запись обмена"),
                                New SettingGroup() {connection, cert, certDetails, who, options},
                                Function(v, ct) SaveAsync(flow, v, server(), login(), codeMode(), sharedWordMode(), replaces(), ct)) With {
            .Width = DialogWidth.Medium,
            .HelpSurface = "exchange-account",
            .SaveCaption = Localization.T("Войти"),
            .SaveCaptionFor = Function(v) If(flow.Register OrElse String.Equals(v.Get(Of String)("si-mode"), ModeInvitationWord, StringComparison.Ordinal),
                                             Localization.T("Создать учётную запись"),
                                             Localization.T("Войти")),
            .Draft = d,
            .InitialFocus = If(seed.IsUsable OrElse initialServer.Length > 0, "si-login", "si-string"),
            .SaveIsDestructive = Function(v) replaces(),
            .Commands = New EditorCommand() {
                New EditorCommand("si-check", Localization.T("Проверить сервер"),
                                  Function(s) CheckAsync(flow, server(), s)) With {
                    .Glyph = "action.verify",
                    .DisabledReason = Function(v) If(server().Length = 0, Localization.T("Укажите адрес сервера."), Nothing)}},
            .Validate = Function(v) ValidateDraft(flow, v, server(), login(), current, codeMode(), sharedWordMode())}
    End Function

    ''' <summary>si-check: the first contact alone, nothing is sent. A kept probe is drawn again without a second contact.</summary>
    Private Shared Async Function CheckAsync(flow As AccountSignInFlow, server As String, s As IEditorSession) As Task
        Dim refusal As String
        Try
            refusal = Await flow.ProbeAsync(server, s.Cancel)
        Catch ex As OperationCanceledException
            Return
        End Try
        If refusal IsNot Nothing Then
            s.Notify(refusal, Tone.Warning)
        Else
            s.Reveal("si-cert")
        End If
    End Function

    ''' <summary>7.1 Validate, synchronous and without a window: the address, the string and the box naming one server, the login,
    ''' the secret typed (K-17: no required secret row), the certificate vouched for.</summary>
    Private Shared Function ValidateDraft(flow As AccountSignInFlow, v As DraftValues, server As String, login As String,
                                          input As ExchangeConnectInput, codeMode As Boolean, sharedWordMode As Boolean) As DraftResult
        Dim address As ExchangeServerAddress = Nothing
        If Not ExchangeServerAddress.TryParse(server, address) Then
            Return DraftResult.Refused(Localization.T("Проверьте адрес сервера, логин и пароль или код."), "si-server")
        End If
        ' K-16: the string cannot replace a server the box already holds; its pin and invitation belong to its own server.
        If input IsNot Nothing AndAlso input.IsUsable AndAlso Not SameServer(address, input.Value.Endpoint) Then
            Return DraftResult.Refused(
                Localization.TF("Строка подключения ведёт на сервер {0}, а в поле адреса указан другой. Исправьте адрес или очистите одно из полей.",
                                Localization.LtrValue(input.Value.Endpoint)), "si-server")
        End If
        If login.Length = 0 Then
            Return DraftResult.Refused(Localization.T("Проверьте адрес сервера, логин и пароль или код."), "si-login")
        End If
        Dim isSharedWord As Boolean = Not flow.Register AndAlso sharedWordMode
        Dim isRegistering As Boolean = flow.Register OrElse isSharedWord
        If isSharedWord AndAlso Not v.IsChanged("si-invitation-word") Then
            Return DraftResult.Refused(Localization.T("Введите слово-приглашение."), "si-invitation-word")
        End If
        Dim secretRow As String = SecretRowOf(flow, codeMode, isSharedWord)
        If Not v.IsChanged(secretRow) Then
            Return DraftResult.Refused(Localization.T("Проверьте адрес сервера, логин и пароль или код."), secretRow)
        End If
        If isRegistering AndAlso Not v.IsChanged("si-new-password-repeat") Then
            Return DraftResult.Refused(Localization.T("Пароли в двух полях не совпали."), "si-new-password-repeat")
        End If
        If flow.NeedsTrust() AndAlso Not flow.Trusted Then
            Return DraftResult.Refused(Localization.T("Сервер не подтверждён. Отметьте согласие на доверие серверу и повторите вход."), "si-trust")
        End If
        Return DraftResult.Applied
    End Function

    ''' <summary>7.1 Save, steps 1-5 in order; the order is the guard.</summary>
    Private Shared Async Function SaveAsync(flow As AccountSignInFlow, v As DraftValues, server As String, login As String,
                                            codeMode As Boolean, sharedWordMode As Boolean, replaceHeld As Boolean,
                                            ct As CancellationToken) As Task(Of DraftResult)
        If flow.Probe Is Nothing Then                                    ' step 1: probe, send nothing
            Dim refusal As String = Await flow.ProbeAsync(server, ct)
            If refusal IsNot Nothing Then Return DraftResult.Refused(refusal, "si-server")
            If flow.NeedsTrust() Then                                    ' the kit draws si-cert for this refusal
                Return DraftResult.Refused(Localization.T("Подтвердите сервер и повторите вход."), "si-trust")
            End If
        End If
        If Not flow.Trusted Then
            Return DraftResult.Refused(Localization.T("Сервер не подтверждён. Отметьте согласие на доверие серверу и повторите вход."), "si-trust")
        End If
        Dim isSharedWord As Boolean = Not flow.Register AndAlso sharedWordMode
        Dim isRegistering As Boolean = flow.Register OrElse isSharedWord
        Dim secretRow As String = SecretRowOf(flow, codeMode, isSharedWord)
        Dim secret As SecureString = v.TakeSecret(secretRow)             ' step 2: only now (K-17: refused when empty)
        If secret Is Nothing OrElse secret.Length = 0 Then
            If secret IsNot Nothing Then secret.Dispose()
            Return DraftResult.Refused(Localization.T("Проверьте адрес сервера, логин и пароль или код."), secretRow)
        End If
        Dim invitationWord As SecureString = Nothing
        If isSharedWord Then
            invitationWord = v.TakeSecret("si-invitation-word")
            If invitationWord Is Nothing OrElse invitationWord.Length = 0 Then
                secret.Dispose()
                If invitationWord IsNot Nothing Then invitationWord.Dispose()
                Return DraftResult.Refused(Localization.T("Введите слово-приглашение."), "si-invitation-word")
            End If
        End If
        If isRegistering Then
            Using repeat As SecureString = v.TakeSecret("si-new-password-repeat")
                If Not SameSecret(secret, repeat) Then
                    secret.Dispose()
                    If invitationWord IsNot Nothing Then invitationWord.Dispose()
                    Return DraftResult.Refused(Localization.T("Пароли в двух полях не совпали."), "si-new-password-repeat")
                End If
            End Using
            Dim plainCheck As String = New System.Net.NetworkCredential(String.Empty, secret).Password
            Dim policyError As String = Nothing
            Try
                policyError = PolicyRefusal(plainCheck)
            Finally
                plainCheck = String.Empty
            End Try
            If policyError IsNot Nothing Then
                secret.Dispose()
                If invitationWord IsNot Nothing Then invitationWord.Dispose()
                Return DraftResult.Refused(policyError, secretRow)
            End If
        End If
        Dim deviceName As String = If(v.Get(Of String)("si-device-name"), "").Trim()
        Dim modeValue As String = If(isSharedWord, ModeInvitationWord, If(codeMode, ModeCode, ModePassword))
        Dim outcome As AccountSignInFlow.Outcome = Await flow.SignInAsync(      ' steps 3-5; the flow disposes the secrets
            server, login, modeValue, secret,
            deviceName, v.Get(Of Boolean)("si-publish"), v.Get(Of Boolean)("si-autostart"),
            replaceHeld, ct, invitationWord)
        If outcome.Succeeded Then Return DraftResult.Applied
        Return DraftResult.Refused(outcome.Refusal, RowOf(outcome.At, secretRow))
    End Function

    Private Shared Function SecretRowOf(flow As AccountSignInFlow, codeMode As Boolean, sharedWordMode As Boolean) As String
        Return If(flow.Register OrElse sharedWordMode, "si-new-password", If(codeMode, "si-pairing-code", "si-password"))
    End Function

    Private Shared Function RowOf(at As AccountSignInFlow.Field, secretRow As String) As String
        Select Case at
            Case AccountSignInFlow.Field.ConnectionString : Return "si-string"
            Case AccountSignInFlow.Field.Server : Return "si-server"
            Case AccountSignInFlow.Field.Trust : Return "si-trust"
            Case AccountSignInFlow.Field.Secret : Return secretRow
            Case AccountSignInFlow.Field.InvitationWord : Return "si-invitation-word"
            Case Else : Return Nothing
        End Select
    End Function

    ''' <summary>Host (case-insensitive) and port of the box against the string's endpoint.</summary>
    Private Shared Function SameServer(address As ExchangeServerAddress, endpoint As String) As Boolean
        Dim other As ExchangeServerAddress = Nothing
        If address Is Nothing OrElse Not ExchangeServerAddress.TryParse(endpoint, other) Then Return False
        Return address.Port = other.Port AndAlso String.Equals(address.Host, other.Host, StringComparison.OrdinalIgnoreCase)
    End Function

    Private Shared Function FingerprintOf(flow As AccountSignInFlow) As String
        Dim probe As ExchangeCertificateInfo = flow.Probe
        Return If(probe Is Nothing, "", Localization.LtrValue(probe.Fingerprint))
    End Function

    Private Shared Function CertNote(flow As AccountSignInFlow) As String
        Dim probe As ExchangeCertificateInfo = flow.Probe
        If probe Is Nothing Then Return ""
        If probe.PlatformValid Then Return Localization.T("Сервер подтверждён автоматически, дополнительная проверка не нужна.")
        If flow.PinnedFromString.Length > 0 Then Return ExchangeJoinText.PinNote()
        Return Localization.T("Продолжайте, только если доверяете этому серверу. Код проверки можно посмотреть в «Подробностях».")
    End Function

    Private Shared Function StringRefusal(text As String) As String
        Dim i As ExchangeConnectInput = ExchangeConnectInput.Classify(text)
        Return If(i.Kind = ExchangeConnectInputKind.Refused, ExchangeJoinText.InputRefusal(i.Reason, i.Looks), Nothing)
    End Function

    ''' <summary>The policy row of a new account password; Friend: the password change (13-E2) uses the same row.</summary>
    Friend Shared Function PolicyRefusal(password As String) As String
        Dim verdict As ExchangePasswordPolicy.Verdict = ExchangePasswordPolicy.Check(password)
        Return If(verdict = ExchangePasswordPolicy.Verdict.Accepted, Nothing, ExchangeJoinText.PolicyFailure(verdict))
    End Function

    ''' <summary>Ordinal comparison of two typed secrets. A String made from a SecureString cannot be overwritten in .NET: the plain
    ''' copies are dropped before return, as the sign-in request does.</summary>
    Friend Shared Function SameSecret(a As SecureString, b As SecureString) As Boolean
        If a Is Nothing OrElse b Is Nothing Then Return False
        Dim x As String = New System.Net.NetworkCredential(String.Empty, a).Password
        Dim y As String = New System.Net.NetworkCredential(String.Empty, b).Password
        Try
            Return String.Equals(x, y, StringComparison.Ordinal)
        Finally
            x = String.Empty
            y = String.Empty
        End Try
    End Function

End Class
