#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Net.Sockets
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports Renci.SshNet
Imports Renci.SshNet.Common
Imports Renci.SshNet.Messages.Transport
Imports Renci.SshNet.Sftp

' FMSWIN-1513: Direct-only peer sftp-share resolution, sealedAccess opening (DEVICE-EXCHANGE item DI, trust DG/IT/JG/JH),
' protection.scheme / pin-v1 local secret-store boundary, strict SSH host-key verification against opened descriptor fp,
' direct-only h= SSH.NET dialing (zero section 7.5 tunnel fallback), and SHARE-SESSION 1.4 rules 6-10 session pooling.
' Zero secrets, passwords, PINs, or raw IDs are ever logged or placed on the wire.

''' <summary>Local-only secret store for cached peer <c>pin-v1</c> PINs. Never reads from wire args or writes to logs.</summary>
Friend Interface ISharePeerCopyPinStore

    Function TryGetPin(entryId As String, resourceId As String) As String
    Sub ForgetPin(entryId As String, resourceId As String)

End Interface

''' <summary>Default peer PIN store reading <see cref="ResourcePinMemory"/> first, then an optional dormant
''' CurrentUser DPAPI file (<c>peer-copy-pins.dat</c>).</summary>
Friend NotInheritable Class SharePeerCopyPinStore
    Implements ISharePeerCopyPinStore

    Private Const FileName As String = "peer-copy-pins.dat"
    Private Const Magic As String = "FMSPCPIN1"
    Private Shared ReadOnly Entropy As Byte() = Encoding.UTF8.GetBytes("FastMediaSorter.PeerCopy.Pins.v1")

    Private ReadOnly _dpapiPath As String

    Friend Sub New(Optional directory As String = Nothing)
        _dpapiPath = If(String.IsNullOrWhiteSpace(directory), String.Empty, Path.Combine(directory, FileName))
    End Sub

    Public Function TryGetPin(entryId As String, resourceId As String) As String Implements ISharePeerCopyPinStore.TryGetPin
        If String.IsNullOrEmpty(resourceId) Then Return String.Empty
        Dim descriptor As New ResourceDescriptor With {
            .Id = resourceId,
            .ExchangeEntryId = If(entryId, String.Empty),
            .ExchangeResourceId = resourceId,
            .PinRequired = True
        }
        Dim memPin As String = ResourcePinMemory.GetPin(descriptor)
        If Not String.IsNullOrEmpty(memPin) Then Return memPin
        Return TryReadDpapiPin(entryId, resourceId)
    End Function

    Public Sub ForgetPin(entryId As String, resourceId As String) Implements ISharePeerCopyPinStore.ForgetPin
        If String.IsNullOrEmpty(resourceId) Then Return
        Dim descriptor As New ResourceDescriptor With {
            .Id = resourceId,
            .ExchangeEntryId = If(entryId, String.Empty),
            .ExchangeResourceId = resourceId,
            .PinRequired = True
        }
        ResourcePinMemory.Forget(descriptor)
        TryRemoveDpapiPin(entryId, resourceId)
    End Sub

    Private Function TryReadDpapiPin(entryId As String, resourceId As String) As String
        If _dpapiPath.Length = 0 OrElse Not File.Exists(_dpapiPath) Then Return String.Empty
        Dim plain As Byte() = Nothing
        Try
            Dim blob As Byte() = File.ReadAllBytes(_dpapiPath)
            plain = ProtectedData.Unprotect(blob, Entropy, DataProtectionScope.CurrentUser)
            Dim text As String = Encoding.UTF8.GetString(plain)
            Dim nl As Integer = text.IndexOf(ControlChars.Lf)
            If nl < 0 OrElse Not String.Equals(text.Substring(0, nl), Magic, StringComparison.Ordinal) Then
                Return String.Empty
            End If
            Using doc As JsonDocument = JsonDocument.Parse(text.Substring(nl + 1))
                Dim key As String = MakeKey(entryId, resourceId)
                Dim el As JsonElement = Nothing
                If doc.RootElement.ValueKind = JsonValueKind.Object AndAlso
                   doc.RootElement.TryGetProperty(key, el) AndAlso
                   el.ValueKind = JsonValueKind.String Then
                    Return If(el.GetString(), String.Empty)
                End If
            End Using
        Catch ex As Exception When TypeOf ex Is CryptographicException OrElse
                                   TypeOf ex Is JsonException OrElse
                                   TypeOf ex Is IOException OrElse
                                   TypeOf ex Is UnauthorizedAccessException
        Finally
            If plain IsNot Nothing Then Array.Clear(plain, 0, plain.Length)
        End Try
        Return String.Empty
    End Function

    Private Sub TryRemoveDpapiPin(entryId As String, resourceId As String)
        If _dpapiPath.Length = 0 OrElse Not File.Exists(_dpapiPath) Then Return
        Dim plain As Byte() = Nothing
        Dim nextPlain As Byte() = Nothing
        Try
            Dim blob As Byte() = File.ReadAllBytes(_dpapiPath)
            plain = ProtectedData.Unprotect(blob, Entropy, DataProtectionScope.CurrentUser)
            Dim text As String = Encoding.UTF8.GetString(plain)
            Dim nl As Integer = text.IndexOf(ControlChars.Lf)
            If nl < 0 OrElse Not String.Equals(text.Substring(0, nl), Magic, StringComparison.Ordinal) Then Return
            Dim map As Dictionary(Of String, String) =
                JsonSerializer.Deserialize(Of Dictionary(Of String, String))(text.Substring(nl + 1))
            If map Is Nothing OrElse Not map.Remove(MakeKey(entryId, resourceId)) Then Return
            If map.Count = 0 Then
                File.Delete(_dpapiPath)
                Return
            End If
            nextPlain = Encoding.UTF8.GetBytes(Magic & vbLf & JsonSerializer.Serialize(map))
            Dim protectedBytes As Byte() = ProtectedData.Protect(nextPlain, Entropy, DataProtectionScope.CurrentUser)
            Sza.AtomicFile.AtomicFile.WriteAllBytes(_dpapiPath, protectedBytes)
        Catch ex As Exception When TypeOf ex Is CryptographicException OrElse
                                   TypeOf ex Is JsonException OrElse
                                   TypeOf ex Is IOException OrElse
                                   TypeOf ex Is UnauthorizedAccessException
        Finally
            If plain IsNot Nothing Then Array.Clear(plain, 0, plain.Length)
            If nextPlain IsNot Nothing Then Array.Clear(nextPlain, 0, nextPlain.Length)
        End Try
    End Sub

    Private Shared Function MakeKey(entryId As String, resourceId As String) As String
        Return If(entryId, String.Empty) & ":" & resourceId
    End Function

End Class

''' <summary>Executor's own exchange directory and trust context used to resolve peer <c>sftp-share</c> records.</summary>
Friend NotInheritable Class SharePeerCopyPeerDirectoryContext

    Public ReadOnly Property EntryId As String
    Public ReadOnly Property Snapshot As ExchangeDirectorySnapshot
    Public ReadOnly Property Sealed As IExchangeSealedDirectory
    Public ReadOnly Property Trust As IExchangeSealedTrustStore
    Public ReadOnly Property OwnKey As ExchangeDeviceKey
    Public ReadOnly Property IsPersonalMode As Boolean
    Public ReadOnly Property PinStore As ISharePeerCopyPinStore

    Friend Sub New(entryId As String,
                   snapshot As ExchangeDirectorySnapshot,
                   sealed As IExchangeSealedDirectory,
                   trust As IExchangeSealedTrustStore,
                   ownKey As ExchangeDeviceKey,
                   isPersonalMode As Boolean,
                   Optional pinStore As ISharePeerCopyPinStore = Nothing)
        Me.EntryId = If(entryId, String.Empty)
        Me.Snapshot = snapshot
        Me.Sealed = sealed
        Me.Trust = trust
        Me.OwnKey = ownKey
        Me.IsPersonalMode = isPersonalMode
        Me.PinStore = If(pinStore, New SharePeerCopyPinStore())
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(SharePeerCopyPeerDirectoryContext)
    End Function

