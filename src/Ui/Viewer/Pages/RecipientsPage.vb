#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports Fms.UiKit.Model

''' <summary>Page `recipients` of the window `settings` (structure/v-settings-a.md section 3, slice 20-C2).</summary>
Friend NotInheritable Class RecipientsPage
    Private Sub New()
    End Sub

    Friend Const ResourcePickerDialogId As String = "recipients-resource-pick"

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("recipients", Localization.T("Получатели"), "action.send-to") With {
            .IdentityInk = "settingsNavRecipients",
            .Purpose = Localization.T("Папки, куда уходит файл по клавишам 0-9 и Delete, и таблица этих папок поверх изображения."),
            .HelpId = "settings.destinations",
            .Content = Function() Build(ctx)}
    End Function

    ''' <summary>Row of the D6 resource picker shown by `slot_resources` (K4 fallback while KitCommand has no MenuItems).</summary>
    Private NotInheritable Class ResourcePickRow
        Friend Sub New(caption As String, address As String, path As String)
            Me.Caption = If(caption, String.Empty)
            Me.Address = If(address, String.Empty)
            Me.Path = If(path, String.Empty)
        End Sub

        Friend ReadOnly Property Caption As String
        Friend ReadOnly Property Address As String
        Friend ReadOnly Property Path As String
    End Class

    Private Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Dim repaint As Action = Sub() Return
        Dim cachedResources As (Caption As String, Tooltip As String, Path As String)() = ReadResourceItems(ctx)

        Dim commitSlot As Func(Of Integer, String, IPageSession, Task) =
            Async Function(slot As Integer, path As String, session As IPageSession) As Task
                RecipientSlotStore.Store(slot, path, Sub() ctx.Host.SaveSettingsNow())
                Dim stored As String = RecipientSlotStore.Normalize(path)
                ctx.Host.RefreshSlotHealth(stored, Sub() repaint())
                If session IsNot Nothing Then Await session.RefreshAsync()
            End Function

        Dim list As New ListSpec(Of RecipientSlotRow)(
            "recipients_table",
            Function(r) r.Key,
            Function(ct) Task.FromResult(Of IReadOnlyList(Of RecipientSlotRow))(
                RecipientSlotStore.Rows(
                    Function(slot) ctx.Host.SlotKeyLabel(slot),
                    Function() ctx.Host.DeleteKeyLabel(),
                    Function(dest) ctx.Host.CachedSlotVerdict(dest)))) With {
            .Same = Function(a, b) a.Slot = b.Slot AndAlso
                                    String.Equals(a.KeyLabel, b.KeyLabel, StringComparison.Ordinal) AndAlso
                                    String.Equals(a.Folder, b.Folder, StringComparison.Ordinal) AndAlso
                                    VerdictStateOf(a.Verdict) = VerdictStateOf(b.Verdict),
            .MultiSelect = False,
            .Filter = False,
            .RowRule = False,
            .Sizing = ColumnSizing.Computed,
            .DetailsPlace = DetailsPlace.Below,
            .DefaultCommand = "slot_move",
            .Details = Function(r) SlotDetails(ctx, r),
            .Columns = New ListColumn(Of RecipientSlotRow)() {
                New ListColumn(Of RecipientSlotRow)("key", Localization.T("клавиша"), Function(r) r.KeyLabel) With {
                    .MinWidth = 60, .Weight = 0, .Required = True, .Priority = 0,
                    .Align = ColumnAlign.Center, .LtrValue = True, .Sortable = False},
                New ListColumn(Of RecipientSlotRow)("folder", Localization.T("каталог-получатель"), Function(r) r.Folder) With {
                    .MinWidth = 300, .Weight = 1, .Trim = ColumnTrim.Middle, .Required = True, .Priority = 0,
                    .Sortable = False, .LtrValue = True,
                    .Glyph = Function(r) HealthGlyph(r),
                    .Tone = Function(r) HealthTone(r),
                    .Editor = New TextCellEditor(Of RecipientSlotRow) With {
                        .CanEdit = Function(r) r IsNot Nothing AndAlso r.Slot >= RecipientSlotStore.FirstSlot,
                        .Initial = Function(r) r.Folder,
                        .Commit = Function(r, text) CommitInlineSlot(ctx, r.Slot, text, Sub() repaint())}}},
            .Commands = New KitCommand() {
                New KitCommand("slot_move", Localization.T("Переместить"),
                    Function(c)
                        Dim row As RecipientSlotRow = SelectedRow(c)
                        If row IsNot Nothing Then ctx.Host.DoKey(row.Slot)
                        Return Task.CompletedTask
                    End Function) With {
                    .Place = CommandPlace.RowMenu, .Glyph = "action.move", .NeedsSelection = True, .SingleSelection = True},
                New KitCommand("slot_copy", Localization.T("Копировать"),
                    Function(c)
                        Dim slot As Integer = SelectedSlot(c)
                        If slot >= RecipientSlotStore.FirstSlot Then ctx.Host.DoKeyAsCopy(slot)
                        Return Task.CompletedTask
                    End Function) With {
                    .Place = CommandPlace.RowMenu, .Glyph = "action.copy", .Shortcut = "Shift+Enter",
                    .NeedsSelection = True, .SingleSelection = True,
                    .CanRun = Function(c) SelectedSlot(c) >= RecipientSlotStore.FirstSlot,
                    .DisabledReason = Function(c) Localization.T("Для удаления файла папка не нужна.")},
                New KitCommand("slot_browse", Localization.T("Папка на этом компьютере.."),
                    Function(c) BrowseSlotFolderAsync(ctx, c, commitSlot)) With {
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu, .Glyph = "action.choose-folder",
                    .NeedsSelection = True, .SingleSelection = True,
                    .CanRun = Function(c) SelectedSlot(c) >= RecipientSlotStore.FirstSlot,
                    .DisabledReason = Function(c) Localization.T("Для удаления файла папка не нужна.")},
                New KitCommand("slot_resources", Localization.T("Ресурсы"),
                    Function(c) PickResourceForSlotAsync(ctx, c, Sub(items) cachedResources = items, commitSlot)) With {
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu, .Glyph = "source.resource",
                    .NeedsSelection = True, .SingleSelection = True,
                    .CanRun = Function(c) SelectedSlot(c) >= RecipientSlotStore.FirstSlot AndAlso cachedResources.Length > 0,
                    .DisabledReason = Function(c) If(SelectedSlot(c) < RecipientSlotStore.FirstSlot,
                                                     Localization.T("Для удаления файла папка не нужна."),
                                                     Localization.T("Ресурсов нет: добавьте их на странице «Ресурсы»."))},
                New KitCommand("slot_clear", Localization.T("Очистить"),
                    Function(c) ClearSlotAsync(c, commitSlot)) With {
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu, .Glyph = "action.clear-input",
                    .NeedsSelection = True, .SingleSelection = True,
                    .CanRun = Function(c) SelectedSlot(c) >= RecipientSlotStore.FirstSlot,
                    .DisabledReason = Function(c) Localization.T("Для удаления файла папка не нужна.")}}}

        Dim tableRow As New ListSetting("recipients_table", Localization.T("Каталоги-получатели")) With {
            .MaxRows = 11,
            .List = list}

        Dim basic As New SettingGroup("basic", Localization.T("Папки получателей")) With {
            .InitiallyOpen = True,
            .Summary = Function() Localization.TF("Задано папок: {0} из 10", RecipientSlotStore.FilledCount()),
            .Description = Localization.T("Двойной клик по строке - перенести файл в папку этой клавиши, Shift + Enter - скопировать. F2 - ввести путь вручную, кнопка «Папка на этом компьютере..» - выбрать папку."),
            .Rows = New SettingBase() {tableRow}}

        Return New SettingsPage With {
            .Groups = New SettingGroup() {basic, OverlayGroup(ctx)},
            .Refresh = Function(ct) Task.Run(Sub() cachedResources = ReadResourceItems(ctx)),
            .Subscribe = Function(changed)
                             repaint = changed
                             Return New Unsubscribe(Sub() repaint = Sub() Return)
                         End Function}
    End Function

    Private Shared Function CommitInlineSlot(ctx As ViewerPageContext, slot As Integer, text As String, onDone As Action) As Task(Of String)
        RecipientSlotStore.Store(slot, text, Sub() ctx.Host.SaveSettingsNow())
        ctx.Host.RefreshSlotHealth(RecipientSlotStore.Normalize(text), onDone)
        Return Task.FromResult(Of String)(Nothing)
    End Function

    Private Shared Async Function BrowseSlotFolderAsync(ctx As ViewerPageContext, c As CommandContext,
                                                        commitSlot As Func(Of Integer, String, IPageSession, Task)) As Task
        Dim row As RecipientSlotRow = SelectedRow(c)
        If row Is Nothing OrElse row.Slot < RecipientSlotStore.FirstSlot Then Return
        Dim chosen As String = ctx.Host.PickSlotFolder(c.Session.OwnerHandle, row.Slot, row.Folder)
        If chosen Is Nothing Then Return
        Await commitSlot(row.Slot, chosen, c.Session)
    End Function

    Private Shared Async Function PickResourceForSlotAsync(ctx As ViewerPageContext, c As CommandContext,
                                                           updateCache As Action(Of (Caption As String, Tooltip As String, Path As String)()),
                                                           commitSlot As Func(Of Integer, String, IPageSession, Task)) As Task
        Dim row As RecipientSlotRow = SelectedRow(c)
        If row Is Nothing OrElse row.Slot < RecipientSlotStore.FirstSlot Then Return
        Dim items = ReadResourceItems(ctx)
        updateCache(items)
        If items.Length = 0 Then Return
        Dim outcome As DialogOutcome = Await c.Session.ShowAsync(ResourcePickerDialog(items))
        If outcome Is Nothing OrElse Not outcome.IsAffirmative OrElse String.IsNullOrEmpty(outcome.Picked) Then Return
        Await commitSlot(row.Slot, outcome.Picked, c.Session)
    End Function

    Private Shared Async Function ClearSlotAsync(c As CommandContext,
                                                 commitSlot As Func(Of Integer, String, IPageSession, Task)) As Task
        Dim slot As Integer = SelectedSlot(c)
        If slot < RecipientSlotStore.FirstSlot Then Return
        Await commitSlot(slot, String.Empty, c.Session)
    End Function

    ''' <summary>D6 picker for `slot_resources` (also built by ViewerUiCatalog.Scenes for M23).</summary>
    Friend Shared Function ResourcePickerDialog(items As (Caption As String, Tooltip As String, Path As String)()) As PickerDialog
        Dim rows As IReadOnlyList(Of ResourcePickRow) = If(items, Array.Empty(Of (Caption As String, Tooltip As String, Path As String))()).
            Select(Function(i) New ResourcePickRow(i.Caption, i.Tooltip, i.Path)).ToList().AsReadOnly()
        Dim spec As New ListSpec(Of ResourcePickRow)("recipients-resource-list",
            Function(r) r.Path,
            Function(ct) Task.FromResult(rows)) With {
            .MultiSelect = False,
            .Filter = False,
            .Columns = New ListColumn(Of ResourcePickRow)() {
                New ListColumn(Of ResourcePickRow)("name", Localization.T("Ресурсы"), Function(r) r.Caption) With {
                    .Required = True, .Weight = 2, .MinWidth = 160, .Sortable = False},
                New ListColumn(Of ResourcePickRow)("address", Localization.T("Папка"), Function(r) r.Address) With {
                    .Weight = 3, .MinWidth = 180, .Trim = ColumnTrim.Middle, .LtrValue = True, .Sortable = False}}}
        Return New PickerDialog(ResourcePickerDialogId, Localization.T("Ресурсы"), PickerKind.Candidates) With {
            .Candidates = spec}
    End Function

    Friend Shared Function SampleResourcePickerDialog() As PickerDialog
        Return ResourcePickerDialog({(Localization.TF("Ресурс: {0}", "NAS Photos"), "sftp://nas.local/photos", "res://sample/photos")})
    End Function

    Private Shared Function OverlayGroup(ctx As ViewerPageContext) As SettingGroup
        Dim isOn As Func(Of Boolean) = Function() Is_Show_Recipients_Overlay
        Dim why As Func(Of String) = Function() Localization.T("Сначала включите показ таблицы поверх изображения.")

        Dim show As New BoolSetting("recipients_overlay", Localization.T("Показывать поверх изображения")) With {
            .Description = Localization.T("Показывает компактный список папок поверх изображения; закрепляется и открепляется своей булавкой, как панели."),
            .Keywords = New String() {Localization.T("Таблица получателей поверх изображения")},
            .Key = "ShowRecipientsOverlay",
            .DefaultValue = Function() False,
            .Read = Function() Is_Show_Recipients_Overlay,
            .Write = Sub(v)
                         Is_Show_Recipients_Overlay = v
                         ctx.Host.ApplyRecipientsOverlay()
                         ctx.Host.SaveSettingsNow()
                     End Sub}

        Dim position As New ChoiceSetting("recipients_position", Localization.T("Положение таблицы")) With {
            .Description = Localization.T("Угол области просмотра; панель можно перетащить за заголовок."),
            .Key = "RecipientsOverlayPosition",
            .DefaultValue = Function() "topLeft",
            .Choices = Function() PageRows.Items(
                "topLeft", Localization.T("Вверху слева"),
                "topRight", Localization.T("Вверху справа"),
                "bottomLeft", Localization.T("Внизу слева"),
                "bottomRight", Localization.T("Внизу справа")),
            .Read = Function() ctx.Preferences.Invoke().RecipientsOverlayPosition,
            .Write = Sub(v) PageRows.Store(ctx, Sub(p)
                                                    p.RecipientsOverlayPosition = v
                                                    p.RecipientsOverlayHasCustomPosition = False
                                                    p.RecipientsOverlayPlace = String.Empty
                                                End Sub),
            .EnabledWhen = isOn,
            .DisabledReason = why}

        Dim width = PageRows.Number(ctx, "recipients_width", Localization.T("Ширина таблицы"),
            Localization.T("Ширина панели в пикселях."),
            180, 520, 280, "px",
            Function(p) p.RecipientsOverlayWidth, Sub(p, v) p.RecipientsOverlayWidth = v)
        width.Key = "RecipientsOverlayWidth"
        width.EnabledWhen = isOn
        width.DisabledReason = why

        Dim fontSize = PageRows.Number(ctx, "recipients_font", Localization.T("Размер текста"),
            Localization.T("Размер текста в пунктах."),
            9, 18, 9, "pt",
            Function(p) p.RecipientsOverlayFontSize, Sub(p, v) p.RecipientsOverlayFontSize = v)
        fontSize.Key = "RecipientsOverlayFontSize"
        fontSize.EnabledWhen = isOn
        fontSize.DisabledReason = why

        Dim opacity = PageRows.Number(ctx, "recipients_opacity", Localization.T("Непрозрачность"),
            Localization.T("Непрозрачность фона таблицы в процентах: чем меньше, тем прозрачнее."),
            40, 100, 88, "%",
            Function(p) p.RecipientsOverlayOpacity, Sub(p, v) p.RecipientsOverlayOpacity = v)
        opacity.Key = "RecipientsOverlayOpacity"
        opacity.EnabledWhen = isOn
        opacity.DisabledReason = why

        Dim rows = PageRows.Number(ctx, "recipients_rows", Localization.T("Видимые строки"),
            Localization.T("Лишние строки будут доступны прокруткой."),
            3, 11, 11, Nothing,
            Function(p) p.RecipientsOverlayVisibleRows, Sub(p, v) p.RecipientsOverlayVisibleRows = v)
        rows.Key = "RecipientsOverlayVisibleRows"
        rows.EnabledWhen = isOn
        rows.DisabledReason = why

        Dim resetCommand As New KitCommand("recipients_position_reset", Localization.T("Сбросить"),
            Function(c)
                ctx.Host.ResetRecipientsOverlayPosition()
                Return Task.CompletedTask
            End Function) With {.Glyph = "action.reset"}
        Dim resetRow As New ActionSetting("recipients_position_reset", Localization.T("Сброс позиции панели получателей")) With {
            .Description = Localization.T("Возвращает панель в выбранный угол из любого состояния, включая потерянную позицию."),
            .Commands = New KitCommand() {resetCommand},
            .EnabledWhen = isOn,
            .DisabledReason = why}

        Return New SettingGroup("overlay", Localization.T("Таблица получателей поверх изображения")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {show, position, width, fontSize, opacity, rows, resetRow}}
    End Function

    Private Shared Function ReadResourceItems(ctx As ViewerPageContext) As (Caption As String, Tooltip As String, Path As String)()
        Return RecipientDestinationMenu.Items(Function() ctx.Host.ResourceCatalog())
    End Function

    Private Shared Function SelectedRow(c As CommandContext) As RecipientSlotRow
        If c Is Nothing OrElse c.SelectedRows Is Nothing OrElse c.SelectedRows.Count = 0 Then Return Nothing
        Return TryCast(c.SelectedRows(0), RecipientSlotRow)
    End Function

    Private Shared Function SelectedSlot(c As CommandContext) As Integer
        Dim row As RecipientSlotRow = SelectedRow(c)
        If row IsNot Nothing Then Return row.Slot
        If c IsNot Nothing AndAlso c.SelectedKeys IsNot Nothing AndAlso c.SelectedKeys.Count > 0 Then
            Dim parsed As Integer
            If Integer.TryParse(c.SelectedKeys(0), System.Globalization.NumberStyles.Integer,
                                System.Globalization.CultureInfo.InvariantCulture, parsed) Then
                Return parsed
            End If
        End If
        Return 0
    End Function

    Private Shared Function VerdictStateOf(verdict As SlotVerdict) As Integer
        If verdict Is Nothing Then Return -1
        Return CInt(verdict.State)
    End Function

    Private Shared Function HealthGlyph(row As RecipientSlotRow) As String
        If row Is Nothing OrElse row.Slot < RecipientSlotStore.FirstSlot OrElse String.IsNullOrEmpty(row.Folder) OrElse row.Verdict Is Nothing Then
            Return Nothing
        End If
        Select Case row.Verdict.State
            Case SlotState.Ready : Return "status.ok"
            Case SlotState.WillBeCreated : Return "status.warning"
            Case SlotState.Missing, SlotState.Denied, SlotState.Invalid, SlotState.Unreachable
                Return "status.error"
            Case Else : Return Nothing
        End Select
    End Function

    Private Shared Function HealthTone(row As RecipientSlotRow) As Tone
        If row Is Nothing OrElse row.Slot < RecipientSlotStore.FirstSlot OrElse String.IsNullOrEmpty(row.Folder) OrElse row.Verdict Is Nothing Then
            Return Tone.Neutral
        End If
        Select Case row.Verdict.State
            Case SlotState.Ready : Return Tone.Ok
            Case SlotState.WillBeCreated : Return Tone.Warning
            Case SlotState.Missing, SlotState.Denied, SlotState.Invalid, SlotState.Unreachable
                Return Tone.Danger
            Case Else : Return Tone.Neutral
        End Select
    End Function

    Private Shared Function SlotDetails(ctx As ViewerPageContext, row As RecipientSlotRow) As SettingGroup()
        If row Is Nothing OrElse row.Slot < RecipientSlotStore.FirstSlot OrElse row.Verdict Is Nothing Then
            Return Array.Empty(Of SettingGroup)()
        End If
        Dim note As String = ctx.Host.SlotHealthNote(row.Verdict)
        If String.IsNullOrEmpty(note) Then Return Array.Empty(Of SettingGroup)()
        Return New SettingGroup() {
            New SettingGroup("slot_details", String.Empty) With {
                .Collapsible = False,
                .Rows = New SettingBase() {
                    New InfoSetting("recipients_slot_health", String.Empty) With {
                        .Value = Function() note,
                        .Tone = Function() HealthTone(row)}}}}
    End Function

    Private NotInheritable Class Unsubscribe
        Implements IDisposable
        Private ReadOnly _release As Action

        Friend Sub New(release As Action)
            _release = release
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            If _release IsNot Nothing Then _release.Invoke()
        End Sub
    End Class

End Class
#End If
