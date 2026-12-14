Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports Sza.UiKit.Model

''' <summary>W3 «Сервер обмена» (structure/sm-server.md 1). FMSWIN-0393 stages 15-B..I / FMSWIN-0474.</summary>
Friend NotInheritable Class ServerWindowSpec
    Private Sub New()
    End Sub

    Friend Const WindowId As String = "exchange-server"

    ''' <summary>Tray hook for jump-main so opening share-main uses the tray's single opener; Nothing in fixtures/tests.</summary>
    Friend Shared Property OpenShareManager As Action

    Friend Shared Function Build(ctx As ManagerPageContext) As WindowSpec
        Dim remoteOnly As Boolean = ctx IsNot Nothing AndAlso ctx.Server IsNot Nothing AndAlso Not ctx.Server.LocalInstalled
        Return New WindowSpec(WindowId, Function() Localization.T("Сервер обмена"), Function() Tree(ctx)) With {
            .Kind = WindowKind.Shell,
            .Modal = False,
            .DefaultWidth = 1020,
            .DefaultHeight = 680,
            .MinWidth = 840,
            .MinHeight = 520,
            .FirstPage = If(remoteOnly, RemoteExchangePage.PageId, ExchangePage.PageId),
            .PlacementKey = SettingsRoutes.BoundsKey(SettingsDestination.ExchangeServer),
            .ContextKey = SettingsRoutes.ContextKey(SettingsDestination.ExchangeServer),
            .HelpSurface = "exchange-server-settings",
            .Searchable = True,
            .Aliases = New Dictionary(Of String, String)(StringComparer.Ordinal) From {
                {"advanced", "exchange-network"},
                {"configuration", "exchange-network"},
                {"service", "exchange-network"},
                {"accounts", "exchange-accounts"},
                {"devices", "exchange-devices"},
                {"invitations", "exchange-invitations"},
                {"remote-admin", ExchangeRemoteAdminPage.PageId},
                {"exchangeServiceTitle", "exchange.service.state"}}}
    End Function

    Private Shared Function Tree(ctx As ManagerPageContext) As NavTree
        If ctx IsNot Nothing AndAlso ctx.Server IsNot Nothing AndAlso Not ctx.Server.LocalInstalled Then
            Return NavTree.[Single](RemoteExchangePage.Node(ctx))
        End If
        Dim jumps As New NavSection("jumps", Localization.T("Переход")) With {
            .Entries = New NavEntry() {
                New JumpNode("jump-main", Localization.T("Открыть менеджер общего доступа"), "nav.open-external",
                             Sub(s As IPageSession)
                                 If OpenShareManager IsNot Nothing Then
                                     OpenShareManager.Invoke()
                                 Else
                                     s.OpenWindow("share-main", "overview")
                                 End If
                             End Sub) With {.TargetWindow = "share-main"}}}
        Dim local As New NavSection("local", Localization.T("Сервер на этом ПК")) With {
            .Entries = New NavEntry() {
                ExchangePage.Node(ctx),
                ExchangeNetworkPage.Node(ctx),
                ExchangeAccountsPage.Node(ctx),
                ExchangeDevicesPage.Node(ctx),
                ExchangeInvitationsPage.Node(ctx),
                ExchangeRemoteAdminPage.Node(ctx)}}
        Dim remote As New NavSection("remote", Localization.T("Другой сервер")) With {
            .Entries = New NavEntry() {RemoteExchangePage.Node(ctx)}}
        Return New NavTree With {.Sections = New NavSection() {local, remote, jumps}}
    End Function

    ''' <summary>Dialog scenes declared by W3 (confirm dialogs here; 15-G / FMSWIN-0473 appends D4-D8 scenes).</summary>
    Friend Shared Function Dialogs(ctx As ManagerPageContext) As DialogScene()
        Return New DialogScene() {
            ConfirmScene("exchange.cert.import.confirm", ExchangeAdminText.ImportCertificateButton(), ExchangeAdminText.ImportCertificateQuestion(),
                         "import", Localization.T("Заменить"), AnswerRole.Destructive),
            ConfirmScene("exchange.cert.replace.confirm", ExchangeAdminText.ReplaceCertificateButton(), ExchangeAdminText.ReplaceCertificateQuestion(),
                         "replace", Localization.T("Заменить"), AnswerRole.Destructive),
            ConfirmScene("exchange.service.fw.remove.confirm", ExchangeText.FirewallRemoveButton(), ExchangeText.FirewallRemoveQuestion(),
                         "remove", Localization.T("Удалить"), AnswerRole.Destructive),
            ConfirmScene("exchange.service.stop.confirm", Localization.T("Остановить службу"), ExchangeText.ServiceNote(True),
                         "stop", Localization.T("Остановить службу"), AnswerRole.Destructive),
            ConfirmScene("exchange.service.register.confirm", ExchangeText.RegisterButton(), ExchangeText.RegisterQuestion(),
                         "register", ExchangeText.RegisterButton(), AnswerRole.Affirmative, Tone.Info),
            ConfirmScene("exchange.service.remove.confirm", ExchangeText.RemoveServiceButton(), ExchangeText.RemoveServiceQuestion(),
                         "remove", Localization.T("Удалить"), AnswerRole.Destructive),
            ConfirmScene("exchange.accounts.remove.confirm", ExchangeAdminText.RemoveAccountButton(), ExchangeAdminText.RemoveAccountQuestion("alice"),
                         "remove", Localization.T("Удалить"), AnswerRole.Destructive),
            ConfirmScene("exchange.devices.revoke.confirm", Localization.T("Отозвать устройство.."), ExchangeAdminText.RevokeDeviceQuestion("Home PC"),
                         "revoke", Localization.T("Отозвать"), AnswerRole.Destructive),
            ConfirmScene("exchange.devices.unpublish.confirm", ExchangeAdminText.UnpublishResourceButton(), ExchangeAdminText.UnpublishResourceConfirm("Family Photos"),
                         "unpublish", ExchangeAdminText.UnpublishResourceButton(), AnswerRole.Destructive),
            ConfirmScene("exchange.devices.stopbroadcast.confirm", ExchangeAdminText.StopBroadcastButton(), ExchangeAdminText.StopBroadcastConfirm("bro-1"),
                         "stop", ExchangeAdminText.StopBroadcastButton(), AnswerRole.Destructive),
            ConfirmScene("exchange.devices.clearclip.confirm", ExchangeAdminText.ClearClipboardButton(), ExchangeAdminText.ClearClipboardConfirm("alice"),
                         "clear", ExchangeAdminText.ClearClipboardButton(), AnswerRole.Destructive),
            ConfirmScene("exchange.reg.shared.off.confirm", Localization.T("Общий пароль приглашения"),
                         Localization.T("Отключить общий пароль приглашения? Новые регистрации по нему станут невозможны."),
                         "disable", Localization.T("Выключить"), AnswerRole.Destructive),
            ConfirmScene("exchange.inv.withdraw.confirm", Localization.T("Отозвать приглашение"),
                         Localization.T("Отозвать выбранное приглашение? Код перестанет действовать."),
                         "withdraw", Localization.T("Отозвать"), AnswerRole.Destructive)}.
            Concat(ServerDialogs.Scenes(ctx)).
            ToArray()
    End Function

    Private Shared Function ConfirmScene(id As String, title As String, message As String,
                                         actionId As String, actionCaption As String, role As AnswerRole,
                                         Optional severity As Tone = Tone.Warning) As DialogScene
        Return New DialogScene(id, WindowId,
                               Function(state) New QuestionDialog(id, title, message) With {
                                   .Severity = severity,
                                   .Answers = New DialogAnswer() {
                                       New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                                       New DialogAnswer(actionId, actionCaption, role)}}) With {
            .States = New String() {"default"}}
    End Function
End Class