End Class

''' <summary>Opened peer SFTP endpoint and credentials ready for direct-only dialing. Never printed.</summary>
Friend NotInheritable Class SharePeerCopyResolvedPeer

    Public ReadOnly Property EntryId As String
    Public ReadOnly Property ResourceId As String
    Public ReadOnly Property OwnerDeviceId As String
    Public ReadOnly Property AccessInfo As ExchangeAccessInfo
    Public ReadOnly Property HostKeyFingerprint As String
    Public ReadOnly Property IsPinProtected As Boolean
    Public ReadOnly Property Pin As String
    Public ReadOnly Property DirectHosts As IReadOnlyList(Of String)
    Public ReadOnly Property Port As Integer

    Friend Sub New(entryId As String,
                   resourceId As String,
                   ownerDeviceId As String,
                   accessInfo As ExchangeAccessInfo,
                   hostKeyFingerprint As String,
                   isPinProtected As Boolean,
                   pin As String,
                   directHosts As IReadOnlyList(Of String),
                   port As Integer)
        Me.EntryId = If(entryId, String.Empty)
        Me.ResourceId = If(resourceId, String.Empty)
        Me.OwnerDeviceId = If(ownerDeviceId, String.Empty)
        Me.AccessInfo = accessInfo
        Me.HostKeyFingerprint = If(hostKeyFingerprint, String.Empty)
        Me.IsPinProtected = isPinProtected
        Me.Pin = If(pin, String.Empty)
        Me.DirectHosts = directHosts
        Me.Port = port
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(SharePeerCopyResolvedPeer)
    End Function

End Class

''' <summary>Outcome of resolving a peer <c>sftp-share</c> record without touching any tunnel.</summary>
Friend NotInheritable Class SharePeerCopyPeerResolveResult

    Public ReadOnly Property Ok As Boolean
    Public ReadOnly Property Peer As SharePeerCopyResolvedPeer
    Public ReadOnly Property Reason As String

    Private Sub New(ok As Boolean, peer As SharePeerCopyResolvedPeer, reason As String)
        Me.Ok = ok
        Me.Peer = peer
        Me.Reason = If(reason, String.Empty)
    End Sub

    Friend Shared Function Success(peer As SharePeerCopyResolvedPeer) As SharePeerCopyPeerResolveResult
        Return New SharePeerCopyPeerResolveResult(True, peer, String.Empty)
    End Function

    Friend Shared Function Fail(reason As String) As SharePeerCopyPeerResolveResult
        Return New SharePeerCopyPeerResolveResult(False, Nothing, reason)
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(SharePeerCopyPeerResolveResult)
    End Function

End Class

''' <summary>Resolves a peer <c>sftp-share</c> record from the executor's own exchange directory, enforcing
''' protection scheme, trust (DG/IT/JG/JH), sealedAccess (DI), host-key pin format, and direct-only <c>h=</c>.</summary>
Friend NotInheritable Class SharePeerCopyPeerResolver

    Private Sub New()
    End Sub

    Friend Shared Function Resolve(context As SharePeerCopyPeerDirectoryContext,
                                   resourceId As String) As SharePeerCopyPeerResolveResult
        If context Is Nothing OrElse context.Snapshot Is Nothing OrElse context.Snapshot.Resources Is Nothing Then
            Return SharePeerCopyPeerResolveResult.Fail(RemoteControlPeerCopyReasons.ResourceNotFound)
        End If
        If String.IsNullOrEmpty(resourceId) Then
            Return SharePeerCopyPeerResolveResult.Fail(RemoteControlPeerCopyReasons.ResourceNotFound)
        End If

        Dim record As ExchangeResourceRecord = context.Snapshot.Resources.FirstOrDefault(
            Function(r) r IsNot Nothing AndAlso
                        r.IsSupportedKind AndAlso
                        String.Equals(r.ResourceId, resourceId, StringComparison.Ordinal))
        If record Is Nothing Then
            Return SharePeerCopyPeerResolveResult.Fail(RemoteControlPeerCopyReasons.ResourceNotFound)
        End If

        ' Protection boundary: unknown scheme is always refused; pin-v1 uses local secret store only.
        Dim isPinProtected As Boolean = False
        Dim pin As String = String.Empty
        If record.IsProtected Then
            If Not String.Equals(record.ProtectionScheme, "pin-v1", StringComparison.Ordinal) Then
                Return SharePeerCopyPeerResolveResult.Fail(RemoteControlPeerCopyReasons.ProtectionUnsupported)
            End If
            isPinProtected = True
            pin = If(context.PinStore?.TryGetPin(context.EntryId, resourceId), String.Empty)
            If pin.Length = 0 Then
                Return SharePeerCopyPeerResolveResult.Fail(RemoteControlPeerCopyReasons.PinRequired)
            End If
        End If

        If context.Sealed Is Nothing OrElse context.OwnKey Is Nothing Then
            Return SharePeerCopyPeerResolveResult.Fail(RemoteControlRefusal.NotPermitted.Token)
        End If

        ' Trust check (items DG, IT, JG, JH) for non-grant records.
        If record.GrantId.Length = 0 Then
            Dim ownerDevice As ExchangeSealedDevice = context.Sealed.Devices().FirstOrDefault(
                Function(d) d IsNot Nothing AndAlso String.Equals(d.DeviceId, record.DeviceId, StringComparison.Ordinal))
            If ownerDevice Is Nothing OrElse ownerDevice.State <> ExchangeSealState.Ready Then
                Return SharePeerCopyPeerResolveResult.Fail(RemoteControlRefusal.NotPermitted.Token)
            End If
            If context.IsPersonalMode AndAlso Not ownerDevice.IsCircleMember AndAlso Not ownerDevice.IsRetainedPeer Then
                Return SharePeerCopyPeerResolveResult.Fail(RemoteControlRefusal.NotPermitted.Token)
            End If
        End If

        ' Open sealedAccess (context access:<resourceId>, item DI). Never accept a clear fallback.
        Dim opened As ExchangeSealedAccessResult = ExchangeSealedAccess.Resolve(record, context.Sealed, context.Trust, context.OwnKey)
        If opened Is Nothing OrElse Not opened.Opened Then
            If opened IsNot Nothing AndAlso opened.State Is Nothing Then
                Return SharePeerCopyPeerResolveResult.Fail(RemoteControlPeerCopyReasons.DirectUnreachable)
            End If
            Return SharePeerCopyPeerResolveResult.Fail(RemoteControlRefusal.NotPermitted.Token)
        End If

        Dim accessInfo As ExchangeAccessInfo = Nothing
        If Not ExchangeResourceAccess.TryRead(opened.AccessJson, record.Name, accessInfo) OrElse
           accessInfo Is Nothing OrElse accessInfo.Code Is Nothing Then
            Return SharePeerCopyPeerResolveResult.Fail(RemoteControlRefusal.NotPermitted.Token)
        End If

        Dim digest As Byte() = Nothing
        If Not SshFingerprint.TryParse(accessInfo.Code.Fingerprint, digest) Then
            Return SharePeerCopyPeerResolveResult.Fail(RemoteControlPeerCopyReasons.HostKeyMismatch)
        End If

        ' Direct-only h= filtering (item HO): empty h= or invalid port -> direct-unreachable, NEVER open a 7.5 tunnel.
        If accessInfo.Code.Port <= 0 OrElse accessInfo.Code.Port > 65535 Then
            Return SharePeerCopyPeerResolveResult.Fail(RemoteControlPeerCopyReasons.DirectUnreachable)
        End If

        Dim candidates As New List(Of FmsEndpoint)()
        If accessInfo.Code.Hosts IsNot Nothing Then
            For Each rawHost As String In accessInfo.Code.Hosts
                Dim host As String = If(rawHost, String.Empty).Trim()
                If host.Length = 0 Then Continue For
                If host.EndsWith(".tunnel.invalid", StringComparison.OrdinalIgnoreCase) Then Continue For
                candidates.Add(New FmsEndpoint With {
                    .Host = host,
                    .Port = accessInfo.Code.Port,
                    .Kind = String.Empty
                })
            Next
        End If

        If candidates.Count = 0 Then
            Return SharePeerCopyPeerResolveResult.Fail(RemoteControlPeerCopyReasons.DirectUnreachable)
        End If

        Dim sortedHosts As List(Of String) = ChannelPriorityRules.SortCandidates(candidates).
            Select(Function(ep) ep.Host).
            Distinct(StringComparer.OrdinalIgnoreCase).
            ToList()

        Return SharePeerCopyPeerResolveResult.Success(
            New SharePeerCopyResolvedPeer(context.EntryId, resourceId, record.DeviceId, accessInfo,
                                          accessInfo.Code.Fingerprint, isPinProtected, pin,
                                          sortedHosts.AsReadOnly(), accessInfo.Code.Port))
    End Function

