#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports Xunit

''' <summary>FMSWIN-1511: stream eligibility, fallback decisions, and source contracts for remote video/audio streaming.</summary>
Public Class RemoteStreamRulesTests
    Implements IDisposable

    Private ReadOnly workDir As String
    Private ReadOnly cacheRoot As String

    Public Sub New()
        workDir = Path.Combine(Path.GetTempPath(), "fms-remote-stream-rules-" & Guid.NewGuid().ToString("N"))
        cacheRoot = Path.Combine(workDir, "remote-cache")
        Directory.CreateDirectory(cacheRoot)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Try
            If Directory.Exists(workDir) Then Directory.Delete(workDir, recursive:=True)
        Catch
        End Try
    End Sub

    Private NotInheritable Class StreamableFakeProvider
        Implements IFileSystemProvider
        Implements IStreamableReadProvider
        Implements IDisposable

        Private ReadOnly files As New Dictionary(Of String, Byte())(StringComparer.Ordinal)
        Private ReadOnly caps As ProviderCapabilities

        Friend Sub New(Optional caps As ProviderCapabilities = Nothing)
            Me.caps = If(caps, New ProviderCapabilities(needsMaterialisation:=True, supportsStreamingRead:=True))
        End Sub

        Friend Sub PutFile(remotePath As String, data As Byte())
            files(remotePath) = data
        End Sub

        Public ReadOnly Property Kind As ResourceKind Implements IFileSystemProvider.Kind
            Get
                Return ResourceKind.Sftp
            End Get
        End Property

        Public ReadOnly Property Capabilities As ProviderCapabilities Implements IFileSystemProvider.Capabilities
            Get
                Return caps
            End Get
        End Property

        Public Function ListEntries(dirPath As String, ct As CancellationToken) As IReadOnlyList(Of ResourceEntry) Implements IFileSystemProvider.ListEntries
            Dim list As New List(Of ResourceEntry)()
            For Each pair In files
                list.Add(New ResourceEntry With {
                    .FullPath = pair.Key,
                    .Name = Path.GetFileName(pair.Key.Replace("/"c, Path.DirectorySeparatorChar)),
                    .Length = pair.Value.Length,
                    .LastWriteUtc = Date.UtcNow,
                    .IsDirectory = False})
            Next
            Return list
        End Function

        Public Function TryStat(path As String, ByRef entry As ResourceEntry) As Boolean Implements IFileSystemProvider.TryStat
            Dim data As Byte() = Nothing
            If files.TryGetValue(path, data) Then
                entry = New ResourceEntry With {.FullPath = path, .Name = IO.Path.GetFileName(path), .Length = data.Length}
                Return True
            End If
            entry = Nothing
            Return False
        End Function

        Public Sub Download(remotePath As String, localPath As String, progress As IProgress(Of Long), ct As CancellationToken) Implements IFileSystemProvider.Download
            Dim data As Byte() = files(remotePath)
            File.WriteAllBytes(localPath, data)
            progress?.Report(data.Length)
        End Sub

        Public Sub Upload(localPath As String, remotePath As String, progress As IProgress(Of Long), ct As CancellationToken) Implements IFileSystemProvider.Upload
            Throw New NotSupportedException()
        End Sub

        Public Sub DeleteFile(remotePath As String) Implements IFileSystemProvider.DeleteFile
            files.Remove(remotePath)
        End Sub

        Public Sub Rename(remotePath As String, newRemotePath As String) Implements IFileSystemProvider.Rename
            Throw New NotSupportedException()
        End Sub

        Public Sub CreateDirectory(remotePath As String) Implements IFileSystemProvider.CreateDirectory
            Throw New NotSupportedException()
        End Sub

        Public Function OpenReadStream(remotePath As String, lengthHint As Long, ct As CancellationToken) As Stream Implements IStreamableReadProvider.OpenReadStream
            Return New MemoryStream(files(remotePath), writable:=False)
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
        End Sub
    End Class

    Private NotInheritable Class NoOpDriveChannel
        Implements IDriveJobChannel

        Public Function ListAsync(resourceId As String, path As String, ct As CancellationToken) As System.Threading.Tasks.Task(Of ExchangeAgentDriveJobResult) Implements IDriveJobChannel.ListAsync
            Throw New NotSupportedException()
        End Function

        Public Function FetchAsync(resourceId As String, paths As IEnumerable(Of String), directory As String, ct As CancellationToken) As System.Threading.Tasks.Task(Of ExchangeAgentDriveJobResult) Implements IDriveJobChannel.FetchAsync
            Throw New NotSupportedException()
        End Function

        Public Function JobAsync(jobId As String, waitMs As Integer, ct As CancellationToken) As System.Threading.Tasks.Task(Of ExchangeAgentDriveJobResult) Implements IDriveJobChannel.JobAsync
            Throw New NotSupportedException()
        End Function

        Public Function CancelAsync(jobId As String, ct As CancellationToken) As System.Threading.Tasks.Task(Of ExchangeAgentReply) Implements IDriveJobChannel.CancelAsync
            Throw New NotSupportedException()
        End Function
    End Class

    Private Shared Function SftpDescriptor() As ResourceDescriptor
        Return New ResourceDescriptor With {
            .Id = "r-sftp",
            .DisplayName = "NAS",
            .Kind = ResourceKind.Sftp,
            .Host = "192.168.1.50",
            .Port = 22,
            .UserName = "user",
            .RootPath = "/MOV"}
    End Function

    <Theory>
    <InlineData("movie.mp4", True)>
    <InlineData("clip.mkv", True)>
    <InlineData("demo.mov", True)>
    <InlineData("stream.webm", True)>
    <InlineData("old.avi", True)>
    <InlineData("capture.ts", True)>
    <InlineData("song.mp3", True)>
    <InlineData("track.m4a", True)>
    <InlineData("lossless.flac", True)>
    <InlineData("voice.ogg", True)>
    <InlineData("sample.wav", True)>
    <InlineData("call.opus", True)>
    <InlineData("secret.fd-sec", False)>
    <InlineData("video.mp4.fd-sec", False)>
    <InlineData("archive.zip", False)>
    <InlineData("archive.rar", False)>
    <InlineData("comic.cbz", False)>
    <InlineData("photo.jpg", False)>
    <InlineData("pic.png", False)>
    <InlineData("anim.webp", False)>
    <InlineData("loop.gif", False)>
    <InlineData("doc.pdf", False)>
    <InlineData("book.epub", False)>
    <InlineData("notes.txt", False)>
    <InlineData("page.html", False)>
    <InlineData("list.m3u8", False)>
    <InlineData("", False)>
    Public Sub IsStreamableMediaKind_accepts_only_video_and_audio(fileName As String, expected As Boolean)
        Assert.Equal(expected, RemoteStreamRules.IsStreamableMediaKind(fileName))
    End Sub

    <Theory>
    <InlineData(True, False, True, "video.mp4", True)>
    <InlineData(True, False, True, "track.mp3", True)>
    <InlineData(True, True, True, "video.mp4", False)>
    <InlineData(True, False, False, "video.mp4", False)>
    <InlineData(False, False, True, "video.mp4", False)>
    <InlineData(False, False, False, "video.mp4", False)>
    <InlineData(True, False, True, "photo.jpg", False)>
    <InlineData(True, False, True, "doc.pdf", False)>
    <InlineData(True, False, True, "clip.mp4.fd-sec", False)>
    <InlineData(True, False, True, "pack.zip", False)>
    Public Sub ShouldStream_matches_pure_decision_matrix(needsMaterialisation As Boolean,
                                                        isCached As Boolean,
                                                        canStreamRead As Boolean,
                                                        fileName As String,
                                                        expected As Boolean)
        Assert.Equal(expected, RemoteStreamRules.ShouldStream(needsMaterialisation, isCached, canStreamRead, fileName))
    End Sub

    <Fact>
    Public Sub ShouldStream_session_handles_streamable_cached_non_media_drive_smb_local_and_disposed()
        Dim streamProvider As New StreamableFakeProvider()
        streamProvider.PutFile("/MOV/clip.mp4", New Byte(127) {})
        streamProvider.PutFile("/MOV/song.mp3", New Byte(127) {})
        streamProvider.PutFile("/MOV/photo.jpg", New Byte(127) {})
        streamProvider.PutFile("/MOV/doc.pdf", New Byte(127) {})
        streamProvider.PutFile("/MOV/notes.txt", New Byte(127) {})
        streamProvider.PutFile("/MOV/pack.zip", New Byte(127) {})
        streamProvider.PutFile("/MOV/secret.fd-sec", New Byte(127) {})

        Using session As New ResourceSession(SftpDescriptor(), streamProvider, RemoteCacheStore.CreateSessionUnder(cacheRoot), 1024L * 1024L)
            session.LoadListing("/MOV", CancellationToken.None)
            Dim byName = session.Entries.ToDictionary(Function(e) e.Name, Function(e) e.LocalPath, StringComparer.OrdinalIgnoreCase)

            Assert.True(RemoteStreamRules.ShouldStream(session, byName("clip.mp4")))
            Assert.True(RemoteStreamRules.ShouldStream(session, byName("song.mp3")))
            Assert.False(RemoteStreamRules.ShouldStream(session, byName("photo.jpg")))
            Assert.False(RemoteStreamRules.ShouldStream(session, byName("doc.pdf")))
            Assert.False(RemoteStreamRules.ShouldStream(session, byName("notes.txt")))
            Assert.False(RemoteStreamRules.ShouldStream(session, byName("pack.zip")))
            Assert.False(RemoteStreamRules.ShouldStream(session, byName("secret.fd-sec")))
            Assert.False(RemoteStreamRules.ShouldStream(session, Path.Combine(workDir, "foreign.mp4")))
            Assert.False(RemoteStreamRules.ShouldStream(Nothing, byName("clip.mp4")))

            Assert.Equal(EnsureLocalOutcome.Ready, session.TryEnsureLocal(byName("clip.mp4")))
            Assert.False(RemoteStreamRules.ShouldStream(session, byName("clip.mp4")))

            session.Dispose()
            Assert.False(RemoteStreamRules.ShouldStream(session, byName("song.mp3")))
        End Using

        ' Non-streamable materialising provider falls back to download question for large files.
        Dim nonStreamProvider As New ResourceTestProvider(Path.Combine(workDir, "nonstream"))
        nonStreamProvider.PutFile("/MOV/big.mp4", New Byte(511) {})
        Using session As New ResourceSession(SftpDescriptor(), nonStreamProvider, RemoteCacheStore.CreateSessionUnder(cacheRoot), 1024L * 1024L)
            session.AskFromBytes = 256
            session.LoadListing("/MOV", CancellationToken.None)
            Dim pathBig As String = session.Entries(0).LocalPath
            Dim declined As Boolean
            Assert.False(RemoteStreamRules.ShouldStream(session, pathBig))
            Assert.True(session.DownloadNeedsConsent(pathBig, declined))
            Assert.False(declined)
        End Using

        ' Drive provider does not advertise streaming.
        Using driveSession As New ResourceSession(SftpDescriptor(), New DriveProvider(New NoOpDriveChannel(), "rid"), RemoteCacheStore.CreateSessionUnder(cacheRoot), 1024L * 1024L)
            Assert.False(RemoteStreamRules.ShouldStream(driveSession, Path.Combine(driveSession.SessionDir, "00000_big.mp4")))
        End Using

        ' Local/SMB-style direct-path provider never streams through remote cache.
        Dim localDir As String = Path.Combine(workDir, "local")
        Directory.CreateDirectory(localDir)
        File.WriteAllBytes(Path.Combine(localDir, "clip.mp4"), New Byte(63) {})
        Using localSession As New ResourceSession(Nothing, New LocalProvider(Function() False), "", 0)
            localSession.LoadListing(localDir, CancellationToken.None)
            Assert.False(RemoteStreamRules.ShouldStream(localSession, localSession.Entries(0).LocalPath))
        End Using

        Using smb As New SmbProvider(New ResourceDescriptor With {.Id = "smb", .Kind = ResourceKind.Smb, .RootPath = "\\server\share"}, Nothing)
            Assert.False(smb.Capabilities.NeedsMaterialisation)
            Assert.False(smb.Capabilities.SupportsStreamingRead)
        End Using
    End Sub

    <Fact>
    Public Sub Viewer_wiring_keeps_stream_input_safe_disposal_and_fetch_guard()
        Dim src As String = SourceDir()
        Dim videoPlayer As String = File.ReadAllText(Path.Combine(src, "Main_Form.VideoPlayer.vb"))
        Dim mediaLoading As String = File.ReadAllText(Path.Combine(src, "Main_Form.MediaLoading.vb"))

        Assert.Contains("If RemoteStreamInputFor(file_Path) IsNot Nothing Then Return True", videoPlayer)
        Assert.Contains("Dim remote_Input As LibVLCSharp.Shared.StreamMediaInput = RemoteStreamInputFor(file_Path)", videoPlayer)
        Assert.Contains("DisposeRemoteStreamNow()", videoPlayer)
        Assert.Contains("Dim remoteHandle As IDisposable = DetachRemoteStreamHandle()", videoPlayer)
        Assert.Contains("remoteHandle?.Dispose()", videoPlayer)
        Assert.Contains("IsRemoteStreamReadyFor(video_File_Path) OrElse IsUncachedRemoteEntry(video_File_Path)", videoPlayer)

        Dim ensureAt As Integer = mediaLoading.IndexOf("EnsureEntryLocal(Current_File_Name)", StringComparison.Ordinal)
        Dim checkAt As Integer = mediaLoading.IndexOf("AndAlso Not File.Exists(Current_File_Name) Then", ensureAt, StringComparison.Ordinal)
        Assert.True(ensureAt >= 0)
        Assert.True(checkAt > ensureAt)
        Assert.Contains("AndAlso Not entry_Streamed AndAlso", mediaLoading)
    End Sub

    Private Shared Function SourceDir() As String
        Dim dir As New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            Dim candidate As String = Path.Combine(dir.FullName, "src", "Main_Form.RemoteStream.vb")
            If File.Exists(candidate) Then Return Path.GetDirectoryName(candidate)
            dir = dir.Parent
        End While
        Throw New FileNotFoundException("src/Main_Form.RemoteStream.vb not found above " & AppContext.BaseDirectory)
    End Function

End Class

<Collection("ResourceRouting")>
Public Class RemoteStreamRoutingTests
    Implements IDisposable

    Private ReadOnly workDir As String

    Public Sub New()
        workDir = Path.Combine(Path.GetTempPath(), "fms-remote-stream-routing-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(workDir)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Try
            If Directory.Exists(workDir) Then Directory.Delete(workDir, recursive:=True)
        Catch
        End Try
    End Sub

    <Fact>
    Public Sub Copy_move_and_delete_route_uncached_remote_video_without_materialising_cache()
        Dim slot As New ResourceSessionSlot()
        Dim provider As New ResourceTestProvider(Path.Combine(workDir, "remote"))
        provider.PutFile("/MOV/a.mp4", Enumerable.Repeat(CByte(3), 256).ToArray())
        provider.PutFile("/MOV/b.mp4", Enumerable.Repeat(CByte(5), 256).ToArray())
        provider.PutFile("/MOV/c.mp4", Enumerable.Repeat(CByte(7), 256).ToArray())
        Dim sessionDir As String = RemoteCacheStore.CreateSessionUnder(Path.Combine(workDir, "cache"))
        Try
            Dim session As New ResourceSession(
                New ResourceDescriptor With {.Id = "r", .Kind = ResourceKind.Sftp, .Host = "h", .RootPath = "/MOV"},
                provider, sessionDir, 1024L * 1024L)
            session.LoadListing("/MOV", CancellationToken.None)
            slot.Enter(session)

            Dim byName = session.Entries.ToDictionary(Function(e) e.Name, Function(e) e.LocalPath, StringComparer.OrdinalIgnoreCase)
            Dim outDir As String = Path.Combine(workDir, "out")
            Directory.CreateDirectory(outDir)

            Assert.False(File.Exists(byName("a.mp4")))
            FileManager.CopyFile(byName("a.mp4"), Path.Combine(outDir, "a.mp4"))
            Assert.Equal(256L, New FileInfo(Path.Combine(outDir, "a.mp4")).Length)
            Assert.False(File.Exists(byName("a.mp4")))
            Assert.Equal(0L, session.MaterialisedBytes)

            Assert.False(File.Exists(byName("b.mp4")))
            FileManager.MoveFile(byName("b.mp4"), Path.Combine(outDir, "b.mp4"))
            Assert.Equal(256L, New FileInfo(Path.Combine(outDir, "b.mp4")).Length)
            Assert.False(File.Exists(provider.BackingPath("/MOV/b.mp4")))
            Assert.False(File.Exists(byName("b.mp4")))
            Assert.Equal(0L, session.MaterialisedBytes)

            Assert.False(File.Exists(byName("c.mp4")))
            FileManager.DeleteFile(byName("c.mp4"))
            Assert.False(File.Exists(provider.BackingPath("/MOV/c.mp4")))
            Assert.Equal(0L, session.MaterialisedBytes)
        Finally
            slot.Leave()
        End Try
    End Sub

End Class
#End If
