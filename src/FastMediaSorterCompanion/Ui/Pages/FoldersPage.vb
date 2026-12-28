Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Linq
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>The page «Папки» of the main window: the shared folders (structure/sm-folders.md section 1).</summary>
Friend NotInheritable Class FoldersPage

    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        ' Which content the node carries is decided once per node build: the tree is built again when the window opens,
        ' on a language change and when the parts change.
        Dim content As Func(Of PageContent)
        If ctx.ServerFeaturesOn Then
            content = Function() Build(ctx)
        Else
            content = Function() FoldersGate.Build(ctx)
        End If
        Return New PageNode("folders", Localization.T("Папки"), "content.folder") With {
            .IdentityInk = "settingsNavResources",
            .Purpose = Localization.T("Папки этого ПК, которые телефон видит по сети. Отмеченная папка раздаётся; без отметки она остаётся в списке, но телефон её не видит."),
            .Part = "sharing",
            .HelpId = "share-main.folders",
            .Keywords = New String() {Localization.T("папки"), Localization.T("ресурсы"), Localization.T("раздача"),
                                      Localization.T("общий доступ"), "sftp", Localization.T("пароль"), "PIN"},
            .Availability = Function() If(ctx.ServerFeaturesOn,
                                          If(ctx.WorkerAvailable, Availability.Ready,
                                             Availability.Broken(ShareText.ServerEnableUnavailable(), Nothing)),
                                          Availability.Off(Localization.T("Функции сервера выключены"),
                                                           ServerEnableCommand.Create(ctx))),
            .Content = content}
    End Function

    Private Shared Function Build(ctx As ManagerPageContext) As ListPage
        Dim list As New ListSpec(Of FolderRow)(
            "folders.list",
            Function(r) r.HostPath.ToUpperInvariant(),
            Function(ct) ctx.LoadFoldersAsync(ct)) With {
            .DefaultCommand = "folders.edit",
            .MultiSelect = False,
            .DetailsPlace = DetailsPlace.Below,
            .CheckCaption = Localization.T("Раздаётся"),
            .Checked = Function(r) r.Served,
            .SetChecked = Sub(r, v) ctx.SetServedFromList(r, v),
            .RowTone = Function(r) If(r.ServiceBlocked OrElse r.NetworkInService, Tone.Danger, Tone.Neutral),
            .Same = Nothing,   ' «Состояние» also depends on the server, so equal row data must not keep the old cells
            .Empty = Function() New EmptyState(Localization.T("Папок для раздачи пока нет.")) With {
                .Detail = Localization.T("Откройте папки этого ПК на телефоне - по Wi-Fi или через интернет. Добавьте папку, отметьте её галочкой и включите общий доступ."),
                .Command = AddCommand(ctx, Localization.T("Добавьте первую папку.."))},
            .Columns = New ListColumn(Of FolderRow)() {
                New ListColumn(Of FolderRow)("folder", Localization.T("Папка"),
                    Function(r) Localization.LtrValue(r.HostPath)) With {
                    .MinWidth = 220, .Weight = 3, .Required = True, .Trim = ColumnTrim.Middle, .LtrValue = True},
                New ListColumn(Of FolderRow)("name", Localization.T("Название на телефоне"),
                    Function(r) If(String.IsNullOrEmpty(r.Name), FolderText.DisplayName(r.HostPath), r.Name)) With {
                    .MinWidth = 140, .Weight = 2, .Priority = 2},
                New ListColumn(Of FolderRow)("access", Localization.T("Доступ"),
                    Function(r) FolderText.AccessText(r.Params)) With {
                    .MinWidth = 120, .Weight = 0, .Priority = 3,
                    .Glyph = Function(r) If(r.Params IsNot Nothing AndAlso Not r.Params.IsWritable(), "status.locked", Nothing)},
                New ListColumn(Of FolderRow)("state", Localization.T("Состояние"),
                    Function(r) FolderText.StateText(r, ctx.ServerRuns)) With {
                    .MinWidth = 150, .Weight = 0, .Priority = 1,
                    .Tone = Function(r) ToneOf(FolderText.StateTone(r, ctx.ServerRuns))}},
            .Details = Function(r) DetailsOf(ctx, r),
            .Commands = New KitCommand() {
                AddCommand(ctx, Localization.T("Добавить..")),
                New KitCommand("folders.edit", Localization.T("Редактировать.."),
                    Function(c) ResourceParamsDialog.OpenAsync(c.Session, ctx, Selected(ctx, c), ResourceParamsMode.Edit)) With {
                    .Glyph = "action.edit", .NeedsSelection = True, .SingleSelection = True,
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu},
                New KitCommand("folders.more.phone", Localization.T("Подключить телефон"),
                    Function(c)
                        c.Session.Navigate("phone", "code")
                        Return Task.CompletedTask
                    End Function) With {.Place = CommandPlace.More},
                New KitCommand("folders.more.intake", Localization.T("Код с телефона.."),
                    Function(c)
                        c.Session.Navigate("phone", "intake")
                        Return Task.CompletedTask
                    End Function) With {.Place = CommandPlace.More},
                New KitCommand("folders.more.outside", Localization.T("Доступ извне.."),
                    Function(c) ctx.OpenOutsideAccessAsync(c.Session, Selected(ctx, c))) With {
                    .NeedsSelection = True, .SingleSelection = True,
                    .Availability = Function() ctx.PublishingAvailability(),
                    .Place = CommandPlace.More Or CommandPlace.RowMenu},
                New KitCommand("folders.more.explorer", Localization.T("Показать в Проводнике"),
                    Function(c) ctx.OpenInExplorerAsync(If(Selected(ctx, c)?.HostPath, ""))) With {
                    .NeedsSelection = True, .SingleSelection = True,
                    .CanRun = Function(c) c.SelectedKeys.Count > 0 AndAlso ctx.Folders.FolderFound(c.SelectedKeys(0)),
                    .Place = CommandPlace.More Or CommandPlace.RowMenu},
                New KitCommand("folders.remove", Localization.T("Убрать"),
                    Function(c) ctx.RemoveFolderAsync(c.Session, Selected(ctx, c))) With {
                    .Glyph = "action.delete", .Shortcut = "Delete", .Rank = CommandRank.Destructive,
                    .NeedsSelection = True, .SingleSelection = True,
                    .CanRun = Function(c) ctx.CanChangeFolders,
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                    .Confirm = Function(c)
                                   Dim row As FolderRow = Selected(ctx, c)
                                   Return If(row Is Nothing, Nothing, RemoveQuestion(ctx, row))
                               End Function}}}

        Dim head As New SettingGroup("head", "") With {
            .Collapsible = False,
            .Rows = New SettingBase() {
                New StateSetting("folders.head.state", Localization.T("Раздача")) With {
                    .Text = Function() ctx.FolderStateLine().Text,
                    .Tone = Function() ctx.FolderStateLine().Tone,
                    .Busy = Function() ctx.Folders.Busy OrElse (ctx.WorkerAvailable AndAlso Not ctx.Folders.StatusRead)},
                New BoolSetting("folders.head.serve", Localization.T("Общий доступ включён")) With {
                    .Description = Localization.T("Включает общий доступ к отмеченным папкам и выключает его. Телефоны подключаются, пока он включён. Чтобы включить, отметьте хотя бы одну папку в списке."),
                    .Read = Function() ctx.ServerRuns,
                    .Write = Sub(v) ctx.ToggleServingFromPage(v),
                    .EnabledWhen = Function() ctx.CanChangeFolders AndAlso
                                              (ctx.ServerRuns OrElse ctx.Folders.AnyServed OrElse ctx.HasExternalRoots),
                    .DisabledReason = Function() If(ctx.ServerRuns OrElse ctx.Folders.AnyServed OrElse ctx.HasExternalRoots, Nothing,
                                                    Localization.T("Сначала добавьте папку и отметьте её галочкой."))}}}

        Return New ListPage With {
            .List = list,
            .Above = New SettingGroup() {head},
            .Subscribe = Function(changed) ctx.OnFoldersChanged(changed)}
    End Function

    Private Shared Function AddCommand(ctx As ManagerPageContext, caption As String) As KitCommand
        Return New KitCommand("folders.add", caption,
            Function(c) ResourceParamsDialog.OpenAsync(c.Session, ctx, Nothing, ResourceParamsMode.Add)) With {
            .Glyph = "action.add", .Rank = CommandRank.Primary, .Shortcut = "Insert",
            .CanRun = Function(c) ctx.CanChangeFolders}
    End Function

    Private Shared Function Selected(ctx As ManagerPageContext, c As CommandContext) As FolderRow
        If c.SelectedKeys.Count = 0 Then Return Nothing
        Return ctx.Folders.Row(c.SelectedKeys(0))
    End Function

    ''' <summary>The question before «Убрать». Friend: FolderDialogScenes builds it for the probe.</summary>
    Friend Shared Function RemoveQuestion(ctx As ManagerPageContext, r As FolderRow) As QuestionDialog
        Dim detail As String = Localization.T("Файлы в папке останутся на месте. Телефоны перестанут её видеть, а её настройки (PIN, фильтры, папка назначения) будут удалены.")
        If FolderServeRules.WillStopServer(ctx.Folders.Rows, r.HostPath, ctx.ServerRuns, ctx.HasExternalRoots) Then
            detail = detail & Environment.NewLine & Localization.T("Это последняя отмеченная папка: раздача остановится.")
        End If
        Return New QuestionDialog("folders-remove", Localization.T("Убрать папку из раздачи?"),
                                  Localization.TF("Убрать папку «{0}» из раздачи?", Localization.LtrValue(r.HostPath))) With {
            .Detail = detail,
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("remove", Localization.T("Убрать"), AnswerRole.Destructive)}}
    End Function

    ''' <summary>The question before the last served folder of a running server is unticked.</summary>
    Friend Shared Function UntickLastQuestion(r As FolderRow) As QuestionDialog
        Return New QuestionDialog("folders-untick-last", Localization.T("Остановить раздачу?"),
                                  Localization.T("Это последняя отмеченная папка. Снять отметку и остановить раздачу? Подключённые телефоны будут отключены.")) With {
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("untick", Localization.T("Снять отметку"), AnswerRole.Destructive)}}
    End Function

    Private Shared Function DetailsOf(ctx As ManagerPageContext, r As FolderRow) As SettingGroup()
        Dim p As ShareRootParams = If(r.Params, New ShareRootParams())
        Return New SettingGroup() {
            New SettingGroup("details", "") With {
                .Collapsible = False,
                .Rows = New SettingBase() {
                    New InfoSetting("folders.det.path", Localization.T("Папка на этом ПК")) With {
                        .Value = Function() Localization.LtrValue(r.HostPath), .IsData = True},
                    New InfoSetting("folders.det.profile", Localization.T("Тип ресурса")) With {
                        .Value = Function() ProfileWords(p)},
                    New InfoSetting("folders.det.media", Localization.T("Типы файлов")) With {
                        .Value = Function() ResourceParamsDialog.MediaWords(p.MediaTypes),
                        .VisibleWhen = Function() p.MediaTypes.Count > 0},
                    New InfoSetting("folders.det.scan", Localization.T("Сканирование")) With {
                        .Value = Function() FolderText.ScanSentence(p)},
                    New InfoSetting("folders.det.pin", "PIN") With {
                        .Value = Function() If(String.IsNullOrEmpty(p.AccessPin), Localization.T("не задан"), Localization.T("задан"))},
                    New InfoSetting("folders.det.comment", Localization.T("Комментарий")) With {
                        .Value = Function() p.Comment, .IsData = True,
                        .VisibleWhen = Function() Not String.IsNullOrEmpty(p.Comment)},
                    New InfoSetting("folders.det.slide", Localization.T("Слайд-шоу")) With {
                        .Value = Function() Localization.TF("{0} с", p.SlideshowInterval)},
                    New StateSetting("folders.det.noaccess", Localization.T("Доступ службы")) With {
                        .Text = Function() HostingText.FolderNoAccessTip(),
                        .Tone = Function() Tone.Danger,
                        .VisibleWhen = Function() r.ServiceBlocked OrElse r.NetworkInService},
                    New ActionSetting("folders.det.grant", Localization.T("Дать доступ службе..")) With {
                        .Commands = New KitCommand() {ctx.GrantServiceAccessCommand(r)},
                        .VisibleWhen = Function() r.ServiceBlocked AndAlso ctx.IsServiceHost}}}}
    End Function

    ' A plain folder has no profile words in the list; the details row names it.
    Private Shared Function ProfileWords(p As ShareRootParams) As String
        Dim words As String = FolderText.ProfileText(p)
        Return If(words.Length > 0, words, Localization.T("Обычная папка"))
    End Function

    Private Shared Function ToneOf(name As String) As Tone
        Select Case name
            Case "Danger" : Return Tone.Danger
            Case "Ok" : Return Tone.Ok
            Case Else : Return Tone.Neutral
        End Select
    End Function

End Class
