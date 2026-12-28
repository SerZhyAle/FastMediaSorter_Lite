Option Strict On

Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>
''' Spec 159 section 3.2, as a source scan: every way into the broadcasts page asks the one predicate, and the two
''' surfaces that advertise it (the tray item, the main window's button) start absent. The window code is not
''' unit-testable without a desktop, so this holds the wiring the way the other source-scan guards in this project do:
''' a new entry that skips <see cref="BroadcastPage.ShouldOffer(WorkerStatus)"/> fails here, naming the file.
''' </summary>
Public Class BroadcastWiringTests

    Private Shared Function PageConstructions() As List(Of String)
        Return ExchangeTestSupport.CompanionSources().
            Where(Function(f) ExchangeTestSupport.CodeOnly(File.ReadAllText(f)).Contains("New Share_Broadcasts_Form")).
            Select(Function(f) Path.GetFileName(f)).
            OrderBy(Function(n) n, StringComparer.Ordinal).ToList()
    End Function

    <Fact>
    Public Sub Only_the_two_known_entries_open_the_page()
        Assert.Empty(PageConstructions())
        Dim tray As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("TrayContext.vb"))
        Assert.Contains("ShowShareMainKit(""broadcasts"")", tray)
    End Sub

    <Fact>
    Public Sub Every_entry_asks_the_predicate_before_it_opens_the_page()
        For Each name As String In PageConstructions()
            Dim code As String = ExchangeTestSupport.CodeOnly(File.ReadAllText(
                ExchangeTestSupport.CompanionSources().First(Function(f) Path.GetFileName(f) = name)))
            Dim ask As Integer = code.IndexOf("BroadcastPage.ShouldOffer", StringComparison.Ordinal)
            Dim open As Integer = code.IndexOf("New Share_Broadcasts_Form", StringComparison.Ordinal)
            Assert.True(ask >= 0 AndAlso ask < open,
                        name & " opens the broadcasts page without first asking BroadcastPage.ShouldOffer (spec 159 section 3.2)")
        Next

        Dim trayCode As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("TrayContext.vb"))
        Dim showSub As Integer = trayCode.IndexOf("Sub ShowBroadcastsWindow(", StringComparison.Ordinal)
        Assert.True(showSub >= 0, "ShowBroadcastsWindow not found in TrayContext.vb")
        Dim askInSub As Integer = trayCode.IndexOf("BroadcastPage.ShouldOffer", showSub, StringComparison.Ordinal)
        Dim kitOpen As Integer = trayCode.IndexOf("ShowShareMainKit(""broadcasts"")", showSub, StringComparison.Ordinal)
        Assert.True(askInSub >= 0 AndAlso askInSub < kitOpen,
                    "TrayContext.ShowBroadcastsWindow must ask BroadcastPage.ShouldOffer before opening ShowShareMainKit(""broadcasts"")")
    End Sub

    ''' <summary>The tray item is created hidden, so no menu build can show it before the worker has vouched for it.</summary>
    <Fact>
    Public Sub The_tray_item_starts_absent_and_is_decided_on_opening()
        Dim code As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("TrayContext.vb"))
        Assert.Matches(New Regex("miBroadcasts As New ToolStripMenuItem\([^\r\n]*\)\s*With\s*\{[^}]*\.Visible\s*=\s*False[^}]*\}"), code)
        Assert.Contains("AddHandler menu.Opening, AddressOf OnTrayMenuOpening", code)
        Assert.Contains("Row(menu, ""trayBroadcasts"").Visible = snapshot.BroadcastsOffered", code)
        Dim snapshotInputs As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("Core\ManagerSnapshotInputs.vb"))
        Assert.Contains("BroadcastPage.ShouldOffer", snapshotInputs)
    End Sub

    Private NotInheritable Class RecordingSyncContext
        Inherits SynchronizationContext

        Private ReadOnly _pending As New Queue(Of (Callback As SendOrPostCallback, State As Object))()

        Public Overrides Sub Post(d As SendOrPostCallback, state As Object)
            _pending.Enqueue((d, state))
        End Sub

        Friend Sub Drain()
            While _pending.Count > 0
                Dim item = _pending.Dequeue()
                item.Callback.Invoke(item.State)
            End While
        End Sub
    End Class

    Private NotInheritable Class StubPageSession
        Implements IPageSession

        Friend Property RefreshCount As Integer

        Public ReadOnly Property OwnerHandle As IntPtr Implements IPageSession.OwnerHandle
            Get
                Return IntPtr.Zero
            End Get
        End Property

        Public ReadOnly Property Cancel As CancellationToken Implements IPageSession.Cancel
            Get
                Return CancellationToken.None
            End Get
        End Property

        Public Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
            RefreshCount += 1
            Return Task.CompletedTask
        End Function

        Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.Notify
        End Sub

        Public Sub Navigate(pageId As String, Optional rowId As String = Nothing) Implements IPageSession.Navigate
        End Sub

        Public Sub OpenWindow(windowId As String, Optional pageId As String = Nothing) Implements IPageSession.OpenWindow
        End Sub

        Public Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
            Return Task.FromResult(Of DialogOutcome)(Nothing)
        End Function

        Public Function RunAsync(job As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
            Return Task.FromResult(Of DialogOutcome)(Nothing)
        End Function

        Public Sub CloseWindow(Optional result As Object = Nothing) Implements IPageSession.CloseWindow
        End Sub

        Public Function RunInStatusAsync(caption As String, work As Func(Of IProgressSink, CancellationToken, Task)) As Task Implements IPageSession.RunInStatusAsync
            Return Task.CompletedTask
        End Function

        Public Sub SetTitleDetail(text As String) Implements IPageSession.SetTitleDetail
        End Sub

        Public Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.SetStatus
        End Sub
    End Class

    <Fact>
    Public Sub ScheduleRefreshLater_uses_fallback_when_sync_context_is_missing_and_resolves_session_lazily()
        Dim session As StubPageSession = Nothing
        Dim posted As Action = Nothing
        ManagerPageContext.ScheduleRefreshLater(
            Function() session,
            sync:=Nothing,
            fallbackPost:=Sub(act) posted = act)

        Assert.NotNull(posted)
        session = New StubPageSession()
        posted.Invoke()
        Assert.Equal(1, session.RefreshCount)
    End Sub

    <Fact>
    Public Async Function LoadFoldersAsync_schedules_refresh_when_broadcasts_offered_changes_without_rows() As Task
        Dim stub As New StubPageSession()
        Dim source As New FolderPageSource With {
            .StatusRead = True,
            .Status = New WorkerStatus With {.BroadcastSupported = False}
        }
        source.Reload = Function(ct)
                            source.Status = New WorkerStatus With {.BroadcastSupported = True}
                            Return Task.FromResult(Of IReadOnlyList(Of FolderRow))(Array.Empty(Of FolderRow)())
                        End Function
        Dim ctx As New ManagerPageContext With {
            .IsFixture = True,
            .Session = stub,
            .Folders = source
        }

        Dim prevSync As SynchronizationContext = SynchronizationContext.Current
        Dim recording As New RecordingSyncContext()
        Try
            SynchronizationContext.SetSynchronizationContext(recording)
            Dim rows As IReadOnlyList(Of FolderRow) = Await ctx.LoadFoldersAsync(CancellationToken.None)
            Assert.Empty(rows)
            Assert.Equal(0, stub.RefreshCount)
            recording.Drain()
        Finally
            SynchronizationContext.SetSynchronizationContext(prevSync)
        End Try

        Assert.Equal(1, stub.RefreshCount)
    End Function

    <Fact>
    Public Sub NoteWorkerStatus_refreshes_snapshot_when_broadcast_or_reachability_changes()
        Dim bcStatus As New WorkerStatus With {.BroadcastSupported = True}
        Assert.False(ManagerSnapshotService.ShouldRefreshSnapshotOnWorkerStatus(ManagerSnapshot.Empty, Nothing, Nothing))
        Assert.True(ManagerSnapshotService.ShouldRefreshSnapshotOnWorkerStatus(ManagerSnapshot.Empty, Nothing, bcStatus))

        Dim inputs As New ManagerSnapshotInputs With {
            .BroadcastsOffered = True,
            .WorkerAnswered = True,
            .Counters = New SharingCounters With {.Reachable = True}
        }
        Dim built As ManagerSnapshot = ManagerSnapshotBuilder.Build(inputs, DateTime.Now)
        Assert.False(ManagerSnapshotService.ShouldRefreshSnapshotOnWorkerStatus(built, bcStatus, bcStatus))

        Dim disksStatus As New WorkerStatus With {
            .BroadcastSupported = True,
            .Capabilities = New Dictionary(Of String, Boolean)(StringComparer.Ordinal) From {{"disk-sharing", True}}
        }
        Assert.True(ManagerSnapshotService.ShouldRefreshSnapshotOnWorkerStatus(built, bcStatus, disksStatus))
    End Sub

End Class
