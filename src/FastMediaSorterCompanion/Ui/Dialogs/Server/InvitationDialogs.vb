Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Invitation dialogs of W3: D5 create (9.4), D5 shared invitation password (9.5), and D8 invitation
''' created hand-over (9.10). FMSWIN-0393 stage 15-G2.</summary>
Friend NotInheritable Class InvitationDialogs
    Private Sub New()
    End Sub

    Friend Const CreateId As String = "exchange.inv.create.dialog"
    Friend Const SharedCodeId As String = "exchange.reg.shared.dialog"
    Friend Const CreatedId As String = "exchange.inv.created"
    Friend Const NoAddressId As String = "exchange.inv.no-address"
    Friend Const OpenNetworkAnswerId As String = "open-network"

    Friend Const KindMember As String = "member"
    Friend Const KindGuest As String = "guest"
    Friend Const PasswordModeGenerate As String = "generate"
    Friend Const PasswordModeType As String = "type"

    ''' <summary>9.4 D5 «Создать приглашение» (local and remote).</summary>
    Friend Shared Function Create(target As ServerTarget,
                                  save As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)),
                                  Optional offeredOverride As Boolean? = Nothing) As EditorDialog
        Dim draft As New DraftValues()
        Dim offered As Boolean = If(offeredOverride.HasValue, offeredOverride.Value, OutwardAccessFeatures.IsOffered())
        Dim rows As New List(Of SettingBase) From {
            New InfoSetting("inv.intro", "") With {
                .Value = Function() Localization.T("Выберите тип создаваемого приглашения для регистрации пользователя")},
            New ChoiceSetting("inv.kind", Localization.T("Тип")) With {
                .Style = ChoiceStyle.Radio,
                .Read = Function() KindMember,
                .Choices = Function() CreateChoices(offered)}}
        If Not offered Then
            rows.Add(New InfoSetting("inv.guest.note", Localization.T("Гость")) With {
                .Value = Function() OutwardAccessFeatures.Reason()})
        End If
        If target = ServerTarget.Remote Then
            rows.Add(New TextSetting("inv.login", Localization.T("Для логина")) With {
                .Read = Function() "",
                .MaxLength = ExchangeLoginRules.MaxLength,
                .LtrValue = True})
        End If

        Dim title As String = Localization.T("Создать приглашение")
        Dim group As New SettingGroup("inv.create.main", String.Empty) With {
            .Collapsible = False,
            .Rows = rows.ToArray()}

        Return New EditorDialog(CreateId, title, New SettingGroup() {group}, save) With {
            .Draft = draft,
            .SaveCaption = Localization.T("Создать"),
            .HelpSurface = "exchange-server-settings",
            .HelpAnchor = "exchange-invitation-create",
            .Width = DialogWidth.Medium,
            .Validate = Function(d)
                            Dim chosen As String = If(d.IsChanged("inv.kind"), d.Get(Of String)("inv.kind"), KindMember)
                            If Not offered AndAlso String.Equals(chosen, KindGuest, StringComparison.OrdinalIgnoreCase) Then
                                Return DraftResult.Refused(OutwardAccessFeatures.Reason(), "inv.kind")
                            End If
                            Return DraftResult.Applied
                        End Function}
    End Function

    ''' <summary>9.5 D5 «Общий пароль приглашения» (local and remote). Member is named SharedCode because Shared is a VB keyword.</summary>
    Friend Shared Function SharedCode(target As ServerTarget, currentKind As String, preferTyped As Boolean,
                                      save As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)),
                                      Optional offeredOverride As Boolean? = Nothing) As EditorDialog
        Dim draft As New DraftValues()
        Dim offered As Boolean = If(offeredOverride.HasValue, offeredOverride.Value, OutwardAccessFeatures.IsOffered())
        Dim initialKind As String = If(String.Equals(currentKind, KindGuest, StringComparison.OrdinalIgnoreCase), KindGuest, KindMember)
        Dim initialMode As String = If(preferTyped, PasswordModeType, PasswordModeGenerate)
        Dim isLocal As Boolean = (target = ServerTarget.Local)
        Dim isTyped As Func(Of Boolean) =
            Function()
                If Not isLocal Then Return True
                Dim cur As String = If(draft.IsChanged("shared.password.mode"), draft.Get(Of String)("shared.password.mode"), initialMode)
                Return String.Equals(cur, PasswordModeType, StringComparison.Ordinal)
            End Function

        Dim rows As New List(Of SettingBase) From {
            New InfoSetting("shared.intro", "") With {
                .Value = Function() Localization.T("Пользователи смогут регистрироваться на сервере, указав этот общий пароль вместо одноразового кода приглашения.")},
            New ChoiceSetting("shared.kind", Localization.T("Тип создаваемой учётной записи")) With {
                .Style = ChoiceStyle.Radio,
                .Read = Function() initialKind,
                .Choices = Function() SharedKindChoices(offered, initialKind)}}
        If Not offered Then
            rows.Add(New InfoSetting("shared.guest.note", Localization.T("Гость")) With {
                .Value = Function() OutwardAccessFeatures.Reason()})
        End If
        If isLocal Then
            rows.Add(New ChoiceSetting("shared.password.mode", Localization.T("Способ задания пароля")) With {
                .Style = ChoiceStyle.Radio,
                .Read = Function() initialMode,
                .Choices = Function() New ChoiceItem() {
                    New ChoiceItem(PasswordModeGenerate, Localization.T("Сгенерировать случайный безопасный пароль")),
                    New ChoiceItem(PasswordModeType, Localization.T("Ввести пароль вручную"))}})
        End If
        rows.Add(New SecretSetting("shared.password", Localization.T("Пароль")) With {
            .HasValue = Function() False,
            .Description = ExchangeText.PolicyHint(),
            .EnabledWhen = isTyped,
            .Validate = Function(v)
                            If Not isTyped() Then Return Nothing
                            Dim verdict As ExchangePasswordPolicy.Verdict = ExchangePasswordPolicy.Check(v)
                            Return If(verdict = ExchangePasswordPolicy.Verdict.Accepted, Nothing, ExchangeText.PolicyReason(verdict))
                        End Function})

        Dim title As String = Localization.T("Общий пароль приглашения")
        Dim group As New SettingGroup("shared.main", String.Empty) With {
            .Collapsible = False,
            .Rows = rows.ToArray()}

        Return New EditorDialog(SharedCodeId, title, New SettingGroup() {group}, save) With {
            .Draft = draft,
            .SaveCaption = Localization.T("Установить"),
            .HelpSurface = "exchange-server-settings",
            .HelpAnchor = "exchange-shared-invitation",
            .Width = DialogWidth.Medium,
            .Validate = Function(d)
                            Dim chosen As String = If(d.IsChanged("shared.kind"), d.Get(Of String)("shared.kind"), initialKind)
                            If Not offered AndAlso String.Equals(chosen, KindGuest, StringComparison.OrdinalIgnoreCase) Then
                                Return DraftResult.Refused(OutwardAccessFeatures.Reason(), "shared.kind")
                            End If
                            Return DraftResult.Applied
                        End Function}
    End Function

    ''' <summary>9.10 D8 «Приглашение создано»: IsSecret = False (S-18: an invitation is handed over to be passed on),
    ''' ShowQr when a connection string is present, Warning verbatim from Exchange_Invitation_Created_Form.</summary>
    Friend Shared Function Created(invitation As InvitationCreated) As HandOverDialog
        Dim code As String = If(invitation?.Code, "")
        Dim connStr As String = If(invitation?.ConnectionString, "")
        Dim hasConn As Boolean = Not String.IsNullOrEmpty(connStr)
        Dim kindText As String = If(Not String.IsNullOrEmpty(invitation?.KindText),
                                    invitation.KindText,
                                    ExchangeServerRows.KindCaption(If(invitation?.Kind, KindMember)))
        Dim subject As String = If(hasConn,
                                   Localization.LtrValue(code),
                                   Localization.TF("Тип приглашения: {0}", kindText))
        Dim payload As String = If(hasConn, connStr, code)

        Return New HandOverDialog(CreatedId, Localization.T("Приглашение создано"), subject, Function() payload) With {
            .IsSecret = False,
            .ShowQr = hasConn,
            .Warning = Localization.T("Приглашение показывается один раз. Сохраните код или передайте строку подключения пользователю."),
            .Description = If(hasConn, Localization.TF("Тип приглашения: {0}", kindText), Nothing),
            .CopiedLine = If(hasConn,
                             Localization.T("Строка подключения скопирована в буфер обмена."),
                             Localization.T("Код приглашения скопирован в буфер обмена.")),
            .CopyFailedLine = If(hasConn,
                                 Localization.T("Не удалось скопировать строку в буфер обмена."),
                                 Localization.T("Не удалось скопировать код в буфер обмена.")),
            .HelpSurface = "exchange-server-settings",
            .HelpAnchor = "exchange-invitation-create",
            .Width = DialogWidth.Medium}
    End Function

    ''' <summary>Refusal shown when creating an invitation before a public address is configured (FMSWIN-0833).</summary>
    Friend Shared Function NoAddress() As QuestionDialog
        Return New QuestionDialog(NoAddressId,
                                  Localization.T("Адрес для других устройств не задан"),
                                  ExchangeAdminText.InvitationNeedsAddress()) With {
            .Detail = Localization.T("Откройте страницу «Сеть и сертификат» и выберите домашний или внешний адрес, либо введите адрес сервера вручную."),
            .Severity = Tone.Warning,
            .HelpSurface = "exchange-server-settings",
            .HelpAnchor = "exchange-invitation-create",
            .Width = DialogWidth.Medium,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel),
                New DialogAnswer(OpenNetworkAnswerId, Localization.T("Открыть «Сеть и сертификат»"), AnswerRole.Affirmative) With {.IsDefault = True}}}
    End Function

    Private Shared Function CreateChoices(offered As Boolean) As ChoiceItem()
        Dim family As New ChoiceItem(KindMember, Localization.T("Своё устройство или семья")) With {
            .Description = Localization.T("Создаёт полноценный аккаунт с возможностью публикации ресурсов.")}
        If Not offered Then Return New ChoiceItem() {family}
        Dim guest As New ChoiceItem(KindGuest, Localization.T("Гость")) With {
            .Description = Localization.T("Видит только явно предоставленные ему ресурсы и ничего не публикует.")}
        Return New ChoiceItem() {family, guest}
    End Function

    Private Shared Function SharedKindChoices(offered As Boolean, currentKind As String) As ChoiceItem()
        Dim family As New ChoiceItem(KindMember, Localization.T("Своё устройство или семья"))
        If offered OrElse String.Equals(currentKind, KindGuest, StringComparison.OrdinalIgnoreCase) Then
            Dim guest As New ChoiceItem(KindGuest, Localization.T("Гость"))
            Return New ChoiceItem() {family, guest}
        End If
        Return New ChoiceItem() {family}
    End Function
End Class
