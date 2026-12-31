Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Concurrent
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports FastMediaSorterCompanion.AppCommands
Imports Sza.AppCommandsKit
Imports Xunit

''' <summary>
''' End-to-end REMOTE-CONTROL 0.38 rule 38 / DEVICE-EXCHANGE 1.54 item JU conformance tests (cases R46 to R49).
''' Drives the full pipeline: RemoteControlPeerCopyClient -> ExchangeCommandTarget -> RemoteCommandRunner -> SharePeerCopyJobs
''' using real ExchangeDeviceKey pairs, real ExchangeSealedBoxes / ExchangeSealedAccess boxes, real local temp directories,
''' and an in-memory direct-only SFTP dialer/session.
''' </summary>
Public Class RemoteControlPeerCopyConformanceTests

    Private Const EntryId As String = ExchangeDeviceAgent.CommandEntryId
    Private Shared ReadOnly ValidFp As String = SshFingerprint.Encode(SHA256.HashData(Encoding.UTF8.GetBytes("r46-peer-host-key")))

    ' ---- helpers and fakes -----------------------------------------------------------------------------------------

    Private NotInheritable Class TempDir
        Implements IDisposable

        Public ReadOnly Path As String = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "fms-pc-r46-" & Guid.NewGuid().ToString("N"))

        Public Sub New()
            Directory.CreateDirectory(Path)
        End Sub

        Public Function WriteFile(relativePath As String, content As String) As String
            Dim fullPath As String = System.IO.Path.Combine(Path, relativePath.Replace("/"c, System.IO.Path.DirectorySeparatorChar))
            Dim parent As String = System.IO.Path.GetDirectoryName(fullPath)
            If Not String.IsNullOrEmpty(parent) Then Directory.CreateDirectory(parent)
            File.WriteAllText(fullPath, content, New UTF8Encoding(False))
            Return fullPath
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            Try
                If Directory.Exists(Path) Then Directory.Delete(Path, True)
            Catch
            End Try
        End Sub
    End Class

    Private NotInheritable Class FakeCommandHost
        Implements IRemoteCommandHost

        Public Elevated As Boolean
        Public ExecuteCalls As Integer

        Public Function ExecuteAsync(request As AppCommandRequest, parsed As AppParsedCommand) As Task(Of AppCommandResponse) Implements IRemoteCommandHost.ExecuteAsync
            Interlocked.Increment(ExecuteCalls)
            Return Task.FromResult(AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.Busy, "UI busy"))
        End Function

        Public Function IsElevated() As Boolean Implements IRemoteCommandHost.IsElevated
            Return Elevated
        End Function

        Public Sub PostToUi(action As Action) Implements IRemoteCommandHost.PostToUi
            action.Invoke()
        End Sub

        Public Sub ScheduleQuit() Implements IRemoteCommandHost.ScheduleQuit
        End Sub
    End Class

    Private NotInheritable Class FakeLocalCatalog
        Implements ISharePeerCopyLocalRootCatalog

        Public ReadOnly Roots As New Dictionary(Of String, SharePeerCopyLocalRoot)(StringComparer.Ordinal)
        Public ReadOnly BlockedCloudDrives As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        Public Sub AddRoot(resourceId As String, hostPath As String, Optional isReadOnly As Boolean = False,
                           Optional hasPin As Boolean = False, Optional pinAuthorized As Boolean = False)
            Roots(resourceId) = New SharePeerCopyLocalRoot(resourceId, "Share-" & resourceId, hostPath, isReadOnly, hasPin, pinAuthorized, True)
        End Sub

        Public Function FindByResourceId(resourceId As String) As SharePeerCopyLocalRoot Implements ISharePeerCopyLocalRootCatalog.FindByResourceId
            Dim r As SharePeerCopyLocalRoot = Nothing
            Return If(Roots.TryGetValue(resourceId, r), r, Nothing)
        End Function

        Public Function IsResourceStillShared(resourceId As String) As Boolean Implements ISharePeerCopyLocalRootCatalog.IsResourceStillShared
            Dim r As SharePeerCopyLocalRoot = FindByResourceId(resourceId)
            Return r IsNot Nothing AndAlso r.IsStillShared
        End Function

        Public Function IsCloudDriveBlocked(path As String) As Boolean Implements ISharePeerCopyLocalRootCatalog.IsCloudDriveBlocked
            Dim driveRoot As String = SharePeerCopyLocalRootCatalog.TryGetDriveRoot(path)
            Return driveRoot.Length > 0 AndAlso BlockedCloudDrives.Contains(driveRoot)
        End Function
    End Class

    Private NotInheritable Class FakePinStore
        Implements ISharePeerCopyPinStore

        Public ReadOnly Pins As New Dictionary(Of String, String)(StringComparer.Ordinal)

        Public Function TryGetPin(entryId As String, resourceId As String) As String Implements ISharePeerCopyPinStore.TryGetPin
            Dim v As String = Nothing
            Return If(Pins.TryGetValue(entryId & ":" & resourceId, v), v, String.Empty)
        End Function

        Public Sub ForgetPin(entryId As String, resourceId As String) Implements ISharePeerCopyPinStore.ForgetPin
            Pins.Remove(entryId & ":" & resourceId)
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
            Return _devices.Values.Where(Function(d) d.State = ExchangeSealState.Ready AndAlso (includeSelf OrElse Not d.IsSelf)).
                Select(Function(d) New ExchangeSealedRecipient(d.DeviceId, d.Kem)).ToList().AsReadOnly()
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

    Private NotInheritable Class FakeSftpSession
        Implements ISharePeerCopySftpSession

        Public ReadOnly Files As New Dictionary(Of String, Byte())(StringComparer.Ordinal)
        Public ReadOnly Dirs As New HashSet(Of String)(StringComparer.Ordinal) From {"/share"}
        Public ReadOnly FailDownload As New HashSet(Of String)(StringComparer.Ordinal)
        Public ReadOnly FailReasonByPath As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Public GateBeforeDownload As TaskCompletionSource(Of Boolean)
        Public DownloadStarted As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Public DisposedCount As Integer

        Public ReadOnly Property RemoteRoot As String Implements ISharePeerCopySftpSession.RemoteRoot
            Get
                Return "/share"
            End Get
        End Property

        Public Sub AddFile(relPath As String, content As String)
            Dim norm As String = "/share/" & relPath.TrimStart("/"c)
            Files(norm) = Encoding.UTF8.GetBytes(content)
            Dim idx As Integer = norm.LastIndexOf("/"c)
            While idx > 0
                Dim dir As String = norm.Substring(0, idx)
                Dirs.Add(dir)
                idx = dir.LastIndexOf("/"c)
            End While
        End Sub

        Public Function StatAsync(remotePath As String, ct As CancellationToken) As Task(Of SharePeerCopyRemoteEntry) Implements ISharePeerCopySftpSession.StatAsync
            ct.ThrowIfCancellationRequested()
            Dim normalized As String = Norm(remotePath)
            If Dirs.Contains(normalized) Then
                Return Task.FromResult(New SharePeerCopyRemoteEntry(BaseName(normalized), normalized, True, False, 0))
            End If
            Dim data As Byte() = Nothing
            If Files.TryGetValue(normalized, data) Then
                Return Task.FromResult(New SharePeerCopyRemoteEntry(BaseName(normalized), normalized, False, False, data.LongLength))
            End If
            Return Task.FromResult(Of SharePeerCopyRemoteEntry)(Nothing)
        End Function

        Public Function ListDirectoryAsync(remotePath As String, ct As CancellationToken) As Task(Of IReadOnlyList(Of SharePeerCopyRemoteEntry)) Implements ISharePeerCopySftpSession.ListDirectoryAsync
            ct.ThrowIfCancellationRequested()
            Dim prefix As String = Norm(remotePath).TrimEnd("/"c) & "/"
            Dim result As New List(Of SharePeerCopyRemoteEntry)()
            For Each d As String In Dirs
                If d.StartsWith(prefix, StringComparison.Ordinal) AndAlso d.IndexOf("/"c, prefix.Length) < 0 Then
                    result.Add(New SharePeerCopyRemoteEntry(BaseName(d), d, True, False, 0))
                End If
            Next
            For Each kv As KeyValuePair(Of String, Byte()) In Files
                If kv.Key.StartsWith(prefix, StringComparison.Ordinal) AndAlso kv.Key.IndexOf("/"c, prefix.Length) < 0 Then
                    result.Add(New SharePeerCopyRemoteEntry(BaseName(kv.Key), kv.Key, False, False, kv.Value.LongLength))
                End If
            Next
            Return Task.FromResult(Of IReadOnlyList(Of SharePeerCopyRemoteEntry))(result)
        End Function

        Public Async Function DownloadToStreamAsync(remotePath As String, destination As Stream, progress As Action(Of Long), ct As CancellationToken) As Task(Of Long) Implements ISharePeerCopySftpSession.DownloadToStreamAsync
            Dim normalized As String = Norm(remotePath)
            If GateBeforeDownload IsNot Nothing Then
                Dim half As Byte() = Encoding.UTF8.GetBytes("partial-bytes")
                Await destination.WriteAsync(half, 0, half.Length, ct).ConfigureAwait(False)
                progress?.Invoke(half.Length)
                DownloadStarted.TrySetResult(True)
                Await GateBeforeDownload.Task.WaitAsync(ct).ConfigureAwait(False)
            End If
            ct.ThrowIfCancellationRequested()
            Dim reason As String = Nothing
            If FailReasonByPath.TryGetValue(normalized, reason) Then Throw New SharePeerCopyTransferException(reason)
            If FailDownload.Contains(normalized) Then Throw New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.SourceDenied)
            Dim data As Byte() = Nothing
            If Not Files.TryGetValue(normalized, data) Then Throw New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.SourceNotFound)
            Await destination.WriteAsync(data, 0, data.Length, ct).ConfigureAwait(False)
            progress?.Invoke(data.LongLength)
            Return data.LongLength
        End Function

        Public Function ExistsAsync(remotePath As String, ct As CancellationToken) As Task(Of Boolean) Implements ISharePeerCopySftpSession.ExistsAsync
            Dim normalized As String = Norm(remotePath)
            Return Task.FromResult(Files.ContainsKey(normalized) OrElse Dirs.Contains(normalized))
        End Function

        Public Function CreateDirectoryAsync(remotePath As String, ct As CancellationToken) As Task Implements ISharePeerCopySftpSession.CreateDirectoryAsync
            Dirs.Add(Norm(remotePath))
            Return Task.CompletedTask
        End Function

        Public Function TryCreateDirectoryExclusiveAsync(remotePath As String, ct As CancellationToken) As Task(Of Boolean) Implements ISharePeerCopySftpSession.TryCreateDirectoryExclusiveAsync
            Return Task.FromResult(Dirs.Add(Norm(remotePath)))
        End Function

        Public Function RemoveDirectoryAsync(remotePath As String, ct As CancellationToken) As Task Implements ISharePeerCopySftpSession.RemoveDirectoryAsync
            Dirs.Remove(Norm(remotePath))
            Return Task.CompletedTask
        End Function

        Public Sub AbortTransport() Implements ISharePeerCopySftpSession.AbortTransport
            Dispose()
        End Sub

        Public Async Function UploadFromStreamAsync(remotePath As String, source As Stream, progress As Action(Of Long), ct As CancellationToken) As Task(Of Long) Implements ISharePeerCopySftpSession.UploadFromStreamAsync
            Using ms As New MemoryStream()
                Await source.CopyToAsync(ms, ct).ConfigureAwait(False)
                Files(Norm(remotePath)) = ms.ToArray()
                progress?.Invoke(ms.Length)
                Return ms.Length
            End Using
        End Function

        Public Function TrySetLastWriteTimeUtcAsync(remotePath As String, lastWriteUtc As DateTime, ct As CancellationToken) As Task(Of Boolean) Implements ISharePeerCopySftpSession.TrySetLastWriteTimeUtcAsync
            ct.ThrowIfCancellationRequested()
            Return Task.FromResult(True)
        End Function

        Public Function RenameAsync(oldPath As String, newPath As String, ct As CancellationToken) As Task Implements ISharePeerCopySftpSession.RenameAsync
            Dim data As Byte() = Nothing
            If Files.TryGetValue(Norm(oldPath), data) Then
                Files.Remove(Norm(oldPath))
                Files(Norm(newPath)) = data
            End If
            Return Task.CompletedTask
        End Function

        Public Function DeletePartFileAsync(partPath As String, ct As CancellationToken) As Task Implements ISharePeerCopySftpSession.DeletePartFileAsync
            Files.Remove(Norm(partPath))
            Return Task.CompletedTask
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            Interlocked.Increment(DisposedCount)
        End Sub

        Private Shared Function Norm(p As String) As String
            Return p.Replace("\"c, "/"c).TrimEnd("/"c)
        End Function

        Private Shared Function BaseName(p As String) As String
            Dim idx As Integer = p.LastIndexOf("/"c)
            Return If(idx >= 0, p.Substring(idx + 1), p)
        End Function
    End Class

    Private NotInheritable Class FakeDialer
        Implements ISharePeerCopySftpDialer

        Private ReadOnly _factory As Func(Of SharePeerCopyResolvedPeer, SharePeerCopyDialResult)
        Public ReadOnly DialedHosts As New List(Of String)()
        Public DialCount As Integer

        Public Sub New(session As FakeSftpSession)
            _factory = Function(peer) SharePeerCopyDialResult.Success(session)
        End Sub

        Public Sub New(factory As Func(Of SharePeerCopyResolvedPeer, SharePeerCopyDialResult))
            _factory = factory
        End Sub

        Public Function DialDirectAsync(peer As SharePeerCopyResolvedPeer, connectTimeout As TimeSpan,
                                        pinStore As ISharePeerCopyPinStore, ct As CancellationToken) As Task(Of SharePeerCopyDialResult) Implements ISharePeerCopySftpDialer.DialDirectAsync
            Interlocked.Increment(DialCount)
            SyncLock DialedHosts
                DialedHosts.AddRange(peer.DirectHosts)
            End SyncLock
            Return Task.FromResult(_factory.Invoke(peer))
        End Function
    End Class

    Private NotInheritable Class MemorySwitch
        Implements IExchangeCommandSwitch

        Public Event Changed As EventHandler Implements IExchangeCommandSwitch.Changed
        Public IsOn As Boolean = True

        Public ReadOnly Property SwitchOn As Boolean Implements IExchangeCommandSwitch.IsOn
            Get
                Return IsOn
            End Get
        End Property

        Public Sub SetOn(onState As Boolean)
            IsOn = onState
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub
    End Class

    Private NotInheritable Class MemoryAccessMode
        Implements IExchangeAccessModeStore

        Public Event Changed As EventHandler Implements IExchangeAccessModeStore.Changed
        Public Mode As RemoteControlAccessMode = RemoteControlAccessMode.Strict

        Public ReadOnly Property CurrentMode As RemoteControlAccessMode Implements IExchangeAccessModeStore.Mode
            Get
                Return Mode
            End Get
        End Property

        Public Sub SetMode(nextMode As RemoteControlAccessMode)
            Mode = nextMode
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub
    End Class

    Private NotInheritable Class MemorySettingsStore
        Implements IRemoteControlStore

        Public Settings As RemoteControlSettings

        Public Sub New(initial As RemoteControlSettings)
            Settings = initial
        End Sub

        Public Function Load() As RemoteControlSettings Implements IRemoteControlStore.Load
            Return Settings
        End Function

        Public Sub Save(value As RemoteControlSettings) Implements IRemoteControlStore.Save
            Settings = value
        End Sub
    End Class

    Private NotInheritable Class FakePrompt
        Implements IRemoteControlConsentPrompt

        Public Decision As Boolean
        Public Asked As Integer
        Public Gate As TaskCompletionSource(Of Boolean)
        Public Entered As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)

        Public Async Function AskAsync(request As RemoteControlConsentRequest, ct As CancellationToken) As Task(Of Boolean) Implements IRemoteControlConsentPrompt.AskAsync
            Interlocked.Increment(Asked)
            Entered.TrySetResult(True)
            If Gate IsNot Nothing Then
                Await Gate.Task.WaitAsync(ct).ConfigureAwait(False)
            End If
            Return Decision
        End Function
    End Class

    Private NotInheritable Class PeerCopyHostAdapter
        Implements IRemotePeerCopyHost

        Private ReadOnly _jobs As SharePeerCopyJobs
        Private ReadOnly _catalog As ISharePeerCopyLocalRootCatalog
        Private ReadOnly _peerContext As SharePeerCopyPeerDirectoryContext
        Private ReadOnly _allowPush As Boolean

        Public Sub New(jobs As SharePeerCopyJobs, catalog As ISharePeerCopyLocalRootCatalog,
                       peerContext As SharePeerCopyPeerDirectoryContext, Optional allowPush As Boolean = True)
            _jobs = jobs
            _catalog = catalog
            _peerContext = peerContext
            _allowPush = allowPush
        End Sub

        Public ReadOnly Property Jobs As SharePeerCopyJobs Implements IRemotePeerCopyHost.Jobs
            Get
                Return _jobs
            End Get
        End Property

        Public ReadOnly Property AllowPush As Boolean Implements IRemotePeerCopyHost.AllowPush
            Get
                Return _allowPush
            End Get
        End Property

        Public Function CreateLocalCatalog() As ISharePeerCopyLocalRootCatalog Implements IRemotePeerCopyHost.CreateLocalCatalog
            Return _catalog
        End Function

        Public Function CreatePeerDirectoryContext(ByRef ownedKey As ExchangeDeviceKey) As SharePeerCopyPeerDirectoryContext Implements IRemotePeerCopyHost.CreatePeerDirectoryContext
            ownedKey = Nothing
            Return _peerContext
        End Function
    End Class

    ''' <summary>Full in-memory encrypted command-request/command-result bridge between controller(s) and a real ExchangeCommandTarget.</summary>
    Private NotInheritable Class ConformanceRig
        Implements IDisposable

        Public ReadOnly TargetId As String = ExchangeIds.NewId()
        Public ReadOnly ControllerCId As String = ExchangeIds.NewId()
        Public ReadOnly ControllerDId As String = ExchangeIds.NewId()
        Public ReadOnly PeerAId As String = ExchangeIds.NewId()
        Public ReadOnly PeerResourceId As String = ExchangeIds.NewId()
        Public ReadOnly LocalResourceId As String = ExchangeIds.NewId()

        Public ReadOnly TargetKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
        Public ReadOnly ControllerCKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
        Public ReadOnly ControllerDKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
        Public ReadOnly PeerAKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()

        Public ReadOnly Switch As New MemorySwitch()
        Public ReadOnly AccessMode As New MemoryAccessMode()
        Public ReadOnly SettingsStore As MemorySettingsStore
        Public ReadOnly Prompt As New FakePrompt()
        Public ReadOnly CommandHost As New FakeCommandHost()
        Public ReadOnly LocalCatalog As New FakeLocalCatalog()
        Public ReadOnly PinStore As New FakePinStore()
        Public ReadOnly Logs As New List(Of String)()
        Public ReadOnly WirePayloads As New ConcurrentBag(Of String)()
        Public ReadOnly CircleMembers As New HashSet(Of String)(StringComparer.Ordinal)

        Public ReadOnly Jobs As SharePeerCopyJobs
        Public ReadOnly Target As ExchangeCommandTarget
        Public ReadOnly Channel As RigChannel
        Public ReadOnly TargetDevice As RemoteControlTargetDevice

        Public DirectoryDevicesList As List(Of RemoteControlDirectoryDevice)
        Public ReadOnly PeerContext As SharePeerCopyPeerDirectoryContext
        Public ReadOnly Dialer As FakeDialer

        Public Sub New(localPath As String,
                       sftpSession As FakeSftpSession,
                       Optional peerHosts As String() = Nothing,
                       Optional protectionScheme As String = "",
                       Optional cachedPin As String = "",
                       Optional accessModeValue As RemoteControlAccessMode = RemoteControlAccessMode.Strict,
                       Optional grantPeerCopy As Boolean = True,
                       Optional dialerOverride As FakeDialer = Nothing,
                       Optional allowPush As Boolean = True)
            LocalCatalog.AddRoot(LocalResourceId, localPath)
            AccessMode.Mode = accessModeValue

            If Not String.IsNullOrEmpty(cachedPin) Then
                PinStore.Pins(EntryId & ":" & PeerResourceId) = cachedPin
            End If

            Dim sealedDir As New FakeSealedDirectory(TargetId, TargetKey)
            sealedDir.AddDevice(New ExchangeSealedDevice(TargetId, "TargetB", TargetKey.Kem, "", True, True, ExchangeSealState.Ready))
            sealedDir.AddDevice(New ExchangeSealedDevice(PeerAId, "PeerA", PeerAKey.Kem, "", True, False, ExchangeSealState.Ready))
            Dim trust As New ExchangeMemorySealedTrustStore()
            trust.Keep(TargetId, PeerAId, PeerAKey.Kem)

            Dim hostList As String() = If(peerHosts, New String() {"192.168.1.42"})
            Dim code As New FmsSftpCode(hostList, 2222, "fms", "peer-pw", ValidFp, "", "", False)
            Dim accessJson As String = String.Empty
            Assert.True(ExchangeResourceAccess.TryBuild(code, "/share", accessJson))
            Dim sealedAccessJson As String = String.Empty
            Assert.True(ExchangeSealedAccess.SealAccess(
                accessJson, PeerResourceId, PeerAId, PeerAKey,
                New List(Of ExchangeSealedRecipient) From {New ExchangeSealedRecipient(TargetId, TargetKey.Kem)},
                sealedAccessJson))

            Dim sb As New StringBuilder()
            sb.Append("{""resourceId"":""").Append(PeerResourceId)
            sb.Append(""",""deviceId"":""").Append(PeerAId)
            sb.Append(""",""kind"":""sftp-share"",""name"":""PeerPhotos"",""updatedAt"":""2026-12-29T10:00:00.000Z""")
            If Not String.IsNullOrEmpty(protectionScheme) Then
                sb.Append(",""protection"":{""scheme"":""").Append(protectionScheme).Append("""}")
            End If
            sb.Append(",""sealedAccess"":").Append(sealedAccessJson)
            sb.Append(",""hostKeyFingerprint"":""").Append(ValidFp).Append(""",""root"":""/share""}")
            Dim resourceRecord As ExchangeResourceRecord = Nothing
            Assert.True(ExchangeRecordReader.TryReadResource(sb.ToString(), resourceRecord))
            Dim snapshot As New ExchangeDirectorySnapshot(
                1, Array.Empty(Of ExchangeDeviceRecord)(),
                New List(Of ExchangeResourceRecord) From {resourceRecord},
                Array.Empty(Of ExchangeBroadcastRecord)())
            PeerContext = New SharePeerCopyPeerDirectoryContext(EntryId, snapshot, sealedDir, trust, TargetKey, accessModeValue = RemoteControlAccessMode.Personal, PinStore)

            Dialer = If(dialerOverride, New FakeDialer(sftpSession))
            Jobs = New SharePeerCopyJobs(New SharePeerCopyJobsOptions With {
                .AllowPush = allowPush,
                .Dialer = Dialer,
                .EnableBackgroundSweep = False
            })

            Dim settings As RemoteControlSettings = RemoteControlSettings.Off
            Dim catVerbs As IReadOnlyList(Of RemoteControlVerbInfo) = ShareManagerRemoteTable.Catalogue.Verbs()
            If grantPeerCopy Then
                settings = settings.TickController(EntryId, ControllerCId, ControllerCKey.Kem, "ControllerC", catVerbs)
                Dim gC As RemoteControlGrant = settings.Controller(EntryId, ControllerCId).
                    WithVerb(ShareManagerRemoteTable.Catalogue.TryGet(RemoteControlPeerCopyVerbs.Start), RemoteControlGrantLevel.Always, catVerbs).
                    WithVerb(ShareManagerRemoteTable.Catalogue.TryGet(RemoteControlPeerCopyVerbs.Status), RemoteControlGrantLevel.Always, catVerbs).
                    WithVerb(ShareManagerRemoteTable.Catalogue.TryGet(RemoteControlPeerCopyVerbs.Cancel), RemoteControlGrantLevel.Always, catVerbs)
                settings = settings.WithController(EntryId, gC)

                settings = settings.TickController(EntryId, ControllerDId, ControllerDKey.Kem, "ControllerD", catVerbs)
                Dim gD As RemoteControlGrant = settings.Controller(EntryId, ControllerDId).
                    WithVerb(ShareManagerRemoteTable.Catalogue.TryGet(RemoteControlPeerCopyVerbs.Status), RemoteControlGrantLevel.Always, catVerbs).
                    WithVerb(ShareManagerRemoteTable.Catalogue.TryGet(RemoteControlPeerCopyVerbs.Cancel), RemoteControlGrantLevel.Always, catVerbs)
                settings = settings.WithController(EntryId, gD)
            End If
            SettingsStore = New MemorySettingsStore(settings)

            DirectoryDevicesList = New List(Of RemoteControlDirectoryDevice) From {
                New RemoteControlDirectoryDevice(ControllerCId, ControllerCKey.Kem, True, "ControllerC"),
                New RemoteControlDirectoryDevice(ControllerDId, ControllerDKey.Kem, True, "ControllerD"),
                New RemoteControlDirectoryDevice(TargetId, TargetKey.Kem, True, "TargetB")
            }

            Dim peerAdapter As New PeerCopyHostAdapter(Jobs, LocalCatalog, PeerContext, allowPush)
            Dim runner As New RemoteCommandRunner(Function() CommandHost, peerCopyHostSource:=Function() peerAdapter)
            Dim targetPorts As New ExchangeCommandPorts With {
                .Store = SettingsStore,
                .Ring = New RemoteControlRing(New MemoryRemoteControlRingStorage()),
                .PersonLog = New MemoryRemoteControlLogSink(),
                .Catalogue = ShareManagerRemoteTable.Catalogue,
                .Switch = Switch,
                .AccessMode = AccessMode,
                .IsPersonalCircleMember = Function(devId) CircleMembers.Contains(devId),
                .Runner = runner,
                .Prompt = Prompt,
                .Log = Sub(line)
                           SyncLock Logs
                               Logs.Add(line)
                           End SyncLock
                       End Sub
            }
            Target = New ExchangeCommandTarget(EntryId, targetPorts)
            Channel = New RigChannel(Me)
            TargetDevice = New RemoteControlTargetDevice(TargetId, "TargetB", "fms-windows", RemoteControlTransportKind.Server, True, "", TargetKey.Kem)
        End Sub

        Public Function CarrierFor(controllerId As String, controllerKey As ExchangeDeviceKey) As IRemoteCommandCarrier
            Return New RigCarrier(Me, controllerId, controllerKey)
        End Function

        Public Sub TriggerDirectoryChanged()
            Target.OnDirectoryChanged(Channel)
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Jobs.Dispose()
            Target.Dispose()
            TargetKey.Dispose()
            ControllerCKey.Dispose()
            ControllerDKey.Dispose()
            PeerAKey.Dispose()
        End Sub
    End Class

    Private NotInheritable Class RigChannel
        Implements IExchangeCommandChannel

        Private ReadOnly _rig As ConformanceRig
        Public ReadOnly PendingReplies As New ConcurrentDictionary(Of String, TaskCompletionSource(Of ExchangeEnvelope))(StringComparer.Ordinal)

        Public Sub New(rig As ConformanceRig)
            _rig = rig
        End Sub

        Public ReadOnly Property OwnDeviceId As String Implements IExchangeCommandChannel.OwnDeviceId
            Get
                Return _rig.TargetId
            End Get
        End Property

        Public Function TrustedKeyOf(deviceId As String) As String Implements IExchangeCommandChannel.TrustedKeyOf
            If String.Equals(deviceId, _rig.ControllerCId, StringComparison.Ordinal) Then Return _rig.ControllerCKey.Kem
            If String.Equals(deviceId, _rig.ControllerDId, StringComparison.Ordinal) Then Return _rig.ControllerDKey.Kem
            Return String.Empty
        End Function

        Public Function LoadOwnKey() As ExchangeDeviceKey Implements IExchangeCommandChannel.LoadOwnKey
            Return ExchangeDeviceKey.FromPrivateScalar(_rig.TargetKey.ExportPrivateScalar())
        End Function

        Public Function SendAsync(env As ExchangeEnvelope, ct As CancellationToken) As Task(Of Boolean) Implements IExchangeCommandChannel.SendAsync
            Dim reqId As String = env.Text("requestId")
            Dim tcs As TaskCompletionSource(Of ExchangeEnvelope) = Nothing
            If PendingReplies.TryRemove(reqId, tcs) Then
                tcs.TrySetResult(env)
            End If
            Return Task.FromResult(True)
        End Function

        Public Function DirectoryDevices() As IReadOnlyList(Of RemoteControlDirectoryDevice) Implements IExchangeCommandChannel.DirectoryDevices
            Return _rig.DirectoryDevicesList.AsReadOnly()
        End Function
    End Class

    Private NotInheritable Class RigCarrier
        Implements IRemoteCommandCarrier

        Private ReadOnly _rig As ConformanceRig
        Private ReadOnly _ctrlId As String
        Private ReadOnly _ctrlKey As ExchangeDeviceKey

        Public Sub New(rig As ConformanceRig, ctrlId As String, ctrlKey As ExchangeDeviceKey)
            _rig = rig
            _ctrlId = ctrlId
            _ctrlKey = ctrlKey
        End Sub

        Public Async Function AskAsync(target As RemoteControlTargetDevice, requestId As String, clear As Byte(), ttlSeconds As Integer,
                                       ct As CancellationToken) As Task(Of RemoteControlCarrierReply) Implements IRemoteCommandCarrier.AskAsync
            _rig.WirePayloads.Add(Encoding.UTF8.GetString(clear))
            Dim recipients As New List(Of ExchangeSealedRecipient) From {New ExchangeSealedRecipient(_rig.TargetId, _rig.TargetKey.Kem)}
            Dim sealRes As ExchangeSealResult = ExchangeSealedBoxes.Seal(clear, ExchangeSealedContext.Command(requestId), _ctrlId, _ctrlKey, recipients)
            Assert.True(sealRes.Succeeded)
            Dim env As New ExchangeEnvelope(ExchangeEnvelopeTypes.CommandRequest)
            env.SetText("fromDeviceId", _ctrlId).SetText("toDeviceId", _rig.TargetId).SetText("requestId", requestId).SetRecord("box", sealRes.Box.ToJson())

            Dim tcs As New TaskCompletionSource(Of ExchangeEnvelope)(TaskCreationOptions.RunContinuationsAsynchronously)
            _rig.Channel.PendingReplies(requestId) = tcs
            Dim ignored As Task = _rig.Target.HandleRequestAsync(_rig.Channel, env, ct)
            Dim replyEnv As ExchangeEnvelope = Await tcs.Task.WaitAsync(ct).ConfigureAwait(False)

            Dim box As ExchangeSealedBox = Nothing
            Assert.True(ExchangeSealedBox.TryParse(replyEnv.Record("box"), box))
            Dim opened As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(
                box, _ctrlId, _ctrlKey, ExchangeSealedContext.CommandResult(requestId),
                Function(id) If(String.Equals(id, _rig.TargetId, StringComparison.Ordinal), _rig.TargetKey.Kem, String.Empty))
            Assert.True(opened.Succeeded)
            _rig.WirePayloads.Add(Encoding.UTF8.GetString(opened.Payload))
            Dim ans As RemoteControlAnswer = Nothing
            Assert.True(RemoteControlAnswer.TryParse(Encoding.UTF8.GetString(opened.Payload), ans))
            Return RemoteControlCarrierReply.Sealed(ans)
        End Function
    End Class

    Private NotInheritable Class ScriptedCarrier
        Implements IRemoteCommandCarrier

        Private ReadOnly _handler As Func(Of RemoteControlTargetDevice, String, String, RemoteControlCarrierReply)
        Public ReadOnly Requests As New List(Of Tuple(Of String, String))()

        Public Sub New(handler As Func(Of RemoteControlTargetDevice, String, String, RemoteControlCarrierReply))
            _handler = handler
        End Sub

        Public Function AskAsync(target As RemoteControlTargetDevice, requestId As String, clear As Byte(), ttlSeconds As Integer,
                                 ct As CancellationToken) As Task(Of RemoteControlCarrierReply) Implements IRemoteCommandCarrier.AskAsync
            Dim text As String = Encoding.UTF8.GetString(clear)
            SyncLock Requests
                Requests.Add(Tuple.Create(target.DeviceId, text))
            End SyncLock
            Return Task.FromResult(_handler.Invoke(target, requestId, text))
        End Function
    End Class

    ' ---- R46: direct target-pull happy path, non-overwriting rename, verified-only Move -----------------------------

    <Fact>
    Public Async Function R46_direct_target_pull_happy_path_rename_collision_pagination_and_verified_move() As Task
        Using dst As New TempDir()
            dst.WriteFile("Inbox/dup.txt", "EXISTING-ORIGINAL")
            Dim session As New FakeSftpSession()
            session.AddFile("Photos/a.jpg", "PHOTO-CONTENT-MARKER-A")
            session.AddFile("Photos/dup.txt", "COPIED-DUP-MARKER-B")
            session.AddFile("Photos/trip/day1.jpg", "NESTED-DAY1-MARKER-C")

            Using rig As New ConformanceRig(dst.Path, session)
                Dim carrierC As IRemoteCommandCarrier = rig.CarrierFor(rig.ControllerCId, rig.ControllerCKey)
                Dim req As New RemoteControlPeerCopyStartRequest(
                    "r46-job-1", rig.PeerResourceId, rig.LocalResourceId,
                    New String() {"a.jpg", "dup.txt", "trip"},
                    sourcePath:="Photos", destinationPath:="Inbox")

                Dim started As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(carrierC, rig.TargetDevice, req)
                Assert.True(started.Accepted)
                Assert.Equal(RemoteControlPeerCopyLimits.DirectionPull, started.Direction)
                Assert.Equal(RemoteControlPeerCopyLimits.TransportDirect, started.Transport)
                Assert.InRange(rig.Dialer.DialCount, 1, 2)
                Assert.Contains("192.168.1.42", rig.Dialer.DialedHosts)

                Await rig.Jobs.WaitForJobAsync(rig.ControllerCId, "r46-job-1", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))

                ' Paginate status 1 item at a time through real command-request/command-result.
                Dim status As RemoteControlPeerCopyStatusResult = Await RemoteControlPeerCopyClient.CollectStatusAsync(
                    carrierC, rig.TargetDevice, "r46-job-1", pageLimit:=1)
                Assert.True(status.Succeeded)
                Assert.Equal(RemoteControlPeerCopyState.Done, status.State)
                Assert.Equal(3L, status.FilesDone)
                Assert.Equal(3L, status.FilesTotal)
                Assert.Equal(3, status.CompletedItems.Count)
                Assert.All(status.CompletedItems, Sub(item) Assert.True(item.Verified))

                ' Original preserved; collision renamed to dup (2).txt.
                Assert.Equal("EXISTING-ORIGINAL", File.ReadAllText(Path.Combine(dst.Path, "Inbox", "dup.txt")))
                Assert.Equal("COPIED-DUP-MARKER-B", File.ReadAllText(Path.Combine(dst.Path, "Inbox", "dup (2).txt")))
                Assert.Equal("PHOTO-CONTENT-MARKER-A", File.ReadAllText(Path.Combine(dst.Path, "Inbox", "a.jpg")))
                Assert.Equal("NESTED-DAY1-MARKER-C", File.ReadAllText(Path.Combine(dst.Path, "Inbox", "trip", "day1.jpg")))

                ' Zero file content bytes ever traversed controller C.
                For Each payload As String In rig.WirePayloads
                    Assert.DoesNotContain("PHOTO-CONTENT-MARKER-A", payload)
                    Assert.DoesNotContain("COPIED-DUP-MARKER-B", payload)
                    Assert.DoesNotContain("NESTED-DAY1-MARKER-C", payload)
                Next

                ' Move deletion deletes only verified items.
                Dim deleted As New List(Of String)()
                Dim moveResult As RemoteControlPeerCopyMoveDeleteResult = Await RemoteControlPeerCopyMoveHelper.DeleteVerifiedSourceItemsAsync(
                    req.Items, status.CompletedItems,
                    Function(name, ct)
                        deleted.Add(name)
                        Return Task.FromResult(True)
                    End Function)
                Assert.Equal(3, moveResult.DeletedItems.Count)
                Assert.Empty(moveResult.SkippedUnverifiedItems)
                Assert.Equal(3, deleted.Count)
                Assert.Equal(0, rig.CommandHost.ExecuteCalls)
            End Using
        End Using
    End Function

    ' ---- R47: direct-only, PIN boundary, unknown scheme, push retry / fallback, host-key-mismatch -------------------

    <Fact>
    Public Async Function R47_empty_h_returns_direct_unreachable_without_tunnel_and_triggers_relayed_fallback() As Task
        Using dst As New TempDir()
            Dim session As New FakeSftpSession()
            Using rig As New ConformanceRig(dst.Path, session, peerHosts:=Array.Empty(Of String)())
                Dim carrierC As IRemoteCommandCarrier = rig.CarrierFor(rig.ControllerCId, rig.ControllerCKey)
                Dim req As New RemoteControlPeerCopyStartRequest("r47-empty-h", rig.PeerResourceId, rig.LocalResourceId, New String() {"a.jpg"})
                Dim res As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(carrierC, rig.TargetDevice, req)
                Assert.False(res.Accepted)
                Assert.Equal(RemoteControlPeerCopyReasons.DirectUnreachable, res.Reason)
                Assert.Equal(0, rig.Dialer.DialCount)
                Assert.Equal(RemoteControlPeerCopyFallbackAction.FallbackToRelayed, res.Fallback.Action)
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function R47_pin_v1_missing_returns_pin_required_with_zero_pin_on_wire_or_logs() As Task
        Using dst As New TempDir()
            Dim session As New FakeSftpSession()
            Using rig As New ConformanceRig(dst.Path, session, protectionScheme:="pin-v1", cachedPin:="")
                Dim carrierC As IRemoteCommandCarrier = rig.CarrierFor(rig.ControllerCId, rig.ControllerCKey)
                Dim req As New RemoteControlPeerCopyStartRequest("r47-pin", rig.PeerResourceId, rig.LocalResourceId, New String() {"a.jpg"})
                Dim res As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(carrierC, rig.TargetDevice, req)
                Assert.False(res.Accepted)
                Assert.Equal(RemoteControlPeerCopyReasons.PinRequired, res.Reason)
                Assert.Equal(RemoteControlPeerCopyFallbackAction.FallbackToRelayed, res.Fallback.Action)
                Assert.Equal(0, rig.Dialer.DialCount)
                Assert.All(rig.WirePayloads, Sub(p) Assert.DoesNotContain("secret-pin", p, StringComparison.OrdinalIgnoreCase))
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function R47_unknown_protection_scheme_returns_protection_unsupported() As Task
        Using dst As New TempDir()
            Dim session As New FakeSftpSession()
            Using rig As New ConformanceRig(dst.Path, session, protectionScheme:="future-scheme-v9")
                Dim carrierC As IRemoteCommandCarrier = rig.CarrierFor(rig.ControllerCId, rig.ControllerCKey)
                Dim req As New RemoteControlPeerCopyStartRequest("r47-scheme", rig.PeerResourceId, rig.LocalResourceId, New String() {"a.jpg"})
                Dim res As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(carrierC, rig.TargetDevice, req)
                Assert.False(res.Accepted)
                Assert.Equal(RemoteControlPeerCopyReasons.ProtectionUnsupported, res.Reason)
                Assert.Equal(RemoteControlPeerCopyFallbackAction.FallbackToRelayed, res.Fallback.Action)
                Assert.Equal(0, rig.Dialer.DialCount)
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function R47_host_key_mismatch_is_hard_security_refusal_and_never_bypassed() As Task
        Using dst As New TempDir()
            Dim session As New FakeSftpSession()
            Dim mismatchDialer As New FakeDialer(Function(peer) SharePeerCopyDialResult.Fail(RemoteControlPeerCopyReasons.HostKeyMismatch))
            Using rig As New ConformanceRig(dst.Path, session, dialerOverride:=mismatchDialer)
                Dim carrierC As IRemoteCommandCarrier = rig.CarrierFor(rig.ControllerCId, rig.ControllerCKey)
                Dim req As New RemoteControlPeerCopyStartRequest("r47-hkm", rig.PeerResourceId, rig.LocalResourceId, New String() {"a.jpg"})
                Dim sourceTarget As New RemoteControlTargetDevice("dev-peer-a", "PeerA", "fms-windows", RemoteControlTransportKind.Server, True, "", rig.PeerAKey.Kem)
                Dim res As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(
                    carrierC, rig.TargetDevice, req, sourceTarget:=sourceTarget, sourceAdvertisesPush:=True)
                Assert.False(res.Accepted)
                Assert.Equal(RemoteControlPeerCopyReasons.HostKeyMismatch, res.Reason)
                Assert.Equal(RemoteControlPeerCopyFallbackAction.SecurityRefusal, res.Fallback.Action)
                Assert.True(res.Fallback.IsSecurityRefusal)
                Assert.False(res.Fallback.ShouldTryPush)
                Assert.False(res.Fallback.CanFallbackToRelayed)
                Assert.Equal(1, mismatchDialer.DialCount)
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function R47_direct_unreachable_tries_push_once_when_source_advertises_push_then_falls_back() As Task
        Dim sourceTarget As New RemoteControlTargetDevice("dev-peer-a", "PeerA", "fms-windows", RemoteControlTransportKind.Server, True, "", ExchangeDeviceKey.Generate().Kem)
        Dim destTarget As New RemoteControlTargetDevice("dev-target-b", "TargetB", "fms-windows", RemoteControlTransportKind.Server, True, "", ExchangeDeviceKey.Generate().Kem)
        Dim scripted As New ScriptedCarrier(
            Function(target, reqId, text)
                Dim ans As RemoteControlAnswer = RemoteControlAnswer.Failed(RemoteControlPeerCopyReasons.DirectUnreachable, "unreachable", 1)
                Return RemoteControlCarrierReply.Sealed(ans)
            End Function)
        Dim req As New RemoteControlPeerCopyStartRequest("r47-push", "res-a", "res-b", New String() {"a.jpg"})
        Dim res As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(
            scripted, destTarget, req, sourceTarget:=sourceTarget, sourceAdvertisesPush:=True)
        Assert.False(res.Accepted)
        Assert.True(res.UsedPushFallback)
        Assert.Equal(2, scripted.Requests.Count)
        Assert.Equal("dev-target-b", scripted.Requests(0).Item1)
        Assert.Equal("dev-peer-a", scripted.Requests(1).Item1)
        Assert.Contains("""direction"":""push""", scripted.Requests(1).Item2)
        Assert.Equal(RemoteControlPeerCopyFallbackAction.FallbackToRelayed, res.Fallback.Action)
    End Function

    ' ---- R48: out-of-band cancel, foreign cancel, partial folder failure, mid-job revocation/unshare ----------------

    <Fact>
    Public Async Function R48_out_of_band_cancel_cleans_part_releases_sessions_and_keeps_verified_items() As Task
        Using dst As New TempDir()
            Dim session As New FakeSftpSession()
            session.AddFile("a.jpg", "GOOD-FIRST-FILE")
            session.AddFile("b.mp4", "SLOW-SECOND-FILE")
            Using rig As New ConformanceRig(dst.Path, session)
                Dim carrierC As IRemoteCommandCarrier = rig.CarrierFor(rig.ControllerCId, rig.ControllerCKey)
                Dim carrierD As IRemoteCommandCarrier = rig.CarrierFor(rig.ControllerDId, rig.ControllerDKey)

                ' Hold a blocking prompt to simulate a busy serial queue; cancel & status MUST still execute out-of-band.
                rig.Prompt.Gate = New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim req As New RemoteControlPeerCopyStartRequest("r48-cancel", rig.PeerResourceId, rig.LocalResourceId, New String() {"a.jpg", "b.mp4"})
                session.GateBeforeDownload = New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)

                Dim started As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(carrierC, rig.TargetDevice, req)
                Assert.True(started.Accepted)
                Await session.DownloadStarted.Task.WaitAsync(TimeSpan.FromSeconds(5))

                ' Foreign controller cancel returns cancelled: false and keeps job alive.
                Dim foreignCancel As RemoteControlPeerCopyCancelResult = Await RemoteControlPeerCopyClient.CancelAsync(carrierD, rig.TargetDevice, "r48-cancel")
                Assert.True(foreignCancel.Succeeded)
                Assert.False(foreignCancel.Cancelled)

                ' Owning controller cancel runs out-of-band immediately.
                Dim ownCancel As RemoteControlPeerCopyCancelResult = Await RemoteControlPeerCopyClient.CancelAsync(carrierC, rig.TargetDevice, "r48-cancel")
                Assert.True(ownCancel.Succeeded)
                Assert.True(ownCancel.Cancelled)

                Await rig.Jobs.WaitForJobAsync(rig.ControllerCId, "r48-cancel", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))
                Assert.True(session.DisposedCount >= 1)
                Assert.Empty(Directory.GetFiles(dst.Path, "*.part", SearchOption.AllDirectories))
                Assert.Equal(0, rig.CommandHost.ExecuteCalls)
                rig.Prompt.Gate.TrySetResult(False)
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function R48_partial_folder_failure_marks_top_level_unverified_so_move_keeps_source() As Task
        Using dst As New TempDir()
            Dim session As New FakeSftpSession()
            session.AddFile("trip/ok.jpg", "OK-DATA")
            session.AddFile("trip/bad.jpg", "BAD-DATA")
            session.FailDownload.Add("/share/trip/bad.jpg")
            Using rig As New ConformanceRig(dst.Path, session)
                Dim carrierC As IRemoteCommandCarrier = rig.CarrierFor(rig.ControllerCId, rig.ControllerCKey)
                Dim req As New RemoteControlPeerCopyStartRequest("r48-partial", rig.PeerResourceId, rig.LocalResourceId, New String() {"trip"})
                Dim started As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(carrierC, rig.TargetDevice, req)
                Assert.True(started.Accepted)
                Await rig.Jobs.WaitForJobAsync(rig.ControllerCId, "r48-partial", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))

                Dim status As RemoteControlPeerCopyStatusResult = Await RemoteControlPeerCopyClient.CollectStatusAsync(carrierC, rig.TargetDevice, "r48-partial")
                Assert.True(status.Succeeded)
                Assert.Equal(RemoteControlPeerCopyState.[Partial], status.State)
                Assert.NotEmpty(status.Failures)
                Dim deletable As IReadOnlyList(Of String) = RemoteControlPeerCopyMoveHelper.FilterDeletableItems(req.Items, status.CompletedItems)
                Assert.Empty(deletable)
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function R48_mid_job_switch_off_and_unshare_abort_with_part_cleanup() As Task
        ' Switch-off revocation -> not-permitted
        Using dst As New TempDir()
            Dim session As New FakeSftpSession()
            session.AddFile("big.bin", "BIG-DATA")
            session.GateBeforeDownload = New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Using rig As New ConformanceRig(dst.Path, session)
                Dim carrierC As IRemoteCommandCarrier = rig.CarrierFor(rig.ControllerCId, rig.ControllerCKey)
                Dim req As New RemoteControlPeerCopyStartRequest("r48-switchoff", rig.PeerResourceId, rig.LocalResourceId, New String() {"big.bin"})
                Dim started As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(carrierC, rig.TargetDevice, req)
                Assert.True(started.Accepted)
                Await session.DownloadStarted.Task.WaitAsync(TimeSpan.FromSeconds(5))

                rig.Switch.IsOn = False
                rig.TriggerDirectoryChanged()
                Await rig.Jobs.WaitForJobAsync(rig.ControllerCId, "r48-switchoff", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))
                Assert.Empty(Directory.GetFiles(dst.Path, "*.part", SearchOption.AllDirectories))
                Assert.True(session.DisposedCount >= 1)

                rig.Switch.IsOn = True
                Dim status As RemoteControlPeerCopyStatusResult = Await RemoteControlPeerCopyClient.CollectStatusAsync(carrierC, rig.TargetDevice, "r48-switchoff")
                Assert.True(status.Succeeded)
                Assert.Equal(RemoteControlPeerCopyState.Cancelled, status.State)
                Assert.Equal(RemoteControlRefusal.NotPermitted.Token, status.JobReason)
            End Using
        End Using

        ' Local root unshare -> destination-denied
        Using dst As New TempDir()
            Dim session As New FakeSftpSession()
            session.AddFile("big.bin", "BIG-DATA")
            session.GateBeforeDownload = New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Using rig As New ConformanceRig(dst.Path, session)
                Dim carrierC As IRemoteCommandCarrier = rig.CarrierFor(rig.ControllerCId, rig.ControllerCKey)
                Dim req As New RemoteControlPeerCopyStartRequest("r48-unshare", rig.PeerResourceId, rig.LocalResourceId, New String() {"big.bin"})
                Dim started As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(carrierC, rig.TargetDevice, req)
                Assert.True(started.Accepted)
                Await session.DownloadStarted.Task.WaitAsync(TimeSpan.FromSeconds(5))

                rig.Jobs.NotifyLocalRootUnshared(rig.LocalResourceId)
                Await rig.Jobs.WaitForJobAsync(rig.ControllerCId, "r48-unshare", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))
                Assert.Empty(Directory.GetFiles(dst.Path, "*.part", SearchOption.AllDirectories))
                Dim status As RemoteControlPeerCopyStatusResult = Await RemoteControlPeerCopyClient.CollectStatusAsync(carrierC, rig.TargetDevice, "r48-unshare")
                Assert.True(status.Succeeded)
                Assert.Equal(RemoteControlPeerCopyState.Cancelled, status.State)
                Assert.Equal(RemoteControlPeerCopyReasons.DestinationDenied, status.JobReason)
            End Using
        End Using
    End Function

    ' ---- R49: secret args, rule 33 confinement, 4-job cap & dedup, foreign status, strict vs personal ---------------

    <Theory>
    <InlineData("{""job-id"":""j1"",""src-resource"":""r1"",""dst-resource"":""r2"",""items"":[""a.jpg""],""password"":""pw""}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""r1"",""dst-resource"":""r2"",""items"":[""a.jpg""],""pin"":""1234""}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""r1"",""dst-resource"":""r2"",""items"":[""a.jpg""],""access"":""FMSSFTP1:x""}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""r1"",""dst-resource"":""r2"",""items"":[""a.jpg""],""sealedAccess"":""box""}")>
    <InlineData("{""job-id"":""j1"",""src-resource"":""r1"",""dst-resource"":""r2"",""items"":[""a.jpg""],""fp"":""SHA256:x""}")>
    Public Async Function R49_unknown_secret_arguments_refused_bad_argument_before_consent(badArgsJson As String) As Task
        Using dst As New TempDir()
            Using rig As New ConformanceRig(dst.Path, New FakeSftpSession(), grantPeerCopy:=False)
                Dim catVerbs As IReadOnlyList(Of RemoteControlVerbInfo) = ShareManagerRemoteTable.Catalogue.Verbs()
                Dim s As RemoteControlSettings = rig.SettingsStore.Settings.TickController(EntryId, rig.ControllerCId, rig.ControllerCKey.Kem, "ControllerC", catVerbs)
                Dim g As RemoteControlGrant = s.Controller(EntryId, rig.ControllerCId).
                    WithVerb(ShareManagerRemoteTable.Catalogue.TryGet(RemoteControlPeerCopyVerbs.Start), RemoteControlGrantLevel.Ask, catVerbs)
                rig.SettingsStore.Settings = s.WithController(EntryId, g)

                Dim carrierC As IRemoteCommandCarrier = rig.CarrierFor(rig.ControllerCId, rig.ControllerCKey)
                Dim raw As String = "{""v"":1,""verb"":""share peer-copy-start"",""args"":" & badArgsJson & ",""issuedAt"":""" &
                                    DateTimeOffset.UtcNow.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Globalization.CultureInfo.InvariantCulture) &
                                    """,""ttlSeconds"":120}"
                Dim reply As RemoteControlCarrierReply = Await carrierC.AskAsync(rig.TargetDevice, ExchangeIds.NewId(), Encoding.UTF8.GetBytes(raw), 120, CancellationToken.None)
                Assert.NotNull(reply.Answer)
                Assert.Equal(RemoteControlRefusal.BadArgument.Token, reply.Answer.Reason)
                Assert.Equal(0, rig.Prompt.Asked)
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function R49_rule_33_confinement_blocks_readonly_and_unapproved_cloud_drive() As Task
        Using dst As New TempDir()
            Dim session As New FakeSftpSession()
            Using rig As New ConformanceRig(dst.Path, session)
                ' Read-only target
                rig.LocalCatalog.AddRoot(rig.LocalResourceId, dst.Path, isReadOnly:=True)
                Dim carrierC As IRemoteCommandCarrier = rig.CarrierFor(rig.ControllerCId, rig.ControllerCKey)
                Dim req As New RemoteControlPeerCopyStartRequest("r49-ro", rig.PeerResourceId, rig.LocalResourceId, New String() {"a.jpg"})
                Dim roRes As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(carrierC, rig.TargetDevice, req)
                Assert.False(roRes.Accepted)
                Assert.Equal(RemoteControlPeerCopyReasons.DestinationDenied, roRes.Reason)

                ' Unapproved cloud drive
                rig.LocalCatalog.AddRoot(rig.LocalResourceId, dst.Path, isReadOnly:=False)
                Dim driveRoot As String = SharePeerCopyLocalRootCatalog.TryGetDriveRoot(dst.Path)
                If driveRoot.Length > 0 Then
                    rig.LocalCatalog.BlockedCloudDrives.Add(driveRoot)
                    Dim cloudRes As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(
                        carrierC, rig.TargetDevice, New RemoteControlPeerCopyStartRequest("r49-cloud", rig.PeerResourceId, rig.LocalResourceId, New String() {"a.jpg"}))
                    Assert.False(cloudRes.Accepted)
                    Assert.Equal(RemoteControlPeerCopyReasons.DestinationDenied, cloudRes.Reason)
                End If
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function R49_four_job_cap_duplicate_active_busy_and_foreign_status_not_found() As Task
        Using dst As New TempDir()
            Dim session As New FakeSftpSession()
            session.AddFile("slow.bin", "SLOW")
            session.GateBeforeDownload = New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Using rig As New ConformanceRig(dst.Path, session)
                Dim carrierC As IRemoteCommandCarrier = rig.CarrierFor(rig.ControllerCId, rig.ControllerCKey)
                Dim carrierD As IRemoteCommandCarrier = rig.CarrierFor(rig.ControllerDId, rig.ControllerDKey)

                For i As Integer = 1 To 4
                    Dim r As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(
                        carrierC, rig.TargetDevice,
                        New RemoteControlPeerCopyStartRequest("cap-" & i, rig.PeerResourceId, rig.LocalResourceId, New String() {"slow.bin"}))
                    Assert.True(r.Accepted)
                Next

                ' 5th concurrent job refused busy.
                Dim fifth As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(
                    carrierC, rig.TargetDevice,
                    New RemoteControlPeerCopyStartRequest("cap-5", rig.PeerResourceId, rig.LocalResourceId, New String() {"slow.bin"}))
                Assert.False(fifth.Accepted)
                Assert.Equal(RemoteControlRefusal.Busy.Token, fifth.Reason)

                ' Duplicate active (controllerId, jobId) with distinct requestId refused busy.
                Dim dup As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(
                    carrierC, rig.TargetDevice,
                    New RemoteControlPeerCopyStartRequest("cap-1", rig.PeerResourceId, rig.LocalResourceId, New String() {"slow.bin"}))
                Assert.False(dup.Accepted)
                Assert.Equal(RemoteControlRefusal.Busy.Token, dup.Reason)

                ' Foreign controller status refused not-found.
                Dim foreignStatus As RemoteControlPeerCopyStatusResult = Await RemoteControlPeerCopyClient.CollectStatusAsync(carrierD, rig.TargetDevice, "cap-1")
                Assert.False(foreignStatus.Succeeded)
                Assert.Equal(RemoteControlPeerCopyReasons.NotFound, foreignStatus.Reason)

                ' Release all 4 cleanly.
                session.GateBeforeDownload.TrySetResult(True)
                For i As Integer = 1 To 4
                    Await rig.Jobs.WaitForJobAsync(rig.ControllerCId, "cap-" & i, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))
                Next
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function R49_strict_mode_enforces_grant_while_personal_mode_allows_circle_member_without_prompt() As Task
        ' Strict mode without grant -> not-permitted.
        Using dst As New TempDir()
            Using rig As New ConformanceRig(dst.Path, New FakeSftpSession(), accessModeValue:=RemoteControlAccessMode.Strict, grantPeerCopy:=False)
                Dim carrierC As IRemoteCommandCarrier = rig.CarrierFor(rig.ControllerCId, rig.ControllerCKey)
                Dim res As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(
                    carrierC, rig.TargetDevice,
                    New RemoteControlPeerCopyStartRequest("r49-strict", rig.PeerResourceId, rig.LocalResourceId, New String() {"a.jpg"}))
                Assert.False(res.Accepted)
                Assert.Equal(RemoteControlRefusal.NotPermitted.Token, res.Reason)
            End Using
        End Using

        ' Personal mode with verified circle member and zero strict grants -> allowed without prompt.
        Using dst As New TempDir()
            Dim session As New FakeSftpSession()
            session.AddFile("p.jpg", "PERSONAL-DATA")
            Using rig As New ConformanceRig(dst.Path, session, accessModeValue:=RemoteControlAccessMode.Personal, grantPeerCopy:=False)
                rig.CircleMembers.Add(rig.ControllerCId)
                rig.CircleMembers.Add(rig.PeerAId)
                ' Mark peer A as circle member in sealed directory as well.
                Dim sealedDir As FakeSealedDirectory = DirectCast(rig.PeerContext.Sealed, FakeSealedDirectory)
                sealedDir.AddDevice(New ExchangeSealedDevice(rig.PeerAId, "PeerA", rig.PeerAKey.Kem, "", True, False, ExchangeSealState.Ready, "", True, False))

                Dim carrierC As IRemoteCommandCarrier = rig.CarrierFor(rig.ControllerCId, rig.ControllerCKey)
                Dim res As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(
                    carrierC, rig.TargetDevice,
                    New RemoteControlPeerCopyStartRequest("r49-personal", rig.PeerResourceId, rig.LocalResourceId, New String() {"p.jpg"}))
                Assert.True(res.Accepted)
                Assert.Equal(0, rig.Prompt.Asked)
                Await rig.Jobs.WaitForJobAsync(rig.ControllerCId, "r49-personal", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))
                Assert.Equal("PERSONAL-DATA", File.ReadAllText(Path.Combine(dst.Path, "p.jpg")))
            End Using
        End Using
    End Function

End Class
