#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Net.Sockets
Imports System.Threading
Imports System.Threading.Tasks
Imports Renci.SshNet
Imports Renci.SshNet.Common
Imports Renci.SshNet.Sftp

''' <summary>
''' Filesystem provider for remote SFTP resources backed by SSH.NET (007_SPECIFICATION_REMOTE_RESOURCES_SFTP_SMB_DOTNET10.md).
''' Manages one connection per session, keepalive at 30s, reconnect with backoff (1s, 4s, 10s),
''' host key verification via <see cref="HostKeyGate"/>, and failure classification through <see cref="ResourceFailure"/>.
''' </summary>
Friend NotInheritable Class SftpProvider
    Implements IFileSystemProvider
    Implements IResumableDownloadProvider
    Implements IStreamableReadProvider
    Implements ITypedStatProvider
    Implements IManagerDirectoryProvider
    Implements ISetLastWriteTimeProvider
    Implements IDisposable

    Private ReadOnly descriptor_Value As ResourceDescriptor
    Private ReadOnly hostKeyGate_Value As HostKeyGate
    Private ReadOnly capabilities_Value As ProviderCapabilities
    Private ReadOnly include_Subfolders As Func(Of Boolean)
    Private ReadOnly password_Value As String
    Private ReadOnly gate As New Object()
    Private ReadOnly stream_Gate As New Object()
    Private ReadOnly active_Streams As New HashSet(Of IDisposable)()

    Private client As SftpClient
    Private is_Disposed As Boolean
    Private pin_Rejected As Boolean
    Private lastHostKeyFailure As ResourceFailure
    Private connection_Cancellation As CancellationToken
    Private listing_Truncated As Integer
    Private listing_Timed_Out As Integer
    Private ReadOnly listing_Max_Depth As Integer
    Private ReadOnly listing_Max_Entries As Integer
    Private ReadOnly listing_Max_Folders As Integer
    Private ReadOnly resource_Pin As String

    ' The logical resource owns the candidate set and gate. A winning endpoint alone cannot reconstruct them.
    Friend Property ReconnectRound As Func(Of CancellationToken, Task(Of ResourceResult(Of SftpProvider)))
    Friend Property ReconnectClock As IResolutionClock

    Private Const KeepAliveIntervalSeconds As Integer = 30
    Private Const StallWatchdogSeconds As Integer = 60
    Private Const ListingTimeoutSeconds As Integer = 10
    Private Const MaxListingDepth As Integer = 32
    Private Const MaxListingEntries As Integer = 100000
    Friend Const DefaultMaxListingEntries As Integer = MaxListingEntries
    Private Const MaxListingFolders As Integer = Integer.MaxValue

    Friend Sub New(descriptor As ResourceDescriptor,
                   password As String,
                   hostKeyGate As HostKeyGate,
                   Optional capabilities As ProviderCapabilities = Nothing,
                   Optional includeSubfolders As Func(Of Boolean) = Nothing,
                   Optional maxListingDepth As Integer = MaxListingDepth,
                   Optional maxListingEntries As Integer = MaxListingEntries,
                   Optional resourcePin As String = Nothing,
                   Optional maxListingFolders As Integer = MaxListingFolders)
        If descriptor Is Nothing Then Throw New ArgumentNullException(NameOf(descriptor))
        If maxListingDepth < 0 Then Throw New ArgumentOutOfRangeException(NameOf(maxListingDepth))
        If maxListingEntries < 1 Then Throw New ArgumentOutOfRangeException(NameOf(maxListingEntries))
        If maxListingFolders < 1 Then Throw New ArgumentOutOfRangeException(NameOf(maxListingFolders))
        listing_Max_Depth = maxListingDepth
        listing_Max_Entries = maxListingEntries
        listing_Max_Folders = maxListingFolders
        descriptor_Value = descriptor
        resource_Pin = If(resourcePin, ResourcePinMemory.GetPin(descriptor))
        password_Value = If(password, "")
        hostKeyGate_Value = hostKeyGate
        include_Subfolders = includeSubfolders

        Dim canWrite As Boolean = Not descriptor.ReadOnlyHint
        Dim defaultCaps As New ProviderCapabilities(
            canWrite:=canWrite,
            canDelete:=canWrite,
            canRename:=canWrite,
            canCreateFolder:=canWrite,
            hasRecycleBin:=False,
            needsMaterialisation:=True,
            supportsServerSideRename:=True,
            costHint:=ProviderCostHint.Slow,
            isMetered:=False,
            supportsAtomicOverwriteRename:=False,
            supportsStableSourceDelete:=False,
            supportsCheckedSourceDelete:=canWrite,
            supportsStreamingRead:=True)
        capabilities_Value = If(capabilities, defaultCaps)
    End Sub

    Public ReadOnly Property Kind As ResourceKind Implements IFileSystemProvider.Kind
        Get
            Return ResourceKind.Sftp
        End Get
    End Property

    Public ReadOnly Property Capabilities As ProviderCapabilities Implements IFileSystemProvider.Capabilities
        Get
            Return capabilities_Value
        End Get
    End Property

    Friend ReadOnly Property Descriptor As ResourceDescriptor
        Get
            Return descriptor_Value
        End Get
    End Property

    Friend ReadOnly Property HostKeyGate As HostKeyGate
        Get
            Return hostKeyGate_Value
        End Get
    End Property

    ''' <summary>Ensures the SFTP client is connected, reconnecting with backoff (1 s, 4 s, 10 s)
    ''' when the link itself failed. A refusal - wrong credential, a host key that is not the
    ''' pin, a trust prompt answered No - stops at once: repeating it would re-prompt the user
    ''' and, for a credential, count against the server's lockout. Throws a
    ''' <see cref="ResourceFailureException"/> whose class is the one in 007 §2.2.</summary>
    Friend ReadOnly Property WasTruncated As Boolean
        Get
            Return Volatile.Read(listing_Truncated) <> 0
        End Get
    End Property

    Friend ReadOnly Property WasTruncatedByTimeout As Boolean
        Get
            Return Volatile.Read(listing_Timed_Out) <> 0
        End Get
    End Property

    ''' <summary>A cached protected file is usable only while an authenticated SSH connection proves access to its root.</summary>
    Friend Sub EnsureResourceAuthorization(ct As CancellationToken)
        If Not descriptor_Value.PinRequired Then Return
        SyncLock gate
            Try
                ConnectLocked(retry:=True, ct:=ct)
                ct.ThrowIfCancellationRequested()
                client.GetAttributes(descriptor_Value.RootPath)
            Catch ex As OperationCanceledException
                Throw
            Catch ex As Exception
                Dim failure As ResourceFailure = Classify(ex)
                If failure.Kind = ResourceFailureKind.Auth OrElse (failure.Kind = ResourceFailureKind.SftpStatus AndAlso failure.StatusCode = 3) Then
                    pin_Rejected = True
                    ResourcePinMemory.Forget(descriptor_Value)
                    failure = New ResourceFailure(ResourceFailureKind.Auth)
                End If
                DisposeClientLocked()
                Throw New ResourceFailureException(failure)
            End Try
        End SyncLock
    End Sub

    Friend Sub EnsureConnected(Optional ct As CancellationToken = Nothing)
        CheckNotDisposed()
        SyncLock gate
            ConnectLocked(retry:=True, ct:=ct)
        End SyncLock
    End Sub

    ''' <summary>One attempt, no backoff: what an endpoint race dials with, so a candidate that
    ''' runs out of its budget does not keep a thread reconnecting for another 15 s.</summary>
    Friend Sub ConnectOnce(Optional ct As CancellationToken = Nothing, Optional connectTimeoutMs As Integer = ResolutionLimits.CandidateMs)
        CheckNotDisposed()
        SyncLock gate
            ConnectLocked(retry:=False, ct:=ct, connectTimeoutMs:=connectTimeoutMs)
        End SyncLock
    End Sub

    Private Sub ConnectLocked(retry As Boolean, ct As CancellationToken, Optional connectTimeoutMs As Integer = ResolutionLimits.CandidateMs)
        ct.ThrowIfCancellationRequested()
        CheckNotDisposed()
        If hostKeyGate_Value Is Nothing Then
            Throw New ResourceFailureException(New ResourceFailure(ResourceFailureKind.KeyMismatch))
        End If
        If client IsNot Nothing AndAlso client.IsConnected Then Return
        If descriptor_Value.PinRequired AndAlso pin_Rejected Then
            ResourcePinMemory.Forget(descriptor_Value)
            Throw New ResourceFailureException(New ResourceFailure(ResourceFailureKind.Auth))
        End If

        If retry AndAlso ReconnectRound IsNot Nothing Then
            ReconnectAllLocked(ct)
            Return
        End If

        Dim port As Integer = If(descriptor_Value.Port > 0, descriptor_Value.Port, 22)
        Dim user As String = descriptor_Value.UserName
        Dim host As String = descriptor_Value.Host

        Dim backoffMs As Integer() = If(retry, New Integer() {0, 1000, 4000, 10000}, New Integer() {0})
        Dim last As ResourceFailure = Nothing

        For attempt As Integer = 0 To backoffMs.Length - 1
            If backoffMs(attempt) > 0 AndAlso ct.WaitHandle.WaitOne(backoffMs(attempt)) Then ct.ThrowIfCancellationRequested()
            ct.ThrowIfCancellationRequested()
            CheckNotDisposed()

            Try
                DisposeClientLocked()
                lastHostKeyFailure = Nothing

                Dim pinChallengeAnswered As Boolean = False
                Dim authMethod As AuthenticationMethod
                If descriptor_Value.PinRequired Then
                    If String.IsNullOrEmpty(resource_Pin) Then Throw New ResourceFailureException(New ResourceFailure(ResourceFailureKind.Auth))
                    Dim interactive As New KeyboardInteractiveAuthenticationMethod(user)
                    AddHandler interactive.AuthenticationPrompt, Sub(sender, args)
                        If args.Prompts.Count <> 3 Then Throw New ResourceFailureException(New ResourceFailure(ResourceFailureKind.Auth))
                        Dim expected As String() = {"Resource", "Password", "PIN"}
                        Dim i As Integer = 0
                        For Each prompt As AuthenticationPrompt In args.Prompts
                            If prompt.Request <> expected(i) OrElse prompt.IsEchoed Then Throw New ResourceFailureException(New ResourceFailure(ResourceFailureKind.Auth))
                            i += 1
                        Next
                        i = 0
                        Dim answers As String() = {descriptor_Value.RootPath.Trim("/"c).Split("/"c)(0), password_Value, resource_Pin}
                        For Each prompt As AuthenticationPrompt In args.Prompts
                            prompt.Response = answers(i)
                            i += 1
                        Next
                        pinChallengeAnswered = True
                    End Sub
                    authMethod = interactive
                Else
                    authMethod = New PasswordAuthenticationMethod(user, password_Value)
                End If
                Dim connInfo As New ConnectionInfo(host, port, user, authMethod) With {
                    .Timeout = TimeSpan.FromMilliseconds(connectTimeoutMs)
                }

                client = New SftpClient(connInfo)
                client.KeepAliveInterval = TimeSpan.FromSeconds(KeepAliveIntervalSeconds)
                client.OperationTimeout = TimeSpan.FromSeconds(ListingTimeoutSeconds)
                AddHandler client.HostKeyReceived, AddressOf OnHostKeyReceived

                connection_Cancellation = ct
                Try
                    client.ConnectAsync(ct).GetAwaiter().GetResult()
                Finally
                    connection_Cancellation = CancellationToken.None
                End Try
                If descriptor_Value.PinRequired AndAlso Not pinChallengeAnswered Then Throw New ResourceFailureException(New ResourceFailure(ResourceFailureKind.Auth))
                If client.IsConnected Then
                    Return
                End If
                last = New ResourceFailure(ResourceFailureKind.Transport)
            Catch ex As Exception
                ' The gate's own verdict is the more exact reason: SSH.NET reports a refused
                ' host key as a generic connection failure.
                Dim keyFailure As ResourceFailure = lastHostKeyFailure
                DisposeClientLocked()
                If keyFailure IsNot Nothing Then Throw New ResourceFailureException(keyFailure)
                last = Classify(ex)
                If descriptor_Value.PinRequired AndAlso last.Kind = ResourceFailureKind.Auth Then
                    pin_Rejected = True
                    ResourcePinMemory.Forget(descriptor_Value)
                End If
                If Not last.IsRetryable Then Throw New ResourceFailureException(last)
            End Try
        Next

        Throw New ResourceFailureException(If(last, New ResourceFailure(ResourceFailureKind.Transport)))
    End Sub

    ''' <summary>SHARE-SESSION rules 6-10: drop the old slot, race every saved path, then keep the
    ''' verified connection under the existing provider identity. No browse/cache reference is replaced.</summary>
    Private Sub ReconnectAllLocked(ct As CancellationToken)
        DisposeClientLocked()
        Dim oldLease As IDisposable = OwnedResource
        OwnedResource = Nothing
        oldLease?.Dispose()
        Dim result = ReconnectPolicy.RunAsync(ReconnectRound, If(ReconnectClock, New SystemResolutionClock()), ct).GetAwaiter().GetResult()
        If Not result.Succeeded Then
            If descriptor_Value.PinRequired AndAlso result.Failure.Kind = ResourceFailureKind.Auth Then
                pin_Rejected = True
                ResourcePinMemory.Forget(descriptor_Value)
            End If
            Throw New ResourceFailureException(result.Failure)
        End If
        AdoptWinnerLocked(result.Value, ct)
    End Sub

    Private Sub ConnectSingleRoundLocked(ct As CancellationToken)
        ct.ThrowIfCancellationRequested()
        CheckNotDisposed()
        If client IsNot Nothing AndAlso client.IsConnected Then Return
        If descriptor_Value.PinRequired AndAlso pin_Rejected Then
            ResourcePinMemory.Forget(descriptor_Value)
            Throw New ResourceFailureException(New ResourceFailure(ResourceFailureKind.Auth))
        End If
        If ReconnectRound IsNot Nothing Then
            DisposeClientLocked()
            Dim oldLease As IDisposable = OwnedResource
            OwnedResource = Nothing
            oldLease?.Dispose()
            Dim result = ReconnectRound(ct).GetAwaiter().GetResult()
            If Not result.Succeeded Then
                If descriptor_Value.PinRequired AndAlso result.Failure.Kind = ResourceFailureKind.Auth Then
                    pin_Rejected = True
                    ResourcePinMemory.Forget(descriptor_Value)
                End If
                Throw New ResourceFailureException(result.Failure)
            End If
            AdoptWinnerLocked(result.Value, ct)
            Return
        End If
        ConnectLocked(retry:=False, ct:=ct)
    End Sub

    Private Sub AdoptWinnerLocked(winner As SftpProvider, ct As CancellationToken)
        Using winner
            SyncLock winner.gate
                ct.ThrowIfCancellationRequested()
                If winner.client Is Nothing OrElse Not winner.client.IsConnected Then
                    Throw New ResourceFailureException(New ResourceFailure(ResourceFailureKind.Transport))
                End If
                RemoveHandler winner.client.HostKeyReceived, AddressOf winner.OnHostKeyReceived
                client = winner.client
                winner.client = Nothing
                OwnedResource = winner.OwnedResource
                winner.OwnedResource = Nothing
                connection_Cancellation = CancellationToken.None
                AddHandler client.HostKeyReceived, AddressOf OnHostKeyReceived
            End SyncLock
        End Using
    End Sub

    ''' <summary>
    ''' Runs one SSH.NET transfer with the caller's cancellation and the 60 s stall watchdog.
    '''
    ''' The transfer is the ASYNC form on purpose. The callback overloads (<c>DownloadFile(.., Action(Of
    ''' ULong))</c>) invoke the callback on a THREAD-POOL thread, so the old way of stopping one - throwing from
    ''' the callback - threw on a thread nobody awaits and took the whole process down (found by the live run
    ''' against a real server, the first time a download was cancelled). Cancellation is now a token the
    ''' library honours, and the progress sink is only ever called, never allowed to throw into the library.
    ''' </summary>
    Private Sub RunTransfer(ct As CancellationToken, sink As IProgress(Of Long), start As Func(Of TransferWatch, CancellationToken, Task))
        Dim watch As New TransferWatch(sink)
        Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
            Dim stalled As Boolean
            Using timer As New System.Threading.Timer(
                Sub(state As Object)
                    If watch.IdleSeconds > StallWatchdogSeconds Then
                        stalled = True
                        Try
                            linked.Cancel()
                        Catch ex As ObjectDisposedException
                        End Try
                    End If
                End Sub, Nothing, 2000, 2000)
                Try
                    start(watch, linked.Token).GetAwaiter().GetResult()
                Catch ex As OperationCanceledException When stalled AndAlso Not ct.IsCancellationRequested
                    Throw New TimeoutException("SFTP transfer stalled: no progress for 60 seconds.")
                End Try
            End Using
        End Using
    End Sub

    ''' <summary>The library's progress reports of both directions, reduced to "how many bytes so far" and "when
    ''' did that last grow". Runs on the library's pool threads: it records and forwards, nothing more.</summary>
    Private NotInheritable Class TransferWatch
        Implements IProgress(Of DownloadFileProgressReport)
        Implements IProgress(Of UploadFileProgressReport)

        Private ReadOnly sink As IProgress(Of Long)
        Private lastBytes As Long
        Private lastTick As Long = Environment.TickCount64

        Friend Sub New(sink As IProgress(Of Long))
            Me.sink = sink
        End Sub

        Friend ReadOnly Property IdleSeconds As Double
            Get
                Return (Environment.TickCount64 - Interlocked.Read(lastTick)) / 1000.0
            End Get
        End Property

        Friend Sub NoteBytes(bytes As Long)
            Note(bytes)
        End Sub

        Public Sub ReportDownload(value As DownloadFileProgressReport) Implements IProgress(Of DownloadFileProgressReport).Report
            Note(CLng(value.TotalBytesDownloaded))
        End Sub

        Public Sub ReportUpload(value As UploadFileProgressReport) Implements IProgress(Of UploadFileProgressReport).Report
            Note(CLng(value.TotalBytesUploaded))
        End Sub

        Private Sub Note(bytes As Long)
            If bytes <= Interlocked.Read(lastBytes) Then Return
            Interlocked.Exchange(lastBytes, bytes)
            Interlocked.Exchange(lastTick, Environment.TickCount64)
            Try
                sink?.Report(bytes)
            Catch ex As Exception
                ' A progress sink that throws must not reach the library's thread.
            End Try
        End Sub
    End Class
    ''' <summary>The fixed mapping of 007 §2.2, kept inside this file so nothing else learns what
    ''' SSH.NET throws. Status codes are the SFTP ones: 2 = no such file, 3 = permission denied.</summary>
    Private Shared Function Classify(ex As Exception) As ResourceFailure
        If ex Is Nothing Then Return New ResourceFailure(ResourceFailureKind.None)
        Dim typed As ResourceFailureException = TryCast(ex, ResourceFailureException)
        If typed IsNot Nothing Then Return typed.Failure
        Dim aggregate As AggregateException = TryCast(ex, AggregateException)
        If aggregate IsNot Nothing AndAlso aggregate.InnerExceptions.Count = 1 Then Return Classify(aggregate.InnerExceptions(0))
        If TypeOf ex Is OperationCanceledException Then Return New ResourceFailure(ResourceFailureKind.Cancelled)
        If TypeOf ex Is SshAuthenticationException Then Return New ResourceFailure(ResourceFailureKind.Auth)
        If TypeOf ex Is SftpPathNotFoundException Then Return New ResourceFailure(ResourceFailureKind.SftpStatus, 2, "no such file")
        If TypeOf ex Is SftpPermissionDeniedException Then Return New ResourceFailure(ResourceFailureKind.SftpStatus, 3, "permission denied")
        If TypeOf ex Is SshOperationTimeoutException OrElse TypeOf ex Is TimeoutException Then Return New ResourceFailure(ResourceFailureKind.Timeout)
        If TypeOf ex Is SocketException Then Return New ResourceFailure(ResourceFailureKind.Transport, DirectCast(ex, SocketException).ErrorCode)
        If TypeOf ex Is SshConnectionException OrElse TypeOf ex Is ProxyException Then Return New ResourceFailure(ResourceFailureKind.Transport)
        If TypeOf ex Is SftpException Then Return New ResourceFailure(ResourceFailureKind.SftpStatus, 4, "server refused the operation")
        If TypeOf ex Is SshException Then Return New ResourceFailure(ResourceFailureKind.Transport)
        Return ResourceFailure.FromException(ex)
    End Function

    ''' <summary>Runs a provider verb and turns anything it throws into a classified failure.
    ''' A caller never has to know SSH.NET to tell "the link dropped" from "no such file".</summary>
    Private Function Guarded(Of T)(work As Func(Of T), Optional retryRead As Boolean = False,
                                   Optional ct As CancellationToken = Nothing) As T
        Try
            Return work()
        Catch ex As ResourceFailureException
            If retryRead AndAlso ex.Failure.IsRetryable AndAlso ReconnectRound IsNot Nothing Then
                SyncLock gate
                    ReconnectAllLocked(ct)
                End SyncLock
                Return Guarded(work)
            End If
            Throw
        Catch ex As ObjectDisposedException
            Throw
        Catch ex As Exception
            Dim failure = Classify(ex)
            If retryRead AndAlso failure.IsRetryable AndAlso ReconnectRound IsNot Nothing Then
                SyncLock gate
                    ReconnectAllLocked(ct)
                End SyncLock
                Return Guarded(work)
            End If
            Throw New ResourceFailureException(failure)
        End Try
    End Function

    Private Sub Guarded(work As Action)
        Guarded(Of Integer)(Function()
                                work()
                                Return 0
                            End Function)
    End Sub

    Private Sub OnHostKeyReceived(sender As Object, e As HostKeyEventArgs)
        e.CanTrust = EvaluateHostKey(e.HostKey)
    End Sub

    ''' <summary>Evaluates a server host key against the provider's <see cref="HostKeyGate"/>.
    ''' Called on both the initial handshake and mid-session SSH key renewals.</summary>
    Friend Function EvaluateHostKey(hostKeyBlob As Byte()) As Boolean
        If hostKeyGate_Value Is Nothing Then
            lastHostKeyFailure = New ResourceFailure(ResourceFailureKind.KeyMismatch)
            Return False
        End If

        Dim decision As HostKeyDecision = hostKeyGate_Value.Verify(hostKeyBlob, connection_Cancellation)
        If decision.IsAccepted Then
            Return True
        End If
        lastHostKeyFailure = decision.ToFailure()
        Return False
    End Function

    Private Sub DisposeClientLocked()
        DisposeActiveStreams()
        If client IsNot Nothing Then
            Try
                RemoveHandler client.HostKeyReceived, AddressOf OnHostKeyReceived
                If client.IsConnected Then client.Disconnect()
                client.Dispose()
            Catch
            Finally
                client = Nothing
            End Try
        End If
    End Sub

    Private Function RegisterActiveStream(stream As IDisposable) As Boolean
        If stream Is Nothing Then Return False
        SyncLock stream_Gate
            If is_Disposed Then Return False
            active_Streams.Add(stream)
            Return True
        End SyncLock
    End Function

    Private Sub UnregisterActiveStream(stream As IDisposable)
        If stream Is Nothing Then Return
        SyncLock stream_Gate
            active_Streams.Remove(stream)
        End SyncLock
    End Sub

    Private Sub DisposeActiveStreams()
        Dim snapshot As IDisposable()
        SyncLock stream_Gate
            If active_Streams.Count = 0 Then Return
            snapshot = New IDisposable(active_Streams.Count - 1) {}
            active_Streams.CopyTo(snapshot)
            active_Streams.Clear()
        End SyncLock
        For Each tracked As IDisposable In snapshot
            Try
                tracked.Dispose()
            Catch
            End Try
        Next
    End Sub

    Private Sub CheckNotDisposed()
        If is_Disposed Then
            Throw New ObjectDisposedException(NameOf(SftpProvider), "The SFTP provider has been disposed.")
        End If
    End Sub

    Public Function ListEntries(dirPath As String, ct As CancellationToken) As IReadOnlyList(Of ResourceEntry) Implements IFileSystemProvider.ListEntries
        Dim includeSubfolders As Boolean = include_Subfolders IsNot Nothing AndAlso include_Subfolders()
        Return ListEntriesBounded(dirPath, includeSubfolders, listing_Max_Depth, listing_Max_Folders, listing_Max_Entries, ct)
    End Function

    ''' <summary>
    ''' Lists <paramref name="dirPath"/> with explicit bounded recursive limits (depth, folders, entries).
    ''' Keeps <see cref="SftpProvider"/> decoupled from viewer-only policy types so Sza.ScheduledKit continues to link cleanly.
    ''' Sets <see cref="WasTruncated"/> when any bound is hit or a child folder cannot be read.
    ''' </summary>
    Friend Function ListEntriesBounded(dirPath As String,
                                         includeSubfolders As Boolean,
                                         maxDepth As Integer,
                                         maxFolders As Integer,
                                         maxEntries As Integer,
                                         ct As CancellationToken) As IReadOnlyList(Of ResourceEntry)
        CheckNotDisposed()
        If maxDepth < 0 Then Throw New ArgumentOutOfRangeException(NameOf(maxDepth))
        If maxFolders < 1 Then Throw New ArgumentOutOfRangeException(NameOf(maxFolders))
        If maxEntries < 1 Then Throw New ArgumentOutOfRangeException(NameOf(maxEntries))
        Return Guarded(Of IReadOnlyList(Of ResourceEntry))(
            Function()
                EnsureConnected(ct)

                Dim canonicalDir As String = CanonicalizePath(dirPath)
                Dim results As New List(Of ResourceEntry)()

                Dim walk As BoundedWalkOutcome = WalkDirectoryBounded(
                    canonicalDir,
                    includeSubfolders,
                    maxDepth,
                    maxFolders,
                    maxEntries,
                    Function(currentDir As String, remainingEntries As Integer, onEntry As Action(Of ResourceEntry), token As CancellationToken) As DirectoryReadOutcome
                        SyncLock gate
                            EnsureConnected(token)
                            client.OperationTimeout = TimeSpan.FromSeconds(ListingTimeoutSeconds)
                            Return ReadDirectoryWithSilenceTimeout(
                                Function(streamToken) client.ListDirectoryAsync(currentDir, streamToken),
                                TimeSpan.FromSeconds(ListingTimeoutSeconds),
                                remainingEntries,
                                Function(f) f.Name <> "." AndAlso f.Name <> "..",
                                Sub(f)
                                    Dim fullPath As String = CanonicalizePath(f.FullName)
                                    Dim isDir As Boolean = f.IsDirectory
                                    Dim entry As New ResourceEntry With {
                                        .FullPath = fullPath,
                                        .Name = f.Name,
                                        .Length = If(isDir, 0L, f.Attributes.Size),
                                        .LastWriteUtc = f.Attributes.LastWriteTimeUtc,
                                        .IsDirectory = isDir,
                                        .LocalPath = "",
                                        .IsLink = f.IsSymbolicLink,
                                        .IsHidden = f.Name.StartsWith(".", StringComparison.Ordinal),
                                        .VersionTag = f.Attributes.Size.ToString(CultureInfo.InvariantCulture) & ":" & f.Attributes.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture)
                                    }
                                    onEntry(entry)
                                End Sub,
                                token)
                        End SyncLock
                    End Function,
                    results,
                    ct,
                    AddressOf IsSkippableSubfolderFailure)
                Volatile.Write(listing_Truncated, If(walk.Truncated, 1, 0))
                Volatile.Write(listing_Timed_Out, If(walk.TimedOut, 1, 0))
                Return results
            End Function, retryRead:=True, ct:=ct)
    End Function

    Friend Structure DirectoryReadOutcome
        Friend Property Truncated As Boolean
        Friend Property TimedOut As Boolean
    End Structure

    Friend Structure BoundedWalkOutcome
        Friend Property Truncated As Boolean
        Friend Property TimedOut As Boolean
        Friend Property FoldersVisited As Integer
    End Structure

    ''' <summary>
    ''' Pure breadth-first bounded directory walk over <paramref name="readSingleDir"/>.
    ''' Enforces <paramref name="maxDepth"/>, <paramref name="maxFolders"/>, and <paramref name="maxEntries"/>;
    ''' skips symbolic link directories and skippable child errors (marking <see cref="BoundedWalkOutcome.Truncated"/>),
    ''' while always propagating failures of the root directory.
    ''' </summary>
    Friend Shared Function WalkDirectoryBounded(
        rootDir As String,
        includeSubfolders As Boolean,
        maxDepth As Integer,
        maxFolders As Integer,
        maxEntries As Integer,
        readSingleDir As Func(Of String, Integer, Action(Of ResourceEntry), CancellationToken, DirectoryReadOutcome),
        results As List(Of ResourceEntry),
        ct As CancellationToken,
        Optional isSkippableChildError As Func(Of Exception, Boolean) = Nothing) As BoundedWalkOutcome

        If readSingleDir Is Nothing Then Throw New ArgumentNullException(NameOf(readSingleDir))
        If results Is Nothing Then Throw New ArgumentNullException(NameOf(results))
        If maxDepth < 0 Then Throw New ArgumentOutOfRangeException(NameOf(maxDepth))
        If maxFolders < 1 Then Throw New ArgumentOutOfRangeException(NameOf(maxFolders))
        If maxEntries < 1 Then Throw New ArgumentOutOfRangeException(NameOf(maxEntries))

        ct.ThrowIfCancellationRequested()

        Dim outcome As New BoundedWalkOutcome()
        Dim queue As New Queue(Of KeyValuePair(Of String, Integer))()
        queue.Enqueue(New KeyValuePair(Of String, Integer)(rootDir, 0))
        Dim foldersVisited As Integer = 1

        While queue.Count > 0
            ct.ThrowIfCancellationRequested()
            Dim current As KeyValuePair(Of String, Integer) = queue.Dequeue()
            Dim currentDir As String = current.Key
            Dim depth As Integer = current.Value

            If depth > 0 AndAlso results.Count >= maxEntries Then
                outcome.Truncated = True
                Exit While
            End If

            Dim childDirs As New List(Of String)()
            Dim dirOutcome As DirectoryReadOutcome
            Try
                dirOutcome = readSingleDir(
                    currentDir,
                    Math.Max(0, maxEntries - results.Count),
                    Sub(entry As ResourceEntry)
                        results.Add(entry)
                        If includeSubfolders AndAlso entry.IsDirectory AndAlso Not entry.IsLink Then
                            childDirs.Add(entry.FullPath)
                        End If
                    End Sub,
                    ct)
            Catch ex As Exception When depth > 0 AndAlso isSkippableChildError IsNot Nothing AndAlso isSkippableChildError(ex)
                ' Only a missing or denied child may be skipped. A broken link must fail the
                ' entire refresh so ResourceSession retains the previous complete listing.
                outcome.Truncated = True
                Continue While
            End Try

            If dirOutcome.Truncated Then outcome.Truncated = True
            If dirOutcome.TimedOut Then
                If results.Count = 0 Then Throw New TimeoutException("SFTP listing timed out.")
                outcome.Truncated = True
                outcome.TimedOut = True
                Exit While
            End If

            If includeSubfolders Then
                For Each childDir As String In childDirs
                    If depth >= maxDepth Then
                        outcome.Truncated = True
                    ElseIf foldersVisited >= maxFolders Then
                        outcome.Truncated = True
                    ElseIf results.Count >= maxEntries Then
                        outcome.Truncated = True
                    Else
                        foldersVisited += 1
                        queue.Enqueue(New KeyValuePair(Of String, Integer)(childDir, depth + 1))
                    End If
                Next
            End If
        End While

        outcome.FoldersVisited = foldersVisited
        Return outcome
    End Function

    ''' <summary>Reads an async directory stream with a per-silence timeout: the deadline resets on every arrived
    ''' item so a slow but responsive server finishes, while silence for <paramref name="silenceTimeout"/> stops
    ''' and marks <see cref="DirectoryReadOutcome.TimedOut"/> without discarding items already delivered.</summary>
    Friend Shared Function ReadDirectoryWithSilenceTimeout(Of T)(
        openStream As Func(Of CancellationToken, IAsyncEnumerable(Of T)),
        silenceTimeout As TimeSpan,
        maxEntries As Integer,
        shouldInclude As Func(Of T, Boolean),
        onItem As Action(Of T),
        ct As CancellationToken,
        Optional clock As TimeProvider = Nothing) As DirectoryReadOutcome

        ct.ThrowIfCancellationRequested()
        Dim effectiveClock As TimeProvider = If(clock, TimeProvider.System)
        Dim count As Integer = 0
        Dim outcome As New DirectoryReadOutcome()

        Using deadline As New CancellationTokenSource(silenceTimeout, effectiveClock)
            Using reg As CancellationTokenRegistration = ct.Register(
                Sub()
                    Try
                        deadline.Cancel()
                    Catch ex As ObjectDisposedException
                    End Try
                End Sub)
                Dim enumerator As IAsyncEnumerator(Of T) = Nothing
                Try
                    enumerator = openStream(deadline.Token).GetAsyncEnumerator(deadline.Token)
                    While enumerator.MoveNextAsync().AsTask().GetAwaiter().GetResult()
                        deadline.CancelAfter(silenceTimeout)
                        ct.ThrowIfCancellationRequested()
                        Dim item As T = enumerator.Current
                        If shouldInclude IsNot Nothing AndAlso Not shouldInclude(item) Then Continue While
                        If count >= maxEntries Then
                            outcome.Truncated = True
                            Exit While
                        End If
                        count += 1
                        onItem(item)
                    End While
                Catch ex As OperationCanceledException When Not ct.IsCancellationRequested
                    outcome.TimedOut = True
                Catch ex As Exception When TypeOf ex Is TimeoutException OrElse TypeOf ex Is SshOperationTimeoutException
                    outcome.TimedOut = True
                Finally
                    If enumerator IsNot Nothing Then
                        Try
                            enumerator.DisposeAsync().AsTask().GetAwaiter().GetResult()
                        Catch
                        End Try
                    End If
                End Try
            End Using
        End Using

        Return outcome
    End Function

    Friend Shared Function IsSkippableSubfolderFailure(ex As Exception) As Boolean
        Dim failure As ResourceFailure = Classify(ex)
        Return failure.Kind = ResourceFailureKind.SftpStatus AndAlso
               failure.StatusCode.HasValue AndAlso
               (failure.StatusCode.Value = 2 OrElse failure.StatusCode.Value = 3)
    End Function

    Public Function TryStat(path As String, ByRef entry As ResourceEntry) As Boolean Implements IFileSystemProvider.TryStat
        entry = Nothing
        Try
            Dim result As StatResult = Stat(path)
            If result.Outcome = StatOutcome.Found Then
                entry = result.Entry
                Return True
            End If
            Return False
        Catch
            Return False
        End Try
    End Function

    Public Function Stat(path As String) As StatResult Implements ITypedStatProvider.Stat
        Try
            Return Guarded(Function() StatOnce(path), retryRead:=True)
        Catch ex As ResourceFailureException
            Return StatResult.Failed(ex.Failure)
        End Try
    End Function

    Private Function StatOnce(path As String) As StatResult
        If is_Disposed Then Return StatResult.Failed(New ResourceFailure(ResourceFailureKind.LocalIO, Nothing, "Disposed"))
        If String.IsNullOrEmpty(path) Then Return StatResult.Missing()

        Dim canonical As String = CanonicalizePath(path)
        Try
            SyncLock gate
                EnsureConnected()
                Dim attrs As SftpFileAttributes = client.GetAttributes(canonical)
                Dim name As String = PosixFileName(canonical)
                Dim isDir As Boolean = attrs.IsDirectory
                Dim entry As New ResourceEntry With {
                    .FullPath = canonical,
                    .Name = name,
                    .Length = If(isDir, 0L, attrs.Size),
                    .LastWriteUtc = attrs.LastWriteTimeUtc,
                    .IsDirectory = isDir,
                    .LocalPath = "",
                    .VersionTag = attrs.Size.ToString(CultureInfo.InvariantCulture) & ":" & attrs.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture)
                }
                Return StatResult.Found(entry)
            End SyncLock
        Catch ex As Exception
            Dim failure As ResourceFailure = Classify(ex)
            If failure.IsRetryable AndAlso ReconnectRound IsNot Nothing Then Throw New ResourceFailureException(failure)
            If failure.Kind = ResourceFailureKind.SftpStatus AndAlso failure.StatusCode = 2 Then Return StatResult.Missing()
            If failure.Kind = ResourceFailureKind.Auth OrElse
               (failure.Kind = ResourceFailureKind.SftpStatus AndAlso failure.StatusCode = 3) Then Return StatResult.Denied(failure)
            Return StatResult.Failed(failure)
        End Try
    End Function

    ' ---------------------------------------------------------------- the file manager (257, N1) ----
    ' SFTP directory calls live here and nowhere else: the same client, the same gate, the same reconnect ladder
    ' and failure classes as every other verb. Nothing below recurses, whatever the viewer's "include subfolders"
    ' preference says, and nothing sets the viewer's own truncation flag (WasTruncated belongs to ListEntries).

    ''' <summary>The immediate children of a server folder: folders and files, a symbolic link as a link (it is never
    ''' entered), and an explicit Truncated result when the entry bound was hit - a prefix of the folder is never
    ''' passed off as the folder.</summary>
    Public Function ListChildren(dirPath As String, ct As CancellationToken) As DirectoryListing Implements IManagerDirectoryProvider.ListChildren
        If is_Disposed Then Return DirectoryListing.Failed(New ResourceFailure(ResourceFailureKind.LocalIO, Nothing, "Disposed"))
        Dim canonical As String = CanonicalizePath(dirPath)
        If canonical Is Nothing Then Return DirectoryListing.Missing()
        Try
            Return Guarded(Of DirectoryListing)(Function() ListChildrenOnce(canonical, ct), retryRead:=True, ct:=ct)
        Catch ex As ResourceFailureException
            Return DirectoryListing.FromFailure(ex.Failure)
        Catch ex As ObjectDisposedException
            Return DirectoryListing.Failed(New ResourceFailure(ResourceFailureKind.LocalIO, Nothing, "Disposed"))
        End Try
    End Function

    Private Function ListChildrenOnce(canonical As String, ct As CancellationToken) As DirectoryListing
        ct.ThrowIfCancellationRequested()
        EnsureConnected(ct)
        Dim results As New List(Of ResourceEntry)()
        Dim truncated As Boolean
        SyncLock gate
            EnsureConnected(ct)
            client.OperationTimeout = TimeSpan.FromSeconds(ListingTimeoutSeconds)
            If Not client.GetAttributes(canonical).IsDirectory Then Return DirectoryListing.NotADirectory()
            Dim outcome As DirectoryReadOutcome = ReadDirectoryWithSilenceTimeout(
                Function(token) client.ListDirectoryAsync(canonical, token),
                TimeSpan.FromSeconds(ListingTimeoutSeconds),
                listing_Max_Entries,
                Function(f) f.Name <> "." AndAlso f.Name <> "..",
                Sub(f) results.Add(ToChildEntry(f)),
                ct)
            If outcome.Truncated Then truncated = True
            If outcome.TimedOut Then
                If results.Count = 0 Then Throw New TimeoutException("SFTP listing timed out.")
                Return DirectoryListing.Listed(results, truncated:=True, failure:=New ResourceFailure(ResourceFailureKind.Timeout))
            End If
        End SyncLock
        Return DirectoryListing.Listed(results, truncated)
    End Function

    Private Shared Function ToChildEntry(f As ISftpFile) As ResourceEntry
        Dim isDir As Boolean = f.IsDirectory
        Return New ResourceEntry With {
            .FullPath = CanonicalizePath(f.FullName),
            .Name = f.Name,
            .Length = If(isDir, 0L, f.Attributes.Size),
            .LastWriteUtc = f.Attributes.LastWriteTimeUtc,
            .IsDirectory = isDir,
            .LocalPath = "",
            .IsLink = f.IsSymbolicLink,
            .IsHidden = f.Name.StartsWith(".", StringComparison.Ordinal),
            .VersionTag = f.Attributes.Size.ToString(CultureInfo.InvariantCulture) & ":" & f.Attributes.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture)
        }
    End Function

    ''' <summary>A typed stat of the path ITSELF (lstat): a symbolic link is reported as a link, not as whatever it points to,
    ''' so the manager can refuse to walk through one.</summary>
    Public Function StatEntry(path As String) As StatResult Implements IManagerDirectoryProvider.StatEntry
        Try
            Return Guarded(Function() StatEntryOnce(path), retryRead:=True)
        Catch ex As ResourceFailureException
            Return StatResult.Failed(ex.Failure)
        Catch ex As ObjectDisposedException
            Return StatResult.Failed(New ResourceFailure(ResourceFailureKind.LocalIO, Nothing, "Disposed"))
        End Try
    End Function

    Private Function StatEntryOnce(path As String) As StatResult
        If is_Disposed Then Return StatResult.Failed(New ResourceFailure(ResourceFailureKind.LocalIO, Nothing, "Disposed"))
        Dim canonical As String = CanonicalizePath(path)
        If canonical Is Nothing Then Return StatResult.Missing()
        Try
            SyncLock gate
                EnsureConnected()
                Return StatResult.Found(ToChildEntry(client.Get(canonical)))
            End SyncLock
        Catch ex As Exception
            Dim failure As ResourceFailure = Classify(ex)
            If failure.IsRetryable AndAlso ReconnectRound IsNot Nothing Then Throw New ResourceFailureException(failure)
            If failure.Kind = ResourceFailureKind.SftpStatus AndAlso failure.StatusCode = 2 Then Return StatResult.Missing()
            If failure.Kind = ResourceFailureKind.Auth OrElse
               (failure.Kind = ResourceFailureKind.SftpStatus AndAlso failure.StatusCode = 3) Then Return StatResult.Denied(failure)
            Return StatResult.Failed(failure)
        End Try
    End Function

    Public Function IsWithinRoot(rootPath As String, path As String) As Boolean Implements IManagerDirectoryProvider.IsWithinRoot
        Return ManagerPathRules.Contains(ResourceKind.Sftp, rootPath, path)
    End Function

    Public Function PathsEqual(a As String, b As String) As Boolean Implements IManagerDirectoryProvider.PathsEqual
        Return ManagerPathRules.AreEqual(ResourceKind.Sftp, a, b)
    End Function

    Public Function ParentOf(path As String) As String Implements IManagerDirectoryProvider.ParentOf
        Return ManagerPathRules.ParentOf(ResourceKind.Sftp, path)
    End Function

    Public Function RemoveEmptyDirectory(rootPath As String, path As String) As DirectoryRemoval Implements IManagerDirectoryProvider.RemoveEmptyDirectory
        If is_Disposed OrElse Not capabilities_Value.CanDelete Then Return DirectoryRemoval.Refused
        If Not ManagerPathRules.Contains(ResourceKind.Sftp, rootPath, path) OrElse
           ManagerPathRules.AreEqual(ResourceKind.Sftp, rootPath, path) Then Return DirectoryRemoval.Refused
        Dim canonical As String = CanonicalizePath(path)
        If canonical Is Nothing Then Return DirectoryRemoval.Refused
        Try
            Return Guarded(Of DirectoryRemoval)(
                Function()
                    SyncLock gate
                        EnsureConnected()
                        Dim target As ISftpFile = client.Get(canonical)
                        If Not target.IsDirectory OrElse target.IsSymbolicLink Then Return DirectoryRemoval.Refused
                        For Each child As ISftpFile In client.ListDirectory(canonical)
                            If child.Name <> "." AndAlso child.Name <> ".." Then Return DirectoryRemoval.NotEmpty
                        Next
                        client.DeleteDirectory(canonical)
                        Return DirectoryRemoval.Removed
                    End SyncLock
                End Function)
        Catch ex As ResourceFailureException
            If ex.Failure.Kind = ResourceFailureKind.SftpStatus AndAlso ex.Failure.StatusCode = 2 Then Return DirectoryRemoval.Missing
            If ex.Failure.Kind = ResourceFailureKind.SftpStatus AndAlso ex.Failure.StatusCode = 3 Then Return DirectoryRemoval.Denied
            Return DirectoryRemoval.Failed
        Catch ex As ObjectDisposedException
            Return DirectoryRemoval.Failed
        End Try
    End Function

    Public Sub Download(remotePath As String, localPath As String, progress As IProgress(Of Long), ct As CancellationToken) Implements IFileSystemProvider.Download
        Guarded(Function()
                    DownloadOnce(remotePath, localPath, progress, ct)
                    Return 0
                End Function, retryRead:=True, ct:=ct)
    End Sub

    Private Sub DownloadOnce(remotePath As String, localPath As String, progress As IProgress(Of Long), ct As CancellationToken)
        CheckNotDisposed()
        Dim canonical As String = CanonicalizePath(remotePath)
        Dim partPath As String = localPath & ".fms-part"
        Dim localDir As String = Path.GetDirectoryName(localPath)
        If Not String.IsNullOrEmpty(localDir) AndAlso Not Directory.Exists(localDir) Then
            Directory.CreateDirectory(localDir)
        End If

        Try
            If File.Exists(partPath) Then File.Delete(partPath)

            SyncLock gate
                EnsureConnected(ct)
                Using fs As New FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None)
                    ' No timeout on a transfer as such (a big file is slow, not stuck), but 60 s
                    ' without a single answer from the server is the stall watchdog of 007 §2.2.
                    client.OperationTimeout = TimeSpan.FromSeconds(StallWatchdogSeconds)
                    RunTransfer(ct, progress, Function(watch, token) client.DownloadFileAsync(canonical, fs, watch, token))
                End Using
            End SyncLock

            If File.Exists(localPath) Then File.Delete(localPath)
            File.Move(partPath, localPath)
        Catch ex As Exception
            Try
                If File.Exists(partPath) Then File.Delete(partPath)
            Catch
            End Try
            If (TypeOf ex Is IOException AndAlso Not TypeOf ex.InnerException Is SocketException) OrElse
               TypeOf ex Is UnauthorizedAccessException Then
                ' The local side of the transfer (the part file, the rename): not the server's fault.
                Throw New ResourceFailureException(New ResourceFailure(ResourceFailureKind.LocalIO, Nothing, ex.GetType().Name))
            End If
            If TypeOf ex Is ResourceFailureException Then Throw
            Throw New ResourceFailureException(Classify(ex))
        End Try
    End Sub

    Public Sub DownloadRange(remotePath As String, localPartPath As String, offset As Long,
                             progress As IProgress(Of Long), ct As CancellationToken) Implements IResumableDownloadProvider.DownloadRange
        CheckNotDisposed()
        ct.ThrowIfCancellationRequested()
        If offset < 0 Then Throw New ArgumentOutOfRangeException(NameOf(offset))
        Dim canonical As String = CanonicalizePath(remotePath)
        Dim localDir As String = Path.GetDirectoryName(localPartPath)
        If Not String.IsNullOrEmpty(localDir) AndAlso Not Directory.Exists(localDir) Then
            Directory.CreateDirectory(localDir)
        End If

        Try
            SyncLock gate
                ConnectSingleRoundLocked(ct)
                Dim mode As FileMode = If(offset > 0 AndAlso File.Exists(localPartPath), FileMode.Open, FileMode.Create)
                Dim localStream As FileStream = Nothing
                Try
                    localStream = New FileStream(localPartPath, mode, FileAccess.Write, FileShare.None, 65536, FileOptions.SequentialScan)
                    If offset > 0 Then
                        If localStream.Length < offset Then
                            Throw New IOException("Local partial file is shorter than requested resume offset.")
                        End If
                        localStream.SetLength(offset)
                        localStream.Seek(offset, SeekOrigin.Begin)
                    End If
                Catch ex As Exception
                    localStream?.Dispose()
                    If TypeOf ex Is ResourceFailureException Then Throw
                    Throw New ResourceFailureException(ResourceFailure.FromException(ex))
                End Try

                Using localStream
                    client.OperationTimeout = TimeSpan.FromSeconds(StallWatchdogSeconds)
                    RunTransfer(ct, progress,
                        Async Function(watch, token) As Task
                            Using remoteStream As SftpFileStream = Await client.OpenAsync(canonical, FileMode.Open, FileAccess.Read, token).ConfigureAwait(False)
                                If offset > 0 Then
                                    If Not remoteStream.CanSeek Then Throw New NotSupportedException("Remote SFTP stream does not support seeking.")
                                    remoteStream.Seek(offset, SeekOrigin.Begin)
                                End If
                                Dim buffer(65535) As Byte
                                Dim transferred As Long = offset
                                If offset > 0 Then watch.NoteBytes(transferred)
                                While True
                                    token.ThrowIfCancellationRequested()
                                    Dim readCount As Integer = Await remoteStream.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(False)
                                    If readCount <= 0 Then Exit While
                                    Try
                                        localStream.Write(buffer, 0, readCount)
                                    Catch localEx As Exception
                                        Throw New ResourceFailureException(ResourceFailure.FromException(localEx))
                                    End Try
                                    transferred += readCount
                                    watch.NoteBytes(transferred)
                                End While
                            End Using
                            Try
                                localStream.Flush()
                            Catch localEx As Exception
                                Throw New ResourceFailureException(ResourceFailure.FromException(localEx))
                            End Try
                        End Function)
                End Using
            End SyncLock
        Catch ex As OperationCanceledException When ct.IsCancellationRequested
            Throw
        Catch ex As ResourceFailureException
            If ex.Failure.IsRetryable Then
                SyncLock gate
                    DisposeClientLocked()
                End SyncLock
            End If
            Throw
        Catch ex As Exception
            Dim failure As ResourceFailure = Classify(ex)
            If failure.IsRetryable Then
                SyncLock gate
                    DisposeClientLocked()
                End SyncLock
            End If
            Throw New ResourceFailureException(failure)
        End Try
    End Sub

    ''' <summary>Opens a seekable, zero-disk-cache buffered read stream over the remote SFTP file.
    ''' Releases <see cref="gate"/> immediately after opening the SFTP handle so playback reads do not
    ''' block or deadlock directory listings or stat calls.</summary>
    Public Function OpenReadStream(remotePath As String, lengthHint As Long, ct As CancellationToken) As Stream Implements IStreamableReadProvider.OpenReadStream
        CheckNotDisposed()
        ct.ThrowIfCancellationRequested()
        If descriptor_Value.PinRequired Then EnsureResourceAuthorization(ct)
        Dim canonical As String = CanonicalizePath(remotePath)
        If String.IsNullOrEmpty(canonical) Then
            Throw New ResourceFailureException(New ResourceFailure(ResourceFailureKind.SftpStatus, 2, "no such file"))
        End If
        Return Guarded(Of Stream)(Function() OpenReadStreamOnce(canonical, lengthHint, ct), retryRead:=True, ct:=ct)
    End Function

    Private Function OpenReadStreamOnce(canonical As String, lengthHint As Long, ct As CancellationToken) As Stream
        CheckNotDisposed()
        ct.ThrowIfCancellationRequested()

        Dim sftpStream As SftpFileStream = Nothing
        Dim fileLength As Long
        SyncLock gate
            EnsureConnected(ct)
            client.OperationTimeout = TimeSpan.FromSeconds(StallWatchdogSeconds)
            sftpStream = client.OpenAsync(canonical, FileMode.Open, FileAccess.Read, ct).GetAwaiter().GetResult()
            Try
                If sftpStream Is Nothing OrElse Not sftpStream.CanSeek Then
                    Throw New ResourceFailureException(New ResourceFailure(ResourceFailureKind.Unsupported, Nothing, "Remote SFTP stream does not support seeking."))
                End If
                fileLength = If(lengthHint >= 0, lengthHint, sftpStream.Length)
            Catch
                Try : sftpStream?.Dispose() : Catch : End Try
                Throw
            End Try
        End SyncLock

        Dim source As New SftpRandomAccessReadSource(sftpStream, fileLength, Me)
        Dim buffered As New RemoteBufferedReadStream(source, RemoteBufferedReadStream.DefaultWindowSize, ct)
        source.SetTrackedHandle(buffered)
        If Not RegisterActiveStream(buffered) Then
            buffered.Dispose()
            Throw New ObjectDisposedException(NameOf(SftpProvider), "The SFTP provider has been disposed.")
        End If
        Return buffered
    End Function

    Private NotInheritable Class SftpRandomAccessReadSource
        Implements IRandomAccessReadSource

        Private ReadOnly inner_Stream As SftpFileStream
        Private ReadOnly file_Length As Long
        Private ReadOnly owner As SftpProvider
        Private tracked_Handle As IDisposable
        Private disposed_Flag As Integer

        Friend Sub New(innerStream As SftpFileStream, fileLength As Long, owner As SftpProvider)
            inner_Stream = innerStream
            file_Length = fileLength
            Me.owner = owner
        End Sub

        Friend Sub SetTrackedHandle(handle As IDisposable)
            tracked_Handle = handle
        End Sub

        Public ReadOnly Property Length As Long Implements IRandomAccessReadSource.Length
            Get
                Return file_Length
            End Get
        End Property

        Public Function ReadAt(position As Long, buffer As Byte(), offset As Integer, count As Integer, ct As CancellationToken) As Integer Implements IRandomAccessReadSource.ReadAt
            If Volatile.Read(disposed_Flag) <> 0 Then Throw New ObjectDisposedException(NameOf(SftpRandomAccessReadSource))
            ct.ThrowIfCancellationRequested()
            If position >= file_Length OrElse count <= 0 Then Return 0
            Try
                If inner_Stream.Position <> position Then
                    inner_Stream.Seek(position, SeekOrigin.Begin)
                End If
                Return inner_Stream.ReadAsync(buffer, offset, count, ct).GetAwaiter().GetResult()
            Catch ex As OperationCanceledException
                Throw
            Catch ex As ObjectDisposedException
                Throw
            Catch ex As Exception
                Throw New IOException("SFTP stream read failed.", New ResourceFailureException(Classify(ex)))
            End Try
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            If Interlocked.Exchange(disposed_Flag, 1) = 0 Then
                owner.UnregisterActiveStream(tracked_Handle)
                Try
                    inner_Stream.Dispose()
                Catch
                End Try
            End If
        End Sub
    End Class

    Public Sub Upload(localPath As String, remotePath As String, progress As IProgress(Of Long), ct As CancellationToken) Implements IFileSystemProvider.Upload
        CheckNotDisposed()
        RequireCapability(Capabilities.CanWrite)
        Dim canonical As String = CanonicalizePath(remotePath)

        Guarded(Sub()
                    SyncLock gate
                        EnsureConnected(ct)
                        client.OperationTimeout = TimeSpan.FromSeconds(StallWatchdogSeconds)
                        Using fs As New FileStream(localPath, FileMode.Open, FileAccess.Read, FileShare.Read)
                            RunTransfer(ct, progress, Function(watch, token) client.UploadFileAsync(fs, canonical, True, watch, token))
                        End Using
                    End SyncLock
                End Sub)
    End Sub

    Public Sub SetLastWriteTimeUtc(remotePath As String, lastWriteUtc As Date) Implements ISetLastWriteTimeProvider.SetLastWriteTimeUtc
        CheckNotDisposed()
        RequireCapability(Capabilities.CanWrite)
        Dim canonical As String = CanonicalizePath(remotePath)
        Dim utc As Date = If(lastWriteUtc.Kind = DateTimeKind.Utc, lastWriteUtc,
                             If(lastWriteUtc.Kind = DateTimeKind.Local, lastWriteUtc.ToUniversalTime(),
                                DateTime.SpecifyKind(lastWriteUtc, DateTimeKind.Utc)))
        Guarded(Sub()
                    SyncLock gate
                        EnsureConnected()
                        client.OperationTimeout = TimeSpan.FromSeconds(ListingTimeoutSeconds)
                        client.SetLastWriteTimeUtc(canonical, utc)
                    End SyncLock
                End Sub)
    End Sub

    Public Sub DeleteFile(remotePath As String) Implements IFileSystemProvider.DeleteFile
        CheckNotDisposed()
        RequireCapability(Capabilities.CanDelete)
        Dim canonical As String = CanonicalizePath(remotePath)
        Guarded(Sub()
                    SyncLock gate
                        EnsureConnected()
                        client.OperationTimeout = TimeSpan.FromSeconds(ListingTimeoutSeconds)
                        client.DeleteFile(canonical)
                    End SyncLock
                End Sub)
    End Sub

    Public Sub Rename(remotePath As String, newRemotePath As String) Implements IFileSystemProvider.Rename
        CheckNotDisposed()
        RequireCapability(Capabilities.CanRename)
        Dim canonicalSrc As String = CanonicalizePath(remotePath)
        Dim canonicalDst As String = CanonicalizePath(newRemotePath)
        Guarded(Sub()
                    SyncLock gate
                        EnsureConnected()
                        client.OperationTimeout = TimeSpan.FromSeconds(ListingTimeoutSeconds)
                        client.RenameFile(canonicalSrc, canonicalDst)
                    End SyncLock
                End Sub)
    End Sub

    Public Sub CreateDirectory(remotePath As String) Implements IFileSystemProvider.CreateDirectory
        CheckNotDisposed()
        RequireCapability(Capabilities.CanCreateFolder)
        Dim canonical As String = CanonicalizePath(remotePath)
        Guarded(Sub()
                    SyncLock gate
                        EnsureConnected()
                        client.OperationTimeout = TimeSpan.FromSeconds(ListingTimeoutSeconds)
                        client.CreateDirectory(canonical)
                    End SyncLock
                End Sub)
    End Sub

    Private Shared Sub RequireCapability(allowed As Boolean)
        If Not allowed Then Throw New ResourceFailureException(New ResourceFailure(ResourceFailureKind.Unsupported))
    End Sub

    ''' <summary>Something that must live exactly as long as this session and be closed with it: the loopback forwarder of an exchange tunnel
    ''' (ticket 171), so a session that came through a tunnel never leaves its listener behind.</summary>
    Friend Property OwnedResource As IDisposable

    Public Sub Dispose() Implements IDisposable.Dispose
        Dim shouldDispose As Boolean = False
        SyncLock stream_Gate
            If Not is_Disposed Then
                is_Disposed = True
                shouldDispose = True
            End If
        End SyncLock
        If shouldDispose Then
            DisposeActiveStreams()
            SyncLock gate
                DisposeClientLocked()
            End SyncLock
            Dim owned As IDisposable = OwnedResource
            OwnedResource = Nothing
            Try : owned?.Dispose() : Catch : End Try
        End If
    End Sub

    Private Shared Function CanonicalizePath(path As String) As String
        Return FmsConfigReader.CanonicalVirtualPath(path)
    End Function

    Private Shared Function PosixFileName(path As String) As String
        If String.IsNullOrEmpty(path) Then Return ""
        Dim slash As Integer = path.LastIndexOf("/"c)
        Return If(slash >= 0, path.Substring(slash + 1), path)
    End Function

