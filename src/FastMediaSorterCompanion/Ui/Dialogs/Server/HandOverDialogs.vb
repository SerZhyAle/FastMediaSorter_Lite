Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks
Imports Fms.UiKit.Model

''' <summary>Hand-over and administrator-password frames of W3 (structure/sm-server.md 9.7, 9.8, 9.9).
''' FMSWIN-0393 stages 15-G1 and 15-G2.
''' The password hand-over is a D5 with a masked note and a copy command, NOT a D8: a D8 draws its value
''' readable on screen, and W3 never shows a password in clear (S-1).</summary>
Friend NotInheritable Class HandOverDialogs
    Private Sub New()
    End Sub

    Friend Const PasswordId As String = "exchange.password.handover"
    Friend Const ConnectionStringId As String = "exchange.connstring"
    Friend Const ConnectionStringQrId As String = "exchange.connstring.qr"
    Friend Const AdminPasswordId As String = "exchange.admin.password"

    Friend Const OwnPasswordAnswer As String = "own"

    ''' <summary>9.8: generated = True for a password just made (wizard, add, reset, shared invitation); False for a kept
    ''' password read back on request. offerOwn = True adds «Задать свой пароль..»: pressing it closes the frame and the
    ''' caller reopens the editor with preferTyped.</summary>
    Friend Shared Function Password(login As String, passwordProvider As Func(Of String), generated As Boolean,
                                    Optional offerOwn As Boolean = False, Optional kept As Boolean = False,
                                    Optional subject As ExchangePasswordSubject = ExchangePasswordSubject.Account) As EditorDialog
        Dim title As String = If(generated, ExchangeText.GenerateTitle(subject),
                                 If(String.IsNullOrEmpty(login), Localization.T("Пароль учётной записи"), ExchangeAdminText.KeptTitle(login)))
        Dim showOnce As Boolean = generated AndAlso Not kept
        Dim desc As String = If(showOnce,
                                Localization.T("Пароль показывается один раз: после закрытия этого окна его не получить."),
                                If(kept, ExchangeAdminText.KeptIntro(), Nothing))
        Dim rows As New SettingGroup("handover.password", Localization.T("Пароль")) With {
            .Collapsible = False,
            .Rows = New SettingBase() {
                New InfoSetting("handover.login", Localization.T("Логин")) With {
                    .Value = Function() Localization.LtrValue(If(login, "")),
                    .IsData = True,
                    .VisibleWhen = Function() Not String.IsNullOrEmpty(login)},
                New InfoSetting("handover.password.state", Localization.T("Пароль")) With {
                    .Value = Function() Localization.T("Пароль не показывается. Скопируйте его кнопкой «Скопировать пароль» и сохраните в надёжном месте."),
                    .Tone = Function() If(showOnce, Tone.Warning, Tone.Neutral),
                    .Description = desc}}}

        Dim dialog As New EditorDialog(PasswordId, title, New SettingGroup() {rows},
                                       Function(d, ct) Task.FromResult(DraftResult.Applied)) With {
            .Commands = New EditorCommand() {
                New EditorCommand("handover.copy", ExchangeText.CopyPasswordButton(),
                                  Function(e As IEditorSession)
                                      Dim secret As String = If(passwordProvider IsNot Nothing, passwordProvider(), "")
                                      If SecureClipboard.SetSecret(secret) Then
                                          e.Notify(ExchangeText.PasswordCopied(), Tone.Ok)
                                      Else
                                          e.Notify(ExchangeText.CopyFailed(), Tone.Warning)
                                      End If
                                      Return Task.CompletedTask
                                  End Function) With {.Glyph = "action.copy"}},
            .HelpSurface = "exchange-server-settings",
            .HelpAnchor = "exchange-account-admin",
            .Width = DialogWidth.Medium}

        If offerOwn Then
            dialog.Answers = New DialogAnswer() {
                New DialogAnswer(OwnPasswordAnswer, ExchangeAdminText.OwnPasswordButton(), AnswerRole.Other) With {.Glyph = "action.change-password"},
                New DialogAnswer("close", Localization.T("Закрыть"), AnswerRole.Cancel) With {.IsDefault = True}}
        Else
            dialog.Answers = New DialogAnswer() {
                New DialogAnswer("close", Localization.T("Закрыть"), AnswerRole.Cancel) With {.IsDefault = True}}
        End If
        Return dialog
    End Function

    ''' <summary>9.9 D5: optional name and login inputs, computed connection string, copy commands, and Save to open the QR D8.
    ''' The connection string carries no password, token or code and uses plain clipboard copy.</summary>
    Friend Shared Function ConnectionString(make As Func(Of String, String, ExchangeProcess.ConnectionStringResult),
                                            link As Func(Of String, String),
                                            last As ConnectionStringHolder) As EditorDialog
        If make Is Nothing Then Throw New ArgumentNullException(NameOf(make))
        If last Is Nothing Then Throw New ArgumentNullException(NameOf(last))
        Dim draft As New DraftValues()
        Dim computeNow As Func(Of CancellationToken, Task(Of String)) =
            Async Function(ct As CancellationToken) As Task(Of String)
                Dim name As String = If(draft.Get(Of String)("connstring.name"), "")
                Dim login As String = If(draft.Get(Of String)("connstring.login"), "")
                Dim res As ExchangeProcess.ConnectionStringResult
                Try
                    res = Await Task.Run(Function() make(name, login), ct)
                Catch ex As OperationCanceledException
                    Throw
                Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is IO.IOException
                    AppFileLogger.LogException("Exchange: the connection string", ex)
                    res = New ExchangeProcess.ConnectionStringResult()
                End Try
                last.Result = res
                If last.Made Then Return Localization.LtrValue(last.Result.Text)
                Return ExchangeConnectionStringText.ForOutcome(last.Outcome)
            End Function

        Dim actions As New List(Of KitCommand) From {
            New KitCommand("connstring.refresh", Localization.T("Обновить"),
                           Function(c As CommandContext) c.Session.RefreshAsync()) With {.Glyph = "action.refresh"},
            New KitCommand("connstring.copy", ExchangeConnectionStringText.CopyButton(),
                           Function(c As CommandContext) CopyPlain(c.Session, If(last.Made, last.Result.Text, ""), ExchangeConnectionStringText.Copied())) With {
                .Glyph = "action.copy"}}
        If link IsNot Nothing Then
            actions.Add(New KitCommand("connstring.copylink", ExchangeConnectionStringText.CopySignInLinkButton(),
                                       Function(c As CommandContext)
                                           Dim url As String = If(last.Made, If(link(last.Result.Text), ""), "")
                                           Return CopyPlain(c.Session, url, Localization.T("Ссылка скопирована в буфер обмена."))
                                       End Function) With {.Glyph = "action.copy"})
        End If

        Dim main As New SettingGroup("connstring.main", ExchangeConnectionStringText.WindowTitle()) With {
            .Collapsible = False,
            .Rows = New SettingBase() {
                New InfoSetting("connstring.intro", "") With {
                    .Value = Function() ExchangeConnectionStringText.Intro()},
                New TextSetting("connstring.name", Localization.T("Название сервера (необязательно)")) With {
                    .Read = Function() "",
                    .MaxLength = 64},
                New TextSetting("connstring.login", Localization.T("Для этого логина (необязательно)")) With {
                    .Read = Function() "",
                    .MaxLength = 64,
                    .LtrValue = True,
                    .Description = ExchangeConnectionStringText.LoginNote()},
                New InfoSetting("connstring.text", Localization.T("Строка подключения")) With {
                    .IsData = True,
                    .Value = Function() If(last.Made, Localization.LtrValue(last.Result.Text), ""),
                    .Compute = computeNow},
                New ActionSetting("connstring.actions", "") With {
                    .Commands = actions.ToArray()}}}

        Return New EditorDialog(ConnectionStringId, ExchangeConnectionStringText.WindowTitle(), New SettingGroup() {main},
                                Async Function(d, ct) As Task(Of DraftResult)
                                    If Not last.Made Then Await computeNow(ct)
                                    If last.Made Then Return DraftResult.Applied
                                    Return DraftResult.Refused(ExchangeConnectionStringText.ForOutcome(last.Outcome), "connstring.text")
                                End Function) With {
            .Draft = draft,
            .SaveCaption = Localization.T("Показать QR-код"),
            .HelpSurface = "exchange-server-settings",
            .HelpAnchor = "exchange-connection-string",
            .Width = DialogWidth.Medium}
    End Function

    ''' <summary>9.9 D8: connection string, QR code, and save to .fmsexch file.</summary>
    Friend Shared Function ConnectionStringQr(text As String) As HandOverDialog
        Return New HandOverDialog(ConnectionStringQrId, ExchangeConnectionStringText.WindowTitle(),
                                  ExchangeConnectionStringText.Intro(), Function() If(text, "")) With {
            .IsSecret = False,
            .ShowQr = True,
            .SaveFileName = "exchange-server.fmsexch",
            .CopiedLine = ExchangeConnectionStringText.Copied(),
            .CopyFailedLine = ExchangeText.CopyFailed(),
            .HelpSurface = "exchange-server-settings",
            .HelpAnchor = "exchange-connection-string",
            .Width = DialogWidth.Medium}
    End Function

    ''' <summary>9.7 D4: enter or set administrator / typed account password. No reveal control.</summary>
    Friend Shared Function AdminPassword(isSignIn As Boolean,
                                         check As Func(Of String, CancellationToken, Task(Of String)),
                                         Optional confirm As Boolean? = Nothing) As SecretDialog
        Dim needConfirm As Boolean = If(confirm.HasValue, confirm.Value, Not isSignIn)
        Return New SecretDialog(AdminPasswordId, Localization.T("Пароль администратора"), "", check) With {
            .FieldCaption = Localization.T("Пароль"),
            .Hint = If(isSignIn, Localization.T("Введите пароль администратора, чтобы войти."), ExchangeText.PolicyHint()),
            .Confirm = needConfirm,
            .MinLength = If(isSignIn, 1, ExchangePasswordPolicy.MinLength),
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel),
                New DialogAnswer("ok", If(isSignIn, Localization.T("Войти"), Localization.T("Задать")), AnswerRole.Affirmative) With {.IsDefault = True}},
            .HelpSurface = "exchange-server-settings",
            .HelpAnchor = "exchange-account-admin",
            .Width = DialogWidth.Narrow}
    End Function

    Private Shared Function CopyPlain(session As IPageSession, value As String, done As String) As Task
        If String.IsNullOrEmpty(value) OrElse Not SecureClipboard.SetPlainText(value) Then
            session?.Notify(ExchangeText.CopyFailed(), Tone.Warning)
        Else
            session?.Notify(done, Tone.Ok)
        End If
        Return Task.CompletedTask
    End Function
End Class

''' <summary>The last connection string the D5 made, read by the opener after the frame closed.</summary>
Friend NotInheritable Class ConnectionStringHolder
    Friend Property Result As ExchangeProcess.ConnectionStringResult

    Friend ReadOnly Property Made As Boolean
        Get
            Return Result IsNot Nothing AndAlso Result.Outcome = ExchangeProcess.ConnectionStringOutcome.Made AndAlso
                   Not String.IsNullOrEmpty(Result.Text)
        End Get
    End Property

    Friend ReadOnly Property Outcome As ExchangeProcess.ConnectionStringOutcome
        Get
            Return If(Result Is Nothing, ExchangeProcess.ConnectionStringOutcome.Failed, Result.Outcome)
        End Get
    End Property
End Class
