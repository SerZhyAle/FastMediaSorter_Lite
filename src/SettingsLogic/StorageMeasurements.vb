#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization

' FMSWIN-0393 specs/20 slice 20-A3a: the five cache sizes and the five clear actions of the page `storage`, copied from
' the measure and clear lambdas of Table_Form.ExpandedSettings.vb :654-696 and Megabytes :1078. Pure: no grid, no label,
' no window. Table_Form.ExpandedSettings.vb is NOT edited here (the old form calls these members at 20-A6). This file
' names no type that Lite.Tests does not link: the live folders (ThumbnailCacheStore, OcrPaths, ..) are handed in as a
' CacheLocations filled by CacheLocationsLive.vb, which Lite.Tests does not link.

''' <summary>
''' Where each cache of the page `storage` lives, plus the "is this viewer process alive" probe the two session
''' caches need. A plain value holder; the product fills it from <c>CacheLocationsLive.Current()</c>, a fact fills it
''' with a temp folder.
''' </summary>
Friend NotInheritable Class CacheLocations

    ''' <summary>The decode cache folder (<c>DecodeCacheStore.CacheDir()</c>).</summary>
    Friend Property DecodeDir As String = String.Empty

    ''' <summary>The decode cache file pattern (<c>DecodeCacheKey.File_Pattern</c>).</summary>
    Friend Property DecodePattern As String = String.Empty

    ''' <summary>The thumbnail cache folder (<c>ThumbnailCacheStore.DefaultDirectory()</c>).</summary>
    Friend Property ThumbnailDir As String = String.Empty

    ''' <summary>The thumbnail cache file pattern (<c>ThumbnailCacheKey.File_Pattern</c>).</summary>
    Friend Property ThumbnailPattern As String = String.Empty

    ''' <summary>The OCR result cache folder (<c>OcrPaths.OcrCacheDir()</c>); its files are <c>*.json</c>.</summary>
    Friend Property OcrDir As String = String.Empty

    ''' <summary>The archive session root (<c>ArchivePaths.CacheRoot()</c>).</summary>
    Friend Property ArchiveRoot As String = String.Empty

    ''' <summary>The remote-resource session root (<c>RemoteCachePaths.CacheRoot()</c>).</summary>
    Friend Property RemoteRoot As String = String.Empty

    ''' <summary>True when the process id belongs to a live viewer (a session of a live viewer is kept). Nothing
    ''' means "no process is live".</summary>
    Friend Property IsLiveProcess As Func(Of Integer, Boolean)

End Class

