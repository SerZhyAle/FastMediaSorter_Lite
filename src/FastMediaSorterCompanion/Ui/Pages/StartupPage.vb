Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Linq
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>W1 «Запуск и оформление» (structure/sm-settings.md section 1, ticket FMSWIN-0401 slice 12-B).
''' One header-less group: logon behaviour, the viewer (or, without one, the app-commands switch), theme, language.</summary>
Friend NotInheritable Class StartupPage

    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode("startup", Localization.T("Запуск и оформление"), "app.settings") With {
            .Purpose = Localization.T("Запуск менеджера, тема и язык интерфейса."),
            .IdentityInk = "settingsNavGeneral",
            .HelpId = "share-main.startup",
            .Content = Function() CType(Build(ctx), PageContent)}
    End Function

    ''' <summary>The repair of autostartState and the row managerSchedAutostart of spec 14: one command object.</summary>
    Friend Shared Function TurnOnAutostartCommand(ctx As ManagerPageContext) As KitCommand
        Return New KitCommand("startup.autostart.on", Localization.T("Включить автозапуск"),
            Async Function(c)
                If ctx.Startup.SetAutostart(True) Then SettingsChangedNotice.Raise()
                Await c.Session.RefreshAsync()
            End Function) With {
            .Glyph = "action.autostart",
            .CanRun = Function(c) Not ctx.IsPackaged}
    End Function

    Private Shared Function Build(ctx As ManagerPageContext) As SettingsPage
        Dim st As StartupSnapshot = ctx.Startup
        Dim packaged As Boolean = ctx.IsPackaged
        Dim hasViewer As Boolean = ctx.HasPart("viewer")
        Dim autostartText As String = Localization.T("Запускает менеджер после входа в Windows. Не меняет режим службы.")
        If ctx.NetworkServiceHost Then
            autostartText &= Environment.NewLine & HostingText.Intro(ServerFeatures.ServerHostMode.SystemService)
        End If
        Dim viewerCaption As String = Localization.TF("Открыть {0}", ProductNames.ShortLegacy)

        Dim rows As SettingBase() = {
            New BoolSetting("chkAutostart", Localization.T("Запускать при входе в Windows")) With {
                .Description = autostartText,
                .Glyph = "system.power",
                .Availability = Function() If(ctx.IsPackaged,
                    Availability.Restricted(Localization.T("Автозапуском управляет Windows (пакет из Store).")),
                    Availability.Ready),
                .Read = Function() st.AutostartOn,
                .Write = Sub(v)
                             If st.SetAutostart(v) Then SettingsChangedNotice.Raise()
                         End Sub,
                .DefaultValue = Function() False},
            New StateSetting("autostartState", "") With {
                .State = Function() If(st.AutostartNote.Length > 0,
                                       Availability.Broken(st.AutostartNote, ctx.TurnOnAutostart),
                                       Availability.Ready),
                .Text = Function() st.AutostartNote,
                .Tone = Function() Tone.Danger,
                .VisibleWhen = Function() Not packaged AndAlso st.AutostartNote.Length > 0},
            New BoolSetting("chkOpenOnStart", Localization.T("Открывать окно менеджера при запуске")) With {
                .Description = Localization.T("Запуск вручную всегда открывает окно. Без галочки запуск от другой программы оставляет только значок рядом с часами - окно открывается двойным щелчком по нему. С галочкой окно открывается сразу."),
                .Key = "Share_OpenWindowOnStartup",
                .Read = Function() st.OpenWindowOnStart,
                .Write = Sub(v)
                             If st.SetOpenWindowOnStartup(v) Then SettingsChangedNotice.Raise()
                         End Sub,
                .DefaultValue = Function() False},
            New ActionSetting("openViewer", Localization.T("Просмотрщик")) With {
                .Description = Localization.T("Запускает просмотрщик из той же установки."),
                .Part = "viewer",
                .Commands = New KitCommand() {
                    New KitCommand("startup.openViewer", viewerCaption,
                        Function(c)
                            If Not ViewerLauncher.Launch() Then
                                c.Session.Notify(Localization.TF("{0} не найден рядом.", ProductNames.ShortLegacy), Tone.Warning)
                            End If
                            Return Task.CompletedTask
                        End Function) With {
                        .Glyph = "nav.open-external",
                        .CanRun = Function(c) st.ViewerPath.Length > 0}}},
            New BoolSetting("appCommands", Localization.T("Разрешить команды от других программ")) With {
                .Description = Localization.T("Безопасные команды (commands, version, status, show, quit) работают всегда. Команды, затрагивающие файлы, экран, буфер обмена или сеть, выполняются только при включённой настройке. Изменить её можно здесь или командой setup на этом компьютере."),
                .Key = "AllowAppCommands",
                .VisibleWhen = Function() Not hasViewer,
                .Read = Function() st.AppCommandsAllowed,
                .Write = Sub(v) st.SetAppCommandsAllowed(v),
                .DefaultValue = Function() False},
            New ChoiceSetting("cmbTheme", Localization.T("Тема оформления")) With {
                .Description = Localization.T("Светлая, тёмная или как в Windows - для всех окон просмотрщика и менеджера общего доступа."),
                .Glyph = "app.theme",
                .Key = "UiTheme",
                .Style = ChoiceStyle.Radio,
                .Choices = Function() New ChoiceItem() {
                    New ChoiceItem(ThemeModes.ToSetting(ThemeMode.System), Localization.T("Как в системе")),
                    New ChoiceItem(ThemeModes.ToSetting(ThemeMode.Light), Localization.T("Светлая")),
                    New ChoiceItem(ThemeModes.ToSetting(ThemeMode.Dark), Localization.T("Тёмная"))},
                .Read = Function() st.GetTheme(),
                .Write = Sub(v) st.SetTheme(v),
                .DefaultValue = Function() ThemeModes.ToSetting(ThemeMode.System)},
            New ChoiceSetting("cmbLanguage", Localization.T("Язык интерфейса")) With {
                .Description = Localization.T("Меняет язык окон просмотрщика и менеджера общего доступа. Применяется сразу."),
                .Key = "UiLanguage",
                .Choices = Function() Enumerable.Range(0, Localization.Codes.Length).
                    Select(Function(i) New ChoiceItem(Localization.Codes(i), Localization.Names(i))).ToArray(),
                .Read = Function() st.GetLanguage(),
                .Write = Sub(v) st.SetLanguage(v)}}

        Return New SettingsPage With {
            .ShowRowCounts = False,
            .Groups = New SettingGroup() {
                New SettingGroup("startup", "") With {.Collapsible = False, .Rows = rows}},
            .Refresh = Function(ct) Task.Run(Sub() st.Reload(), ct),
            .RefreshEvery = TimeSpan.Zero}
    End Function

End Class