End Class

''' <summary>
''' Connects to an SFTP resource descriptor by unprotecting credentials, verifying the host key,
''' and creating an <see cref="SftpProvider"/>.
''' </summary>
Friend Module SftpResourceConnector

    Friend Function Connect(descriptor As ResourceDescriptor,
                            secrets As IResourceSecretStore,
                            hostKeyGate As HostKeyGate,
                            Optional includeSubfolders As Func(Of Boolean) = Nothing,
                            Optional unprotect As Func(Of String, SecretProtectionResult) = Nothing) As ResourceResult(Of SftpProvider)
        If descriptor Is Nothing Then Throw New ArgumentNullException(NameOf(descriptor))

        Dim password As String = ""
        If Not String.IsNullOrEmpty(descriptor.SecretHandle) AndAlso secrets IsNot Nothing Then
            Dim blob As String = secrets.GetBlob(descriptor.SecretHandle)
            If Not String.IsNullOrEmpty(blob) Then
                Dim unprotector As Func(Of String, SecretProtectionResult) = If(unprotect, Function(b As String) DpapiSecretChecks.UnprotectChecked(b))
                Dim decResult As SecretProtectionResult = unprotector(blob)
                If decResult.Succeeded Then
                    password = decResult.Value
                Else
                    Return ResourceResult(Of SftpProvider).Fail(New ResourceFailure(ResourceFailureKind.Auth, Nothing, "Failed to decrypt stored SFTP credentials."))
                End If
            End If
        End If

        Try
            Dim provider As New SftpProvider(descriptor, password, hostKeyGate, includeSubfolders:=includeSubfolders)
            provider.EnsureConnected()
            Return ResourceResult(Of SftpProvider).Ok(provider)
        Catch ex As Exception
            Return ResourceResult(Of SftpProvider).Fail(ResourceFailure.FromException(ex))
        End Try
    End Function

End Module
#End If
