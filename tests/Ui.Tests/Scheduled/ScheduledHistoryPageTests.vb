Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports FastMediaSorterCompanion
Imports Fms.UiKit.Model
Imports Xunit

''' <summary>Model facts of the page scheduled-history of W2 (ticket FMSWIN-0403, specification 14-sm-scheduled, slice 14-C).</summary>
<Collection("UiSerial")>
<Trait("Kind", "UiModel")>
Public Class ScheduledHistoryPageTests

    Private Shared Function ListOf(page As ListPage) As ListSpec(Of JournalEntry)
        Return DirectCast(page.List, ListSpec(Of JournalEntry))
    End Function

    Private Shared Function NoSelection() As CommandContext
        Return New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing)
    End Function

    <Fact>
    Public Sub Same_second_busy_notes_get_different_keys()
        Dim entries As IReadOnlyList(Of JournalEntry) = ManagerScheduled.HistoryEntries()
        Assert.Equal(24, entries.Count)
        Dim keys = ScheduledHistoryRows.Keys(entries)
        Dim busy = entries.Where(Function(e) e.Code = "busy").ToList()
        Assert.Equal(2, busy.Count)
        Assert.Equal(busy(0).Timestamp, busy(1).Timestamp)
        Assert.NotEqual(keys(busy(0)), keys(busy(1)))
        Assert.Equal(entries.Count, keys.Values.Distinct(StringComparer.Ordinal).Count())
    End Sub

    <Fact>
    Public Sub Keys_of_older_entries_stay_when_one_is_added_at_the_top()
        Dim entries As IReadOnlyList(Of JournalEntry) = ManagerScheduled.HistoryEntries()
        Dim before = ScheduledHistoryRows.Keys(entries)
        Dim newest = entries.First(Function(e) e.Code = "busy")
        Dim added As New JournalEntry With {.Timestamp = newest.Timestamp, .Kind = "note", .Code = "busy",
                                            .OperationId = newest.OperationId, .OperationName = newest.OperationName}
        Dim grown As New List(Of JournalEntry) From {added}
        grown.AddRange(entries)
        Dim after = ScheduledHistoryRows.Keys(grown)
        For Each e As JournalEntry In entries
            Assert.Equal(before(e), after(e))
        Next
        Assert.DoesNotContain(after(added), before.Values)
    End Sub

    <Fact>
    Public Sub Facet_lists_the_four_operations_after_all_and_filters_by_one()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim entries = ctx.LoadHistory()
            Dim facet As ListFacet(Of JournalEntry) = ListOf(ScheduledHistoryPage.Build(ctx)).Facets.Single()
            Dim choices As ChoiceItem() = facet.Choices.Invoke()
            Assert.Equal(5, choices.Length)
            Assert.Equal("", choices(0).Id)
            Assert.Equal(Localization.T("Все операции"), choices(0).Text)
            Assert.Equal(4, choices.Skip(1).Select(Function(c) c.Id).Distinct().Count())

            Dim one As String = ManagerScheduled.WallId
            Dim kept = entries.Where(Function(e) facet.Matches.Invoke(e, one)).ToList()
            Assert.NotEmpty(kept)
            Assert.All(kept, Sub(e) Assert.Equal(one, e.OperationId))
            Assert.Equal(entries.Count, Enumerable.Count(entries, Function(e As JournalEntry) facet.Matches.Invoke(e, "")))
        End Using
    End Sub

    <Fact>
    Public Sub Clear_is_disabled_on_an_empty_journal_and_asks_with_cancel_first()
        Using SceneLanguage.Apply("ru")
            Dim empty As ManagerPageContext = ManagerFixture.Context("empty", "sharing")
            empty.LoadHistory()
            Dim clearEmpty As KitCommand = ListOf(ScheduledHistoryPage.Build(empty)).Commands.Single(Function(c) c.Id = "managerSchedClearHistory")
            Assert.False(clearEmpty.CanRun.Invoke(NoSelection()))

            Dim full As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            full.LoadHistory()
            Dim clear As KitCommand = ListOf(ScheduledHistoryPage.Build(full)).Commands.Single(Function(c) c.Id = "managerSchedClearHistory")
            Assert.True(clear.CanRun.Invoke(NoSelection()))
            Assert.Equal(CommandRank.Destructive, clear.Rank)
            Dim question As QuestionDialog = clear.Confirm.Invoke(NoSelection())
            Dim defaultAnswer As DialogAnswer = question.Answers.Single(Function(a) a.IsDefault)
            Assert.Equal(AnswerRole.Cancel, defaultAnswer.Role)
        End Using
    End Sub

    <Fact>
    Public Sub Unreadable_journal_shows_the_broken_state()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("failed", "sharing")
            ctx.LoadHistory()
            Assert.True(ctx.HistoryReadFailed)
            Dim state As Availability = ScheduledHistoryPage.Build(ctx).State.Invoke()
            Assert.Equal(PartState.Broken, state.State)
            Assert.Equal(Localization.T("Не удалось прочитать журнал операций по расписанию."), state.Reason)
        End Using
    End Sub

    <Fact>
    Public Sub Unknown_code_is_shown_as_its_own_text()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim entries = ctx.LoadHistory()
            Dim unknown As JournalEntry = entries.Single(Function(e) e.Code = ManagerScheduled.UnknownCode)
            Dim result As ListColumn(Of JournalEntry) = ListOf(ScheduledHistoryPage.Build(ctx)).Columns.Single(Function(c) c.Id = "result")
            Assert.Equal(ManagerScheduled.UnknownCode, result.Text.Invoke(unknown))
        End Using
    End Sub

    <Fact>
    Public Sub Recent_line_takes_the_newest_two_entries_of_one_operation()
        Using SceneLanguage.Apply("ru")
            Dim entries As IReadOnlyList(Of JournalEntry) = ManagerScheduled.HistoryEntries()
            Dim line As String = ScheduledHistoryRows.RecentLine(entries, ManagerScheduled.WallId, 2, New DateTime(2026, 11, 25))
            Assert.Equal(2, line.Split({Environment.NewLine}, StringSplitOptions.None).Length)
            Assert.Equal("-", ScheduledHistoryRows.RecentLine(entries, "no-such-operation", 2, New DateTime(2026, 11, 25)))
        End Using
    End Sub

End Class
