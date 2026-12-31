Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>W1 «Диски FileDO» (structure/sm-folders.md section 4).</summary>
Friend NotInheritable Class DisksPage

    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode("disks", Localization.T("Диски FileDO"), "content.disk-container") With {
            .IdentityInk = "settingsNavResources",
            .Purpose = Localization.T("Виртуальные диски FileDO (.fdd), которые телефон видит рядом с папками: подключить, открыть, закрыть, убрать, включить автозапуск."),
            .Part = "filedo",
            .HelpId = "share-disks",
            .Keywords = New String() {Localization.T("диск"), ".fdd", "FileDO", Localization.T("виртуальный диск"),
                                      Localization.T("монтирование"), Localization.T("автозапуск"), Localization.T("буква диска")},
            .Availability = Function() If(Not ctx.ServerFeaturesOn, Availability.Absent,
                                          If(ctx.DiskSharingSupported(), Availability.Ready,
                                             Availability.Broken(DiskSharing.UnavailableText(ctx.LastStatus), BrokenCommand(ctx)))),
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ManagerPageContext) As ListPage
        Dim src As DiskListSource = ctx.Disks
        Dim cmd As DiskCommands = ctx.DiskCommands
        Dim one As Func(Of CommandContext, SharedDisk) =
            Function(c) If(c.SelectedKeys.Count = 0, Nothing, src.Row(c.SelectedKeys(0)))
        Dim ready As Func(Of Boolean) = Function() ctx.DiskSharingSupported() AndAlso Not src.IsBusy

        Dim list As New ListSpec(Of SharedDisk)("disks.list", Function(d) d.ContainerId, Function(ct) ctx.LoadDisksAsync(ct)) With {
            .DefaultCommand = "disks.open",
            .MultiSelect = False,
            .Filter = False,
            .DetailsPlace = DetailsPlace.Below,
            .Sizing = ColumnSizing.Computed,
            .RowTone = Function(d) If(d.State = "failed", Tone.Danger, Tone.Neutral),
            .Same = Function(a, b) a.ContainerId = b.ContainerId AndAlso a.State = b.State AndAlso a.Holder = b.Holder AndAlso
                                   a.ReadOnly = b.ReadOnly AndAlso a.Autostart = b.Autostart AndAlso
                                   a.OpenHandles = b.OpenHandles AndAlso a.ErrorMessage = b.ErrorMessage,
            .Empty = Function() New EmptyState(Localization.T("Дисков в раздаче пока нет.")) With {
                .Detail = Localization.T("Подключите файл .fdd - телефон увидит его как отдельный ресурс рядом с папками."),
                .Command = AddCommand(ctx, ready)},
            .Columns = New ListColumn(Of SharedDisk)() {
                New ListColumn(Of SharedDisk)("name", Localization.T("Название"), Function(d) d.RootName) With {
                    .MinWidth = 130, .Weight = 1, .Required = True, .Trim = ColumnTrim.End},
                New ListColumn(Of SharedDisk)("state", Localization.T("Состояние"), Function(d) DiskText.StateText(d.State)) With {
                    .Weight = 0, .Priority = 1},
                New ListColumn(Of SharedDisk)("mode", Localization.T("Доступ"), Function(d) DiskText.ModeText(d)) With {
                    .Weight = 0, .Priority = 3},
                New ListColumn(Of SharedDisk)("holder", Localization.T("Владелец"), Function(d) DiskText.HolderText(d.Holder)) With {
                    .Weight = 0, .Priority = 2},
                New ListColumn(Of SharedDisk)("autostart", Localization.T("Автозапуск"),
                    Function(d) DiskText.AutostartText(d.Autostart, ctx.DiskSharingSupported("disk-autostart"))) With {
                    .Weight = 0, .Priority = 4, .Align = ColumnAlign.Center},
                New ListColumn(Of SharedDisk)("path", Localization.T("Файл"), Function(d) Localization.LtrValue(d.ContainerPath)) With {
                    .MinWidth = 220, .Weight = 3, .Trim = ColumnTrim.Middle, .LtrValue = True, .Priority = 5}},
            .Details = Function(d) DetailsOf(ctx, d),
            .Commands = New KitCommand() {
                RepairStateCommand(ctx, CommandRank.Normal),
                AddCommand(ctx, ready),
                New KitCommand("disks.open", Localization.T("Открыть.."),
                    Function(c) DiskOptionsDialog.OpenAsync(c.Session, ctx, DiskOptionsMode.Open, one(c))) With {
                    .NeedsSelection = True, .SingleSelection = True, .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                    .CanRun = Function(c) ready() AndAlso DiskOperations.CanOpen(one(c))},
                New KitCommand("disks.close", Localization.T("Закрыть диск"),
                    Async Function(c)
                        Await cmd.CloseAsync(one(c), force:=False)
                        Await c.Session.RefreshAsync()
                    End Function) With {
                    .NeedsSelection = True, .SingleSelection = True, .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                    .CanRun = Function(c) ready() AndAlso DiskOperations.CanClose(one(c)),
                    .Confirm = Function(c) Question("disk-close")},
                New KitCommand("disks.mounted", Localization.T("Смонтированный диск.."),
                    Function(c) MountedDiskDialog.OpenAsync(c.Session, ctx)) With {
                    .CanRun = Function(c) Not src.IsBusy},
                New KitCommand("disks.force", Localization.T("Принудительно закрыть.."),
                    Async Function(c)
                        Await cmd.CloseAsync(one(c), force:=True)
                        Await c.Session.RefreshAsync()
                    End Function) With {
                    .NeedsSelection = True, .SingleSelection = True, .Place = CommandPlace.More Or CommandPlace.RowMenu,
                    .CanRun = Function(c) ready() AndAlso DiskOperations.CanClose(one(c)),
                    .Confirm = Function(c) Question("disk-force-close")},
                New KitCommand("disks.autostart.on", Localization.T("Включить автозапуск.."),
                    Async Function(c)
                        Dim d As SharedDisk = one(c)
                        If d Is Nothing Then Return
                        If d.Encrypted Then
                            Await DiskOptionsDialog.OpenAsync(c.Session, ctx, DiskOptionsMode.Key, d)
                        Else
                            Await cmd.AutostartOnAsync(d, Nothing)
                            Await c.Session.RefreshAsync()
                        End If
                    End Function) With {
                    .NeedsSelection = True, .SingleSelection = True, .Place = CommandPlace.More Or CommandPlace.RowMenu,
                    .CanRun = Function(c)
                                  Dim d As SharedDisk = one(c)
                                  Return ready() AndAlso d IsNot Nothing AndAlso Not d.Autostart AndAlso ctx.DiskSharingSupported("disk-autostart")
                              End Function,
                    .DisabledReason = Function(c) AutostartReason(ctx, one(c), wantOn:=True),
                    .Confirm = Function(c) Question("disk-autostart-on")},
                New KitCommand("disks.autostart.off", Localization.T("Отключить автозапуск"),
                    Async Function(c)
                        Await cmd.AutostartOffAsync(one(c))
                        Await c.Session.RefreshAsync()
                    End Function) With {
                    .NeedsSelection = True, .SingleSelection = True, .Place = CommandPlace.More Or CommandPlace.RowMenu,
                    .CanRun = Function(c)
                                  Dim d As SharedDisk = one(c)
                                  Return ready() AndAlso d IsNot Nothing AndAlso d.Autostart AndAlso ctx.DiskSharingSupported("disk-autostart")
                              End Function,
                    .DisabledReason = Function(c) AutostartReason(ctx, one(c), wantOn:=False),
                    .Confirm = Function(c) Question("disk-autostart-off")},
                New KitCommand("disks.explorer", Localization.T("Показать в Проводнике"),
                    Function(c) ctx.OpenInExplorerAsync(If(one(c)?.MountPath, ""))) With {
                    .NeedsSelection = True, .SingleSelection = True, .Place = CommandPlace.More Or CommandPlace.RowMenu,
                    .CanRun = Function(c) c.SelectedKeys.Count > 0 AndAlso src.MountExists(c.SelectedKeys(0))},
                ManagerCommand(ctx),
                New KitCommand("disks.guide", Localization.T("Инструкция: диски FileDO"),
                    Function(c) OpenWeb(ShareLinks.FileDoDisksGuideUrl)) With {.Place = CommandPlace.More, .Glyph = "nav.open-external"},
                New KitCommand("disks.site", Localization.T("Сайт FileDO"),
                    Function(c) OpenWeb(ShareLinks.FileDoSiteUrl)) With {.Place = CommandPlace.More, .Glyph = "nav.open-external"},
                New KitCommand("disks.remove", Localization.T("Убрать"),
                    Async Function(c)
                        Await cmd.RemoveAsync(one(c))
                        Await c.Session.RefreshAsync()
                    End Function) With {
                    .Glyph = "action.delete", .Shortcut = "Delete", .Rank = CommandRank.Destructive,
                    .NeedsSelection = True, .SingleSelection = True, .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                    .CanRun = Function(c) ready(),
                    .Confirm = Function(c) Question("disk-remove")}}}

        Dim head As New SettingGroup("head", "") With {
            .Collapsible = False,
            .Rows = New SettingBase() {
                New StateSetting("disks.head.state", Localization.T("Диски FileDO")) With {
                    .Description = Localization.T("Диски FileDO (.fdd) раздаются по SFTP рядом с папками. Телефон видит только открытый диск: у закрытого диска нет файлов."),
                    .Text = Function() DiskText.HeadText(ctx.LastStatus, src).Text,
                    .Tone = Function() ToneOf(DiskText.HeadText(ctx.LastStatus, src).Tone),
                    .Busy = Function() src.IsBusy},
                New InfoSetting("disks.head.note", Localization.T("Как это работает")) With {
                    .Value = Function() Localization.T("Диски доступны по SFTP. Буква диска действует только в текущем сеансе Windows. Автозапуск настраивается отдельно.")}}}

        Return New ListPage With {
            .List = list,
            .Above = New SettingGroup() {head},
            .Subscribe = Function(changed) ctx.OnFoldersChanged(changed)}
    End Function

    Private Shared Function AddCommand(ctx As ManagerPageContext, ready As Func(Of Boolean)) As KitCommand
        Return New KitCommand("disks.add", Localization.T("Подключить .fdd.."),
            Function(c) DiskOptionsDialog.OpenAsync(c.Session, ctx, DiskOptionsMode.Add, Nothing)) With {
            .Glyph = "action.add", .Rank = CommandRank.Primary, .Shortcut = "Insert",
            .CanRun = Function(c) ready()}
    End Function

    Private Shared Function BrokenCommand(ctx As ManagerPageContext) As KitCommand
        Return If(ctx.CanRepairDiskState(), RepairStateCommand(ctx), ManagerCommand(ctx))
    End Function

    ''' <summary>Primary as the one button of the broken page; the list keeps «add» as its only primary command.</summary>
    Private Shared Function RepairStateCommand(ctx As ManagerPageContext,
                                               Optional rank As CommandRank = CommandRank.Primary) As KitCommand
        Return New KitCommand("disks.repair-state", Localization.T("Исправить доступ.."),
            Async Function(c)
                Dim job As New ProgressDialog("disk-repair-state",
                    Localization.T("Исправление доступа к папке дисков"),
                    Async Function(sink, ct)
                        sink.Report(Nothing, Localization.T("Исправляю доступ.."))
                        Dim r As ServiceControl.ManageResult = Await ServiceCommandRunner.RunAsync(
                            ServiceControl.ManageAction.RepairDiskState, Nothing, Nothing)
                        Return ServiceCommands.JobOf(r)
                    End Function) With {
                    .Width = DialogWidth.Narrow,
                    .CanCancel = False,
                    .CloseWhenDone = True}
                Await c.Session.RunAsync(job)
                Await ctx.RefreshDiskStatusAsync(CancellationToken.None)
                Await c.Session.RefreshAsync()
            End Function) With {
            .Glyph = "action.reconnect",
            .Rank = rank,
            .Place = CommandPlace.Bar,
            .Elevated = True,
            .Visible = Function() ctx.CanRepairDiskState(),
            .CanRun = Function(c) Not ctx.Disks.IsBusy,
            .Confirm = Function(c) RepairStateQuestion()}
    End Function

    Friend Shared Function RepairStateQuestion() As QuestionDialog
        Return New QuestionDialog("disk-repair-state",
            Localization.T("Исправить доступ к папке дисков?"),
            Localization.T("Служебная папка дисков FileDO осталась от другого режима работы и недоступна. Перенести её в сторону, чтобы диски снова заработали?")) With {
            .Detail = Localization.T("Windows запросит подтверждение администратора один раз. Сохранённые пароли режима службы останутся защищёнными и не откроются обычному пользователю - при необходимости программа спросит пароль заново."),
            .Severity = Tone.Warning,
            .Width = DialogWidth.Medium,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("repair", Localization.T("Исправить"), AnswerRole.Affirmative) With {.Elevated = True}}}
    End Function

    Private Shared Function ManagerCommand(ctx As ManagerPageContext) As KitCommand
        Return New KitCommand("disks.manager", Localization.T("Открыть менеджер дисков FileDO"),
            AddressOf LaunchManagerAsync) With {.Place = CommandPlace.More}
    End Function

    Private Shared Async Function LaunchManagerAsync(c As CommandContext) As Task
        Dim r As FileDoLaunchResult = FileDoDiskManager.Launch()
        If r <> FileDoLaunchResult.Started Then Await c.Session.ShowAsync(ManagerNotice(r))
    End Function

    ''' <summary>D1 5.6 rows 11 (Failed) and 12 (NotFound). Friend: FolderDialogScenes builds it (M23).</summary>
    Friend Shared Function ManagerNotice(r As FileDoLaunchResult) As QuestionDialog
        Return New QuestionDialog("disk-manager", Localization.T("Менеджер дисков FileDO"), DiskText.ManagerLaunchNotice(r)) With {
            .Severity = Tone.Info,
            .Answers = New DialogAnswer() {New DialogAnswer("ok", Localization.T("ОК"), AnswerRole.Affirmative) With {.IsDefault = True}}}
    End Function

    ''' <summary>D1 5.6 rows 4-8 by dialog id. Friend: FolderDialogScenes builds each one (M23).</summary>
    Friend Shared Function Question(id As String) As QuestionDialog
        Select Case id
            Case "disk-close"
                Return Ask(id, Localization.T("Закрыть диск?"),
                    Localization.T("Закрыть диск? Клиенты временно потеряют доступ к его содержимому. Открытые файлы будут ожидаться до 30 секунд."),
                    Tone.Warning, Localization.T("Закрыть диск"), AnswerRole.Affirmative)
            Case "disk-force-close"
                Return Ask(id, Localization.T("Принудительно закрыть диск?"),
                    Localization.T("Принудительно закрыть диск? Открытые файлы будут отключены, несохранённые данные могут быть потеряны."),
                    Tone.Danger, Localization.T("Принудительно закрыть"), AnswerRole.Destructive)
            Case "disk-remove"
                Return Ask(id, Localization.T("Убрать диск из раздачи?"),
                    Localization.T("Убрать диск из раздачи? Диск будет закрыт, автозапуск и сохранённый ключ будут удалены. Файл .fdd сохранится."),
                    Tone.Warning, Localization.T("Убрать"), AnswerRole.Destructive)
            Case "disk-autostart-on"
                Return Ask(id, Localization.T("Включить автозапуск диска?"),
                    Localization.T("Включить автозапуск диска вместе с сервером? Для зашифрованного диска пароль будет сохранён в защищённом хранилище Windows на этом ПК."),
                    Tone.Neutral, Localization.T("Включить"), AnswerRole.Affirmative)
            Case "disk-autostart-off"
                Return Ask(id, Localization.T("Отключить автозапуск диска?"),
                    Localization.T("Отключить автозапуск диска и удалить сохранённый ключ?"),
                    Tone.Warning, Localization.T("Отключить"), AnswerRole.Destructive)
            Case Else
                Throw New ArgumentOutOfRangeException(NameOf(id))
        End Select
    End Function

    ' Cancel is declared before Affirmative/Destructive for M21 AnswerRules.Order.
    Private Shared Function Ask(id As String, title As String, message As String, severity As Tone,
                                affirmative As String, role As AnswerRole) As QuestionDialog
        Return New QuestionDialog(id, title, message) With {
            .Severity = severity,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("do", affirmative, role)}}
    End Function

    ''' <summary>Why one of the two opposite autostart commands is disabled for this row (KIT_API 4.3).</summary>
    Private Shared Function AutostartReason(ctx As ManagerPageContext, d As SharedDisk, wantOn As Boolean) As String
        If Not ctx.DiskSharingSupported("disk-autostart") Then Return Localization.T("Эта версия сервера не поддерживает автозапуск дисков.")
        If d Is Nothing Then Return Nothing
        If wantOn AndAlso d.Autostart Then Return Localization.T("Автозапуск этого диска уже включён.")
        If Not wantOn AndAlso Not d.Autostart Then Return Localization.T("Автозапуск этого диска не включён.")
        Return Nothing
    End Function

    Private Shared Function DetailsOf(ctx As ManagerPageContext, d As SharedDisk) As SettingGroup()
        Return New SettingGroup() {
            New SettingGroup("details", "") With {
                .Collapsible = False,
                .Rows = New SettingBase() {
                    New InfoSetting("disks.det.path", Localization.T("Файл .fdd")) With {
                        .Value = Function() Localization.LtrValue(d.ContainerPath), .IsData = True},
                    New InfoSetting("disks.det.mount", Localization.T("Смонтирован как")) With {
                        .Value = Function() Localization.LtrValue(d.MountPath), .IsData = True,
                        .VisibleWhen = Function() Not String.IsNullOrEmpty(d.MountPath)},
                    New InfoSetting("disks.det.handles", Localization.T("Открытых файлов")) With {
                        .Value = Function() d.OpenHandles.ToString()},
                    New InfoSetting("disks.det.encrypted", Localization.T("Шифрование")) With {
                        .Value = Function() If(d.Encrypted, Localization.T("Да"), Localization.T("Нет"))},
                    New InfoSetting("disks.det.autostart", Localization.T("Автозапуск")) With {
                        .Value = Function() DiskText.AutostartDetail(d, ctx.DiskSharingSupported("disk-autostart"))},
                    New InfoSetting("disks.det.error", Localization.T("Сообщение диска")) With {
                        .Value = Function() DiskSharing.SafeError(d.ErrorMessage), .IsData = True,
                        .VisibleWhen = Function() Not String.IsNullOrEmpty(d.ErrorMessage)},
                    New StateSetting("disks.det.holder", Localization.T("Диск открыт в FileDO")) With {
                        .Text = Function() Localization.T("Сохраните изменения и закройте диск в FileDO - тогда его можно подключить здесь."),
                        .Tone = Function() Tone.Warning,
                        .Command = ManagerCommand(ctx),
                        .VisibleWhen = Function() DiskSharing.IsMountedByFileDo(d)}}}}
    End Function

    Private Shared Function OpenWeb(address As String) As Task
        NetworkInfo.OpenInBrowser(ShareLinks.FileDoLocalized(address))
        Return Task.CompletedTask
    End Function

    Private Shared Function ToneOf(name As String) As Tone
        Select Case name
            Case "Success" : Return Tone.Ok
            Case "Warning" : Return Tone.Warning
            Case "Danger" : Return Tone.Danger
            Case Else : Return Tone.Neutral
        End Select
    End Function

End Class
