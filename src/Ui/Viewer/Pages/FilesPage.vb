#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Globalization
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page `files` of the window `settings` (structure/v-settings-a.md section 7, slice 20-D2). Every row AtOnce.
''' Rows of the preferences object go through <see cref="PageRows"/>; the two opt-outs <c>no_confirmation</c> and
''' <c>no_jpeg_confirmation</c> are flags of Common_Module, written directly and followed by
''' <c>ctx.Host.SaveSettingsNow()</c>. They stay plain rows, always visible and enabled (owner rule: the opt-out of a
''' confirmation is never removed or hidden).</summary>
Friend NotInheritable Class FilesPage
    Private Sub New()
    End Sub

    ''' <summary>The cached answer of "is the viewer in «Открыть с помощью» for .fd-sec" (structure 7.4 row 6): the registry
    ''' read runs in the page's Refresh off the UI thread and after the command, never inside an Availability lambda.</summary>
    Private Shared _secureRegistered As Boolean

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("files", Localization.T("Файлы"), "content.folder") With {
            .IdentityInk = "settingsNavFiles",
            .Purpose = Localization.T("Что происходит при копировании, перемещении и удалении файла и как читаются архивы и защищённые файлы."),
            .HelpId = "settings.files",
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Return New SettingsPage With {
            .Groups = New SettingGroup() {BasicGroup(ctx), ConfirmGroup(ctx), SecureGroup(ctx)},
            .Refresh = Function(ct) Task.Run(Sub() _secureRegistered = ctx.Host.SecureOpenWithRegistered())}
    End Function

    Private Shared Function Defaulted(row As BoolSetting, key As String, value As Boolean) As BoolSetting
        row.Key = key
        row.DefaultValue = Function() value
        Return row
    End Function

    Private Shared Function Defaulted(row As ChoiceSetting, key As String, value As String) As ChoiceSetting
        row.Key = key
        row.DefaultValue = Function() value
        Return row
    End Function

    Private Shared Function Keyed(row As NumberSetting, key As String) As NumberSetting
        row.Key = key
        Return row
    End Function

    ' ---- 7.2 basic «Копирование и перемещение» ---------------------------------------------------------------------

    Private Shared Function BasicGroup(ctx As ViewerPageContext) As SettingGroup
        Dim advance = Defaulted(PageRows.Bool(ctx, "advance_after_copy", Localization.T("Переходить к следующему файлу после копирования"),
            Localization.T("После копирования сразу показывается следующий файл. Снимите галочку, чтобы остаться на текущем."),
            Function(p) p.AdvanceAfterCopy, Sub(p, v) p.AdvanceAfterCopy = v), "AdvanceAfterCopy", True)

        Dim collision = Defaulted(PageRows.Choice(ctx, "name_collision", Localization.T("Совпадение имён"),
            Localization.T("Что делать, если в папке-получателе уже есть файл с тем же именем."),
            Function() PageRows.Items("ask", Localization.T("Спрашивать"), "skip", Localization.T("Пропустить"), "rename", Localization.T("Сохранить оба"), "replace", Localization.T("Заменить")),
            Function(p) p.NameCollisionPolicy, Sub(p, v) p.NameCollisionPolicy = v), "NameCollisionPolicy", "ask")

        Dim after = Defaulted(PageRows.Choice(ctx, "after_file_operation", Localization.T("После копирования или перемещения"),
            Localization.T("Выберите, что показывать после успешной операции."),
            Function() PageRows.Items("next", Localization.T("Следующий файл"), "stay", Localization.T("Остаться на текущем"), "closeIfEmpty", Localization.T("Закрыть, если файлов не осталось")),
            Function(p) p.AfterFileOperation, Sub(p, v) p.AfterFileOperation = v), "AfterFileOperation", "next")

        Dim reveal = Defaulted(PageRows.Bool(ctx, "reveal_status_on_file_op", Localization.T("Показывать статусную строку при операциях с файлами"),
            Localization.T("При копировании, переносе и удалении статусная панель появляется, даже если она не закреплена, и исчезает через 3 секунды после последней операции."),
            Function(p) p.RevealStatusOnFileOperation, Sub(p, v) p.RevealStatusOnFileOperation = v), "RevealStatusOnFileOperation", False)

        Dim create = Defaulted(PageRows.Bool(ctx, "create_missing_destination", Localization.T("Создавать отсутствующий каталог получателя"),
            Localization.T("Если у каталога-получателя нет только последней папки, а та, что над ней, доступна - папка создаётся при первом переносе. Выключено - такой каталог считается ненайденным."),
            Function(p) p.CreateMissingDestination, Sub(p, v) p.CreateMissingDestination = v), "CreateMissingDestination", True)

        Return New SettingGroup("basic", Localization.T("Копирование и перемещение")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {advance, collision, after, reveal, create}}
    End Function

    ' ---- 7.3 confirm «Удаление и подтверждения» --------------------------------------------------------------------

    Private Shared Function ConfirmGroup(ctx As ViewerPageContext) As SettingGroup
        Dim recycle = Defaulted(PageRows.Bool(ctx, "delete_to_recycle_bin", Localization.T("Удалять в Корзину"),
            Localization.T("На сетевом диске и съёмном носителе Корзины нет - там файл удаляется безвозвратно, и программа скажет об этом. Shift+DEL всегда удаляет мимо Корзины."),
            Function(p) p.DeleteToRecycleBin, Sub(p, v) p.DeleteToRecycleBin = v), "DeleteToRecycleBin", True)

        Dim confirm = Defaulted(PageRows.Choice(ctx, "confirm_delete", Localization.T("Спрашивать перед удалением"),
            Localization.T("Средний вариант удобен для быстрой разборки: удаление в Корзину проходит молча, а безвозвратное всё равно спросит."),
            Function() PageRows.Items("always", Localization.T("Всегда"), "permanentOnly", Localization.T("Только если файл не попадёт в Корзину"), "never", Localization.T("Никогда")),
            Function(p) p.ConfirmDelete, Sub(p, v) p.ConfirmDelete = v), "ConfirmDelete", "always")

        ' One switch silences one kind of question (APP-BEHAVIOUR rule 5), and its caption names that question.
        Dim noConfirmation As New BoolSetting("no_confirmation", Localization.T("Не спрашивать перед переносом и копированием из панели миниатюр")) With {
            .Description = Localization.T("Панель миниатюр переносит и копирует выбранные файлы без вопроса и без сообщения об успехе. Удаление настраивается отдельно."),
            .Key = "NoRequestBeforeFileOperation",
            .DefaultValue = Function() False,
            .Read = Function() Is_no_request_before_file_operation,
            .Write = Sub(v)
                         Is_no_request_before_file_operation = v
                         ctx.Host.SaveSettingsNow()
                     End Sub}

        Dim noJpegQuestion As New BoolSetting("no_jpeg_confirmation", Localization.T("Не спрашивать перед пересжатием JPEG")) With {
            .Description = Localization.T("Редактор сохраняет правки поверх файла JPEG без вопроса. Повторное сжатие необратимо."),
            .Key = "NoRequestBeforeJpegRecompress",
            .DefaultValue = Function() False,
            .Read = Function() Is_no_request_before_jpeg_recompress,
            .Write = Sub(v)
                         Is_no_request_before_jpeg_recompress = v
                         ctx.Host.SaveSettingsNow()
                     End Sub}

        Return New SettingGroup("confirm", Localization.T("Удаление и подтверждения")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {recycle, confirm, noConfirmation, noJpegQuestion}}
    End Function

    ' ---- 7.4 secure «Архивы и защищённые файлы» (collapsed) --------------------------------------------------------

    Private Shared Function SecureGroup(ctx As ViewerPageContext) As SettingGroup
        Dim entryLimit = Keyed(PageRows.Number(ctx, "archive_entry_limit", Localization.T("Лимит одной записи архива"),
            Localization.T("Запись крупнее этого не распаковывается, а показывает честный отказ вместо картинки."),
            ModernViewerPreferences.ArchiveMaxEntryMbMin, ModernViewerPreferences.ArchiveMaxEntryMbMax, 512, Localization.T("МБ"),
            Function(p) p.ArchiveMaxEntryMb, Sub(p, v) p.ArchiveMaxEntryMb = v), "ArchiveMaxEntryMb")

        Dim entriesLimit = Keyed(PageRows.Number(ctx, "archive_entries_limit", Localization.T("Лимит записей в архиве"),
            Localization.T("Архив с большим числом записей показывается обрезанным до этого количества, и строка состояния предупреждает об этом."),
            ModernViewerPreferences.ArchiveMaxEntriesMin, ModernViewerPreferences.ArchiveMaxEntriesMax, 20000, Nothing,
            Function(p) p.ArchiveMaxEntries, Sub(p, v) p.ArchiveMaxEntries = v), "ArchiveMaxEntries")

        Dim inNavigation = Defaulted(PageRows.Bool(ctx, "secure_in_navigation", Localization.T("Показывать защищённые файлы в папке"),
            Localization.T("Файлы .fd-sec попадают в список папки и считаются в счётчике. Что внутри - неизвестно, пока файл не открыт паролем."),
            Function(p) p.SecureIncludeInNavigation, Sub(p, v) p.SecureIncludeInNavigation = v), "SecureIncludeInNavigation", True)

        ' Only the number of minutes is a setting: the password itself lives in the program's memory and is never shown here.
        Dim remember = Keyed(PageRows.Number(ctx, "secure_remember_minutes", Localization.T("Помнить пароль"),
            Localization.T("Пароль хранится только в памяти программы и нигде не записывается. 0 - помнить до закрытия программы."),
            ModernViewerPreferences.SecureRememberMinutesMin, ModernViewerPreferences.SecureRememberMinutesMax, 15, Localization.T("мин"),
            Function(p) p.SecureRememberMinutes, Sub(p, v) p.SecureRememberMinutes = v), "SecureRememberMinutes")

        Dim trueName = Defaulted(PageRows.Bool(ctx, "secure_show_true_name", Localization.T("Показывать настоящее имя файла"),
            Localization.T("Открытый контейнер показывает имя файла, который в нём спрятан - в строке состояния и в подписи поверх картинки. Выключите, если на экран смотрит кто-то ещё."),
            Function(p) p.SecureShowTrueName, Sub(p, v) p.SecureShowTrueName = v), "SecureShowTrueName", True)

        Return New SettingGroup("secure", Localization.T("Архивы и защищённые файлы")) With {
            .InitiallyOpen = False,
            .Summary = Function() SecureSummary(ctx.Preferences.Invoke()),
            .Rows = New SettingBase() {entryLimit, entriesLimit, inNavigation, remember, trueName, OpenWithRow(ctx)}}
    End Function

    ''' <summary>Structure 7.4 Summary: the words of the first two rows, as the old collapsed header showed them.</summary>
    Friend Shared Function SecureSummary(p As ModernViewerPreferences) As String
        Return String.Format(CultureInfo.CurrentCulture, "{0}: {1}; {2}: {3}",
                             Localization.T("Лимит одной записи архива"), p.ArchiveMaxEntryMb,
                             Localization.T("Лимит записей в архиве"), p.ArchiveMaxEntries)
    End Function

    ''' <summary>FALLBACK FORM of structure 7.4 row 6 (the kit has no KitCommand.LiveGlyph, gap K7): two commands with exclusive
    ''' Availability over the cached registry state instead of one command with a live caption and glyph.</summary>
    Private Shared Function OpenWithRow(ctx As ViewerPageContext) As ActionSetting
        Dim add As New KitCommand("secure_open_with_add", Localization.T("Добавить в «Открыть с помощью»"),
            Function(c) SetOpenWith(ctx, c, register:=True)) With {
            .Glyph = "action.add",
            .Availability = Function() If(_secureRegistered, Availability.Absent, Availability.Ready)}
        Dim remove As New KitCommand("secure_open_with_remove", Localization.T("Убрать из «Открыть с помощью»"),
            Function(c) SetOpenWith(ctx, c, register:=False)) With {
            .Glyph = "action.remove",
            .Availability = Function() If(_secureRegistered, Availability.Ready, Availability.Absent)}
        Return New ActionSetting("secure_open_with", Localization.T("Контейнеры .fd-sec")) With {
            .Description = Localization.T("Добавляет программу в меню «Открыть с помощью» для .fd-sec, ничего не отбирая у той программы, которой эти файлы принадлежат сейчас."),
            .Commands = New KitCommand() {add, remove}}
    End Function

    ''' <summary>Runs the register or unregister call, then re-reads the registry (what it says now, not what was asked); a
    ''' failure goes to the window's status line with the Danger tone (structure 7.4, Failure).</summary>
    Private Shared Async Function SetOpenWith(ctx As ViewerPageContext, c As CommandContext, register As Boolean) As Task
        Dim ok As Boolean = Await Task.Run(Function() ctx.Host.SetSecureOpenWith(register))
        _secureRegistered = Await Task.Run(Function() ctx.Host.SecureOpenWithRegistered())
        If Not ok Then c.Session.Notify(Localization.T("Не удалось изменить запись в реестре"), Tone.Danger)
        Await c.Session.RefreshAsync()
    End Function
End Class
#End If