''' <summary>
''' The measure, clear, confirm and done texts of the five caches of the page `storage` (<c>decode_cache_clear</c>,
''' <c>thumb_cache_clear</c>, <c>ocr_cache_clear</c>, <c>archive_cache_clear</c>, <c>remote_cache_clear</c>), and the
''' megabyte formatter of their usage label. Synchronous, as the old form: the page runs the measure off the UI thread.
''' </summary>
Friend NotInheritable Class StorageMeasurements

    Friend Const DecodeId As String = "decode_cache_clear"
    Friend Const ThumbId As String = "thumb_cache_clear"
    Friend Const OcrId As String = "ocr_cache_clear"
    Friend Const ArchiveId As String = "archive_cache_clear"
    Friend Const RemoteId As String = "remote_cache_clear"

    Private Sub New()
    End Sub

    ''' <summary>The bytes the cache occupies now. An unknown id throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    Friend Shared Function Bytes(cacheId As String, where As CacheLocations) As Long
        If where Is Nothing Then Throw New ArgumentNullException(NameOf(where))
        Select Case cacheId
            Case DecodeId
                Return CacheUsageMeasure.FlatBytes(where.DecodeDir, where.DecodePattern)
            Case ThumbId
                Return CacheUsageMeasure.FlatBytes(where.ThumbnailDir, where.ThumbnailPattern)
            Case OcrId
                Return CacheUsageMeasure.FlatBytes(where.OcrDir, "*.json")
            Case ArchiveId
                Return CacheUsageMeasure.TreeBytes(where.ArchiveRoot)
            Case RemoteId
                Return CacheUsageMeasure.TreeBytes(where.RemoteRoot)
            Case Else
                Throw New ArgumentOutOfRangeException(NameOf(cacheId), cacheId, "Unknown cache id.")
        End Select
    End Function

    ''' <summary>Empties the cache and returns the structured cleanup summary. The OCR cache clears through the two
    ''' delegates (the disk cache, then the in-memory result cache of the viewer, which this file cannot name); the other
    ''' four go through CacheMaintenance. An unknown id throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    Friend Shared Function Clear(cacheId As String, where As CacheLocations,
                                 clearOcrDisk As Func(Of CacheCleanupResult),
                                 clearOcrMemory As Action) As CacheCleanupResult
        If where Is Nothing Then Throw New ArgumentNullException(NameOf(where))
        Select Case cacheId
            Case DecodeId
                Return CacheMaintenance.ClearFiles(where.DecodeDir, where.DecodePattern)
            Case ThumbId
                Return CacheMaintenance.ClearFiles(where.ThumbnailDir, where.ThumbnailPattern, "*.tmp")
            Case OcrId
                Dim result As CacheCleanupResult = CacheCleanupResult.Empty
                If clearOcrDisk IsNot Nothing Then
                    Dim diskResult As CacheCleanupResult = clearOcrDisk()
                    If diskResult IsNot Nothing Then result = diskResult
                End If
                If clearOcrMemory IsNot Nothing Then clearOcrMemory()
                Return result
            Case ArchiveId
                Return CacheMaintenance.ClearSessions(where.ArchiveRoot, Date.UtcNow, LiveProbe(where))
            Case RemoteId
                Return CacheMaintenance.ClearSessions(where.RemoteRoot, Date.UtcNow, LiveProbe(where))
            Case Else
                Throw New ArgumentOutOfRangeException(NameOf(cacheId), cacheId, "Unknown cache id.")
        End Select
    End Function

    Private Shared Function LiveProbe(where As CacheLocations) As Func(Of Integer, Boolean)
        Dim probe As Func(Of Integer, Boolean) = where.IsLiveProcess
        If probe Is Nothing Then Return Function(pid As Integer) False
        Return probe
    End Function

    ''' <summary>The question before the clear (the Russian key of the old form).</summary>
    Friend Shared Function ConfirmText(cacheId As String) As String
        Select Case cacheId
            Case DecodeId
                Return Localization.T("Удалить сохранённые результаты декодирования? Сами изображения не изменятся.")
            Case ThumbId
                Return Localization.T("Очистить кэш миниатюр?")
            Case OcrId
                Return Localization.T("Удалить сохранённые результаты распознавания? Настройки OCR не изменятся.")
            Case ArchiveId
                Return Localization.T("Удалить временные копии записей архивов? Открытые архивы продолжат работать.")
            Case RemoteId
                Return Localization.T("Удалить временные копии файлов сетевых ресурсов? Активные подключения не пострадают.")
            Case Else
                Throw New ArgumentOutOfRangeException(NameOf(cacheId), cacheId, "Unknown cache id.")
        End Select
    End Function

    ''' <summary>The line after a successful clear.</summary>
    Friend Shared Function DoneText(cacheId As String) As String
        Select Case cacheId
            Case DecodeId
                Return Localization.T("Кэш декодирования очищен.")
            Case ThumbId
                Return Localization.T("Кэш миниатюр очищен.")
            Case OcrId
                Return Localization.T("Сохранённые результаты распознавания удалены.")
            Case ArchiveId
                Return Localization.T("Временные копии архивов удалены.")
            Case RemoteId
                Return Localization.T("Временные копии файлов сетевых ресурсов удалены.")
            Case Else
                Throw New ArgumentOutOfRangeException(NameOf(cacheId), cacheId, "Unknown cache id.")
        End Select
    End Function

    ''' <summary>The notification line after an explicit clear, reporting complete deletion, retained active sessions,
    ''' partial failures, or total failure honestly (STORAGE-MANAGEMENT 0.1 section 2.4 rule 3).</summary>
    Friend Shared Function OutcomeText(cacheId As String, result As CacheCleanupResult) As String
        Dim done As String = DoneText(cacheId)
        If result Is Nothing OrElse result.IsComplete Then Return done
        If result.HasFailures Then
            Dim reason As String = FailureText.Describe(result.Failures(0).Cause)
            If result.HasSkippedActive Then
                Return Localization.TF("Очищено частично: удалено {0}, активных сеансов оставлено {1}, не удалось удалить {2}. {3}",
                                       result.DeletedCount, result.SkippedActiveCount, result.FailedCount, reason)
            End If
            If result.DeletedCount > 0 Then
                Return Localization.TF("Очищено частично: удалено {0}, не удалось удалить {1}. {2}",
                                       result.DeletedCount, result.FailedCount, reason)
            End If
            Return Localization.TF("Не удалось очистить ({0}): {1}", result.FailedCount, reason)
        End If
        If result.DeletedCount > 0 Then
            Return Localization.TF("Удалено: {0}. Активных сеансов оставлено: {1}.",
                                   result.DeletedCount, result.SkippedActiveCount)
        End If
        Return Localization.TF("Ничего не удалено: активных сеансов оставлено {0}.", result.SkippedActiveCount)
    End Function

    ''' <summary>Bytes as megabytes with one decimal in the current culture (the usage label's number).</summary>
    Friend Shared Function Megabytes(bytes As Long) As String
        Return (bytes / 1048576.0R).ToString("0.0", CultureInfo.CurrentCulture)
    End Function

End Class
#End If
