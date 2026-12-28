#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Runtime.CompilerServices
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Sza.UiKit.Model

''' <summary>D4 resource password and PIN dialogs (22-F1, structure/v-dialogs.md 4.1-4.2).</summary>
Friend NotInheritable Class ResourceCredentialDialogs

    Private Sub New()
    End Sub

    ''' <summary>resource-password: masked field, no reveal control, secret leaves only through Check closure.</summary>
    Friend Shared Function Password(resourceName As String, userName As String, retry As Boolean, showRemember As Boolean,
                                    accepted As StrongBox(Of String)) As SecretDialog
        Dim check As Func(Of String, CancellationToken, Task(Of String)) =
            Function(secret As String, token As CancellationToken)
                Dim refusal As String = ResourceCredentialRules.Check(secret, pinMode:=False)
                If refusal Is Nothing Then accepted.Value = secret
                Return Task.FromResult(refusal)
            End Function
        Return New SecretDialog("resource-password", Localization.T("Пароль ресурса"),
                                Localization.TF("Введите пароль для «{0}» (пользователь {1})", resourceName, userName), check) With {
            .Width = DialogWidth.Medium,
            .FieldCaption = Localization.T("Пароль"),
            .MinLength = 0,
            .InitialMessage = If(retry, ResourceCredentialRules.RetryLine(pinMode:=False), Nothing),
            .Remember = If(showRemember, New DialogOption(Localization.T("Запомнить пароль (защищён средствами Windows)")) With {.InitialChecked = True}, Nothing),
            .AcceptCaption = Localization.T("Подключиться"),
            .HelpSurface = "resource-credential"}
    End Function

    ''' <summary>resource-pin: masked PIN field, no reveal control, no Remember option.</summary>
    Friend Shared Function Pin(resourceName As String, retry As Boolean, accepted As StrongBox(Of String)) As SecretDialog
        Dim check As Func(Of String, CancellationToken, Task(Of String)) =
            Function(secret As String, token As CancellationToken)
                Dim refusal As String = ResourceCredentialRules.Check(secret, pinMode:=True)
                If refusal Is Nothing Then accepted.Value = secret
                Return Task.FromResult(refusal)
            End Function
        Return New SecretDialog("resource-pin", Localization.T("PIN-код ресурса"),
                                Localization.TF("Введите PIN-код для «{0}»", resourceName), check) With {
            .Width = DialogWidth.Medium,
            .FieldCaption = Localization.T("PIN-код"),
            .MinLength = 0,
            .InitialMessage = If(retry, ResourceCredentialRules.RetryLine(pinMode:=True), Nothing),
            .AcceptCaption = Localization.T("Подключиться"),
            .HelpSurface = "resource-credential"}
    End Function

    Friend Shared Function PinWithCheck(resourceName As String,
                                        validate As Func(Of String, CancellationToken, Task(Of String)),
                                        accepted As StrongBox(Of String)) As SecretDialog
        Dim check As Func(Of String, CancellationToken, Task(Of String)) =
            Async Function(secret As String, token As CancellationToken) As Task(Of String)
                Dim refusal As String = ResourceCredentialRules.Check(secret, pinMode:=True)
                If refusal IsNot Nothing Then Return refusal
                If validate IsNot Nothing Then
                    refusal = Await validate(secret, token).ConfigureAwait(False)
                End If
                If refusal Is Nothing Then accepted.Value = secret
                Return refusal
            End Function
        Return New SecretDialog("resource-pin", Localization.T("PIN-код ресурса"),
                                Localization.TF("Введите PIN-код для «{0}»", resourceName), check) With {
            .Width = DialogWidth.Medium,
            .FieldCaption = Localization.T("PIN-код"),
            .MinLength = 0,
            .AcceptCaption = Localization.T("Подключиться"),
            .HelpSurface = "resource-credential"}
    End Function

    ''' <summary>Door target of resource-password (4.0.7): kit only; WinForms path is in ViewerDialogDoors.AskPassword.</summary>
    Friend Shared Function AskPasswordKit(owner As IWin32Window, resourceName As String, userName As String,
                                          retry As Boolean, showRemember As Boolean) As SecretAnswer
        Dim accepted As New StrongBox(Of String)()
        Dim outcome As DialogOutcome = KitDialogHost.Show(owner, Password(resourceName, userName, retry, showRemember, accepted))
        If Not outcome.IsAffirmative OrElse accepted.Value Is Nothing Then Return Nothing
        Return New SecretAnswer(accepted.Value, showRemember AndAlso outcome.OptionChecked)
    End Function

    ''' <summary>Door target of resource-pin (4.0.7): kit only; WinForms path is in ResourcePinPromptUi.Ask.</summary>
    Friend Shared Function AskPinKit(owner As IWin32Window, resourceName As String, retry As Boolean) As String
        Dim accepted As New StrongBox(Of String)()
        Dim outcome As DialogOutcome = KitDialogHost.Show(owner, Pin(resourceName, retry, accepted))
        If Not outcome.IsAffirmative OrElse accepted.Value Is Nothing Then Return Nothing
        Return accepted.Value
    End Function

    Friend Shared Function AskPinWithCheckKit(owner As IWin32Window, resourceName As String,
                                              validate As Func(Of String, CancellationToken, Task(Of String))) As String
        Dim accepted As New StrongBox(Of String)()
        Dim outcome As DialogOutcome = KitDialogHost.Show(owner, PinWithCheck(resourceName, validate, accepted))
        If Not outcome.IsAffirmative OrElse accepted.Value Is Nothing Then Return Nothing
        Return accepted.Value
    End Function

End Class

''' <summary>D4 .fd-sec container password dialog (22-F2, structure/v-dialogs.md 4.3).</summary>
Friend NotInheritable Class SecurePasswordDialogs

    Private Sub New()
    End Sub

    ''' <summary>secure-password: an empty password is allowed after the warning (K-D10 EmptyNotice); the caller
    ''' opens the container, owns the retry and keeps session memory only.</summary>
    Friend Shared Function Prompt(containerName As String, retry As Boolean, accepted As StrongBox(Of String)) As SecretDialog
        Dim check As Func(Of String, CancellationToken, Task(Of String)) =
            Function(secret As String, token As CancellationToken)
                accepted.Value = secret
                Return Task.FromResult(Of String)(Nothing)
            End Function
        Return New SecretDialog("secure-password", Localization.T("Защищённый файл"),
                                Localization.TF("Введите пароль к файлу {0}", containerName), check) With {
            .Width = DialogWidth.Medium,
            .FieldCaption = Localization.T("Пароль"),
            .MinLength = 0,
            .EmptyNotice = Localization.T("Пустой пароль - это не защита: такой файл лишь скрыт от беглого взгляда. Нажмите ещё раз, чтобы открыть."),
            .InitialMessage = If(retry, Localization.T("Не открылось: пароль может быть неверным, файл может не быть контейнером, либо его изменили."), Nothing),
            .Remember = New DialogOption(Localization.T("Помнить, пока программа открыта")) With {.InitialChecked = True},
            .AcceptCaption = Localization.T("Открыть"),
            .HelpSurface = "secure-password"}
    End Function

    Friend Shared Function Ask(owner As IWin32Window, containerName As String, retry As Boolean) As SecretAnswer
        Dim accepted As New StrongBox(Of String)()
        Dim outcome As DialogOutcome = KitDialogHost.Show(owner, Prompt(containerName, retry, accepted))
        If Not outcome.IsAffirmative OrElse accepted.Value Is Nothing Then Return Nothing
        Return New SecretAnswer(accepted.Value, outcome.OptionChecked)
    End Function

