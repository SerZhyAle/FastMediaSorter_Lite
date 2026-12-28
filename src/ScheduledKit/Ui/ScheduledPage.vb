Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Sza.UiKit.Model

''' <summary>«Операции»: page <c>scheduled</c> of the window W2 «Операции по расписанию» (structure/sm-scheduled.md 3;
''' ticket FMSWIN-0403, slice 14-B).</summary>
Partial Friend NotInheritable Class ScheduledPage

    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ScheduledUiContext) As PageNode
        Return New PageNode("scheduled", Localization.T("Операции"), "app.schedule") With {
            .Purpose = Localization.TF("Файловые операции, которые программа {0} выполняет сама по расписанию: что запускается, когда и чем закончился последний запуск.", Localization.HostName()),
            .HelpId = "scheduled-manager",
            .IdentityInk = "settingsNavFiles",
            .Part = "scheduling",
            .Keywords = {Localization.T("Копирование, перенос, удаление и архивация файлов по расписанию или вручную.")},
            .Badge = Function() If(ctx.Engine IsNot Nothing AndAlso (ctx.ScheduleLastFailure() IsNot Nothing OrElse ctx.SchedulePaused() OrElse ctx.ScheduleUnreadableFiles().Count > 0), "!", ""),
            .BadgeTone = Function() If(ctx.ScheduleLastFailure() IsNot Nothing, Tone.Danger, Tone.Warning),
            .Content = Function() Build(ctx)}
    End Function

    ''' <summary>The page body. Friend: the model facts read its groups, list and commands.</summary>
    Friend Shared Function Build(ctx As ScheduledUiContext) As ListPage
        Return New ListPage With {
            .Above = New SettingGroup() {Head(ctx)},
            .List = List(ctx),
            .State = Function() PageState(ctx),
            .Commands = WindowCommands(ctx),
            .Subscribe = Function(changed) ctx.OnScheduledChanged(changed)}
    End Function

    ''' <summary>The doors of the window, drawn in the page header above the table: the journal, then the host's own
    ''' window when the host gives one (FMSWIN-0943: the Share Manager's «open the main window»).</summary>
    Private Shared Function WindowCommands(ctx As ScheduledUiContext) As KitCommand()
        Dim journal As New KitCommand("managerSchedJournal", Localization.T("Журнал"),
                Function(c)
                    c.Session?.OpenWindow(ScheduledWindowSpecs.JournalWindowId, "scheduled-history")
                    Return Task.CompletedTask
                End Function) With {.Glyph = "source.recent"}
        Dim hostCommand As KitCommand = If(ctx.HostWindowCommand Is Nothing, Nothing, ctx.HostWindowCommand.Invoke())
        If hostCommand Is Nothing Then Return New KitCommand() {journal}
        Return New KitCommand() {journal, hostCommand}
    End Function

    Private Shared Function EngineReason() As String
        Return Localization.TF("Механизм выполнения не запущен. Закройте программу {0} и откройте её снова.", Localization.HostName())
    End Function

    Private Shared Function PageState(ctx As ScheduledUiContext) As Availability
        If ctx.Engine Is Nothing Then Return Availability.Broken(EngineReason(), Nothing)
        If ctx.LastRows Is Nothing OrElse ctx.LastLoadFailed Then Return Availability.Broken(Localization.T("Не удалось прочитать операции."), Nothing)
        Return Availability.Ready
    End Function

    ' ---- group `operations` (structure 3.2) -----------------------------------------------------------------
    Private Shared Function Head(ctx As ScheduledUiContext) As SettingGroup
        Return New SettingGroup("operations", Localization.T("Расписание на этом компьютере")) With {
            .InitiallyOpen = False,
            .ShowRowCount = False,
            .OpenWhen = Function() If(HeadIsAlarm(ctx), True, CType(Nothing, Boolean?)),
            .Summary = Function() If(HostNotice(ctx).Length > 0, HostNotice(ctx),
                                       ScheduledListRows.HeadSummary(ctx.Engine IsNot Nothing, ctx.ScheduleFeatureOn(), ctx.SchedulePaused(), ctx.LastRows, ctx.ScheduleUnreadableFiles().Count)),
            .Rows = New SettingBase() {
                New StateSetting("managerSchedEngine", Localization.T("Расписание не работает")) With {
                    .VisibleWhen = Function() ctx.Engine Is Nothing,
                    .State = Function() Availability.Broken(EngineReason(), Nothing),
                    .Text = Function() EngineReason(),
                    .Tone = Function() Tone.Danger},
                New StateSetting("managerSchedStoreNewer", Localization.T("Список сохранён более новой версией")) With {
                    .VisibleWhen = Function() ctx.Engine IsNot Nothing AndAlso ctx.Engine.StoreTooNew,
                    .State = Function() Availability.Broken(ScheduledText.StoreTooNewText(), Nothing),
                    .Text = Function() ScheduledText.StoreTooNewText(),
                    .Tone = Function() Tone.Danger},
                New StateSetting("managerSchedUnreadable", Localization.T("Повреждённые файлы операций")) With {
                    .VisibleWhen = Function() ctx.ScheduleUnreadableFiles().Count > 0,
                    .State = Function() UnreadableFilesState(ctx),
                    .Text = Function() ScheduledText.UnreadableFilesText(ctx.ScheduleUnreadableFiles()),
                    .Tone = Function() Tone.Warning},
                New BoolSetting("managerSchedFeature",Localization.T("Выполнять операции по расписанию на этом компьютере")) With {
                    .Description = Localization.T("Выключите, чтобы остановить все расписания. Запуск вручную остаётся доступным."),
                    .EnabledWhen = Function() ctx.Engine IsNot Nothing,
                    .DisabledReason = Function() EngineReason(),
                    .Read = Function() ctx.ScheduleFeatureOn(),
                    .Write = Sub(v) ctx.SetScheduleFeature(v)},
                New StateSetting("managerSchedPaused", Localization.T("Расписание приостановлено.")) With {
                    .VisibleWhen = Function() ctx.SchedulePaused(),
                    .State = Function() Availability.Off(
                        Localization.T("Автоматические запуски не выполняются, пока расписание не возобновлено. Запуск вручную остаётся доступным."),
                        ResumeCommand(ctx))},
                New StateSetting("managerSchedAutostart", Localization.TF("Автозапуск программы {0}", Localization.HostName())) With {
                    .State = Function() AutostartAvailability(ctx),
                    .Text = Function() If(ServiceRunsList(ctx), Localization.T("Список выполняет служба, даже когда программа закрыта."), If(ctx.IsPackaged,
                                          Localization.T("Автозапуском управляет Windows (пакет из Store)."),
                                          If(ctx.ScheduleAutostartOn(),
                                             ScheduledText.AutostartLine(True, False),
                                             Localization.TF("Программа {0} не запускается при входе в Windows, поэтому расписание работает только пока она открыта.", Localization.HostName())))),
                    .Tone = Function() If(ServiceRunsList(ctx) OrElse ctx.IsPackaged OrElse ctx.ScheduleAutostartOn(), Tone.Neutral, Tone.Warning)},
                ServiceRow(ctx),
                ServiceRemoveRow(ctx),
                New StateSetting("managerSchedFailure", Localization.T("Последний сбой")) With {
                    .VisibleWhen = Function() ctx.ScheduleLastFailure() IsNot Nothing,
                    .State = Function() FailureState(ctx),
                    .Text = Function() FailureText(ctx),
                    .Tone = Function() Tone.Danger},
                New InfoSetting("managerSchedNext", Localization.T("Следующий запуск")) With {
                    .Value = Function() NextLine(ctx)},
                New InfoSetting("managerSchedNote", Localization.T("О расписании")) With {
                    .VisibleWhen = Function() ctx.LastRows.Count > 0 OrElse HostNotice(ctx).Length > 0,
                    .Value = Function() If(HostNotice(ctx).Length > 0, HostNotice(ctx),
                        NoteSentence(ctx))},
                New InfoSetting("managerSchedStore", Localization.T("Где хранится общий список")) With {
                    .Value = Function() ScheduledStoreFiles.SharedFolder()}}}
    End Function

    ''' <summary>The head group opens by itself on an alarm. A packaged copy has no autostart switch of its own, so autostart
    ''' is no alarm there.</summary>
    Friend Shared Function HeadIsAlarm(ctx As ScheduledUiContext) As Boolean
        If ServiceKind(ctx) = ScheduledServiceRowKind.PasswordOutOfDate Then Return True
        Return ScheduledListRows.HeadIsAlarm(ctx.Engine IsNot Nothing, ctx.ScheduleFeatureOn(), ctx.SchedulePaused(),
                                             ctx.ScheduleLastFailure() IsNot Nothing,
                                             ServiceRunsList(ctx) OrElse ctx.IsPackaged OrElse ctx.ScheduleAutostartOn(), ctx.LastRows,
                                             ctx.ScheduleUnreadableFiles().Count)
    End Function

    Private Shared Function ResumeCommand(ctx As ScheduledUiContext) As KitCommand
        Return New KitCommand("managerSchedResume", Localization.T("Возобновить расписание"),
            Async Function(c)
                Await Task.Run(Sub() ctx.SetSchedulePaused(False))
                If ctx.SchedulePaused() Then c.Session?.Notify(ScheduledText.IssueText(New ScheduledIssue(ScheduledIssueCode.StoreBusy)), Tone.Warning)
                Await RefreshOf(c)
            End Function) With {.Glyph = "media.play"}
    End Function

    ' ---- list `managerSchedList` (structure 3.3 with mockup review items 1-4) ---------------------------------
    Private Shared Function List(ctx As ScheduledUiContext) As ListSpec(Of ScheduledListRow)
        Dim spec As New ListSpec(Of ScheduledListRow)(
            "managerSchedList",
            Function(r) r.Id,
            Function(ct) ctx.LoadScheduledRowsAsync(ct)) With {
            .DefaultCommand = "managerSchedEdit",
            .MultiSelect = False,
            .DetailsPlace = DetailsPlace.Below,
            .DefaultSort = "name",
            .CheckCaption = Localization.T("Выполнять по расписанию"),
            .Checked = Function(r) r.Enabled,
            .SetChecked = Sub(r, v) ctx.Engine?.SetEnabled(r.Id, v),
            .Same = Function(a, b) a.NameText = b.NameText AndAlso a.LastText = b.LastText AndAlso a.Enabled = b.Enabled AndAlso
                                   a.NextText = b.NextText AndAlso a.ScheduleText = b.ScheduleText AndAlso a.WhereText = b.WhereText AndAlso
                                   a.LastTone = b.LastTone AndAlso a.Skipped = b.Skipped,
            .Empty = Function() New EmptyState(Localization.T("Операций по расписанию пока нет.")) With {
                .Detail = String.Join(" ", New String() {Localization.T("Создайте первую: что копировать, куда и когда."), FeatureSentence(ctx)}),
                .Command = NewCommand(ctx),
                .Glyph = "app.schedule"},
            .Details = Function(r) DetailGroups(ctx, r)}
        spec.Columns = New ListColumn(Of ScheduledListRow)() {
            New ListColumn(Of ScheduledListRow)("name", Localization.T("Название"), Function(r) r.NameText) With {
                .MinWidth = 140, .Weight = 1.5, .MaxWidth = 220, .Required = True,
                .Glyph = Function(r) If(r.Skipped, "status.warning", Nothing),
                .Tone = Function(r) If(r.Skipped, Tone.Warning, Tone.Neutral),
                .SortKey = Function(r) r.NameText.ToUpperInvariant()},
            New ListColumn(Of ScheduledListRow)("action", Localization.T("Действие"), Function(r) r.ActionText) With {
                .MinWidth = 116, .Weight = 0, .MaxWidth = 160, .Priority = 3,
                .SortKey = Function(r) CInt(r.State.Operation.Action)},
            New ListColumn(Of ScheduledListRow)("where", Localization.T("Источник и назначение"), Function(r) r.WhereText) With {
                .MinWidth = 170, .Weight = 2.5, .Priority = 2, .Trim = ColumnTrim.Middle, .LtrValue = True},
            New ListColumn(Of ScheduledListRow)("source", Localization.T("Источник"), Function(r) r.SourceText) With {
                .MinWidth = 140, .Weight = 2, .Priority = 2, .DefaultVisible = False, .Trim = ColumnTrim.Middle, .LtrValue = True},
            New ListColumn(Of ScheduledListRow)("destination", Localization.T("Назначение"), Function(r) r.DestinationText) With {
                .MinWidth = 140, .Weight = 2, .Priority = 2, .DefaultVisible = False, .Trim = ColumnTrim.Middle, .LtrValue = True},
            New ListColumn(Of ScheduledListRow)("schedule", Localization.T("Расписание"), Function(r) r.ScheduleText) With {
                .MinWidth = 128, .Weight = 0, .MaxWidth = 176, .Priority = 1,
                .SortKey = Function(r) r.State.Operation.IntervalMinutes},
            New ListColumn(Of ScheduledListRow)("last", Localization.T("Последний запуск"), Function(r) r.LastText) With {
                .MinWidth = 220, .Weight = 5, .Required = True, .Trim = ColumnTrim.End, .MaxLines = 1,
                .Glyph = Function(r) LastGlyph(r),
                .Tone = Function(r) ToKit(r.LastTone),
                .SortKey = Function(r) If(r.State.Operation.Record.LastRunAt, DateTime.MinValue)},
            New ListColumn(Of ScheduledListRow)("next", Localization.T("Следующий запуск"), Function(r) r.NextText) With {
                .MinWidth = 110, .Weight = 1, .Priority = 4, .DefaultVisible = False,
                .SortKey = Function(r) If(r.NextAt, DateTime.MaxValue)}}
        spec.Commands = Commands(ctx)
        Return spec
    End Function

    ' ---- bar, «Ещё», row menu (structure 3.4-3.6) -------------------------------------------------------------
    ' A command the policy refuses is disabled through CanRun and says why through DisabledReason (the kit reads the reason
    ' only when CanRun answers False). Every command that changes the engine refreshes the page itself.
    Private Shared Function Commands(ctx As ScheduledUiContext) As KitCommand()
        Return New KitCommand() {
            NewCommand(ctx),
            New KitCommand("managerSchedEdit", Localization.T("Изменить.."),
                Function(c) ctx.EditOperationAsync(c.Session, c.SelectedKeys(0), "")) With {
                .Glyph = "action.edit", .Shortcut = "F2",
                .NeedsSelection = True, .SingleSelection = True,
                .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                .CanRun = Function(c) Reason(ctx, ScheduledPageCommand.Edit, c) Is Nothing,
                .DisabledReason = Function(c) Reason(ctx, ScheduledPageCommand.Edit, c)},
            New KitCommand("managerSchedRunNow", Localization.T("Запустить сейчас"),
                Async Function(c)
                    Dim id As String = c.SelectedKeys(0)
                    If Await Task.Run(Function() ctx.Engine.RunNow(id)) = TriggerOutcome.StoreBusy Then
                        c.Session?.Notify(ScheduledText.IssueText(New ScheduledIssue(ScheduledIssueCode.StoreBusy)), Tone.Warning)
                    End If
                    Await RefreshOf(c)
                End Function) With {
                .Glyph = "action.run", .Shortcut = "Ctrl+R",
                .NeedsSelection = True, .SingleSelection = True,
                .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                .CanRun = Function(c) Reason(ctx, ScheduledPageCommand.RunNow, c) Is Nothing,
                .DisabledReason = Function(c) Reason(ctx, ScheduledPageCommand.RunNow, c)},
            New KitCommand("managerSchedRestoreBackup", Localization.T("Восстановить копию.."),
                Function(c)
                    Dim row As ScheduledListRow = Selected(c)
                    If row Is Nothing OrElse c.Session Is Nothing Then Return Task.CompletedTask
                    Return ctx.RestoreBackupAsync(c.Session, row.State.Operation)
                End Function) With {
                .Glyph = "action.unarchive",
                .NeedsSelection = True, .SingleSelection = True,
                .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                .CanRun = Function(c) Reason(ctx, ScheduledPageCommand.RestoreBackup, c) Is Nothing,
                .DisabledReason = Function(c) Reason(ctx, ScheduledPageCommand.RestoreBackup, c)},
            New KitCommand("managerSchedRowEnabled", Localization.T("Выполнять по расписанию"),
                Function(c)
                    Dim row As ScheduledListRow = Selected(c)
                    If row Is Nothing OrElse ctx.Engine Is Nothing Then Return Task.CompletedTask
                    ctx.Engine.SetEnabled(row.Id, Not row.Enabled)
                    Return RefreshOf(c)
                End Function) With {
                .NeedsSelection = True, .SingleSelection = True, .Place = CommandPlace.RowMenu,
                .CanRun = Function(c) ctx.Engine IsNot Nothing,
                .DisabledReason = Function(c) EngineReason()},
            DiagnoseCommand(ctx, "row"),
            New KitCommand("managerSchedDelete", Localization.T("Удалить"),
                Function(c)
                    ctx.Engine.Delete(c.SelectedKeys(0))
                    Return RefreshOf(c)
                End Function) With {
                .Glyph = "action.delete", .Shortcut = "Delete", .Rank = CommandRank.Destructive,
                .NeedsSelection = True, .SingleSelection = True,
                .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                .CanRun = Function(c) Reason(ctx, ScheduledPageCommand.Delete, c) Is Nothing,
                .DisabledReason = Function(c) Reason(ctx, ScheduledPageCommand.Delete, c),
                .Confirm = Function(c) DeleteQuestion(If(Selected(c)?.State.Operation.DisplayName(), ""))},
            New KitCommand("managerSchedRunAll", Localization.T("Запустить все сейчас"),
                Async Function(c)
                    If Await Task.Run(Function() ctx.Engine.RunAllNow()) = TriggerOutcome.StoreBusy Then
                        c.Session?.Notify(ScheduledText.IssueText(New ScheduledIssue(ScheduledIssueCode.StoreBusy)), Tone.Warning)
                    End If
                    Await RefreshOf(c)
                End Function) With {
                .Glyph = "media.play", .Place = CommandPlace.More,
                .CanRun = Function(c) Reason(ctx, ScheduledPageCommand.RunAll, c) Is Nothing,
                .DisabledReason = Function(c) Reason(ctx, ScheduledPageCommand.RunAll, c),
                .Confirm = Function(c) RunAllQuestion(ctx)},
            New KitCommand("managerSchedExport", Localization.T("Экспорт.."),
                Async Function(c)
                    If c.Session Is Nothing Then Return
                    Dim path As String = ctx.AskExportPath(c.Session.OwnerHandle)
                    If path.Length = 0 Then Return
                    Dim ok As Boolean = Await Task.Run(Function() ctx.ExportOperations(path))
                    If Not ok Then
                        Await c.Session.ShowAsync(ScheduledOutcomeDialogs.ExportFailed())
                    End If
                End Function) With {
                .Glyph = "action.export", .Place = CommandPlace.More,
                .CanRun = Function(c) Reason(ctx, ScheduledPageCommand.Export, c) Is Nothing,
                .DisabledReason = Function(c) Reason(ctx, ScheduledPageCommand.Export, c)},
            New KitCommand("managerSchedImport", Localization.T("Импорт.."),
                Async Function(c)
                    If c.Session Is Nothing Then Return
                    Dim path As String = ctx.AskImportPath(c.Session.OwnerHandle)
                    If path.Length = 0 Then Return
                    Dim result As ScheduledImportResult = Await Task.Run(Function() ctx.ImportOperations(path))
                    Await c.Session.RefreshAsync()
                    Await c.Session.ShowAsync(ScheduledOutcomeDialogs.ImportResult(result))
                End Function) With {
                .Glyph = "action.import", .Place = CommandPlace.More,
                .CanRun = Function(c) Reason(ctx, ScheduledPageCommand.Import, c) Is Nothing,
                .DisabledReason = Function(c) Reason(ctx, ScheduledPageCommand.Import, c)},
            New KitCommand("managerSchedRemote", Localization.T("На другом устройстве.."),
                Function(c) ctx.OpenRemoteScheduleAsync(c.Session)) With {
                .Glyph = "content.devices", .Place = CommandPlace.Bar,
                .CanRun = Function(c)
                              Dim why As String = Nothing
                              Return ctx.CanOpenRemoteSchedule(why)
                          End Function,
                .DisabledReason = Function(c)
                                      Dim why As String = Nothing
                                      ctx.CanOpenRemoteSchedule(why)
                                      Return why
                                  End Function}}
    End Function

    Private Shared Function NewCommand(ctx As ScheduledUiContext) As KitCommand
        Return New KitCommand("managerSchedNew", Localization.T("Создать.."),
            Function(c) ctx.EditOperationAsync(c.Session, Nothing, "")) With {
            .Glyph = "action.add", .Rank = CommandRank.Primary, .Shortcut = "Ctrl+N",
            .CanRun = Function(c) Reason(ctx, ScheduledPageCommand.[New], c) Is Nothing,
            .DisabledReason = Function(c) Reason(ctx, ScheduledPageCommand.[New], c)}
    End Function

    ''' <summary>The D1 question before «Удалить». Friend: the dialog scenes and the facts build it.</summary>
    Friend Shared Function DeleteQuestion(operationName As String) As QuestionDialog
        Return New QuestionDialog("sched-delete", Localization.T("Операции по расписанию"),
                                  Localization.TF("Удалить операцию «{0}»? Файлы она не затрагивает.", If(operationName, ""))) With {
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("delete", Localization.T("Удалить"), AnswerRole.Destructive)}}
    End Function

    ''' <summary>The D1 question before «Запустить все сейчас» (G14 b: the tray item goes, the page asks first).</summary>
    Friend Shared Function RunAllQuestion(ctx As ScheduledUiContext) As QuestionDialog
        Dim enabled As Integer = Enumerable.Count(ctx.LastRows, Function(r As ScheduledListRow) r.Enabled)
        Return New QuestionDialog("sched-run-all", Localization.T("Операции по расписанию"),
                                  Localization.TF("Запустить сейчас все включённые операции: {0}?", enabled)) With {
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("run", Localization.T("Запустить все сейчас"), AnswerRole.Affirmative)}}
    End Function

    ''' <summary>«Почему не подключается?..» - page-wide on the failure row (scope Nothing), per row in the row menu.</summary>
    Private Shared Function DiagnoseCommand(ctx As ScheduledUiContext, scope As String) As KitCommand
        Return New KitCommand(If(scope Is Nothing, "managerSchedDiagnoseHead", "managerSchedDiagnose"),
            ConnectionDiagnosisLocalization.DoorButtonText(Localization.CurrentCode),
            Async Function(c)
                Dim host As String = Nothing
                Dim port As Integer
                If Not FailureEndpoint(ctx, host, port) OrElse c.Session Is Nothing Then Return
                Await ctx.RunConnectionDiagnosisAsync(c.Session, ScheduledFailureEndpoint.ContextFor(host, port))
            End Function) With {
            .Glyph = "action.search",
            .Place = If(scope Is Nothing, CType(0, CommandPlace), CommandPlace.RowMenu),
            .NeedsSelection = scope IsNot Nothing, .SingleSelection = scope IsNot Nothing,
            .CanRun = Function(c)
                          Dim host As String = Nothing
                          Dim port As Integer
                          If Not FailureEndpoint(ctx, host, port) Then Return False
                          If scope Is Nothing Then Return True
                          Dim failure As ScheduledFailureInfo = ctx.ScheduleLastFailure()
                          Return failure IsNot Nothing AndAlso c.SelectedKeys.Count = 1 AndAlso c.SelectedKeys(0) = failure.OperationId
                      End Function}
    End Function

    ' ---- details pane (structure 3.7) -------------------------------------------------------------------------
    Friend Shared Function DetailGroups(ctx As ScheduledUiContext, r As ScheduledListRow) As SettingGroup()
        Dim op As ScheduledOperation = r.State.Operation
        Return {New SettingGroup("details", Localization.T("Подробности")) With {
            .Flow = GroupFlow.Auto,
            .ShowRowCount = False,
            .Rows = New SettingBase() {
                New InfoSetting("detailSkipped", Localization.T("Последний запуск")) With {
                    .VisibleWhen = Function() r.Skipped,
                    .Value = Function() Localization.T("Запуск был пропущен после последнего успешного."),
                    .Tone = Function() Tone.Warning},
                New InfoSetting("detailAction", Localization.T("Действие")) With {.Value = Function() ScheduledText.ActionName(op.Action)},
                New InfoSetting("detailSource", Localization.T("Источник")) With {
                    .Value = Function() Localization.LtrValue(op.Source.Describe()), .IsData = True},
                New InfoSetting("detailDestination", Localization.T("Назначение")) With {
                    .VisibleWhen = Function() op.NeedsDestination,
                    .Value = Function() Localization.LtrValue(op.Destination.Describe()), .IsData = True},
                New InfoSetting("detailSchedule", Localization.T("Расписание")) With {.Value = Function() r.ScheduleText},
                New InfoSetting("detailNext", Localization.T("Следующий запуск")) With {.Value = Function() r.NextText},
                New InfoSetting("detailLast", Localization.T("Последний запуск")) With {
                    .Value = Function() LastDetail(ctx, r),
                    .Tone = Function() ToKit(r.LastTone)},
                New InfoSetting("detailRecent", Localization.T("Последние запуски")) With {
                    .Compute = Function(ct) Task.Run(Function() RecentRuns(ctx, op.Id), ct)}}}}
    End Function

    ' ---- helpers ----------------------------------------------------------------------------------------------
    ''' <summary>One read of the failure: a run that ends between two reads clears it, and a fault without words is refused
    ''' by the kit (FMSWIN-0779).</summary>
    Private Shared Function FailureState(ctx As ScheduledUiContext) As Availability
        Dim failure As ScheduledFailureInfo = ctx.ScheduleLastFailure()
        If failure Is Nothing Then Return Availability.Ready
        Return Availability.Broken(ScheduledText.FailureHint(failure), DiagnoseCommand(ctx, Nothing))
    End Function

    Private Shared Function FailureText(ctx As ScheduledUiContext) As String
        Dim failure As ScheduledFailureInfo = ctx.ScheduleLastFailure()
        Return If(failure Is Nothing, "", ScheduledText.FailureHint(failure))
    End Function

    Private Shared Function UnreadableFilesState(ctx As ScheduledUiContext) As Availability
        Dim files As IReadOnlyList(Of String) = ctx.ScheduleUnreadableFiles()
        If files.Count = 0 Then Return Availability.Ready
        Return Availability.Broken(ScheduledText.UnreadableFilesText(files), Nothing)
    End Function

    Private Shared Function AutostartAvailability(ctx As ScheduledUiContext) As Availability
        If ServiceRunsList(ctx) Then Return Availability.Ready
        If ctx.IsPackaged Then Return Availability.Restricted(Localization.T("Автозапуском управляет Windows (пакет из Store)."))
        If ctx.ScheduleAutostartOn() Then Return Availability.Ready
        Return Availability.Off(Localization.TF("Программа {0} не запускается при входе в Windows, поэтому расписание работает только пока она открыта.", Localization.HostName()),
                                ctx.TurnOnAutostart)
    End Function

    Private Shared Function HostNotice(ctx As ScheduledUiContext) As String
        Dim engine As ScheduledEngine = ctx.Engine
        If engine Is Nothing OrElse engine.IsHosting OrElse engine.StoreTooNew Then Return ""
        If engine.HostUnavailable Then Return Localization.T("Список операций недоступен. Проверьте доступ к папке.")
        Dim product As String = engine.HostProduct
        If product.Length = 0 Then
            Return If(engine.IsWaitingForHost, Localization.T("Расписание выполняет другая программа."), "")
        End If
        Dim notice As String = Localization.TF("Расписание выполняет {0}.", Localization.LtrValue(product))
        Dim unsupported As String() = engine.UnsupportedByHost()
        If unsupported.Length > 0 Then notice &= " " & Localization.TF("Недоступные в этой программе операции - {0}.", String.Join(", ", unsupported))
        Return notice
    End Function

    Private Shared Function NextLine(ctx As ScheduledUiContext) As String
        Dim soonest As ScheduledListRow = ScheduledListRows.NextOfAll(ctx.LastRows)
        If soonest Is Nothing Then Return Localization.T("Нет операций, которые запускаются по расписанию.")
        Return soonest.NextText & " - " & soonest.NameText
    End Function

    Private Shared Function LastDetail(ctx As ScheduledUiContext, r As ScheduledListRow) As String
        Dim at As DateTime? = r.State.Operation.Record.LastRunAt
        If Not at.HasValue Then Return r.LastText
        Return r.LastText & " - " & ScheduledText.WhenText(at, ctx.ScheduledNow())
    End Function

    ''' <summary>Runs off the UI thread (the details row's Compute): the journal is a file.</summary>
    Private Shared Function RecentRuns(ctx As ScheduledUiContext, operationId As String) As String
        If ctx.Engine Is Nothing Then Return "-"
        Dim entries As IReadOnlyList(Of JournalEntry) = Nothing
        If Not ctx.TryReadHistory(entries) Then Return Localization.T("Не удалось прочитать журнал операций по расписанию.")
        Return ScheduledHistoryRows.RecentLine(entries, operationId, 2, ctx.ScheduledNow())
    End Function

    Private Shared Function Selected(c As CommandContext) As ScheduledListRow
        If c Is Nothing OrElse c.SelectedRows.Count <> 1 Then Return Nothing
        Return TryCast(c.SelectedRows(0), ScheduledListRow)
    End Function

    ''' <summary>Nothing when the command may run, else the policy's sentence ("" while it only waits for a selection).</summary>
    Private Shared Function Reason(ctx As ScheduledUiContext, command As ScheduledPageCommand, c As CommandContext) As String
        Dim state As ScheduledCommandState = ScheduledCommandPolicy.For(command, Selected(c), ctx.LastRows,
                                                                       ctx.Engine IsNot Nothing, ctx.SchedulePaused())
        Return If(state.Enabled, Nothing, state.Reason)
    End Function

    Private Shared Function RefreshOf(c As CommandContext) As Task
        If c Is Nothing OrElse c.Session Is Nothing Then Return Task.CompletedTask
        Return c.Session.RefreshAsync()
    End Function

    Private Shared Function FailureEndpoint(ctx As ScheduledUiContext, ByRef host As String, ByRef port As Integer) As Boolean
        Dim failure As ScheduledFailureInfo = ctx.ScheduleLastFailure()
        If failure Is Nothing Then Return False
        Dim row As ScheduledListRow = ctx.LastRows.FirstOrDefault(Function(x) x.Id = failure.OperationId)
        Return row IsNot Nothing AndAlso
               ScheduledFailureEndpoint.TryFind(failure, row.State.Operation, AddressOf ScheduledResourceRegistry.Find, host, port)
    End Function

    Private Shared Function LastGlyph(r As ScheduledListRow) As String
        Select Case r.LastTone
            Case ScheduledRowTone.Running : Return "action.run"
            Case ScheduledRowTone.Error : Return "status.error"
            Case ScheduledRowTone.Warning : Return "status.warning"
            Case Else : Return Nothing
        End Select
    End Function

    Private Shared Function ToKit(t As ScheduledRowTone) As Tone
        Select Case t
            Case ScheduledRowTone.Error : Return Tone.Danger
            Case ScheduledRowTone.Warning : Return Tone.Warning
            Case ScheduledRowTone.Running : Return Tone.Info
            Case Else : Return Tone.Neutral
        End Select
    End Function

    ''' <summary>A kit window's handle as the owner of the WinForms dialogs the page still opens (the interim editor of the
    ''' context, the connection diagnosis). Wraps the handle; never subclasses the window.</summary>
    Friend NotInheritable Class OwnerWindowHandle
        Implements IWin32Window

        Private ReadOnly _handle As IntPtr

        Friend Sub New(handle As IntPtr)
            _handle = handle
        End Sub

        Public ReadOnly Property Handle As IntPtr Implements IWin32Window.Handle
            Get
                Return _handle
            End Get
        End Property
    End Class

End Class
