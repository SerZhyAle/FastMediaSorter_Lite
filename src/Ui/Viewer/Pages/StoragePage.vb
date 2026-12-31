#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Collections.Concurrent
Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page `storage` of the window `settings` (structure/v-settings-a.md section 13, slice 20-F2). One group without a
''' caption: four cache limits, the OCR disk-cache switch and the OCR limit; each limit carries the clear command of its cache.
''' The sizes are measured by the page <c>Refresh</c> off the UI thread and kept in memory, so a command caption never
''' touches the disk (structure 13.3).</summary>
Friend NotInheritable Class StoragePage
    Private Sub New()
    End Sub

    ''' <summary>The five clear commands in the order of structure 13.3 / spec 20-F2.</summary>
    Friend Shared ReadOnly CacheIds As String() = {
        StorageMeasurements.DecodeId, StorageMeasurements.ThumbId, StorageMeasurements.OcrId,
        StorageMeasurements.ArchiveId, StorageMeasurements.RemoteId}

    ''' <summary>Where the caches live; a test points it at a temp folder (the product reads the live folders).</summary>
    Friend Shared Locations As Func(Of CacheLocations) = Function() CacheLocationsLive.Current()

    ''' <summary>The last measurement of each cache, and the failures of the last <c>Refresh</c>.</summary>
    Friend NotInheritable Class Sizes
        Friend ReadOnly Bytes As New ConcurrentDictionary(Of String, Long)(StringComparer.Ordinal)
        Friend ReadOnly Failures As New ConcurrentDictionary(Of String, Exception)(StringComparer.Ordinal)

        ''' <summary>Measures every cache; a cache that throws is logged and kept as a failure (no size).</summary>
        Friend Sub MeasureAll(ct As CancellationToken)
            Failures.Clear()
            For Each id As String In CacheIds
                If ct.IsCancellationRequested Then Return
                Measure(id)
            Next
        End Sub

        Friend Sub Measure(id As String)
            Try
                Bytes(id) = StorageMeasurements.Bytes(id, Locations.Invoke())
                Dim ignored As Exception = Nothing
                Failures.TryRemove(id, ignored)
            Catch ex As Exception
                AppFileLogger.LogException("Settings: measuring " & id, ex)
                Dim old As Long
                Bytes.TryRemove(id, old)
                Failures(id) = ex
            End Try
        End Sub

        ''' <summary>«Очистить: {0} МБ» once measured, else «Очистить» (memory only).</summary>
        Friend Function Caption(id As String) As String
            Dim value As Long
            If Bytes.TryGetValue(id, value) Then
                Return Localization.TF("Очистить: {0} МБ", StorageMeasurements.Megabytes(value))
            End If
            Return Localization.T("Очистить")
        End Function

        Friend Function IsEmpty(id As String) As Boolean
            Dim value As Long
            Return Bytes.TryGetValue(id, value) AndAlso value = 0
        End Function
    End Class

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("storage", Localization.T("Хранилище"), "content.disk-container") With {
            .IdentityInk = "settingsNavStorage",
            .Purpose = Localization.T("Кэши программы: сколько места они могут занять, сколько занимают сейчас и как их очистить."),
            .HelpId = "settings.storage",
            .Content = Function() Build(ctx, New Sizes())}
    End Function

    Friend Shared Function Build(ctx As ViewerPageContext, sizes As Sizes) As SettingsPage
        Return New SettingsPage With {
            .Groups = New SettingGroup() {BasicGroup(ctx, sizes)},
            .Refresh = Function(ct) Task.Run(Sub() sizes.MeasureAll(ct)),
            .RefreshEvery = TimeSpan.Zero,
            .Commands = New KitCommand() {RefreshCommand(sizes)}}
    End Function

    ''' <summary>Structure 13.3 page command: runs the page <c>Refresh</c>; a cache whose measurement failed is told once.</summary>
    Private Shared Function RefreshCommand(sizes As Sizes) As KitCommand
        Return New KitCommand("storage_refresh", Localization.T("Обновить"),
            Async Function(c)
                Await c.Session.RefreshAsync()
                For Each failure As Exception In sizes.Failures.Values
                    c.Session.Notify(Localization.TF("Не удалось измерить: {0}. Кнопка «Обновить» повторит попытку.", FailureText.Describe(failure)), Tone.Warning)
                    Exit For
                Next
            End Function) With {
            .Glyph = "action.refresh",
            .Shortcut = "F5"}
    End Function

    ''' <summary>The clear command of one cache (structure 13.3, spec 20-F2).</summary>
    Private Shared Function ClearCommand(ctx As ViewerPageContext, sizes As Sizes, id As String) As KitCommand
        Return New KitCommand(id, Localization.T("Очистить"),
            Async Function(c)
                Try
                    Dim result As CacheCleanupResult = Await Task.Run(Function() StorageMeasurements.Clear(
                        id, Locations.Invoke(),
                        AddressOf ctx.Host.ClearOcrDiskCache,
                        AddressOf ctx.Host.ClearOcrMemoryCache))
                    If result Is Nothing Then result = CacheCleanupResult.Empty
                    For Each failure As CacheCleanupFailure In result.Failures
                        AppFileLogger.LogException("Settings: clearing " & id & " (" & failure.Path & ")", failure.Cause)
                    Next
                    c.Session.Notify(StorageMeasurements.OutcomeText(id, result), ToneFor(result))
                Catch ex As Exception
                    AppFileLogger.LogException("Settings: clearing " & id, ex)
                    c.Session.Notify(FailureText.Describe(ex), Tone.Danger)
                End Try
                Await c.Session.RefreshAsync()
            End Function) With {
            .Glyph = "action.clear-all",
            .LiveCaption = Function() sizes.Caption(id),
            .CanRun = Function(c) Not sizes.IsEmpty(id),
            .DisabledReason = Function(c) If(sizes.IsEmpty(id), Localization.T("Очищать нечего: кэш пуст."), Nothing),
            .Confirm = Function(c) PageRows.Question(id, Localization.T("Хранилище"), StorageMeasurements.ConfirmText(id),
                                                    Localization.T("Очистить"), destructive:=True)}
    End Function

    ''' <summary>Maps a cleanup outcome to the notification tone (STORAGE-MANAGEMENT 0.1 section 2.4 rule 3).</summary>
    Friend Shared Function ToneFor(result As CacheCleanupResult) As Tone
        If result Is Nothing OrElse result.IsComplete Then Return Tone.Ok
        If result.HasFailures AndAlso result.DeletedCount = 0 AndAlso Not result.HasSkippedActive Then Return Tone.Danger
        Return Tone.Warning
    End Function

    ''' <summary>D-sto-2: the limit's description, one space, the description of the old usage row.</summary>
    Private Shared Function Joined(limit As String, usage As String) As String
        Return limit & " " & usage
    End Function

    Private Shared Function Limit(ctx As ViewerPageContext, sizes As Sizes, id As String, caption As String, description As String,
                                  minimum As Integer, maximum As Integer, defaultValue As Integer, clearId As String,
                                  read As Func(Of ModernViewerPreferences, Integer),
                                  write As Action(Of ModernViewerPreferences, Integer)) As NumberSetting
        Dim row As NumberSetting = PageRows.Number(ctx, id, caption, description, minimum, maximum, defaultValue,
                                                   Localization.T("МБ"), read, write)
        row.Command = ClearCommand(ctx, sizes, clearId)
        Return row
    End Function

    Private Shared Function BasicGroup(ctx As ViewerPageContext, sizes As Sizes) As SettingGroup
        Dim editor As OcrSettingsEditor = OcrPage.OcrEditorFor(ctx)

        Dim decode As NumberSetting = Limit(ctx, sizes, "decode_cache_limit", Localization.T("Кэш декодирования"),
            Joined(Localization.T("Ускоряет повторное открытие анимаций и медленных форматов. 0 отключает кэш."),
                   Localization.T("Сколько места занимают сохранённые результаты декодирования. Очистка не меняет сами изображения - они декодируются заново.")),
            0, 8192, 512, StorageMeasurements.DecodeId,
            Function(p) p.DecodeCacheMaxMb, Sub(p, v) p.DecodeCacheMaxMb = v)
        decode.Key = "DecodeCacheMaxMb"

        Dim thumbs As NumberSetting = Limit(ctx, sizes, "thumb_cache_limit", Localization.T("Кэш миниатюр панели"),
            Joined(Localization.T("Ускоряет повторное открытие панели F3; значение 0 отключает кэш миниатюр."),
                   Localization.T("Сколько места занимают сохранённые миниатюры. Очистка не удаляет исходные файлы - миниатюры строятся заново.")),
            0, 4096, 256, StorageMeasurements.ThumbId,
            Function(p) p.PanelThumbCacheMb, Sub(p, v) p.PanelThumbCacheMb = v)
        thumbs.Key = "PanelThumbCacheMb"

        Dim archive As NumberSetting = Limit(ctx, sizes, "archive_cache_limit", Localization.T("Лимит кэша архивов"),
            Joined(Localization.T("Сколько места на диске может занимать временная распаковка одного открытого архива."),
                   Localization.T("Сколько места занимают временные копии записей открытых архивов. Очистка убирает только оставшиеся копии - открытый архив продолжит работать.")),
            ModernViewerPreferences.ArchiveCacheMaxMbMin, ModernViewerPreferences.ArchiveCacheMaxMbMax, 2048, StorageMeasurements.ArchiveId,
            Function(p) p.ArchiveCacheMaxMb, Sub(p, v) p.ArchiveCacheMaxMb = v)
        archive.Key = "ArchiveCacheMaxMb"

        Dim remote As NumberSetting = Limit(ctx, sizes, "remote_cache_limit", Localization.T("Кэш сетевых ресурсов"),
            Joined(Localization.T("Ограничивает временные копии файлов сетевых ресурсов."),
                   Localization.T("Сколько места занимают временные копии файлов сетевых ресурсов. Очистка не прерывает активные подключения - копия загрузится заново при обращении.")),
            ModernViewerPreferences.RemoteCacheMaxMbMin, ModernViewerPreferences.RemoteCacheMaxMbMax, RemoteCacheStore.Default_Max_Mb,
            StorageMeasurements.RemoteId,
            Function(p) p.RemoteCacheMaxMb, Sub(p, v) p.RemoteCacheMaxMb = v)
        remote.Key = "RemoteCacheMaxMb"

        Dim confirmLargeRemote As BoolSetting = PageRows.Bool(ctx, "confirm_large_remote_download",
            Localization.T("Спрашивать перед загрузкой больших удалённых файлов"),
            Localization.T("Показывать подтверждение со свободным местом на диске перед временной загрузкой большого файла с другого компьютера."),
            Function(p) p.ConfirmLargeRemoteDownload, Sub(p, v) p.ConfirmLargeRemoteDownload = v)
        confirmLargeRemote.Key = "ConfirmLargeRemoteDownload"
        confirmLargeRemote.DefaultValue = Function() True

        Dim diskCache As New BoolSetting("ocr_disk_cache", Localization.T("Кэшировать результаты на диске")) With {
            .Description = Localization.T("Сохраняет распознанный текст, чтобы повторно не обрабатывать файл."),
            .Key = "OcrDiskCache",
            .DefaultValue = Function() True,
            .Read = Function() editor.ReadDiskCache(),
            .Write = Sub(v) editor.WriteDiskCache(v)}             ' WriteDiskCache marks the preferences dirty itself

        Dim ocrLimit As New NumberSetting("ocr_cache_limit", Localization.T("Максимальный размер OCR-кэша")) With {
            .Description = Joined(Localization.T("0 отключает дисковый кэш; -1 снимает ограничение. При заполнении удаляются старые результаты."),
                                  Localization.T("Сколько места занимают сохранённые результаты распознавания и перевода. Очистка не меняет настройки OCR и не удаляет языковые данные - текст распознаётся заново.")),
            .Key = "OcrDiskCacheMaxMb",
            .Minimum = -1, .Maximum = 1024, .Increment = 1,
            .Unit = Localization.T("МБ"),
            .DefaultValue = Function() 250,
            .Read = Function() OcrLimitOf(editor.ReadDiskCache(), ctx.Preferences.Invoke().OcrDiskCacheMaxMb),
            .Write = Sub(v) WriteOcrLimit(ctx, editor, v),
            .Command = ClearCommand(ctx, sizes, StorageMeasurements.OcrId)}

        Return New SettingGroup("basic", String.Empty) With {
            .InitiallyOpen = True,
            .Collapsible = False,
            .Rows = New SettingBase() {decode, thumbs, archive, remote, confirmLargeRemote, diskCache, ocrLimit, TempFolderRow()}}
    End Function

    ''' <summary>The user's folder for temporary files (FMSWIN-1181); one value serves the viewer and the Share Manager.</summary>
    Private Shared Function TempFolderRow() As PathSetting
        Return New PathSetting("temp_folder", Localization.T("Папка временных файлов")) With {
            .Description = Localization.T("Здесь программы хранят временные файлы; папку можно разместить на быстром диске. Пустое поле - системная папка TEMP Windows. Изменение действует после перезапуска программ."),
            .Key = TempFolderSetting.ValueName,
            .PathKind = PathKind.Folder,
            .MustExist = False,
            .DefaultValue = Function() String.Empty,
            .Validate = Function(v) TempFolderRefusal(v),
            .Read = Function() TempFolderSetting.Read(),
            .Write = Sub(v) TempFolderSetting.Write(v)}
    End Function

    ''' <summary>Why a typed or chosen folder is not stored, or Nothing when it is accepted.</summary>
    Friend Shared Function TempFolderRefusal(value As String) As String
        Dim chosen As String = If(value, "").Trim()
        If chosen.Length = 0 OrElse TempFolderSetting.IsUsablePath(chosen) Then Return Nothing
        Return Localization.T("Нужен полный путь к папке на диске с буквой, например D:\Temp. Сетевые пути не подходят.")
    End Function

    ''' <summary>Structure 13.2 row 6: 0 = the disk cache is off, -1 = no limit (stored 0), else the stored megabytes.</summary>
    Friend Shared Function OcrLimitOf(diskCache As Boolean, storedMb As Integer) As Integer
        If Not diskCache Then Return 0
        Return If(storedMb = 0, -1, storedMb)
    End Function

    ''' <summary>Structure 13.2 row 6 write: the switch follows the value; a non-zero value is stored (-1 as 0 = no limit).</summary>
    Private Shared Sub WriteOcrLimit(ctx As ViewerPageContext, editor As OcrSettingsEditor, value As Integer)
        If value <> 0 Then PageRows.Store(ctx, Sub(p) p.OcrDiskCacheMaxMb = Math.Max(0, value))
        editor.WriteDiskCache(value <> 0)                       ' marks the preferences dirty
        ctx.Host.OnOcrSettingsEdited(False, False)
    End Sub
End Class
#End If