End Class

''' <summary>Remote SFTP entry metadata used during peer-copy transfer.</summary>
Friend NotInheritable Class SharePeerCopyRemoteEntry

    Public ReadOnly Property Name As String
    Public ReadOnly Property FullPath As String
    Public ReadOnly Property IsDirectory As Boolean
    Public ReadOnly Property IsSymbolicLink As Boolean
    Public ReadOnly Property Size As Long
    Public ReadOnly Property LastWriteUtc As Nullable(Of DateTime)

    Friend Sub New(name As String,
                   fullPath As String,
                   isDirectory As Boolean,
                   isSymbolicLink As Boolean,
                   size As Long,
                   Optional lastWriteUtc As Nullable(Of DateTime) = Nothing)
        Me.Name = If(name, String.Empty)
        Me.FullPath = If(fullPath, String.Empty)
        Me.IsDirectory = isDirectory
        Me.IsSymbolicLink = isSymbolicLink
        Me.Size = size
        Me.LastWriteUtc = If(lastWriteUtc.HasValue,
                             CType(DateTime.SpecifyKind(lastWriteUtc.Value.ToUniversalTime(), DateTimeKind.Utc), Nullable(Of DateTime)),
                             Nothing)
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(SharePeerCopyRemoteEntry)
    End Function

End Class

''' <summary>Typed failure carrying a closed rule 38 peer-copy reason token (never exception text).</summary>
Friend NotInheritable Class SharePeerCopyTransferException
    Inherits Exception

    Public ReadOnly Property Reason As String
    Public ReadOnly Property IsConnectionLimit As Boolean

    Friend Sub New(reason As String, Optional isConnectionLimit As Boolean = False)
        MyBase.New(reason)
        Me.Reason = If(reason, RemoteControlPeerCopyReasons.CopyFailed)
        Me.IsConnectionLimit = isConnectionLimit
    End Sub

End Class

''' <summary>Abstracted direct SFTP session used by the peer-copy engine and unit tests.</summary>
Friend Interface ISharePeerCopySftpSession
    Inherits IDisposable

    ReadOnly Property RemoteRoot As String
    Function StatAsync(remotePath As String, ct As CancellationToken) As Task(Of SharePeerCopyRemoteEntry)
    Function ListDirectoryAsync(remotePath As String, ct As CancellationToken) As Task(Of IReadOnlyList(Of SharePeerCopyRemoteEntry))
    Function DownloadToStreamAsync(remotePath As String,
                                   destination As Stream,
                                   progress As Action(Of Long),
                                   ct As CancellationToken) As Task(Of Long)
    Function ExistsAsync(remotePath As String, ct As CancellationToken) As Task(Of Boolean)
    Function CreateDirectoryAsync(remotePath As String, ct As CancellationToken) As Task
    Function UploadFromStreamAsync(remotePath As String,
                                   source As Stream,
                                   progress As Action(Of Long),
                                   ct As CancellationToken) As Task(Of Long)
    Function TrySetLastWriteTimeUtcAsync(remotePath As String, lastWriteUtc As DateTime, ct As CancellationToken) As Task(Of Boolean)
    Function RenameAsync(oldPath As String, newPath As String, ct As CancellationToken) As Task
    Function DeletePartFileAsync(partPath As String, ct As CancellationToken) As Task
    Function TryCreateDirectoryExclusiveAsync(remotePath As String, ct As CancellationToken) As Task(Of Boolean)
    Function RemoveDirectoryAsync(remotePath As String, ct As CancellationToken) As Task
    Sub AbortTransport()

End Interface

''' <summary>A session that can continue a broken transfer at a byte offset inside one job. A session without it,
''' or a peer that refuses the offset, makes the engine start the file again from zero.</summary>
Friend Interface ISharePeerCopyResumableSftpSession
    Inherits ISharePeerCopySftpSession

    ''' <summary>Appends the remote file from <paramref name="offset"/> at the destination's current position;
    ''' returns the bytes appended.</summary>
    Function DownloadFromOffsetAsync(remotePath As String,
                                     destination As Stream,
                                     offset As Long,
                                     progress As Action(Of Long),
                                     ct As CancellationToken) As Task(Of Long)

    ''' <summary>Writes <paramref name="source"/> from <paramref name="offset"/> into the existing remote file at the
    ''' same offset; returns the bytes written. Throws when the peer cannot keep the first <c>offset</c> bytes.</summary>
    Function UploadFromOffsetAsync(remotePath As String,
                                   source As Stream,
                                   offset As Long,
                                   progress As Action(Of Long),
                                   ct As CancellationToken) As Task(Of Long)

End Interface

''' <summary>Outcome of dialing a peer's direct SFTP endpoint(s).</summary>
Friend NotInheritable Class SharePeerCopyDialResult

    Public ReadOnly Property Ok As Boolean
    Public ReadOnly Property Session As ISharePeerCopySftpSession
    Public ReadOnly Property Reason As String
    Public ReadOnly Property IsConnectionLimit As Boolean

    Private Sub New(ok As Boolean, session As ISharePeerCopySftpSession, reason As String, isConnectionLimit As Boolean)
        Me.Ok = ok
        Me.Session = session
        Me.Reason = If(reason, String.Empty)
        Me.IsConnectionLimit = isConnectionLimit
    End Sub

    Friend Shared Function Success(session As ISharePeerCopySftpSession) As SharePeerCopyDialResult
        Return New SharePeerCopyDialResult(True, session, String.Empty, False)
    End Function

    Friend Shared Function Fail(reason As String, Optional isConnectionLimit As Boolean = False) As SharePeerCopyDialResult
        Return New SharePeerCopyDialResult(False, Nothing, reason, isConnectionLimit)
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(SharePeerCopyDialResult)
    End Function

End Class

