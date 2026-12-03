#If Not NETFRAMEWORK Then
Option Strict On

Imports System.IO
Imports Xunit

Public Class CacheMaintenanceTests
    Implements IDisposable

    Private ReadOnly root As String = Path.Combine(Path.GetTempPath(), "fms-cache-clear-" & Guid.NewGuid().ToString("N"))

    Public Sub New()
        Directory.CreateDirectory(root)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Directory.Delete(root, recursive:=True)
    End Sub

    <Fact>
    Public Sub Explicit_clear_deletes_only_cache_patterns_and_continues_past_a_locked_entry()
        Dim locked As String = Path.Combine(root, "a-locked.cache")
        Dim free As String = Path.Combine(root, "b-free.cache")
        File.WriteAllText(locked, "cached")
        File.WriteAllText(free, "cached")
        File.WriteAllText(Path.Combine(root, "source.jpg"), "source")
        Using held As New FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.Read)
            Dim partialResult As CacheCleanupResult = CacheMaintenance.ClearFiles(root, "*.cache")
            Assert.Equal(1, partialResult.DeletedCount)
            Assert.Equal(0, partialResult.SkippedActiveCount)
            Assert.Equal(1, partialResult.FailedCount)
            Assert.False(partialResult.IsComplete)
            Assert.Equal(locked, partialResult.Failures(0).Path)
            Assert.IsAssignableFrom(Of IOException)(partialResult.Failures(0).Cause)
            Assert.False(File.Exists(free))
            Assert.True(File.Exists(locked))
            Assert.True(File.Exists(Path.Combine(root, "source.jpg")))
        End Using
        Dim second As CacheCleanupResult = CacheMaintenance.ClearFiles(root, "*.cache")
        Assert.Equal(1, second.DeletedCount)
        Assert.Equal(0, second.FailedCount)
        Assert.True(second.IsComplete)
        Assert.False(File.Exists(locked))
        Assert.True(File.Exists(Path.Combine(root, "source.jpg")))
        Dim missing As CacheCleanupResult = CacheMaintenance.ClearFiles(Path.Combine(root, "missing"), "*.cache")
        Assert.Equal(0, missing.DeletedCount)
        Assert.True(missing.IsComplete)
    End Sub

    <Fact>
    Public Sub Explicit_clear_reports_an_unlistable_root()
        Dim blocker As String = Path.Combine(root, "blocked")
        File.WriteAllText(blocker, "not a directory")
        Assert.Throws(Of IOException)(Function() CacheMaintenance.ClearFiles(blocker, "*.cache"))
        Assert.Throws(Of IOException)(Function() CacheMaintenance.ClearSessions(blocker, Date.UtcNow, Function(pid) False))
    End Sub

    <Fact>
    Public Sub Explicit_session_clear_keeps_live_old_sessions_recent_orphans_and_foreign_folders()
        Dim nowUtc As Date = Date.UtcNow
        For Each name As String In {"1-live", "2-recent", "3-stale", "foreign"}
            Dim session As String = Path.Combine(root, name)
            Directory.CreateDirectory(session)
            File.WriteAllText(Path.Combine(session, "cached.bin"), "cached")
            Directory.SetLastWriteTimeUtc(session, nowUtc.AddHours(If(name = "2-recent", -1, -48)))
        Next
        Dim result As CacheCleanupResult = CacheMaintenance.ClearSessions(root, nowUtc, Function(pid) pid = 1)
        Assert.Equal(1, result.DeletedCount)
        Assert.Equal(2, result.SkippedActiveCount)
        Assert.Equal(0, result.FailedCount)
        Assert.True(result.HasSkippedActive)
        Assert.False(result.IsComplete)
        Assert.True(Directory.Exists(Path.Combine(root, "1-live")))
        Assert.True(Directory.Exists(Path.Combine(root, "2-recent")))
        Assert.True(Directory.Exists(Path.Combine(root, "foreign")))
        Assert.False(Directory.Exists(Path.Combine(root, "3-stale")))
    End Sub

    <Fact>
    Public Sub Explicit_session_clear_continues_past_failed_deletion_and_collects_failure()
        Dim liveSession As String = Path.Combine(root, "1-live")
        Dim lockedSession As String = Path.Combine(root, "3-locked")
        Dim staleSession As String = Path.Combine(root, "4-stale")
        Dim nowUtc As Date = Date.UtcNow
        For Each session As String In {liveSession, lockedSession, staleSession}
            Directory.CreateDirectory(session)
            File.WriteAllText(Path.Combine(session, "cached.bin"), "cached")
            Directory.SetLastWriteTimeUtc(session, nowUtc.AddHours(-48))
        Next
        Dim lockedEntry As String = Path.Combine(lockedSession, "cached.bin")
        Using held As New FileStream(lockedEntry, FileMode.Open, FileAccess.Read, FileShare.Read)
            Dim result As CacheCleanupResult = CacheMaintenance.ClearSessions(root, nowUtc, Function(pid) pid = 1)
            Assert.Equal(1, result.DeletedCount)
            Assert.Equal(1, result.SkippedActiveCount)
            Assert.Equal(1, result.FailedCount)
            Assert.False(result.IsComplete)
            Assert.Equal(lockedSession, result.Failures(0).Path)
            Assert.IsAssignableFrom(Of IOException)(result.Failures(0).Cause)
        End Using
        Assert.True(Directory.Exists(liveSession))
        Assert.True(File.Exists(lockedEntry))
        Assert.False(Directory.Exists(staleSession))
    End Sub
End Class
#End If
