#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page `resources` (21-G1, 21-G2; structure/v-settings-b.md section 11). A password or PIN is never a cell,
''' a tooltip or an automation value; the access column shows only the tick of a stored password.</summary>
Friend NotInheritable Class ResourcesPage

    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("resources", Localization.T("Ресурсы"), "source.resource") With {
            .IdentityInk = "settingsNavResources",
            .Purpose = Localization.T("Сохранённые серверы SFTP и сетевые папки с паролем: открываются как обычные папки."),
            .HelpId = "resources",
            .Content = Function() Build(ctx, ctx.Host.CreateResourceListSource())}
    End Function

    Private Shared Function ShareDrawn(ctx As ViewerPageContext) As Boolean
        Return ctx.Host.ShareComponentInstalled() AndAlso
               (ctx.Host.SharingComponentInstalled() OrElse ctx.Host.SchedulingComponentInstalled())
    End Function

    Private Shared Function SelectedResource(c As CommandContext) As ResourceRow
        If c.SelectedRows.Count <> 1 Then Return Nothing
        Return TryCast(c.SelectedRows(0), ResourceRow)
    End Function

    Friend Shared Function Build(ctx As ViewerPageContext, source As ResourceListSource) As ListPage
        Dim noSelection As String = Localization.T("Сначала выберите ресурс в списке")
        Dim managedReason As String = ResourceRowText.ManagedNote()
        Dim commandSet As KitCommand() = Commands(ctx, source, noSelection, managedReason)
        Dim addCommand As KitCommand = Array.Find(commandSet, Function(k) String.Equals(k.Id, "res_Add", StringComparison.Ordinal))

        Dim list As New ListSpec(Of ResourceRow)("res_List", Function(r) r.Descriptor.Id,
            Function(ct)
                Dim rows As IReadOnlyList(Of ResourceRow) = source.Load()
                source.ClearShownNotices(rows)
                Return Task.FromResult(rows)
            End Function) With {
            .MultiSelect = False,
            .DefaultCommand = "res_Open",
            .Empty = Function() New EmptyState(Localization.T("Здесь пока нет ресурсов.")) With {
                .Detail = If(ShareDrawn(ctx),
                    Localization.TF("Добавьте сервер вручную или импортируйте файл настроек из {0} (.fmscfg).", ProductNames.ShareManager),
                    Localization.T("Добавьте сервер вручную или импортируйте файл настроек (.fmscfg).")),
                .Command = addCommand},
            .Columns = New ListColumn(Of ResourceRow)() {
                New ListColumn(Of ResourceRow)("name", Localization.T("Название"), Function(r) r.Descriptor.DisplayName) With {
                    .Weight = 2, .MinWidth = 110, .Required = True, .Priority = 0, .Trim = ColumnTrim.End},
                New ListColumn(Of ResourceRow)("type", Localization.T("Тип"), Function(r) r.TypeText) With {
                    .Weight = 0, .MinWidth = 96, .MaxWidth = 240, .Priority = 3},
                New ListColumn(Of ResourceRow)("address", Localization.T("Адрес"), Function(r) Localization.LtrValue(r.AddressText)) With {
                    .Weight = 3, .MinWidth = 150, .Priority = 1, .Trim = ColumnTrim.Middle, .LtrValue = True},
                New ListColumn(Of ResourceRow)("access", Localization.T("Доступ"), Function(r) r.AccessText) With {
                    .Weight = 0, .MinWidth = 90, .Priority = 2,
                    .Glyph = Function(r) If(r.HasPassword, "status.ok", Nothing)},
                New ListColumn(Of ResourceRow)("used", Localization.T("Открывался"), Function(r) ResourceRowText.UsedOf(r.Descriptor)) With {
                    .Weight = 0, .MinWidth = 90, .Priority = 4}},
            .Commands = commandSet}

        Return New ListPage With {
            .Subscribe = Function(changed)
                             If changed Is Nothing Then Return Nothing
                             Dim disp As System.Windows.Threading.Dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher
                             Return ViewerCircleRuntime.Current.SubscribeFoldersChanged(
                                 Sub()
                                     Try
                                         disp.BeginInvoke(changed)
                                     Catch
                                     End Try
                                 End Sub)
                         End Function,
            .Above = New SettingGroup() {SharingGroup(ctx), PendingDraftGroup(ctx, source)},
            .List = list}
    End Function

    Private Shared Function SharingGroup(ctx As ViewerPageContext) As SettingGroup
        Return New SettingGroup("sharing", Localization.T("Общий доступ с этого компьютера")) With {
            .InitiallyOpen = True,
            .Flow = GroupFlow.OneColumn,
            .VisibleWhen = Function() ShareDrawn(ctx),
            .Rows = New SettingBase() {
                New StateSetting("sharing_state", Localization.T("Состояние")) With {
                    .Text = Function() SharingStateText(ctx),
                    .Tone = Function() SharingStateTone(ctx)},
                New InfoSetting("sftp_intro", Localization.T("Доступ к медиатеке с телефона")) With {
                    .Value = Function() Localization.TF("Общие папки этого компьютера показаны в списке ниже; изменять и удалять их можно в {0}.", ProductNames.ShareManager),
                    .IsData = False},
                New ActionSetting("sftp_manager", ProductNames.ShareManager) With {
                    .Description = Localization.T("Настройка общих папок, локального доступа и операций по расписанию."),
                    .Commands = New KitCommand() {
                        New KitCommand("open-share-manager", Localization.T("Открыть менеджер"),
                            Function(c)
                                ctx.Host.OpenShareManagerWindow()
                                Return Task.CompletedTask
                            End Function) With {.Glyph = "nav.open-external"}}}}}
    End Function

    Private Shared Function SharingStateTone(ctx As ViewerPageContext) As Tone
        If ctx.Host.SharingComponentInstalled() AndAlso ctx.Host.LocalShareCount() > 0 Then Return Tone.Ok
        Return Tone.Neutral
    End Function

    Private Shared Function SharingStateText(ctx As ViewerPageContext) As String
        If ctx.Host.SharingComponentInstalled() Then
            Dim count As Integer = ctx.Host.LocalShareCount()
            If count = 0 Then Return Localization.T("С этого компьютера ничего не открыто.")
            Return Localization.TF("Открыто с этого компьютера: {0}.", count)
        End If
        Return Localization.T("Установлены операции по расписанию; общий доступ не установлен.")
    End Function

    ''' <summary>K16 fallback (21-G2): a typed address waiting for D5 res_Edit. Drawn only while a draft is held.</summary>
    Private Shared Function PendingDraftGroup(ctx As ViewerPageContext, source As ResourceListSource) As SettingGroup
        Return New SettingGroup("pending-draft", Localization.T("Новый ресурс из адреса")) With {
            .InitiallyOpen = True,
            .Collapsible = False,
            .Flow = GroupFlow.OneColumn,
            .VisibleWhen = Function() PendingResourceDraft.HasDraft,
            .Rows = New SettingBase() {
                New ActionSetting("pending_draft_add", Localization.T("Адрес из строки пути не сохранён")) With {
                    .Description = Localization.T("Сохраните его как ресурс, чтобы открывать без повторного ввода."),
                    .Commands = New KitCommand() {
                        New KitCommand("pending-draft-add", Localization.T("Добавить.."),
                            Async Function(c)
                                Await ResourceEditDialog.ShowAsync(ctx, c.Session, source, Nothing, PendingResourceDraft.Take())
                                Await c.Session.RefreshAsync()
                            End Function) With {.Glyph = "action.add"}}}}}
    End Function

    Private Shared Function Commands(ctx As ViewerPageContext, source As ResourceListSource,
                                     noSelection As String, managedReason As String) As KitCommand()
        Dim selected As Func(Of CommandContext, ResourceRow) = AddressOf SelectedResource
        Dim rowPlace As CommandPlace = CommandPlace.Bar Or CommandPlace.RowMenu
        Dim morePlace As CommandPlace = CommandPlace.More Or CommandPlace.RowMenu
        Return New KitCommand() {
            New KitCommand("res_Add", Localization.T("Добавить.."),
                Function(c) ResourceEditDialog.ShowAsync(ctx, c.Session, source, Nothing, PendingResourceDraft.Take())) With {
                .Rank = CommandRank.Primary,
                .Glyph = "action.add"},
            New KitCommand("res_Open", Localization.T("Открыть"),
                Function(c)
                    Dim session As IPageSession = c.Session
                    ctx.Host.ConnectAndEnterResource(selected(c).Descriptor,
                        Sub(message As String)
                            If Not session.Cancel.IsCancellationRequested Then session.Notify(message, Tone.Danger)
                        End Sub,
                        Sub()
                            If ResourceUiRules.ShouldCloseSettingsAfterOpen(opened:=True, sessionCancelled:=session.Cancel.IsCancellationRequested) Then
                                session.CloseWindow()
                            End If
                        End Sub)
                    Return Task.CompletedTask
                End Function) With {
                .NeedsSelection = True,
                .SingleSelection = True,
                .Place = rowPlace,
                .Shortcut = "Enter",
                .Glyph = "nav.open-external",
                .DisabledReason = Function(c) noSelection},
            New KitCommand("res_Edit", Localization.T("Изменить.."),
                Function(c) ResourceEditDialog.ShowAsync(ctx, c.Session, source, selected(c).Descriptor, Nothing)) With {
                .NeedsSelection = True,
                .SingleSelection = True,
                .Place = rowPlace,
                .Glyph = "action.edit",
                .CanRun = Function(c)
                              Dim row As ResourceRow = selected(c)
                              Return row IsNot Nothing AndAlso Not (row.IsManaged OrElse row.IsManagedDisk OrElse row.IsDrive)
                          End Function,
                .DisabledReason = Function(c)
                                      Dim row As ResourceRow = selected(c)
                                      If row Is Nothing Then Return noSelection
                                      Return If(row.IsManaged OrElse row.IsManagedDisk, managedReason, ExchangeResourceText.DriveEditRefused())
                                  End Function},
            New KitCommand("res_Test", Localization.T("Проверить"),
                Async Function(c)
                    c.Session.Notify(Localization.T("Проверка.."), Tone.Info)
                    Dim verdict As TestVerdict = Await New ResourceTester(source.Secrets).TestAsync(selected(c).Descriptor, Nothing, c.Session.Cancel)
                    If verdict Is Nothing Then Return
                    Dim toneVal As Tone = If(verdict.Ok, Tone.Ok, If(verdict.Warning, Tone.Warning, Tone.Danger))
                    c.Session.Notify(verdict.Text, toneVal)
                End Function) With {
                .NeedsSelection = True,
                .SingleSelection = True,
                .Place = rowPlace,
                .Glyph = "action.test-connection",
                .DisabledReason = Function(c) noSelection},
            ResourceIntakeCommandsFor.Export(ctx, selected, source, noSelection, managedReason, morePlace),
            ResourceIntakeCommandsFor.ImportFile(ctx),
            ResourceIntakeCommandsFor.ImportClipboard(ctx),
            ResourceIntakeCommandsFor.ScanCamera(ctx),
            ResourceIntakeCommandsFor.ShowPhoneCode(ctx),
            ResourceIntakeCommandsFor.Diagnose(ctx, selected, noSelection, morePlace),
            New KitCommand("res_Remove", Localization.T("Удалить"),
                Function(c)
                    Dim id As String = selected(c).Descriptor.Id
                    If source.Remove(id) Then
                        ctx.Host.ApplyResourceChanges(New String() {id})
                        Return c.Session.RefreshAsync()
                    End If
                    c.Session.Notify(Localization.T("Не удалось удалить ресурс"), Tone.Danger)
                    Return Task.CompletedTask
                End Function) With {
                .NeedsSelection = True,
                .SingleSelection = True,
                .Place = morePlace,
                .Shortcut = "Delete",
                .Rank = CommandRank.Destructive,
                .Glyph = "action.delete",
                .CanRun = Function(c)
                              Dim row As ResourceRow = selected(c)
                              Return row IsNot Nothing AndAlso Not (row.IsManaged OrElse row.IsManagedDisk)
                          End Function,
                .DisabledReason = Function(c) If(c.SelectedKeys.Count = 0, noSelection, managedReason),
                .Confirm = Function(c) KitAskConvert.ToQuestion(AskSpecs.RemoveResource(selected(c).Descriptor.DisplayName))},
            ResourceIntakeCommandsFor.Link("sftp_guide", Localization.T("Инструкция по подключению"), ProductLinks.Guide),
            ResourceIntakeCommandsFor.Link("exchange_portal", Localization.T("Доступ из дома и из других сетей"), ProductLinks.PortalHome)}
    End Function

