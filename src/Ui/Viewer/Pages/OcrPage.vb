#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Collections.Generic
Imports System.Runtime.CompilerServices
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page `ocr` of the window `settings` (structure/v-settings-a.md section 11, slice 20-F1). Every row AtOnce. Every
''' write goes through <see cref="OcrSettingsEditor"/> (shared with the page `translation`, <see cref="OcrEditorFor"/>) and ends
''' in <c>ctx.Host.MarkSettingsDirty()</c> (the viewer's flush timer then saves; the kit has no close hook). The row
''' `ocr_download` is the page's only state: measured off the UI thread by <c>Refresh</c> and after a commit of the rows
''' `ocr_source` and `ocr_quality`.</summary>
Friend NotInheritable Class OcrPage
    Private Sub New()
    End Sub

    ''' <summary>The editors, one per page context (both pages of a window share the context and so the editor).</summary>
    Private Shared ReadOnly Editors As New ConditionalWeakTable(Of ViewerPageContext, OcrSettingsEditor)()

    ''' <summary>The disk probe of "is the OCR engine installed"; a test replaces it (the facts that do run in the process-state collection).</summary>
    Friend Shared RuntimeProbe As Func(Of Boolean) = Function() OptionalRuntimeManager.HasOcrRuntime()

    ''' <summary>The one <see cref="OcrSettingsEditor"/> of <paramref name="ctx"/>, created on first use (20-F1).</summary>
    Friend Shared Function OcrEditorFor(ctx As ViewerPageContext) As OcrSettingsEditor
        Return Editors.GetValue(ctx, Function(key) New OcrSettingsEditor(New OcrEditorPorts With {
            .Settings = Function() key.Host.EnsureOcrSettings(),
            .Edited = Sub(rebuildEngine, maybeAutoRun) key.Host.OnOcrSettingsEdited(rebuildEngine, maybeAutoRun),
            .ClearResults = Sub() key.Host.ClearOcrResultCache(),
            .SetOverlayVisible = Sub(visible) key.Host.SetOcrOverlayVisibility(visible),
            .MarkDirty = Sub() key.Host.MarkSettingsDirty()}))
    End Function

    ''' <summary>The measured state of the language data, kept in memory so a row reads it without touching the disk.</summary>
    Private NotInheritable Class PackState
        Friend RuntimePresent As Boolean = True
        Friend Missing As IReadOnlyList(Of String) = Array.Empty(Of String)()
        Friend TessLangs As String = String.Empty
        ''' <summary>Whether the current quality setting is `best` - the tier whose sizes the state line names
        ''' (FMSWIN-0629, OCR-OVERLAY 1.5 A.3).</summary>
        Friend PreferBest As Boolean
        Friend Measured As Boolean
        Friend Busy As Boolean

        ''' <summary>The two disk reads; call off the UI thread (or from a commit handler, which runs once).</summary>
        Friend Sub Measure(ctx As ViewerPageContext)
            Dim editor As OcrSettingsEditor = OcrEditorFor(ctx)
            Dim tess As String = OcrTranslateSettings.TessLanguages(editor.ReadSource())
            Dim best As Boolean = String.Equals(editor.ReadQuality(), "best", StringComparison.Ordinal)
            Dim present As Boolean = RuntimeProbe.Invoke()
            Dim found As IReadOnlyList(Of String) = If(present, ctx.Host.MissingOcrPacks(tess, best), Array.Empty(Of String)())
            TessLangs = tess
            PreferBest = best
            RuntimePresent = present
            Missing = found
            Measured = True
        End Sub

        Friend Function Words() As String
            If Not Measured Then Return String.Empty
            If Not RuntimePresent Then Return Localization.T("OCR-движок не установлен.")
            ' FMSWIN-0629 (OCR-OVERLAY 1.5 A.3): the row answers the question the dialog asks -
            ' the per-language expected sizes and the source host, not only the codes.
            Return OcrPackStatus.MissingDetailText(Missing, PreferBest, TessLangs)
        End Function

        Friend Function IsBroken() As Boolean
            Return Measured AndAlso (Not RuntimePresent OrElse Missing.Count > 0)
        End Function
    End Class

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("ocr", Localization.T("OCR"), "action.extract-text") With {
            .IdentityInk = "settingsNavOcr",
            .Purpose = Localization.T("Распознавание текста на изображениях: язык, качество и языковые данные."),
            .HelpId = "settings.ocr",
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Dim state As New PackState()
        ' The write of a row has no session, so the two rows that change the pack are re-measured on commit (structure 11.1).
        Dim afterCommit As Action(Of String) =
            Sub(id As String)
                If id = "ocr_source" OrElse id = "ocr_quality" Then state.Measure(ctx)
            End Sub
        Return New SettingsPage With {
            .Groups = New SettingGroup() {BasicGroup(ctx, state)},
            .Refresh = Function(ct) Task.Run(Sub() state.Measure(ctx)),
            .AfterCommit = afterCommit}
    End Function

    ''' <summary>Runs a write and then marks the preferences changed.</summary>
    Private Shared Sub Dirty(ctx As ViewerPageContext, write As Action)
        write()
        ctx.Host.MarkSettingsDirty()
    End Sub

    ''' <summary>Rows 2-5 are greyed while OCR is off; the reason is the description plus the switch to turn on (structure 11.2 row 2).</summary>
    Private Shared Sub GreyUntilEnabled(row As SettingBase, editor As OcrSettingsEditor, description As String)
        row.EnabledWhen = Function() editor.ReadEnabled()
        row.DisabledReason = Function() description & " " & Localization.TF("Доступно при включении: {0}.", Localization.T("Включить OCR"))
    End Sub

    Private Shared Function BasicGroup(ctx As ViewerPageContext, state As PackState) As SettingGroup
        Dim editor As OcrSettingsEditor = OcrEditorFor(ctx)

        Dim enabled As New BoolSetting("ocr_enabled", Localization.T("Включить OCR")) With {
            .Description = Localization.T("Разрешает распознавание текста на открытых изображениях."),
            .Key = "OcrEnabled",
            .DefaultValue = Function() False,
            .Read = Function() editor.ReadEnabled(),
            .Write = Sub(v) Dirty(ctx, Sub() editor.WriteEnabled(v))}

        Dim autoRun As New BoolSetting("ocr_auto", Localization.T("Запускать автоматически")) With {
            .Description = Localization.T("Распознаёт текст без отдельной команды после открытия изображения."),
            .Key = "OcrAutoMode",
            .DefaultValue = Function() False,
            .Read = Function() editor.ReadAuto(),
            .Write = Sub(v) Dirty(ctx, Sub() editor.WriteAuto(v))}
        GreyUntilEnabled(autoRun, editor, autoRun.Description)

        Dim source As New ChoiceSetting("ocr_source", Localization.T("Язык исходного текста")) With {
            .Description = Localization.T("Язык надписей на изображении; автоопределение подходит большинству случаев."),
            .Key = "OcrSourceLang",
            .Choices = Function() LanguageItems(OcrLanguageCatalog.SourceLanguages()),
            .DefaultValue = Function() "auto",
            .Read = Function() editor.ReadSource(),
            .Write = Sub(v) Dirty(ctx, Sub() editor.WriteSource(v))}
        GreyUntilEnabled(source, editor, source.Description)

        Dim quality As New ChoiceSetting("ocr_quality", Localization.T("Качество распознавания")) With {
            .Description = Localization.T("Баланс между скоростью обработки и точностью результата."),
            .Key = "OcrModelQuality",
            .Choices = Function() PageRows.Items("fast", Localization.T("Быстрая (fast)"), "best", Localization.T("Лучшая (best, медленнее)")),
            .DefaultValue = Function() "fast",
            .Read = Function() If(editor.ReadQuality() = "best", "best", "fast"),
            .Write = Sub(v) Dirty(ctx, Sub() editor.WriteQuality(v))}
        GreyUntilEnabled(quality, editor, quality.Description)

        Dim mode As New ChoiceSetting("ocr_mode", Localization.T("Режим OCR")) With {
            .Description = Localization.T("Выберите подходящий способ разметки текста на изображении."),
            .Key = "OcrPageMode",
            .Choices = Function() PageRows.Items("auto", Localization.T("Авто (рекомендуется)"), "block", Localization.T("Один блок"), "sparse", Localization.T("Разреженный текст"),
                                                 "line", Localization.T("Одна строка"), "vertical", Localization.T("Вертикальный текст")),
            .DefaultValue = Function() "auto",
            .Read = Function() ModeOf(editor.ReadMode()),                  ' a stored code outside the list reads as auto
            .Write = Sub(v) Dirty(ctx, Sub() editor.WriteMode(v))}
        GreyUntilEnabled(mode, editor, mode.Description)

        Return New SettingGroup("basic", String.Empty) With {
            .InitiallyOpen = True,
            .Collapsible = False,
            .Rows = New SettingBase() {enabled, autoRun, source, quality, mode, DownloadRow(ctx, editor, state), PacksRow(ctx, state)}}
    End Function

    Private Shared Function ModeOf(stored As String) As String
        Select Case stored
            Case "block", "sparse", "line", "vertical" : Return stored
            Case Else : Return "auto"
        End Select
    End Function

    ''' <summary>The source languages as the picker shows them: «Автоопределение», then endonyms with the flag of the code (G53).</summary>
    Friend Shared Function LanguageItems(entries As IEnumerable(Of LanguageEntry)) As ChoiceItem()
        Dim items As New List(Of ChoiceItem)()
        For Each entry As LanguageEntry In entries
            items.Add(New ChoiceItem(entry.Code, entry.DisplayName()) With {
                .Image = If(String.Equals(entry.Code, "auto", StringComparison.Ordinal), Nothing, "flag." & entry.Code)})
        Next
        Return items.ToArray()
    End Function

    ' ---- row 6 ocr_download --------------------------------------------------------------------------------------

    Private Shared Function DownloadRow(ctx As ViewerPageContext, editor As OcrSettingsEditor, state As PackState) As StateSetting
        Dim download As New KitCommand("ocr-download", Localization.T("Скачать пакет распознавания"),
            Function(c) RunDownload(ctx, editor, state, c)) With {
            .Glyph = "action.download",
            .CanRun = Function(c) Not state.Busy}
        Return New StateSetting("ocr_download", Localization.T("Языковые данные")) With {
            .Description = Localization.T("Загрузите недостающие данные для выбранного языка OCR."),
            .State = Function() If(state.IsBroken(), Availability.Broken(state.Words(), download), Availability.Ready),
            .Text = Function() state.Words(),
            .Tone = Function() If(state.IsBroken(), Tone.Warning, Tone.Ok),
            .Busy = Function() state.Busy}
    End Function

    ''' <summary>Structure 11.3: runs in the status line; «Уже установлено» / «Готово» / «Не удалось» go to Notify. A cancel or a
    ''' declined retry says nothing here (the host already said its words).</summary>
    Private Shared Async Function RunDownload(ctx As ViewerPageContext, editor As OcrSettingsEditor, state As PackState,
                                              c As CommandContext) As Task
        Dim tess As String = OcrTranslateSettings.TessLanguages(editor.ReadSource())
        Dim best As Boolean = String.Equals(editor.ReadQuality(), "best", StringComparison.Ordinal)
        Dim owner As IntPtr = c.Session.OwnerHandle
        Dim already As Boolean
        Dim ok As Boolean
        state.Busy = True
        Try
            Await c.Session.RunInStatusAsync(Localization.T("Скачать пакет распознавания"),
                Async Function(sink, ct)
                    Dim missing As IReadOnlyList(Of String) = Await Task.Run(Function() ctx.Host.MissingOcrPacks(tess, best))
                    Dim runtime As Boolean = Await Task.Run(RuntimeProbe)
                    If runtime AndAlso missing.Count = 0 Then
                        already = True
                        Return
                    End If
                    ok = Await ctx.Host.DownloadOcrPackAsync(owner, tess, best)
                End Function)
        Catch ex As Exception
            AppFileLogger.LogException("Settings: OCR language pack", ex)
            c.Session.Notify(FailureText.Describe(ex), Tone.Danger)
        Finally
            state.Busy = False
        End Try

        Await Task.Run(Sub() state.Measure(ctx))
        If already Then
            c.Session.Notify(OcrPackStatus.MissingText(Array.Empty(Of String)(), tess), Tone.Ok)
        ElseIf ok Then
            Dim done As CommandResult = OcrPackStatus.DoneText(True, tess)
            c.Session.Notify(done.Text, PageRows.ToneOf(done.Tone))
        End If
        Await c.Session.RefreshAsync()
    End Function

    ' ---- row 7 ocr_packs: the per-pack removal list (FMSWIN-0629, OCR-OVERLAY 1.5 A.1) --------------------------

    ''' <summary>The installed downloaded packs of the two per-user tessdata directories, one removable row each
    ''' (FMSWIN-0629, OCR-OVERLAY 1.5 A.1): endonym, tier, recorded size. Removal confirms first, then goes through
    ''' <c>ctx.Host.RemoveOcrPack</c>, which refuses while a recognition runs; the row re-measures and refreshes, so
    ''' the readiness state and the list are recomputed from the disk after every removal.</summary>
    Private Shared Function PacksRow(ctx As ViewerPageContext, state As PackState) As ListSetting
        Dim list As New ListSpec(Of InstalledPack)(
            "ocr_packs",
            Function(p) If(p.PreferBest, "best:", "fast:") & p.Code,
            Function(ct) Task.Run(Function() CType(TesseractOcrEngine.InstalledDownloadedPacks(), IReadOnlyList(Of InstalledPack)))) With {
            .Same = Function(a, b) String.Equals(a.Code, b.Code, StringComparison.Ordinal) AndAlso a.PreferBest = b.PreferBest,
            .MultiSelect = False,
            .Filter = False,
            .RowRule = False,
            .Sizing = ColumnSizing.Computed,
            .DefaultCommand = "ocr_pack_remove",
            .Empty = Function() New EmptyState(Localization.T("Установленных пакетов распознавания нет.")),
            .Columns = New ListColumn(Of InstalledPack)() {
                New ListColumn(Of InstalledPack)("language", Localization.T("Язык"),
                    Function(p) OcrLanguageCatalog.NameFor(p.Code)) With {
                    .MinWidth = 120, .Weight = 1, .Required = True, .Priority = 0, .Sortable = False},
                New ListColumn(Of InstalledPack)("tier", Localization.T("Качество"),
                    Function(p) If(p.PreferBest, Localization.T("Лучшая (best, медленнее)"), Localization.T("Быстрая (fast)"))) With {
                    .MinWidth = 100, .Weight = 0, .Required = True, .Priority = 0, .Sortable = False},
                New ListColumn(Of InstalledPack)("size", Localization.T("Размер"),
                    Function(p) If(p.SizeBytes >= 0, Localization.TF("{0} МБ",
                        OcrPackDownload.SizeMbRounded(p.SizeBytes).ToString(Globalization.CultureInfo.InvariantCulture)),
                        String.Empty)) With {
                    .MinWidth = 60, .Weight = 0, .Required = True, .Priority = 0, .Sortable = False}},
            .Commands = New KitCommand() {
                New KitCommand("ocr_pack_remove", Localization.T("Удалить"),
                    Function(c) RemovePackAsync(ctx, state, c)) With {
                    .Rank = CommandRank.Destructive,
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                    .Glyph = "action.delete",
                    .NeedsSelection = True, .SingleSelection = True,
                    .Confirm = Function(c) PageRows.ToQuestion(AskSpecs.OcrPackRemove(SelectedPackName(c)))}}}

        Return New ListSetting("ocr_packs", Localization.T("Установленные пакеты распознавания")) With {
            .MaxRows = 8,
            .List = list}
    End Function

    Private Shared Function SelectedPack(c As CommandContext) As InstalledPack
        If c Is Nothing OrElse c.SelectedRows Is Nothing OrElse c.SelectedRows.Count = 0 Then Return Nothing
        Return TryCast(c.SelectedRows(0), InstalledPack)
    End Function

    Private Shared Function SelectedPackName(c As CommandContext) As String
        Dim pack As InstalledPack = SelectedPack(c)
        If pack Is Nothing Then Return String.Empty
        Return OcrLanguageCatalog.NameFor(pack.Code)
    End Function

    ''' <summary>Removes one installed pack after the kit's confirm (FMSWIN-0629, OCR-OVERLAY 1.5 A.1): the host
    ''' refuses while a recognition runs; the language preference, the captured files, the recognized text, the
    ''' translations and the OCR cache are untouched. Re-measures and refreshes, so the readiness state and the
    ''' list are recomputed after the removal.</summary>
    Private Shared Async Function RemovePackAsync(ctx As ViewerPageContext, state As PackState, c As CommandContext) As Task
        Dim pack As InstalledPack = SelectedPack(c)
        If pack Is Nothing OrElse c.Session Is Nothing Then Return
        Dim verdict As CommandResult = ctx.Host.RemoveOcrPack(pack.Code, pack.PreferBest)
        If verdict IsNot Nothing AndAlso Not String.IsNullOrEmpty(verdict.Text) Then
            c.Session.Notify(verdict.Text, PageRows.ToneOf(verdict.Tone))
        End If
        Await Task.Run(Sub() state.Measure(ctx))
        Await c.Session.RefreshAsync()
    End Function
End Class
#End If
