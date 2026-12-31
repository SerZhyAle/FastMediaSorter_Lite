Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page exchange-clipboard (ticket FMSWIN-0402, slice 13-H; structure/sm-account.md section 3).</summary>
Friend NotInheritable Class ClipboardPage

    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode("exchange-clipboard", Localization.T("Буфер обмена"), "content.server-clipboard") With {
            .IdentityInk = "settingsNavRecipients",
            .Purpose = Localization.T("Отправка буфера обмена на сервер и получение его на другом устройстве; папки для полученных файлов и тикетов."),
            .Part = "exchange-account",
            .HelpId = "share-settings.exchange-clipboard",
            .Keywords = New String() {Localization.T("буфер"), Localization.T("тикет"), Localization.T("ярлык")},
            .Availability = Function() If(ctx.ClipboardAnyAccount(), Availability.Ready, Availability.Absent),
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ManagerPageContext) As SettingsPage
        Dim m As ClipboardPageModel = ctx.Clipboard
        Return New SettingsPage With {
            .ShowRowCounts = False,
            .Subscribe = Function(changed) ctx.SubscribeClipboard(changed),
            .Groups = New SettingGroup() {ClipboardGroup(ctx, m), ReceivedGroup(ctx)}}
    End Function

    ' ---- group clipboard ----------------------------------------------------------------------------------

    Private Shared Function ClipboardGroup(ctx As ManagerPageContext, m As ClipboardPageModel) As SettingGroup
        Dim busy As Func(Of CommandContext, String) =
            Function(c) If(m.IsBusy(), Localization.T("Идёт другая операция. Дождитесь её окончания."), Nothing)
        Return New SettingGroup("clipboard", Localization.T("Отправка и получение")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {
                New InfoSetting("clip-where", Localization.T("Куда уходит буфер")) With {
                    .Value = Function() ctx.ClipboardBlockTitle()},
                New InfoSetting("clip-guard", Localization.T("Что отправляется")) With {
                    .Value = Function() Localization.T("Отправляется ровно то, что лежит в буфере обмена в этот момент, в том числе скопированный пароль: программа ничего не проверяет, не фильтрует и не скрывает.")},
                New InfoSetting("clip-formats", Localization.T("В каком виде")) With {
                    .Value = Function() Localization.T("Скопированный диапазон ячеек или фрагмент страницы уходит как картинка, если программа положила в буфер и картинку: сначала один файл, затем картинка, затем текст.")},
                New InfoSetting("clip-drive-note", DriveChannelText.PageTitle()) With {
                    .Value = Function() DriveChannelText.PrivacyNote(),
                    .VisibleWhen = Function() ctx.ClipboardDriveIsOn()},
                New InfoSetting("clip-size", Localization.T("Размер буфера")) With {
                    .Description = Localization.T("Показывает, сколько занимает значение, которое сейчас лежит на сервере. Измеряется только кнопкой «Обновить»."),
                    .Value = Function() m.SizeText},
                New InfoSetting("clip-last", Localization.T("Последняя передача")) With {
                    .Value = Function() If(m.IsBusy(), m.ProgressText, If(m.LastResult Is Nothing, "", m.LastResult.Text)),
                    .Tone = Function() If(Not m.IsBusy() AndAlso m.LastResult IsNot Nothing AndAlso Not m.LastResult.Succeeded,
                                          Tone.Danger, Tone.Neutral),
                    .VisibleWhen = Function() m.IsBusy() OrElse m.LastResult IsNot Nothing}},
            .Commands = New KitCommand() {
                New KitCommand("clip-send", ctx.ClipboardActionText(isSend:=True), Function(c) m.RunAsync(True)) With {
                    .LiveCaption = Function() ctx.ClipboardActionText(isSend:=True),
                    .Glyph = "action.upload", .Rank = CommandRank.Primary, .DisabledReason = busy},
                New KitCommand("clip-get", ctx.ClipboardActionText(isSend:=False), Function(c) m.RunAsync(False)) With {
                    .LiveCaption = Function() ctx.ClipboardActionText(isSend:=False),
                    .Glyph = "action.download", .DisabledReason = busy},
                New KitCommand("clip-refresh", Localization.T("Обновить"),
                    Async Function(c)
                        Await m.MeasureAsync(c.Session.Cancel)
                        If m.MeasureFailure.Length > 0 Then
                            c.Session.Notify(m.MeasureFailure, Tone.Danger)
                        End If
                        Await c.Session.RefreshAsync()
                    End Function) With {
                    .Glyph = "action.refresh", .DisabledReason = busy}}}
    End Function

    ' ---- group received -----------------------------------------------------------------------------------

    Private Shared Function ReceivedGroup(ctx As ManagerPageContext) As SettingGroup
        Dim configured As Func(Of Boolean) = Function() If(ctx.AccountStatus()?.Configured, False)
        Dim tickets As TicketReceiveSettings = ctx.TicketSettings
        Return New SettingGroup("received", Localization.T("Полученное")) With {
            .InitiallyOpen = True,
            .Description = Localization.T("Куда кладутся файлы и тикеты, которые пришли с других устройств."),
            .Rows = New SettingBase() {
                New PathSetting("rcv-folder", Localization.T("Папка для полученных файлов")) With {
                    .PathKind = PathKind.Folder, .MustExist = False, .Key = "Share_ClipboardReceivedFolder",
                    .Description = Localization.T("Пусто: файлы сохраняются в папку «Загрузки»."),
                    .Read = Function() ctx.ReadClipboardReceivedFolder(),
                    .Write = Sub(v) ctx.WriteClipboardReceivedFolder(v),
                    .Validate = Function(v) If(ClipboardSettings.IsUsableFolderText(v), Nothing,
                                               Localization.T("Укажите полный путь к папке или оставьте поле пустым."))},
                New InfoSetting("rcv-note", Localization.T("Что приходит без вопроса")) With {
                    .Value = Function() Localization.T("Полученный файл сохраняется в эту папку без вопросов и сразу кладётся в буфер обмена; полученные текст и картинка только кладутся в буфер.")},
                New ActionSetting("rcv-shortcuts", Localization.T("Ярлыки на рабочем столе")) With {
                    .Description = Localization.T("Два ярлыка на рабочем столе: отправить и получить буфер обмена одним щелчком, без окна."),
                    .Availability = Function() If(ctx.IsPackaged,
                        Availability.Off(Localization.T("В версии из Microsoft Store ярлыков нет: используйте кнопки в окне и пункты меню значка рядом с часами."), Nothing),
                        Availability.Ready),
                    .Commands = New KitCommand() {
                        New KitCommand("rcv-make-shortcuts", Localization.T("Создать ярлыки на рабочем столе.."),
                                       Function(c) MakeShortcutsAsync(ctx, c)) With {.Glyph = "action.create-shortcut"}}},
                New PathSetting("rcv-ticket-folder", Localization.T("Папка входящих тикетов")) With {
                    .PathKind = PathKind.Folder, .MustExist = True, .Key = "Share_TicketInboxFolder",
                    .Read = Function() tickets.InboxFolder(),
                    .Write = Sub(v) tickets.SetInboxFolder(v),
                    .Validate = Function(v) TicketFolderRefusal(v, tickets),
                    .VisibleWhen = configured},
                New BoolSetting("rcv-ticket-enabled", Localization.T("Принимать тикеты с телефона")) With {
                    .Key = "Share_TicketReceiveEnabled",
                    .Description = Localization.T("Тикеты с телефона приходят в эту папку через ваш сервер обмена. Сервер хранит их запечатанными и не может прочитать; компьютер проверяет каждый файл, кладёт тикет в папку и отправляет телефону результат."),
                    .Read = Function() tickets.IsEnabled(),
                    .Write = Sub(v) tickets.SetEnabled(v),
                    .DefaultValue = Function() False,
                    .EnabledWhen = Function() Path.IsPathFullyQualified(If(tickets.InboxFolder(), "")),
                    .DisabledReason = Function() Localization.T("Сначала выберите папку входящих тикетов."),
                    .VisibleWhen = configured}}}
    End Function

    ''' <summary>Text rule only (no I/O in Validate); the existence check is the kit's MustExist (R-14).</summary>
    Friend Shared Function TicketFolderRefusal(v As String, tickets As TicketReceiveSettings) As String
        If String.IsNullOrEmpty(v) Then
            Return If(tickets.IsEnabled(), Localization.T("Сначала выключите приём тикетов."), Nothing)
        End If
        If Not Path.IsPathFullyQualified(v) Then Return Localization.T("Папка не найдена или не отвечает. Выберите другую.")
        Return Nothing
    End Function

    Private Shared Function MakeShortcutsAsync(ctx As ManagerPageContext, c As CommandContext) As Task
        Dim r = ctx.CreateDesktopClipboardShortcuts(ctx.ClipboardActionText(True), ctx.ClipboardActionText(False))
        AppFileLogger.WriteLine("Clipboard shortcuts: created=" & r.Created & " existing=" & r.Existing & " failed=" & r.Failed)
        If r.Failed > 0 Then
            c.Session.Notify(Localization.T("Не удалось создать ярлыки на рабочем столе."), Tone.Danger)
        ElseIf r.Created > 0 Then
            c.Session.Notify(Localization.TF("Создано ярлыков на рабочем столе: {0}.", r.Created), Tone.Ok)
        Else
            c.Session.Notify(Localization.T("Ярлыки уже есть на рабочем столе."))
        End If
        Return Task.CompletedTask
    End Function

End Class
