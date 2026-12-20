Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Text.Json.Nodes
Imports System.Threading
Imports FastMediaSorterCompanion
Imports Xunit

<Collection(ScheduledCollection.Name)>
Public Class ScheduledPropagationTests
    <Fact>
    Public Sub Poll_applies_add_edit_delete_and_refuses_a_stale_editor_after_reload()
        Using tree As New ScratchTree(), hive As New ScratchHive()
            Dim folder As String = tree.Dir("state")
            Dim store As New ScheduledStore(folder)
            Dim other As New ScheduledStore(folder)
            Dim clock As New ManualClock(New DateTime(2026, 12, 18, 2, 0, 0))
            Dim timers As New RecordingTimers()
            Using engine As New ScheduledEngine(store, New ScheduledJournal(folder),
                                                New ScheduledServices With {.Clock = AddressOf clock.Read}, timers)
                engine.Start()
                Dim op As ScheduledOperation = ScheduledElectionTests.MakeOperation(tree, clock.Now)
                Assert.Equal(ScheduledSaveOutcome.Saved, other.SaveDefinition(op))
                engine.PollStore()
                Assert.Single(timers.Live)
                Dim stale As ScheduledOperation = engine.TryGet(op.Id)
                Dim edited As ScheduledOperation = other.TryLoad(op.Id)
                edited.Enabled = False
                edited.Name = "changed elsewhere"
                Assert.Equal(ScheduledSaveOutcome.Saved, other.SaveDefinition(edited))
                engine.PollStore()
                Assert.Empty(timers.Live)
                Assert.Equal(edited.Name, engine.TryGet(op.Id).Name)
                stale.Name = "stale editor"
                Assert.Contains(engine.Upsert(stale), Function(issue) issue.Code = ScheduledIssueCode.ChangedElsewhere)
                Assert.Equal(edited.Name, other.TryLoad(op.Id).Name)
                other.Delete(op.Id)
                engine.PollStore()
                Assert.Empty(engine.Snapshot())
                Assert.Empty(timers.Live)
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Non_host_requests_are_taken_and_deleted_and_pause_is_shared()
        Using tree As New ScratchTree(), hive As New ScratchHive()
            Dim folder As String = tree.Dir("state")
            Dim store As New ScheduledStore(folder)
            Dim clock As New ManualClock(New DateTime(2026, 12, 18, 2, 0, 0))
            Dim op As ScheduledOperation = ScheduledElectionTests.MakeOperation(tree, clock.Now)
            Assert.Equal(ScheduledSaveOutcome.Saved, store.SaveDefinition(op))
            Dim timers As New RecordingTimers()
            Dim nonHostTimers As New RecordingTimers()
            Dim journal As New ScheduledJournal(folder)
            Using host As New ScheduledEngine(store, journal, New ScheduledServices With {.Clock = AddressOf clock.Read}, timers),
                  editor As New ScheduledEngine(New ScheduledStore(folder), New ScheduledJournal(folder),
                                                New ScheduledServices With {.Clock = AddressOf clock.Read}, nonHostTimers)
                host.Start()
                editor.Start()
                editor.Paused = True
                Assert.True(store.ReadPaused())
                host.PollStore()
                Assert.Empty(timers.Live)
                Assert.True(host.Paused)
                Assert.Equal(TriggerOutcome.Paused, editor.RunAllNow())
                Dim notesBefore As Integer = journal.ReadRecent().Count
                Assert.Equal(TriggerOutcome.Requested, editor.RunNow(op.Id))
                Assert.Equal(notesBefore, journal.ReadRecent().Count)
                Dim requests As String = Path.Combine(folder, "requests")
                Dim request As String = Assert.Single(Directory.GetFiles(requests, "*.json"))
                Dim requestId As Guid
                Assert.True(Guid.TryParseExact(Path.GetFileNameWithoutExtension(request), "N", requestId))
                Assert.Equal("run", JsonNode.Parse(File.ReadAllText(request))("verb").GetValue(Of String)())
                Assert.Null(store.TryLoad(op.Id).Record.LastRunAt)
                Assert.Empty(nonHostTimers.Live)
                host.PollStore()
                host.WhenIdleAsync().GetAwaiter().GetResult()
                Assert.Empty(Directory.GetFiles(requests, "*.json"))
                Assert.True(File.Exists(Path.Combine(op.Destination.Path, "a.txt")))
                Assert.Equal(ScheduledTrigger.RunNow, store.TryLoad(op.Id).Record.LastTrigger)
                editor.PollStore()
                Assert.Equal(ScheduledRunOutcome.Ok, editor.TryGet(op.Id).Record.LastOutcome)
                editor.Paused = False
                host.PollStore()
                Assert.Single(timers.Live)
                Assert.Contains(journal.ReadRecent(), Function(entry) entry.Code = "paused")
                Assert.Contains(journal.ReadRecent(), Function(entry) entry.Code = "resumed")
                Assert.Equal(TriggerOutcome.Requested, editor.RunAllNow())
                host.PollStore()
                host.WhenIdleAsync().GetAwaiter().GetResult()
                Assert.Empty(Directory.GetFiles(requests, "*.json"))
                Assert.Equal(ScheduledTrigger.RunAll, store.TryLoad(op.Id).Record.LastTrigger)
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub The_live_poll_observes_an_external_definition_within_ten_seconds()
        Using tree As New ScratchTree(), hive As New ScratchHive()
            Dim folder As String = tree.Dir("state")
            Dim store As New ScheduledStore(folder)
            Dim clock As New ManualClock(New DateTime(2026, 12, 18, 2, 0, 0))
            Using engine As New ScheduledEngine(store, New ScheduledJournal(folder), New ScheduledServices With {.Clock = AddressOf clock.Read})
                engine.Start()
                Dim op As ScheduledOperation = ScheduledElectionTests.MakeOperation(tree, clock.Now)
                Assert.Equal(ScheduledSaveOutcome.Saved, New ScheduledStore(folder).SaveDefinition(op))
                Assert.True(SpinWait.SpinUntil(Function() engine.TryGet(op.Id) IsNot Nothing, TimeSpan.FromSeconds(10)))
                Assert.True(engine.TryGet(op.Id).Record.NextRunAt.HasValue)
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub The_host_seeds_pause_once_and_keeps_unknown_store_members()
        Using tree As New ScratchTree(), hive As New ScratchHive()
            Dim folder As String = tree.Dir("state")
            Dim store As New ScheduledStore(folder)
            Microsoft.VisualBasic.Interaction.SaveSetting(CompanionGlobals.App_name, CompanionGlobals.Second_App_Name, "Scheduled_Paused", "1")
            Using host As New ScheduledEngine(store, New ScheduledJournal(folder), New ScheduledServices(), New RecordingTimers())
                host.Start()
                Assert.True(host.Paused)
                Assert.True(store.ReadPaused())
                Dim storeFile As String = Path.Combine(folder, "store.json")
                Dim root As JsonObject = DirectCast(JsonNode.Parse(File.ReadAllText(storeFile)), JsonObject)
                root("futureMember") = 17
                File.WriteAllText(storeFile, root.ToJsonString())
                Assert.True(host.TrySetPaused(False))
                Assert.False(store.ReadPaused())
                Assert.True(ScheduledSettings.LegacyPaused)
                Assert.Equal(17, JsonNode.Parse(File.ReadAllText(storeFile))("futureMember").GetValue(Of Integer)())
            End Using
            Using nextHost As New ScheduledEngine(store, New ScheduledJournal(folder), New ScheduledServices(), New RecordingTimers())
                nextHost.Start()
                Assert.False(nextHost.Paused)
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Expired_unsupported_and_unknown_operation_requests_are_journaled_and_removed()
        Using tree As New ScratchTree(), hive As New ScratchHive()
            Dim requests As String = tree.Dir("state", "requests")
            Dim folder As String = Path.GetDirectoryName(requests)
            Dim now As New DateTime(2026, 12, 18, 2, 0, 0)
            Dim journal As New ScheduledJournal(folder)
            Using host As New ScheduledEngine(New ScheduledStore(folder), journal, New ScheduledServices With {.Clock = Function() now}, New RecordingTimers())
                host.Start()
                For Each entry In {("run", "missing", now.AddMinutes(-11)), ("future", "", now), ("run", "missing", now)}
                    Dim request As New JsonObject From {
                        {"version", 1}, {"verb", entry.Item1}, {"operationId", entry.Item2}, {"requestedAt", ScheduledJson.FormatTime(entry.Item3)}}
                    File.WriteAllText(Path.Combine(requests, Guid.NewGuid().ToString("N") & ".json"), request.ToJsonString())
                Next
                host.PollStore()
                Assert.Empty(Directory.GetFiles(requests, "*.json"))
                Dim entries = journal.ReadRecent()
                Assert.Contains(entries, Function(record) record.Code = "request-expired")
                Assert.Contains(entries, Function(record) record.Code = "request-unsupported")
                Assert.Contains(entries, Function(record) record.Code = "request-unknown-operation")
            End Using
        End Using
    End Sub
End Class
