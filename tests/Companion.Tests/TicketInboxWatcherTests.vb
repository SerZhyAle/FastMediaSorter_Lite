Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.IO
Imports System.Threading
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Ticket FMSWIN-0756: unit tests for <see cref="TicketInboxWatcher"/> against real temporary inbox folders.
''' Covers the canon inbox reader's directory moves (<c>processing/&lt;id&gt;</c> -&gt; <c>done/&lt;id&gt;</c> and
''' <c>failed/&lt;id&gt;</c>), direct writes/renames, on-the-fly stage directory creation, burst coalescing,
''' synchronous handle release on disarm/dispose, inbox root switching, and missing-folder fallback.
''' </summary>
Public Class TicketInboxWatcherTests

    Private NotInheritable Class TempInbox
        Implements IDisposable

        Public ReadOnly Root As String

        Public Sub New(Optional createStages As Boolean = True)
            Root = Path.Combine(Path.GetTempPath(), "fms-ticket-watch-" & Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(Root)
            If createStages Then
                Directory.CreateDirectory(Path.Combine(Root, TicketReceiver.NewFolder))
                Directory.CreateDirectory(Path.Combine(Root, TicketReceiver.ProcessingFolder))
                Directory.CreateDirectory(Path.Combine(Root, TicketReceiver.DoneFolder))
                Directory.CreateDirectory(Path.Combine(Root, TicketReceiver.FailedFolder))
            End If
        End Sub

        Public Function StagePath(stage As String) As String
            Return Path.Combine(Root, stage)
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            Try
                If Directory.Exists(Root) Then Directory.Delete(Root, True)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            End Try
        End Sub

    End Class

    Private NotInheritable Class WakeProbe
        Implements IDisposable

        Private ReadOnly _signal As New SemaphoreSlim(0)
        Private _count As Integer

        Public ReadOnly Property Count As Integer
            Get
                Return Volatile.Read(_count)
            End Get
        End Property

        Public Sub OnWake()
            Interlocked.Increment(_count)
            _signal.Release()
        End Sub

        Public Function WaitNext(timeoutMs As Integer) As Boolean
            Return _signal.Wait(timeoutMs)
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            _signal.Dispose()
        End Sub

    End Class

    <Fact>
    Public Sub Watcher_IsDormantUntilArmed_AndToStringNeverRevealsPath()
        Using inbox As New TempInbox(), probe As New WakeProbe(), watcher As New TicketInboxWatcher(AddressOf probe.OnWake, debounceMs:=25)
            Assert.False(watcher.IsArmed)
            Assert.False(watcher.WatchingDone)
            Assert.False(watcher.WatchingFailed)
            Assert.False(watcher.WatchingRoot)
            watcher.Sync(inbox.Root, hasPending:=False)
            Assert.False(watcher.IsArmed)
            Assert.Equal("TicketInboxWatcher", watcher.ToString())
            Assert.DoesNotContain(inbox.Root, watcher.ToString())
        End Using
    End Sub

    <Fact>
    Public Sub Watcher_WakesWhenPacketFolderMovesFromProcessingToDone()
        Using inbox As New TempInbox(), probe As New WakeProbe(), watcher As New TicketInboxWatcher(AddressOf probe.OnWake, debounceMs:=25)
            Dim packetInProcessing As String = Path.Combine(inbox.StagePath(TicketReceiver.ProcessingFolder), "pkt-done-1")
            Directory.CreateDirectory(packetInProcessing)
            File.WriteAllText(Path.Combine(packetInProcessing, TicketReceiver.ResultFile), "{""packetId"":""pkt-done-1"",""status"":""filed""}")

            watcher.Sync(inbox.Root, hasPending:=True)
            Assert.True(watcher.IsArmed)
            Assert.True(watcher.WatchingDone)
            Assert.True(watcher.WatchingFailed)
            Assert.False(watcher.WatchingRoot)

            Directory.Move(packetInProcessing, Path.Combine(inbox.StagePath(TicketReceiver.DoneFolder), "pkt-done-1"))
            Assert.True(probe.WaitNext(3000), "Expected wake when processing/<id> moved into done/<id>")
        End Using
    End Sub

    <Fact>
    Public Sub Watcher_WakesWhenPacketFolderMovesFromProcessingToFailed()
        Using inbox As New TempInbox(), probe As New WakeProbe(), watcher As New TicketInboxWatcher(AddressOf probe.OnWake, debounceMs:=25)
            Dim packetInProcessing As String = Path.Combine(inbox.StagePath(TicketReceiver.ProcessingFolder), "pkt-fail-1")
            Directory.CreateDirectory(packetInProcessing)
            File.WriteAllText(Path.Combine(packetInProcessing, TicketReceiver.ReasonFile), "{""error"":""bad"",""detail"":""refused""}")

            watcher.Sync(inbox.Root, hasPending:=True)
            Directory.Move(packetInProcessing, Path.Combine(inbox.StagePath(TicketReceiver.FailedFolder), "pkt-fail-1"))
            Assert.True(probe.WaitNext(3000), "Expected wake when processing/<id> moved into failed/<id>")
        End Using
    End Sub

    <Fact>
    Public Sub Watcher_WakesOnDirectTempWriteAndRenameInsideDone()
        Using inbox As New TempInbox(), probe As New WakeProbe(), watcher As New TicketInboxWatcher(AddressOf probe.OnWake, debounceMs:=25)
            Dim donePacket As String = Path.Combine(inbox.StagePath(TicketReceiver.DoneFolder), "pkt-direct-1")
            Directory.CreateDirectory(donePacket)

            watcher.Sync(inbox.Root, hasPending:=True)
            Dim tempFile As String = Path.Combine(donePacket, TicketReceiver.ResultFile & ".tmp")
            Dim finalFile As String = Path.Combine(donePacket, TicketReceiver.ResultFile)
            File.WriteAllText(tempFile, "{""packetId"":""pkt-direct-1"",""status"":""filed""}")
            File.Move(tempFile, finalFile)
            Assert.True(probe.WaitNext(3000), "Expected wake when result.json was written and renamed inside done/<id>")
        End Using
    End Sub

    <Fact>
    Public Sub Watcher_IgnoresNewAndProcessingActivityWhenBothStagesExist()
        Using inbox As New TempInbox(), probe As New WakeProbe(), watcher As New TicketInboxWatcher(AddressOf probe.OnWake, debounceMs:=25)
            watcher.Sync(inbox.Root, hasPending:=True)
            Assert.False(watcher.WatchingRoot)

            Dim newPacket As String = Path.Combine(inbox.StagePath(TicketReceiver.NewFolder), "pkt-noise-1")
            Directory.CreateDirectory(newPacket)
            File.WriteAllText(Path.Combine(newPacket, "manifest.json"), "{}")
            Directory.Move(newPacket, Path.Combine(inbox.StagePath(TicketReceiver.ProcessingFolder), "pkt-noise-1"))

            Assert.False(probe.WaitNext(200), "Writes in new/ and processing/ must not wake the verdict watcher")
            Assert.Equal(0, probe.Count)
        End Using
    End Sub

    <Fact>
    Public Sub Watcher_WatchesRootUntilMissingStagesAppear_ThenUpgradesToStageWatchers()
        Using inbox As New TempInbox(createStages:=False), probe As New WakeProbe(), watcher As New TicketInboxWatcher(AddressOf probe.OnWake, debounceMs:=25)
            watcher.Sync(inbox.Root, hasPending:=True)
            Assert.True(watcher.IsArmed)
            Assert.False(watcher.WatchingDone)
            Assert.False(watcher.WatchingFailed)
            Assert.True(watcher.WatchingRoot)

            ' Unrelated stage creation does not wake
            Directory.CreateDirectory(inbox.StagePath(TicketReceiver.NewFolder))
            Assert.False(probe.WaitNext(150), "Creating new/ must not wake the root watcher")

            ' Creating done/ wakes and lets the next Sync attach the done watcher
            Directory.CreateDirectory(inbox.StagePath(TicketReceiver.DoneFolder))
            Assert.True(probe.WaitNext(3000), "Creating done/ must wake so an immediately moved verdict is not missed")

            watcher.Sync(inbox.Root, hasPending:=True)
            Assert.True(watcher.WatchingDone)
            Assert.False(watcher.WatchingFailed)
            Assert.True(watcher.WatchingRoot)

            ' Creating failed/ wakes and lets the next Sync drop the root watcher
            Directory.CreateDirectory(inbox.StagePath(TicketReceiver.FailedFolder))
            Assert.True(probe.WaitNext(3000), "Creating failed/ must wake")

            watcher.Sync(inbox.Root, hasPending:=True)
            Assert.True(watcher.WatchingDone)
            Assert.True(watcher.WatchingFailed)
            Assert.False(watcher.WatchingRoot)
        End Using
    End Sub

    <Fact>
    Public Sub Watcher_CoalescesBurstWritesAndReArmsForLaterWrites()
        Using inbox As New TempInbox(), probe As New WakeProbe(), watcher As New TicketInboxWatcher(AddressOf probe.OnWake, debounceMs:=80)
            Dim donePacket As String = Path.Combine(inbox.StagePath(TicketReceiver.DoneFolder), "pkt-burst-1")
            Directory.CreateDirectory(donePacket)
            watcher.Sync(inbox.Root, hasPending:=True)

            For i As Integer = 1 To 10
                File.WriteAllText(Path.Combine(donePacket, "part-" & i.ToString(System.Globalization.CultureInfo.InvariantCulture) & ".txt"), "data")
            Next
            Assert.True(probe.WaitNext(3000), "Expected coalesced wake after burst writes")
            ' Wait a bit past the debounce window to confirm burst collapsed into a single wake
            Assert.False(probe.WaitNext(160), "Burst writes inside one coalesce window should produce one wake")
            Assert.Equal(1, probe.Count)

            ' A later write after the first wake fires must schedule a fresh wake
            File.WriteAllText(Path.Combine(donePacket, TicketReceiver.ResultFile), "{""packetId"":""pkt-burst-1"",""status"":""filed""}")
            Assert.True(probe.WaitNext(3000), "Expected second wake for write arriving after the first wake")
            Assert.Equal(2, probe.Count)
        End Using
    End Sub

    <Fact>
    Public Sub Watcher_DisarmAndDisposeReleaseHandlesSynchronouslyAndStopWakes()
        Using inbox As New TempInbox(), probe As New WakeProbe()
            Dim watcher As New TicketInboxWatcher(AddressOf probe.OnWake, debounceMs:=25)
            watcher.Sync(inbox.Root, hasPending:=True)
            Assert.True(watcher.IsArmed)

            watcher.Disarm()
            Assert.False(watcher.IsArmed)
            Assert.False(watcher.WatchingDone)
            Assert.False(watcher.WatchingFailed)
            Assert.False(watcher.WatchingRoot)

            ' Deleting watched subdirectories must succeed immediately with no lingering directory handles
            Directory.Delete(inbox.StagePath(TicketReceiver.DoneFolder), True)
            Directory.Delete(inbox.StagePath(TicketReceiver.FailedFolder), True)
            Directory.CreateDirectory(inbox.StagePath(TicketReceiver.DoneFolder))
            File.WriteAllText(Path.Combine(inbox.StagePath(TicketReceiver.DoneFolder), "after-disarm.txt"), "x")
            Assert.False(probe.WaitNext(150), "Disarmed watcher must not wake")

            ' Re-arm, then Dispose permanently
            watcher.Sync(inbox.Root, hasPending:=True)
            Assert.True(watcher.IsArmed)
            watcher.Dispose()
            Assert.False(watcher.IsArmed)
            Assert.False(watcher.WatchingDone)

            ' Sync after Dispose is a no-op
            watcher.Sync(inbox.Root, hasPending:=True)
            Assert.False(watcher.IsArmed)
            File.WriteAllText(Path.Combine(inbox.StagePath(TicketReceiver.DoneFolder), "after-dispose.txt"), "y")
            Assert.False(probe.WaitNext(150), "Disposed watcher must not wake")
        End Using
    End Sub

    <Fact>
    Public Sub Watcher_SwitchesToNewInboxRootWhenFolderChanges()
        Using inboxA As New TempInbox(), inboxB As New TempInbox(), probe As New WakeProbe(), watcher As New TicketInboxWatcher(AddressOf probe.OnWake, debounceMs:=25)
            watcher.Sync(inboxA.Root, hasPending:=True)
            watcher.Sync(inboxB.Root, hasPending:=True)

            File.WriteAllText(Path.Combine(inboxA.StagePath(TicketReceiver.DoneFolder), "old-root.txt"), "a")
            Assert.False(probe.WaitNext(150), "Old inbox root must no longer wake after switching roots")

            File.WriteAllText(Path.Combine(inboxB.StagePath(TicketReceiver.DoneFolder), "new-root.txt"), "b")
            Assert.True(probe.WaitNext(3000), "New inbox root must wake after switching roots")
        End Using
    End Sub

    <Fact>
    Public Sub Watcher_MissingOrInvalidRootFallsBackWithoutThrowing()
        Using probe As New WakeProbe(), watcher As New TicketInboxWatcher(AddressOf probe.OnWake, debounceMs:=25)
            watcher.Sync("", hasPending:=True)
            Assert.False(watcher.IsArmed)

            watcher.Sync("relative\inbox", hasPending:=True)
            Assert.False(watcher.IsArmed)

            Dim missing As String = Path.Combine(Path.GetTempPath(), "fms-ticket-missing-" & Guid.NewGuid().ToString("N"))
            watcher.Sync(missing, hasPending:=True)
            Assert.True(watcher.IsArmed)
            Assert.False(watcher.WatchingDone)
            Assert.False(watcher.WatchingFailed)
            Assert.False(watcher.WatchingRoot)
        End Using
    End Sub

End Class
