Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>W1 «Хостинг» (structure/sm-settings.md section 3, ticket FMSWIN-0401 slice 12-D2).
''' Two groups: current status and Windows service management.</summary>
Friend NotInheritable Class HostingPage

    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode("hosting", Localization.T("Хостинг"), "system.service") With {
            .Purpose = Localization.T("Режим работы и служба общего доступа."),
            .IdentityInk = "settingsNavStorage",
            .HelpId = "share-main.hosting",
            .Part = "sharing",
            .Availability = Function() If(ctx.ServerFeaturesOn AndAlso ctx.WorkerAvailable AndAlso
                                          ctx.HostingProbe IsNot Nothing AndAlso
                                          (ctx.HostingProbe.CanSwitch OrElse ctx.HostingProbe.Installed),
                                          Availability.Ready,
                                          Availability.Absent),
            .Content = Function() CType(Build(ctx), PageContent)}
    End Function

    Private Shared Function Build(ctx As ManagerPageContext) As SettingsPage
        Dim p As Func(Of HostingProbe) = Function() ctx.HostingProbe

        Dim statusRows As SettingBase() = {
            New InfoSetting("hostMode", "") With {
                .Value = Function() HostingText.HostModeLine(p().Mode),
                .Tone = Function() Tone.Neutral},
            New InfoSetting("hostIntro", Localization.T("Хостинг")) With {
                .Value = Function() HostingText.Intro(p().Mode),
                .Tone = Function() Tone.Neutral},
            New StateSetting("liveHost", "") With {
                .Text = Function() HostingText.LiveHostLine(p().Serving, p().Answering),
                .Tone = Function() If(p().Answering, Tone.Ok, Tone.Danger),
                .Busy = Function() ctx.HostingProbeBusy},
            New StateSetting("serviceState", "") With {
                .Text = Function() HostingText.ServiceStateLine(p().State),
                .Tone = Function() If(p().State = ServiceControl.ServiceState.Running, Tone.Ok, Tone.Neutral)},
            New StateSetting("serving", "") With {
                .Text = Function() HostingText.ServingLine(p().Running, p().RootCount),
                .Tone = Function() If(p().Running, Tone.Ok, Tone.Neutral),
                .Busy = Function() ctx.HostingProbeBusy},
            New InfoSetting("stateStore", Localization.T("Папка")) With {
                .Value = Function() HostingText.StateStoreLine(p().DataDir),
                .Tone = Function() Tone.Neutral}}

        Dim trustCmd As New KitCommand("hosting.trust", ShareText.TrustLinkText(),
            Async Function(c)
                Dim r As AddressOpenResult = AddressOpener.OpenTrustPage()
                If Not r.Opened Then
                    Await c.Session.ShowAsync(HelpPage.LinkFailed(r.ManualAddress))
                End If
            End Function) With {
            .Glyph = "nav.open-external"}

        Dim serviceRows As SettingBase() = {
            New InfoSetting("manageUnavailable", Localization.T("Сведения")) With {
                .Value = Function() HostingText.ManageUnavailable(),
                .Tone = Function() Tone.Neutral,
                .VisibleWhen = Function() p().Installed AndAlso Not p().CanManage},
            New ActionSetting("switchToService", ServiceCommands.TitleOf(ServiceCommandKind.Switch)) With {
                .Description = Localization.T("Служба стартует вместе с Windows и раздаёт папки, даже когда в систему никто не вошёл. Перед запуском вы увидите, что именно изменится."),
                .VisibleWhen = Function() Not p().Installed AndAlso p().CanSwitch,
                .Commands = New KitCommand() {ServiceCommands.Switch(p)}},
            New ActionSetting("returnToUser", ServiceCommands.TitleOf(ServiceCommandKind.ReturnToUser)) With {
                .Description = Localization.T("Служба будет удалена, раздачу снова возьмёт эта программа. Ключ узла сохраняется, телефоны подключаться заново не придётся."),
                .VisibleWhen = Function() p().Installed AndAlso p().CanManage AndAlso p().IsOrdinary,
                .Commands = New KitCommand() {ServiceCommands.ReturnToUser()}},
            New ActionSetting("returnToUserPage", ServiceCommands.TitleOf(ServiceCommandKind.ReturnToUser)) With {
                .Description = Localization.T("Пользовательская редакция ставится отдельно: откроется её страница на сайте. Эта программа сама ничего не скачивает и не запускает."),
                .VisibleWhen = Function() p().Installed AndAlso Not (p().CanManage AndAlso p().IsOrdinary),
                .Commands = New KitCommand() {ServiceCommands.OpenServerPage("returnToUserPage", HostingText.ReturnToUserButton(), "nav.back")}},
            New ActionSetting("startService", ServiceCommands.TitleOf(ServiceCommandKind.Start)) With {
                .Description = Localization.T("Запускает установленную службу, чтобы она снова раздавала папки."),
                .VisibleWhen = Function() p().Installed AndAlso p().CanManage AndAlso Not p().Serving,
                .Commands = New KitCommand() {ServiceCommands.Start()}},
            New ActionSetting("stopService", ServiceCommands.TitleOf(ServiceCommandKind.Stop)) With {
                .Description = Localization.T("Раздача папок прекращается, пока служба не запущена снова. Настройки, ключ узла и список папок не меняются."),
                .VisibleWhen = Function() p().Installed AndAlso p().CanManage AndAlso p().Serving,
                .Commands = New KitCommand() {ServiceCommands.Stop()}},
            New ActionSetting("restartService", ServiceCommands.TitleOf(ServiceCommandKind.Restart)) With {
                .Description = Localization.T("Нужно после изменений, которые служба читает только при запуске. Раздача прервётся на несколько секунд."),
                .VisibleWhen = Function() p().Installed AndAlso p().CanManage,
                .Commands = New KitCommand() {ServiceCommands.Restart()}},
            New ActionSetting("repairService", ServiceCommands.TitleOf(ServiceCommandKind.Repair)) With {
                .Description = Localization.T("Заново ставит рабочую копию, регистрирует службу и создаёт правило брандмауэра для неё, затем перезапускает службу. Нужно, когда служба повреждена или порт закрыт."),
                .VisibleWhen = Function() p().Installed AndAlso p().CanManage,
                .Commands = New KitCommand() {ServiceCommands.Repair(0)}},
            New ActionSetting("grantRoots", ServiceCommands.TitleOf(ServiceCommandKind.Grant)) With {
                .Description = HostingText.AccountNote(),
                .VisibleWhen = Function() p().Installed AndAlso p().CanManage AndAlso p().RootCount > 0,
                .Commands = New KitCommand() {ServiceCommands.Grant(p)}},
            New ActionSetting("removeRole", ServiceCommands.TitleOf(ServiceCommandKind.Remove)) With {
                .Description = HostingText.RemoveNote(),
                .VisibleWhen = Function() p().Installed AndAlso p().CanManage,
                .Commands = New KitCommand() {ServiceCommands.Remove()}}}

        Return New SettingsPage With {
            .ShowRowCounts = False,
            .Groups = New SettingGroup() {
                New SettingGroup("status", Localization.T("Текущее состояние")) With {
                    .InitiallyOpen = True,
                    .Rows = statusRows},
                New SettingGroup("service", Localization.T("Служба Windows")) With {
                    .InitiallyOpen = True,
                    .Rows = serviceRows,
                    .Commands = New KitCommand() {trustCmd}}},
            .Refresh = Function(ct) RefreshProbeAsync(ctx, ct),
            .RefreshEvery = TimeSpan.Zero}
    End Function

    Private Shared Async Function RefreshProbeAsync(ctx As ManagerPageContext, ct As CancellationToken) As Task
        If ctx.IsFixture Then Return
        ctx.HostingProbeBusy = True
        Try
            Dim probe As HostingProbe = Await Task.Run(Function() HostingProbe.Take(HostingProbe.ReadLive(), ctx.LastStatus), ct)
            If Not ct.IsCancellationRequested Then ctx.HostingProbe = probe
        Finally
            ctx.HostingProbeBusy = False
        End Try
    End Function

End Class