End Class

''' <summary>The «Ещё» commands of «Ресурсы» (21-G1, structure/v-settings-b.md 11.4), in its order.
''' Every WinForms dialog is reached through ISettingsViewerHost so declaration files name no Form type.</summary>
Friend Module ResourceIntakeCommandsFor

    Private Async Function ImportAsync(ctx As ViewerPageContext, c As CommandContext, read As FmsConfigReadResult) As Task
        Dim owner As New OwnerWindow(c.Session.OwnerHandle)
        Dim result As IntakeResult = ResourceIntakeCommands.Import(read, Function(r) ResourceImportFlow.Run(owner, r))
        If result.StoredCount = 0 Then Return
        c.Session.Notify(result.Text, Tone.Ok)
        ctx.Host.ApplyResourceChanges(Array.Empty(Of String)())
        Await c.Session.RefreshAsync()
    End Function

    Friend Function Export(ctx As ViewerPageContext, selected As Func(Of CommandContext, ResourceRow), source As ResourceListSource,
                           noSelection As String, managedReason As String, place As CommandPlace) As KitCommand
        Return New KitCommand("res_Export", Localization.T("Экспорт.."),
            Function(c)
                ctx.Host.ShowResourceExport(c.Session.OwnerHandle, selected(c).Descriptor, source.Secrets)
                Return Task.CompletedTask
            End Function) With {
            .NeedsSelection = True,
            .SingleSelection = True,
            .Place = place,
            .Glyph = "action.share",
            .CanRun = Function(c)
                          Dim r As ResourceRow = selected(c)
                          Return r IsNot Nothing AndAlso Not (r.IsManaged OrElse r.IsManagedDisk OrElse r.IsDrive)
                      End Function,
            .DisabledReason = Function(c)
                                  Dim row As ResourceRow = selected(c)
                                  If row Is Nothing Then Return noSelection
                                  Return If(row.IsDrive, ExchangeResourceText.DriveExportRefused(), managedReason)
                              End Function}
    End Function

    Friend Function ImportFile(ctx As ViewerPageContext) As KitCommand
        Return New KitCommand("res_ImportFile", Localization.T("Импорт из файла.."),
            Function(c)
                Dim path As String = ctx.Host.PickResourceImportFile(c.Session.OwnerHandle)
                If String.IsNullOrEmpty(path) Then Return Task.CompletedTask
                Return ImportAsync(ctx, c, PhoneConnectionIntake.ReadFile(path))
            End Function) With {.Place = CommandPlace.More, .Glyph = "action.choose-file"}
    End Function

    Friend Function ImportClipboard(ctx As ViewerPageContext) As KitCommand
        Return New KitCommand("res_ImportClipboard", Localization.T("Импорт из буфера"),
            Async Function(c)
                Dim read As FmsConfigReadResult = Await PhoneConnectionIntake.ReadClipboardAsync()
                Dim refusal As IntakeResult = ResourceIntakeCommands.ClipboardRefusal(read)
                If refusal IsNot Nothing Then
                    c.Session.Notify(refusal.Text, Tone.Warning)
                    Return
                End If
                Await ImportAsync(ctx, c, read)
            End Function) With {.Place = CommandPlace.More, .Glyph = "action.copy"}
    End Function

    Friend Function ScanCamera(ctx As ViewerPageContext) As KitCommand
        Return New KitCommand("res_ScanCamera", Localization.T("Сканировать камерой.."),
            Function(c)
                ctx.Host.ActivateShareScanCamera()
                Return Task.CompletedTask
            End Function) With {
            .Place = CommandPlace.More,
            .Glyph = "device.phone",
            .Availability = Function() If(ctx.Host.SharingComponentInstalled() AndAlso
                                          ctx.Host.ShareComponentInstalled() AndAlso
                                          ctx.Host.CameraPresent(), Availability.Ready, Availability.Absent)}
    End Function

    Friend Function ShowPhoneCode(ctx As ViewerPageContext) As KitCommand
        Return New KitCommand("res_ShowPhoneCode", Localization.T("Показать код для телефона.."),
            Function(c)
                Dim code As String = ctx.Host.ShowResourcePhoneCode(c.Session.OwnerHandle)
                If String.IsNullOrWhiteSpace(code) Then Return Task.CompletedTask
                Return ImportAsync(ctx, c, PhoneConnectionIntake.ReadText(code))
            End Function) With {.Place = CommandPlace.More, .Glyph = "action.share"}
    End Function

    Friend Function Diagnose(ctx As ViewerPageContext, selected As Func(Of CommandContext, ResourceRow), noSelection As String,
                             place As CommandPlace) As KitCommand
        Dim caption As String = ConnectionDiagnosisLocalization.DoorButtonText(Localization.CurrentCode)
        Return New KitCommand("res_Diagnose", caption,
            Function(c)
                Dim d As ResourceDescriptor = selected(c).Descriptor
                Dim host As String = d.Host
                Dim port As Integer = d.Port
                If d.NoDirectAddress Then
                    ' its only way is the exchange server, so that is the server the steps ask about
                    Dim exchange As ExchangeServerAddress = ExchangeTunnelSources.ServerOf(d)
                    If exchange Is Nothing Then
                        c.Session.Notify(Localization.T("У этого ресурса нет адреса сервера."), Tone.Warning)
                        Return Task.CompletedTask
                    End If
                    host = exchange.Host
                    port = exchange.Port
                End If
                Dim diagCtx As New ConnectionDiagnosisContext(host, port, ConnectionDiagnosisTarget.Server,
                                                              ConnectionDiagnosisMessages.UnreachableServer)
                Return ctx.Host.RunConnectionDiagnosisAsync(c.Session.OwnerHandle, diagCtx)
            End Function) With {
            .NeedsSelection = True,
            .SingleSelection = True,
            .Place = place,
            .Glyph = "action.test-connection",
            .CanRun = Function(c)
                          Dim row As ResourceRow = selected(c)
                          Return row IsNot Nothing AndAlso Not String.IsNullOrEmpty(row.Descriptor.Host) AndAlso
                                 Not (row.IsManaged OrElse row.IsManagedDisk OrElse row.IsDrive)
                      End Function,
            .DisabledReason = Function(c) If(selected(c) Is Nothing, noSelection,
                                             Localization.T("У этого ресурса нет адреса сервера."))}
    End Function

    Friend Function Link(id As String, caption As String, linkKey As String) As KitCommand
        Return New KitCommand(id, caption,
            Function(c)
                Dim language As String = Localization.CurrentCode
                Dim address As String = ProductLinks.Url(linkKey, language)
                Try
                    AboutResources.Open(address, language)
                Catch ex As Exception
                    AppFileLogger.LogException("Settings: opening a project link", ex)
                    c.Session.Notify(Localization.TF("Не удалось открыть ссылку в браузере. Откройте её вручную: {0}",
                                                     AboutResources.ManualAddress(address, language)), Tone.Warning)
                End Try
                Return Task.CompletedTask
            End Function) With {.Place = CommandPlace.More, .Glyph = "nav.open-external"}
    End Function

End Module
#End If