''' <summary>Direct-only peer SFTP dialer seam.</summary>
Friend Interface ISharePeerCopySftpDialer
    Function DialDirectAsync(peer As SharePeerCopyResolvedPeer,
                             timeout As TimeSpan,
                             pinStore As ISharePeerCopyPinStore,
                             ct As CancellationToken) As Task(Of SharePeerCopyDialResult)
End Interface

''' <summary>Direct-only SSH.NET dialer enforcing strict host-key verification against <c>peer.HostKeyFingerprint</c>,
''' <c>pin-v1</c> keyboard-interactive auth, and immediate session disposal before moving to the next endpoint.</summary>
Friend NotInheritable Class SharePeerCopySshNetDialer
    Implements ISharePeerCopySftpDialer

    Private Const OperationTimeoutSeconds As Integer = 30
    Private Const KeepAliveSeconds As Integer = 30

    Public Async Function DialDirectAsync(peer As SharePeerCopyResolvedPeer,
                                          timeout As TimeSpan,
                                          pinStore As ISharePeerCopyPinStore,
                                          ct As CancellationToken) As Task(Of SharePeerCopyDialResult) Implements ISharePeerCopySftpDialer.DialDirectAsync
        If peer Is Nothing OrElse peer.DirectHosts Is Nothing OrElse peer.DirectHosts.Count = 0 Then
            Return SharePeerCopyDialResult.Fail(RemoteControlPeerCopyReasons.DirectUnreachable)
        End If
        Dim digest As Byte() = Nothing
        If Not SshFingerprint.TryParse(peer.HostKeyFingerprint, digest) Then
            Return SharePeerCopyDialResult.Fail(RemoteControlPeerCopyReasons.HostKeyMismatch)
        End If
        If peer.IsPinProtected AndAlso peer.Pin.Length = 0 Then
            Return SharePeerCopyDialResult.Fail(RemoteControlPeerCopyReasons.PinRequired)
        End If

        Dim deadline As DateTimeOffset = DateTimeOffset.UtcNow.Add(timeout)
        Dim lastReason As String = RemoteControlPeerCopyReasons.DirectUnreachable
        Dim sawConnectionLimit As Boolean = False

        For Each host As String In peer.DirectHosts
            ct.ThrowIfCancellationRequested()
            Dim remaining As TimeSpan = deadline - DateTimeOffset.UtcNow
            If remaining <= TimeSpan.Zero Then Exit For

            Dim hostKeyMismatch As Boolean = False
            Dim pinPromptRejected As Boolean = False
            Dim client As SftpClient = Nothing
            Try
                Dim pinChallengeAnswered As Boolean = False
                Dim authMethod As AuthenticationMethod
                If peer.IsPinProtected Then
                    Dim interactive As New KeyboardInteractiveAuthenticationMethod(peer.AccessInfo.Code.Username)
                    Dim rootSegment As String = peer.AccessInfo.Root.Trim("/"c).Split("/"c)(0)
                    AddHandler interactive.AuthenticationPrompt,
                        Sub(sender As Object, args As AuthenticationPromptEventArgs)
                            If args.Prompts.Count <> 3 Then
                                pinPromptRejected = True
                                Throw New SshAuthenticationException("locked")
                            End If
                            Dim expected As String() = {"Resource", "Password", "PIN"}
                            Dim answers As String() = {rootSegment, If(peer.AccessInfo.Code.Password, String.Empty), peer.Pin}
                            For i As Integer = 0 To 2
                                If Not String.Equals(args.Prompts(i).Request, expected(i), StringComparison.Ordinal) OrElse args.Prompts(i).IsEchoed Then
                                    pinPromptRejected = True
                                    Throw New SshAuthenticationException("locked")
                                End If
                                args.Prompts(i).Response = answers(i)
                            Next
                            pinChallengeAnswered = True
                        End Sub
                    authMethod = interactive
                Else
                    authMethod = New PasswordAuthenticationMethod(peer.AccessInfo.Code.Username, If(peer.AccessInfo.Code.Password, String.Empty))
                End If

                Dim connInfo As New ConnectionInfo(host, peer.Port, peer.AccessInfo.Code.Username, authMethod) With {
                    .Timeout = remaining
                }
                client = New SftpClient(connInfo) With {
                    .KeepAliveInterval = TimeSpan.FromSeconds(KeepAliveSeconds),
                    .OperationTimeout = TimeSpan.FromSeconds(OperationTimeoutSeconds),
                    .BufferSize = SharePeerCopySshNetSession.TransferBufferSizeBytes
                }
                Dim handler As EventHandler(Of HostKeyEventArgs) =
                    Sub(sender As Object, e As HostKeyEventArgs)
                        Dim matched As Boolean = e.HostKey IsNot Nothing AndAlso
                                                 SshFingerprint.MatchesHostKey(peer.HostKeyFingerprint, e.HostKey)
                        If Not matched Then hostKeyMismatch = True
                        e.CanTrust = matched
                    End Sub
                AddHandler client.HostKeyReceived, handler

                Using attemptCts As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
                    attemptCts.CancelAfter(remaining)
                    Await client.ConnectAsync(attemptCts.Token).ConfigureAwait(False)
                End Using

                If hostKeyMismatch Then
                    SafeDisposeClient(client)
                    client = Nothing
                    Return SharePeerCopyDialResult.Fail(RemoteControlPeerCopyReasons.HostKeyMismatch)
                End If
                If peer.IsPinProtected AndAlso Not pinChallengeAnswered Then
                    SafeDisposeClient(client)
                    client = Nothing
                    pinStore?.ForgetPin(peer.EntryId, peer.ResourceId)
                    Return SharePeerCopyDialResult.Fail(RemoteControlPeerCopyReasons.PinRequired)
                End If
                If Not client.IsConnected Then
                    SafeDisposeClient(client)
                    client = Nothing
                    lastReason = RemoteControlPeerCopyReasons.DirectUnreachable
                    Continue For
                End If

                Dim connected As SftpClient = client
                client = Nothing
                Return SharePeerCopyDialResult.Success(New SharePeerCopySshNetSession(connected, peer.AccessInfo.Root))
            Catch ex As OperationCanceledException
                SafeDisposeClient(client)
                client = Nothing
                If pinPromptRejected Then
                    pinStore?.ForgetPin(peer.EntryId, peer.ResourceId)
                    Return SharePeerCopyDialResult.Fail(RemoteControlPeerCopyReasons.PinRequired)
                End If
                If ct.IsCancellationRequested Then Throw
                lastReason = RemoteControlPeerCopyReasons.DirectUnreachable
            Catch ex As SshAuthenticationException
                SafeDisposeClient(client)
                client = Nothing
                If hostKeyMismatch Then
                    Return SharePeerCopyDialResult.Fail(RemoteControlPeerCopyReasons.HostKeyMismatch)
                End If
                If peer.IsPinProtected OrElse pinPromptRejected Then
                    pinStore?.ForgetPin(peer.EntryId, peer.ResourceId)
                    Return SharePeerCopyDialResult.Fail(RemoteControlPeerCopyReasons.PinRequired)
                End If
                Return SharePeerCopyDialResult.Fail(RemoteControlRefusal.NotPermitted.Token)
            Catch ex As Exception When TypeOf ex Is SocketException OrElse
                                       TypeOf ex Is SshConnectionException OrElse
                                       TypeOf ex Is SshOperationTimeoutException OrElse
                                       TypeOf ex Is TimeoutException OrElse
                                       TypeOf ex Is EndOfStreamException OrElse
                                       TypeOf ex Is SshException OrElse
                                       TypeOf ex Is IOException
                SafeDisposeClient(client)
                client = Nothing
                If hostKeyMismatch Then
                    ' Host-key mismatch is terminal across all endpoints (never auto-accepted, never retried).
                    Return SharePeerCopyDialResult.Fail(RemoteControlPeerCopyReasons.HostKeyMismatch)
                End If
                If pinPromptRejected Then
                    pinStore?.ForgetPin(peer.EntryId, peer.ResourceId)
                    Return SharePeerCopyDialResult.Fail(RemoteControlPeerCopyReasons.PinRequired)
                End If
                If LooksLikeConnectionLimit(ex) Then sawConnectionLimit = True
                lastReason = RemoteControlPeerCopyReasons.DirectUnreachable
            End Try
        Next

        Return SharePeerCopyDialResult.Fail(lastReason, isConnectionLimit:=sawConnectionLimit)
    End Function

    Friend Shared Function LooksLikeConnectionLimit(ex As Exception) As Boolean
        If ex Is Nothing Then Return False
        Dim connEx As SshConnectionException = TryCast(ex, SshConnectionException)
        If connEx IsNot Nothing Then
            If connEx.DisconnectReason = DisconnectReason.TooManyConnections OrElse
               connEx.DisconnectReason = DisconnectReason.ConnectionLost Then
                Return True
            End If
        End If
        If TypeOf ex Is EndOfStreamException Then Return True
        Dim sockEx As SocketException = TryCast(ex, SocketException)
        If sockEx IsNot Nothing AndAlso
           (sockEx.SocketErrorCode = SocketError.ConnectionReset OrElse sockEx.SocketErrorCode = SocketError.ConnectionAborted) Then
            Return True
        End If
        Dim msg As String = If(ex.Message, String.Empty)
        Return msg.IndexOf("does not contain SSH protocol identification", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
               msg.IndexOf("connection was closed", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
               msg.IndexOf("established connection was aborted", StringComparison.OrdinalIgnoreCase) >= 0
    End Function

    Private Shared Sub SafeDisposeClient(client As SftpClient)
        If client Is Nothing Then Return
        Try
            If client.IsConnected Then client.Disconnect()
        Catch ex As Exception
        End Try
        Try
            client.Dispose()
        Catch ex As Exception
        End Try
    End Sub

End Class

''' <summary>Thread-safe adapter translating cumulative SSH.NET transfer progress reports into positive deltas.
''' Swallows callback exceptions so a failing sink never escapes onto SSH.NET thread-pool threads.</summary>
Friend NotInheritable Class SharePeerCopyProgressDeltaAdapter
    Implements IProgress(Of DownloadFileProgressReport)
    Implements IProgress(Of UploadFileProgressReport)

    Private ReadOnly _onDelta As Action(Of Long)
    Private ReadOnly _gate As New Object()
    Private _reportedTotal As Long

    Friend Sub New(onDelta As Action(Of Long))
        _onDelta = onDelta
    End Sub

    Friend ReadOnly Property ReportedTotal As Long
        Get
            SyncLock _gate
                Return _reportedTotal
            End SyncLock
        End Get
    End Property

    Public Sub ReportDownload(value As DownloadFileProgressReport) Implements IProgress(Of DownloadFileProgressReport).Report
        ReportCumulative(ToClampedInt64(value.TotalBytesDownloaded))
    End Sub

    Public Sub ReportUpload(value As UploadFileProgressReport) Implements IProgress(Of UploadFileProgressReport).Report
        ReportCumulative(ToClampedInt64(value.TotalBytesUploaded))
    End Sub

    Friend Sub ReportCumulative(cumulativeBytes As Long)
        Dim delta As Long = 0
        SyncLock _gate
            If cumulativeBytes <= _reportedTotal Then Return
            delta = cumulativeBytes - _reportedTotal
            _reportedTotal = cumulativeBytes
        End SyncLock
        If delta > 0 AndAlso _onDelta IsNot Nothing Then
            Try
                _onDelta.Invoke(delta)
            Catch ex As Exception
                ' Progress callback errors must not escape onto library pool threads.
            End Try
        End If
    End Sub

    Friend Sub ReconcileFinalTotal(exactTotalBytes As Long)
        ReportCumulative(exactTotalBytes)
    End Sub

    Private Shared Function ToClampedInt64(value As ULong) As Long
        If value >= CULng(Long.MaxValue) Then Return Long.MaxValue
        Return CLng(value)
    End Function

End Class

''' <summary>Non-owning stream wrapper counting exact bytes read and written across all .NET 10 overloads.</summary>
Friend NotInheritable Class SharePeerCopyCountingStream
    Inherits Stream

    Private ReadOnly _inner As Stream
    Private _bytesRead As Long
    Private _bytesWritten As Long

    Friend Sub New(inner As Stream)
        If inner Is Nothing Then Throw New ArgumentNullException(NameOf(inner))
        _inner = inner
    End Sub

    Friend ReadOnly Property BytesRead As Long
        Get
            Return Interlocked.Read(_bytesRead)
        End Get
    End Property

    Friend ReadOnly Property BytesWritten As Long
        Get
            Return Interlocked.Read(_bytesWritten)
        End Get
    End Property

    Public Overrides ReadOnly Property CanRead As Boolean
        Get
            Return _inner.CanRead
        End Get
    End Property

    Public Overrides ReadOnly Property CanSeek As Boolean
        Get
            Return _inner.CanSeek
        End Get
    End Property

    Public Overrides ReadOnly Property CanWrite As Boolean
        Get
            Return _inner.CanWrite
        End Get
    End Property

    Public Overrides ReadOnly Property Length As Long
        Get
            Return _inner.Length
        End Get
    End Property

    Public Overrides Property Position As Long
        Get
            Return _inner.Position
        End Get
        Set(value As Long)
            _inner.Position = value
        End Set
    End Property

    Public Overrides Sub Flush()
        _inner.Flush()
    End Sub

    Public Overrides Function FlushAsync(cancellationToken As CancellationToken) As Task
        Return _inner.FlushAsync(cancellationToken)
    End Function

    Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
        Dim readCount As Integer = _inner.Read(buffer, offset, count)
        If readCount > 0 Then Interlocked.Add(_bytesRead, readCount)
        Return readCount
    End Function

    Public Overrides Async Function ReadAsync(buffer As Byte(), offset As Integer, count As Integer, cancellationToken As CancellationToken) As Task(Of Integer)
        Dim readCount As Integer = Await _inner.ReadAsync(buffer, offset, count, cancellationToken).ConfigureAwait(False)
        If readCount > 0 Then Interlocked.Add(_bytesRead, readCount)
        Return readCount
    End Function

    Public Overrides Function ReadAsync(buffer As Memory(Of Byte), Optional cancellationToken As CancellationToken = Nothing) As ValueTask(Of Integer)
        Return New ValueTask(Of Integer)(ReadMemoryAsync(buffer, cancellationToken))
    End Function

    Private Async Function ReadMemoryAsync(buffer As Memory(Of Byte), cancellationToken As CancellationToken) As Task(Of Integer)
        Dim readCount As Integer = Await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(False)
        If readCount > 0 Then Interlocked.Add(_bytesRead, readCount)
        Return readCount
    End Function

    Public Overrides Function ReadByte() As Integer
        Dim value As Integer = _inner.ReadByte()
        If value >= 0 Then Interlocked.Increment(_bytesRead)
        Return value
    End Function

    Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
        Return _inner.Seek(offset, origin)
    End Function

    Public Overrides Sub SetLength(value As Long)
        _inner.SetLength(value)
    End Sub

    Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
        _inner.Write(buffer, offset, count)
        If count > 0 Then Interlocked.Add(_bytesWritten, count)
    End Sub

    Public Overrides Async Function WriteAsync(buffer As Byte(), offset As Integer, count As Integer, cancellationToken As CancellationToken) As Task
        Await _inner.WriteAsync(buffer, offset, count, cancellationToken).ConfigureAwait(False)
        If count > 0 Then Interlocked.Add(_bytesWritten, count)
    End Function

    Public Overrides Function WriteAsync(buffer As ReadOnlyMemory(Of Byte), Optional cancellationToken As CancellationToken = Nothing) As ValueTask
        Return New ValueTask(WriteMemoryAsync(buffer, cancellationToken))
    End Function

    Private Async Function WriteMemoryAsync(buffer As ReadOnlyMemory(Of Byte), cancellationToken As CancellationToken) As Task
        Await _inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(False)
        If buffer.Length > 0 Then Interlocked.Add(_bytesWritten, buffer.Length)
    End Function

    Public Overrides Sub WriteByte(value As Byte)
        _inner.WriteByte(value)
        Interlocked.Increment(_bytesWritten)
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        ' Non-owning wrapper: caller owns the wrapped stream lifecycle.
        MyBase.Dispose(disposing)
    End Sub