End Class

''' <summary>D4 PDF password dialog (22-F2): reopens the reader off the UI thread inside Check and keeps the
''' reader's refusal in the frame while the document stays password-protected.</summary>
Friend NotInheritable Class PdfPasswordDialogs

    Private Sub New()
    End Sub

    Friend Shared Function Prompt(message As String,
                                  check As Func(Of String, CancellationToken, Task(Of String))) As SecretDialog
        Return New SecretDialog("pdf-password", Localization.T("Чтение PDF"), message, check) With {
            .Width = DialogWidth.Medium,
            .FieldCaption = Localization.T("Пароль"),
            .MinLength = 0,
            .AcceptCaption = Localization.T("Открыть")}
    End Function

    Friend Shared Function AskAsync(owner As IWin32Window, message As String,
                                    check As Func(Of String, CancellationToken, Task(Of String))) As Task(Of Boolean)
        Dim outcome As DialogOutcome = KitDialogHost.Show(owner, Prompt(message, check))
        Return Task.FromResult(outcome.IsAffirmative)
    End Function

End Class

''' <summary>D4 live broadcast password dialog (22-F2).</summary>
Friend NotInheritable Class LivePasswordDialogs

    Private Sub New()
    End Sub

    ''' <summary><paramref name="refused"/>: the previous password was refused, so the window opens saying so.</summary>
    Friend Shared Function Prompt(accepted As StrongBox(Of String), Optional refused As Boolean = False) As SecretDialog
        ' An empty field is never a password of a protected broadcast (1 to 64 characters): connecting with it
        ' could only end in 401 (FMSWIN-1105).
        Dim check As Func(Of String, CancellationToken, Task(Of String)) =
            Function(secret As String, token As CancellationToken)
                If String.IsNullOrEmpty(secret) Then Return Task.FromResult(Localization.T("Введите пароль"))
                accepted.Value = secret
                Return Task.FromResult(Of String)(Nothing)
            End Function
        Return New SecretDialog("live-password", Localization.T("Открыть live-трансляцию"),
                                Localization.T("Эта трансляция защищена паролем."), check) With {
            .Width = DialogWidth.Medium,
            .FieldCaption = Localization.T("Пароль"),
            .MinLength = 0,
            .InitialMessage = If(refused, ResourceCredentialRules.RetryLine(False), Nothing),
            .AcceptCaption = Localization.T("Подключиться")}
    End Function

    Friend Shared Function Ask(owner As IWin32Window, Optional refused As Boolean = False) As String
        Dim accepted As New StrongBox(Of String)()
        Dim outcome As DialogOutcome = KitDialogHost.Show(owner, Prompt(accepted, refused))
        If Not outcome.IsAffirmative OrElse accepted.Value Is Nothing Then Return Nothing
        Return accepted.Value
    End Function

End Class
#End If
