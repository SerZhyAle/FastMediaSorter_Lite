Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.ScheduledKit
Imports Xunit

''' <summary>
''' Unit tests for FMSWIN-1513: Share Manager direct peer-copy engine (validation, rule 33 local confinement,
''' atomic .part placement and collision rename, direct-only peer resolution / PIN / host-key / protection boundaries,
''' 4-job cap and deduplication, pagination and 64 KiB cap, cancel and foreign cancel, terminal ring, idle timeout,
''' mid-job revocation/unshare abort, optional push direction, and static guard checks).
''' </summary>
Public Class SharePeerCopyEngineTests

    Private Const ControllerA As String = "ctrl-device-a"
    Private Const ControllerB As String = "ctrl-device-b"
    Private Shared ReadOnly ValidFp As String = SshFingerprint.Encode(SHA256.HashData(Encoding.UTF8.GetBytes("test-host-key-1")))

    ' ---- in-memory fakes -------------------------------------------------------------------------------------------

    Private NotInheritable Class FakeLocalCatalog
        Implements ISharePeerCopyLocalRootCatalog

        Public ReadOnly Roots As New Dictionary(Of String, SharePeerCopyLocalRoot)(StringComparer.Ordinal)
        Public ReadOnly BlockedCloudDrives As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        Public Sub AddRoot(resourceId As String,
                           hostPath As String,
                           Optional isReadOnly As Boolean = False,
                           Optional hasPin As Boolean = False,
                           Optional pinAuthorized As Boolean = False,
                           Optional shareName As String = "LocalShare")
            Roots(resourceId) = New SharePeerCopyLocalRoot(resourceId, shareName, hostPath, isReadOnly, hasPin, pinAuthorized, True)
        End Sub

        Public Function FindByResourceId(resourceId As String) As SharePeerCopyLocalRoot Implements ISharePeerCopyLocalRootCatalog.FindByResourceId
            Dim root As SharePeerCopyLocalRoot = Nothing
            Return If(Roots.TryGetValue(resourceId, root), root, Nothing)
        End Function

        Public Function IsResourceStillShared(resourceId As String) As Boolean Implements ISharePeerCopyLocalRootCatalog.IsResourceStillShared
            Dim root As SharePeerCopyLocalRoot = FindByResourceId(resourceId)
            Return root IsNot Nothing AndAlso root.IsStillShared
        End Function

        Public Function IsCloudDriveBlocked(path As String) As Boolean Implements ISharePeerCopyLocalRootCatalog.IsCloudDriveBlocked
            Dim driveRoot As String = SharePeerCopyLocalRootCatalog.TryGetDriveRoot(path)
            Return driveRoot.Length > 0 AndAlso BlockedCloudDrives.Contains(driveRoot)
        End Function
    End Class

    Private NotInheritable Class FakePinStore
        Implements ISharePeerCopyPinStore

        Public ReadOnly Pins As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Public ForgotKeys As New List(Of String)()

        Public Function TryGetPin(entryId As String, resourceId As String) As String Implements ISharePeerCopyPinStore.TryGetPin
            Dim value As String = Nothing
            Return If(Pins.TryGetValue(entryId & ":" & resourceId, value), value, String.Empty)
        End Function

        Public Sub ForgetPin(entryId As String, resourceId As String) Implements ISharePeerCopyPinStore.ForgetPin
            Dim key As String = entryId & ":" & resourceId
            ForgotKeys.Add(key)
            Pins.Remove(key)
        End Sub
    End Class

    Private NotInheritable Class FakeSealedDirectory
        Implements IExchangeSealedDirectory

        Private ReadOnly _ownId As String
        Private ReadOnly _ownKey As ExchangeDeviceKey
        Private ReadOnly _devices As New Dictionary(Of String, ExchangeSealedDevice)(StringComparer.Ordinal)

        Public Event Changed As EventHandler Implements IExchangeSealedDirectory.Changed

        Public Sub New(ownId As String, ownKey As ExchangeDeviceKey)
            _ownId = ownId
            _ownKey = ownKey
        End Sub

        Public Sub AddDevice(device As ExchangeSealedDevice)
            _devices(device.DeviceId) = device
        End Sub

        Public ReadOnly Property OwnDeviceId As String Implements IExchangeSealedDirectory.OwnDeviceId
            Get
                Return _ownId
            End Get
        End Property

        Public ReadOnly Property HasOwnKey As Boolean Implements IExchangeSealedDirectory.HasOwnKey
            Get
                Return _ownKey IsNot Nothing
            End Get
        End Property

        Public ReadOnly Property ServerKnown As Boolean Implements IExchangeSealedDirectory.ServerKnown
            Get
                Return True
            End Get
        End Property

        Public ReadOnly Property ServerSealed As Boolean Implements IExchangeSealedDirectory.ServerSealed
            Get
                Return True
            End Get
        End Property

        Public ReadOnly Property CanSealThroughServer As Boolean Implements IExchangeSealedDirectory.CanSealThroughServer
            Get
                Return True
            End Get
        End Property

        Public ReadOnly Property ServerMessage As ConnectionDiagnosisMessage Implements IExchangeSealedDirectory.ServerMessage
            Get
                Return Nothing
            End Get
        End Property

        Public ReadOnly Property Revision As Long Implements IExchangeSealedDirectory.Revision
            Get
                Return 1
            End Get
        End Property

        Public Function Devices() As IReadOnlyList(Of ExchangeSealedDevice) Implements IExchangeSealedDirectory.Devices
            Return _devices.Values.ToList().AsReadOnly()
        End Function

        Public Function Recipients(Optional includeSelf As Boolean = True) As IReadOnlyList(Of ExchangeSealedRecipient) Implements IExchangeSealedDirectory.Recipients
            Return _devices.Values.
                Where(Function(d) d.State = ExchangeSealState.Ready AndAlso (includeSelf OrElse Not d.IsSelf)).
                Select(Function(d) New ExchangeSealedRecipient(d.DeviceId, d.Kem)).
                ToList().AsReadOnly()
        End Function

        Public Function StateOf(deviceId As String) As Nullable(Of ExchangeSealState) Implements IExchangeSealedDirectory.StateOf
            Dim d As ExchangeSealedDevice = Nothing
            If _devices.TryGetValue(deviceId, d) Then Return d.State
            Return Nothing
        End Function

        Public Function TrustedKeyOf(deviceId As String) As String Implements IExchangeSealedDirectory.TrustedKeyOf
            Dim d As ExchangeSealedDevice = Nothing
            If _devices.TryGetValue(deviceId, d) AndAlso d.State = ExchangeSealState.Ready Then Return d.Kem
            Return String.Empty
        End Function
    End Class

    Private NotInheritable Class FakeRemoteSession
        Implements ISharePeerCopyResumableSftpSession

        Private ReadOnly _stateGate As Object
        Public ReadOnly Files As Dictionary(Of String, Byte())
        Public ReadOnly ModTimes As Dictionary(Of String, DateTime)
        Public ReadOnly SetLastWriteTimeLog As List(Of String)
        Public IgnoreSetLastWriteTime As Boolean
        Public RefuseDirectorySetLastWriteTime As Boolean
        Public ReadOnly Directories As HashSet(Of String)
        Public ReadOnly Symlinks As HashSet(Of String)
        Public ReadOnly FailedFiles As Dictionary(Of String, String)
        Public ReadOnly FailedListDirs As Dictionary(Of String, String)
        Public ReadOnly DeletedParts As List(Of String)
        Public ListDirStarted As TaskCompletionSource(Of Boolean)
        Public BlockListDirGate As TaskCompletionSource(Of Boolean)
        Public BlockListDirPath As String
        Public OnDownloadStartedAsync As Func(Of String, CancellationToken, Task)
        Public OnUploadStartedAsync As Func(Of String, CancellationToken, Task)
        Public BlockDownloadGate As TaskCompletionSource(Of Boolean)
        Public DownloadStarted As TaskCompletionSource(Of Boolean)
        Public BlockDownloadPath As String
        Public IgnoreCancellationOnDownload As Boolean
        Public Disposed As Boolean
        Public DisposeCount As Integer
        Public AbortCount As Integer
        Public OnDispose As Action
        Public OnAbort As Action
        Public TruncateDownloadBytes As Integer = -1
        Public OverrideStatSize As Func(Of String, Nullable(Of Long))
        Public RenameConflictIfExists As Boolean
        Public ThrowCopyFailedOnRenameOnce As Boolean
        Public OnRenameBeforeCheck As Action(Of String, String)
        Public FailFirstDownloadReason As String
        Public DropHalfOnce As Boolean
        Public RefuseOffset As Boolean = True
        Public ReadOnly ResumedFrom As New List(Of Long)()
        Private _firstDownloadFailed As Integer
        Private _root As String = "/share"

        Public Sub New(Optional root As String = "/share", Optional sharedBacking As FakeRemoteSession = Nothing)
            If sharedBacking IsNot Nothing Then
                _stateGate = sharedBacking._stateGate
                Files = sharedBacking.Files
                ModTimes = sharedBacking.ModTimes
                SetLastWriteTimeLog = sharedBacking.SetLastWriteTimeLog
                Directories = sharedBacking.Directories
                Symlinks = sharedBacking.Symlinks
                FailedFiles = sharedBacking.FailedFiles
                FailedListDirs = sharedBacking.FailedListDirs
                DeletedParts = sharedBacking.DeletedParts
                _root = sharedBacking._root
            Else
                _stateGate = New Object()
                Files = New Dictionary(Of String, Byte())(StringComparer.Ordinal)
                ModTimes = New Dictionary(Of String, DateTime)(StringComparer.Ordinal)
                SetLastWriteTimeLog = New List(Of String)()
                Directories = New HashSet(Of String)(StringComparer.Ordinal) From {"/", "/share"}
                Symlinks = New HashSet(Of String)(StringComparer.Ordinal)
                FailedFiles = New Dictionary(Of String, String)(StringComparer.Ordinal)
                FailedListDirs = New Dictionary(Of String, String)(StringComparer.Ordinal)
                DeletedParts = New List(Of String)()
                _root = root
                Directories.Add(root)
            End If
        End Sub

        Public ReadOnly Property RemoteRoot As String Implements ISharePeerCopySftpSession.RemoteRoot
            Get
                Return _root
            End Get
        End Property

        Public Sub PutFile(remotePath As String, content As String, Optional lastWriteUtc As Nullable(Of DateTime) = Nothing)
            PutBytes(remotePath, Encoding.UTF8.GetBytes(content), lastWriteUtc)
        End Sub

        Public Sub PutBytes(remotePath As String, bytes As Byte(), Optional lastWriteUtc As Nullable(Of DateTime) = Nothing)
            Files(remotePath) = bytes
            If lastWriteUtc.HasValue Then
                ModTimes(remotePath) = DateTime.SpecifyKind(lastWriteUtc.Value.ToUniversalTime(), DateTimeKind.Utc)
            End If
            Dim idx As Integer = remotePath.LastIndexOf("/"c)
            While idx > 0
                Directories.Add(remotePath.Substring(0, idx))
                idx = remotePath.LastIndexOf("/"c, idx - 1)
            End While
        End Sub

        Public Sub PutDirectory(remotePath As String, Optional lastWriteUtc As Nullable(Of DateTime) = Nothing)
            Dim normalized As String = If(remotePath.Length > 1, remotePath.TrimEnd("/"c), remotePath)
            Directories.Add(normalized)
            If lastWriteUtc.HasValue Then
                ModTimes(normalized) = DateTime.SpecifyKind(lastWriteUtc.Value.ToUniversalTime(), DateTimeKind.Utc)
            End If
            Dim idx As Integer = normalized.LastIndexOf("/"c)
            While idx > 0
                Directories.Add(normalized.Substring(0, idx))
                idx = normalized.LastIndexOf("/"c, idx - 1)
            End While
        End Sub

        Public Function StatAsync(remotePath As String, ct As CancellationToken) As Task(Of SharePeerCopyRemoteEntry) Implements ISharePeerCopySftpSession.StatAsync
            ct.ThrowIfCancellationRequested()
            Dim name As String = GetName(remotePath)
            SyncLock _stateGate
                If Symlinks.Contains(remotePath) Then
                    Return Task.FromResult(New SharePeerCopyRemoteEntry(name, remotePath, False, True, 0))
                End If
                Dim bytes As Byte() = Nothing
                If Files.TryGetValue(remotePath, bytes) Then
                    Dim reportedSize As Long = bytes.LongLength
                    If OverrideStatSize IsNot Nothing Then
                        Dim ov As Nullable(Of Long) = OverrideStatSize.Invoke(remotePath)
                        If ov.HasValue Then reportedSize = ov.Value
                    End If
                    Dim mt As DateTime
                    Dim mtime As Nullable(Of DateTime) = If(ModTimes.TryGetValue(remotePath, mt), CType(mt, Nullable(Of DateTime)), Nothing)
                    Return Task.FromResult(New SharePeerCopyRemoteEntry(name, remotePath, False, False, reportedSize, mtime))
                End If
                If Directories.Contains(remotePath) Then
                    Dim dirMt As DateTime
                    Dim dirMtime As Nullable(Of DateTime) = If(ModTimes.TryGetValue(remotePath, dirMt), CType(dirMt, Nullable(Of DateTime)), Nothing)
                    Return Task.FromResult(New SharePeerCopyRemoteEntry(name, remotePath, True, False, 0, dirMtime))
                End If
            End SyncLock
            Return Task.FromResult(Of SharePeerCopyRemoteEntry)(Nothing)
        End Function

        Public Async Function ListDirectoryAsync(remotePath As String, ct As CancellationToken) As Task(Of IReadOnlyList(Of SharePeerCopyRemoteEntry)) Implements ISharePeerCopySftpSession.ListDirectoryAsync
            ct.ThrowIfCancellationRequested()
            Dim shouldBlock As Boolean = String.IsNullOrEmpty(BlockListDirPath) OrElse
                                         String.Equals(remotePath, BlockListDirPath, StringComparison.Ordinal)
            If shouldBlock AndAlso ListDirStarted IsNot Nothing Then ListDirStarted.TrySetResult(True)
            If shouldBlock AndAlso BlockListDirGate IsNot Nothing Then
                Await BlockListDirGate.Task.WaitAsync(ct).ConfigureAwait(False)
            End If
            ct.ThrowIfCancellationRequested()
            Dim dirErr As String = Nothing
            If FailedListDirs.TryGetValue(remotePath, dirErr) Then
                Throw New SharePeerCopyTransferException(dirErr)
            End If
            Dim prefix As String = If(remotePath.EndsWith("/"c), remotePath, remotePath & "/")
            Dim result As New List(Of SharePeerCopyRemoteEntry)()
            Dim seen As New HashSet(Of String)(StringComparer.Ordinal)

            For Each d As String In Directories
                If Not d.StartsWith(prefix, StringComparison.Ordinal) OrElse d = remotePath Then Continue For
                Dim rest As String = d.Substring(prefix.Length)
                If rest.IndexOf("/"c) >= 0 OrElse rest.Length = 0 Then Continue For
                If seen.Add(rest) Then
                    Dim dirMt As DateTime
                    Dim dirMtime As Nullable(Of DateTime) = If(ModTimes.TryGetValue(d, dirMt), CType(dirMt, Nullable(Of DateTime)), Nothing)
                    result.Add(New SharePeerCopyRemoteEntry(rest, d, True, Symlinks.Contains(d), 0, dirMtime))
                End If
            Next
            For Each pair As KeyValuePair(Of String, Byte()) In Files
                If Not pair.Key.StartsWith(prefix, StringComparison.Ordinal) Then Continue For
                Dim rest As String = pair.Key.Substring(prefix.Length)
                If rest.IndexOf("/"c) >= 0 OrElse rest.Length = 0 Then Continue For
                If seen.Add(rest) Then
                    Dim mt As DateTime
                    Dim mtime As Nullable(Of DateTime) = If(ModTimes.TryGetValue(pair.Key, mt), CType(mt, Nullable(Of DateTime)), Nothing)
                    result.Add(New SharePeerCopyRemoteEntry(rest, pair.Key, False, Symlinks.Contains(pair.Key), pair.Value.LongLength, mtime))
                End If
            Next
            For Each s As String In Symlinks
                If Not s.StartsWith(prefix, StringComparison.Ordinal) Then Continue For
                Dim rest As String = s.Substring(prefix.Length)
                If rest.IndexOf("/"c) >= 0 OrElse rest.Length = 0 Then Continue For
                If seen.Add(rest) Then
                    result.Add(New SharePeerCopyRemoteEntry(rest, s, False, True, 0))
                End If
            Next
            Return result.AsReadOnly()
        End Function

        Public Async Function DownloadToStreamAsync(remotePath As String, destination As Stream, progress As Action(Of Long), ct As CancellationToken) As Task(Of Long) Implements ISharePeerCopySftpSession.DownloadToStreamAsync
            If Not String.IsNullOrEmpty(FailFirstDownloadReason) AndAlso Interlocked.Exchange(_firstDownloadFailed, 1) = 0 Then
                Throw New SharePeerCopyTransferException(FailFirstDownloadReason)
            End If
            Dim err As String = Nothing
            If FailedFiles.TryGetValue(remotePath, err) Then
                Throw New SharePeerCopyTransferException(err)
            End If
            Dim bytes As Byte() = Nothing
            SyncLock _stateGate
                If Not Files.TryGetValue(remotePath, bytes) Then
                    Throw New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.SourceNotFound)
                End If
            End SyncLock
            Dim shouldBlock As Boolean = String.IsNullOrEmpty(BlockDownloadPath) OrElse
                                         String.Equals(remotePath, BlockDownloadPath, StringComparison.Ordinal)
            If shouldBlock AndAlso DownloadStarted IsNot Nothing Then DownloadStarted.TrySetResult(True)
            If shouldBlock AndAlso BlockDownloadGate IsNot Nothing Then
                If IgnoreCancellationOnDownload Then
                    Await BlockDownloadGate.Task.ConfigureAwait(False)
                Else
                    Await BlockDownloadGate.Task.WaitAsync(ct).ConfigureAwait(False)
                End If
            End If
            ct.ThrowIfCancellationRequested()
            If OnDownloadStartedAsync IsNot Nothing Then
                Await OnDownloadStartedAsync.Invoke(remotePath, ct).ConfigureAwait(False)
            End If
            Dim toWrite As Integer = If(TruncateDownloadBytes >= 0, Math.Min(TruncateDownloadBytes, bytes.Length), bytes.Length)
            If DropHalfOnce Then
                DropHalfOnce = False
                Await destination.WriteAsync(bytes.AsMemory(0, bytes.Length \ 2), ct).ConfigureAwait(False)
                progress?.Invoke(bytes.Length \ 2)
                Throw New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.PeerDisconnected)
            End If
            If toWrite > 0 Then
                Await destination.WriteAsync(bytes.AsMemory(0, toWrite), ct).ConfigureAwait(False)
                progress?.Invoke(toWrite)
            End If
            Return toWrite
        End Function

        Public Function ExistsAsync(remotePath As String, ct As CancellationToken) As Task(Of Boolean) Implements ISharePeerCopySftpSession.ExistsAsync
            ct.ThrowIfCancellationRequested()
            SyncLock _stateGate
                Return Task.FromResult(Files.ContainsKey(remotePath) OrElse Directories.Contains(remotePath))
            End SyncLock
        End Function

        Public Function CreateDirectoryAsync(remotePath As String, ct As CancellationToken) As Task Implements ISharePeerCopySftpSession.CreateDirectoryAsync
            ct.ThrowIfCancellationRequested()
            SyncLock _stateGate
                If Directories.Add(remotePath) Then
                    ModTimes(remotePath) = DateTime.UtcNow
                End If
            End SyncLock
            Return Task.CompletedTask
        End Function

        Public Function TryCreateDirectoryExclusiveAsync(remotePath As String, ct As CancellationToken) As Task(Of Boolean) Implements ISharePeerCopySftpSession.TryCreateDirectoryExclusiveAsync
            ct.ThrowIfCancellationRequested()
            SyncLock _stateGate
                Dim added As Boolean = Directories.Add(remotePath)
                If added Then ModTimes(remotePath) = DateTime.UtcNow
                Return Task.FromResult(added)
            End SyncLock
        End Function

        Public Function RemoveDirectoryAsync(remotePath As String, ct As CancellationToken) As Task Implements ISharePeerCopySftpSession.RemoveDirectoryAsync
            SyncLock _stateGate
                Directories.Remove(remotePath)
            End SyncLock
            Return Task.CompletedTask
        End Function

        Public Async Function UploadFromStreamAsync(remotePath As String, source As Stream, progress As Action(Of Long), ct As CancellationToken) As Task(Of Long) Implements ISharePeerCopySftpSession.UploadFromStreamAsync
            Dim err As String = Nothing
            If FailedFiles.TryGetValue(remotePath, err) Then
                Throw New SharePeerCopyTransferException(err)
            End If
            If DownloadStarted IsNot Nothing Then DownloadStarted.TrySetResult(True)
            If BlockDownloadGate IsNot Nothing Then
                Await BlockDownloadGate.Task.WaitAsync(ct).ConfigureAwait(False)
            End If
            If OnUploadStartedAsync IsNot Nothing Then
                Await OnUploadStartedAsync.Invoke(remotePath, ct).ConfigureAwait(False)
            End If
            If DropHalfOnce Then
                DropHalfOnce = False
                Dim half(CInt(source.Length \ 2) - 1) As Byte
                Await source.ReadExactlyAsync(half.AsMemory(), ct).ConfigureAwait(False)
                SyncLock _stateGate
                    Files(remotePath) = half
                End SyncLock
                progress?.Invoke(half.Length)
                Throw New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.PeerDisconnected)
            End If
            Using ms As New MemoryStream()
                Dim buf(4095) As Byte
                Dim total As Long = 0
                While True
                    Dim read As Integer = Await source.ReadAsync(buf.AsMemory(0, buf.Length), ct).ConfigureAwait(False)
                    If read <= 0 Then Exit While
                    ms.Write(buf, 0, read)
                    total += read
                    progress?.Invoke(read)
                End While
                SyncLock _stateGate
                    Files(remotePath) = ms.ToArray()
                    ModTimes(remotePath) = DateTime.UtcNow
                End SyncLock
                Return total
            End Using
        End Function

        Public Async Function DownloadFromOffsetAsync(remotePath As String, destination As Stream, offset As Long, progress As Action(Of Long), ct As CancellationToken) As Task(Of Long) Implements ISharePeerCopyResumableSftpSession.DownloadFromOffsetAsync
            If RefuseOffset Then Throw New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.CopyFailed)
            ResumedFrom.Add(offset)
            Dim rest As Byte() = Files(remotePath).AsSpan(CInt(offset)).ToArray()
            Await destination.WriteAsync(rest.AsMemory(), ct).ConfigureAwait(False)
            progress?.Invoke(rest.Length)
            Return rest.Length
        End Function

        Public Async Function UploadFromOffsetAsync(remotePath As String, source As Stream, offset As Long, progress As Action(Of Long), ct As CancellationToken) As Task(Of Long) Implements ISharePeerCopyResumableSftpSession.UploadFromOffsetAsync
            If RefuseOffset Then Throw New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.CopyFailed)
            ResumedFrom.Add(offset)
            source.Seek(offset, SeekOrigin.Begin)
            Using ms As New MemoryStream()
                ms.Write(Files(remotePath), 0, CInt(offset))
                Await source.CopyToAsync(ms, ct).ConfigureAwait(False)
                SyncLock _stateGate
                    Files(remotePath) = ms.ToArray()
                End SyncLock
                Dim written As Long = ms.Length - offset
                progress?.Invoke(written)
                Return written
            End Using
        End Function

        Public Function TrySetLastWriteTimeUtcAsync(remotePath As String, lastWriteUtc As DateTime, ct As CancellationToken) As Task(Of Boolean) Implements ISharePeerCopySftpSession.TrySetLastWriteTimeUtcAsync
            ct.ThrowIfCancellationRequested()
            SyncLock _stateGate
                SetLastWriteTimeLog.Add(remotePath)
                If RefuseDirectorySetLastWriteTime AndAlso Directories.Contains(remotePath) Then
                    Return Task.FromResult(False)
                End If
                If Not IgnoreSetLastWriteTime Then
                    ModTimes(remotePath) = DateTime.SpecifyKind(lastWriteUtc.ToUniversalTime(), DateTimeKind.Utc)
                End If
            End SyncLock
            Return Task.FromResult(True)
        End Function

        Public Function RenameAsync(oldPath As String, newPath As String, ct As CancellationToken) As Task Implements ISharePeerCopySftpSession.RenameAsync
            ct.ThrowIfCancellationRequested()
            OnRenameBeforeCheck?.Invoke(oldPath, newPath)
            SyncLock _stateGate
                If ThrowCopyFailedOnRenameOnce Then
                    ThrowCopyFailedOnRenameOnce = False
                    Files(newPath) = Encoding.UTF8.GetBytes("raced-existing")
                    Throw New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.CopyFailed)
                End If
                If RenameConflictIfExists AndAlso Files.ContainsKey(newPath) Then
                    Throw New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.CopyFailed)
                End If
                Dim bytes As Byte() = Nothing
                If Files.TryGetValue(oldPath, bytes) Then
                    Files.Remove(oldPath)
                    Files(newPath) = bytes
                    Dim mt As DateTime
                    If ModTimes.TryGetValue(oldPath, mt) Then
                        ModTimes.Remove(oldPath)
                        ModTimes(newPath) = mt
                    End If
                    Dim slash As Integer = newPath.LastIndexOf("/"c)
                    If slash > 0 Then
                        ModTimes(newPath.Substring(0, slash)) = DateTime.UtcNow
                    End If
                End If
            End SyncLock
            Return Task.CompletedTask
        End Function

        Public Function DeletePartFileAsync(partPath As String, ct As CancellationToken) As Task Implements ISharePeerCopySftpSession.DeletePartFileAsync
            SyncLock _stateGate
                DeletedParts.Add(partPath)
                Files.Remove(partPath)
            End SyncLock
            Return Task.CompletedTask
        End Function

        Public Sub AbortTransport() Implements ISharePeerCopySftpSession.AbortTransport
            Interlocked.Increment(AbortCount)
            OnAbort?.Invoke()
            Dispose()
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Disposed = True
            Interlocked.Increment(DisposeCount)
            OnDispose?.Invoke()
        End Sub

        Private Shared Function GetName(remotePath As String) As String
            Dim trimmed As String = remotePath.TrimEnd("/"c)
            Dim idx As Integer = trimmed.LastIndexOf("/"c)
            Return If(idx >= 0, trimmed.Substring(idx + 1), trimmed)
        End Function
    End Class

    Private NotInheritable Class FakeDialer
        Implements ISharePeerCopySftpDialer

        Public DialCount As Integer
        Public NextResult As SharePeerCopyDialResult
        Public SessionFactory As Func(Of SharePeerCopyResolvedPeer, SharePeerCopyDialResult)
        Public ReadOnly DialedSessions As New List(Of FakeRemoteSession)()

        Public Function DialDirectAsync(peer As SharePeerCopyResolvedPeer,
                                        timeout As TimeSpan,
                                        pinStore As ISharePeerCopyPinStore,
                                        ct As CancellationToken) As Task(Of SharePeerCopyDialResult) Implements ISharePeerCopySftpDialer.DialDirectAsync
            Interlocked.Increment(DialCount)
            Dim res As SharePeerCopyDialResult = If(SessionFactory IsNot Nothing, SessionFactory(peer), NextResult)
            If res IsNot Nothing AndAlso res.Ok AndAlso TypeOf res.Session Is FakeRemoteSession Then
                SyncLock DialedSessions
                    DialedSessions.Add(DirectCast(res.Session, FakeRemoteSession))
                End SyncLock
            End If
            Return Task.FromResult(res)
        End Function
    End Class

    Private NotInheritable Class FakeSettingsStore
        Implements IRemoteControlStore

        Private _settings As RemoteControlSettings = RemoteControlSettings.Off

        Public Function Load() As RemoteControlSettings Implements IRemoteControlStore.Load
            Return _settings
        End Function

        Public Sub Save(settings As RemoteControlSettings) Implements IRemoteControlStore.Save
            _settings = settings
        End Sub
    End Class

    Private NotInheritable Class FakeCommandSwitch
        Implements IExchangeCommandSwitch

        Public Event Changed As EventHandler Implements IExchangeCommandSwitch.Changed
        Public Property IsOn As Boolean = True

        Private ReadOnly Property IsOnProp As Boolean Implements IExchangeCommandSwitch.IsOn
            Get
                Return IsOn
            End Get
        End Property
    End Class

    Private NotInheritable Class FakeRunner
        Implements IRemoteControlVerbRunner

        Public Function RunAsync(verb As String, argsJson As String, controller As RemoteControlControllerRef,
                                 ct As CancellationToken, Optional stillPermitted As Func(Of Boolean) = Nothing) As Task(Of RemoteControlAnswer) Implements IRemoteControlVerbRunner.RunAsync
            Return Task.FromResult(RemoteControlAnswer.Done())
        End Function
    End Class

    Private NotInheritable Class FakePrompt
        Implements IRemoteControlConsentPrompt

        Public Function AskAsync(request As RemoteControlConsentRequest, ct As CancellationToken) As Task(Of Boolean) Implements IRemoteControlConsentPrompt.AskAsync
            Return Task.FromResult(False)
        End Function
    End Class

    Private NotInheritable Class PeerFixture
        Public ReadOnly OwnDeviceId As String = ExchangeIds.NewId()
        Public ReadOnly PeerDeviceId As String = ExchangeIds.NewId()
        Public ReadOnly ResourceId As String = ExchangeIds.NewId()
        Public ReadOnly OwnKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
        Public ReadOnly PeerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
        Public ReadOnly Trust As New ExchangeMemorySealedTrustStore()
        Public ReadOnly SealedDir As FakeSealedDirectory
        Public ReadOnly PinStore As New FakePinStore()
        Public ReadOnly Context As SharePeerCopyPeerDirectoryContext

        Public Sub New(Optional hosts As String() = Nothing,
                       Optional protectionScheme As String = "",
                       Optional isPersonalMode As Boolean = False,
                       Optional isCircleMember As Boolean = True,
                       Optional isRetainedPeer As Boolean = False,
                       Optional pin As String = "",
                       Optional peerState As ExchangeSealState = ExchangeSealState.Ready)
            SealedDir = New FakeSealedDirectory(OwnDeviceId, OwnKey)
            SealedDir.AddDevice(New ExchangeSealedDevice(OwnDeviceId, "Self", OwnKey.Kem, "", True, True, ExchangeSealState.Ready))
            SealedDir.AddDevice(New ExchangeSealedDevice(PeerDeviceId, "Peer", PeerKey.Kem, "", True, False, peerState, "", isCircleMember, isRetainedPeer))
            Trust.Keep(OwnDeviceId, PeerDeviceId, PeerKey.Kem)

            If Not String.IsNullOrEmpty(pin) Then
                PinStore.Pins("entry-1:" & ResourceId) = pin
            End If

            Dim hostList As String() = If(hosts, New String() {"192.168.1.50"})
            Dim code As New FmsSftpCode(hostList, 2222, "fms", "secret-pw", ValidFp, "", "", False)
            Dim accessJson As String = String.Empty
            Assert.True(ExchangeResourceAccess.TryBuild(code, "/share", accessJson))

            Dim sealedAccessJson As String = String.Empty
            Assert.True(ExchangeSealedAccess.SealAccess(
                accessJson, ResourceId, PeerDeviceId, PeerKey,
                New List(Of ExchangeSealedRecipient) From {New ExchangeSealedRecipient(OwnDeviceId, OwnKey.Kem)},
                sealedAccessJson))

            Dim recordJson As String = BuildResourceJson(ResourceId, PeerDeviceId, "PeerShare", sealedAccessJson, ValidFp, "/share", protectionScheme)
            Dim resourceRecord As ExchangeResourceRecord = Nothing
            Assert.True(ExchangeRecordReader.TryReadResource(recordJson, resourceRecord))

            Dim snapshot As New ExchangeDirectorySnapshot(
                1,
                Array.Empty(Of ExchangeDeviceRecord)(),
                New List(Of ExchangeResourceRecord) From {resourceRecord},
                Array.Empty(Of ExchangeBroadcastRecord)())
            Context = New SharePeerCopyPeerDirectoryContext("entry-1", snapshot, SealedDir, Trust, OwnKey, isPersonalMode, PinStore)
        End Sub

        Private Shared Function BuildResourceJson(resourceId As String,
                                                  deviceId As String,
                                                  name As String,
                                                  sealedAccessJson As String,
                                                  fp As String,
                                                  root As String,
                                                  protectionScheme As String) As String
            Dim sb As New StringBuilder()
            sb.Append("{""resourceId"":""").Append(resourceId)
            sb.Append(""",""deviceId"":""").Append(deviceId)
            sb.Append(""",""kind"":""sftp-share"",""name"":""").Append(name)
            sb.Append(""",""updatedAt"":""2026-12-29T10:00:00.000Z""")
            If Not String.IsNullOrEmpty(protectionScheme) Then
                sb.Append(",""protection"":{""scheme"":""").Append(protectionScheme).Append("""}")
            End If
            sb.Append(",""sealedAccess"":").Append(sealedAccessJson)
            sb.Append(",""hostKeyFingerprint"":""").Append(fp)
            sb.Append(""",""root"":""").Append(root).Append("""}")
            Return sb.ToString()
        End Function
    End Class

    Private Shared Function CreateTempDir() As String
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-peercopy-test-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir)
        Return dir
    End Function

    Private Shared Sub DeleteDirQuietly(dir As String)
        Try
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        Catch ex As Exception
        End Try
    End Sub

    Private Shared Function StartJson(jobId As String,
                                      srcRes As String,
                                      dstRes As String,
                                      items As String(),
                                      Optional direction As String = "pull",
                                      Optional srcPath As String = "",
                                      Optional dstPath As String = "",
                                      Optional collision As String = "rename",
                                      Optional connectTimeout As Integer = 10) As String
        Using ms As New MemoryStream()
            Using w As New Utf8JsonWriter(ms)
                w.WriteStartObject()
                w.WriteString("job-id", jobId)
                w.WriteString("direction", direction)
                w.WriteString("src-resource", srcRes)
                w.WriteString("src-path", srcPath)
                w.WriteString("dst-resource", dstRes)
                w.WriteString("dst-path", dstPath)
                w.WritePropertyName("items")
                w.WriteStartArray()
                For Each item As String In items
                    w.WriteStringValue(item)
                Next
                w.WriteEndArray()
                w.WriteString("collision", collision)
                w.WriteNumber("connect-timeout-seconds", connectTimeout)
                w.WriteEndObject()
            End Using
            Return Encoding.UTF8.GetString(ms.ToArray())
        End Using
    End Function

    Private Shared Function StatusJson(jobId As String,
                                       Optional itemOffset As Integer = 0,
                                       Optional itemLimit As Integer = 50,
                                       Optional failureOffset As Integer = 0,
                                       Optional failureLimit As Integer = 50) As String
        Return "{""job-id"":""" & jobId & """,""item-offset"":" & itemOffset &
               ",""item-limit"":" & itemLimit & ",""failure-offset"":" & failureOffset &
               ",""failure-limit"":" & failureLimit & "}"
    End Function

    Private Shared Function CancelJson(jobId As String) As String
        Return "{""job-id"":""" & jobId & """}"
    End Function

    ' ---- 1. validation tests ---------------------------------------------------------------------------------------

    <Fact>
    Public Sub Validation_accepts_valid_start_status_cancel_and_applies_defaults()
        Dim startOk = SharePeerCopyValidation.ParseStartArgs(
            "{""job-id"":""job_01-A"",""src-resource"":""res-a"",""dst-resource"":""res-b"",""items"":[""a.jpg"",""folder""]}")
        Assert.True(startOk.Ok)
        Assert.Equal("pull", startOk.Value.Direction)
        Assert.Equal("rename", startOk.Value.Collision)
        Assert.Equal(10, startOk.Value.ConnectTimeoutSeconds)
        Assert.Equal("", startOk.Value.SourcePath)
        Assert.Equal("", startOk.Value.DestinationPath)

        Dim statusOk = SharePeerCopyValidation.ParseStatusArgs("{""job-id"":""job_01-A""}")
        Assert.True(statusOk.Ok)
        Assert.Equal(0, statusOk.Value.ItemOffset)
        Assert.Equal(50, statusOk.Value.ItemLimit)
        Assert.Equal(0, statusOk.Value.FailureOffset)
        Assert.Equal(50, statusOk.Value.FailureLimit)

        Dim cancelOk = SharePeerCopyValidation.ParseCancelArgs("{""job-id"":""job_01-A""}")
        Assert.True(cancelOk.Ok)
        Assert.Equal("job_01-A", cancelOk.Value.JobId)
    End Sub

    <Theory>
    <InlineData("{""job-id"":""bad id"",""src-resource"":""a"",""dst-resource"":""b"",""items"":[""x""]}")>
    <InlineData("{""job-id"":""j1"",""direction"":""swap"",""src-resource"":""a"",""dst-resource"":""b"",""items"":[""x""]}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""src-path"":""/abs"",""dst-resource"":""b"",""items"":[""x""]}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""src-path"":""../up"",""dst-resource"":""b"",""items"":[""x""]}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""dst-resource"":""b"",""dst-path"":""a\\b"",""items"":[""x""]}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""dst-resource"":""b"",""items"":[]}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""dst-resource"":""b"",""items"":[""a.jpg"",""a.jpg""]}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""dst-resource"":""b"",""items"":["".""]}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""dst-resource"":""b"",""items"":[""..""]}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""dst-resource"":""b"",""items"":[""dir/file""]}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""dst-resource"":""b"",""items"":[123]}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""dst-resource"":""b"",""items"":[""x""],""collision"":""overwrite""}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""dst-resource"":""b"",""items"":[""x""],""connect-timeout-seconds"":2}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""dst-resource"":""b"",""items"":[""x""],""connect-timeout-seconds"":31}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""dst-resource"":""b"",""items"":[""x""],""connect-timeout-seconds"":10.0}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""dst-resource"":""b"",""items"":[""x""],""password"":""secret""}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""dst-resource"":""b"",""items"":[""x""],""pin"":""1234""}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""dst-resource"":""b"",""items"":[""x""],""access"":""FMSSFTP1:x""}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""dst-resource"":""b"",""items"":[""x""],""sealedAccess"":""{}""}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""dst-resource"":""b"",""items"":[""x""],""fp"":""SHA256:abc""}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""a"",""dst-resource"":""b"",""items"":[""x""],""host"":""1.2.3.4""}")>
    Public Sub Validation_rejects_invalid_and_secret_start_args(json As String)
        Dim result = SharePeerCopyValidation.ParseStartArgs(json)
        Assert.False(result.Ok)
        Assert.Equal("bad-argument", result.Reason)
    End Sub

    <Fact>
    Public Sub Validation_rejects_push_when_disabled_and_oversized_items()
        Dim pushJson As String = StartJson("j1", "a", "b", New String() {"x.jpg"}, direction:="push")
        Assert.False(SharePeerCopyValidation.ParseStartArgs(pushJson, allowPush:=False).Ok)
        Assert.True(SharePeerCopyValidation.ParseStartArgs(pushJson, allowPush:=True).Ok)

        Dim tooMany As String() = Enumerable.Range(1, 257).Select(Function(i) "f" & i.ToString()).ToArray()
        Assert.False(SharePeerCopyValidation.ParseStartArgs(StartJson("j1", "a", "b", tooMany)).Ok)

        Dim tooLongUtf8 As String = New String("ж"c, 128) ' 256 UTF-8 bytes
        Assert.False(SharePeerCopyValidation.ParseStartArgs(StartJson("j1", "a", "b", New String() {tooLongUtf8})).Ok)
    End Sub

    <Fact>
    Public Sub Validation_rejects_duplicate_keys_and_bad_status_or_cancel_args()
        Assert.False(SharePeerCopyValidation.ParseStartArgs(
            "{""job-id"":""j1"",""job-id"":""j2"",""src-resource"":""a"",""dst-resource"":""b"",""items"":[""x""]}").Ok)
        Assert.False(SharePeerCopyValidation.ParseStatusArgs("{""job-id"":""j1"",""item-limit"":101}").Ok)
        Assert.False(SharePeerCopyValidation.ParseStatusArgs("{""job-id"":""j1"",""unknown"":1}").Ok)
        Assert.False(SharePeerCopyValidation.ParseCancelArgs("{""job-id"":""j1"",""force"":true}").Ok)
    End Sub

    ' ---- 2. rule 33 local confinement tests ------------------------------------------------------------------------

    <Fact>
    Public Sub Local_confinement_enforces_traversal_links_secrets_readonly_cloud_and_pin()
        Dim rootDir As String = CreateTempDir()
        Dim outsideDir As String = CreateTempDir()
        Try
            Dim escapeLink As String = Path.Combine(rootDir, "esc")
            Dim links As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
                {escapeLink, outsideDir}
            }
            Dim secretDir As String = Path.Combine(rootDir, "secret-store")
            Directory.CreateDirectory(secretDir)

            Dim confinement As New SharePeerCopyLocalConfinement(
                secretRoots:=New String() {secretDir},
                resolveLink:=Function(seg)
                                 Dim target As String = Nothing
                                 Return If(links.TryGetValue(seg, target), target, String.Empty)
                             End Function)

            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-ok", rootDir, isReadOnly:=False, hasPin:=False)
            catalog.AddRoot("dst-ro", rootDir, isReadOnly:=True, hasPin:=False)
            catalog.AddRoot("dst-pin", rootDir, isReadOnly:=False, hasPin:=True, pinAuthorized:=False)

            Assert.True(confinement.ResolveRoot(catalog, "dst-ok", SharePeerCopyLocalRole.Destination).Ok)
            Assert.Equal("destination-denied", confinement.ResolveRoot(catalog, "dst-ro", SharePeerCopyLocalRole.Destination).Reason)
            Assert.True(confinement.ResolveRoot(catalog, "dst-ro", SharePeerCopyLocalRole.Source).Ok)
            Assert.Equal("pin-required", confinement.ResolveRoot(catalog, "dst-pin", SharePeerCopyLocalRole.Destination).Reason)
            Assert.Equal("resource-not-found", confinement.ResolveRoot(catalog, "missing", SharePeerCopyLocalRole.Destination).Reason)

            Assert.Equal("destination-denied", confinement.ResolveConfinedPath(rootDir, "../evil", SharePeerCopyLocalRole.Destination).Reason)
            Assert.Equal("destination-denied", confinement.ResolveConfinedPath(rootDir, "esc/file.jpg", SharePeerCopyLocalRole.Destination).Reason)
            Assert.Equal("source-denied", confinement.ResolveConfinedPath(rootDir, "esc/file.jpg", SharePeerCopyLocalRole.Source).Reason)
            Assert.Equal("destination-denied", confinement.ResolveConfinedPath(rootDir, "secret-store/key.dat", SharePeerCopyLocalRole.Destination).Reason)

            ' Cloud drive gating
            Dim driveRoot As String = SharePeerCopyLocalRootCatalog.TryGetDriveRoot(rootDir)
            catalog.BlockedCloudDrives.Add(driveRoot)
            Assert.Equal("destination-denied", confinement.ResolveRoot(catalog, "dst-ok", SharePeerCopyLocalRole.Destination).Reason)
            Assert.Equal("source-denied", confinement.ResolveRoot(catalog, "dst-ok", SharePeerCopyLocalRole.Source).Reason)
            catalog.BlockedCloudDrives.Clear()
            Assert.True(confinement.ResolveRoot(catalog, "dst-ok", SharePeerCopyLocalRole.Destination).Ok)
        Finally
            DeleteDirQuietly(rootDir)
            DeleteDirQuietly(outsideDir)
        End Try
    End Sub

    ' ---- 3. atomic .part placement & collision rename --------------------------------------------------------------

    <Fact>
    Public Async Function AtomicWriter_renames_collisions_verifies_bytes_and_cleans_part() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            File.WriteAllText(Path.Combine(rootDir, "photo.jpg"), "original")
            Dim confinement As New SharePeerCopyLocalConfinement()
            Dim tracker As New SharePeerCopyPartTracker()

            Dim r1 = Await SharePeerCopyAtomicWriter.WriteAndCommitAsync(
                confinement, rootDir, rootDir, "photo.jpg", 4,
                Async Function(s, tok)
                    Dim b As Byte() = Encoding.UTF8.GetBytes("new1")
                    Await s.WriteAsync(b, tok)
                    Return b.LongLength
                End Function,
                tracker, CancellationToken.None)
            Assert.True(r1.Ok)
            Assert.Equal("photo (2).jpg", r1.Value.FinalName)
            Assert.Equal("original", File.ReadAllText(Path.Combine(rootDir, "photo.jpg")))
            Assert.Equal("new1", File.ReadAllText(r1.Value.FinalPath))
            Assert.Equal(0, tracker.ActiveCount)

            ' Exact byte-count mismatch deletes .part and fails copy-failed
            Dim mismatch = Await SharePeerCopyAtomicWriter.WriteAndCommitAsync(
                confinement, rootDir, rootDir, "bad.jpg", 10,
                Async Function(s, tok)
                    Dim b As Byte() = Encoding.UTF8.GetBytes("short")
                    Await s.WriteAsync(b, tok)
                    Return b.LongLength
                End Function,
                tracker, CancellationToken.None)
            Assert.False(mismatch.Ok)
            Assert.Equal("copy-failed", mismatch.Reason)
            Assert.Equal(0, tracker.ActiveCount)
            Assert.Empty(Directory.GetFiles(rootDir, "*.part"))

            ' Folder collision rename
            Directory.CreateDirectory(Path.Combine(rootDir, "album"))
            Dim folderAlloc = SharePeerCopyAtomicWriter.AllocateDestinationFolder(confinement, rootDir, rootDir, "album")
            Assert.True(folderAlloc.Ok)
            Assert.Equal("album (2)", folderAlloc.Value)
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    ' ---- 4. peer resolution & direct SFTP session pool boundaries --------------------------------------------------

    <Fact>
    Public Sub PeerResolver_enforces_sealedAccess_protection_pin_direct_only_and_personal_circle()
        Dim okFixture As New PeerFixture()
        Dim okResult = SharePeerCopyPeerResolver.Resolve(okFixture.Context, okFixture.ResourceId)
        Assert.True(okResult.Ok)
        Assert.Equal(ValidFp, okResult.Peer.HostKeyFingerprint)
        Assert.Single(okResult.Peer.DirectHosts)
        Assert.Equal("192.168.1.50", okResult.Peer.DirectHosts(0))

        Dim unknownScheme As New PeerFixture(protectionScheme:="bio-v9")
        Assert.Equal("protection-unsupported", SharePeerCopyPeerResolver.Resolve(unknownScheme.Context, unknownScheme.ResourceId).Reason)

        Dim pinMissing As New PeerFixture(protectionScheme:="pin-v1", pin:="")
        Assert.Equal("pin-required", SharePeerCopyPeerResolver.Resolve(pinMissing.Context, pinMissing.ResourceId).Reason)

        Dim pinPresent As New PeerFixture(protectionScheme:="pin-v1", pin:="4242")
        Dim pinOk = SharePeerCopyPeerResolver.Resolve(pinPresent.Context, pinPresent.ResourceId)
        Assert.True(pinOk.Ok)
        Assert.True(pinOk.Peer.IsPinProtected)
        Assert.Equal("4242", pinOk.Peer.Pin)

        Dim emptyHosts As New PeerFixture(hosts:=Array.Empty(Of String)())
        Assert.Equal("direct-unreachable", SharePeerCopyPeerResolver.Resolve(emptyHosts.Context, emptyHosts.ResourceId).Reason)

        Dim tunnelOnly As New PeerFixture(hosts:=New String() {"peer.tunnel.invalid"})
        Assert.Equal("direct-unreachable", SharePeerCopyPeerResolver.Resolve(tunnelOnly.Context, tunnelOnly.ResourceId).Reason)

        Dim outsideCircle As New PeerFixture(isPersonalMode:=True, isCircleMember:=False, isRetainedPeer:=False)
        Assert.Equal("not-permitted", SharePeerCopyPeerResolver.Resolve(outsideCircle.Context, outsideCircle.ResourceId).Reason)

        Dim missingRes As New PeerFixture()
        Assert.Equal("resource-not-found", SharePeerCopyPeerResolver.Resolve(missingRes.Context, "no-such-res").Reason)
    End Sub

    <Fact>
    Public Async Function SessionPool_releases_old_slot_before_redial_and_releases_all_on_dispose() As Task
        Dim fixture As New PeerFixture()
        Dim resolved = SharePeerCopyPeerResolver.Resolve(fixture.Context, fixture.ResourceId).Peer
        Dim events As New List(Of String)()
        Dim s1 As New FakeRemoteSession() With {.OnDispose = Sub() events.Add("dispose-1")}
        Dim s2 As New FakeRemoteSession() With {.OnDispose = Sub() events.Add("dispose-2")}
        Dim dialer As New FakeDialer With {
            .SessionFactory = Function(p)
                                  events.Add("dial-2")
                                  Return SharePeerCopyDialResult.Success(s2)
                              End Function
        }
        Using pool As New SharePeerCopySessionPool(resolved, dialer, fixture.PinStore, TimeSpan.FromSeconds(5), s1, maxLanes:=2)
            Dim replacement = Await pool.ReconnectAsync(s1, CancellationToken.None)
            Assert.Same(s2, replacement)
            Assert.Equal(New String() {"dispose-1", "dial-2"}, events.ToArray())
            Assert.Equal(1, pool.ActiveSessionCount)
        End Using
        Assert.True(s2.Disposed)
        Assert.Contains("dispose-2", events)
    End Function

    ' ---- 5. 4-job cap & deduplication ------------------------------------------------------------------------------

    <Fact>
    Public Async Function Jobs_enforce_4_concurrent_cap_dedup_and_busy_on_distinct_requestId() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-1", rootDir)
            Dim releaseGate As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim dialer As New FakeDialer With {
                .SessionFactory = Function(p)
                                      Dim s As New FakeRemoteSession()
                                      s.PutFile("/share/file.bin", "payload")
                                      s.BlockDownloadGate = releaseGate
                                      Return SharePeerCopyDialResult.Success(s)
                                  End Function
            }
            Dim opts As New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False}
            Using jobs As New SharePeerCopyJobs(opts)
                ' Pre-admission failure consumes 0 slots.
                Dim badStart = Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-bad", Function() True, Nothing, catalog, peer.Context),
                    StartJson("bad-1", "no-peer", "dst-1", New String() {"file.bin"}), CancellationToken.None)
                Assert.Equal("resource-not-found", badStart.Reason)
                Assert.Equal(0, jobs.ActiveJobCount)

                ' Start 4 concurrent active jobs.
                For i As Integer = 1 To 4
                    Dim ans = Await jobs.HandleStartAsync(
                        New SharePeerCopyStartContext(ControllerA, "req-" & i, Function() True, Nothing, catalog, peer.Context),
                        StartJson("job-" & i, peer.ResourceId, "dst-1", New String() {"file.bin"}), CancellationToken.None)
                    Assert.Equal(RemoteControlStatus.Accepted, ans.Status)
                Next
                Assert.Equal(4, jobs.ActiveJobCount)

                ' Duplicate (controllerId, requestId) while active deduplicates to running job.
                Dim dup = Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "req-1", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-1", peer.ResourceId, "dst-1", New String() {"file.bin"}), CancellationToken.None)
                Assert.Equal(RemoteControlStatus.Accepted, dup.Status)

                ' Distinct requestId on active (controllerId, jobId) -> refused/11 busy.
                Dim conflict = Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "req-1-other", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-1", peer.ResourceId, "dst-1", New String() {"file.bin"}), CancellationToken.None)
                Assert.Equal(RemoteControlStatus.Refused, conflict.Status)
                Assert.Equal(11, conflict.ExitCode)
                Assert.Equal("busy", conflict.Reason)

                ' 5th distinct job -> refused/11 busy.
                Dim fifth = Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "req-5", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-5", peer.ResourceId, "dst-1", New String() {"file.bin"}), CancellationToken.None)
                Assert.Equal(RemoteControlStatus.Refused, fifth.Status)
                Assert.Equal(11, fifth.ExitCode)
                Assert.Equal("busy", fifth.Reason)

                releaseGate.TrySetResult(True)
                For i As Integer = 1 To 4
                    Await jobs.WaitForJobAsync(ControllerA, "job-" & i, CancellationToken.None)
                Next
                Assert.Equal(0, jobs.ActiveJobCount)
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    ' ---- 6. pagination, 64 KiB cap, folder verified: true only when all nested files succeed -----------------------

    <Fact>
    Public Async Function Jobs_status_enforces_ownership_pagination_64KiB_cap_and_partial_folder_unverified() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-1", rootDir)
            Dim remote As New FakeRemoteSession()
            remote.PutFile("/share/ok-folder/one.txt", "111")
            remote.PutFile("/share/ok-folder/sub/two.txt", "2222")
            remote.PutFile("/share/bad-folder/good.txt", "aaa")
            remote.PutFile("/share/bad-folder/broken.txt", "bbb")
            remote.FailedFiles("/share/bad-folder/broken.txt") = RemoteControlPeerCopyReasons.SourceDenied
            Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remote)}

            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False})
                Dim startAns = Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r1", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-folders", peer.ResourceId, "dst-1", New String() {"ok-folder", "bad-folder"}),
                    CancellationToken.None)
                Assert.Equal(RemoteControlStatus.Accepted, startAns.Status)
                Await jobs.WaitForJobAsync(ControllerA, "job-folders", CancellationToken.None)

                ' Foreign status -> refused/11 not-found
                Dim foreign = jobs.HandleStatus(ControllerB, StatusJson("job-folders"))
                Assert.Equal(RemoteControlStatus.Refused, foreign.Status)
                Assert.Equal(11, foreign.ExitCode)
                Assert.Equal("not-found", foreign.Reason)

                ' Owner paginated status
                Dim page1 = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-folders", 0, 1, 0, 1)))
                Assert.True(page1.Succeeded)
                Assert.Equal(RemoteControlPeerCopyState.[Partial], page1.State)
                Assert.True(page1.MoreCompleted)
                Assert.Single(page1.CompletedItems)
                Assert.Equal("ok-folder", page1.CompletedItems(0).Name)
                Assert.True(page1.CompletedItems(0).Verified)

                Dim page2 = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-folders", 1, 1, 0, 1)))
                Assert.Single(page2.CompletedItems)
                Assert.Equal("bad-folder", page2.CompletedItems(0).Name)
                Assert.False(page2.CompletedItems(0).Verified)
                Assert.Single(page2.Failures)

                ' Verified-only Move helper deletes only ok-folder, never bad-folder.
                Dim deletable = RemoteControlPeerCopyMoveHelper.FilterDeletableItems(
                    New String() {"ok-folder", "bad-folder"},
                    page1.CompletedItems.Concat(page2.CompletedItems))
                Assert.Equal(New String() {"ok-folder"}, deletable.ToArray())
            End Using

            ' 64 KiB cap test: 60 valid 244-UTF-8-byte names fit in start args (~44 KiB)
            ' but exceed 64 KiB in status failures[] (~89 KiB because item + path both serialize).
            Dim manyRemote As New FakeRemoteSession()
            Dim bigItems As New List(Of String)()
            For i As Integer = 1 To 60
                bigItems.Add(i.ToString("D2") & "-" & New String("ж"c, 120))
            Next
            Dim manyDialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(manyRemote)}
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = manyDialer, .EnableBackgroundSweep = False})
                Dim bigStart = Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-big", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-big", peer.ResourceId, "dst-1", bigItems.ToArray()),
                    CancellationToken.None)
                Assert.Equal(RemoteControlStatus.Accepted, bigStart.Status)
                Await jobs.WaitForJobAsync(ControllerA, "job-big", CancellationToken.None)

                Dim statusAns = jobs.HandleStatus(ControllerA, StatusJson("job-big", 0, 100, 0, 100))
                Assert.Equal(RemoteControlStatus.Done, statusAns.Status)
                Assert.False(statusAns.Truncated)
                Dim clearJson As String = statusAns.ToClearJson()
                Assert.True(Encoding.UTF8.GetByteCount(clearJson) <= RemoteControlLimits.PayloadMaxBytes)
                Assert.True(clearJson.Contains("""failures""", StringComparison.Ordinal))
                Dim parsed = RemoteControlPeerCopyStatusResult.FromAnswer(statusAns)
                Assert.True(parsed.Failures.Count > 0 AndAlso parsed.Failures.Count < 60)
                Assert.True(parsed.MoreFailures)
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    ' ---- 7. cancel & foreign cancel --------------------------------------------------------------------------------

    <Fact>
    Public Async Function Jobs_cancel_cleans_part_releases_sessions_and_ignores_foreign_cancel() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-1", rootDir)
            Dim block As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim secondStarted As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim blockedRemote As New FakeRemoteSession()
            blockedRemote.PutFile("/share/first.txt", "verified-content")
            blockedRemote.PutFile("/share/second.txt", "in-flight-content")
            blockedRemote.BlockDownloadPath = "/share/second.txt"
            blockedRemote.DownloadStarted = secondStarted
            blockedRemote.BlockDownloadGate = block
            Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(blockedRemote)}

            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {
                .Dialer = dialer,
                .EnableBackgroundSweep = False,
                .CancelWaitTimeout = TimeSpan.FromSeconds(15)
            })
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-cancel", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-cancel", peer.ResourceId, "dst-1", New String() {"first.txt", "second.txt"}),
                    CancellationToken.None)

                ' Wait deterministically until first.txt commits and second.txt is blocked mid-transfer with a live .part file.
                Await secondStarted.Task.WaitAsync(TimeSpan.FromSeconds(15))
                Assert.True(File.Exists(Path.Combine(rootDir, "first.txt")))
                Assert.NotEmpty(Directory.GetFiles(rootDir, "*.part"))

                ' Foreign cancel -> done/0 cancelled: false, job still active.
                Dim foreignCancel = RemoteControlPeerCopyCancelResult.FromAnswer(
                    Await jobs.HandleCancelAsync(ControllerB, CancelJson("job-cancel")))
                Assert.True(foreignCancel.Succeeded)
                Assert.False(foreignCancel.Cancelled)
                Assert.False(blockedRemote.Disposed)

                ' Owning cancel -> done/0 cancelled: true, .part deleted, session disposed.
                Dim ownCancel = RemoteControlPeerCopyCancelResult.FromAnswer(
                    Await jobs.HandleCancelAsync(ControllerA, CancelJson("job-cancel")))
                Assert.True(ownCancel.Succeeded)
                Assert.True(ownCancel.Cancelled)
                Await jobs.WaitForJobAsync(ControllerA, "job-cancel", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(15))
                Assert.True(blockedRemote.Disposed)
                Assert.Empty(Directory.GetFiles(rootDir, "*.part"))
                Assert.True(File.Exists(Path.Combine(rootDir, "first.txt")))
                Assert.False(File.Exists(Path.Combine(rootDir, "second.txt")))

                ' Cancelling already-finished job -> done/0 cancelled: false.
                Dim repeatCancel = RemoteControlPeerCopyCancelResult.FromAnswer(
                    Await jobs.HandleCancelAsync(ControllerA, CancelJson("job-cancel")))
                Assert.True(repeatCancel.Succeeded)
                Assert.False(repeatCancel.Cancelled)
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    ' ---- 8. terminal ring & idle timeout ---------------------------------------------------------------------------

    <Fact>
    Public Async Function Jobs_terminal_ring_retains_16_plus_for_10m_and_idle_timeout_aborts_after_5m() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-1", rootDir)
            Dim nowUtc As DateTimeOffset = New DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero)
            Dim dialer As New FakeDialer With {
                .SessionFactory = Function(p)
                                      Dim s As New FakeRemoteSession()
                                      s.PutFile("/share/f.txt", "ok")
                                      Return SharePeerCopyDialResult.Success(s)
                                  End Function
            }
            Dim opts As New SharePeerCopyJobsOptions With {
                .Dialer = dialer,
                .EnableBackgroundSweep = False,
                .UtcNow = Function() nowUtc
            }

            Using jobs As New SharePeerCopyJobs(opts)
                For i As Integer = 1 To 18
                    Await jobs.HandleStartAsync(
                        New SharePeerCopyStartContext(ControllerA, "rt-" & i, Function() True, Nothing, catalog, peer.Context),
                        StartJson("term-" & i, peer.ResourceId, "dst-1", New String() {"f.txt"}),
                        CancellationToken.None)
                    Await jobs.WaitForJobAsync(ControllerA, "term-" & i, CancellationToken.None)
                Next

                Assert.Equal(18, jobs.TerminalEntryCount)
                Assert.Equal(RemoteControlStatus.Done, jobs.HandleStatus(ControllerA, StatusJson("term-1")).Status)

                nowUtc = nowUtc.AddMinutes(10).AddSeconds(1)
                Assert.Equal(0, jobs.TerminalEntryCount)
                Assert.Equal("not-found", jobs.HandleStatus(ControllerA, StatusJson("term-1")).Reason)

                ' Idle timeout after 5 minutes.
                Dim started As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim block As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim idleRemote As New FakeRemoteSession() With {.DownloadStarted = started, .BlockDownloadGate = block}
                idleRemote.PutFile("/share/idle.bin", "data")
                dialer.SessionFactory = Function(p) SharePeerCopyDialResult.Success(idleRemote)

                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-idle", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-idle", peer.ResourceId, "dst-1", New String() {"idle.bin"}),
                    CancellationToken.None)
                Await started.Task.WaitAsync(TimeSpan.FromSeconds(5))

                nowUtc = nowUtc.AddMinutes(5).AddSeconds(1)
                jobs.SweepIdleAndExpired()
                Await jobs.WaitForJobAsync(ControllerA, "job-idle", CancellationToken.None)

                Dim idleStatus = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-idle")))
                Assert.Equal(RemoteControlPeerCopyState.Cancelled, idleStatus.State)
                Assert.Equal("controller-timeout", idleStatus.JobReason)
                Assert.True(idleRemote.Disposed)
                Assert.Empty(Directory.GetFiles(rootDir, "*.part"))
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    ' ---- 9. mid-job permission watch revocation & local root unshare abort -----------------------------------------

    <Fact>
    Public Async Function Jobs_abort_immediately_on_permission_revocation_and_local_unshare() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-1", rootDir)

            Dim targetPorts As New ExchangeCommandPorts With {
                .Store = New FakeSettingsStore(),
                .Ring = New RemoteControlRing(New MemoryRemoteControlRingStorage()),
                .PersonLog = New MemoryRemoteControlLogSink(),
                .Catalogue = New RemoteControlVerbCatalogue(Array.Empty(Of RemoteControlVerbInfo)()),
                .Switch = New FakeCommandSwitch(),
                .Runner = New FakeRunner(),
                .Prompt = New FakePrompt(),
                .Log = Sub(line)
                       End Sub
            }
            Using target As New ExchangeCommandTarget("entry-1", targetPorts)
                Dim permitted As Boolean = True
                Dim watch As New ExchangeCommandPermissionWatch(target, Function() permitted, Nothing)
                Dim started As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim block As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim remote As New FakeRemoteSession() With {.DownloadStarted = started, .BlockDownloadGate = block}
                remote.PutFile("/share/rev.bin", "data")
                Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remote)}

                Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False})
                    Await jobs.HandleStartAsync(
                        New SharePeerCopyStartContext(ControllerA, "r-rev", Function() permitted, watch, catalog, peer.Context),
                        StartJson("job-rev", peer.ResourceId, "dst-1", New String() {"rev.bin"}),
                        CancellationToken.None)
                    Await started.Task.WaitAsync(TimeSpan.FromSeconds(5))

                    permitted = False
                    watch.ForceRevoke()
                    Await jobs.WaitForJobAsync(ControllerA, "job-rev", CancellationToken.None)

                    Dim revStatus = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-rev")))
                    Assert.Equal(RemoteControlPeerCopyState.Cancelled, revStatus.State)
                    Assert.Equal("not-permitted", revStatus.JobReason)
                    Assert.True(remote.Disposed)
                    Assert.Empty(Directory.GetFiles(rootDir, "*.part"))

                    ' Unshare local root abort.
                    Dim started2 As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                    Dim block2 As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                    Dim remote2 As New FakeRemoteSession() With {.DownloadStarted = started2, .BlockDownloadGate = block2}
                    remote2.PutFile("/share/unshare.bin", "data")
                    dialer.NextResult = SharePeerCopyDialResult.Success(remote2)

                    Await jobs.HandleStartAsync(
                        New SharePeerCopyStartContext(ControllerA, "r-un", Function() True, Nothing, catalog, peer.Context),
                        StartJson("job-unshare", peer.ResourceId, "dst-1", New String() {"unshare.bin"}),
                        CancellationToken.None)
                    Await started2.Task.WaitAsync(TimeSpan.FromSeconds(5))

                    catalog.Roots.Remove("dst-1")
                    jobs.NotifyLocalRootUnshared("dst-1")
                    Await jobs.WaitForJobAsync(ControllerA, "job-unshare", CancellationToken.None)

                    Dim unStatus = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-unshare")))
                    Assert.Equal(RemoteControlPeerCopyState.Cancelled, unStatus.State)
                    Assert.Equal("destination-denied", unStatus.JobReason)
                    Assert.True(remote2.Disposed)
                    Assert.Empty(Directory.GetFiles(rootDir, "*.part"))
                End Using
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Jobs_survive_transient_permission_skew_and_abort_immediately_on_hard_revocation() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-1", rootDir)

            Dim clockUtc As DateTimeOffset = New DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero)
            Dim targetPorts As New ExchangeCommandPorts With {
                .Store = New FakeSettingsStore(),
                .Ring = New RemoteControlRing(New MemoryRemoteControlRingStorage()),
                .PersonLog = New MemoryRemoteControlLogSink(),
                .Catalogue = New RemoteControlVerbCatalogue(Array.Empty(Of RemoteControlVerbInfo)()),
                .Switch = New FakeCommandSwitch(),
                .Runner = New FakeRunner(),
                .Prompt = New FakePrompt(),
                .Clock = Function() clockUtc,
                .PermissionWatchGraceWindow = TimeSpan.FromSeconds(15),
                .Log = Sub(line)
                       End Sub
            }
            Using target As New ExchangeCommandTarget("entry-1", targetPorts)
                Dim outcome As ExchangeCommandPermissionCheckOutcome = ExchangeCommandPermissionCheckOutcome.Permitted
                Dim watch1 As New ExchangeCommandPermissionWatch(target, Function() outcome, Function() clockUtc, TimeSpan.FromSeconds(15), Nothing)
                Dim started1 As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim block1 As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim remote1 As New FakeRemoteSession() With {.DownloadStarted = started1, .BlockDownloadGate = block1}
                remote1.PutFile("/share/transient.bin", "hello-transient")
                Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remote1)}

                Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False})
                    Await jobs.HandleStartAsync(
                        New SharePeerCopyStartContext(ControllerA, "r-tr", Function() watch1.IsPermitted, watch1, catalog, peer.Context),
                        StartJson("job-transient", peer.ResourceId, "dst-1", New String() {"transient.bin"}),
                        CancellationToken.None)
                    Await started1.Task.WaitAsync(TimeSpan.FromSeconds(5))

                    ' Transient skew/contention must keep the job alive and recover.
                    outcome = ExchangeCommandPermissionCheckOutcome.Transient
                    target.NotifyPermissionsChanged()
                    Assert.True(watch1.IsPermitted)
                    Assert.False(watch1.IsRevoked)

                    outcome = ExchangeCommandPermissionCheckOutcome.Permitted
                    target.NotifyPermissionsChanged()
                    block1.TrySetResult(True)
                    Await jobs.WaitForJobAsync(ControllerA, "job-transient", CancellationToken.None)

                    Dim okStatus = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-transient")))
                    Assert.Equal(RemoteControlPeerCopyState.Done, okStatus.State)
                    Assert.Equal("hello-transient", File.ReadAllText(Path.Combine(rootDir, "transient.bin")))
                    watch1.Dispose()

                    ' Hard revocation must abort immediately even with a non-zero grace window.
                    Dim outcome2 As ExchangeCommandPermissionCheckOutcome = ExchangeCommandPermissionCheckOutcome.Permitted
                    Dim watch2 As New ExchangeCommandPermissionWatch(target, Function() outcome2, Function() clockUtc, TimeSpan.FromSeconds(15), Nothing)
                    Dim started2 As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                    Dim block2 As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                    Dim remote2 As New FakeRemoteSession() With {.DownloadStarted = started2, .BlockDownloadGate = block2}
                    remote2.PutFile("/share/hard.bin", "data")
                    dialer.NextResult = SharePeerCopyDialResult.Success(remote2)

                    Await jobs.HandleStartAsync(
                        New SharePeerCopyStartContext(ControllerA, "r-hard", Function() watch2.IsPermitted, watch2, catalog, peer.Context),
                        StartJson("job-hard", peer.ResourceId, "dst-1", New String() {"hard.bin"}),
                        CancellationToken.None)
                    Await started2.Task.WaitAsync(TimeSpan.FromSeconds(5))

                    outcome2 = ExchangeCommandPermissionCheckOutcome.HardRevoked
                    Assert.False(watch2.IsPermitted)
                    Assert.True(watch2.IsRevoked)
                    Await jobs.WaitForJobAsync(ControllerA, "job-hard", CancellationToken.None)

                    Dim revStatus = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-hard")))
                    Assert.Equal(RemoteControlPeerCopyState.Cancelled, revStatus.State)
                    Assert.Equal("not-permitted", revStatus.JobReason)
                    Assert.True(remote2.Disposed)
                    Assert.Empty(Directory.GetFiles(rootDir, "*.part"))
                    watch2.Dispose()
                End Using
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    ' ---- 10. optional push direction happy path & copy-only preservation -------------------------------------------

    <Fact>
    Public Async Function Jobs_push_copies_to_peer_without_deleting_local_source() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim srcFile As String = Path.Combine(rootDir, "clip.txt")
            File.WriteAllText(srcFile, "hello-push")
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("src-1", rootDir)
            Dim remote As New FakeRemoteSession()
            remote.PutFile("/share/clip.txt", "existing-remote")
            Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remote)}

            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False})
                Dim ans = Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-push", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-push", "src-1", peer.ResourceId, New String() {"clip.txt"}, direction:="push"),
                    CancellationToken.None)
                Assert.Equal(RemoteControlStatus.Accepted, ans.Status)
                Await jobs.WaitForJobAsync(ControllerA, "job-push", CancellationToken.None)

                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-push")))
                Assert.Equal(RemoteControlPeerCopyState.Done, status.State)
                Assert.Single(status.CompletedItems)
                Assert.Equal("clip (2).txt", status.CompletedItems(0).TargetName)
                Assert.True(status.CompletedItems(0).Verified)
                Assert.True(File.Exists(srcFile)) ' copy-only: source NEVER deleted
                Assert.Equal("existing-remote", Encoding.UTF8.GetString(remote.Files("/share/clip.txt")))
                Assert.Equal("hello-push", Encoding.UTF8.GetString(remote.Files("/share/clip (2).txt")))
                Assert.True(remote.Disposed)
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    ' ---- 11. static guard checks -----------------------------------------------------------------------------------

    <Fact>
    Public Sub PeerCopy_engine_sources_contain_no_ui_clipboard_tunnel_or_secret_logs()
        Dim files As String() = {
            "Core\SharePeerCopyValidation.vb",
            "Core\SharePeerCopyLocal.vb",
            "Core\SharePeerCopyDirectSftp.vb",
            "Core\SharePeerCopyJobs.vb"
        }
        Dim companionDir As String = Nothing
        For Each seed As String In New String() {AppContext.BaseDirectory, Directory.GetCurrentDirectory()}
            Dim probe As New DirectoryInfo(seed)
            While probe IsNot Nothing
                Dim candidate As String = Path.Combine(probe.FullName, "src", "FastMediaSorterCompanion")
                If Directory.Exists(candidate) Then
                    companionDir = candidate
                    Exit While
                End If
                probe = probe.Parent
            End While
            If companionDir IsNot Nothing Then Exit For
        Next
        Assert.NotNull(companionDir)
        For Each rel As String In files
            Dim fullPath As String = Path.Combine(companionDir, rel)
            Assert.True(File.Exists(fullPath), "Missing source file: " & rel)
            Dim code As String = ExchangeTestSupport.CodeOnly(File.ReadAllText(fullPath))
            Assert.Contains("Option Explicit On", code, StringComparison.Ordinal)
            Assert.Contains("Option Strict On", code, StringComparison.Ordinal)
            Assert.DoesNotContain("MessageBox", code, StringComparison.Ordinal)
            Assert.DoesNotContain("Clipboard.", code, StringComparison.Ordinal)
            Assert.DoesNotContain("ExchangeTunnel", code, StringComparison.Ordinal)
            Assert.DoesNotContain("ExchangeForwarder", code, StringComparison.Ordinal)
            Assert.DoesNotContain("ExchangeDataStream", code, StringComparison.Ordinal)
            Assert.DoesNotContain("AppFileLogger", code, StringComparison.Ordinal)
        Next
    End Sub

    ' ---- 12. regression tests for umbrella audit findings 1-11 & unchecked seams -----------------------------------

    <Fact>
    Public Async Function Pull_rejects_drive_relative_colon_reserved_and_normalized_peer_names() As Task
        Dim rootDir As String = CreateTempDir()
        Dim cwdDir As String = Environment.CurrentDirectory
        Dim plantedName As String = Path.GetPathRoot(rootDir).Substring(0, 1) & ":fms_planted_test.dll"
        Dim cwdCheckPath As String = Path.Combine(cwdDir, "fms_planted_test.dll")
        Try
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-1", rootDir)
            Dim remote As New FakeRemoteSession()
            remote.PutFile("/share/dir/" & plantedName, "evil")
            remote.PutFile("/share/dir/...", "evil-dots")
            remote.PutFile("/share/dir/.. ", "evil-trail")
            remote.PutFile("/share/dir/CON", "evil-con")
            remote.PutFile("/share/dir/a:b.txt", "evil-ads")
            remote.PutFile("/share/dir/safe.txt", "good")
            Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remote)}

            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False})
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-names", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-names", peer.ResourceId, "dst-1", New String() {"dir"}), CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-names", CancellationToken.None)
                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-names")))
                Assert.Equal(RemoteControlPeerCopyState.[Partial], status.State)
                Assert.Single(status.CompletedItems)
                Assert.False(status.CompletedItems(0).Verified)
                Assert.Equal(5, status.Failures.Count)
                Assert.False(File.Exists(cwdCheckPath))
                Assert.True(File.Exists(Path.Combine(rootDir, "dir", "safe.txt")))
            End Using

            Dim confinement As New SharePeerCopyLocalConfinement()
            Dim tracker As New SharePeerCopyPartTracker()
            For Each bad As String In {"C:escape", "CON", ".. "}
                Assert.False(SharePeerCopyAtomicWriter.AllocateDestinationFolder(confinement, rootDir, rootDir, bad).Ok)
                Dim wr = Await SharePeerCopyAtomicWriter.WriteAndCommitAsync(
                    confinement, rootDir, rootDir, bad, 1,
                    Async Function(s, tok)
                        Await s.WriteAsync(New Byte() {1}, tok)
                        Return 1L
                    End Function, tracker, CancellationToken.None)
                Assert.False(wr.Ok)
            Next
        Finally
            If File.Exists(cwdCheckPath) Then File.Delete(cwdCheckPath)
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Push_concurrent_and_rename_race_never_overwrite_files_or_merge_folders() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            File.WriteAllText(Path.Combine(rootDir, "IMG_1.jpg"), "data-1")
            Directory.CreateDirectory(Path.Combine(rootDir, "album"))
            File.WriteAllText(Path.Combine(rootDir, "album", "p.jpg"), "album-data")

            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("src-1", rootDir)
            Dim sharedRemote As New FakeRemoteSession()
            Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(sharedRemote)}

            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False})
                Dim t1 = jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "rp-1", Function() True, Nothing, catalog, peer.Context),
                    StartJson("push-1", "src-1", peer.ResourceId, New String() {"IMG_1.jpg", "album"}, direction:="push"), CancellationToken.None)
                Dim t2 = jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerB, "rp-2", Function() True, Nothing, catalog, peer.Context),
                    StartJson("push-2", "src-1", peer.ResourceId, New String() {"IMG_1.jpg", "album"}, direction:="push"), CancellationToken.None)
                Await Task.WhenAll(t1, t2)
                Await Task.WhenAll(
                    jobs.WaitForJobAsync(ControllerA, "push-1", CancellationToken.None),
                    jobs.WaitForJobAsync(ControllerB, "push-2", CancellationToken.None))

                Assert.True(sharedRemote.Files.ContainsKey("/share/IMG_1.jpg"))
                Assert.True(sharedRemote.Files.ContainsKey("/share/IMG_1 (2).jpg"))
                Assert.True(sharedRemote.Directories.Contains("/share/album"))
                Assert.True(sharedRemote.Directories.Contains("/share/album (2)"))
            End Using

            ' Server returning CopyFailed on rename conflict triggers retry to next free name.
            Dim raceRemote As New FakeRemoteSession() With {.ThrowCopyFailedOnRenameOnce = True}
            Dim raceDialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(raceRemote)}
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = raceDialer, .EnableBackgroundSweep = False})
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "rp-race", Function() True, Nothing, catalog, peer.Context),
                    StartJson("push-race", "src-1", peer.ResourceId, New String() {"IMG_1.jpg"}, direction:="push"), CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "push-race", CancellationToken.None)
                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("push-race")))
                Assert.Equal(RemoteControlPeerCopyState.Done, status.State)
                Assert.Equal("IMG_1 (2).jpg", status.CompletedItems(0).TargetName)
                Assert.Equal("raced-existing", Encoding.UTF8.GetString(raceRemote.Files("/share/IMG_1.jpg")))
                Assert.Equal("data-1", Encoding.UTF8.GetString(raceRemote.Files("/share/IMG_1 (2).jpg")))
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Push_walk_rejects_in_root_canonical_cycle_without_looping() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim subA As String = Path.Combine(rootDir, "a")
            Dim loopDir As String = Path.Combine(subA, "loop")
            Directory.CreateDirectory(loopDir)
            File.WriteAllText(Path.Combine(subA, "ok.txt"), "ok")

            Dim confinement As New SharePeerCopyLocalConfinement(
                resolveLink:=Function(seg)
                                 If String.Equals(seg, loopDir, StringComparison.OrdinalIgnoreCase) Then Return subA
                                 Return String.Empty
                             End Function)
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("src-1", rootDir)
            Dim remote As New FakeRemoteSession()
            Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remote)}

            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .Confinement = confinement, .EnableBackgroundSweep = False})
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-loop", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-loop", "src-1", peer.ResourceId, New String() {"a"}, direction:="push"), CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-loop", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))
                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-loop")))
                Assert.Equal(RemoteControlPeerCopyState.[Partial], status.State)
                Assert.Single(status.CompletedItems)
                Assert.False(status.CompletedItems(0).Verified)
                Assert.Contains(status.Failures, Function(f) f.Reason = RemoteControlPeerCopyReasons.SourceDenied)
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Mid_job_readonly_pin_or_repointed_root_aborts_and_leaves_no_file() As Task
        Dim scenarios As String() = {"readonly", "pin", "repoint"}
        For Each mode As String In scenarios
            Dim rootDir As String = CreateTempDir()
            Dim otherDir As String = CreateTempDir()
            Try
                Dim peer As New PeerFixture()
                Dim catalog As New FakeLocalCatalog()
                catalog.AddRoot("dst-1", rootDir)
                Dim started As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim gate As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim remote As New FakeRemoteSession() With {.DownloadStarted = started, .BlockDownloadGate = gate}
                remote.PutFile("/share/file.bin", "payload")
                Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remote)}

                Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False})
                    Await jobs.HandleStartAsync(
                        New SharePeerCopyStartContext(ControllerA, "rm-" & mode, Function() True, Nothing, catalog, peer.Context),
                        StartJson("job-" & mode, peer.ResourceId, "dst-1", New String() {"file.bin"}), CancellationToken.None)
                    Await started.Task.WaitAsync(TimeSpan.FromSeconds(5))

                    Select Case mode
                        Case "readonly" : catalog.AddRoot("dst-1", rootDir, isReadOnly:=True)
                        Case "pin" : catalog.AddRoot("dst-1", rootDir, hasPin:=True, pinAuthorized:=False)
                        Case "repoint" : catalog.AddRoot("dst-1", otherDir)
                    End Select

                    jobs.RevalidateActiveJobs()
                    gate.TrySetResult(True)
                    Await jobs.WaitForJobAsync(ControllerA, "job-" & mode, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))
                    Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-" & mode)))
                    Assert.Equal(RemoteControlPeerCopyState.Cancelled, status.State)
                    Assert.Equal(If(mode = "pin", "pin-required", "destination-denied"), status.JobReason)
                    Assert.Empty(Directory.GetFiles(rootDir, "*"))
                    Assert.Empty(Directory.GetFiles(otherDir, "*"))
                End Using
            Finally
                DeleteDirQuietly(rootDir)
                DeleteDirQuietly(otherDir)
            End Try
        Next
    End Function

    <Theory>
    <InlineData("pull", "continues")>
    <InlineData("push", "continues")>
    <InlineData("pull", "refused")>
    <InlineData("push", "refused")>
    <InlineData("pull", "source-changed")>
    <InlineData("push", "source-changed")>
    <InlineData("push", "part-short")>
    Public Async Function Dropped_file_continues_from_confirmed_byte_or_restarts(direction As String, mode As String) As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim pull As Boolean = direction = "pull"
            Dim content As Byte() = Enumerable.Range(0, 1000).Select(Function(i) CByte(i Mod 251)).ToArray()
            Dim expected As Byte() = If(mode = "source-changed", content.Concat(content).ToArray(), content)
            Dim stamp As New DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)
            Dim localFile As String = Path.Combine(rootDir, "a.bin")
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("local-1", rootDir)

            Dim s1 As New FakeRemoteSession() With {.DropHalfOnce = True}
            Dim s2 As New FakeRemoteSession(sharedBacking:=s1) With {.RefuseOffset = (mode = "refused")}
            If pull Then
                s1.PutBytes("/share/a.bin", content, stamp)
            Else
                File.WriteAllBytes(localFile, content)
                File.SetLastWriteTimeUtc(localFile, stamp)
            End If
            Dim dials As Integer = 0
            Dim dialer As New FakeDialer With {
                .SessionFactory = Function(p)
                                      If Interlocked.Increment(dials) = 1 Then Return SharePeerCopyDialResult.Success(s1)
                                      If mode = "source-changed" Then
                                          If pull Then
                                              s1.PutBytes("/share/a.bin", expected, stamp.AddMinutes(1))
                                          Else
                                              File.WriteAllBytes(localFile, expected)
                                          End If
                                      ElseIf mode = "part-short" Then
                                          Dim partPath As String = s1.Files.Keys.Single(Function(k) k.EndsWith(".part", StringComparison.Ordinal))
                                          s1.Files(partPath) = New Byte(4) {}
                                      End If
                                      Return SharePeerCopyDialResult.Success(s2)
                                  End Function
            }
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False})
                Dim json As String = If(pull,
                    StartJson("job-drop", peer.ResourceId, "local-1", New String() {"a.bin"}),
                    StartJson("job-drop", "local-1", peer.ResourceId, New String() {"a.bin"}, direction:="push"))
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-drop", Function() True, Nothing, catalog, peer.Context),
                    json, CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-drop", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))
                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-drop")))

                Assert.Equal(RemoteControlPeerCopyState.Done, status.State)
                Assert.Equal(CLng(expected.Length), status.BytesDone)
                Assert.Equal(CLng(expected.Length), status.BytesTotal)
                Dim copied As Byte() = If(pull, File.ReadAllBytes(Path.Combine(rootDir, "a.bin")), s1.Files("/share/a.bin"))
                Assert.Equal(expected, copied)
                Assert.Equal(If(mode = "continues", New Long() {500L}, Array.Empty(Of Long)()), s2.ResumedFrom.ToArray())
                Assert.DoesNotContain(s1.Files.Keys, Function(k) k.EndsWith(".part", StringComparison.Ordinal))
                Assert.Empty(Directory.GetFiles(rootDir, "*.part"))
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Jobs_reconnect_on_disconnect_refuse_host_key_mismatch_and_downgrade_on_connection_limit() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-1", rootDir)
            Dim events As New List(Of String)()
            Dim s1 As New FakeRemoteSession() With {.FailFirstDownloadReason = RemoteControlPeerCopyReasons.PeerDisconnected, .OnDispose = Sub() events.Add("dispose-1")}
            Dim s2 As New FakeRemoteSession()
            s1.PutFile("/share/a.txt", "reconnected-ok")
            s2.PutFile("/share/a.txt", "reconnected-ok")
            Dim dialCount As Integer = 0
            Dim dialer As New FakeDialer With {
                .SessionFactory = Function(p)
                                      Dim idx As Integer = Interlocked.Increment(dialCount)
                                      If idx = 1 Then Return SharePeerCopyDialResult.Success(s1)
                                      events.Add("dial-2")
                                      Return SharePeerCopyDialResult.Success(s2)
                                  End Function
            }
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False})
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-reconn", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-reconn", peer.ResourceId, "dst-1", New String() {"a.txt"}), CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-reconn", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))
                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-reconn")))
                Assert.Equal(RemoteControlPeerCopyState.Done, status.State)
                Assert.True(status.CompletedItems(0).Verified)
                Assert.Equal({"dispose-1", "dial-2"}, events.ToArray())
            End Using

            ' host-key-mismatch on reconnect aborts without retrying.
            Dim hkmDials As Integer = 0
            Dim hkmS1 As New FakeRemoteSession() With {.FailFirstDownloadReason = RemoteControlPeerCopyReasons.PeerDisconnected}
            hkmS1.PutFile("/share/b.txt", "x")
            Dim hkmDialer As New FakeDialer With {
                .SessionFactory = Function(p)
                                      Dim idx As Integer = Interlocked.Increment(hkmDials)
                                      If idx = 1 Then Return SharePeerCopyDialResult.Success(hkmS1)
                                      Return SharePeerCopyDialResult.Fail(RemoteControlPeerCopyReasons.HostKeyMismatch)
                                  End Function
            }
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = hkmDialer, .EnableBackgroundSweep = False})
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-hkm-rec", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-hkm-rec", peer.ResourceId, "dst-1", New String() {"b.txt"}), CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-hkm-rec", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))
                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-hkm-rec")))
                Assert.Equal(RemoteControlPeerCopyState.Failed, status.State)
                Assert.Equal("host-key-mismatch", status.JobReason)
                Assert.Equal(2, hkmDials)
            End Using

            ' Connection-limit classification and pool lane downgrade.
            Assert.True(SharePeerCopySshNetDialer.LooksLikeConnectionLimit(
                New Renci.SshNet.Common.SshConnectionException("limit", Renci.SshNet.Messages.Transport.DisconnectReason.TooManyConnections)))
            Assert.True(SharePeerCopySshNetDialer.LooksLikeConnectionLimit(
                New Renci.SshNet.Common.SshException("The server response does not contain SSH protocol identification")))

            Dim resolved = SharePeerCopyPeerResolver.Resolve(peer.Context, peer.ResourceId).Peer
            Dim limitDialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Fail(RemoteControlPeerCopyReasons.DirectUnreachable, isConnectionLimit:=True)}
            Using pool As New SharePeerCopySessionPool(resolved, limitDialer, peer.PinStore, TimeSpan.FromSeconds(5), New FakeRemoteSession(), maxLanes:=3)
                Assert.Null(Await pool.TryOpenAdditionalLaneAsync(CancellationToken.None))
                Assert.Equal(1, pool.MaxLanes)
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Sub ClassifySshException_maps_sftp_status_disk_full_direction_and_transport_errors()
        Assert.Equal("copy-failed", SharePeerCopySshNetSession.ClassifySshException(
            New Renci.SshNet.Common.SftpException(Renci.SshNet.Sftp.StatusCode.Failure, "locked"), isWriteToDestination:=False, isConnected:=True).Reason)
        Assert.Equal("disk-full", SharePeerCopySshNetSession.ClassifySshException(
            New Renci.SshNet.Common.SftpException(Renci.SshNet.Sftp.StatusCode.Failure, "No space left on device"), isWriteToDestination:=True, isConnected:=True).Reason)
        Assert.Equal("peer-disconnected", SharePeerCopySshNetSession.ClassifySshException(
            New Renci.SshNet.Common.SftpException(Renci.SshNet.Sftp.StatusCode.Failure, "dropped"), isWriteToDestination:=True, isConnected:=False).Reason)
        Assert.Equal("destination-denied", SharePeerCopySshNetSession.ClassifySshException(
            New Renci.SshNet.Common.SftpPermissionDeniedException("ro"), isWriteToDestination:=True, isConnected:=True).Reason)
        Assert.Equal("source-denied", SharePeerCopySshNetSession.ClassifySshException(
            New Renci.SshNet.Common.SftpPermissionDeniedException("ro"), isWriteToDestination:=False, isConnected:=True).Reason)
        Assert.Equal("destination-denied", SharePeerCopySshNetSession.ClassifySshException(
            New Renci.SshNet.Common.SftpPathNotFoundException("missing"), isWriteToDestination:=True, isConnected:=True).Reason)
        Assert.Equal("source-not-found", SharePeerCopySshNetSession.ClassifySshException(
            New Renci.SshNet.Common.SftpPathNotFoundException("missing"), isWriteToDestination:=False, isConnected:=True).Reason)
        Assert.Equal("peer-disconnected", SharePeerCopySshNetSession.ClassifySshException(
            New Renci.SshNet.Common.SshConnectionException("lost"), isWriteToDestination:=False, isConnected:=False).Reason)
    End Sub

    <Fact>
    Public Async Function Push_verifies_remote_part_size_before_rename() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            File.WriteAllText(Path.Combine(rootDir, "check.txt"), "1234567890")
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("src-1", rootDir)
            Dim remote As New FakeRemoteSession() With {
                .OverrideStatSize = Function(p) If(p.EndsWith(".part", StringComparison.Ordinal), 5L, CType(Nothing, Nullable(Of Long)))
            }
            Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remote)}
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False})
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-stat", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-stat", "src-1", peer.ResourceId, New String() {"check.txt"}, direction:="push"), CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-stat", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))
                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-stat")))
                Assert.Equal(RemoteControlPeerCopyState.Failed, status.State)
                Assert.Equal("copy-failed", status.JobReason)
                Assert.Empty(status.CompletedItems)
                Assert.False(remote.Files.ContainsKey("/share/check.txt"))
                Assert.NotEmpty(remote.DeletedParts)
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Cancel_aborts_blocking_transport_promptly_and_cleans_part() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-1", rootDir)
            Dim started As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim block As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim remote As New FakeRemoteSession() With {
                .DownloadStarted = started,
                .BlockDownloadGate = block,
                .IgnoreCancellationOnDownload = True,
                .OnAbort = Sub() block.TrySetCanceled()
            }
            remote.PutFile("/share/stuck.bin", "data")
            Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remote)}
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {
                .Dialer = dialer,
                .EnableBackgroundSweep = False,
                .CancelWaitTimeout = TimeSpan.FromSeconds(5)
            })
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-stuck", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-stuck", peer.ResourceId, "dst-1", New String() {"stuck.bin"}), CancellationToken.None)
                Await started.Task.WaitAsync(TimeSpan.FromSeconds(5))
                Assert.NotEmpty(Directory.GetFiles(rootDir, "*.part"))

                Dim cancelRes = RemoteControlPeerCopyCancelResult.FromAnswer(
                    Await jobs.HandleCancelAsync(ControllerA, CancelJson("job-stuck")))
                Assert.True(cancelRes.Cancelled)
                Await jobs.WaitForJobAsync(ControllerA, "job-stuck", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))
                Assert.True(remote.AbortCount >= 1)
                Assert.Empty(Directory.GetFiles(rootDir, "*.part"))
                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-stuck")))
                Assert.Equal(RemoteControlPeerCopyState.Cancelled, status.State)
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Sub PeerResolver_opens_grant_record_and_rejects_changed_grant_sender_key()
        Dim ownId As String = ExchangeIds.NewId()
        Dim ownerId As String = ExchangeIds.NewId()
        Dim grantId As String = ExchangeIds.NewId()
        Dim resourceId As String = ExchangeIds.NewId()
        Dim ownKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
        Dim ownerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
        Dim otherOwnerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()

        Dim sealedDir As New FakeSealedDirectory(ownId, ownKey)
        Dim trust As New ExchangeMemorySealedTrustStore()
        Dim code As New FmsSftpCode({"192.168.1.90"}, 2222, "fms", "pw", ValidFp, "", "", False)
        Dim accessJson As String = String.Empty
        Assert.True(ExchangeResourceAccess.TryBuild(code, "/share", accessJson))

        Dim grantBox1 As String = String.Empty
        Assert.True(ExchangeSealedAccess.SealGrant(accessJson, grantId, ownerId, ownerKey,
            {New ExchangeSealedRecipient(ownId, ownKey.Kem)}, grantBox1))
        Dim recJson1 As String = "{""resourceId"":""" & resourceId & """,""deviceId"":""" & ownerId & """,""grantId"":""" & grantId &
            """,""kind"":""sftp-share"",""name"":""GuestShare"",""updatedAt"":""2026-12-29T10:00:00.000Z""," &
            """sealed"":" & grantBox1 & ",""hostKeyFingerprint"":""" & ValidFp & """,""root"":""/share""}"
        Dim rec1 As ExchangeResourceRecord = Nothing
        Assert.True(ExchangeRecordReader.TryReadResource(recJson1, rec1))

        Dim ctx1 As New SharePeerCopyPeerDirectoryContext("entry-1",
            New ExchangeDirectorySnapshot(1, Array.Empty(Of ExchangeDeviceRecord)(), {rec1}, Array.Empty(Of ExchangeBroadcastRecord)()),
            sealedDir, trust, ownKey, isPersonalMode:=False, pinStore:=New FakePinStore())
        Dim okRes = SharePeerCopyPeerResolver.Resolve(ctx1, resourceId)
        Assert.True(okRes.Ok)
        Assert.Equal("192.168.1.90", okRes.Peer.DirectHosts(0))

        ' Second grant box from a different key under the same grantId MUST be refused.
        Dim grantBox2 As String = String.Empty
        Assert.True(ExchangeSealedAccess.SealGrant(accessJson, grantId, ownerId, otherOwnerKey,
            {New ExchangeSealedRecipient(ownId, ownKey.Kem)}, grantBox2))
        Dim recJson2 As String = "{""resourceId"":""" & resourceId & """,""deviceId"":""" & ownerId & """,""grantId"":""" & grantId &
            """,""kind"":""sftp-share"",""name"":""GuestShare"",""updatedAt"":""2026-12-29T10:01:00.000Z""," &
            """sealed"":" & grantBox2 & ",""hostKeyFingerprint"":""" & ValidFp & """,""root"":""/share""}"
        Dim rec2 As ExchangeResourceRecord = Nothing
        Assert.True(ExchangeRecordReader.TryReadResource(recJson2, rec2))
        Dim ctx2 As New SharePeerCopyPeerDirectoryContext("entry-1",
            New ExchangeDirectorySnapshot(2, Array.Empty(Of ExchangeDeviceRecord)(), {rec2}, Array.Empty(Of ExchangeBroadcastRecord)()),
            sealedDir, trust, ownKey, isPersonalMode:=False, pinStore:=New FakePinStore())
        Dim badRes = SharePeerCopyPeerResolver.Resolve(ctx2, resourceId)
        Assert.False(badRes.Ok)
        Assert.Equal("not-permitted", badRes.Reason)
    End Sub

    <Fact>
    Public Async Function RemoteCommandRunner_refuses_peer_copy_over_drive_carrier() As Task
        Dim runner As New RemoteCommandRunner(Function() Nothing)
        Dim driveCtx As New RemoteControlExecutionContext(
            Nothing, Nothing, ExchangeDeviceAgent.DriveCommandEntryId, "req-drive",
            New RemoteControlControllerRef(ControllerA, "KEM", "Ctrl"),
            RemoteControlPeerCopyVerbs.Start, RemoteControlConsentOutcome.Allow, Function() True)
        Dim ans As RemoteControlAnswer = Await runner.RunWithContextAsync(
            driveCtx, StartJson("j-drive", "src-1", "dst-1", {"a.jpg"}), CancellationToken.None)
        Assert.Equal(RemoteControlStatus.Refused, ans.Status)
        Assert.Equal("unsupported", ans.Reason)
    End Function

    ' ---- 13. file modified date preservation (FMSWIN-1562) --------------------------------------------------------

    <Fact>
    Public Async Function Pull_preserves_remote_file_modified_time_for_single_file_and_folder() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim singleDate As New DateTime(2024, 5, 10, 14, 30, 0, DateTimeKind.Utc)
            Dim nestedDate As New DateTime(2023, 8, 22, 9, 15, 45, DateTimeKind.Utc)
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-1", rootDir)
            Dim remote As New FakeRemoteSession()
            remote.PutFile("/share/single.jpg", "one", singleDate)
            remote.PutFile("/share/album/nested.jpg", "two", nestedDate)
            Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remote)}

            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False})
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-pull-dates", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-pull-dates", peer.ResourceId, "dst-1", New String() {"single.jpg", "album"}), CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-pull-dates", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))
                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-pull-dates")))
                Assert.Equal(RemoteControlPeerCopyState.Done, status.State)
                Assert.Empty(status.Failures)

                Dim landedSingle As DateTime = File.GetLastWriteTimeUtc(Path.Combine(rootDir, "single.jpg"))
                Dim landedNested As DateTime = File.GetLastWriteTimeUtc(Path.Combine(rootDir, "album", "nested.jpg"))
                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(singleDate, landedSingle),
                            "Expected " & singleDate.ToString("O") & " got " & landedSingle.ToString("O"))
                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(nestedDate, landedNested),
                            "Expected " & nestedDate.ToString("O") & " got " & landedNested.ToString("O"))
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Push_sets_modified_time_before_rename_and_verifies_on_readback() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim singleDate As New DateTime(2024, 4, 18, 12, 0, 0, DateTimeKind.Utc)
            Dim nestedDate As New DateTime(2023, 11, 5, 19, 45, 10, DateTimeKind.Utc)
            Dim singlePath As String = Path.Combine(rootDir, "single.jpg")
            Dim nestedDir As String = Path.Combine(rootDir, "folder")
            Directory.CreateDirectory(nestedDir)
            Dim nestedPath As String = Path.Combine(nestedDir, "nested.jpg")
            File.WriteAllText(singlePath, "alpha")
            File.SetLastWriteTimeUtc(singlePath, singleDate)
            File.WriteAllText(nestedPath, "beta")
            File.SetLastWriteTimeUtc(nestedPath, nestedDate)

            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("src-1", rootDir)
            Dim remote As New FakeRemoteSession()
            Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remote)}

            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False})
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-push-dates", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-push-dates", "src-1", peer.ResourceId, New String() {"single.jpg", "folder"}, direction:="push"), CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-push-dates", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))
                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-push-dates")))
                Assert.Equal(RemoteControlPeerCopyState.Done, status.State)
                Assert.Empty(status.Failures)
                Assert.Equal(0L, jobs.GetDateNotKeptCount(ControllerA, "job-push-dates"))
                Assert.Equal(3, remote.SetLastWriteTimeLog.Count)
                Assert.Equal(2, remote.SetLastWriteTimeLog.FindAll(Function(p) p.EndsWith(".part", StringComparison.Ordinal)).Count)
                Assert.Equal("/share/folder", remote.SetLastWriteTimeLog(remote.SetLastWriteTimeLog.Count - 1))
                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(singleDate, remote.ModTimes("/share/single.jpg")))
                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(nestedDate, remote.ModTimes("/share/folder/nested.jpg")))
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Push_against_old_target_ignoring_setstat_succeeds_without_retry() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim filePath As String = Path.Combine(rootDir, "legacy.jpg")
            File.WriteAllText(filePath, "payload")
            File.SetLastWriteTimeUtc(filePath, New DateTime(2023, 2, 1, 10, 0, 0, DateTimeKind.Utc))

            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("src-1", rootDir)
            Dim remote As New FakeRemoteSession() With {.IgnoreSetLastWriteTime = True}
            Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remote)}

            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False})
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-push-old", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-push-old", "src-1", peer.ResourceId, New String() {"legacy.jpg"}, direction:="push"), CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-push-old", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))
                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-push-old")))
                Assert.Equal(RemoteControlPeerCopyState.Done, status.State)
                Assert.Empty(status.Failures)
                Assert.Single(remote.SetLastWriteTimeLog)
                Assert.Equal(1L, jobs.GetDateNotKeptCount(ControllerA, "job-push-old"))
                Assert.True(remote.Files.ContainsKey("/share/legacy.jpg"))
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Sub Sftp_timestamp_range_rejects_pre_1970_and_post_2105()
        Assert.False(SharePeerCopySshNetSession.IsValidSftpTimestamp(New DateTime(1969, 12, 31, 23, 59, 59, DateTimeKind.Utc)))
        Assert.False(SharePeerCopySshNetSession.IsValidSftpTimestamp(New DateTime(2106, 1, 1, 0, 0, 0, DateTimeKind.Utc)))
        Assert.True(SharePeerCopySshNetSession.IsValidSftpTimestamp(New DateTime(1970, 1, 1, 0, 0, 1, DateTimeKind.Utc)))
        Assert.True(SharePeerCopySshNetSession.IsValidSftpTimestamp(New DateTime(2105, 12, 31, 23, 59, 59, DateTimeKind.Utc)))

        Dim t0 As New DateTime(2024, 6, 1, 12, 0, 0, DateTimeKind.Utc)
        Assert.True(SharePeerCopySshNetSession.TimestampsMatch(t0, t0.AddSeconds(2.0)))
        Assert.True(SharePeerCopySshNetSession.TimestampsMatch(t0, t0.AddSeconds(-2.0)))
        Assert.False(SharePeerCopySshNetSession.TimestampsMatch(t0, t0.AddSeconds(2.1)))
        Assert.False(SharePeerCopySshNetSession.TimestampsMatch(t0, Nothing))
    End Sub

    <Fact>
    Public Async Function Pull_preserves_nested_and_top_level_folder_modified_times_after_writing_files() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim topDirDate As New DateTime(2009, 6, 15, 10, 20, 30, DateTimeKind.Utc)
            Dim innerDirDate As New DateTime(2011, 3, 4, 8, 15, 0, DateTimeKind.Utc)
            Dim deepDirDate As New DateTime(2015, 11, 22, 18, 45, 12, DateTimeKind.Utc)
            Dim emptyDirDate As New DateTime(2012, 7, 1, 0, 0, 0, DateTimeKind.Utc)
            Dim rootFileDate As New DateTime(2010, 1, 2, 3, 4, 5, DateTimeKind.Utc)
            Dim midFileDate As New DateTime(2013, 5, 6, 7, 8, 9, DateTimeKind.Utc)
            Dim leafFileDate As New DateTime(2016, 9, 10, 11, 12, 13, DateTimeKind.Utc)

            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-1", rootDir)
            Dim remote As New FakeRemoteSession()
            remote.PutDirectory("/share/Sub 2009", topDirDate)
            remote.PutDirectory("/share/Sub 2009/Inner", innerDirDate)
            remote.PutDirectory("/share/Sub 2009/Inner/Deep", deepDirDate)
            remote.PutDirectory("/share/Sub 2009/EmptyChild", emptyDirDate)
            remote.PutFile("/share/Sub 2009/root.jpg", "root-data", rootFileDate)
            remote.PutFile("/share/Sub 2009/Inner/mid.jpg", "mid-data", midFileDate)
            remote.PutFile("/share/Sub 2009/Inner/Deep/leaf.jpg", "leaf-data", leafFileDate)
            Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remote)}

            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False})
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-pull-dir-dates", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-pull-dir-dates", peer.ResourceId, "dst-1", New String() {"Sub 2009"}), CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-pull-dir-dates", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))
                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-pull-dir-dates")))
                Assert.Equal(RemoteControlPeerCopyState.Done, status.State)
                Assert.Empty(status.Failures)
                Assert.Single(status.CompletedItems)
                Assert.True(status.CompletedItems(0).Verified)

                Dim landedTop As String = Path.Combine(rootDir, "Sub 2009")
                Dim landedInner As String = Path.Combine(landedTop, "Inner")
                Dim landedDeep As String = Path.Combine(landedInner, "Deep")
                Dim landedEmpty As String = Path.Combine(landedTop, "EmptyChild")

                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(topDirDate, Directory.GetLastWriteTimeUtc(landedTop)))
                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(innerDirDate, Directory.GetLastWriteTimeUtc(landedInner)))
                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(deepDirDate, Directory.GetLastWriteTimeUtc(landedDeep)))
                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(emptyDirDate, Directory.GetLastWriteTimeUtc(landedEmpty)))
                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(rootFileDate, File.GetLastWriteTimeUtc(Path.Combine(landedTop, "root.jpg"))))
                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(midFileDate, File.GetLastWriteTimeUtc(Path.Combine(landedInner, "mid.jpg"))))
                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(leafFileDate, File.GetLastWriteTimeUtc(Path.Combine(landedDeep, "leaf.jpg"))))
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Push_preserves_nested_and_top_level_folder_modified_times_post_order_after_commits() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim topDirDate As New DateTime(2009, 6, 15, 10, 20, 30, DateTimeKind.Utc)
            Dim innerDirDate As New DateTime(2011, 3, 4, 8, 15, 0, DateTimeKind.Utc)
            Dim deepDirDate As New DateTime(2015, 11, 22, 18, 45, 12, DateTimeKind.Utc)
            Dim emptyDirDate As New DateTime(2012, 7, 1, 0, 0, 0, DateTimeKind.Utc)
            Dim rootFileDate As New DateTime(2010, 1, 2, 3, 4, 5, DateTimeKind.Utc)
            Dim midFileDate As New DateTime(2013, 5, 6, 7, 8, 9, DateTimeKind.Utc)
            Dim leafFileDate As New DateTime(2016, 9, 10, 11, 12, 13, DateTimeKind.Utc)

            Dim topDir As String = Path.Combine(rootDir, "Sub 2009")
            Dim innerDir As String = Path.Combine(topDir, "Inner")
            Dim deepDir As String = Path.Combine(innerDir, "Deep")
            Dim emptyDir As String = Path.Combine(topDir, "EmptyChild")
            Directory.CreateDirectory(deepDir)
            Directory.CreateDirectory(emptyDir)

            Dim rootFile As String = Path.Combine(topDir, "root.jpg")
            Dim midFile As String = Path.Combine(innerDir, "mid.jpg")
            Dim leafFile As String = Path.Combine(deepDir, "leaf.jpg")
            File.WriteAllText(rootFile, "root-data")
            File.SetLastWriteTimeUtc(rootFile, rootFileDate)
            File.WriteAllText(midFile, "mid-data")
            File.SetLastWriteTimeUtc(midFile, midFileDate)
            File.WriteAllText(leafFile, "leaf-data")
            File.SetLastWriteTimeUtc(leafFile, leafFileDate)

            Directory.SetLastWriteTimeUtc(deepDir, deepDirDate)
            Directory.SetLastWriteTimeUtc(innerDir, innerDirDate)
            Directory.SetLastWriteTimeUtc(emptyDir, emptyDirDate)
            Directory.SetLastWriteTimeUtc(topDir, topDirDate)

            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("src-1", rootDir)
            Dim remote As New FakeRemoteSession()
            Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remote)}

            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False})
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-push-dir-dates", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-push-dir-dates", "src-1", peer.ResourceId, New String() {"Sub 2009"}, direction:="push"), CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-push-dir-dates", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))
                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-push-dir-dates")))
                Assert.Equal(RemoteControlPeerCopyState.Done, status.State)
                Assert.Empty(status.Failures)
                Assert.Single(status.CompletedItems)
                Assert.True(status.CompletedItems(0).Verified)

                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(topDirDate, remote.ModTimes("/share/Sub 2009")))
                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(innerDirDate, remote.ModTimes("/share/Sub 2009/Inner")))
                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(deepDirDate, remote.ModTimes("/share/Sub 2009/Inner/Deep")))
                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(emptyDirDate, remote.ModTimes("/share/Sub 2009/EmptyChild")))
                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(rootFileDate, remote.ModTimes("/share/Sub 2009/root.jpg")))
                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(midFileDate, remote.ModTimes("/share/Sub 2009/Inner/mid.jpg")))
                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(leafFileDate, remote.ModTimes("/share/Sub 2009/Inner/Deep/leaf.jpg")))

                Dim log As List(Of String) = remote.SetLastWriteTimeLog
                Dim idxDeep As Integer = log.IndexOf("/share/Sub 2009/Inner/Deep")
                Dim idxInner As Integer = log.IndexOf("/share/Sub 2009/Inner")
                Dim idxEmpty As Integer = log.IndexOf("/share/Sub 2009/EmptyChild")
                Dim idxTop As Integer = log.IndexOf("/share/Sub 2009")
                Assert.True(idxDeep >= 0 AndAlso idxInner >= 0 AndAlso idxEmpty >= 0 AndAlso idxTop >= 0)
                Dim lastPartIdx As Integer = log.FindLastIndex(Function(p) p.EndsWith(".part", StringComparison.Ordinal))
                Assert.True(lastPartIdx >= 0 AndAlso lastPartIdx < idxDeep AndAlso lastPartIdx < idxInner AndAlso lastPartIdx < idxEmpty AndAlso lastPartIdx < idxTop)
                Assert.True(idxDeep < idxInner AndAlso idxInner < idxTop)
                Assert.True(idxEmpty < idxTop)
                Assert.Equal("/share/Sub 2009", log(log.Count - 1))
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Push_when_peer_refuses_directory_mtime_still_succeeds_quietly() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim topDirDate As New DateTime(2009, 6, 15, 10, 20, 30, DateTimeKind.Utc)
            Dim innerDirDate As New DateTime(2011, 3, 4, 8, 15, 0, DateTimeKind.Utc)
            Dim leafFileDate As New DateTime(2016, 9, 10, 11, 12, 13, DateTimeKind.Utc)

            Dim topDir As String = Path.Combine(rootDir, "Sub 2009")
            Dim innerDir As String = Path.Combine(topDir, "Inner")
            Directory.CreateDirectory(innerDir)
            Dim leafFile As String = Path.Combine(innerDir, "leaf.jpg")
            File.WriteAllText(leafFile, "leaf-data")
            File.SetLastWriteTimeUtc(leafFile, leafFileDate)
            Directory.SetLastWriteTimeUtc(innerDir, innerDirDate)
            Directory.SetLastWriteTimeUtc(topDir, topDirDate)

            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("src-1", rootDir)
            Dim remote As New FakeRemoteSession() With {.RefuseDirectorySetLastWriteTime = True}
            Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remote)}

            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False})
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-push-refuse-dir-date", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-push-refuse-dir-date", "src-1", peer.ResourceId, New String() {"Sub 2009"}, direction:="push"), CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-push-refuse-dir-date", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))
                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-push-refuse-dir-date")))
                Assert.Equal(RemoteControlPeerCopyState.Done, status.State)
                Assert.Empty(status.Failures)
                Assert.Single(status.CompletedItems)
                Assert.True(status.CompletedItems(0).Verified)
                Assert.True(remote.Files.ContainsKey("/share/Sub 2009/Inner/leaf.jpg"))
                Assert.True(SharePeerCopySshNetSession.TimestampsMatch(leafFileDate, remote.ModTimes("/share/Sub 2009/Inner/leaf.jpg")))

                Dim idxInner As Integer = remote.SetLastWriteTimeLog.IndexOf("/share/Sub 2009/Inner")
                Dim idxTop As Integer = remote.SetLastWriteTimeLog.IndexOf("/share/Sub 2009")
                Assert.True(idxInner >= 0 AndAlso idxTop > idxInner)
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    ' ---- 14. pre-walk totals & progress (FMSWIN-1598) --------------------------------------------------------------

    <Fact>
    Public Async Function Pull_prewalks_folder_totals_before_first_transfer_and_never_hits_100_percent_mid_folder() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-1", rootDir)
            Dim remote As New FakeRemoteSession()
            remote.PutBytes("/share/top.bin", New Byte(49) {})
            remote.PutBytes("/share/load5/a.bin", New Byte(99) {})
            remote.PutBytes("/share/load5/sub/b.bin", New Byte(199) {})
            remote.PutBytes("/share/load5/sub/deep/c.bin", New Byte(299) {})
            remote.Directories.Add("/share/empty-dir")

            Dim snapshots As New List(Of RemoteControlPeerCopyStatusResult)()
            Dim jobsRef As SharePeerCopyJobs = Nothing
            remote.OnDownloadStartedAsync = Function(remotePath, tok)
                                                Dim snap = RemoteControlPeerCopyStatusResult.FromAnswer(
                                                    jobsRef.HandleStatus(ControllerA, StatusJson("job-pull-prewalk")))
                                                SyncLock snapshots
                                                    snapshots.Add(snap)
                                                End SyncLock
                                                Return Task.CompletedTask
                                            End Function

            Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remote)}
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False})
                jobsRef = jobs
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-pull-pw", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-pull-prewalk", peer.ResourceId, "dst-1", New String() {"top.bin", "load5", "empty-dir"}),
                    CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-pull-prewalk", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))

                Assert.Equal(4, snapshots.Count)
                For i As Integer = 0 To snapshots.Count - 1
                    Dim snap = snapshots(i)
                    Assert.Equal(RemoteControlPeerCopyState.Running, snap.State)
                    Assert.Equal(4L, snap.FilesTotal)
                    Assert.Equal(650L, snap.BytesTotal)
                    Assert.Equal(CLng(i), snap.FilesDone)
                    Assert.True(snap.FilesDone < snap.FilesTotal)
                    Assert.True(snap.BytesDone < snap.BytesTotal)
                Next

                Dim doneStatus = RemoteControlPeerCopyStatusResult.FromAnswer(
                    jobs.HandleStatus(ControllerA, StatusJson("job-pull-prewalk")))
                Assert.Equal(RemoteControlPeerCopyState.Done, doneStatus.State)
                Assert.Equal(4L, doneStatus.FilesDone)
                Assert.Equal(4L, doneStatus.FilesTotal)
                Assert.Equal(650L, doneStatus.BytesDone)
                Assert.Equal(650L, doneStatus.BytesTotal)
                Assert.Equal(3, doneStatus.CompletedItems.Count)
                Assert.All(doneStatus.CompletedItems, Sub(item) Assert.True(item.Verified))
                Assert.True(Directory.Exists(Path.Combine(rootDir, "empty-dir")))
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Push_prewalks_folder_totals_before_first_transfer_and_never_hits_100_percent_mid_folder() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            File.WriteAllBytes(Path.Combine(rootDir, "top.bin"), New Byte(49) {})
            Directory.CreateDirectory(Path.Combine(rootDir, "load5", "sub", "deep"))
            File.WriteAllBytes(Path.Combine(rootDir, "load5", "a.bin"), New Byte(99) {})
            File.WriteAllBytes(Path.Combine(rootDir, "load5", "sub", "b.bin"), New Byte(199) {})
            File.WriteAllBytes(Path.Combine(rootDir, "load5", "sub", "deep", "c.bin"), New Byte(299) {})
            Directory.CreateDirectory(Path.Combine(rootDir, "empty-dir"))

            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("src-1", rootDir)
            Dim remote As New FakeRemoteSession()

            Dim snapshots As New List(Of RemoteControlPeerCopyStatusResult)()
            Dim jobsRef As SharePeerCopyJobs = Nothing
            remote.OnUploadStartedAsync = Function(remotePath, tok)
                                              Dim snap = RemoteControlPeerCopyStatusResult.FromAnswer(
                                                  jobsRef.HandleStatus(ControllerA, StatusJson("job-push-prewalk")))
                                              SyncLock snapshots
                                                  snapshots.Add(snap)
                                              End SyncLock
                                              Return Task.CompletedTask
                                          End Function

            Dim dialer As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remote)}
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialer, .EnableBackgroundSweep = False})
                jobsRef = jobs
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-push-pw", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-push-prewalk", "src-1", peer.ResourceId, New String() {"top.bin", "load5", "empty-dir"}, direction:="push"),
                    CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-push-prewalk", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))

                Assert.Equal(4, snapshots.Count)
                For i As Integer = 0 To snapshots.Count - 1
                    Dim snap = snapshots(i)
                    Assert.Equal(RemoteControlPeerCopyState.Running, snap.State)
                    Assert.Equal(4L, snap.FilesTotal)
                    Assert.Equal(650L, snap.BytesTotal)
                    Assert.Equal(CLng(i), snap.FilesDone)
                    Assert.True(snap.FilesDone < snap.FilesTotal)
                    Assert.True(snap.BytesDone < snap.BytesTotal)
                Next

                Dim doneStatus = RemoteControlPeerCopyStatusResult.FromAnswer(
                    jobs.HandleStatus(ControllerA, StatusJson("job-push-prewalk")))
                Assert.Equal(RemoteControlPeerCopyState.Done, doneStatus.State)
                Assert.Equal(4L, doneStatus.FilesDone)
                Assert.Equal(4L, doneStatus.FilesTotal)
                Assert.Equal(650L, doneStatus.BytesDone)
                Assert.Equal(650L, doneStatus.BytesTotal)
                Assert.Equal(3, doneStatus.CompletedItems.Count)
                Assert.All(doneStatus.CompletedItems, Sub(item) Assert.True(item.Verified))
                Assert.True(remote.Directories.Contains("/share/empty-dir"))
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Pull_prewalk_handles_empty_folder_unreadable_subtree_symlink_and_cancel_cleanly() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-1", rootDir)

            ' Sub-case A: empty subdir, unreadable subdir, symlink, and valid file.
            Dim remoteA As New FakeRemoteSession()
            remoteA.PutFile("/share/mixed/good/a.txt", "12345")
            remoteA.Directories.Add("/share/mixed/bad-sub")
            remoteA.FailedListDirs("/share/mixed/bad-sub") = RemoteControlPeerCopyReasons.SourceDenied
            remoteA.Symlinks.Add("/share/mixed/link.txt")
            remoteA.Directories.Add("/share/mixed/empty-sub")

            Dim seenBeforeDownload As RemoteControlPeerCopyStatusResult = Nothing
            Dim jobsRefA As SharePeerCopyJobs = Nothing
            remoteA.OnDownloadStartedAsync = Function(remotePath, tok)
                                                 seenBeforeDownload = RemoteControlPeerCopyStatusResult.FromAnswer(
                                                     jobsRefA.HandleStatus(ControllerA, StatusJson("job-pull-mixed")))
                                                 Return Task.CompletedTask
                                             End Function

            Dim dialerA As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remoteA)}
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialerA, .EnableBackgroundSweep = False})
                jobsRefA = jobs
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-pull-mixed", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-pull-mixed", peer.ResourceId, "dst-1", New String() {"mixed"}),
                    CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-pull-mixed", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))

                Assert.NotNull(seenBeforeDownload)
                Assert.Equal(1L, seenBeforeDownload.FilesTotal)
                Assert.Equal(5L, seenBeforeDownload.BytesTotal)

                Dim statusA = RemoteControlPeerCopyStatusResult.FromAnswer(
                    jobs.HandleStatus(ControllerA, StatusJson("job-pull-mixed")))
                Assert.Equal(RemoteControlPeerCopyState.[Partial], statusA.State)
                Assert.Single(statusA.CompletedItems)
                Assert.False(statusA.CompletedItems(0).Verified)
                Assert.Contains(statusA.Failures, Function(f) f.Path = "mixed/bad-sub" AndAlso f.Reason = RemoteControlPeerCopyReasons.SourceDenied)
                Assert.Contains(statusA.Failures, Function(f) f.Path = "mixed/link.txt" AndAlso f.Reason = RemoteControlPeerCopyReasons.SourceDenied)
                Assert.True(File.Exists(Path.Combine(rootDir, "mixed", "good", "a.txt")))
                Assert.True(Directory.Exists(Path.Combine(rootDir, "mixed", "empty-sub")))
            End Using

            ' Sub-case B: cancel during pre-walk creates no destination folder and cleans up session.
            Dim listStarted As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim listGate As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim remoteB As New FakeRemoteSession() With {
                .BlockListDirPath = "/share/big/sub",
                .ListDirStarted = listStarted,
                .BlockListDirGate = listGate
            }
            remoteB.PutFile("/share/big/sub/file.txt", "hello")
            Dim dialerB As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remoteB)}
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialerB, .EnableBackgroundSweep = False})
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-pull-pw-cancel", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-pull-pw-cancel", peer.ResourceId, "dst-1", New String() {"big"}),
                    CancellationToken.None)
                Await listStarted.Task.WaitAsync(TimeSpan.FromSeconds(5))

                Dim midStatus = RemoteControlPeerCopyStatusResult.FromAnswer(
                    jobs.HandleStatus(ControllerA, StatusJson("job-pull-pw-cancel")))
                Assert.Equal(RemoteControlPeerCopyState.Running, midStatus.State)
                Assert.Equal(0L, midStatus.FilesDone)
                Assert.Equal(0L, midStatus.BytesDone)

                Dim cancelRes = RemoteControlPeerCopyCancelResult.FromAnswer(
                    Await jobs.HandleCancelAsync(ControllerA, CancelJson("job-pull-pw-cancel")))
                Assert.True(cancelRes.Cancelled)
                Await jobs.WaitForJobAsync(ControllerA, "job-pull-pw-cancel", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))

                Dim doneB = RemoteControlPeerCopyStatusResult.FromAnswer(
                    jobs.HandleStatus(ControllerA, StatusJson("job-pull-pw-cancel")))
                Assert.Equal(RemoteControlPeerCopyState.Cancelled, doneB.State)
                Assert.Equal(0L, doneB.FilesDone)
                Assert.True(remoteB.Disposed)
                Assert.False(Directory.Exists(Path.Combine(rootDir, "big")))
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Push_prewalk_handles_empty_folder_and_symlink_cleanly() As Task
        Dim rootDir As String = CreateTempDir()
        Dim outsideDir As String = CreateTempDir()
        Try
            Directory.CreateDirectory(Path.Combine(rootDir, "empty-top", "empty-child"))
            Dim mixDir As String = Path.Combine(rootDir, "mix")
            Dim escapeLink As String = Path.Combine(mixDir, "esc")
            Directory.CreateDirectory(escapeLink)
            File.WriteAllText(Path.Combine(mixDir, "ok.txt"), "1234")

            Dim confinement As New SharePeerCopyLocalConfinement(
                resolveLink:=Function(seg)
                                 If String.Equals(seg, escapeLink, StringComparison.OrdinalIgnoreCase) Then Return outsideDir
                                 Return String.Empty
                             End Function)
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("src-1", rootDir)

            ' Empty nested folder tree.
            Dim remoteEmpty As New FakeRemoteSession()
            Dim dialerEmpty As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remoteEmpty)}
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialerEmpty, .Confinement = confinement, .EnableBackgroundSweep = False})
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-push-empty", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-push-empty", "src-1", peer.ResourceId, New String() {"empty-top"}, direction:="push"),
                    CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-push-empty", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))

                Dim emptyStatus = RemoteControlPeerCopyStatusResult.FromAnswer(
                    jobs.HandleStatus(ControllerA, StatusJson("job-push-empty")))
                Assert.Equal(RemoteControlPeerCopyState.Done, emptyStatus.State)
                Assert.Equal(0L, emptyStatus.FilesDone)
                Assert.Equal(0L, emptyStatus.FilesTotal)
                Assert.Single(emptyStatus.CompletedItems)
                Assert.True(emptyStatus.CompletedItems(0).Verified)
                Assert.True(remoteEmpty.Directories.Contains("/share/empty-top"))
                Assert.True(remoteEmpty.Directories.Contains("/share/empty-top/empty-child"))
            End Using

            ' Folder containing valid file and escaping symlink.
            Dim remoteMix As New FakeRemoteSession()
            Dim seenBeforeUpload As RemoteControlPeerCopyStatusResult = Nothing
            Dim jobsRefMix As SharePeerCopyJobs = Nothing
            remoteMix.OnUploadStartedAsync = Function(remotePath, tok)
                                                 seenBeforeUpload = RemoteControlPeerCopyStatusResult.FromAnswer(
                                                     jobsRefMix.HandleStatus(ControllerA, StatusJson("job-push-sym")))
                                                 Return Task.CompletedTask
                                             End Function

            Dim dialerMix As New FakeDialer With {.NextResult = SharePeerCopyDialResult.Success(remoteMix)}
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {.Dialer = dialerMix, .Confinement = confinement, .EnableBackgroundSweep = False})
                jobsRefMix = jobs
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-push-sym", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-push-sym", "src-1", peer.ResourceId, New String() {"mix"}, direction:="push"),
                    CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-push-sym", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))

                Assert.NotNull(seenBeforeUpload)
                Assert.Equal(1L, seenBeforeUpload.FilesTotal)
                Assert.Equal(4L, seenBeforeUpload.BytesTotal)
                Assert.Equal(0L, seenBeforeUpload.FilesDone)

                Dim mixStatus = RemoteControlPeerCopyStatusResult.FromAnswer(
                    jobs.HandleStatus(ControllerA, StatusJson("job-push-sym")))
                Assert.Equal(RemoteControlPeerCopyState.[Partial], mixStatus.State)
                Assert.Single(mixStatus.CompletedItems)
                Assert.False(mixStatus.CompletedItems(0).Verified)
                Assert.Contains(mixStatus.Failures, Function(f) f.Reason = RemoteControlPeerCopyReasons.SourceDenied)
            End Using
        Finally
            DeleteDirQuietly(rootDir)
            DeleteDirQuietly(outsideDir)
        End Try
    End Function

    ' ---- 15. pipelined transfer & multi-lane execution (FMSWIN-1599) -----------------------------------------------

    <Fact>
    Public Async Function Pull_multi_lane_runs_concurrent_lanes_and_preserves_totals_and_verified() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-1", rootDir)

            Dim backing As New FakeRemoteSession()
            backing.PutBytes("/share/album/f1.bin", Encoding.UTF8.GetBytes("alpha-1111"))
            backing.PutBytes("/share/album/f2.bin", Encoding.UTF8.GetBytes("bravo-22222"))
            backing.PutBytes("/share/album/f3.bin", Encoding.UTF8.GetBytes("charlie-333333"))
            backing.PutBytes("/share/album/f4.bin", Encoding.UTF8.GetBytes("delta-4444444"))

            Dim active As Integer = 0
            Dim peak As Integer = 0
            Dim bothEntered As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim barrierHook As Func(Of String, CancellationToken, Task) =
                Async Function(path As String, tok As CancellationToken)
                    Dim cur As Integer = Interlocked.Increment(active)
                    While True
                        Dim observed As Integer = Volatile.Read(peak)
                        If cur <= observed Then Exit While
                        If Interlocked.CompareExchange(peak, cur, observed) = observed Then Exit While
                    End While
                    If cur >= 2 Then bothEntered.TrySetResult(True)
                    Await bothEntered.Task.WaitAsync(TimeSpan.FromSeconds(5))
                    Interlocked.Decrement(active)
                End Function

            Dim dialer As New FakeDialer With {
                .SessionFactory = Function(p)
                                      Dim lane As New FakeRemoteSession(sharedBacking:=backing) With {
                                          .OnDownloadStartedAsync = barrierHook
                                      }
                                      Return SharePeerCopyDialResult.Success(lane)
                                  End Function
            }
            Dim opts As New SharePeerCopyJobsOptions With {
                .Dialer = dialer,
                .MaxWorkerLanesPerJob = 2,
                .EnableBackgroundSweep = False
            }
            Using jobs As New SharePeerCopyJobs(opts)
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-ml-pull", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-ml-pull", peer.ResourceId, "dst-1", New String() {"album"}),
                    CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-ml-pull", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))

                Assert.Equal(2, dialer.DialCount)
                Assert.Equal(2, peak)
                Assert.Equal(2, dialer.DialedSessions.Count)
                Assert.All(dialer.DialedSessions, Sub(s) Assert.True(s.Disposed))

                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-ml-pull")))
                Assert.Equal(RemoteControlPeerCopyState.Done, status.State)
                Assert.Equal(4L, status.FilesDone)
                Assert.Equal(4L, status.FilesTotal)
                Assert.Equal(48L, status.BytesDone)
                Assert.Equal(48L, status.BytesTotal)
                Assert.Single(status.CompletedItems)
                Assert.True(status.CompletedItems(0).Verified)
                Assert.Equal("alpha-1111", File.ReadAllText(Path.Combine(rootDir, "album", "f1.bin")))
                Assert.Equal("bravo-22222", File.ReadAllText(Path.Combine(rootDir, "album", "f2.bin")))
                Assert.Equal("charlie-333333", File.ReadAllText(Path.Combine(rootDir, "album", "f3.bin")))
                Assert.Equal("delta-4444444", File.ReadAllText(Path.Combine(rootDir, "album", "f4.bin")))
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Push_multi_lane_runs_concurrent_lanes_and_releases_all_sessions() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim albumDir As String = Path.Combine(rootDir, "album")
            Directory.CreateDirectory(albumDir)
            File.WriteAllText(Path.Combine(albumDir, "u1.bin"), "one-1111")
            File.WriteAllText(Path.Combine(albumDir, "u2.bin"), "two-22222")
            File.WriteAllText(Path.Combine(albumDir, "u3.bin"), "three-3333")
            File.WriteAllText(Path.Combine(albumDir, "u4.bin"), "four-44444")

            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("src-1", rootDir)
            Dim backing As New FakeRemoteSession()

            Dim active As Integer = 0
            Dim peak As Integer = 0
            Dim bothEntered As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim barrierHook As Func(Of String, CancellationToken, Task) =
                Async Function(path As String, tok As CancellationToken)
                    Dim cur As Integer = Interlocked.Increment(active)
                    While True
                        Dim observed As Integer = Volatile.Read(peak)
                        If cur <= observed Then Exit While
                        If Interlocked.CompareExchange(peak, cur, observed) = observed Then Exit While
                    End While
                    If cur >= 2 Then bothEntered.TrySetResult(True)
                    Await bothEntered.Task.WaitAsync(TimeSpan.FromSeconds(5))
                    Interlocked.Decrement(active)
                End Function

            Dim dialer As New FakeDialer With {
                .SessionFactory = Function(p)
                                      Dim lane As New FakeRemoteSession(sharedBacking:=backing) With {
                                          .OnUploadStartedAsync = barrierHook
                                      }
                                      Return SharePeerCopyDialResult.Success(lane)
                                  End Function
            }
            Dim opts As New SharePeerCopyJobsOptions With {
                .Dialer = dialer,
                .MaxWorkerLanesPerJob = 2,
                .EnableBackgroundSweep = False
            }
            Using jobs As New SharePeerCopyJobs(opts)
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-ml-push", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-ml-push", "src-1", peer.ResourceId, New String() {"album"}, direction:="push"),
                    CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-ml-push", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))

                Assert.Equal(2, dialer.DialCount)
                Assert.Equal(2, peak)
                Assert.Equal(2, dialer.DialedSessions.Count)
                Assert.All(dialer.DialedSessions, Sub(s) Assert.True(s.Disposed))

                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-ml-push")))
                Assert.Equal(RemoteControlPeerCopyState.Done, status.State)
                Assert.Equal(4L, status.FilesDone)
                Assert.Equal(4L, status.FilesTotal)
                Assert.Equal(37L, status.BytesDone)
                Assert.Equal(37L, status.BytesTotal)
                Assert.Single(status.CompletedItems)
                Assert.True(status.CompletedItems(0).Verified)
                Assert.Equal("one-1111", Encoding.UTF8.GetString(backing.Files("/share/album/u1.bin")))
                Assert.Equal("two-22222", Encoding.UTF8.GetString(backing.Files("/share/album/u2.bin")))
                Assert.Equal("three-3333", Encoding.UTF8.GetString(backing.Files("/share/album/u3.bin")))
                Assert.Equal("four-44444", Encoding.UTF8.GetString(backing.Files("/share/album/u4.bin")))
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Status_during_multi_lane_pull_names_every_file_in_transfer() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-1", rootDir)
            Dim backing As New FakeRemoteSession()
            backing.PutFile("/share/f1.bin", "alpha-1111")
            backing.PutFile("/share/f2.bin", "bravo-22222")

            Dim entered As Integer = 0
            Dim bothEntered As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim release As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim dialer As New FakeDialer With {
                .SessionFactory = Function(p)
                                      Dim lane As New FakeRemoteSession(sharedBacking:=backing) With {
                                          .OnDownloadStartedAsync = Async Function(path As String, tok As CancellationToken)
                                                                        If Interlocked.Increment(entered) >= 2 Then bothEntered.TrySetResult(True)
                                                                        Await release.Task.WaitAsync(TimeSpan.FromSeconds(5))
                                                                    End Function
                                      }
                                      Return SharePeerCopyDialResult.Success(lane)
                                  End Function
            }
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {
                .Dialer = dialer,
                .MaxWorkerLanesPerJob = 2,
                .EnableBackgroundSweep = False
            })
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-cur", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-cur", peer.ResourceId, "dst-1", New String() {"f1.bin", "f2.bin"}),
                    CancellationToken.None)
                Await bothEntered.Task.WaitAsync(TimeSpan.FromSeconds(5))

                Dim running = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-cur")))
                release.TrySetResult(True)
                Await jobs.WaitForJobAsync(ControllerA, "job-cur", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))

                Assert.True(running.ReportsCurrentFiles)
                Assert.Equal({"f1.bin", "f2.bin"}, running.CurrentFiles.Select(Function(f) f.Path).OrderBy(Function(n) n, StringComparer.Ordinal).ToArray())
                Assert.Equal(21L, running.CurrentFiles.Sum(Function(f) f.BytesTotal))
                Assert.Equal(running.BytesDone, running.CurrentFiles.Sum(Function(f) f.BytesDone))

                Dim finished = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-cur")))
                Assert.True(finished.ReportsCurrentFiles)
                Assert.Empty(finished.CurrentFiles)
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Multi_lane_degrades_gracefully_to_single_lane_on_connection_limit_refusal() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-1", rootDir)

            ' Pull fallback from MaxWorkerLanesPerJob=3 to 1 lane on dial #2 connection-limit refusal.
            Dim pullBacking As New FakeRemoteSession()
            pullBacking.PutFile("/share/p1.txt", "a")
            pullBacking.PutFile("/share/p2.txt", "b")
            pullBacking.PutFile("/share/p3.txt", "c")
            Dim pullS1 As New FakeRemoteSession(sharedBacking:=pullBacking)
            Dim pullCalls As Integer = 0
            Dim pullDialer As New FakeDialer With {
                .SessionFactory = Function(p)
                                      Dim n As Integer = Interlocked.Increment(pullCalls)
                                      If n = 1 Then Return SharePeerCopyDialResult.Success(pullS1)
                                      Return SharePeerCopyDialResult.Fail(RemoteControlPeerCopyReasons.DirectUnreachable, isConnectionLimit:=True)
                                  End Function
            }
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {
                .Dialer = pullDialer,
                .MaxWorkerLanesPerJob = 3,
                .EnableBackgroundSweep = False
            })
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-lim-pull", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-lim-pull", peer.ResourceId, "dst-1", New String() {"p1.txt", "p2.txt", "p3.txt"}),
                    CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-lim-pull", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))

                Assert.Equal(2, pullDialer.DialCount)
                Assert.True(pullS1.Disposed)
                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-lim-pull")))
                Assert.Equal(RemoteControlPeerCopyState.Done, status.State)
                Assert.Equal(3L, status.FilesDone)
                Assert.All(status.CompletedItems, Sub(item) Assert.True(item.Verified))
            End Using

            ' Push fallback from MaxWorkerLanesPerJob=3 to 1 lane on dial #2 connection-limit refusal.
            Dim pushBacking As New FakeRemoteSession()
            Dim pushS1 As New FakeRemoteSession(sharedBacking:=pushBacking)
            Dim pushCalls As Integer = 0
            Dim pushDialer As New FakeDialer With {
                .SessionFactory = Function(p)
                                      Dim n As Integer = Interlocked.Increment(pushCalls)
                                      If n = 1 Then Return SharePeerCopyDialResult.Success(pushS1)
                                      Return SharePeerCopyDialResult.Fail(RemoteControlPeerCopyReasons.DirectUnreachable, isConnectionLimit:=True)
                                  End Function
            }
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {
                .Dialer = pushDialer,
                .MaxWorkerLanesPerJob = 3,
                .EnableBackgroundSweep = False
            })
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-lim-push", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-lim-push", "dst-1", peer.ResourceId, New String() {"p1.txt", "p2.txt", "p3.txt"}, direction:="push"),
                    CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-lim-push", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))

                Assert.Equal(2, pushDialer.DialCount)
                Assert.True(pushS1.Disposed)
                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-lim-push")))
                Assert.Equal(RemoteControlPeerCopyState.Done, status.State)
                Assert.Equal(3L, status.FilesDone)
                Assert.All(status.CompletedItems, Sub(item) Assert.True(item.Verified))
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Multi_lane_cancel_aborts_all_lanes_cleans_all_parts_and_releases_all_sessions() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-1", rootDir)

            Dim backing As New FakeRemoteSession()
            backing.PutFile("/share/c1.bin", "payload-1")
            backing.PutFile("/share/c2.bin", "payload-2")

            Dim startedCount As Integer = 0
            Dim bothStarted As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim blockGate As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim dialer As New FakeDialer With {
                .SessionFactory = Function(p)
                                      Dim lane As New FakeRemoteSession(sharedBacking:=backing) With {
                                          .OnAbort = Sub() blockGate.TrySetCanceled(),
                                          .OnDownloadStartedAsync = Async Function(path, tok)
                                                                        If Interlocked.Increment(startedCount) >= 2 Then
                                                                            bothStarted.TrySetResult(True)
                                                                        End If
                                                                        Await blockGate.Task.ConfigureAwait(False)
                                                                    End Function
                                      }
                                      Return SharePeerCopyDialResult.Success(lane)
                                  End Function
            }
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {
                .Dialer = dialer,
                .MaxWorkerLanesPerJob = 2,
                .EnableBackgroundSweep = False,
                .CancelWaitTimeout = TimeSpan.FromSeconds(5)
            })
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-ml-cancel", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-ml-cancel", peer.ResourceId, "dst-1", New String() {"c1.bin", "c2.bin"}),
                    CancellationToken.None)
                Await bothStarted.Task.WaitAsync(TimeSpan.FromSeconds(5))
                Assert.Equal(2, Directory.GetFiles(rootDir, "*.part").Length)

                Dim cancelRes = RemoteControlPeerCopyCancelResult.FromAnswer(
                    Await jobs.HandleCancelAsync(ControllerA, CancelJson("job-ml-cancel")))
                Assert.True(cancelRes.Cancelled)
                Await jobs.WaitForJobAsync(ControllerA, "job-ml-cancel", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))

                Assert.Equal(2, dialer.DialedSessions.Count)
                Assert.All(dialer.DialedSessions, Sub(s)
                                                      Assert.True(s.Disposed)
                                                      Assert.True(s.AbortCount >= 1)
                                                  End Sub)
                Assert.Empty(Directory.GetFiles(rootDir, "*.part"))
                Dim status = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-ml-cancel")))
                Assert.Equal(RemoteControlPeerCopyState.Cancelled, status.State)
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Multi_lane_reconnects_failed_lane_independently_and_marks_partial_folder_unverified_on_nonfatal_error() As Task
        Dim rootDir As String = CreateTempDir()
        Try
            Dim peer As New PeerFixture()
            Dim catalog As New FakeLocalCatalog()
            catalog.AddRoot("dst-1", rootDir)

            ' Sub-case A: lane 1 fails once with PeerDisconnected, disposes before dial 3, sibling lane 2 completes untouched.
            Dim backingA As New FakeRemoteSession()
            backingA.PutFile("/share/r1.txt", "first-111")
            backingA.PutFile("/share/r2.txt", "second-2222")
            Dim events As New List(Of String)()
            Dim calls As Integer = 0
            Dim s1Disposed As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim s2BlockedOnce As Integer = 0
            Dim s2DisposedDuringS1Dispose As Boolean = False
            Dim s2 As New FakeRemoteSession(sharedBacking:=backingA) With {
                .OnDownloadStartedAsync = Async Function(path, tok)
                                              If Interlocked.Exchange(s2BlockedOnce, 1) = 0 Then
                                                  Await s1Disposed.Task.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(False)
                                              End If
                                          End Function
            }
            Dim s1 As New FakeRemoteSession(sharedBacking:=backingA) With {
                .FailFirstDownloadReason = RemoteControlPeerCopyReasons.PeerDisconnected,
                .OnDispose = Sub()
                                 s2DisposedDuringS1Dispose = s2.Disposed
                                 SyncLock events
                                     events.Add("dispose-1")
                                 End SyncLock
                                 s1Disposed.TrySetResult(True)
                             End Sub
            }
            Dim s3 As New FakeRemoteSession(sharedBacking:=backingA)
            Dim dialerA As New FakeDialer With {
                .SessionFactory = Function(p)
                                      Dim idx As Integer = Interlocked.Increment(calls)
                                      If idx = 1 Then Return SharePeerCopyDialResult.Success(s1)
                                      If idx = 2 Then Return SharePeerCopyDialResult.Success(s2)
                                      SyncLock events
                                          events.Add("dial-3")
                                      End SyncLock
                                      Return SharePeerCopyDialResult.Success(s3)
                                  End Function
            }
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {
                .Dialer = dialerA,
                .MaxWorkerLanesPerJob = 2,
                .EnableBackgroundSweep = False
            })
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-ml-rec", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-ml-rec", peer.ResourceId, "dst-1", New String() {"r1.txt", "r2.txt"}),
                    CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-ml-rec", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))

                Assert.Equal(3, dialerA.DialCount)
                Assert.False(s2DisposedDuringS1Dispose)
                Assert.True(s1.Disposed AndAlso s2.Disposed AndAlso s3.Disposed)
                SyncLock events
                    Assert.Equal({"dispose-1", "dial-3"}, events.ToArray())
                End SyncLock
                Dim statusA = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-ml-rec")))
                Assert.Equal(RemoteControlPeerCopyState.Done, statusA.State)
                Assert.Equal(2L, statusA.FilesDone)
                Assert.Equal(statusA.BytesTotal, statusA.BytesDone)
            End Using

            ' Sub-case B: non-fatal SourceDenied on one file in a multi-lane folder marks top-level item verified: false.
            Dim backingB As New FakeRemoteSession()
            backingB.PutFile("/share/mix/ok1.txt", "ok-1")
            backingB.PutFile("/share/mix/ok2.txt", "ok-2")
            backingB.PutFile("/share/mix/denied.txt", "no")
            backingB.FailedFiles("/share/mix/denied.txt") = RemoteControlPeerCopyReasons.SourceDenied
            Dim dialerB As New FakeDialer With {
                .SessionFactory = Function(p) SharePeerCopyDialResult.Success(New FakeRemoteSession(sharedBacking:=backingB))
            }
            Using jobs As New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {
                .Dialer = dialerB,
                .MaxWorkerLanesPerJob = 2,
                .EnableBackgroundSweep = False
            })
                Await jobs.HandleStartAsync(
                    New SharePeerCopyStartContext(ControllerA, "r-ml-part", Function() True, Nothing, catalog, peer.Context),
                    StartJson("job-ml-part", peer.ResourceId, "dst-1", New String() {"mix"}),
                    CancellationToken.None)
                Await jobs.WaitForJobAsync(ControllerA, "job-ml-part", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))

                Dim statusB = RemoteControlPeerCopyStatusResult.FromAnswer(jobs.HandleStatus(ControllerA, StatusJson("job-ml-part")))
                Assert.Equal(RemoteControlPeerCopyState.[Partial], statusB.State)
                Assert.Equal(2L, statusB.FilesDone)
                Assert.Single(statusB.CompletedItems)
                Assert.False(statusB.CompletedItems(0).Verified)
                Assert.Contains(statusB.Failures, Function(f) f.Path = "mix/denied.txt" AndAlso f.Reason = RemoteControlPeerCopyReasons.SourceDenied)
            End Using
        Finally
            DeleteDirQuietly(rootDir)
        End Try
    End Function

    <Fact>
    Public Async Function Pipelined_session_progress_adapter_counting_stream_and_buffer_size_invariants() As Task
        Assert.Equal(262144UI, SharePeerCopySshNetSession.TransferBufferSizeBytes)

        ' Progress delta adapter: monotonic positive deltas, ignores duplicates/regressions, reconciles trailing bytes, swallows callback throws.
        Dim deltas As New List(Of Long)()
        Dim adapter As New SharePeerCopyProgressDeltaAdapter(Sub(d As Long) deltas.Add(d))
        Assert.True(TypeOf adapter Is IProgress(Of Renci.SshNet.DownloadFileProgressReport))
        Assert.True(TypeOf adapter Is IProgress(Of Renci.SshNet.UploadFileProgressReport))
        adapter.ReportCumulative(0)
        adapter.ReportCumulative(100)
        adapter.ReportCumulative(100)
        adapter.ReportCumulative(50)
        adapter.ReportCumulative(260)
        adapter.ReconcileFinalTotal(300)
        adapter.ReconcileFinalTotal(300)
        Assert.Equal(300L, adapter.ReportedTotal)
        Assert.Equal(New Long() {100L, 160L, 40L}, deltas.ToArray())

        Dim zeroAdapter As New SharePeerCopyProgressDeltaAdapter(Sub(d As Long) deltas.Add(d))
        zeroAdapter.ReconcileFinalTotal(0)
        Assert.Equal(0L, zeroAdapter.ReportedTotal)

        Dim throwingAdapter As New SharePeerCopyProgressDeltaAdapter(Sub(d As Long) Throw New InvalidOperationException("boom"))
        throwingAdapter.ReportCumulative(64)
        Assert.Equal(64L, throwingAdapter.ReportedTotal)

        ' Counting stream: counts across array/memory/async/byte overloads without disposing inner stream.
        Using inner As New MemoryStream()
            Using cs As New SharePeerCopyCountingStream(inner)
                cs.Write(New Byte() {1, 2, 3}, 0, 3)
                cs.Write(New Byte() {4, 5}, 0, 2)
                Await cs.WriteAsync(New Byte() {6, 7}, 0, 2, CancellationToken.None)
                Await cs.WriteAsync(New Byte() {8, 9, 10}.AsMemory(), CancellationToken.None)
                cs.WriteByte(11)
                Assert.Equal(11L, cs.BytesWritten)

                cs.Position = 0
                Dim buf(2) As Byte
                Assert.Equal(3, cs.Read(buf, 0, 3))
                Assert.Equal(2, cs.Read(New Byte(1) {}, 0, 2))
                Assert.Equal(2, Await cs.ReadAsync(New Byte(1) {}, 0, 2, CancellationToken.None))
                Assert.Equal(3, Await cs.ReadAsync(New Byte(2) {}.AsMemory(), CancellationToken.None))
                Assert.Equal(11, cs.ReadByte())
                Assert.Equal(-1, cs.ReadByte())
                Assert.Equal(11L, cs.BytesRead)
            End Using
            Assert.True(inner.CanWrite)
            Assert.Equal(11L, inner.Length)
        End Using
    End Function

End Class
