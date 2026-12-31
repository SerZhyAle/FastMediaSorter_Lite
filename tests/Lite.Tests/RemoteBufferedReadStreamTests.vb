#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

Public Class RemoteBufferedReadStreamTests
    Implements IDisposable

    Private ReadOnly workDir As String
    Private ReadOnly cacheRoot As String

    Public Sub New()
        workDir = Path.Combine(Path.GetTempPath(), "fms-stream-tests-" & Guid.NewGuid().ToString("N"))
        cacheRoot = Path.Combine(workDir, "remote-cache")
        Directory.CreateDirectory(cacheRoot)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Try
            If Directory.Exists(workDir) Then Directory.Delete(workDir, recursive:=True)
        Catch
        End Try
    End Sub

    Private Shared Function MakePattern(length As Integer) As Byte()
        Dim data(length - 1) As Byte
        For i As Integer = 0 To length - 1
            data(i) = CByte((i * 37 + 13) And &HFF)
        Next
        Return data
    End Function

    Private NotInheritable Class FakeRandomAccessSource
        Implements IRandomAccessReadSource

        Private ReadOnly payload As Byte()
        Private ReadOnly maxChunk As Integer
        Private ReadOnly events As List(Of String)
        Friend ReadCalls As Integer
        Friend Disposed As Boolean

        Friend Sub New(payload As Byte(), Optional maxChunk As Integer = Integer.MaxValue, Optional events As List(Of String) = Nothing)
            Me.payload = payload
            Me.maxChunk = maxChunk
            Me.events = events
        End Sub

        Public ReadOnly Property Length As Long Implements IRandomAccessReadSource.Length
            Get
                Return payload.Length
            End Get
        End Property

        Public Function ReadAt(position As Long, buffer As Byte(), offset As Integer, count As Integer, ct As CancellationToken) As Integer Implements IRandomAccessReadSource.ReadAt
            ct.ThrowIfCancellationRequested()
            ReadCalls += 1
            If position >= payload.Length OrElse count <= 0 Then Return 0
            Dim available As Integer = CInt(Math.Min(Math.Min(CLng(count), CLng(maxChunk)), payload.Length - position))
            Array.Copy(payload, CInt(position), buffer, offset, available)
            Return available
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            Disposed = True
            events?.Add("source")
        End Sub
    End Class

    Private NotInheritable Class TrackingDisposable
        Implements IDisposable

        Private ReadOnly label As String
        Private ReadOnly events As List(Of String)
        Friend DisposeCount As Integer

        Friend Sub New(label As String, Optional events As List(Of String) = Nothing)
            Me.label = label
            Me.events = events
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            DisposeCount += 1
            events?.Add(label)
        End Sub
    End Class

    Private NotInheritable Class TrackingStream
        Inherits MemoryStream

        Private ReadOnly label As String
        Private ReadOnly events As List(Of String)
        Friend Disposed As Boolean

        Friend Sub New(data As Byte(), Optional label As String = "", Optional events As List(Of String) = Nothing)
            MyBase.New(data, writable:=False)
            Me.label = label
            Me.events = events
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If Not Disposed Then
                Disposed = True
                If label.Length > 0 Then events?.Add(label)
            End If
            MyBase.Dispose(disposing)
        End Sub
    End Class

    Private NotInheritable Class StreamableFakeProvider
        Implements IFileSystemProvider
        Implements IStreamableReadProvider
        Implements IDisposable

        Private ReadOnly files As New Dictionary(Of String, Byte())(StringComparer.Ordinal)
        Private ReadOnly caps As ProviderCapabilities
        Private ReadOnly events As List(Of String)
        Friend ProviderDisposed As Boolean
        Friend OpenException As Exception
        Friend OpenCalls As Integer
        Friend DownloadCalls As Integer

        Friend Sub New(Optional caps As ProviderCapabilities = Nothing, Optional events As List(Of String) = Nothing)
            Me.caps = If(caps, New ProviderCapabilities(needsMaterialisation:=True, supportsStreamingRead:=True))
            Me.events = events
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
            DownloadCalls += 1
            Dim data As Byte() = files(remotePath)
            File.WriteAllBytes(localPath, data)
            progress?.Report(data.Length)
        End Sub

        Public Sub Upload(localPath As String, remotePath As String, progress As IProgress(Of Long), ct As CancellationToken) Implements IFileSystemProvider.Upload
            Throw New NotSupportedException()
        End Sub

        Public Sub DeleteFile(remotePath As String) Implements IFileSystemProvider.DeleteFile
            Throw New NotSupportedException()
        End Sub

        Public Sub Rename(remotePath As String, newRemotePath As String) Implements IFileSystemProvider.Rename
            Throw New NotSupportedException()
        End Sub

        Public Sub CreateDirectory(remotePath As String) Implements IFileSystemProvider.CreateDirectory
            Throw New NotSupportedException()
        End Sub

        Public Function OpenReadStream(remotePath As String, lengthHint As Long, ct As CancellationToken) As Stream Implements IStreamableReadProvider.OpenReadStream
            OpenCalls += 1
            ct.ThrowIfCancellationRequested()
            If OpenException IsNot Nothing Then Throw OpenException
            Dim inner As New TrackingStream(files(remotePath), "inner", events)
            Return New RemoteBufferedReadStream(inner, lengthHint, 256, ct)
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            If Not ProviderDisposed Then
                ProviderDisposed = True
                events?.Add("provider")
            End If
        End Sub
    End Class

    Private NotInheritable Class NoOpDriveChannel
        Implements IDriveJobChannel

        Public Function ListAsync(resourceId As String, path As String, ct As CancellationToken) As Task(Of ExchangeAgentDriveJobResult) Implements IDriveJobChannel.ListAsync
            Throw New NotSupportedException()
        End Function

        Public Function FetchAsync(resourceId As String, paths As IEnumerable(Of String), directory As String, ct As CancellationToken) As Task(Of ExchangeAgentDriveJobResult) Implements IDriveJobChannel.FetchAsync
            Throw New NotSupportedException()
        End Function

        Public Function JobAsync(jobId As String, waitMs As Integer, ct As CancellationToken) As Task(Of ExchangeAgentDriveJobResult) Implements IDriveJobChannel.JobAsync
            Throw New NotSupportedException()
        End Function

        Public Function CancelAsync(jobId As String, ct As CancellationToken) As Task(Of ExchangeAgentReply) Implements IDriveJobChannel.CancelAsync
            Throw New NotSupportedException()
        End Function
    End Class

    Private Shared Function TestDescriptor() As ResourceDescriptor
        Return New ResourceDescriptor With {
            .Id = "r-stream",
            .DisplayName = "NAS",
            .Kind = ResourceKind.Sftp,
            .Host = "192.168.1.50",
            .Port = 22,
            .UserName = "user",
            .RootPath = "/MOV"}
    End Function

    <Fact>
    Public Sub Sequential_reads_return_exact_bytes_and_use_readahead_cache_hits()
        Dim payload As Byte() = MakePattern(1024)
        Dim source As New FakeRandomAccessSource(payload)
        Using stream As New RemoteBufferedReadStream(source, windowSize:=256)
            Dim result As New MemoryStream()
            Dim chunk(63) As Byte
            Dim read As Integer
            Do
                read = stream.Read(chunk, 0, chunk.Length)
                If read > 0 Then result.Write(chunk, 0, read)
            Loop While read > 0

            Assert.Equal(payload, result.ToArray())
            Assert.Equal(CLng(payload.Length), stream.Position)
            Assert.Equal(0, stream.Read(chunk, 0, chunk.Length))
            Assert.Equal(4, source.ReadCalls)
        End Using
    End Sub

    <Fact>
    Public Sub Random_forward_and_backward_seeks_return_exact_bytes_and_hit_cached_window()
        Dim payload As Byte() = MakePattern(1024)
        Dim source As New FakeRandomAccessSource(payload)
        Using stream As New RemoteBufferedReadStream(source, windowSize:=256)
            Dim buf(31) As Byte
            Assert.Equal(512L, stream.Seek(512, SeekOrigin.Begin))
            Assert.Equal(32, stream.Read(buf, 0, buf.Length))
            Assert.Equal(payload.Skip(512).Take(32).ToArray(), buf)
            Assert.Equal(1, source.ReadCalls)

            ' Backward seek inside the cached window [512, 768) triggers no extra backing read.
            Assert.Equal(520L, stream.Seek(-24, SeekOrigin.Current))
            Assert.Equal(32, stream.Read(buf, 0, buf.Length))
            Assert.Equal(payload.Skip(520).Take(32).ToArray(), buf)
            Assert.Equal(1, source.ReadCalls)

            ' Forward seek inside the cached window [512, 768) also hits cache.
            Assert.Equal(700L, stream.Seek(700, SeekOrigin.Begin))
            Assert.Equal(32, stream.Read(buf, 0, buf.Length))
            Assert.Equal(payload.Skip(700).Take(32).ToArray(), buf)
            Assert.Equal(1, source.ReadCalls)

            ' Seek from End outside cached window reads exact trailing bytes.
            Assert.Equal(992L, stream.Seek(-32, SeekOrigin.End))
            Assert.Equal(32, stream.Read(buf, 0, buf.Length))
            Assert.Equal(payload.Skip(992).Take(32).ToArray(), buf)
            Assert.Equal(2, source.ReadCalls)
        End Using
    End Sub

    <Fact>
    Public Sub Seek_past_eof_is_legal_and_reads_zero_while_negative_seek_throws()
        Dim payload As Byte() = MakePattern(128)
        Dim source As New FakeRandomAccessSource(payload)
        Using stream As New RemoteBufferedReadStream(source, windowSize:=64)
            Dim buf(15) As Byte
            Assert.Equal(256L, stream.Seek(256, SeekOrigin.Begin))
            Assert.Equal(0, stream.Read(buf, 0, buf.Length))
            Assert.Equal(0, source.ReadCalls)

            Assert.Equal(144L, stream.Seek(16, SeekOrigin.End))
            Assert.Equal(0, stream.Read(buf, 0, buf.Length))
            Assert.Equal(0, source.ReadCalls)

            Assert.Throws(Of IOException)(Function() stream.Seek(-1, SeekOrigin.Begin))
        End Using
    End Sub

    <Fact>
    Public Sub Short_backing_reads_are_stitched_into_full_caller_read()
        Dim payload As Byte() = MakePattern(500)
        Dim source As New FakeRandomAccessSource(payload, maxChunk:=17)
        Using stream As New RemoteBufferedReadStream(source, windowSize:=128)
            Dim buf(199) As Byte
            Assert.Equal(200, stream.Read(buf, 0, buf.Length))
            Assert.Equal(payload.Take(200).ToArray(), buf)
            Assert.Equal(200L, stream.Position)
        End Using
    End Sub

    <Fact>
    Public Sub Cancelled_token_stops_reads_and_async_reads()
        Dim payload As Byte() = MakePattern(256)
        Dim source As New FakeRandomAccessSource(payload)
        Using cts As New CancellationTokenSource()
            cts.Cancel()
            Using stream As New RemoteBufferedReadStream(source, windowSize:=64, cancellationToken:=cts.Token)
                Dim buf(15) As Byte
                Assert.Throws(Of OperationCanceledException)(Function() stream.Read(buf, 0, buf.Length))
            End Using
        End Using

        Using cts As New CancellationTokenSource()
            cts.Cancel()
            Using stream As New RemoteBufferedReadStream(source, windowSize:=64)
                Dim buf(15) As Byte
                Assert.ThrowsAny(Of OperationCanceledException)(Sub() stream.ReadAsync(buf, 0, buf.Length, cts.Token).GetAwaiter().GetResult())
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Dispose_closes_backing_source_before_lease_and_is_idempotent()
        Dim events As New List(Of String)()
        Dim source As New FakeRandomAccessSource(MakePattern(64), events:=events)
        Dim lease As New TrackingDisposable("lease", events)
        Dim stream As New RemoteBufferedReadStream(source, windowSize:=32, lease:=lease)
        stream.Dispose()
        stream.Dispose()

        Assert.Equal(New String() {"source", "lease"}, events.ToArray())
        Assert.Equal(1, lease.DisposeCount)
        Assert.False(stream.CanRead)
        Assert.False(stream.CanSeek)
        Assert.Throws(Of ObjectDisposedException)(Function() stream.Read(New Byte(7) {}, 0, 8))
        Assert.Throws(Of ObjectDisposedException)(Function() stream.Seek(0, SeekOrigin.Begin))
    End Sub

    <Fact>
    Public Sub Stream_constructor_buffers_reads_and_respects_leaveOpen()
        Dim payload As Byte() = MakePattern(256)
        Dim leaveOpenBacking As New TrackingStream(payload)
        Using stream As New RemoteBufferedReadStream(leaveOpenBacking, windowSize:=64, leaveOpen:=True)
            Assert.False(stream.CanWrite)
            Assert.Throws(Of NotSupportedException)(Sub() stream.Write(New Byte(3) {}, 0, 4))
            Assert.Throws(Of NotSupportedException)(Sub() stream.SetLength(10))
            Dim buf(31) As Byte
            Assert.Equal(32, stream.Read(buf, 0, buf.Length))
            Assert.Equal(payload.Take(32).ToArray(), buf)
        End Using
        Assert.False(leaveOpenBacking.Disposed)
        leaveOpenBacking.Dispose()

        Dim ownedBacking As New TrackingStream(payload)
        Using stream As New RemoteBufferedReadStream(ownedBacking, windowSize:=64, leaveOpen:=False)
            Dim buf(15) As Byte
            Assert.Equal(16, stream.Read(buf, 0, buf.Length))
        End Using
        Assert.True(ownedBacking.Disposed)
    End Sub

    <Fact>
    Public Sub Provider_capabilities_advertise_streaming_on_sftp_only_and_policy_preserves_it()
        Dim roDesc As New ResourceDescriptor With {.Id = "ro", .Kind = ResourceKind.Sftp, .Host = "127.0.0.1", .Port = 22, .UserName = "u", .RootPath = "/", .ReadOnlyHint = True}
        Dim rwDesc As New ResourceDescriptor With {.Id = "rw", .Kind = ResourceKind.Sftp, .Host = "127.0.0.1", .Port = 22, .UserName = "u", .RootPath = "/", .ReadOnlyHint = False}
        Using roSftp As New SftpProvider(roDesc, "p", Nothing),
              rwSftp As New SftpProvider(rwDesc, "p", Nothing),
              smb As New SmbProvider(New ResourceDescriptor With {.Id = "smb", .Kind = ResourceKind.Smb, .RootPath = "\\server\share"}, Nothing)
            Assert.True(roSftp.Capabilities.SupportsStreamingRead)
            Assert.True(rwSftp.Capabilities.SupportsStreamingRead)
            Assert.IsAssignableFrom(Of IStreamableReadProvider)(roSftp)
            Assert.IsAssignableFrom(Of IStreamableReadProvider)(rwSftp)

            Assert.False(smb.Capabilities.SupportsStreamingRead)
            Assert.False(smb.Capabilities.NeedsMaterialisation)
        End Using

        Dim local As New LocalProvider(Function() False)
        Assert.False(local.Capabilities.SupportsStreamingRead)
        Assert.False(local.Capabilities.NeedsMaterialisation)

        Dim drive As New DriveProvider(New NoOpDriveChannel(), "rid")
        Assert.False(drive.Capabilities.SupportsStreamingRead)
        Assert.True(drive.Capabilities.NeedsMaterialisation)

        Dim baseCaps As New ProviderCapabilities(canWrite:=True, canDelete:=True, canRename:=True, canCreateFolder:=True, needsMaterialisation:=True, supportsStreamingRead:=True)
        Assert.True(New ResourceRootPolicy("r1", "p1", "/ro", readOnlyRaw:=True).DeriveCapabilities(baseCaps).SupportsStreamingRead)
        Assert.True(New ResourceRootPolicy("r2", "p1", "/rw", readOnlyRaw:=False).DeriveCapabilities(baseCaps).SupportsStreamingRead)
        Assert.True(New ResourceRootPolicy("r3", "p1", "/pin", hasPin:=True).DeriveCapabilities(baseCaps).SupportsStreamingRead)
    End Sub

    <Fact>
    Public Sub SftpProvider_OpenReadStream_refuses_invalid_states_before_network()
        Using noGate As New SftpProvider(New ResourceDescriptor With {.Host = "unreachable.invalid", .UserName = "u"}, "p", Nothing)
            Dim ex As ResourceFailureException = Assert.Throws(Of ResourceFailureException)(Function() noGate.OpenReadStream("/a.mp4", 100, CancellationToken.None))
            Assert.Equal(ResourceFailureKind.KeyMismatch, ex.Failure.Kind)
        End Using

        Using provider As New SftpProvider(New ResourceDescriptor With {.Host = "unreachable.invalid", .UserName = "u"}, "p", Nothing)
            Using cts As New CancellationTokenSource()
                cts.Cancel()
                Assert.Throws(Of OperationCanceledException)(Function() provider.OpenReadStream("/a.mp4", 100, cts.Token))
            End Using
        End Using

        Dim disposedProvider As New SftpProvider(New ResourceDescriptor With {.Host = "unreachable.invalid", .UserName = "u"}, "p", Nothing)
        disposedProvider.Dispose()
        Assert.Throws(Of ObjectDisposedException)(Function() disposedProvider.OpenReadStream("/a.mp4", 100, CancellationToken.None))

        Dim pinDesc As New ResourceDescriptor With {.Id = "pin-r", .Host = "unreachable.invalid", .UserName = "u", .RootPath = "/MOV", .PinRequired = True}
        ResourcePinMemory.Forget(pinDesc)
        Dim pinGate As New HostKeyGate("", Function(fp, t) False, Function(fp) False, Function() 0L)
        Using pinProvider As New SftpProvider(pinDesc, "p", pinGate)
            Dim ex As ResourceFailureException = Assert.Throws(Of ResourceFailureException)(Function() pinProvider.OpenReadStream("/MOV/a.mp4", 100, CancellationToken.None))
            Assert.Equal(ResourceFailureKind.Auth, ex.Failure.Kind)
        End Using
    End Sub

    <Fact>
    Public Sub ResourceSession_CanStreamRead_distinguishes_streamable_cached_drive_local_and_foreign()
        Dim streamProvider As New StreamableFakeProvider()
        streamProvider.PutFile("/MOV/clip.mp4", MakePattern(512))
        Using session As New ResourceSession(TestDescriptor(), streamProvider, RemoteCacheStore.CreateSessionUnder(cacheRoot), 1024L * 1024L)
            session.LoadListing("/MOV", CancellationToken.None)
            Dim entryPath As String = session.Entries(0).LocalPath
            Assert.True(session.CanStreamRead(entryPath))
            Assert.False(session.CanStreamRead(Path.Combine(workDir, "foreign.mp4")))

            ' Once materialised locally, streaming is no longer used.
            Assert.Equal(EnsureLocalOutcome.Ready, session.TryEnsureLocal(entryPath))
            Assert.False(session.CanStreamRead(entryPath))

            session.Dispose()
            Assert.False(session.CanStreamRead(entryPath))
        End Using

        Dim nonStreamProvider As New ResourceTestProvider(Path.Combine(workDir, "nonstream"))
        nonStreamProvider.PutFile("/MOV/a.mp4", MakePattern(64))
        Using session As New ResourceSession(TestDescriptor(), nonStreamProvider, RemoteCacheStore.CreateSessionUnder(cacheRoot), 1024L * 1024L)
            session.LoadListing("/MOV", CancellationToken.None)
            Assert.False(session.CanStreamRead(session.Entries(0).LocalPath))
        End Using

        Dim localDir As String = Path.Combine(workDir, "local")
        Directory.CreateDirectory(localDir)
        File.WriteAllBytes(Path.Combine(localDir, "a.mp4"), MakePattern(32))
        Using localSession As New ResourceSession(Nothing, New LocalProvider(Function() False), "", 0)
            localSession.LoadListing(localDir, CancellationToken.None)
            Assert.False(localSession.CanStreamRead(localSession.Entries(0).LocalPath))
        End Using

        Dim driveSession As New ResourceSession(TestDescriptor(), New DriveProvider(New NoOpDriveChannel(), "rid"), RemoteCacheStore.CreateSessionUnder(cacheRoot), 1024L * 1024L)
        Assert.False(driveSession.CanStreamRead(Path.Combine(driveSession.SessionDir, "00000_a.mp4")))
        driveSession.Dispose()
    End Sub

    <Fact>
    Public Sub ResourceSession_TryOpenReadStream_holds_lease_until_dispose_and_writes_zero_bytes_to_cache()
        Dim events As New List(Of String)()
        Dim payload As Byte() = MakePattern(1024)
        Dim provider As New StreamableFakeProvider(events:=events)
        provider.PutFile("/MOV/video.mp4", payload)

        Dim sessionDir As String = RemoteCacheStore.CreateSessionUnder(cacheRoot)
        Dim session As New ResourceSession(TestDescriptor(), provider, sessionDir, 1024L * 1024L)
        session.LoadListing("/MOV", CancellationToken.None)
        Dim entryPath As String = session.Entries(0).LocalPath

        Dim stream As Stream = Nothing
        Assert.True(session.TryOpenReadStream(entryPath, CancellationToken.None, stream))
        Assert.NotNull(stream)

        Dim buf(63) As Byte
        Assert.Equal(512L, stream.Seek(512, SeekOrigin.Begin))
        Assert.Equal(64, stream.Read(buf, 0, buf.Length))
        Assert.Equal(payload.Skip(512).Take(64).ToArray(), buf)
        Assert.Equal(0L, session.MaterialisedBytes)
        Assert.Equal(0, provider.DownloadCalls)
        Assert.False(File.Exists(entryPath))
        Assert.Empty(Directory.GetFiles(sessionDir))

        session.Dispose()
        Assert.False(provider.ProviderDisposed)

        stream.Dispose()
        Assert.True(provider.ProviderDisposed)
        Assert.Equal(New String() {"inner", "provider"}, events.ToArray())
    End Sub

    <Fact>
    Public Sub ResourceSession_TryOpenReadStream_returns_false_without_leaking_lease_on_failure_or_cancel()
        Dim provider As New StreamableFakeProvider()
        provider.PutFile("/MOV/video.mp4", MakePattern(256))
        Dim session As New ResourceSession(TestDescriptor(), provider, RemoteCacheStore.CreateSessionUnder(cacheRoot), 1024L * 1024L)
        session.LoadListing("/MOV", CancellationToken.None)
        Dim entryPath As String = session.Entries(0).LocalPath

        Dim stream As Stream = Nothing
        Assert.False(session.TryOpenReadStream(Path.Combine(workDir, "foreign.mp4"), CancellationToken.None, stream))
        Assert.Null(stream)

        Using cts As New CancellationTokenSource()
            cts.Cancel()
            Assert.False(session.TryOpenReadStream(entryPath, cts.Token, stream))
            Assert.Null(stream)
        End Using

        provider.OpenException = New ResourceFailureException(New ResourceFailure(ResourceFailureKind.Transport, Nothing, "boom"))
        Assert.False(session.TryOpenReadStream(entryPath, CancellationToken.None, stream))
        Assert.Null(stream)

        provider.OpenException = Nothing
        Assert.Equal(EnsureLocalOutcome.Ready, session.TryEnsureLocal(entryPath))
        Assert.False(session.TryOpenReadStream(entryPath, CancellationToken.None, stream))
        Assert.Null(stream)

        session.Dispose()
        Assert.True(provider.ProviderDisposed)
    End Sub

End Class
#End If
