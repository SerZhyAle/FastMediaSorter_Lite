Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

Friend Enum AccountDialogMode
    Add = 0
    Reset = 1
    Kind = 2
End Enum

Friend Enum ServerTarget
    Local = 0
    Remote = 1
End Enum

''' <summary>D5 account editor for local and remote targets (structure/sm-server.md 9.2). FMSWIN-0393 stage 15-G2.
''' Modes: Add (new account), Reset (reset password, destructive save), Kind (change account kind).
''' Passwords use a write-only SecretSetting; callers read it via DraftValues.TakeSecret("account.password").</summary>
Friend NotInheritable Class AccountDialog
    Private Sub New()
    End Sub

    Friend Const AddId As String = "exchange.account.add"
    Friend Const ResetId As String = "exchange.account.reset"
    Friend Const KindId As String = "exchange.account.kind"

    Friend Const PasswordModeGenerate As String = "generate"
    Friend Const PasswordModeType As String = "type"
    Friend Const KindMember As String = "member"
    Friend Const KindGuest As String = "guest"

    Friend Shared Function Build(mode As AccountDialogMode, target As ServerTarget, login As String, preferTyped As Boolean,
                                 save As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)),
                                 Optional firstAccount As Boolean = False,
                                 Optional currentKind As String = KindMember,
                                 Optional initialLogin As String = "",
                                 Optional offeredOverride As Boolean? = Nothing) As EditorDialog
        Dim draft As New DraftValues()
        Dim offered As Boolean = If(offeredOverride.HasValue, offeredOverride.Value, OutwardAccessFeatures.IsOffered())
        Dim initialMode As String = If(preferTyped, PasswordModeType, PasswordModeGenerate)
        Dim initialKind As String = If(String.Equals(currentKind, KindGuest, StringComparison.OrdinalIgnoreCase), KindGuest, KindMember)
        Dim isLocal As Boolean = (target = ServerTarget.Local)
        Dim isTyped As Func(Of Boolean) =
            Function()
                If Not isLocal Then Return True
                Dim current As String = If(draft.IsChanged("account.password.mode"), draft.Get(Of String)("account.password.mode"), initialMode)
                Return String.Equals(current, PasswordModeType, StringComparison.Ordinal)
            End Function

        Dim rows As New List(Of SettingBase)()

        If mode = AccountDialogMode.Add AndAlso firstAccount Then
            rows.Add(New InfoSetting("account.statement", ExchangeAdminText.StatementTitle()) With {
                .Value = Function() String.Join(Environment.NewLine & Environment.NewLine, ExchangeStatement.Paragraphs()),
                .Description = ExchangeAdminText.StatementBeforeFirst()})
        End If

        If mode = AccountDialogMode.Add Then
            rows.Add(New TextSetting("account.login", Localization.T("Логин")) With {
                .Read = Function() If(initialLogin, ""),
                .MaxLength = ExchangeLoginRules.MaxLength + 8,
                .LtrValue = True,
                .Description = ExchangeAdminText.LoginHint(),
                .Validate = AddressOf ValidateLogin})
        Else
            rows.Add(New InfoSetting("account.login", Localization.T("Логин")) With {
                .Value = Function() Localization.LtrValue(If(login, "")),
                .IsData = True})
        End If

        If mode = AccountDialogMode.Kind OrElse (target = ServerTarget.Remote AndAlso mode = AccountDialogMode.Add) Then
            rows.Add(New ChoiceSetting("account.kind", Localization.T("Тип")) With {
                .Style = ChoiceStyle.Radio,
                .Read = Function() initialKind,
                .Choices = Function() KindChoices(offered, initialKind)})
            If Not offered Then
                rows.Add(New InfoSetting("account.kind.guestnote", Localization.T("Гость")) With {
                    .Value = Function() OutwardAccessFeatures.Reason(),
                    .Tone = Function() Tone.Info})
            End If
        End If

        If mode = AccountDialogMode.Add OrElse mode = AccountDialogMode.Reset Then
            If isLocal Then
                rows.Add(New ChoiceSetting("account.password.mode", Localization.T("Способ задания пароля")) With {
                    .Style = ChoiceStyle.Radio,
                    .Read = Function() initialMode,
                    .Choices = Function() New ChoiceItem() {
                        New ChoiceItem(PasswordModeGenerate, ExchangeAdminText.GenerateChoice()),
                        New ChoiceItem(PasswordModeType, ExchangeAdminText.TypeChoice())}})
            ElseIf mode = AccountDialogMode.Reset Then
                rows.Add(New InfoSetting("account.remote.signout.note", "") With {
                    .Value = Function() Localization.T("Каждое устройство этого аккаунта выйдет из аккаунта и войдёт снова с новым паролем."),
                    .Tone = Function() Tone.Info})
            End If
            rows.Add(New SecretSetting("account.password", Localization.T("Пароль")) With {
                .HasValue = Function() False,
                .Description = ExchangeText.PolicyHint(),
                .EnabledWhen = isTyped,
                .Validate = Function(v)
                                If Not isTyped() Then Return Nothing
                                Dim verdict As ExchangePasswordPolicy.Verdict = ExchangePasswordPolicy.Check(v)
                                Return If(verdict = ExchangePasswordPolicy.Verdict.Accepted, Nothing, ExchangeText.PolicyReason(verdict))
                            End Function})
        End If

        If mode = AccountDialogMode.Reset AndAlso isLocal Then
            rows.Add(New BoolSetting("account.signout", ExchangeAdminText.SignOutEverywhere()) With {
                .Read = Function() True})
        End If

        Dim id As String
        Dim title As String
        Dim saveCaption As String
        Select Case mode
            Case AccountDialogMode.Add
                id = AddId
                title = Localization.T("Новая учётная запись")
                saveCaption = ExchangeAdminText.CreateButton()
            Case AccountDialogMode.Reset
                id = ResetId
                title = Localization.T("Сбросить пароль")
                saveCaption = ExchangeAdminText.ResetButton()
            Case Else
                id = KindId
                title = Localization.T("Сменить тип")
                saveCaption = Localization.T("Сохранить")
        End Select

        Dim group As New SettingGroup("account.main", String.Empty) With {
            .Collapsible = False,
            .Rows = rows.ToArray()}

        Dim dialog As New EditorDialog(id, title, New SettingGroup() {group}, save) With {
            .Draft = draft,
            .SaveCaption = saveCaption,
            .HelpSurface = "exchange-server-settings",
            .HelpAnchor = "exchange-account-admin",
            .Width = DialogWidth.Medium,
            .InitialFocus = If(mode = AccountDialogMode.Add, "account.login", Nothing),
            .Validate = Function(d)
                            If mode = AccountDialogMode.Add Then
                                Dim loginError As String = ValidateLogin(d.Get(Of String)("account.login"))
                                If loginError IsNot Nothing Then
                                    Return DraftResult.Refused(loginError, "account.login")
                                End If
                            End If
                            If (mode = AccountDialogMode.Kind OrElse (target = ServerTarget.Remote AndAlso mode = AccountDialogMode.Add)) AndAlso Not offered Then
                                Dim k As String = If(d.IsChanged("account.kind"), d.Get(Of String)("account.kind"), initialKind)
                                If String.Equals(k, KindGuest, StringComparison.OrdinalIgnoreCase) Then
                                    Return DraftResult.Refused(OutwardAccessFeatures.Reason(), "account.kind")
                                End If
                            End If
                            Return DraftResult.Applied
                        End Function}
        If mode = AccountDialogMode.Reset Then
            dialog.SaveIsDestructive = Function(d) True
        End If
        Return dialog
    End Function

    Private Shared Function ValidateLogin(value As String) As String
        If String.IsNullOrWhiteSpace(value) Then Return ExchangeAdminText.LoginRequired()
        If ExchangeLoginRules.Check(value) = ExchangeLoginRules.Verdict.Accepted Then Return Nothing
        Return ExchangeAdminText.LoginHint()
    End Function

    Private Shared Function KindChoices(offered As Boolean, currentKind As String) As ChoiceItem()
        Dim family As New ChoiceItem(KindMember, Localization.T("Своё устройство или семья")) With {
            .Description = Localization.T("Создаёт полноценный аккаунт с возможностью публикации ресурсов.")}
        If offered Then
            Dim guest As New ChoiceItem(KindGuest, Localization.T("Гость")) With {
                .Description = Localization.T("Видит только явно предоставленные ему ресурсы и ничего не публикует.")}
            Return New ChoiceItem() {family, guest}
        End If
        If String.Equals(currentKind, KindGuest, StringComparison.OrdinalIgnoreCase) Then
            Dim guestLocked As New ChoiceItem(KindGuest, Localization.T("Гость")) With {
                .Description = OutwardAccessFeatures.Reason()}
            Return New ChoiceItem() {family, guestLocked}
        End If
        Return New ChoiceItem() {family}
    End Function
End Class
