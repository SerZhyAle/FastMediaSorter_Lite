Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>«Журнал»: page <c>scheduled-history</c> of the window W2 «Операции по расписанию» (structure/sm-scheduled.md 4;
''' ticket FMSWIN-0403, slice 14-C).</summary>
Friend NotInheritable Class ScheduledHistoryPage

    Private Sub New()
    End Sub

    ''' <summary>The glyph content.history of ICON_MAP 4 is not in assets/glyphs yet (it arrives as a byte copy of
    ''' source.recent with the icon slice of specification 02 or 30); the page draws its source until then.</summary>
    Private Const PageGlyph As String = "source.recent"

    Friend Shared Function Node(ctx As ScheduledUiContext) As PageNode
        Return New PageNode("scheduled-history", Localization.T("Журнал"), PageGlyph) With {
            .IdentityInk = "settingsNavFiles",
            .Purpose = Localization.T("Что выполнялось по расписанию и вручную, когда и чем закончилось."),
            .HelpId = "scheduled-history",
            .Part = "scheduling",
            .Content = Function() Build(ctx)}
    End Function

    ''' <summary>The page body. Friend: the model facts read its list, facet and command.</summary>
    Friend Shared Function Build(ctx As ScheduledUiContext) As ListPage
        Dim list As New ListSpec(Of JournalEntry)(
            "lvSchedHistory",
            Function(e) ctx.HistoryKey(e),
            Function(ct) ctx.LoadHistoryAsync(ct)) With {
            .MultiSelect = False,
            .DetailsPlace = DetailsPlace.Below,
            .Empty = Function() New EmptyState(Localization.T("Журнал пуст.")) With {.Glyph = PageGlyph},
            .Columns = New ListColumn(Of JournalEntry)() {
                New ListColumn(Of JournalEntry)("time", Localization.T("Время"),
                    Function(e) ScheduledText.ShortDateTimeText(e.Timestamp)) With {
                    .MinWidth = 130, .Weight = 0, .Required = True, .Sortable = False},
                New ListColumn(Of JournalEntry)("operation", Localization.T("Операция"), Function(e) e.OperationName) With {
                    .MinWidth = 190, .Weight = 2, .Required = True, .Sortable = False},
                New ListColumn(Of JournalEntry)("trigger", Localization.T("Запуск"),
                    Function(e) If(e.Kind = "run", ScheduledText.TriggerText(e.Trigger), "")) With {
                    .MinWidth = 110, .Weight = 0, .Priority = 1, .Sortable = False},
                New ListColumn(Of JournalEntry)("result", Localization.T("Результат"), Function(e) ScheduledText.HistoryResultText(e, includeBackupRetention:=False)) With {
                    .MinWidth = 220, .Weight = 3, .Required = True, .Trim = ColumnTrim.Wrap, .MaxLines = 2, .Sortable = False,
                    .Tone = Function(e) ToKit(ScheduledHistoryRows.ResultTone(e)),
                    .Glyph = Function(e) GlyphFor(ScheduledHistoryRows.ResultTone(e))},
                New ListColumn(Of JournalEntry)("counts", Localization.T("Файлов"), Function(e) CountsText(e)) With {
                    .MinWidth = 80, .Weight = 0, .Priority = 2, .DefaultVisible = False, .Align = ColumnAlign.End, .Sortable = False}},
            .Facets = New ListFacet(Of JournalEntry)() {
                New ListFacet(Of JournalEntry)("operation", Localization.T("Операция"),
                    Function() OperationChoices(ctx),
                    Function(e, id) String.IsNullOrEmpty(id) OrElse String.Equals(e.OperationId, id, StringComparison.Ordinal)),
                New ListFacet(Of JournalEntry)("outcome", Localization.T("Результат"),
                    Function() OutcomeChoices(),
                    Function(e, id) Not String.Equals(id, "errors", StringComparison.Ordinal) OrElse
                                    ScheduledHistoryRows.ResultTone(e) = ScheduledRowTone.Error)},
            .Details = Function(e) DetailGroups(e),
            .Commands = New KitCommand() {
                New KitCommand("managerSchedHistoryRestoreBackup", Localization.T("Восстановить копию.."),
                    Function(c)
                        Dim entry As JournalEntry = SelectedEntry(c)
                        If entry Is Nothing OrElse c.Session Is Nothing Then Return Task.CompletedTask
                        Dim state As ScheduledOperationState = ctx.FindScheduledOperationState(entry.OperationId)
                        If state Is Nothing Then Return Task.CompletedTask
                        Return ctx.RestoreBackupAsync(c.Session, state.Operation, entry.Destination)
                    End Function) With {
                    .Glyph = "action.unarchive",
                    .NeedsSelection = True, .SingleSelection = True,
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                    .CanRun = Function(c) HistoryRestoreReason(ctx, c) Is Nothing,
                    .DisabledReason = Function(c) HistoryRestoreReason(ctx, c)},
                New KitCommand("managerSchedClearHistory", Localization.T("Очистить журнал"),
                    Async Function(c)
                        Await ctx.ClearHistoryAsync()
                        If c.Session IsNot Nothing Then Await c.Session.RefreshAsync()
                    End Function) With {
                    .Glyph = "action.clear-all", .Rank = CommandRank.Destructive, .Place = CommandPlace.Bar,
                    .CanRun = Function(c) ctx.Engine IsNot Nothing AndAlso ctx.LastHistory.Count > 0,
                    .Confirm = Function(c) ClearQuestion()}}}
        Return New ListPage With {
            .List = list,
            .ToolsInHeader = True,
            .State = Function() If(ctx.HistoryReadFailed,
                                   Availability.Broken(Localization.T("Не удалось прочитать журнал операций по расписанию."), Nothing),
                                   Availability.Ready),
            .Subscribe = Function(changed) ctx.OnScheduledChanged(changed)}
    End Function

    ''' <summary>The D1 question before «Очистить журнал»; its default answer is «Отмена».</summary>
    Friend Shared Function ClearQuestion() As QuestionDialog
        Return New QuestionDialog("sched-clear-history", Localization.T("Журнал операций по расписанию"),
                                  Localization.T("Очистить журнал операций по расписанию?")) With {
            .Severity = Tone.Warning,
            .Detail = Localization.T("Сами операции и их расписание не изменятся."),
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("clear", Localization.T("Очистить журнал"), AnswerRole.Destructive)}}
    End Function

    Private Shared Function OperationChoices(ctx As ScheduledUiContext) As ChoiceItem()
        Dim items As New List(Of ChoiceItem) From {New ChoiceItem("", Localization.T("Все операции"))}
        For Each pair As KeyValuePair(Of String, String) In ScheduledHistoryRows.Operations(ctx.LastHistory)
            items.Add(New ChoiceItem(pair.Key, pair.Value))
        Next
        Return items.ToArray()
    End Function

    Private Shared Function OutcomeChoices() As ChoiceItem()
        Return New ChoiceItem() {
            New ChoiceItem("", Localization.T("Все записи")),
            New ChoiceItem("errors", Localization.T("Только ошибки"))}
    End Function

    Private Shared Function CountsText(e As JournalEntry) As String
        If e.Kind <> "run" Then Return ""
        If e.Failed = 0 AndAlso e.Skipped = 0 Then Return ScheduledText.FormatCount(e.Count)
        Return Localization.TF("{0} / {1} / {2}", ScheduledText.FormatCount(e.Count), ScheduledText.FormatCount(e.Failed), ScheduledText.FormatCount(e.Skipped))
    End Function

    Private Shared Function DetailGroups(e As JournalEntry) As SettingGroup()
        Return {New SettingGroup("entry", e.OperationName) With {
            .ShowRowCount = False,
            .Rows = New SettingBase() {
                New InfoSetting("entryTime", Localization.T("Время")) With {
                    .Value = Function() ScheduledText.FullDateTimeText(e.Timestamp)},
                New InfoSetting("entryTrigger", Localization.T("Запуск")) With {
                    .VisibleWhen = Function() e.Kind = "run", .Value = Function() ScheduledText.TriggerText(e.Trigger)},
                New InfoSetting("entryResult", Localization.T("Результат")) With {
                    .Value = Function() ScheduledText.HistoryResultText(e, includeBackupRetention:=False), .Tone = Function() ToKit(ScheduledHistoryRows.ResultTone(e))},
                PlaceRow("entrySource", Localization.T("Источник"), e.Source),
                PlaceRow("entryDestination", Localization.T("Назначение"), e.Destination),
                New InfoSetting("entrySize", Localization.T("Размер")) With {
                    .VisibleWhen = Function() e.Bytes > 0, .Value = Function() ScheduledText.SizeText(e.Bytes)},
                New InfoSetting("entryDuration", Localization.T("Длительность")) With {
                    .VisibleWhen = Function() e.Kind = "run", .Value = Function() ScheduledHistoryRows.DurationText(e)},
                New InfoSetting("entryLeftOut", Localization.T("Пропущенные элементы")) With {
                    .VisibleWhen = Function() e.LeftOut.Count > 0, .Value = Function() ScheduledText.LeftOutText(e)},
                New InfoSetting("entryBin", ScheduledText.VerdictCaption(e.Verdict)) With {
                    .VisibleWhen = Function() Not String.IsNullOrEmpty(ScheduledText.RecordedVerdictText(e.Verdict)),
                    .Value = Function() ScheduledText.RecordedVerdictText(e.Verdict)}}}}
    End Function

    ''' <summary>A detail row that names a place of the entry. A Windows path gets the folder button beside it; the
    ''' spelling of a resource or of a Drive channel is not a path and gets none.</summary>
    Private Shared Function PlaceRow(id As String, caption As String, place As String) As InfoSetting
        Return New InfoSetting(id, caption) With {
            .VisibleWhen = Function() Not String.IsNullOrEmpty(place),
            .Value = Function() Localization.LtrValue(place), .IsData = True,
            .Command = If(IsWindowsPath(place), OpenInExplorerCommand(id & ".explorer", place), Nothing)}
    End Function

    ''' <summary>A drive path with its root, or a UNC path.</summary>
    Friend Shared Function IsWindowsPath(value As String) As Boolean
        Return Not String.IsNullOrWhiteSpace(value) AndAlso IO.Path.IsPathFullyQualified(value)
    End Function

    Private Shared Function OpenInExplorerCommand(id As String, place As String) As KitCommand
        Return New KitCommand(id, Localization.T("Открыть в Проводнике"),
            Async Function(c)
                ' A share that does not answer takes long to say so: ask off the window's thread.
                Dim found = Await Task.Run(Function() ExplorerArgument(place))
                If found.Missing Then c.Session?.Notify(Localization.T("Путь не найден"), Tone.Warning)
                If found.Argument IsNot Nothing Then
                    System.Diagnostics.Process.Start(New System.Diagnostics.ProcessStartInfo("explorer.exe", found.Argument) With {
                        .UseShellExecute = True})
                End If
            End Function) With {.Glyph = "content.folder", .HideCaption = True}
    End Function

    ''' <summary>What explorer.exe is given for a path of the journal: the folder itself, or the file selected in its
    ''' folder. A path that is gone (a retired backup) opens the folder that held it when that one is still there,
    ''' and is reported as missing.</summary>
    Friend Shared Function ExplorerArgument(place As String) As (Argument As String, Missing As Boolean)
        If IO.Directory.Exists(place) Then Return ($"""{place}""", False)
        If IO.File.Exists(place) Then Return ($"/select,""{place}""", False)
        Dim parent As String = IO.Path.GetDirectoryName(place)
        If Not String.IsNullOrEmpty(parent) AndAlso IO.Directory.Exists(parent) Then Return ($"""{parent}""", True)
        Return (Nothing, True)
    End Function

    Private Shared Function SelectedEntry(c As CommandContext) As JournalEntry
        If c Is Nothing OrElse c.SelectedRows.Count <> 1 Then Return Nothing
        Return TryCast(c.SelectedRows(0), JournalEntry)
    End Function

    Private Shared Function HistoryRestoreReason(ctx As ScheduledUiContext, c As CommandContext) As String
        If ctx.Engine Is Nothing Then
            Return Localization.TF("Механизм выполнения не запущен. Закройте программу {0} и откройте её снова.", Localization.HostName())
        End If
        Dim entry As JournalEntry = SelectedEntry(c)
        If entry Is Nothing Then Return ""
        Dim state As ScheduledOperationState = ctx.FindScheduledOperationState(entry.OperationId)
        If state Is Nothing Then
            Return Localization.T("Операция не найдена в текущем списке операций.")
        End If
        Dim check As ScheduledCommandState = ScheduledBackupRestorePolicy.CheckOperation(state.Operation, state.IsRunning, state.IsQueued)
        Return If(check.Enabled, Nothing, check.Reason)
    End Function

    Private Shared Function ToKit(t As ScheduledRowTone) As Tone
        Select Case t
            Case ScheduledRowTone.Error : Return Tone.Danger
            Case ScheduledRowTone.Warning : Return Tone.Warning
            Case Else : Return Tone.Neutral
        End Select
    End Function

    Private Shared Function GlyphFor(t As ScheduledRowTone) As String
        Select Case t
            Case ScheduledRowTone.Error : Return "status.error"
            Case ScheduledRowTone.Warning : Return "status.warning"
            Case Else : Return Nothing
        End Select
    End Function

End Class
