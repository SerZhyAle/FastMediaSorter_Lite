#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO

''' <summary>One item that could not be removed during an explicit Storage cleanup.</summary>
Friend NotInheritable Class CacheCleanupFailure
    Friend ReadOnly Property Path As String
    Friend ReadOnly Property Cause As Exception

    Friend Sub New(path As String, cause As Exception)
        If cause Is Nothing Then Throw New ArgumentNullException(NameOf(cause))
        Me.Path = If(path, String.Empty)
        Me.Cause = cause
    End Sub
End Class

''' <summary>Structured outcome of an explicit Storage cleanup (STORAGE-MANAGEMENT 0.1 section 2.4 rule 3).</summary>
Friend NotInheritable Class CacheCleanupResult
    Friend Shared ReadOnly Empty As New CacheCleanupResult(0, 0, Array.Empty(Of CacheCleanupFailure)())

    Friend ReadOnly Property DeletedCount As Integer
    Friend ReadOnly Property SkippedActiveCount As Integer
    Friend ReadOnly Property Failures As IReadOnlyList(Of CacheCleanupFailure)

    Friend Sub New(deletedCount As Integer, skippedActiveCount As Integer, failures As IReadOnlyList(Of CacheCleanupFailure))
        Me.DeletedCount = Math.Max(0, deletedCount)
        Me.SkippedActiveCount = Math.Max(0, skippedActiveCount)
        Me.Failures = If(failures, Array.Empty(Of CacheCleanupFailure)())
    End Sub

    Friend ReadOnly Property FailedCount As Integer
        Get
            Return Failures.Count
        End Get
    End Property

    Friend ReadOnly Property HasFailures As Boolean
        Get
            Return Failures.Count > 0
        End Get
    End Property

    Friend ReadOnly Property HasSkippedActive As Boolean
        Get
            Return SkippedActiveCount > 0
        End Get
    End Property

    Friend ReadOnly Property IsComplete As Boolean
        Get
            Return Not HasFailures AndAlso Not HasSkippedActive
        End Get
    End Property
End Class

''' <summary>User-requested Storage cleanup (130 §3.3, STORAGE-MANAGEMENT 0.1 section 2.4 rule 3).
''' Background stores intentionally suppress failures; an explicit operation continues past individual
''' locked items and returns every deleted/skipped/failed count before announcing an outcome.</summary>
Friend Module CacheMaintenance
    Friend Function ClearFiles(root As String, ParamArray patterns As String()) As CacheCleanupResult
        Dim deleted As Integer = 0
        Dim failures As New List(Of CacheCleanupFailure)()
        For Each pattern As String In patterns
            Dim entries As String()
            Try
                entries = Directory.GetFiles(root, pattern)
            Catch missing As DirectoryNotFoundException
                Return New CacheCleanupResult(deleted, 0, failures)
            End Try
            For Each entry As String In entries
                Try
                    File.Delete(entry)
                    deleted += 1
                Catch missing As FileNotFoundException
                    ' Another viewer removed the file meanwhile.
                Catch missing As DirectoryNotFoundException
                    ' Another viewer removed the cache directory meanwhile.
                Catch ex As IOException
                    failures.Add(New CacheCleanupFailure(entry, ex))
                Catch ex As UnauthorizedAccessException
                    failures.Add(New CacheCleanupFailure(entry, ex))
                End Try
            Next
        Next
        Return New CacheCleanupResult(deleted, 0, failures)
    End Function

    ''' <summary>Keep live sessions, recent sessions and unrecognised directories.
    ''' A PID that cannot be inspected is conservatively treated as live.</summary>
    Friend Function ClearSessions(root As String, nowUtc As Date, isLiveViewer As Func(Of Integer, Boolean)) As CacheCleanupResult
        Dim rootPrefix As String = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) & Path.DirectorySeparatorChar
        Dim sessions As String()
        Try
            sessions = Directory.GetDirectories(root)
        Catch missing As DirectoryNotFoundException
            Return CacheCleanupResult.Empty
        End Try
        Dim deleted As Integer = 0
        Dim skippedActive As Integer = 0
        Dim failures As New List(Of CacheCleanupFailure)()
        For Each session As String In sessions
            If Not Path.GetFullPath(session).StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) Then
                failures.Add(New CacheCleanupFailure(session, New IOException("Cache session is outside the cache root.")))
                Continue For
            End If
            Dim owner As Integer
            If Not ArchivePaths.TryParseSessionPid(Path.GetFileName(session), owner) Then Continue For
            If isLiveViewer(owner) Then
                skippedActive += 1
                Continue For
            End If
            Try
                If (nowUtc - Directory.GetLastWriteTimeUtc(session)).TotalHours < ArchiveTempStore.Stale_After_Hours Then
                    skippedActive += 1
                    Continue For
                End If
                If (File.GetAttributes(session) And FileAttributes.ReparsePoint) <> 0 Then
                    failures.Add(New CacheCleanupFailure(session, New IOException("Cache session is a reparse point.")))
                    Continue For
                End If
                Directory.Delete(session, recursive:=True)
                deleted += 1
            Catch missing As DirectoryNotFoundException
                ' Another viewer's orphan sweep already removed this session.
            Catch ex As IOException
                failures.Add(New CacheCleanupFailure(session, ex))
            Catch ex As UnauthorizedAccessException
                failures.Add(New CacheCleanupFailure(session, ex))
            End Try
        Next
        Return New CacheCleanupResult(deleted, skippedActive, failures)
    End Function
End Module
#End If
