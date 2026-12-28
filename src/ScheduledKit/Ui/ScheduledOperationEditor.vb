Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>D5 «Операция по расписанию» (structure/sm-scheduled.md 5-6; ticket FMSWIN-0403, slices 14-D and 14-E).</summary>
Friend NotInheritable Class ScheduledOperationEditor

    Private Sub New()
    End Sub

    ''' <summary>stored = Nothing for a new operation; prefill = a folder of the wake, or "".
    ''' <paramref name="initialPreview"/> lets a dialog scene pre-populate the preview group without running a scan.</summary>
    Friend Shared Function Build(ctx As ScheduledUiContext, stored As ScheduledOperation, prefill As String,
                                 Optional initialPreview As ScheduledEditorSides.PreviewHolder = Nothing,
                                 Optional initialAction As ScheduledAction = ScheduledAction.Copy) As EditorDialog
        ' FMSWIN-1198: reserve the new operation's id up front so the backup name hint matches what saving writes.
        Dim basis As ScheduledOperation = If(stored IsNot Nothing, stored.Clone(), New ScheduledOperation())
        If String.IsNullOrEmpty(basis.Id) Then basis.Id = Guid.NewGuid().ToString("N")
        Dim start As ScheduledOperationDraft = If(stored IsNot Nothing,
                                                  ScheduledOperationDraft.FromOperation(stored),
                                                  ScheduledOperationDraft.NewDefault(prefill, ctx.ScheduledNow(), initialAction))
        Dim d As New DraftValues()
        Dim notes As New ScheduledEditorNotes(ctx.CreateVolumeProbe())
        Dim previewHolder As ScheduledEditorSides.PreviewHolder = If(initialPreview, New ScheduledEditorSides.PreviewHolder())
        Dim revealedSides As New HashSet(Of String)(StringComparer.Ordinal)
        Dim act As Func(Of ScheduledAction) = Function() ActionOf(d, start)
        Dim shape As Func(Of ScheduledEditorShape) =
            Function() ScheduledEditorShape.For(act(), KindOf(d, "source", start.Source),
                                                KindOf(d, "destination", start.Destination),
                                                ctx.DriveSignedIn(), BackupSourceOf(d, start))
        ' FileDO is asked once per dialog, and only when a backup is on screen.
        Dim hasSets As New Lazy(Of Boolean)(Function() ctx.FileDoHasBackupSet())
        Dim setNames As New Lazy(Of IReadOnlyList(Of String))(Function() ctx.BackupSetNames())
        Dim setProblem As Func(Of String) =
            Function()
                If Not shape().ShowsBackup Then Return ""
                If Not hasSets.Value Then Return Localization.T("Наборы резервного копирования недоступны: установленный FileDO не умеет с ними работать. Обновите компонент FileDO.")
                If Not shape().ShowsBackupSet Then Return ""
                If setNames.Value Is Nothing Then Return Localization.T("FileDO не смог прочитать список наборов.")
                If setNames.Value.Count = 0 Then Return Localization.T("В FileDO нет ни одного набора. Создайте набор в FileDO и откройте операцию снова.")
                Return ""
            End Function
        Dim draftNow As Func(Of ScheduledOperationDraft) = Function() ToDraft(ctx, d, start)
        Dim hasStoredPassword As Boolean = stored IsNot Nothing AndAlso ctx.BackupHasPassword(stored.Id)
        Dim showsRemoves As Func(Of Boolean) =
            Function() ScheduledEditorShape.Removes(act(), Drafted(d, "delete-originals", start.DeleteOriginals))

        ' ---- what (structure 5.4) -----------------------------------------------------------------------------
        Dim verdictRow As New InfoSetting("verdict", Localization.T("Итог удаления")) With {
            .VisibleWhen = showsRemoves,
            .Compute = Function(ct) Task.Run(Function() notes.VerdictLine(draftNow()), ct),
            .Tone = Function() Tone.Warning}
        If ctx.IsFixture Then
            verdictRow.Value = Function() notes.VerdictLine(draftNow())
        End If

        Dim what As New SettingGroup("what", Localization.T("Что выполнять")) With {
            .InitiallyOpen = True,
            .ShowRowCount = False,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {
                New TextSetting("name", Localization.T("Название")) With {
                    .MaxLength = 120,
                    .Read = Function() start.Name},
                New ChoiceSetting("action", Localization.T("Действие")) With {
                    .Read = Function() ScheduledChoiceLists.IdOf(start.Action),
                    .Choices = Function() ScheduledChoiceLists.Actions().Select(
                        Function(p) New ChoiceItem(ScheduledChoiceLists.IdOf(p.Key), p.Value)).ToArray()},
                New ChoiceSetting("backup-source", Localization.T("Что копировать")) With {
                    .VisibleWhen = Function() shape().ShowsBackupSource AndAlso
                                              (start.BackupSource = BackupSourceKind.BackupSet OrElse hasSets.Value),
                    .Read = Function() ScheduledChoiceLists.IdOf(start.BackupSource),
                    .Choices = Function() ScheduledChoiceLists.BackupSources().Select(
                        Function(p) New ChoiceItem(ScheduledChoiceLists.IdOf(p.Key), p.Value)).ToArray()},
                New ChoiceSetting("backup-set", Localization.T("Набор FileDO")) With {
                    .VisibleWhen = Function() shape().ShowsBackupSet,
                    .Read = Function() start.BackupSetName,
                    .Choices = Function() BackupSetChoices(If(shape().ShowsBackup, setNames.Value, Nothing), start.BackupSetName)},
                New StateSetting("backup-set-unavailable", Localization.T("Наборы FileDO")) With {
                    .VisibleWhen = Function() setProblem().Length > 0 AndAlso Not notes.FileDoMissing(),
                    .State = Function()
                                 ' The row model reads the state even while the row is hidden; Broken needs a cause.
                                 Dim problem As String = setProblem()
                                 Return If(problem.Length > 0, Availability.Broken(problem, Nothing), Availability.Ready)
                             End Function,
                    .Text = setProblem,
                    .Tone = Function() Tone.Warning},
                Side(ctx, d, start, "source", Localization.T("Источник"), Function() shape().ShowsSource, shape, revealedSides),
                New BoolSetting("source-recursive", Localization.T("Включая вложенные папки")) With {
                    .Description = Localization.T("Если выключено, обрабатываются только файлы самой папки."),
                    .VisibleWhen = Function() shape().ShowsRecursive,
                    .Read = Function() start.SourceRecursive},
                Side(ctx, d, start, "destination", Localization.T("Назначение"), Function() shape().ShowsDestination, shape, revealedSides),
                New ChoiceSetting("conflict", Localization.T("Если имя занято")) With {
                    .Description = Localization.T("Что делать, если в папке назначения уже есть файл с таким именем."),
                    .VisibleWhen = Function() shape().ShowsConflict,
                    .Read = Function() ScheduledChoiceLists.IdOf(start.Conflict),
                    .Choices = Function() ScheduledChoiceLists.Conflicts().Select(
                        Function(p) New ChoiceItem(ScheduledChoiceLists.IdOf(p.Key), p.Value)).ToArray()},
                New BoolSetting("delete-originals", Localization.T("Удалить исходные файлы после проверки архива")) With {
                    .Description = Localization.T("Исходные файлы удаляются только после того, как архив прочитан обратно и сверен."),
                    .VisibleWhen = Function() shape().ShowsDeleteOriginals,
                    .Read = Function() start.DeleteOriginals},
                verdictRow}}

        ' ---- side groups (structure 6.1, 6.2) -----------------------------------------------------------------
        Dim sourceResource As SettingGroup = ScheduledEditorSides.ResourceGroup(
            ctx, d, start.Source, "source", Function() shape().Offers(False, ScheduledPickerWay.Resource),
            Function() revealedSides.Contains("source-resource"))
        Dim destinationResource As SettingGroup = ScheduledEditorSides.ResourceGroup(
            ctx, d, start.Destination, "destination", Function() shape().Offers(True, ScheduledPickerWay.Resource),
            Function() revealedSides.Contains("destination-resource"))
        Dim sourceDrive As SettingGroup = ScheduledEditorSides.DriveGroup(
            ctx, d, start.Source, "source", Function() shape().Offers(False, ScheduledPickerWay.Drive),
            Function() revealedSides.Contains("source-drive"))
        Dim destinationDrive As SettingGroup = ScheduledEditorSides.DriveGroup(
            ctx, d, start.Destination, "destination", Function() shape().Offers(True, ScheduledPickerWay.Drive),
            Function() revealedSides.Contains("destination-drive"))

        ' ---- fill (structure 5.5) -----------------------------------------------------------------------------
        Dim fillVolumeRow As New InfoSetting("fill-volume", Localization.T("Диск")) With {
            .Compute = Function(ct) Task.Run(Function() String.Join(Environment.NewLine, notes.FillVolumeLines(draftNow())), ct)}
        If ctx.IsFixture Then
            fillVolumeRow.Value = Function() String.Join(Environment.NewLine, notes.FillVolumeLines(draftNow()))
        End If

        Dim fill As New SettingGroup("fill", Localization.T("Заполнение свободного места")) With {
            .InitiallyOpen = True,
            .ShowRowCount = False,
            .VisibleWhen = Function() shape().ShowsFill,
            .Rows = New SettingBase() {
                New ChoiceSetting("fill-chunk", Localization.T("Размер временных файлов (МБ)")) With {
                    .Read = Function() start.ChunkSizeMb.ToString(CultureInfo.InvariantCulture),
                    .Choices = Function() ScheduledChoiceLists.FillChunks().Select(
                        Function(mb) New ChoiceItem(mb.ToString(CultureInfo.InvariantCulture),
                                                    mb.ToString(CultureInfo.CurrentCulture))).ToArray()},
                fillVolumeRow,
                New InfoSetting("fill-ssd", Localization.T("Износ SSD")) With {
                    .Value = Function() Localization.T("Перезапись свободного места на SSD увеличивает износ диска и не гарантирует полное удаление данных."),
                    .Tone = Function() Tone.Warning},
                New StateSetting("fill-filedo", Localization.T("Компонент FileDO")) With {
                    .VisibleWhen = Function() notes.FileDoMissing(),
                    .State = Function() Availability.Broken(Localization.T("Для этой операции требуется FileDO. Установите компонент FileDO."), Nothing),
                    .Text = Function() Localization.T("Для этой операции требуется FileDO. Установите компонент FileDO."),
                    .Tone = Function() Tone.Danger}}}

        ' ---- backup (structure 5.6, mockup review item 7) -----------------------------------------------------
        Dim retentionId As Func(Of String) = Function() Drafted(d, "retention", ScheduledChoiceLists.IdOf(start.Retention))
        Dim backupNoteText As Func(Of String) =
            Function()
                Dim cur As ScheduledOperationDraft = draftNow()
                Return String.Join(Environment.NewLine, notes.BackupLines(cur, cur.ToOperation(basis).BackupStem))
            End Function

        Dim backup As New SettingGroup("backup", Localization.T("Резервная копия")) With {
            .InitiallyOpen = True,
            .ShowRowCount = False,
            .VisibleWhen = Function() shape().ShowsBackup,
            .Rows = New SettingBase() {
                New ChoiceSetting("retention", Localization.T("Хранение копий")) With {
                    .Read = Function() ScheduledChoiceLists.IdOf(start.Retention),
                    .Choices = Function() ScheduledChoiceLists.Retentions().Select(
                        Function(p) New ChoiceItem(ScheduledChoiceLists.IdOf(p.Key), p.Value)).ToArray()},
                New NumberSetting("keep-count", Localization.T("Хранить копий")) With {
                    .VisibleWhen = Function() String.Equals(retentionId(), ScheduledChoiceLists.IdOf(BackupRetentionMode.Generations), StringComparison.Ordinal),
                    .Minimum = ScheduledOperation.MinBackupKeepCount,
                    .Maximum = ScheduledOperation.MaxBackupKeepCount,
                    .Read = Function() start.KeepCount},
                New NumberSetting("keep-days", Localization.T("Хранить за дней")) With {
                    .VisibleWhen = Function() String.Equals(retentionId(), ScheduledChoiceLists.IdOf(BackupRetentionMode.Dated), StringComparison.Ordinal),
                    .Minimum = ScheduledOperation.MinBackupKeepDays,
                    .Maximum = ScheduledOperation.MaxBackupKeepDays,
                    .Read = Function() start.KeepDays},
                New BoolSetting("keep-monthly", Localization.T("Всегда сохранять первую копию каждого месяца")) With {
                    .VisibleWhen = Function() String.Equals(retentionId(), ScheduledChoiceLists.IdOf(BackupRetentionMode.Dated), StringComparison.Ordinal),
                    .Read = Function() start.KeepMonthly},
                New BoolSetting("skip-links", Localization.T("Пропускать символические ссылки и точки соединения")) With {
                    .Read = Function() start.SkipLinks},
                New BoolSetting("sealed", Localization.T("Защитить копии паролем (контейнер FileDO)")) With {
                    .Read = Function() start.Sealed},
                New SecretSetting("backup-password", Localization.T("Пароль")) With {
                    .VisibleWhen = Function() Drafted(d, "sealed", start.Sealed),
                    .HasValue = Function() hasStoredPassword,
                    .Description = If(hasStoredPassword,
                        Localization.T("Пароль сохранён на этом компьютере. Оставьте поле пустым, чтобы не менять его. Без пароля копию открыть нельзя."),
                        Localization.T("Пароль хранится только на этом компьютере и не попадает в экспорт настроек. Без пароля копию открыть нельзя."))},
                New InfoSetting("backup-note", Localization.T("О копии")) With {
                    .Value = backupNoteText,
                    .Compute = Function(ct) Task.FromResult(backupNoteText())},
                New StateSetting("backup-filedo", Localization.T("Компонент FileDO")) With {
                    .VisibleWhen = Function() notes.FileDoMissing(),
                    .State = Function() Availability.Broken(Localization.T("Для этой операции требуется FileDO. Установите компонент FileDO."), Nothing),
                    .Text = Function() Localization.T("Для этой операции требуется FileDO. Установите компонент FileDO."),
                    .Tone = Function() Tone.Danger}}}

        ' ---- conditions (structure 5.7, mockup review item 9) -------------------------------------------------
        Dim allFiles As Func(Of Boolean) = Function() Drafted(d, "type-all", (start.Types And ScheduledTypeMask.AllFiles) <> 0)
        Dim conditions As New SettingGroup("conditions", Localization.T("Условия отбора файлов")) With {
            .InitiallyOpen = False,
            .ShowRowCount = False,
            .VisibleWhen = Function() shape().ShowsConditions,
            .OpenWhen = Function() If(start.ConditionsAreDefault(), CType(Nothing, Boolean?), True),
            .Rows = New SettingBase() {
                New BoolSetting("type-all", Localization.T("Все файлы")) With {
                    .Read = Function() (start.Types And ScheduledTypeMask.AllFiles) <> 0},
                TypeRow("type-images", Localization.T("Изображения"), ScheduledTypeMask.Images, start, allFiles),
                TypeRow("type-audio", Localization.T("Аудио"), ScheduledTypeMask.Audio, start, allFiles),
                TypeRow("type-video", Localization.T("Видео"), ScheduledTypeMask.Video, start, allFiles),
                TypeRow("type-documents", Localization.T("Документы"), ScheduledTypeMask.Documents, start, allFiles),
                New ChoiceSetting("time-filter", Localization.T("Время изменения")) With {
                    .Read = Function() ScheduledChoiceLists.IdOf(start.TimeFilter),
                    .Choices = Function() ScheduledChoiceLists.TimeFilters().Select(
                        Function(p) New ChoiceItem(ScheduledChoiceLists.IdOf(p.Key), p.Value)).ToArray()},
                AgeRow("older-than", Localization.T("Старше"), Function() start.OlderThanHours),
                AgeRow("younger-than", Localization.T("Младше"), Function() start.YoungerThanHours),
                New TextSetting("masks", Localization.T("Маска имени")) With {
                    .Description = Localization.T("Одна или несколько масок через «;», например *.jpg;IMG_??.png. Сравнивается имя файла."),
                    .LtrValue = True,
                    .Read = Function() start.Masks},
                New TextSetting("exclude-masks", Localization.T("Исключить по маске")) With {
                    .Description = Localization.T("Файлы, подходящие под эти маски, не обрабатываются."),
                    .LtrValue = True,
                    .Read = Function() start.ExcludeMasks},
                SizeRow("larger-than", Localization.T("Размер больше"), Function() start.LargerThanMb),
                SizeRow("smaller-than", Localization.T("Размер меньше"), Function() start.SmallerThanMb),
                New BoolSetting("hidden", Localization.T("Включать скрытые и системные файлы")) With {
                    .Read = Function() start.Hidden}}}

        ' ---- preview (structure 6.3) --------------------------------------------------------------------------
        Dim preview As SettingGroup = ScheduledEditorSides.PreviewGroup(previewHolder, Function() shape().ShowsPreview)

        ' ---- schedule (structure 5.8) -------------------------------------------------------------------------
        Dim nextRunText As Func(Of String) = Function() NextRunLine(ctx, draftNow(), basis)
        Dim schedule As New SettingGroup("schedule", Localization.T("Расписание")) With {
            .InitiallyOpen = True,
            .ShowRowCount = False,
            .Rows = New SettingBase() {
                New TimeSetting("anchor", Localization.T("Начало в")) With {
                    .Read = Function() start.AnchorMinutes},
                New DurationSetting("interval", Localization.T("Повторять каждые")) With {
                    .Parts = DurationParts.HoursMinutes,
                    .Maximum = ScheduleMath.MaxIntervalMinutes,
                    .UnitTexts = Function() New String() {Localization.T("ч"), Localization.T("мин")},
                    .Read = Function() CType(start.IntervalMinutes, Integer?),
                    .Validate = Function(v) If(v.GetValueOrDefault() < ScheduleMath.MinIntervalMinutes,
                                               Localization.TF("Самый короткий интервал - {0} мин.", ScheduleMath.MinIntervalMinutes),
                                               Nothing)},
                New InfoSetting("next-run", Localization.T("Следующий запуск")) With {
                    .Value = nextRunText,
                    .Compute = Function(ct) Task.FromResult(nextRunText())},
                New BoolSetting("enabled", Localization.T("Выполнять по расписанию")) With {
                    .Read = Function() start.Enabled},
                New BoolSetting("retry", Localization.T("Выполнить пропущенный запуск при старте программы")) With {
                    .Read = Function() start.Retry},
                New BoolSetting("balloon", Localization.T("Показывать уведомление при ошибке")) With {
                    .Read = Function() start.Balloon},
                New InfoSetting("autostart", Localization.TF("Автозапуск программы {0}", Localization.HostName())) With {
                    .Value = Function() ScheduledText.AutostartLine(ctx.ScheduleAutostartOn(), ctx.SchedulePaused()),
                    .Tone = Function() If(ctx.IsPackaged OrElse ctx.ScheduleAutostartOn(), Tone.Neutral, Tone.Warning)}}}

        Dim groups As SettingGroup() = {
            what, sourceResource, destinationResource, sourceDrive, destinationDrive,
            fill, backup, conditions, preview, schedule}

        Return New EditorDialog("scheduled-operation", Localization.T("Операция по расписанию"),
                                groups,
                                Function(values, ct) SaveAsync(ctx, values, start, basis, ct)) With {
            .Draft = d,
            .Width = DialogWidth.Wide,
            .Flow = GroupFlow.OneColumn,
            .Resizable = True,
            .HelpSurface = "scheduled-operation",
            .InitialFocus = "name",
            .SaveCaption = Localization.T("Сохранить"),
            .SaveIsDestructive = Function(v) ScheduledEditorShape.Removes(ActionOf(v, start), Drafted(v, "delete-originals", start.DeleteOriginals)),
            .Commands = New EditorCommand() {
                ScheduledEditorSides.PreviewCommand(ctx, previewHolder, start, basis, Function() shape().ShowsPreview,
                                                    Function(cur) notes.VerdictLine(cur))}}
    End Function

    ' ---- save transaction (structure 5.3, 7.6) ----------------------------------------------------------------
    Private Shared Async Function SaveAsync(ctx As ScheduledUiContext, values As DraftValues,
                                            start As ScheduledOperationDraft, basis As ScheduledOperation,
                                            ct As CancellationToken) As Task(Of DraftResult)
        If ctx.Engine Is Nothing AndAlso ctx.RunScheduledSave Is Nothing Then
            Return DraftResult.Refused(Localization.TF("Механизм выполнения не запущен. Закройте программу {0} и откройте её снова.", Localization.HostName()), "name")
        End If
        Dim draft As ScheduledOperationDraft = ToDraft(ctx, values, start)
        ' FMSWIN-0956: asked before the secret is taken, so a password is never held while a question is open.
        Await OfferUncPathsAsync(ctx, draft, basis)
        ' A frame closed while the question was open saves nothing.
        ct.ThrowIfCancellationRequested()
        ' TakeSecret runs on the UI thread before the worker call; Nothing keeps a stored password.
        Dim password As SecureString = values.TakeSecret("backup-password")
        Dim result As ScheduledSaveResult = Await Task.Run(Function() ctx.SaveOperation(draft, basis, password))
        If result.TrivialPassword Then
            Return DraftResult.Refused(
                Localization.T("Пароль слишком простой: нужно не меньше 8 символов, и не один и тот же символ."),
                "backup-password")
        End If
        If result.Issues.Count > 0 Then
            Return DraftResult.Refused(result.Issues.Select(
                Function(i) New RowIssue(ScheduledIssueRows.RowOf(i, draft), ScheduledText.IssueText(i))))
        End If
        If result.PasswordStoreFailed Then
            ctx.PasswordStoreFailedFor = result.SavedId
        End If
        Return DraftResult.Applied
    End Function

    ''' <summary>FMSWIN-0956: while a Windows service is registered for the store, offers the network form of a mapped
    ''' drive letter in the draft. The draft changes only on the person's answer.</summary>
    Friend Shared Async Function OfferUncPathsAsync(ctx As ScheduledUiContext, draft As ScheduledOperationDraft,
                                                    basis As ScheduledOperation) As Task
        ' The store file and the drive mapping are read off the UI thread.
        Dim found As List(Of ScheduledUncCandidate) = Await Task.Run(
            Function()
                If Not ctx.ServiceRegistered() Then Return New List(Of ScheduledUncCandidate)()
                Dim destination As ScheduledLocation = If(draft.ToOperation(basis).NeedsDestination, draft.Destination, Nothing)
                Return ScheduledUncOffer.Candidates(draft.Source, destination, AddressOf ctx.UniversalPath)
            End Function)
        If found.Count = 0 Then Return
        If Not ctx.AskUncReplacement(ScheduledUncOffer.Question(found)) Then Return
        For Each candidate As ScheduledUncCandidate In found
            candidate.Location.Path = candidate.NetworkPath
        Next
    End Function

    ''' <summary>DraftValues -> Core draft; hidden or untouched rows keep their start values (structure 5.2).</summary>
    Friend Shared Function ToDraft(ctx As ScheduledUiContext, v As DraftValues,
                                   start As ScheduledOperationDraft) As ScheduledOperationDraft
        Dim types As ScheduledTypeMask = ScheduledTypeMask.None
        If Drafted(v, "type-all", (start.Types And ScheduledTypeMask.AllFiles) <> 0) Then
            types = ScheduledTypeMask.AllFiles
        Else
            If Drafted(v, "type-images", (start.Types And ScheduledTypeMask.Images) <> 0) Then types = types Or ScheduledTypeMask.Images
            If Drafted(v, "type-audio", (start.Types And ScheduledTypeMask.Audio) <> 0) Then types = types Or ScheduledTypeMask.Audio
            If Drafted(v, "type-video", (start.Types And ScheduledTypeMask.Video) <> 0) Then types = types Or ScheduledTypeMask.Video
            If Drafted(v, "type-documents", (start.Types And ScheduledTypeMask.Documents) <> 0) Then types = types Or ScheduledTypeMask.Documents
        End If

        Dim chunkText As String = Drafted(v, "fill-chunk", start.ChunkSizeMb.ToString(CultureInfo.InvariantCulture))
        Dim chunk As Integer
        If Not Integer.TryParse(chunkText, NumberStyles.Integer, CultureInfo.InvariantCulture, chunk) Then
            chunk = start.ChunkSizeMb
        End If

        Dim recursive As Boolean = Drafted(v, "source-recursive", start.SourceRecursive)
        Dim src As ScheduledLocation = ScheduledEditorSides.ComposeSide(ctx, v, "source", start.Source)
        If src IsNot Nothing Then
            src = src.Clone()
            src.Recursive = recursive
        End If
        Dim dst As ScheduledLocation = ScheduledEditorSides.ComposeSide(ctx, v, "destination", start.Destination)
        If dst IsNot Nothing Then dst = dst.Clone()

        Dim backupSource As BackupSourceKind = BackupSourceOf(v, start)
        ' A set names its own folders: the hidden source picker is not part of the draft.
        If ActionOf(v, start) = ScheduledAction.Backup AndAlso backupSource = BackupSourceKind.BackupSet Then
            src = New ScheduledLocation()
        End If

        Dim intervalValue As Integer? = Drafted(Of Integer?)(v, "interval", CType(start.IntervalMinutes, Integer?))
        Return New ScheduledOperationDraft With {
            .Name = If(Drafted(v, "name", start.Name), "").Trim(),
            .Action = ActionOf(v, start),
            .Source = src,
            .SourceRecursive = recursive,
            .Destination = dst,
            .Conflict = ScheduledChoiceLists.FromId(Drafted(v, "conflict", ScheduledChoiceLists.IdOf(start.Conflict)), start.Conflict),
            .DeleteOriginals = Drafted(v, "delete-originals", start.DeleteOriginals),
            .ChunkSizeMb = chunk,
            .Retention = ScheduledChoiceLists.FromId(Drafted(v, "retention", ScheduledChoiceLists.IdOf(start.Retention)), start.Retention),
            .KeepCount = Drafted(v, "keep-count", start.KeepCount),
            .KeepDays = Drafted(v, "keep-days", start.KeepDays),
            .KeepMonthly = Drafted(v, "keep-monthly", start.KeepMonthly),
            .SkipLinks = Drafted(v, "skip-links", start.SkipLinks),
            .Sealed = Drafted(v, "sealed", start.Sealed),
            .ExcludeDirs = start.ExcludeDirs,
            .ExcludeFiles = start.ExcludeFiles,
            .BackupSource = backupSource,
            .BackupSetName = Drafted(v, "backup-set", start.BackupSetName),
            .Types = types,
            .TimeFilter = ScheduledChoiceLists.FromId(Drafted(v, "time-filter", ScheduledChoiceLists.IdOf(start.TimeFilter)), start.TimeFilter),
            .Masks = If(Drafted(v, "masks", start.Masks), "").Trim(),
            .ExcludeMasks = If(Drafted(v, "exclude-masks", start.ExcludeMasks), "").Trim(),
            .OlderThanHours = Drafted(Of Integer?)(v, "older-than", start.OlderThanHours),
            .YoungerThanHours = Drafted(Of Integer?)(v, "younger-than", start.YoungerThanHours),
            .LargerThanMb = Drafted(Of Integer?)(v, "larger-than", start.LargerThanMb),
            .SmallerThanMb = Drafted(Of Integer?)(v, "smaller-than", start.SmallerThanMb),
            .Hidden = Drafted(v, "hidden", start.Hidden),
            .AnchorMinutes = Drafted(v, "anchor", start.AnchorMinutes),
            .IntervalMinutes = intervalValue.GetValueOrDefault(start.IntervalMinutes),
            .Enabled = Drafted(v, "enabled", start.Enabled),
            .Retry = Drafted(v, "retry", start.Retry),
            .Balloon = Drafted(v, "balloon", start.Balloon)}
    End Function

    ' ---- row builders -----------------------------------------------------------------------------------------
    Private Shared Function Side(ctx As ScheduledUiContext, d As DraftValues, start As ScheduledOperationDraft,
                                 rowId As String, caption As String, visible As Func(Of Boolean),
                                 shape As Func(Of ScheduledEditorShape),
                                 revealedSides As HashSet(Of String)) As PickSetting(Of ScheduledLocation)
        Dim isDestination As Boolean = String.Equals(rowId, "destination", StringComparison.Ordinal)
        Dim startSide As ScheduledLocation = If(isDestination, start.Destination, start.Source)
        Return New PickSetting(Of ScheduledLocation)(rowId, caption) With {
            .VisibleWhen = visible,
            .Read = Function() startSide,
            .Display = Function(l) ScheduledLocationEditor.Display(ScheduledEditorSides.ComposeSide(ctx, d, rowId, If(l, startSide))),
            .Parse = Function(t)
                         Dim parsed As ScheduledLocation = ScheduledLocationEditor.Parse(t, Drafted(d, "source-recursive", start.SourceRecursive))
                         If parsed IsNot Nothing AndAlso parsed.Kind <> ScheduledLocationKind.Resource Then revealedSides.Remove(rowId & "-resource")
                         If parsed IsNot Nothing AndAlso parsed.Kind <> ScheduledLocationKind.Drive Then revealedSides.Remove(rowId & "-drive")
                         Return parsed
                     End Function,
            .Pickers = SidePickers(ctx, d, start, rowId, isDestination, shape, revealedSides)}
    End Function

    Private Shared Function SidePickers(ctx As ScheduledUiContext, d As DraftValues, start As ScheduledOperationDraft,
                                        rowId As String, isDestination As Boolean,
                                        shape As Func(Of ScheduledEditorShape),
                                        revealedSides As HashSet(Of String)) As ValuePicker(Of ScheduledLocation)()
        Return New ValuePicker(Of ScheduledLocation)() {
            New ValuePicker(Of ScheduledLocation)("folder", Localization.T("Обзор.."),
                Async Function(s, cur)
                    Dim chosen As ScheduledLocation = Await ScheduledFileDialogs.PickFolderAsync(
                        If(s IsNot Nothing, s.OwnerHandle, IntPtr.Zero), cur,
                        Drafted(d, "source-recursive", start.SourceRecursive))
                    If chosen IsNot Nothing Then
                        revealedSides.Remove(rowId & "-resource")
                        revealedSides.Remove(rowId & "-drive")
                    End If
                    Return chosen
                End Function) With {
                .Glyph = "action.choose-folder"},
            New ValuePicker(Of ScheduledLocation)("resource", Localization.T("Сетевой ресурс.."),
                Function(s, cur) ScheduledEditorSides.PickResourceAsync(
                    ctx, s, cur, rowId, Drafted(d, "source-recursive", start.SourceRecursive),
                    Sub()
                        revealedSides.Remove(rowId & "-drive")
                        revealedSides.Add(rowId & "-resource")
                    End Sub)) With {
                .Glyph = "source.resource",
                .VisibleWhen = Function() shape().Offers(isDestination, ScheduledPickerWay.Resource)},
            New ValuePicker(Of ScheduledLocation)("drive", Localization.T("Через Google Drive"),
                Function(s, cur) ScheduledEditorSides.PickDriveAsync(
                    ctx, s, cur, rowId,
                    Sub()
                        revealedSides.Remove(rowId & "-resource")
                        revealedSides.Add(rowId & "-drive")
                    End Sub)) With {
                .Glyph = "system.internet",
                .VisibleWhen = Function() shape().Offers(isDestination, ScheduledPickerWay.Drive)}}
    End Function

    Private Shared Function TypeRow(id As String, caption As String, flag As ScheduledTypeMask,
                                    start As ScheduledOperationDraft, allFiles As Func(Of Boolean)) As BoolSetting
        Return New BoolSetting(id, caption) With {
            .EnabledWhen = Function() Not allFiles(),
            .Read = Function() (start.Types And flag) <> 0}
    End Function

    Private Shared Function AgeRow(id As String, caption As String, read As Func(Of Integer?)) As DurationSetting
        Return New DurationSetting(id, caption) With {
            .Parts = DurationParts.DaysHours,
            .[Optional] = True,
            .Maximum = 36500 * 24 + 23,
            .UnitTexts = Function() New String() {Localization.T("дн."), Localization.T("ч")},
            .Read = read}
    End Function

    Private Shared Function SizeRow(id As String, caption As String, read As Func(Of Integer?)) As OptionalNumberSetting
        Return New OptionalNumberSetting(id, caption) With {
            .Minimum = 0,
            .Maximum = 1000000,
            .Unit = Localization.T("МБ"),
            .ValueWhenTicked = 1,
            .Read = read}
    End Function

    Private Shared Function NextRunLine(ctx As ScheduledUiContext, draft As ScheduledOperationDraft,
                                        basis As ScheduledOperation) As String
        If Not draft.Enabled Then Return Localization.T("Расписание выключено: операция выполняется только вручную.")
        Dim op As ScheduledOperation = draft.ToOperation(basis)
        op.IntervalMinutes = ScheduleMath.NormalizeInterval(op.IntervalMinutes)
        Dim slot As DateTime = ScheduleMath.NextSlot(op.StartDate, op.AnchorMinutes, op.IntervalMinutes, ctx.ScheduledNow())
        Return Localization.TF("{0} ({1})", Localization.LtrValue(ScheduledText.ShortDateTimeText(slot)), ScheduledText.ScheduleText(op))
    End Function

    Private Shared Function ActionOf(d As DraftValues, start As ScheduledOperationDraft) As ScheduledAction
        Return ScheduledChoiceLists.FromId(Drafted(d, "action", ScheduledChoiceLists.IdOf(start.Action)), start.Action)
    End Function

    Private Shared Function BackupSourceOf(d As DraftValues, start As ScheduledOperationDraft) As BackupSourceKind
        Return ScheduledChoiceLists.FromId(Drafted(d, "backup-source", ScheduledChoiceLists.IdOf(start.BackupSource)), start.BackupSource)
    End Function

    ''' <summary>The sets FileDO lists. The stored name stays choosable when FileDO no longer lists it, and an operation
    ''' with no set yet starts on an empty "choose" item, never on a set it was not given.</summary>
    Private Shared Function BackupSetChoices(names As IReadOnlyList(Of String), stored As String) As ChoiceItem()
        Dim items As New List(Of ChoiceItem)()
        If String.IsNullOrEmpty(stored) Then items.Add(New ChoiceItem("", Localization.T("Выберите набор")))
        If names IsNot Nothing Then
            For Each name As String In names
                items.Add(New ChoiceItem(name, name))
            Next
        End If
        If Not String.IsNullOrEmpty(stored) AndAlso
           (names Is Nothing OrElse Not names.Contains(stored, StringComparer.Ordinal)) Then items.Add(New ChoiceItem(stored, stored))
        Return items.ToArray()
    End Function

    Private Shared Function KindOf(d As DraftValues, rowId As String, fallback As ScheduledLocation) As ScheduledLocationKind
        Dim location As ScheduledLocation = Drafted(d, rowId, fallback)
        Return If(location Is Nothing, ScheduledLocationKind.Path, location.Kind)
    End Function

    Private Shared Function Drafted(Of T)(d As DraftValues, rowId As String, initial As T) As T
        If d IsNot Nothing AndAlso d.IsChanged(rowId) Then Return d.Get(Of T)(rowId)
        Return initial
    End Function

End Class
