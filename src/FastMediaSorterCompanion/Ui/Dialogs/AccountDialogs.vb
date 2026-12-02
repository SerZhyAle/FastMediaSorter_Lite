Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Runtime.CompilerServices
Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks
Imports Fms.UiKit.Model

''' <summary>D5 dlg-password-change and D4 dlg-account-delete (ticket FMSWIN-0402, part 13-E2; structure/sm-account.md 7.2 and
''' 7.3). The password change keeps a refusal inside the frame; the deletion asks the password in a D4 whose Check is the
''' deletion itself. A typed secret becomes a String only inside the call that sends it, the String is dropped in a Finally,
''' and nothing here logs.</summary>
Friend NotInheritable Class AccountDialogs

    ''' <summary>The password change over this device's own control stream (226 rule 4).</summary>
    Friend Delegate Function PasswordChangeCall(oldPassword As String, newPassword As String,
                                                ct As CancellationToken) As Task(Of ExchangePasswordChangeResult)

    ''' <summary>The deletion of the account with its password (DEVICE-EXCHANGE AU).</summary>
    Friend Delegate Function AccountDeleteCall(password As String, ct As CancellationToken) As Task(Of ExchangeAccountDeleteResult)

    Private Sub New()
    End Sub

    ''' <summary>The opener's form: the call goes through the context's agent, read when Save is pressed and never created here.</summary>
    Friend Shared Function PasswordChange(ctx As ManagerPageContext, status As ExchangeDeviceStatus) As EditorDialog
        If ctx Is Nothing Then Throw New ArgumentNullException(NameOf(ctx))
        Return PasswordChange(status, Function() ChangeThrough(ctx.Agent()))
    End Function

    ''' <summary>The dialog over a call resolved at Save (Nothing = no agent, so no stream); Friend so AccountDialogScenes
    ''' builds it over a scripted one and no scene reaches a real agent.</summary>
    Friend Shared Function PasswordChange(status As ExchangeDeviceStatus, resolve As Func(Of PasswordChangeCall)) As EditorDialog
        If status Is Nothing Then Throw New ArgumentNullException(NameOf(status))
        If resolve Is Nothing Then Throw New ArgumentNullException(NameOf(resolve))
        Dim d As New DraftValues()
        Dim main As New SettingGroup("pc-main", "") With {
            .Collapsible = False,
            .Rows = New SettingBase() {
                New SecretSetting("pc-old", Localization.T("Старый пароль")) With {.HasValue = Function() False},
                New SecretSetting("pc-new", Localization.T("Новый пароль")) With {
                    .Description = ExchangeJoinText.PolicyLongForm(),
                    .HasValue = Function() False,
                    .Validate = Function(p) SignInDialog.PolicyRefusal(p)},
                New SecretSetting("pc-repeat", Localization.T("Новый пароль ещё раз")) With {.HasValue = Function() False}}}
        Return New EditorDialog("dlg-password-change",
                                Localization.TF("Смена пароля: {0}", AccountName(status)),
                                New SettingGroup() {main},
                                Function(v, ct) ChangeAsync(v, resolve, ct)) With {
            .Width = DialogWidth.Medium,
            .HelpSurface = "share-exchange-password-change",
            .SaveCaption = Localization.T("Сменить пароль"),
            .Draft = d,
            .InitialFocus = "pc-old"}
    End Function

    ''' <summary>7.2 Save: the old password, the new one twice, then the call. A refusal names the row it is about; the
    ''' server's bad-credentials answer is the old password's.</summary>
    Private Shared Async Function ChangeAsync(v As DraftValues, resolve As Func(Of PasswordChangeCall),
                                              ct As CancellationToken) As Task(Of DraftResult)
        Using oldSecret As SecureString = v.TakeSecret("pc-old")
            If oldSecret Is Nothing Then Return DraftResult.Refused(Localization.T("Укажите старый пароль."), "pc-old")
            Using newSecret As SecureString = v.TakeSecret("pc-new"), repeat As SecureString = v.TakeSecret("pc-repeat")
                If newSecret Is Nothing OrElse Not SignInDialog.SameSecret(newSecret, repeat) Then
                    Return DraftResult.Refused(Localization.T("Пароли в двух полях не совпали."), "pc-repeat")
                End If
                Dim change As PasswordChangeCall = resolve.Invoke()
                If change Is Nothing Then Return DraftResult.Refused(ExchangePasswordChangeText.NoStream())
                Dim oldText As String = New System.Net.NetworkCredential(String.Empty, oldSecret).Password
                Dim newText As String = New System.Net.NetworkCredential(String.Empty, newSecret).Password
                Dim result As ExchangePasswordChangeResult = Nothing
                Try
                    result = Await change.Invoke(oldText, newText, ct)
                Finally
                    oldText = String.Empty
                    newText = String.Empty
                End Try
                Return ChangeOutcome(result)
            End Using
        End Using
    End Function

    Private Shared Function ChangeOutcome(result As ExchangePasswordChangeResult) As DraftResult
        If result Is Nothing Then Return DraftResult.Refused(ExchangePasswordChangeText.NoStream())
        Select Case result.Outcome
            Case ExchangePasswordChangeOutcome.Changed
                Return DraftResult.Applied
            Case ExchangePasswordChangeOutcome.Refused
                Return DraftResult.Refused(ExchangePasswordChangeText.Failure(result.Refusal),
                                           If(result.Refusal = ExchangeRefusal.BadCredentials, "pc-old", Nothing))
            Case Else
                Return DraftResult.Refused(ExchangePasswordChangeText.NoStream())
        End Select
    End Function

    Private Shared Function ChangeThrough(agent As ExchangeDeviceAgent) As PasswordChangeCall
        If agent Is Nothing Then Return Nothing
        Return Function(oldPassword, newPassword, ct) agent.ChangePasswordAsync(oldPassword, newPassword, ct)
    End Function

    ''' <summary>The opener's form: the deletion goes through the context's agent, read when the answer is pressed. The page
    ''' says the outcome through the holder, because a D4 returns only the outcome of its answer.</summary>
    Friend Shared Function AccountDelete(ctx As ManagerPageContext, status As ExchangeDeviceStatus,
                                         result As StrongBox(Of ExchangeAccountDeleteResult)) As SecretDialog
        If ctx Is Nothing Then Throw New ArgumentNullException(NameOf(ctx))
        Return AccountDelete(status, Function() DeleteThrough(ctx.Agent(), status), result)
    End Function

    ''' <summary>The D4 over a call resolved at the answer (Nothing = no agent); Friend for AccountDialogScenes.</summary>
    Friend Shared Function AccountDelete(status As ExchangeDeviceStatus, resolve As Func(Of AccountDeleteCall),
                                         result As StrongBox(Of ExchangeAccountDeleteResult)) As SecretDialog
        If status Is Nothing Then Throw New ArgumentNullException(NameOf(status))
        If resolve Is Nothing Then Throw New ArgumentNullException(NameOf(resolve))
        If result Is Nothing Then Throw New ArgumentNullException(NameOf(result))
        Return New SecretDialog("dlg-account-delete", Localization.T("Удалить учётную запись"),
                                Localization.TF("Введите пароль, чтобы навсегда удалить учётную запись «{0}» и отключить все её устройства. Файлы на устройствах сохранятся.",
                                                AccountName(status)),
                                Function(password, ct) DeleteAsync(password, resolve, result, ct)) With {
            .Width = DialogWidth.Medium,
            .HelpSurface = "exchange-password",
            .FieldCaption = Localization.T("Пароль"),
            .MinLength = 1,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("delete", Localization.T("Удалить учётную запись"), AnswerRole.Destructive)}}
    End Function

    ''' <summary>7.3 Check: Nothing = accepted (deleted, or deleted on the server with this PC's cleanup unfinished, which the
    ''' page says); anything else is the sentence under the field, and the dialog stays.</summary>
    Private Shared Async Function DeleteAsync(password As String, resolve As Func(Of AccountDeleteCall),
                                              result As StrongBox(Of ExchangeAccountDeleteResult),
                                              ct As CancellationToken) As Task(Of String)
        Dim delete As AccountDeleteCall = resolve.Invoke()
        If delete Is Nothing Then
            password = String.Empty
            Return ExchangeDeviceText.AccountDeletion(New ExchangeAccountDeleteResult(ExchangeAccountDeleteOutcome.Unconfirmed))
        End If
        Dim r As ExchangeAccountDeleteResult = Nothing
        Try
            r = Await delete.Invoke(password, ct)
        Finally
            password = String.Empty
        End Try
        If r Is Nothing Then r = New ExchangeAccountDeleteResult(ExchangeAccountDeleteOutcome.Unconfirmed)
        result.Value = r
        If r.Outcome = ExchangeAccountDeleteOutcome.Deleted OrElse
           r.Outcome = ExchangeAccountDeleteOutcome.CleanupIncomplete Then Return Nothing
        Return ExchangeDeviceText.AccountDeletion(r)
    End Function

    Private Shared Function DeleteThrough(agent As ExchangeDeviceAgent, status As ExchangeDeviceStatus) As AccountDeleteCall
        If agent Is Nothing Then Return Nothing
        Return Function(password, ct) agent.DeleteAccountAsync(status, password, ct)
    End Function

    ''' <summary>The account both dialogs name, «login @ server», kept left to right in an ar/ur window.</summary>
    Private Shared Function AccountName(status As ExchangeDeviceStatus) As String
        Return Localization.LtrValue(status.Login & " @ " & status.Server)
    End Function

End Class
