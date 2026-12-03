#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports Xunit

''' <summary>
''' The five cache sizes and clears of the page `storage` without a form (FMSWIN-0393 specs/20 slice 20-A3a). Every fact
''' points <see cref="CacheLocations"/> into its own temp folder.
''' </summary>
Public Class StorageMeasurementsTests
    Implements IDisposable

    Private ReadOnly _root As String

    Public Sub New()
        _root = Path.Combine(Path.GetTempPath(), "fms-storage-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(_root)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Try
            Directory.Delete(_root, recursive:=True)
        Catch
        End Try
    End Sub

    Private Function Where() As CacheLocations
        Dim loc As New CacheLocations With {
            .DecodeDir = Path.Combine(_root, "decode"),
            .DecodePattern = "*.dec",
            .ThumbnailDir = Path.Combine(_root, "thumb"),
            .ThumbnailPattern = "*.thm",
            .OcrDir = Path.Combine(_root, "ocr"),
            .ArchiveRoot = Path.Combine(_root, "archive"),
            .RemoteRoot = Path.Combine(_root, "remote"),
            .IsLiveProcess = Function(pid As Integer) False
        }
        For Each dir As String In New String() {loc.DecodeDir, loc.ThumbnailDir, loc.OcrDir, loc.ArchiveRoot, loc.RemoteRoot}
            Directory.CreateDirectory(dir)
        Next
        Return loc
    End Function

    Private Shared Sub Write(path As String, size As Integer)
        File.WriteAllBytes(path, New Byte(size - 1) {})
    End Sub

    <Fact>
    Public Sub Thumb_bytes_count_only_files_of_the_pattern()
        Dim loc As CacheLocations = Where()
        Write(Path.Combine(loc.ThumbnailDir, "a.thm"), 100)
        Write(Path.Combine(loc.ThumbnailDir, "b.thm"), 50)
        Write(Path.Combine(loc.ThumbnailDir, "c.txt"), 999)
        Assert.Equal(150L, StorageMeasurements.Bytes("thumb_cache_clear", loc))
    End Sub

    <Fact>
    Public Sub Ocr_bytes_count_json_files_and_tree_caches_count_subfolders()
        Dim loc As CacheLocations = Where()
        Write(Path.Combine(loc.OcrDir, "a.json"), 10)
        Write(Path.Combine(loc.OcrDir, "a.png"), 500)
        Assert.Equal(10L, StorageMeasurements.Bytes("ocr_cache_clear", loc))

        Dim session As String = Path.Combine(loc.ArchiveRoot, "1-abc")
        Directory.CreateDirectory(session)
        Write(Path.Combine(session, "x.bin"), 70)
        Assert.Equal(70L, StorageMeasurements.Bytes("archive_cache_clear", loc))
        Assert.Equal(0L, StorageMeasurements.Bytes("remote_cache_clear", loc))
    End Sub

    <Fact>
    Public Sub Thumb_clear_also_removes_a_tmp_file()
        Dim loc As CacheLocations = Where()
        Write(Path.Combine(loc.ThumbnailDir, "a.thm"), 10)
        Write(Path.Combine(loc.ThumbnailDir, "half.tmp"), 10)
        StorageMeasurements.Clear("thumb_cache_clear", loc, Nothing, Nothing)
        Assert.Empty(Directory.GetFiles(loc.ThumbnailDir))
    End Sub

    <Fact>
    Public Sub Decode_clear_removes_the_pattern_and_keeps_other_files()
        Dim loc As CacheLocations = Where()
        Write(Path.Combine(loc.DecodeDir, "a.dec"), 10)
        Write(Path.Combine(loc.DecodeDir, "keep.txt"), 10)
        StorageMeasurements.Clear("decode_cache_clear", loc, Nothing, Nothing)
        Assert.Equal(New String() {"keep.txt"}, Directory.GetFiles(loc.DecodeDir).Select(Function(p) Path.GetFileName(p)).ToArray())
    End Sub

    <Fact>
    Public Sub Ocr_clear_calls_the_disk_action_first_then_the_memory_action_once_each()
        Dim calls As New List(Of String)
        Dim result As CacheCleanupResult = StorageMeasurements.Clear("ocr_cache_clear", Where(),
            Function()
                calls.Add("disk")
                Return CacheCleanupResult.Empty
            End Function,
            Sub() calls.Add("memory"))
        Assert.Equal(New String() {"disk", "memory"}, calls.ToArray())
        Assert.True(result.IsComplete)
    End Sub

    <Fact>
    Public Sub Ocr_clear_propagates_disk_cleanup_summary()
        Dim diskSummary As New CacheCleanupResult(2, 0, New CacheCleanupFailure() {New CacheCleanupFailure("a.json", New UnauthorizedAccessException())})
        Dim memoryCalled As Boolean = False
        Dim result As CacheCleanupResult = StorageMeasurements.Clear("ocr_cache_clear", Where(),
            Function() diskSummary,
            Sub() memoryCalled = True)
        Assert.True(memoryCalled)
        Assert.Equal(2, result.DeletedCount)
        Assert.Equal(1, result.FailedCount)
    End Sub

    <Fact>
    Public Sub Archive_clear_keeps_a_session_whose_process_is_live_and_removes_a_dead_stale_one()
        Dim loc As CacheLocations = Where()
        Dim live As String = Path.Combine(loc.ArchiveRoot, "111-live")
        Dim dead As String = Path.Combine(loc.ArchiveRoot, "222-dead")
        For Each dir As String In New String() {live, dead}
            Directory.CreateDirectory(dir)
            Write(Path.Combine(dir, "x.bin"), 5)
            Directory.SetLastWriteTimeUtc(dir, Date.UtcNow.AddHours(-48))
        Next
        loc.IsLiveProcess = Function(pid As Integer) pid = 111
        Dim result As CacheCleanupResult = StorageMeasurements.Clear("archive_cache_clear", loc, Nothing, Nothing)
        Assert.Equal(1, result.DeletedCount)
        Assert.Equal(1, result.SkippedActiveCount)
        Assert.Equal(0, result.FailedCount)
        Assert.True(Directory.Exists(live))
        Assert.False(Directory.Exists(dead))
    End Sub

    <Fact>
    Public Sub An_unknown_id_throws()
        Dim loc As CacheLocations = Where()
        Assert.Throws(Of ArgumentOutOfRangeException)(Function() StorageMeasurements.Bytes("nope", loc))
        Assert.Throws(Of ArgumentOutOfRangeException)(Function() StorageMeasurements.Clear("nope", loc, Nothing, Nothing))
        Assert.Throws(Of ArgumentOutOfRangeException)(Function() StorageMeasurements.ConfirmText("nope"))
        Assert.Throws(Of ArgumentOutOfRangeException)(Function() StorageMeasurements.DoneText("nope"))
        Assert.Throws(Of ArgumentOutOfRangeException)(Function() StorageMeasurements.OutcomeText("nope", CacheCleanupResult.Empty))
    End Sub

    <Fact>
    Public Sub OutcomeText_reports_complete_retained_active_partial_and_total_failure()
        Assert.Equal(StorageMeasurements.DoneText(StorageMeasurements.ArchiveId),
                     StorageMeasurements.OutcomeText(StorageMeasurements.ArchiveId, New CacheCleanupResult(2, 0, Nothing)))

        Dim keptSome As String = StorageMeasurements.OutcomeText(StorageMeasurements.ArchiveId, New CacheCleanupResult(1, 2, Nothing))
        Assert.NotEqual(StorageMeasurements.DoneText(StorageMeasurements.ArchiveId), keptSome)
        Assert.Contains("1", keptSome)
        Assert.Contains("2", keptSome)

        Dim keptOnly As String = StorageMeasurements.OutcomeText(StorageMeasurements.ArchiveId, New CacheCleanupResult(0, 3, Nothing))
        Assert.NotEqual(StorageMeasurements.DoneText(StorageMeasurements.ArchiveId), keptOnly)
        Assert.Contains("3", keptOnly)

        Dim failure As New CacheCleanupFailure("locked.dec", New UnauthorizedAccessException())
        Dim cause As String = FailureText.Describe(failure.Cause)

        Dim partialFail As String = StorageMeasurements.OutcomeText(StorageMeasurements.DecodeId, New CacheCleanupResult(4, 0, New CacheCleanupFailure() {failure}))
        Assert.Contains("4", partialFail)
        Assert.Contains("1", partialFail)
        Assert.Contains(cause, partialFail)

        Dim mixed As String = StorageMeasurements.OutcomeText(StorageMeasurements.ArchiveId, New CacheCleanupResult(1, 2, New CacheCleanupFailure() {failure}))
        Assert.Contains("1", mixed)
        Assert.Contains("2", mixed)
        Assert.Contains(cause, mixed)

        Dim totalFail As String = StorageMeasurements.OutcomeText(StorageMeasurements.DecodeId, New CacheCleanupResult(0, 0, New CacheCleanupFailure() {failure}))
        Assert.Contains("1", totalFail)
        Assert.Contains(cause, totalFail)
    End Sub

    <Fact>
    Public Sub Every_cache_has_a_confirm_and_a_done_text()
        For Each id As String In New String() {"decode_cache_clear", "thumb_cache_clear", "ocr_cache_clear", "archive_cache_clear", "remote_cache_clear"}
            Assert.False(String.IsNullOrWhiteSpace(StorageMeasurements.ConfirmText(id)))
            Assert.False(String.IsNullOrWhiteSpace(StorageMeasurements.DoneText(id)))
        Next
    End Sub

    <Fact>
    Public Sub Megabytes_formats_one_decimal_in_the_current_culture()
        Dim saved As CultureInfo = CultureInfo.CurrentCulture
        Try
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture
            Assert.Equal("0.0", StorageMeasurements.Megabytes(0L))
            Assert.Equal("1.0", StorageMeasurements.Megabytes(1048576L))
            Assert.Equal("5.0", StorageMeasurements.Megabytes(5L * 1048576L))
            CultureInfo.CurrentCulture = New CultureInfo("ru-RU")
            Assert.Equal("1,0", StorageMeasurements.Megabytes(1048576L))
        Finally
            CultureInfo.CurrentCulture = saved
        End Try
    End Sub

End Class
#End If
