Option Strict On

Imports System.IO
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Slice 14-A4 of ticket FMSWIN-0393: the export and import service, the journal read that can say it failed and the
''' history rows. Everything runs in a scratch folder with an isolated settings hive; no window and no engine.
''' </summary>
<Collection(ScheduledCollection.Name)>
Public Class ScheduledTransferJournalTests

    Private Shared Function Entry(kind As String, code As String, operationId As String, Optional name As String = "",
                                  Optional durationMs As Long = 0) As JournalEntry
        Return New JournalEntry With {
            .Timestamp = New DateTime(2026, 11, 25, 10, 0, 0, DateTimeKind.Unspecified), .Kind = kind, .Code = code,
            .OperationId = operationId, .OperationName = name, .DurationMs = durationMs}
    End Function

    ' --- the journal read ----------------------------------------------------------------------------------

    <Fact>
    Public Sub TryReadRecent_without_a_file_is_true_and_empty()
        Using tree As New ScratchTree()
            Dim journal As New ScheduledJournal(tree.Dir("state"))
            Dim entries As List(Of JournalEntry) = Nothing
            Assert.True(journal.TryReadRecent(entries))
            Assert.NotNull(entries)
            Assert.Empty(entries)
        End Using
    End Sub

    <Fact>
    Public Sub TryReadRecent_reads_what_was_appended_newest_first()
        Using tree As New ScratchTree()
            Dim journal As New ScheduledJournal(tree.Dir("state"))
            journal.Append(Entry("run", "ok", "a", "First"))
            journal.Append(Entry("run", "failed", "b", "Second"))
            Dim entries As List(Of JournalEntry) = Nothing
            Assert.True(journal.TryReadRecent(entries))
            Assert.Equal(2, entries.Count)
            Assert.Equal("b", entries(0).OperationId)
            Assert.Equal(journal.ReadRecent().Count, entries.Count)
        End Using
    End Sub

    <Fact>
    Public Sub An_unreadable_history_file_gives_false_and_ReadRecent_stays_empty()
        Using tree As New ScratchTree()
            Dim folder As String = tree.Dir("state")
            Dim journal As New ScheduledJournal(folder)
            journal.Append(Entry("run", "ok", "a", "First"))
            ' An exclusive handle on the file: the read fails the way a locked or damaged file does.
            Using held As New FileStream(Path.Combine(folder, "history.log"), FileMode.Open, FileAccess.Read, FileShare.None)
                Dim entries As List(Of JournalEntry) = Nothing
                Assert.False(journal.TryReadRecent(entries))
                Assert.NotNull(entries)
                Assert.Empty(entries)
                Assert.Empty(journal.ReadRecent())
            End Using
        End Using
    End Sub

    ' --- the history rows ----------------------------------------------------------------------------------

    <Fact>
    Public Sub Build_with_an_operation_id_keeps_only_that_operation()
        Dim entries As New List(Of JournalEntry) From {
            Entry("run", "ok", "a", "A"), Entry("run", "failed", "b", "B"), Entry("note", "missed", "a", "A")}
        Assert.Equal(3, ScheduledHistoryRows.Build(entries, "").Count)
        Dim only As IReadOnlyList(Of JournalEntry) = ScheduledHistoryRows.Build(entries, "a")
        Assert.Equal(2, only.Count)
        Assert.All(only, Sub(e) Assert.Equal("a", e.OperationId))
        Assert.Empty(ScheduledHistoryRows.Build(entries, "zzz"))
    End Sub

    <Fact>
    Public Sub Operations_lists_each_operation_once_in_first_seen_order()
        Dim entries As New List(Of JournalEntry) From {
            Entry("run", "ok", "b", "B"), Entry("run", "ok", "a", "A"), Entry("run", "failed", "b", "B"),
            Entry("note", "paused", "", "")}
        Dim facet As IReadOnlyList(Of KeyValuePair(Of String, String)) = ScheduledHistoryRows.Operations(entries)
        Assert.Equal(2, facet.Count)
        Assert.Equal("b", facet(0).Key)
        Assert.Equal("B", facet(0).Value)
        Assert.Equal("a", facet(1).Key)
    End Sub

    <Theory>
    <InlineData("run", "ok", "Normal")>
    <InlineData("run", "failed", "Error")>
    <InlineData("run", "wall", "Error")>
    <InlineData("run", "refused", "Error")>
    <InlineData("run", "skipped", "Warning")>
    <InlineData("run", "cancelled", "Warning")>
    <InlineData("note", "missed", "Warning")>
    <InlineData("note", "late", "Warning")>
    <InlineData("note", "busy", "Warning")>
    <InlineData("note", "resumed", "Normal")>
    <InlineData("note", "paused", "Normal")>
    Public Sub ResultTone_follows_the_codes_of_structure_4_2(kind As String, code As String, expected As String)
        Assert.Equal(expected, ScheduledHistoryRows.ResultTone(Entry(kind, code, "a")).ToString())
    End Sub

    <Fact>
    Public Sub DurationText_is_seconds_under_a_minute_minutes_above_and_empty_for_a_note()
        Assert.Equal(Localization.TF("{0} с", 5L), ScheduledHistoryRows.DurationText(Entry("run", "ok", "a", "", 5400)))
        Assert.Equal(Localization.TF("{0} с", 59L), ScheduledHistoryRows.DurationText(Entry("run", "ok", "a", "", 59999)))
        Assert.Equal(Localization.TF("{0} мин {1} с", 1L, 0L), ScheduledHistoryRows.DurationText(Entry("run", "ok", "a", "", 60000)))
        Assert.Equal(Localization.TF("{0} мин {1} с", 2L, 5L), ScheduledHistoryRows.DurationText(Entry("run", "ok", "a", "", 125000)))
        Assert.Equal("", ScheduledHistoryRows.DurationText(Entry("note", "missed", "a", "", 125000)))
    End Sub

    ' --- export and import -----------------------------------------------------------------------------------

    <Fact>
    Public Sub Export_to_a_folder_that_does_not_exist_returns_false_and_creates_nothing()
        Using tree As New ScratchTree()
            Dim store As New ScheduledStore(tree.Dir("state"))
            Dim target As String = Path.Combine(tree.Root, "missing", "out.json")
            Assert.False(ScheduledTransfer.Export(target, store))
            Assert.False(Directory.Exists(Path.Combine(tree.Root, "missing")))
        End Using
    End Sub

    <Fact>
    Public Sub Export_writes_a_file_that_Import_reads_back()
        Using tree As New ScratchTree()
            Using hive As New ScratchHive()
                Dim store As New ScheduledStore(tree.Dir("from"))
                Dim target As String = Path.Combine(tree.Dir("out"), "scheduled.json")
                Assert.True(ScheduledTransfer.Export(target, store))
                Assert.True(File.Exists(target))
                Dim result As ScheduledImportResult = ScheduledTransfer.Import(target, New ScheduledStore(tree.Dir("to")), Nothing)
                Assert.True(result.Readable)
                Assert.Equal(0, result.Imported)
                Assert.Equal(0, result.NotImported)
                Assert.NotNull(result.Reasons)
                Assert.Empty(result.Reasons)
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Import_of_a_file_that_is_not_an_export_is_not_readable()
        Using tree As New ScratchTree()
            Using hive As New ScratchHive()
                Dim store As New ScheduledStore(tree.Dir("state"))
                Dim notExport As String = tree.Write("notes.json", "this is not json at all")
                Dim result As ScheduledImportResult = ScheduledTransfer.Import(notExport, store, Nothing)
                Assert.False(result.Readable)
                Assert.Equal(0, result.Imported)
                Dim missing As ScheduledImportResult = ScheduledTransfer.Import(Path.Combine(tree.Root, "nope.json"), store, Nothing)
                Assert.False(missing.Readable)
            End Using
        End Using
    End Sub

End Class
