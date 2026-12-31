#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports System.Threading
Imports Xunit

''' <summary>
''' Pure unit, cache-budget, cooperative-runner, cancellation, settings-parity, and seam-guard
''' tests for FMSWIN-0791 background folder resolution and multi-position preload buffer.
''' </summary>
Public Class BackgroundPreloadTests

    Private Shared ReadOnly Stamp As New DateTime(2026, 12, 13, 8, 0, 0, DateTimeKind.Utc)

    Private Shared Function MakeEntry(path As String, Optional side As Integer = 10,
                                      Optional stampOffsetSeconds As Integer = 0) As MediaEntry
        Return New MediaEntry With {
            .Path = path,
            .WriteTimeUtc = Stamp.AddSeconds(stampOffsetSeconds),
            .Length = 1024,
            .ExifAutoRotate = True,
            .Picture = New Bitmap(side, side),
            .Data = New MemoryStream(New Byte() {1, 2, 3})
        }
    End Function

    Private Shared Function IsEntryDisposed(picture As Image, data As MemoryStream) As Boolean
        Dim pictureGone As Boolean = False
        Try
            If picture.Width < 0 Then Return False
        Catch ex As ArgumentException
            pictureGone = True
        End Try
        Return pictureGone AndAlso Not data.CanRead
    End Function

    ' ------------------------------------------------------- BackgroundPreloadPlan ----

    <Fact>
    Public Sub BuildTargetIndices_alternates_forward_and_backward_from_travel_direction_and_wraps()
        ' Forward from index 0 in a 10-item list, buffer 6 -> 1, 9, 2, 8, 3, 7
        Assert.Equal(New Integer() {1, 9, 2, 8, 3, 7},
                     BackgroundPreloadPlan.BuildTargetIndices(0, 10, 6, backwards:=False, isRandomMode:=False).ToArray())

        ' Backward from index 0 in a 10-item list, buffer 6 -> 9, 1, 8, 2, 7, 3
        Assert.Equal(New Integer() {9, 1, 8, 2, 7, 3},
                     BackgroundPreloadPlan.BuildTargetIndices(0, 10, 6, backwards:=True, isRandomMode:=False).ToArray())

        ' Forward from middle index 5, buffer 4 -> 6, 4, 7, 3
        Assert.Equal(New Integer() {6, 4, 7, 3},
                     BackgroundPreloadPlan.BuildTargetIndices(5, 10, 4, backwards:=False, isRandomMode:=False).ToArray())
    End Sub

    <Fact>
    Public Sub BuildTargetIndices_handles_small_folders_random_mode_and_clamping()
        Assert.Empty(BackgroundPreloadPlan.BuildTargetIndices(0, 0, 6, False, False))
        Assert.Empty(BackgroundPreloadPlan.BuildTargetIndices(0, 1, 6, False, False))
        Assert.Empty(BackgroundPreloadPlan.BuildTargetIndices(0, 5, 0, False, False))
        Assert.Empty(BackgroundPreloadPlan.BuildTargetIndices(0, 5, 6, False, isRandomMode:=True))

        ' 2-item list: only 1 neighbor exists, no duplicates
        Assert.Equal(New Integer() {1}, BackgroundPreloadPlan.BuildTargetIndices(0, 2, 6, False, False).ToArray())
        ' 3-item list: 2 neighbors exist
        Assert.Equal(New Integer() {1, 2}, BackgroundPreloadPlan.BuildTargetIndices(0, 3, 6, False, False).ToArray())
        ' Clamps out-of-range index
        Assert.Equal(New Integer() {0, 1}, BackgroundPreloadPlan.BuildTargetIndices(99, 3, 4, False, False).ToArray())
    End Sub

    <Fact>
    Public Sub Memory_budget_and_cache_capacity_scale_safely_with_RAM_and_buffer_size()
        Assert.Equal(MediaCache.DefaultCapacity, BackgroundPreloadPlan.ComputeCacheCapacity(False, 20))
        Assert.Equal(8, BackgroundPreloadPlan.ComputeCacheCapacity(True, 6))
        Assert.Equal(22, BackgroundPreloadPlan.ComputeCacheCapacity(True, 20))

        ' Ample RAM (16 GiB): scales with buffer size up to 512 MB cap
        Dim ram16G As Long = 16L * 1024L * 1024L * 1024L
        Assert.Equal(256L * 1024L * 1024L, BackgroundPreloadPlan.ComputeMemoryBudgetBytes(1, ram16G))
        Assert.Equal(288L * 1024L * 1024L, BackgroundPreloadPlan.ComputeMemoryBudgetBytes(6, ram16G))
        Assert.Equal(512L * 1024L * 1024L, BackgroundPreloadPlan.ComputeMemoryBudgetBytes(20, ram16G))

        ' Tight RAM (1 GiB): 1/8 = 128 MB caps buffer ceiling
        Dim ram1G As Long = 1024L * 1024L * 1024L
        Assert.Equal(128L * 1024L * 1024L, BackgroundPreloadPlan.ComputeMemoryBudgetBytes(20, ram1G))

        ' Very tight RAM (256 MiB): never drops below 64 MB floor
        Dim ram256M As Long = 256L * 1024L * 1024L
        Assert.Equal(64L * 1024L * 1024L, BackgroundPreloadPlan.ComputeMemoryBudgetBytes(20, ram256M))
    End Sub

    <Fact>
    Public Sub Memory_pressure_and_anchor_lookup_and_one_shot_delivery_behave_as_specified()
        Assert.False(BackgroundPreloadPlan.IsMemoryPressureHigh(900, 0))
        Assert.False(BackgroundPreloadPlan.IsMemoryPressureHigh(84, 100))
        Assert.True(BackgroundPreloadPlan.IsMemoryPressureHigh(85, 100))
        Assert.True(BackgroundPreloadPlan.IsMemoryPressureHigh(95, 100))

        Dim list As New List(Of String) From {"C:\a\1.jpg", "C:\a\2.jpg", "C:\a\3.jpg"}
        Assert.Equal(1, BackgroundPreloadPlan.FindAnchorIndex(list, "C:\a\2.jpg"))
        Assert.Equal(1, BackgroundPreloadPlan.FindAnchorIndex(list, "c:\A\2.JPG"))
        Assert.Equal(-1, BackgroundPreloadPlan.FindAnchorIndex(list, "C:\a\missing.jpg"))

        Dim box As New OneShotDelivery(Of String)("payload")
        Assert.Equal("payload", box.TryClaim())
        Assert.Null(box.TryClaim())
    End Sub

    ' ------------------------------------------------------- MediaCache extensions ----

    <Fact>
    Public Sub MediaCache_Configure_shrinks_and_disposes_oldest_entries()
        Dim cache As New MediaCache(capacity:=5, budgetBytes:=Long.MaxValue)
        Dim e1 As MediaEntry = MakeEntry("C:\f\1.jpg")
        Dim pic1 As Image = e1.Picture
        Dim stream1 As MemoryStream = e1.Data
        cache.Offer(e1)
        cache.Offer(MakeEntry("C:\f\2.jpg"))
        cache.Offer(MakeEntry("C:\f\3.jpg"))

        Assert.Equal(3, cache.Count)
        cache.Configure(capacity:=2, budgetBytes:=Long.MaxValue)
        Assert.Equal(2, cache.Count)
        Assert.False(cache.ContainsPath("C:\f\1.jpg"))
        Assert.True(IsEntryDisposed(pic1, stream1))
        Assert.True(cache.ContainsFresh("C:\f\3.jpg", Stamp, 1024, True))
        Assert.False(cache.ContainsFresh("C:\f\3.jpg", Stamp.AddSeconds(1), 1024, True))
        cache.Clear()
    End Sub

    <Fact>
    Public Sub MediaCache_OfferPreloaded_protects_higher_priority_neighbors_and_refuses_when_full()
        ' Each 100x100 bitmap costs 40,000 bytes; budget 80,000 fits 2 entries.
        Dim cache As New MediaCache(capacity:=5, budgetBytes:=80000L)
        Dim prot As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"C:\f\next1.jpg", "C:\f\prev1.jpg"}

        Assert.True(cache.OfferPreloaded(MakeEntry("C:\f\old.jpg", side:=100), prot))
        Assert.True(cache.OfferPreloaded(MakeEntry("C:\f\next1.jpg", side:=100), prot))
        Assert.Equal(2, cache.Count)

        ' Fitting prev1 evicts unprotected old.jpg, keeping protected next1.jpg.
        Assert.True(cache.OfferPreloaded(MakeEntry("C:\f\prev1.jpg", side:=100), prot))
        Assert.False(cache.ContainsPath("C:\f\old.jpg"))
        Assert.True(cache.ContainsPath("C:\f\next1.jpg"))
        Assert.True(cache.ContainsPath("C:\f\prev1.jpg"))

        ' Offering a lower-priority item when only protected entries fill the budget returns False and disposes it.
        Dim extra As MediaEntry = MakeEntry("C:\f\next2.jpg", side:=100)
        Dim extraPic As Image = extra.Picture
        Dim extraStream As MemoryStream = extra.Data
        Assert.False(cache.OfferPreloaded(extra, prot))
        Assert.True(IsEntryDisposed(extraPic, extraStream))
        Assert.Equal(2, cache.Count)
        cache.Clear()
    End Sub

    ' ------------------------------------------------------- BackgroundPreloadRunner ----

    Private NotInheritable Class DisposableBox
        Public Disposed As Boolean
        Public ReadOnly Name As String
        Public Sub New(name As String)
            Me.Name = name
        End Sub
    End Class

    <Fact>
    Public Sub Runner_processes_targets_in_order_and_stops_when_budget_full()
        Dim delivered As New List(Of String)()
        Dim disposed As New List(Of String)()
        Dim allDone As New ManualResetEventSlim(False)

        Using runner As New BackgroundPreloadRunner(Of DisposableBox)(
            decodeItem:=Function(p, job, ct) New DisposableBox(p),
            deliverItem:=Function(job, p, item, ct)
                             delivered.Add(p)
                             If p = "C:\b.jpg" Then
                                 item.Disposed = True
                                 disposed.Add(p)
                                 allDone.Set()
                                 Return BackgroundPreloadDeliveryOutcome.BudgetFull
                             End If
                             Return BackgroundPreloadDeliveryOutcome.Accepted
                         End Function,
            disposeItem:=Sub(item)
                             item.Disposed = True
                             disposed.Add(item.Name)
                         End Sub,
            paceDelayMs:=0)

            runner.Submit(New BackgroundPreloadJob With {
                .Generation = 1,
                .ListGeneration = 1,
                .TargetPaths = New String() {"C:\a.jpg", "C:\b.jpg", "C:\c.jpg"}
            })
            Assert.True(allDone.Wait(30000))
            Thread.Sleep(40)
            Assert.Equal(New String() {"C:\a.jpg", "C:\b.jpg"}, delivered.ToArray())
            Assert.DoesNotContain("C:\c.jpg", delivered)
            Assert.True(runner.Shutdown(30000))
        End Using
    End Sub

    <Fact>
    Public Sub Runner_yields_while_foreground_busy_and_stops_on_memory_pressure()
        Dim foregroundBusy As Integer = 1
        Dim decodedCount As Integer = 0
        Dim startedSignal As New ManualResetEventSlim(False)

        Using runner As New BackgroundPreloadRunner(Of DisposableBox)(
            decodeItem:=Function(p, job, ct)
                            Interlocked.Increment(decodedCount)
                            startedSignal.Set()
                            Return New DisposableBox(p)
                        End Function,
            deliverItem:=Function(job, p, item, ct) BackgroundPreloadDeliveryOutcome.Accepted,
            disposeItem:=Sub(item) item.Disposed = True,
            isForegroundBusy:=Function() Volatile.Read(foregroundBusy) <> 0,
            paceDelayMs:=0,
            foregroundYieldMs:=10)

            runner.Submit(New BackgroundPreloadJob With {
                .TargetPaths = New String() {"C:\a.jpg"}
            })
            Thread.Sleep(50)
            Assert.Equal(0, Volatile.Read(decodedCount))

            Volatile.Write(foregroundBusy, 0)
            Assert.True(startedSignal.Wait(30000))
            Assert.Equal(1, Volatile.Read(decodedCount))
        End Using

        ' Memory pressure high stops before decoding anything.
        Dim pressureDecoded As Integer = 0
        Using pressureRunner As New BackgroundPreloadRunner(Of DisposableBox)(
            decodeItem:=Function(p, job, ct)
                            Interlocked.Increment(pressureDecoded)
                            Return New DisposableBox(p)
                        End Function,
            deliverItem:=Function(job, p, item, ct) BackgroundPreloadDeliveryOutcome.Accepted,
            disposeItem:=Sub(item) item.Disposed = True,
            isMemoryPressureHigh:=Function() True,
            paceDelayMs:=0)
            pressureRunner.Submit(New BackgroundPreloadJob With {.TargetPaths = New String() {"C:\a.jpg"}})
            Thread.Sleep(50)
            Assert.Equal(0, Volatile.Read(pressureDecoded))
        End Using
    End Sub

    <Fact>
    Public Sub Runner_cancels_cleanly_on_shutdown_and_disposes_in_flight_item()
        Dim decodingStarted As New ManualResetEventSlim(False)
        Dim itemDisposed As New ManualResetEventSlim(False)

        Dim runner As New BackgroundPreloadRunner(Of DisposableBox)(
            decodeItem:=Function(p, job, ct)
                            decodingStarted.Set()
                            ct.WaitHandle.WaitOne(60000)
                            Return New DisposableBox(p)
                        End Function,
            deliverItem:=Function(job, p, item, ct) BackgroundPreloadDeliveryOutcome.Accepted,
            disposeItem:=Sub(item)
                             item.Disposed = True
                             itemDisposed.Set()
                         End Sub,
            paceDelayMs:=0)

        runner.Submit(New BackgroundPreloadJob With {.TargetPaths = New String() {"C:\slow.jpg"}})
        Assert.True(decodingStarted.Wait(30000))
        Assert.True(runner.Shutdown(30000))
        Assert.True(itemDisposed.Wait(30000))
        ' Shutdown is idempotent and post-shutdown Submit is a safe no-op.
        runner.Submit(New BackgroundPreloadJob With {.TargetPaths = New String() {"C:\after.jpg"}})
        Assert.True(runner.Shutdown(100))
    End Sub

    ' ------------------------------------------------------- Settings, Reset, Exchange & Seams ----

    <Fact>
    Public Sub Preferences_defaults_reset_scope_log_allowlist_and_exchange_exclusion_hold()
        Dim prefs As New ModernViewerPreferences()
        Assert.True(prefs.BackgroundPreload)
        Assert.Equal(6, prefs.BackgroundPreloadBufferSize)

        Assert.Equal("Reset", ProfileResetScope.Classify("BackgroundPreload"))
        Assert.Equal("Reset", ProfileResetScope.Classify("BackgroundPreloadBufferSize"))
        Assert.Contains("BackgroundPreload", LogPackage.SafeSettingNames)
        Assert.Contains("BackgroundPreloadBufferSize", LogPackage.SafeSettingNames)
        Assert.False(ExchangeSettingsStandard.IsExchangeable("BackgroundPreload"))
        Assert.False(ExchangeSettingsStandard.IsExchangeable("BackgroundPreloadBufferSize"))
    End Sub

    <Fact>
    Public Sub Seam_and_shutdown_guards_hold_in_sources()
        Dim srcDir As String = FindSourceDir()
        Dim vbproj As String = File.ReadAllText(Path.Combine(srcDir, "FastMediaSorter.vbproj"))
        For Each name As String In {"BackgroundPreloadPlan.vb", "BackgroundPreloadRunner.vb", "Main_Form.BackgroundPreload.vb"}
            Assert.Contains("<Compile Include=""" & name & """", vbproj)
            Dim text As String = File.ReadAllText(Path.Combine(srcDir, name)).TrimStart(ChrW(&HFEFF)).TrimStart()
            Assert.StartsWith("#If Not NETFRAMEWORK Then", text)
        Next

        Dim lifecycle As String = File.ReadAllText(Path.Combine(srcDir, "Main_Form.Lifecycle.vb"))
        Assert.Contains("ShutdownBackgroundPreload()", lifecycle)
        Assert.Contains("ResumeDeferredBackgroundPreload()", lifecycle)

        Dim scanAsync As String = File.ReadAllText(Path.Combine(srcDir, "Main_Form.FolderScanAsync.vb"))
        Assert.Contains("TryAdoptBackgroundFolderResolve(", scanAsync)

        Dim folderScan As String = File.ReadAllText(Path.Combine(srcDir, "FolderScan.vb"))
        Assert.Contains("ct.ThrowIfCancellationRequested()", folderScan)
    End Sub

    Private Shared Function FindSourceDir() As String
        Dim dir As New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            Dim candidate As String = Path.Combine(dir.FullName, "src")
            If File.Exists(Path.Combine(candidate, "Main_Form.vb")) Then Return candidate
            dir = dir.Parent
        End While
        Dim cwdSrc As String = Path.Combine(Directory.GetCurrentDirectory(), "src")
        If File.Exists(Path.Combine(cwdSrc, "Main_Form.vb")) Then Return cwdSrc
        Throw New DirectoryNotFoundException("src not found above " & AppContext.BaseDirectory)
    End Function

End Class
#End If
