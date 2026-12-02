Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Threading.Tasks
Imports Fms.UiKit.Model

''' <summary>«Журнал»: page <c>scheduled-history</c> of the window W2 «Операции по расписанию» (structure/sm-scheduled.md 4;
''' ticket FMSWIN-0403, slice 14-C).</summary>
Friend NotInheritable Class ScheduledHistoryPage

    Private Sub New()
    End Sub

    ''' <summary>The glyph content.history of ICON_MAP 4 is not in assets/glyphs yet (it arrives as a byte copy of
    ''' source.recent with the icon slice of specification 02 or 30); the page draws its source until then.</summary>
    Private Const PageGlyph As String = "source.recent"

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode("scheduled-history", Localization.T("Журнал"), PageGlyph) With {
            .Purpose = Localization.T("Что выполнялось по расписанию и вручную, когда и чем закончилось."),
            .HelpId = "scheduled-history",
            .Part = "scheduling",
            .Content = Function() Build(ctx)}
    End Function

    ''' <summary>The page body. Friend: the model facts read its list, facet and command.</summary>
    Friend Shared Function Build(ctx As ManagerPageContext) As ListPage
        Dim list As New ListSpec(Of JournalEntry)(
            "lvSchedHistory",
            Function(e) ctx.HistoryKey(e),
            Function(ct) ctx.LoadHistoryAsync(ct)) With {
            .MultiSelect = False,
            .DetailsPlace = DetailsPlace.Below,
            .Empty = Function() New EmptyState(Localization.T("Журнал пуст.")) With {.Glyph = PageGlyph},
            .Columns = New ListColumn(Of JournalEntry)() {
                New ListColumn(Of JournalEntry)("time", Localization.T("Время"),
                    Function(e) e.Timestamp.ToString("g", CultureInfo.CurrentCulture)) With {
                    .MinWidth = 130, .Weight = 0, .Required = True, .Sortable = False},
                New ListColumn(Of JournalEntry)("operation", Localization.T("Операция"), Function(e) e.OperationName) With {
                    .MinWidth = 190, .Weight = 2, .Required = True, .Sortable = False},
                New ListColumn(Of JournalEntry)("trigger", Localization.T("Запуск"),
                    Function(e) If(e.Kind = "run", ScheduledText.TriggerText(e.Trigger), "")) With {
                    .MinWidth = 110, .Weight = 0, .Priority = 1, .Sortable = False},
                New ListColumn(Of JournalEntry)("result", Localization.T("Результат"), Function(e) ScheduledText.HistoryResultText(e)) With {
                    .MinWidth = 220, .Weight = 3, .Required = True, .Trim = ColumnTrim.Wrap, .MaxLines = 2, .Sortable = False,
                    .Tone = Function(e) ToKit(ScheduledHistoryRows.ResultTone(e)),
                    .Glyph = Function(e) GlyphFor(ScheduledHistoryRows.ResultTone(e))},
                New ListColumn(Of JournalEntry)("counts", Localization.T("Файлов"), Function(e) CountsText(e)) With {
                    .MinWidth = 80, .Weight = 0, .Priority = 2, .DefaultVisible = False, .Align = ColumnAlign.End, .Sortable = False}},
            .Facets = New ListFacet(Of JournalEntry)() {
                New ListFacet(Of JournalEntry)("operation", Localization.T("Операция"),
                    Function() OperationChoices(ctx),
                    Function(e, id) String.IsNullOrEmpty(id) OrElse String.Equals(e.OperationId, id, StringComparison.Ordinal))},
            .Details = Function(e) DetailGroups(e),
            .Commands = New KitCommand() {
                New KitCommand("managerSchedClearHistory", Localization.T("Очистить журнал"),
                    Async Function(c)
                        Await ctx.ClearHistoryAsync()
                        If c.Session IsNot Nothing Then Await c.Session.RefreshAsync()
                    End Function) With {
                    .Glyph = "action.clear-all", .Rank = CommandRank.Destructive, .Place = CommandPlace.More,
                    .CanRun = Function(c) ctx.Engine IsNot Nothing AndAlso ctx.LastHistory.Count > 0,
                    .Confirm = Function(c) ClearQuestion()}}}
        Return New ListPage With {
            .List = list,
            .State = Function() If(ctx.HistoryReadFailed,
                                   Availability.Broken(Localization.T("Не удалось прочитать журнал операций по расписанию."), Nothing),
                                   Availability.Ready),
            .Subscribe = Function(changed) ctx.OnScheduledChanged(changed)}
    End Function

    ''' <summary>The D1 question before «Очистить журнал»; its default answer is «Отмена».</summary>
    Friend Shared Function ClearQuestion() As QuestionDialog
        Return New QuestionDialog("sched-clear-history", Localization.T("Журнал операций по расписанию"),
                                  Localization.T("Очистить журнал операций по расписанию? Сами операции и их расписание не изменятся.")) With {
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("clear", Localization.T("Очистить журнал"), AnswerRole.Destructive)}}
    End Function

    Private Shared Function OperationChoices(ctx As ManagerPageContext) As ChoiceItem()
        Dim items As New List(Of ChoiceItem) From {New ChoiceItem("", Localization.T("Все операции"))}
        For Each pair As KeyValuePair(Of String, String) In ScheduledHistoryRows.Operations(ctx.LastHistory)
            items.Add(New ChoiceItem(pair.Key, pair.Value))
        Next
        Return items.ToArray()
    End Function

    Private Shared Function CountsText(e As JournalEntry) As String
        If e.Kind <> "run" Then Return ""
        If e.Failed = 0 AndAlso e.Skipped = 0 Then Return e.Count.ToString(CultureInfo.CurrentCulture)
        Return Localization.TF("{0} / {1} / {2}", e.Count, e.Failed, e.Skipped)
    End Function

    Private Shared Function DetailGroups(e As JournalEntry) As SettingGroup()
        Return {New SettingGroup("entry", e.OperationName) With {
            .Rows = New SettingBase() {
                New InfoSetting("entryTime", Localization.T("Время")) With {
                    .Value = Function() e.Timestamp.ToString("F", CultureInfo.CurrentCulture)},
                New InfoSetting("entryTrigger", Localization.T("Запуск")) With {
                    .VisibleWhen = Function() e.Kind = "run", .Value = Function() ScheduledText.TriggerText(e.Trigger)},
                New InfoSetting("entryResult", Localization.T("Результат")) With {
                    .Value = Function() ScheduledText.HistoryResultText(e), .Tone = Function() ToKit(ScheduledHistoryRows.ResultTone(e))},
                New InfoSetting("entrySource", Localization.T("Источник")) With {
                    .VisibleWhen = Function() Not String.IsNullOrEmpty(e.Source),
                    .Value = Function() Localization.LtrValue(e.Source), .IsData = True},
                New InfoSetting("entryDestination", Localization.T("Назначение")) With {
                    .VisibleWhen = Function() Not String.IsNullOrEmpty(e.Destination),
                    .Value = Function() Localization.LtrValue(e.Destination), .IsData = True},
                New InfoSetting("entrySize", Localization.T("Размер")) With {
                    .VisibleWhen = Function() e.Bytes > 0, .Value = Function() ScheduledText.SizeText(e.Bytes)},
                New InfoSetting("entryDuration", Localization.T("Длительность")) With {
                    .VisibleWhen = Function() e.Kind = "run", .Value = Function() ScheduledHistoryRows.DurationText(e)},
                New InfoSetting("entryBin", Localization.T("Корзина")) With {
                    .VisibleWhen = Function() Not String.IsNullOrEmpty(e.Verdict), .Value = Function() ScheduledText.RecordedVerdictText(e.Verdict)}}}}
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
