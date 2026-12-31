Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Globalization
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model

''' <summary>W1 «Трансляции для StreamsPlayer» (FMSWIN-0393 stage 16-B; structure/sm-broadcasts.md section 3).</summary>
Friend NotInheritable Class BroadcastsPage

    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        ' R-5: content.stream is not yet vendored in assets/glyphs/; use feature.live-broadcast until it lands.
        Return New PageNode("broadcasts", Localization.T("Трансляции для StreamsPlayer"), "feature.live-broadcast") With {
            .IdentityInk = "settingsNavAudio",
            .Purpose = Localization.T("Ссылки на файлы и папки для StreamsPlayer: HTTP-шлюз и список трансляций."),
            .Part = "sharing",
            .HelpId = "share-broadcasts",
            .Keywords = New String() {"StreamsPlayer", ".spres", "HTTP", Localization.T("Шлюз трансляций"), Localization.T("Отозвать")},
            .Availability = Function() If(ctx.BroadcastsOffered(), Availability.Ready, Availability.Absent),
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ManagerPageContext) As ListPage
        Dim m As BroadcastsPageModel = ctx.Broadcasts
        Dim one = Function(c As CommandContext) As BroadcastRow
                      If c Is Nothing OrElse c.SelectedRows Is Nothing OrElse c.SelectedRows.Count = 0 Then Return Nothing
                      Return TryCast(c.SelectedRows(0), BroadcastRow)
                  End Function
        Dim live = Function() Not m.Degraded
        Dim exportable = Function(c As CommandContext) live() AndAlso m.CanExport AndAlso one(c) IsNot Nothing
        Dim exportReason = Function(c As CommandContext) If(m.Degraded, m.DegradedText,
                                                           If(m.CanExport, "", Localization.T("Включите шлюз трансляций.")))

        Dim list As New ListSpec(Of BroadcastRow)("broadcasts_list", Function(r) r.Id, Function(ct) m.RefreshAsync(ct)) With {
            .DefaultCommand = "bc_copy_link",
            .MultiSelect = False,
            .Filter = False,
            .Sizing = ColumnSizing.Computed,
            .DefaultSort = "created",
            .DefaultSortDescending = True,
            .DetailsPlace = DetailsPlace.Below,
            .Same = Function(a, b) BroadcastRow.SameAs(a, b),
            .Empty = Function() If(m.Degraded,
                                   New EmptyState(m.DegradedText),
                                   New EmptyState(Localization.T("Трансляций нет. Создайте трансляцию, чтобы получить ссылку на файл или папку.")) With {
                                       .Command = CreateCommand(ctx, folder:=False)}),
            .Columns = New ListColumn(Of BroadcastRow)() {
                New ListColumn(Of BroadcastRow)("title", Localization.T("Название"), Function(r) r.Title) With {
                    .MinWidth = 120, .MaxWidth = 360, .Weight = 1, .Required = True, .Trim = ColumnTrim.End},
                New ListColumn(Of BroadcastRow)("kind", Localization.T("Тип"), Function(r) r.KindText) With {
                    .MinWidth = 70, .MaxWidth = 130, .Weight = 0, .Priority = 3,
                    .SortKey = Function(r) CLng(If(r.IsFolder, 1, 0)) * 1000000L + r.ItemCount},
                New ListColumn(Of BroadcastRow)("created", Localization.T("Создана"), Function(r) r.Created) With {
                    .MinWidth = 110, .MaxWidth = 170, .Weight = 0, .Priority = 2, .Align = ColumnAlign.End,
                    .SortKey = Function(r) r.CreatedSort},
                New ListColumn(Of BroadcastRow)("expires", Localization.T("Срок действия"), Function(r) r.Expires) With {
                    .MinWidth = 110, .MaxWidth = 170, .Weight = 0, .Priority = 1, .Align = ColumnAlign.End,
                    .SortKey = Function(r) r.ExpiresSort,
                    .Tone = Function(r) If(r.Source.Expired, Tone.Warning, Tone.Neutral)},
                New ListColumn(Of BroadcastRow)("hits", Localization.T("Запросов"),
                    Function(r) r.Hits.ToString(CultureInfo.CurrentCulture)) With {
                    .MinWidth = 60, .MaxWidth = 90, .Weight = 0, .Priority = 4, .Align = ColumnAlign.End,
                    .SortKey = Function(r) r.Hits}},
            .Details = Function(r) DetailsOf(r),
            .Commands = New KitCommand() {
                CreateCommand(ctx, folder:=False),
                CreateCommand(ctx, folder:=True),
                New KitCommand("bc_copy_link", Localization.T("Копировать ссылку"),
                    Function(c)
                        Dim r As BroadcastRow = one(c)
                        Return If(r Is Nothing, Task.CompletedTask, CopyLinkAsync(m, r))
                    End Function) With {
                    .Glyph = "action.copy", .NeedsSelection = True, .SingleSelection = True,
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu, .HelpAnchor = "share-link",
                    .CanRun = exportable, .DisabledReason = exportReason},
                New KitCommand("bc_save_spres", Localization.T("Сохранить .spres.."),
                    Function(c)
                        Dim r As BroadcastRow = one(c)
                        Return If(r Is Nothing, Task.CompletedTask, SaveSpresAsync(c.Session, m, r))
                    End Function) With {
                    .Glyph = "action.save", .NeedsSelection = True, .SingleSelection = True,
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu, .HelpAnchor = "share-link",
                    .CanRun = exportable, .DisabledReason = exportReason},
                New KitCommand("bc_show_qr", Localization.T("Показать QR"),
                    Function(c)
                        Dim r As BroadcastRow = one(c)
                        Return If(r Is Nothing, Task.CompletedTask, ShowQrAsync(c.Session, m, r))
                    End Function) With {
                    .Glyph = "action.show-code", .NeedsSelection = True, .SingleSelection = True,
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu, .HelpAnchor = "share-link",
                    .CanRun = exportable, .DisabledReason = exportReason},
                New KitCommand("bc_refresh", Localization.T("Пересканировать папку"),
                    Function(c)
                        Dim r As BroadcastRow = one(c)
                        Return If(r Is Nothing, Task.CompletedTask, AfterAsync(c.Session, m.RefreshBroadcastAsync(r.Id), Localization.T("Трансляция обновлена.")))
                    End Function) With {
                    .Glyph = "action.refresh", .NeedsSelection = True, .SingleSelection = True,
                    .Place = CommandPlace.More Or CommandPlace.RowMenu, .HelpAnchor = "refresh-revoke",
                    .CanRun = Function(c) live() AndAlso one(c) IsNot Nothing AndAlso one(c).IsFolder,
                    .DisabledReason = Function(c) If(m.Degraded, m.DegradedText, Localization.T("Только для трансляции папки."))},
                New KitCommand("bc_revoke", Localization.T("Отозвать"),
                    Function(c)
                        Dim r As BroadcastRow = one(c)
                        Return If(r Is Nothing, Task.CompletedTask, AfterAsync(c.Session, m.RevokeAsync(r.Id), Localization.T("Трансляция отозвана.")))
                    End Function) With {
                    .Glyph = "action.delete", .Rank = CommandRank.Destructive, .Shortcut = "Delete",
                    .NeedsSelection = True, .SingleSelection = True,
                    .Place = CommandPlace.More Or CommandPlace.RowMenu, .HelpAnchor = "refresh-revoke",
                    .CanRun = Function(c) live() AndAlso one(c) IsNot Nothing, .DisabledReason = Function(c) m.DegradedText,
                    .Confirm = Function(c) RevokeQuestion(If(one(c)?.Title, ""))}}}

        Dim gateway As New SettingGroup("gateway", Localization.T("Шлюз трансляций")) With {
            .InitiallyOpen = True,
            .ShowRowCount = False,
            .Summary = Function() m.GatewayText(),
            .Rows = New SettingBase() {
                New BoolSetting("gateway_enabled", Localization.T("Включить HTTP-шлюз для трансляций")) With {
                    .Description = Localization.T("Ваш ПК будет отвечать на HTTP-запросы к транслируемым файлам, пока действует трансляция."),
                    .HelpAnchor = "gateway",
                    .Read = Function() m.GatewayOn(),
                    .Write = Sub(v) WriteGateway(m, v),
                    .EnabledWhen = live,
                    .DisabledReason = Function() m.DegradedText},
                New StateSetting("gateway_state", Localization.T("Состояние")) With {
                    .HelpAnchor = "gateway",
                    .Text = Function() m.GatewayText(),
                    .Tone = Function() If(m.GatewayOn(), Tone.Ok, Tone.Neutral)}}}

        Return New ListPage With {
            .List = list,
            .Above = New SettingGroup() {gateway},
            .RefreshEvery = TimeSpan.FromSeconds(5)}
    End Function

    ''' <summary>bc_create / bc_create_folder: picker D6, then D5 (16-C), then the link of 3.9.2 step 3.</summary>
    Private Shared Function CreateCommand(ctx As ManagerPageContext, folder As Boolean) As KitCommand
        Dim m As BroadcastsPageModel = ctx.Broadcasts
        Return New KitCommand(If(folder, "bc_create_folder", "bc_create"),
                              If(folder, Localization.T("Трансляция папки.."), Localization.T("Создать трансляцию..")),
            Async Function(c)
                Dim picker As PickerDialog = If(folder, PickFolderDialog(), PickFileDialog())
                Dim picked As DialogOutcome = Await c.Session.ShowAsync(picker)
                If Not picked.IsAffirmative OrElse String.IsNullOrEmpty(picked.Picked) Then Return
                Await CreateOnPathAsync(c.Session, ctx, picked.Picked)
            End Function) With {
            .Glyph = If(folder, Nothing, "action.add"),
            .Rank = If(folder, CommandRank.Normal, CommandRank.Primary),
            .Place = If(folder, CommandPlace.More, CommandPlace.Bar),
            .HelpAnchor = "create",
            .CanRun = Function(c) Not m.Degraded,
            .DisabledReason = Function(c) m.DegradedText}
    End Function

    ''' <summary>D5 on a path, then the link: the one route of bc_create, bc_create_folder and the open argument `path`
    ''' (16-F calls it after Navigate). Nothing happens while the page is degraded (structure 3.9.1).</summary>
    Friend Shared Async Function CreateOnPathAsync(session As IPageSession, ctx As ManagerPageContext, path As String) As Task
        Dim m As BroadcastsPageModel = ctx.Broadcasts
        If session Is Nothing OrElse m.Degraded OrElse String.IsNullOrEmpty(path) Then Return
        Dim created As WorkerBroadcast = Nothing
        Dim outcome As DialogOutcome = Await session.ShowAsync(BroadcastCreateDialog.Create(ctx, path, Sub(b) created = b))
        If Not outcome.IsAffirmative OrElse created Is Nothing Then Return
        Await session.RefreshAsync()
        Await CopyLinkAsync(m, BroadcastRow.From(created))
    End Function

    Private Shared Function CopyLinkAsync(m As BroadcastsPageModel, r As BroadcastRow) As Task
        Dim config As BroadcastConfigResult = BroadcastExportService.Export(r.Source, m.Status)
        If config Is Nothing OrElse config.NoAddress Then
            Toast(NoAddressText(), Tone.Warning)
        ElseIf BroadcastExportService.CopyLink(config) Then
            Toast(Localization.T("Ссылка на трансляцию скопирована в буфер обмена."), Tone.Ok)
        Else
            Toast(Localization.T("Не удалось скопировать ссылку в буфер обмена."), Tone.Warning)
        End If
        Return Task.CompletedTask
    End Function

    Private Shared Async Function SaveSpresAsync(session As IPageSession, m As BroadcastsPageModel, r As BroadcastRow) As Task
        Dim config As BroadcastConfigResult = BroadcastExportService.Export(r.Source, m.Status)
        If config Is Nothing OrElse config.NoAddress Then
            Toast(NoAddressText(), Tone.Warning)
            Return
        End If
        Dim picker As PickerDialog = SaveSpresPicker(BroadcastExportService.SafeFileName(r.Title))
        Dim picked As DialogOutcome = Await session.ShowAsync(picker)
        If Not picked.IsAffirmative OrElse String.IsNullOrEmpty(picked.Picked) Then Return
        If BroadcastExportService.WriteSpres(picked.Picked, config) Then
            Toast(Localization.T("Файл .spres успешно сохранён."), Tone.Ok)
        Else
            Toast(Localization.T("Не удалось сохранить файл .spres."), Tone.Warning)
        End If
    End Function

    Private Shared Async Function ShowQrAsync(session As IPageSession, m As BroadcastsPageModel, r As BroadcastRow) As Task
        Dim config As BroadcastConfigResult = BroadcastExportService.Export(r.Source, m.Status)
        If config Is Nothing OrElse config.NoAddress Then
            Toast(NoAddressText(), Tone.Warning)
            Return
        End If
        If config.QrPng Is Nothing OrElse config.QrPng.Length = 0 Then
            Toast(Localization.T("Не удалось сгенерировать QR-код."), Tone.Warning)
            Return
        End If
        Await session.ShowAsync(QrDialog(r.Title, config.ClipboardLink, config.QrPng))
    End Function

    Private Shared Async Function AfterAsync(session As IPageSession, work As Task(Of String), success As String) As Task
        Dim refusal As String = Await work
        If refusal.Length > 0 Then
            session.Notify(refusal, Tone.Warning)
            Return
        End If
        Await session.RefreshAsync()
        Toast(success, Tone.Ok)
    End Function

    Private Shared Sub WriteGateway(m As BroadcastsPageModel, enabled As Boolean)
        Dim previous As Boolean = m.GatewayOn()
        If m.Status IsNot Nothing Then m.Status.BroadcastEnabled = enabled
        Dim scheduler As TaskScheduler = If(SynchronizationContext.Current IsNot Nothing,
                                            TaskScheduler.FromCurrentSynchronizationContext(),
                                            TaskScheduler.Default)
        Dim run As Task = m.SetGatewayAsync(enabled).ContinueWith(
            Sub(t)
                If t.Status = TaskStatus.RanToCompletion AndAlso t.Result.Length > 0 Then
                    If m.Status IsNot Nothing Then m.Status.BroadcastEnabled = previous
                    Toast(t.Result, Tone.Warning)
                End If
            End Sub, scheduler)
    End Sub

    Friend Shared Function PickFileDialog() As PickerDialog
        Return New PickerDialog("bc_pick_file", Localization.T("Выбрать медиафайл для трансляции"), PickerKind.Path) With {
            .PathKind = PathKind.File}
    End Function

    Friend Shared Function PickFolderDialog() As PickerDialog
        Return New PickerDialog("bc_pick_folder", Localization.T("Выбрать папку для трансляции"), PickerKind.Path) With {
            .PathKind = PathKind.Folder}
    End Function

    Friend Shared Function SaveSpresPicker(initialFileName As String) As PickerDialog
        Return New PickerDialog("bc_pick_save", Localization.T("Сохранить ресурс трансляции StreamsPlayer"), PickerKind.Path) With {
            .PathKind = PathKind.SaveFile,
            .Initial = initialFileName}
    End Function

    Friend Shared Function QrDialog(title As String, clipboardLink As String, qrPng As Byte()) As HandOverDialog
        Return New HandOverDialog("bc_qr", title, Localization.T("Трансляции для StreamsPlayer"),
                                  Function() clipboardLink) With {
            .IsSecret = True,
            .ShowQr = True,
            .QrImage = Function() PngToImageSource(qrPng)}
    End Function

    Friend Shared Function RevokeQuestion(title As String) As QuestionDialog
        Return New QuestionDialog("bc_revoke_confirm", Localization.T("Отозвать"),
                                  Localization.TF("Отозвать трансляцию {0}? Ссылка перестанет работать немедленно.", title)) With {
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("revoke", Localization.T("Отозвать"), AnswerRole.Destructive)}}
    End Function

    Friend Shared Function PngToImageSource(png As Byte()) As ImageSource
        If png Is Nothing OrElse png.Length = 0 Then Return Nothing
        Dim bmp As New BitmapImage()
        Using ms As New MemoryStream(png)
            bmp.BeginInit()
            bmp.CacheOption = BitmapCacheOption.OnLoad
            bmp.StreamSource = ms
            bmp.EndInit()
        End Using
        bmp.Freeze()
        Return bmp
    End Function

    Private Shared Function DetailsOf(r As BroadcastRow) As SettingGroup()
        Return New SettingGroup() {
            New SettingGroup("broadcast_details", "") With {
                .Collapsible = False,
                .Rows = New SettingBase() {
                    New InfoSetting("bc_detail_source", Localization.T("Источник")) With {
                        .Value = Function() Localization.LtrValue(r.HostPath), .IsData = True},
                    New InfoSetting("bc_detail_served", Localization.T("Передано")) With {
                        .Value = Function() ByteSizeText.Format(r.BytesServed)},
                    New InfoSetting("bc_detail_token", Localization.T("Токен")) With {
                        .Value = Function() r.TokenPrefix, .IsData = True}}}}
    End Function

    Private Shared Function NoAddressText() As String
        Return Localization.T("У трансляции нет адреса, по которому её можно открыть, поэтому файл, ссылка и QR-код не созданы. Проверьте подключение компьютера к сети.")
    End Function

    Private Shared Sub Toast(text As String, tone As Tone)
        KitNotices.Show(New NoticeSpec("bc_toast", NoticeKind.Toast, Function() text) With {
            .Tone = tone, .Timeout = TimeSpan.FromSeconds(5)})
    End Sub

End Class
