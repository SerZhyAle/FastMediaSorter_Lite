#If Not NETFRAMEWORK Then
Option Strict On

''' <summary>
''' Pure eligibility rules for streaming remote video and audio directly through LibVLC
''' StreamMediaInput without writing the file into remote-cache (FMSWIN-1511).
''' </summary>
Friend NotInheritable Class RemoteStreamRules

    Private Sub New()
    End Sub

    ''' <summary>True only for video and audio extensions. Excludes .fd-sec containers,
    ''' archives, still images, books/PDF, documents/text, playlists/streams and unknown kinds.</summary>
    Friend Shared Function IsStreamableMediaKind(fileNameOrPath As String) As Boolean
        If String.IsNullOrWhiteSpace(fileNameOrPath) Then Return False
        Dim kind As MediaKind = MediaKindClassifier.KindOf(fileNameOrPath)
        Return kind = MediaKind.Video OrElse kind = MediaKind.Audio
    End Function

    ''' <summary>Pure eligibility predicate: stream when the provider materialises, the file
    ''' is not already cached locally, the session can stream-read it, and its extension is
    ''' video or audio.</summary>
    Friend Shared Function ShouldStream(needsMaterialisation As Boolean,
                                        isCached As Boolean,
                                        canStreamRead As Boolean,
                                        fileNameOrPath As String) As Boolean
        Return needsMaterialisation AndAlso Not isCached AndAlso canStreamRead AndAlso IsStreamableMediaKind(fileNameOrPath)
    End Function

    ''' <summary>Session-backed eligibility check for an entry path owned by <paramref name="session"/>.</summary>
    Friend Shared Function ShouldStream(session As ResourceSession, filePath As String) As Boolean
        If session Is Nothing OrElse String.IsNullOrEmpty(filePath) OrElse Not session.NeedsMaterialisation Then Return False
        Dim entry As ResourceEntry = session.EntryAt(filePath)
        If entry Is Nothing Then Return False
        If Not session.CanStreamRead(filePath) Then Return False
        Dim candidate As String = If(String.IsNullOrEmpty(entry.Name), filePath, entry.Name)
        Return IsStreamableMediaKind(candidate)
    End Function

End Class
#End If
