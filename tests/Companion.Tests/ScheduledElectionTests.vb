Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Diagnostics
Imports System.Threading
Imports FastMediaSorterCompanion
Imports Xunit

<Collection(ScheduledCollection.Name)>
Public Class ScheduledElectionTests
    <Fact>
    Public Sub Only_the_host_arms_and_the_waiter_starts_from_the_stored_slot()
        Using tree As New ScratchTree(), hive As New ScratchHive()
            Dim folder As String = tree.Dir("state")
            Dim store As New ScheduledStore(folder)
            Dim clock As New ManualClock(New DateTime(2026, 12, 18, 2, 0, 0))
            Dim op As ScheduledOperation = MakeOperation(tree, clock.Now)
            Assert.Equal(ScheduledSaveOutcome.Saved, store.SaveDefinition(op))
            Dim firstTimers As New RecordingTimers()
            Dim secondTimers As New RecordingTimers()
            Dim journal As New ScheduledJournal(folder)
            Using first As New ScheduledEngine(store, journal, New ScheduledServices With {.Clock = AddressOf clock.Read}, firstTimers),
                  second As New ScheduledEngine(New ScheduledStore(folder), New ScheduledJournal(folder),
                                                New ScheduledServices With {.Clock = AddressOf clock.Read}, secondTimers)
                second.CatchUpDelay = TimeSpan.Zero
                first.Start()
                Dim storeFile As String = Path.Combine(folder, "aaa.json")
                Dim before As String = File.ReadAllText(storeFile)
                second.Start()
                Assert.True(first.IsHosting)
                Assert.False(second.IsHosting)
                Assert.Equal(ScheduledElection.Product, second.HostProduct)
                Assert.Single(firstTimers.Live)
                Assert.Empty(secondTimers.Live)
                Assert.Equal(before, File.ReadAllText(storeFile))
                Assert.Empty(journal.ReadRecent())
                Assert.Throws(Of IOException)(Sub()
                                                  Using handle As New FileStream(Path.Combine(folder, "host.json"), FileMode.Open,
                                                                                 FileAccess.ReadWrite, FileShare.Read)
                                                  End Using
                                              End Sub)
                clock.Now = clock.Now.AddHours(2)
                first.Dispose()
                second.RetryElection()
                second.WhenIdleAsync().GetAwaiter().GetResult()
                Assert.True(second.IsHosting)
                Assert.Single(secondTimers.Live)
                Assert.Equal(ScheduledTrigger.CatchUp, store.TryLoad(op.Id).Record.LastTrigger)
                Assert.Contains(journal.ReadRecent(), Function(entry) entry.Code = "late")
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub A_waiting_engine_retries_automatically_after_the_host_releases_the_handle()
        Using tree As New ScratchTree(), hive As New ScratchHive()
            Dim folder As String = tree.Dir("state")
            Using first As New ScheduledEngine(New ScheduledStore(folder), New ScheduledJournal(folder), New ScheduledServices(), New RecordingTimers()),
                  second As New ScheduledEngine(New ScheduledStore(folder), New ScheduledJournal(folder), New ScheduledServices())
                first.Start()
                second.Start()
                Assert.False(second.IsHosting)
                first.Dispose()
                Assert.True(SpinWait.SpinUntil(Function() second.IsHosting, TimeSpan.FromSeconds(7)))
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub A_process_death_releases_the_election_for_the_waiting_engine()
        Using tree As New ScratchTree(), hive As New ScratchHive()
            Dim folder As String = tree.Dir("state")
            Dim ready As String = Path.Combine(tree.Root, "ready")
            Dim start As New ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe")) With {
                .UseShellExecute = False, .CreateNoWindow = True}
            start.Environment("SCHEDULE_TEST_HOST") = Path.Combine(folder, "host.json")
            start.Environment("SCHEDULE_TEST_READY") = ready
            start.ArgumentList.Add("-NoProfile")
            start.ArgumentList.Add("-NonInteractive")
            start.ArgumentList.Add("-Command")
            start.ArgumentList.Add("$h = [IO.File]::Open($env:SCHEDULE_TEST_HOST, 'OpenOrCreate', 'ReadWrite', 'Read'); " &
                                   "[IO.File]::WriteAllText($env:SCHEDULE_TEST_READY, 'ready'); " &
                                   "[Threading.Thread]::Sleep(-1); $h.Dispose()")
            Using holder As Process = Process.Start(start)
                Try
                    Assert.True(SpinWait.SpinUntil(Function() File.Exists(ready), TimeSpan.FromSeconds(10)))
                    Using engine As New ScheduledEngine(New ScheduledStore(folder), New ScheduledJournal(folder), New ScheduledServices())
                        engine.Start()
                        Assert.False(engine.IsHosting)
                        holder.Kill()
                        Assert.True(holder.WaitForExit(5000))
                        Assert.True(SpinWait.SpinUntil(Function() engine.IsHosting, TimeSpan.FromSeconds(7)))
                    End Using
                Finally
                    If Not holder.HasExited Then
                        holder.Kill()
                        holder.WaitForExit(5000)
                    End If
                End Try
            End Using
        End Using
    End Sub

    Friend Shared Function MakeOperation(tree As ScratchTree, now As DateTime) As ScheduledOperation
        Dim op As New ScheduledOperation With {.Id = "aaa", .Name = "copy", .Action = ScheduledAction.Copy,
            .AnchorMinutes = 180, .IntervalMinutes = 1440, .StartDate = now.Date, .CreatedAt = now}
        op.Source.Path = tree.Dir("source")
        op.Destination.Path = tree.Dir("destination")
        File.WriteAllText(Path.Combine(op.Source.Path, "a.txt"), "A")
        Return op
    End Function
End Class
