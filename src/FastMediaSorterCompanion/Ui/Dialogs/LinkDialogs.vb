Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Runtime.CompilerServices
Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>D5 dlg-link-create (structure/sm-account.md 7.6), D8 dlg-link-password (7.6), D8 dlg-link (7.7)
''' (ticket FMSWIN-0402, slice 13-F). A generated password is handed over once in a masked D8 and never written into a
''' visible box; a typed secret is converted only inside SaveAsync and wiped in Finally.</summary>
Friend NotInheritable Class LinkDialogs

    Private Sub New()
    End Sub

    ''' <summary>hasLink = False: create a link; True: change the password of the existing link (D-8).
    ''' generated receives a generated password so the command's Run can hand it over after the frame closed.
    ''' generateInitially is for the scene «generate».</summary>
    Friend Shared Function Create(model As ExchangePublishingPageModel, name As String, hasLink As Boolean,
                                  generated As StrongBox(Of String),
                                  Optional generateInitially As Boolean = False) As EditorDialog
        If model Is Nothing Then Throw New ArgumentNullException(NameOf(model))
        If generated Is Nothing Then Throw New ArgumentNullException(NameOf(generated))
        Dim d As New DraftValues()
        Dim generateOn As Func(Of Boolean) =
            Function() If(d.IsChanged("lc-generate"), d.Get(Of Boolean)("lc-generate"), generateInitially)
        Dim main As New SettingGroup("lc-main", "") With {
            .Collapsible = False,
            .Rows = New SettingBase() {
                New InfoSetting("lc-folder", ExchangePublishText.ColumnFolder()) With {
                    .Value = Function() name,
                    .IsData = True},
                New SecretSetting("lc-password", Localization.T("Пароль ссылки")) With {
                    .Description = Localization.T("Необязательно. Пароль передаётся отдельно: в код ссылки он не входит. Пустое поле оставляет прежний пароль."),
                    .HasValue = Function() False,
                    .VisibleWhen = Function() Not generateOn()},
                New BoolSetting("lc-generate", Localization.T("Сгенерировать пароль")) With {
                    .Description = Localization.T("Пароль создаётся при сохранении и показывается один раз."),
                    .Read = Function() generateInitially}}}
        Return New EditorDialog("dlg-link-create",
                                If(hasLink, Localization.TF("Пароль ссылки для «{0}»", name),
                                            Localization.TF("Создать ссылку для «{0}»", name)),
                                New SettingGroup() {main},
                                Function(v, ct) SaveAsync(model, name, v, generated, ct, generateInitially)) With {
            .Width = DialogWidth.Medium,
            .HelpSurface = "exchange-link",
            .SaveCaption = If(hasLink, Localization.T("Сменить пароль"), Localization.T("Создать ссылку")),
            .Draft = d,
            .InitialFocus = If(generateInitially, "lc-generate", "lc-password")}
    End Function

    ''' <summary>7.6 Save. Friend: OutwardAccessGateTests calls it with the gate shut and expects a refusal.</summary>
    Friend Shared Async Function SaveAsync(model As ExchangePublishingPageModel, name As String, v As DraftValues,
                                           generated As StrongBox(Of String), ct As CancellationToken,
                                           Optional generateInitially As Boolean = False) As Task(Of DraftResult)
        If Not OutwardAccessFeatures.IsOffered() Then Return DraftResult.Refused(OutwardAccessFeatures.Reason())
        Dim generate As Boolean = If(v.IsChanged("lc-generate"), v.Get(Of Boolean)("lc-generate"), generateInitially)
        Dim password As String = ""
        Try
            If generate Then
                password = LinkPasswordGenerator.Generate()
            Else
                Using typed As SecureString = v.TakeSecret("lc-password")
                    If typed IsNot Nothing AndAlso typed.Length > 0 Then
                        password = New System.Net.NetworkCredential(String.Empty, typed).Password
                    End If
                End Using
            End If
            Dim result As ExchangeLinkResult = Await model.CreateLinkAsync(name, password, ct)
            If result.Outcome <> ExchangeLinkOutcome.Done Then
                Return DraftResult.Refused(ExchangePublishText.LinkFailure(result))
            End If
            If generate Then generated.Value = password
            Return DraftResult.Applied
        Finally
            password = String.Empty
        End Try
    End Function

    Friend Shared Function LinkPassword(name As String, password As Func(Of String)) As HandOverDialog
        Return New HandOverDialog("dlg-link-password", Localization.T("Пароль ссылки"),
            Localization.TF("Передайте этот пароль тому, кому вы даёте ссылку для «{0}», отдельно от самой ссылки.", name),
            password) With {
            .Width = DialogWidth.Narrow,
            .IsSecret = True,
            .ShowQr = False,
            .Warning = Localization.T("Пароль показан один раз. Потом его можно только сменить.")}
    End Function

    ''' <summary>K-10 / K-15 fallbacks: the value is the code (masked with IsSecret), no file answer.</summary>
    Friend Shared Function Link(handOver As LinkHandOver, name As String) As HandOverDialog
        If handOver Is Nothing Then Throw New ArgumentNullException(NameOf(handOver))
        Return New HandOverDialog("dlg-link", ExchangePublishText.LinkWindowTitle(name),
                                  ExchangePublishText.LinkWindowNote(), Function() handOver.Code) With {
            .Width = DialogWidth.Medium,
            .IsSecret = True,
            .ShowQr = True,
            .SaveFileName = Nothing,
            .HelpSurface = "exchange-link"}
    End Function

End Class