End Class

''' <summary>SSH.NET session wrapper exposing only the direct peer-copy operations.</summary>
Friend NotInheritable Class SharePeerCopySshNetSession
    Implements ISharePeerCopyResumableSftpSession

    Friend Const TransferBufferSizeBytes As UInteger = 262144UI

    Private ReadOnly _client As SftpClient
    Private ReadOnly _remoteRoot As String
    Private _disposed As Integer

    Friend Sub New(client As SftpClient, remoteRoot As String)
        _client = client
        If _client IsNot Nothing Then _client.BufferSize = TransferBufferSizeBytes
        _remoteRoot = If(String.IsNullOrEmpty(remoteRoot), "/", remoteRoot)
    End Sub

    Public ReadOnly Property RemoteRoot As String Implements ISharePeerCopySftpSession.RemoteRoot
        Get
            Return _remoteRoot
        End Get
    End Property

    Friend Shared ReadOnly MinSftpUtc As New DateTime(1970, 1, 1, 0, 0, 1, DateTimeKind.Utc)
    Friend Shared ReadOnly MaxSftpUtc As New DateTime(2105, 12, 31, 23, 59, 59, DateTimeKind.Utc)
    Friend Const DateToleranceSeconds As Double = 2.0

    Friend Shared Function IsValidSftpTimestamp(utc As DateTime) As Boolean
        Dim normalized As DateTime = NormalizeUtc(utc)
        Return normalized >= MinSftpUtc AndAlso normalized <= MaxSftpUtc
    End Function

    Friend Shared Function TimestampsMatch(expectedUtc As DateTime, actualUtc As Nullable(Of DateTime)) As Boolean
        If Not actualUtc.HasValue Then Return False
        Dim expected As DateTime = NormalizeUtc(expectedUtc)
        Dim actual As DateTime = NormalizeUtc(actualUtc.Value)
        Return Math.Abs((actual - expected).TotalSeconds) <= DateToleranceSeconds
    End Function

    Private Shared Function NormalizeUtc(value As DateTime) As DateTime
        If value.Kind = DateTimeKind.Utc Then Return value
        If value.Kind = DateTimeKind.Local Then Return value.ToUniversalTime()
        Return DateTime.SpecifyKind(value, DateTimeKind.Utc)
    End Function

    Friend Shared Function ReadRemoteLastWriteUtc(file As ISftpFile) As Nullable(Of DateTime)
        If file Is Nothing OrElse file.Attributes Is Nothing Then Return Nothing
        Dim utc As DateTime = DateTime.SpecifyKind(file.Attributes.LastWriteTimeUtc, DateTimeKind.Utc)
        If Not IsValidSftpTimestamp(utc) Then Return Nothing
        Return utc
    End Function

    Public Function StatAsync(remotePath As String, ct As CancellationToken) As Task(Of SharePeerCopyRemoteEntry) Implements ISharePeerCopySftpSession.StatAsync
        Return Task.Run(
            Function()
                ct.ThrowIfCancellationRequested()
                Try
                    Dim file As ISftpFile = _client.Get(remotePath)
                    If file Is Nothing Then Return Nothing
                    Return New SharePeerCopyRemoteEntry(file.Name, file.FullName, file.IsDirectory, file.IsSymbolicLink,
                                                        If(file.IsDirectory, 0L, file.Attributes.Size),
                                                        ReadRemoteLastWriteUtc(file))
                Catch ex As SftpPathNotFoundException
                    Return Nothing
                Catch ex As Exception
                    Throw ClassifySshException(ex, isWriteToDestination:=False, isConnected:=IsClientConnected())
                End Try
            End Function, ct)
    End Function

    Public Function ListDirectoryAsync(remotePath As String, ct As CancellationToken) As Task(Of IReadOnlyList(Of SharePeerCopyRemoteEntry)) Implements ISharePeerCopySftpSession.ListDirectoryAsync
        Return Task.Run(
            Function() As IReadOnlyList(Of SharePeerCopyRemoteEntry)
                ct.ThrowIfCancellationRequested()
                Try
                    Dim list As New List(Of SharePeerCopyRemoteEntry)()
                    For Each f As ISftpFile In _client.ListDirectory(remotePath)
                        ct.ThrowIfCancellationRequested()
                        If f.Name = "." OrElse f.Name = ".." Then Continue For
                        list.Add(New SharePeerCopyRemoteEntry(f.Name, f.FullName, f.IsDirectory, f.IsSymbolicLink,
                                                              If(f.IsDirectory, 0L, f.Attributes.Size),
                                                              ReadRemoteLastWriteUtc(f)))
                    Next
                    Return list.AsReadOnly()
                Catch ex As Exception
                    Throw ClassifySshException(ex, isWriteToDestination:=False, isConnected:=IsClientConnected())
                End Try
            End Function, ct)
    End Function

    Public Async Function DownloadToStreamAsync(remotePath As String,
                                                destination As Stream,
                                                progress As Action(Of Long),
                                                ct As CancellationToken) As Task(Of Long) Implements ISharePeerCopySftpSession.DownloadToStreamAsync
        If destination Is Nothing Then Throw New ArgumentNullException(NameOf(destination))
        ct.ThrowIfCancellationRequested()
        Dim adapter As New SharePeerCopyProgressDeltaAdapter(progress)
        Using counting As New SharePeerCopyCountingStream(destination)
            Try
                Await _client.DownloadFileAsync(remotePath, counting, adapter, ct).ConfigureAwait(False)
                Dim total As Long = counting.BytesWritten
                adapter.ReconcileFinalTotal(total)
                Return total
            Catch ex As OperationCanceledException
                Throw
            Catch ex As Exception When ct.IsCancellationRequested
                Throw New OperationCanceledException(ct)
            Catch ex As Exception
                Throw ClassifySshException(ex, isWriteToDestination:=False, isConnected:=IsClientConnected())
            End Try
        End Using
    End Function

    Public Function ExistsAsync(remotePath As String, ct As CancellationToken) As Task(Of Boolean) Implements ISharePeerCopySftpSession.ExistsAsync
        Return Task.Run(
            Function()
                ct.ThrowIfCancellationRequested()
                Try
                    Return _client.Exists(remotePath)
                Catch ex As Exception
                    Throw ClassifySshException(ex, isWriteToDestination:=False, isConnected:=IsClientConnected())
                End Try
            End Function, ct)
    End Function

    Public Function CreateDirectoryAsync(remotePath As String, ct As CancellationToken) As Task Implements ISharePeerCopySftpSession.CreateDirectoryAsync
        Return Task.Run(
            Sub()
                ct.ThrowIfCancellationRequested()
                Try
                    If Not _client.Exists(remotePath) Then _client.CreateDirectory(remotePath)
                Catch ex As Exception
                    Throw ClassifySshException(ex, isWriteToDestination:=True, isConnected:=IsClientConnected())
                End Try
            End Sub, ct)
    End Function

    Public Function TryCreateDirectoryExclusiveAsync(remotePath As String, ct As CancellationToken) As Task(Of Boolean) Implements ISharePeerCopySftpSession.TryCreateDirectoryExclusiveAsync
        Return Task.Run(
            Function()
                ct.ThrowIfCancellationRequested()
                Try
                    _client.CreateDirectory(remotePath)
                    Return True
                Catch ex As SftpException
                    If IsClientConnected() Then
                        Try
                            If _client.Exists(remotePath) Then Return False
                        Catch
                        End Try
                    End If
                    Throw ClassifySshException(ex, isWriteToDestination:=True, isConnected:=IsClientConnected())
                Catch ex As Exception
                    Throw ClassifySshException(ex, isWriteToDestination:=True, isConnected:=IsClientConnected())
                End Try
            End Function, ct)
    End Function

    Public Function RemoveDirectoryAsync(remotePath As String, ct As CancellationToken) As Task Implements ISharePeerCopySftpSession.RemoveDirectoryAsync
        Return Task.Run(
            Sub()
                Try
                    _client.DeleteDirectory(remotePath)
                Catch ex As SftpPathNotFoundException
                Catch ex As SftpException
                Catch ex As Exception
                End Try
            End Sub)
    End Function

    Public Async Function UploadFromStreamAsync(remotePath As String,
                                                source As Stream,
                                                progress As Action(Of Long),
                                                ct As CancellationToken) As Task(Of Long) Implements ISharePeerCopySftpSession.UploadFromStreamAsync
        If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
        ct.ThrowIfCancellationRequested()
        Dim adapter As New SharePeerCopyProgressDeltaAdapter(progress)
        Using counting As New SharePeerCopyCountingStream(source)
            Try
                Await _client.UploadFileAsync(counting, remotePath, False, adapter, ct).ConfigureAwait(False)
                Dim total As Long = counting.BytesRead
                adapter.ReconcileFinalTotal(total)
                Return total
            Catch ex As OperationCanceledException
                Throw
            Catch ex As Exception When ct.IsCancellationRequested
                Throw New OperationCanceledException(ct)
            Catch ex As Exception
                Throw ClassifySshException(ex, isWriteToDestination:=True, isConnected:=IsClientConnected())
            End Try
        End Using
    End Function

    Public Async Function DownloadFromOffsetAsync(remotePath As String,
                                                  destination As Stream,
                                                  offset As Long,
                                                  progress As Action(Of Long),
                                                  ct As CancellationToken) As Task(Of Long) Implements ISharePeerCopyResumableSftpSession.DownloadFromOffsetAsync
        If destination Is Nothing Then Throw New ArgumentNullException(NameOf(destination))
        ct.ThrowIfCancellationRequested()
        Try
            Dim total As Long = 0
            Using remote As SftpFileStream = Await _client.OpenAsync(remotePath, FileMode.Open, FileAccess.Read, ct).ConfigureAwait(False)
                remote.Seek(offset, SeekOrigin.Begin)
                Dim buffer(CInt(TransferBufferSizeBytes) - 1) As Byte
                While True
                    Dim read As Integer = Await remote.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(False)
                    If read <= 0 Then Exit While
                    Await destination.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(False)
                    total += read
                    progress?.Invoke(read)
                End While
            End Using
            Return total
        Catch ex As OperationCanceledException
            Throw
        Catch ex As Exception When ct.IsCancellationRequested
            Throw New OperationCanceledException(ct)
        Catch ex As Exception
            Throw ClassifySshException(ex, isWriteToDestination:=False, isConnected:=IsClientConnected())
        End Try
    End Function

    Public Async Function UploadFromOffsetAsync(remotePath As String,
                                                source As Stream,
                                                offset As Long,
                                                progress As Action(Of Long),
                                                ct As CancellationToken) As Task(Of Long) Implements ISharePeerCopyResumableSftpSession.UploadFromOffsetAsync
        If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
        ct.ThrowIfCancellationRequested()
        Try
            Dim total As Long = 0
            ' FileMode.Open asks for neither create nor truncate.
            Using remote As SftpFileStream = Await _client.OpenAsync(remotePath, FileMode.Open, FileAccess.Write, ct).ConfigureAwait(False)
                ' A server may truncate on every open for writing (the Windows share worker does). Writing at the
                ' offset would then leave zeros before it in a file of the right size.
                If _client.Get(remotePath).Attributes.Size < offset Then
                    Throw New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.CopyFailed)
                End If
                remote.Seek(offset, SeekOrigin.Begin)
                source.Seek(offset, SeekOrigin.Begin)
                Dim buffer(CInt(TransferBufferSizeBytes) - 1) As Byte
                While True
                    Dim read As Integer = Await source.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(False)
                    If read <= 0 Then Exit While
                    Await remote.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(False)
                    ' Flushed before it is counted: the count is the offset a later attempt continues from.
                    Await remote.FlushAsync(ct).ConfigureAwait(False)
                    total += read
                    progress?.Invoke(read)
                End While
            End Using
            Return total
        Catch ex As OperationCanceledException
            Throw
        Catch ex As Exception When ct.IsCancellationRequested
            Throw New OperationCanceledException(ct)
        Catch ex As Exception
            Throw ClassifySshException(ex, isWriteToDestination:=True, isConnected:=IsClientConnected())
        End Try
    End Function

    Public Function TrySetLastWriteTimeUtcAsync(remotePath As String, lastWriteUtc As DateTime, ct As CancellationToken) As Task(Of Boolean) Implements ISharePeerCopySftpSession.TrySetLastWriteTimeUtcAsync
        Return Task.Run(
            Function()
                ct.ThrowIfCancellationRequested()
                Dim utc As DateTime = NormalizeUtc(lastWriteUtc)
                If Not IsValidSftpTimestamp(utc) Then Return False
                Try
                    _client.SetLastWriteTimeUtc(remotePath, utc)
                    Return True
                Catch ex As OperationCanceledException
                    Throw
                Catch ex As Exception
                    Return False
                End Try
            End Function, ct)
    End Function

    Public Function RenameAsync(oldPath As String, newPath As String, ct As CancellationToken) As Task Implements ISharePeerCopySftpSession.RenameAsync
        Return Task.Run(
            Sub()
                ct.ThrowIfCancellationRequested()
                Try
                    _client.RenameFile(oldPath, newPath)
                Catch ex As Exception
                    Throw ClassifySshException(ex, isWriteToDestination:=True, isConnected:=IsClientConnected())
                End Try
            End Sub, ct)
    End Function

    Public Function DeletePartFileAsync(partPath As String, ct As CancellationToken) As Task Implements ISharePeerCopySftpSession.DeletePartFileAsync
        Return Task.Run(
            Sub()
                Try
                    If _client.Exists(partPath) Then _client.DeleteFile(partPath)
                Catch ex As Exception
                End Try
            End Sub)
    End Function

    Public Sub AbortTransport() Implements ISharePeerCopySftpSession.AbortTransport
        Dispose()
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
        Try
            If _client.IsConnected Then _client.Disconnect()
        Catch ex As Exception
        End Try
        Try
            _client.Dispose()
        Catch ex As Exception
        End Try
    End Sub

    Private Function IsClientConnected() As Boolean
        Try
            Return _client.IsConnected
        Catch
            Return False
        End Try
    End Function

    ''' <summary>Classifies SSH.NET exceptions into rule 38 reason tokens (SHARE-SESSION rule 7).
    ''' <c>SftpException</c> inherits from <c>SshException</c>, so it is checked BEFORE <c>SshException</c>.</summary>
    Friend Shared Function ClassifySshException(ex As Exception,
                                                isWriteToDestination As Boolean,
                                                Optional isConnected As Boolean = True) As SharePeerCopyTransferException
        If TypeOf ex Is SharePeerCopyTransferException Then Return DirectCast(ex, SharePeerCopyTransferException)
        If TypeOf ex Is SftpPathNotFoundException Then
            Return New SharePeerCopyTransferException(
                If(isWriteToDestination, RemoteControlPeerCopyReasons.DestinationDenied, RemoteControlPeerCopyReasons.SourceNotFound))
        End If
        If TypeOf ex Is SftpPermissionDeniedException Then
            Return New SharePeerCopyTransferException(
                If(isWriteToDestination, RemoteControlPeerCopyReasons.DestinationDenied, RemoteControlPeerCopyReasons.SourceDenied))
        End If
        If TypeOf ex Is SshAuthenticationException Then
            Return New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.PinRequired)
        End If
        If TypeOf ex Is SftpException Then
            If Not isConnected Then
                Return New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.PeerDisconnected)
            End If
            If isWriteToDestination AndAlso LooksLikeDiskFullMessage(ex.Message) Then
                Return New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.DiskFull)
            End If
            Return New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.CopyFailed)
        End If
        If TypeOf ex Is SocketException OrElse
           TypeOf ex Is SshConnectionException OrElse
           TypeOf ex Is SshOperationTimeoutException OrElse
           TypeOf ex Is TimeoutException OrElse
           TypeOf ex Is EndOfStreamException OrElse
           TypeOf ex Is SshException Then
            Return New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.PeerDisconnected)
        End If
        Return New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.CopyFailed)
    End Function

    Private Shared Function LooksLikeDiskFullMessage(message As String) As Boolean
        If String.IsNullOrEmpty(message) Then Return False
        Return message.IndexOf("no space", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
               message.IndexOf("disk full", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
               message.IndexOf("not enough space", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
               message.IndexOf("quota", StringComparison.OrdinalIgnoreCase) >= 0
    End Function

End Class

''' <summary>Bounded per-job direct SFTP session pool enforcing SHARE-SESSION 1.4 rules 6-10:
''' bounded worker lanes, graceful downgrade on connection-limit refusal, releasing the old slot
''' before opening a new one on reconnect, and releasing ALL sessions on finish, error, or cancel.</summary>
Friend NotInheritable Class SharePeerCopySessionPool
    Implements IDisposable

    Private Shared ReadOnly DefaultReconnectBackoffMs As Integer() = {0, 250, 1000}

    Private ReadOnly _peer As SharePeerCopyResolvedPeer
    Private ReadOnly _dialer As ISharePeerCopySftpDialer
    Private ReadOnly _pinStore As ISharePeerCopyPinStore
    Private ReadOnly _connectTimeout As TimeSpan
    Private ReadOnly _maxReconnectAttempts As Integer
    Private ReadOnly _reconnectBackoffMs As Integer()
    Private ReadOnly _gate As New Object()
    Private ReadOnly _tracked As New List(Of ISharePeerCopySftpSession)()
    Private _maxLanes As Integer
    Private _disposed As Boolean

    Friend Sub New(peer As SharePeerCopyResolvedPeer,
                   dialer As ISharePeerCopySftpDialer,
                   pinStore As ISharePeerCopyPinStore,
                   connectTimeout As TimeSpan,
                   initialSession As ISharePeerCopySftpSession,
                   Optional maxLanes As Integer = 2,
                   Optional maxReconnectAttempts As Integer = 2,
                   Optional reconnectBackoffMs As Integer() = Nothing)
        _peer = peer
        _dialer = dialer
        _pinStore = pinStore
        _connectTimeout = connectTimeout
        _maxLanes = Math.Max(1, maxLanes)
        _maxReconnectAttempts = Math.Max(0, maxReconnectAttempts)
        _reconnectBackoffMs = If(reconnectBackoffMs IsNot Nothing AndAlso reconnectBackoffMs.Length > 0, reconnectBackoffMs, DefaultReconnectBackoffMs)
        If initialSession IsNot Nothing Then _tracked.Add(initialSession)
    End Sub

    Friend ReadOnly Property MaxLanes As Integer
        Get
            SyncLock _gate
                Return _maxLanes
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property ActiveSessionCount As Integer
        Get
            SyncLock _gate
                Return _tracked.Count
            End SyncLock
        End Get
    End Property

    Friend Function InitialSession() As ISharePeerCopySftpSession
        SyncLock _gate
            Return If(_tracked.Count > 0, _tracked(0), Nothing)
        End SyncLock
    End Function

    Friend Async Function TryOpenAdditionalLaneAsync(ct As CancellationToken) As Task(Of ISharePeerCopySftpSession)
        SyncLock _gate
            If _disposed OrElse _tracked.Count >= _maxLanes Then Return Nothing
        End SyncLock
        Dim result As SharePeerCopyDialResult = Await _dialer.DialDirectAsync(_peer, _connectTimeout, _pinStore, ct).ConfigureAwait(False)
        If Not result.Ok Then
            If result.IsConnectionLimit Then
                SyncLock _gate
                    _maxLanes = Math.Max(1, _tracked.Count)
                End SyncLock
                Return Nothing
            End If
            If String.Equals(result.Reason, RemoteControlPeerCopyReasons.HostKeyMismatch, StringComparison.Ordinal) OrElse
               String.Equals(result.Reason, RemoteControlPeerCopyReasons.PinRequired, StringComparison.Ordinal) Then
                Throw New SharePeerCopyTransferException(result.Reason)
            End If
            Return Nothing
        End If
        Dim session As ISharePeerCopySftpSession = result.Session
        If session Is Nothing Then Return Nothing
        SyncLock _gate
            If _tracked.Any(Function(existing) Object.ReferenceEquals(existing, session)) Then
                Return Nothing
            End If
            If _disposed OrElse _tracked.Count >= _maxLanes Then
                session.Dispose()
                Return Nothing
            End If
            _tracked.Add(session)
        End SyncLock
        Return session
    End Function

    ''' <summary>SHARE-SESSION rule 10: disposes <paramref name="oldSession"/> and removes it from tracking BEFORE
    ''' dialing a replacement slot. Never retries <c>host-key-mismatch</c> or <c>pin-required</c>.</summary>
    Friend Async Function ReconnectAsync(oldSession As ISharePeerCopySftpSession,
                                         ct As CancellationToken) As Task(Of ISharePeerCopySftpSession)
        ReleaseSession(oldSession)
        Dim lastReason As String = RemoteControlPeerCopyReasons.PeerDisconnected
        For attempt As Integer = 0 To _maxReconnectAttempts
            ct.ThrowIfCancellationRequested()
            If attempt > 0 Then
                Dim idx As Integer = Math.Min(attempt, _reconnectBackoffMs.Length - 1)
                Dim delayMs As Integer = _reconnectBackoffMs(idx)
                If delayMs > 0 Then Await Task.Delay(delayMs, ct).ConfigureAwait(False)
            End If
            Dim result As SharePeerCopyDialResult = Await _dialer.DialDirectAsync(_peer, _connectTimeout, _pinStore, ct).ConfigureAwait(False)
            If result.Ok Then
                Dim fresh As ISharePeerCopySftpSession = result.Session
                SyncLock _gate
                    If _disposed Then
                        fresh.Dispose()
                        Throw New OperationCanceledException(ct)
                    End If
                    _tracked.Add(fresh)
                End SyncLock
                Return fresh
            End If
            lastReason = If(result.Reason.Length > 0, result.Reason, RemoteControlPeerCopyReasons.PeerDisconnected)
            If String.Equals(lastReason, RemoteControlPeerCopyReasons.HostKeyMismatch, StringComparison.Ordinal) OrElse
               String.Equals(lastReason, RemoteControlPeerCopyReasons.PinRequired, StringComparison.Ordinal) Then
                Throw New SharePeerCopyTransferException(lastReason)
            End If
        Next
        Throw New SharePeerCopyTransferException(lastReason)
    End Function

    Friend Sub AbortAll()
        Dim snapshot As ISharePeerCopySftpSession()
        SyncLock _gate
            snapshot = _tracked.ToArray()
        End SyncLock
        For Each session As ISharePeerCopySftpSession In snapshot
            Try
                session.AbortTransport()
            Catch ex As Exception
            End Try
        Next
    End Sub

    Friend Sub ReleaseSession(session As ISharePeerCopySftpSession)
        If session Is Nothing Then Return
        SyncLock _gate
            _tracked.Remove(session)
        End SyncLock
        Try
            session.Dispose()
        Catch ex As Exception
        End Try
    End Sub

    Friend Sub ReleaseAll()
        Dim snapshot As ISharePeerCopySftpSession()
        SyncLock _gate
            snapshot = _tracked.ToArray()
            _tracked.Clear()
        End SyncLock
        For Each session As ISharePeerCopySftpSession In snapshot
            Try
                session.AbortTransport()
            Catch ex As Exception
            End Try
            Try
                session.Dispose()
            Catch ex As Exception
            End Try
        Next
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        SyncLock _gate
            _disposed = True
        End SyncLock
        ReleaseAll()
    End Sub

End Class
#End If
